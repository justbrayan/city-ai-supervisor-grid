/* Shanghai Trust Protocol v6 — City Grid AI coordinator (pure logic, no DOM).
 * Deterministic rules, no machine learning. Works on the street graph (graph.js).
 *
 * Inputs each tick: robot snapshots (position, route, status — never people).
 * Inputs on demand: sensor observations (aggregate crowd counts, obstacle/clear
 * reports per segment) and inspector reports.
 * Outputs: per-robot instructions (go / hold / reroute) and a decision log.
 *
 * Rules (locked, see PROJECT_MEMORY.md):
 *  - Earliest registration never wins priority; slots are only granted within
 *    the anti-hoarding claim window.
 *  - Yield choice = whichever robot can give way most cheaply (wait vs detour),
 *    adjusted for perishable cargo and a cross-company fairness ledger.
 *  - Reroute only for a meaningful improvement (threshold) and never more often
 *    than the cooldown, so robots don't flip between routes.
 *  - Pedestrian safety is local and absolute: robots always keep their own
 *    obstacle detection and safe-stop; hold points are never on ramps/crossings.
 */
(function (root) {
  'use strict';

  var DEF = { speed: 80, crossWait: 6, horizon: 22, claimWindow: 9, improveAbs: 6, improveRel: 0.15,
    cooldown: 12, busy: 4, congested: 7, crowdTTL: 6, crowdAware: true, crowdMaxWait: 60, obstacleTTL: 90, lostAfter: 1.5, autoEscalate: 30 };

  function createCoordinator(o) {
    var C = {}; for (var k in DEF) C[k] = (o.cfg && o.cfg[k] != null) ? o.cfg[k] : DEF[k];
    var G = o.graph, emit = o.emit, now = o.now || function () { return 0; };
    var R = new Map(), seg = {}, ledger = {}, conflicts = [], t = 0, acc = 0, seq = 0;
    Object.keys(G.edges).forEach(function (id) { seg[id] = { crowd: 0, crowdT: -99, blocked: null, blockedT: 0, src: '' }; });

    function lab(r) { return r.coName + ' ' + r.name; }
    var wname = o.walkName || function (w) { return w; }, rname = o.roadName || function (r) { return r; };
    function eLabel(id) {
      var e = G.edges[id]; if (!e) return id;
      if (e.cross) return 'the zebra across ' + rname(e.zb.road) + ' at ' + Math.round((e.zb.main ? e.zb.cx : e.zb.cy) / 30) + ' m';
      if (e.unit) return G.units[e.unit].label;
      return wname(e.walk) + ' ' + Math.round((e.axis === 'y' ? e.y0 : e.x0) / 30) + '–' + Math.round((e.axis === 'y' ? e.y1 : e.x1) / 30) + ' m';
    }
    function routeLabel(edges) {
      var crosses = edges.filter(function (s) { return G.edges[s.e].cross; }).map(function (s) { return rname(G.edges[s.e].zb.road); });
      var p1 = edges.some(function (s) { return G.edges[s.e].unit === 'P1'; }), nar = edges.some(function (s) { return G.edges[s.e].narrow; });
      return (G.units.P1 ? (p1 ? 'through the stall passage' : 'avoiding the stall passage') : edges.length + ' street segments') + (nar ? ', via a narrow sidewalk' : '') + (crosses.length ? ', crossing ' + crosses.filter(function (v, i, a) { return a.indexOf(v) === i; }).join(' & ') : ', no road crossings');
    }

    /* ---------- segment status (shared map of observations) ---------- */
    function status(id) {
      var s = seg[id]; if (!s) return 'free';
      if (s.blocked) return 'blocked';
      var f = G.edges[id] && G.edges[id].narrow ? .5 : 1;   // a narrow sidewalk congests with half as many people
      if (s.crowd >= Math.ceil(C.congested * f)) return 'congested';
      if (s.crowd >= Math.ceil(C.busy * f)) return 'busy';
      return 'free';
    }
    function edgeCost(e, r, from, to, aware) {
      var c = e.len / C.speed * (e.narrow ? 1.3 : 1) + (e.cross ? C.crossWait : 0);   // narrow sidewalks are slower (single file, people)
      if (!aware) return c;
      var st = status(e.id);
      if (st === 'blocked') return Infinity;
      if (st === 'congested') c += 35; else if (st === 'busy') c += 6;
      if (e.unit && r) { // expected wait if the passage is busy the other way
        var ax0 = G.units[e.unit].axis === 'y' ? 'y' : 'x', d = G.nodes[to][ax0] > G.nodes[from][ax0] ? 1 : -1, u = unitUse(e.unit);
        if (u.dirs.length && u.dirs.indexOf(d) < 0) c += 8;
      }
      return c;
    }
    function plan(fromNode, toNode, r, aware, avoidUnit) {
      return graphPath(G, fromNode, toNode, function (e, a, b) {
        if (avoidUnit && e.unit === avoidUnit) return Infinity;
        return edgeCost(e, r, a, b, aware);
      });
    }
    function remCost(r, aware) {
      var c = 0;
      for (var i = Math.max(0, r.ri); i < r.route.length; i++) {
        var s = r.route[i], e = G.edges[s.e];
        var ec = edgeCost(e, r, s.from, s.to, aware);
        c += i === r.ri ? ec * (1 - (r.prog || 0)) : ec;
      }
      return c;
    }

    /* ---------- passage (unit) bookkeeping ---------- */
    function unitIdx(r, uid) { for (var i = Math.max(0, r.ri); i < r.route.length; i++) if (G.edges[r.route[i].e].unit === uid) return i; return -1; }
    function unitDir(r, i) { var s = r.route[i], u = G.units[G.edges[s.e].unit], ax = u && u.axis === 'y' ? 'y' : 'x'; return G.nodes[s.to][ax] > G.nodes[s.from][ax] ? 1 : -1; }
    function etaTo(r, idx) {
      var tt = 0;
      for (var i = Math.max(0, r.ri); i < idx; i++) {
        var e = G.edges[r.route[i].e], len = e.len / C.speed + (e.cross ? C.crossWait / 2 : 0);
        tt += i === r.ri ? len * (1 - (r.prog || 0)) : len;
      }
      return tt;
    }
    function unitLen(uid) { return G.units[uid].edges.reduce(function (a, id) { return a + G.edges[id].len; }, 0) / C.speed; }
    function unitUse(uid) {
      var inside = [], dirs = [];
      R.forEach(function (r) { if (r.inUnit === uid) { inside.push(r); var i = unitIdx(r, uid); if (i >= 0) { var d = unitDir(r, i); if (dirs.indexOf(d) < 0) dirs.push(d); } } });
      return { inside: inside, dirs: dirs };
    }

    /* ---------- instructions ---------- */
    function instruct(r, cmd, data, why, quiet) {
      var prev = r.ins, firstT = prev && prev.cmd === cmd && cmd === 'reroute' && prev.followed !== true && prev.acked ? (prev.t0 || prev.t) : null;   // a reroute re-sent before the robot followed the last one: compliance is judged from the first time
      if (cmd === 'hold' && r.noHoldT > t && (!data || !data.force)) return;   // the robot reported its hold point unreachable (obstacle): don't send it there again for a while
      r.ins = { seq: ++seq, cmd: cmd, why: why, t: t, acked: false, followed: null, unit: data && data.unit, hold: data && data.hold, holdLabel: data && data.holdLabel, route: data && data.route, from: data && data.from, fromCurrent: data && data.fromCurrent, startedOutside: !(data && data.unit && r.inUnit === data.unit) };
      if (cmd === 'reroute') { r.lastReroute = t; r.detour = !!(data && data.detour); if (data && data.fromCurrent && r.route && r.route[r.ri]) r.ins.to0 = r.route[r.ri].to; if (firstT != null) r.ins.t0 = firstT; }
      if (!quiet) emit('INSTRUCT', (cmd === 'reroute' ? 'Rerouting instruction issued to ' : cmd === 'hold' ? 'Yield instruction issued to ' : 'Go-ahead issued to ') + lab(r) + '.', r.id,
        { robot: lab(r), co: r.coName, kind: 'instruct', to: cmd === 'reroute' ? routeLabel(data.route) : cmd === 'hold' ? 'wait in the ' + data.holdLabel : 'continue', why: why, status: 'sent, awaiting confirmation' });
    }

    /* ---------- registry ---------- */
    function sync(snaps) {
      var seen = {};
      snaps.forEach(function (s) {
        seen[s.id] = 1;
        var r = R.get(s.id);
        if (!r) {
          r = { id: s.id, name: s.name, co: s.co, coName: s.coName, ins: null, lastReroute: -99, detour: false, compliant: true, conflictWith: {}, lost: false, lastSeen: t, flagged: false };
          R.set(s.id, r);
          var c0 = 0; s.route.forEach(function (q) { c0 += edgeCost(G.edges[q.e], null, q.from, q.to, false); });
          emit('ROUTE REG', lab(r) + ' registered a delivery route to ' + s.destLabel + ' (' + routeLabel(s.route) + ', about ' + Math.round(c0) + ' s).', r.id,
            { robot: lab(r), co: s.coName, kind: 'reg', observed: 'planned route, destination, ETA, speed', to: routeLabel(s.route), status: 'registered' });
        }
        r.x = s.x; r.y = s.y; r.route = s.route; r.ri = s.ri; r.prog = s.prog; r.inUnit = s.inUnit; r.hot = s.hot; r.stopped = s.stopped;
        if (s.blocking && !r.blockingSeg && s.route[s.ri] && !r.lost) {   // a robot that stopped for good is an obstacle for everyone else
          var be = s.route[s.ri].e; if (seg[be] && !seg[be].blocked) { seg[be].blocked = 'stopped robot'; seg[be].blockedT = t; seg[be].src = s.id; r.blockingSeg = be;
            emit('OBSERVE', lab(r) + ' has stopped on ' + eLabel(be) + '. Segment marked blocked for other robots until it moves.', s.id, { robot: lab(r), co: s.coName, kind: 'observe', observed: 'robot stopped > 12 s', status: 'segment blocked' }); }
        } else if (!s.blocking && r.blockingSeg) { var bs = seg[r.blockingSeg]; if (bs && bs.src === s.id && bs.blocked === 'stopped robot') bs.blocked = null; r.blockingSeg = null; }
        r.side = s.side; r.dest = s.dest; r.destLabel = s.destLabel; r.headOn = s.headOn; r.atHold = s.atHold; r.edge = s.route[s.ri] ? s.route[s.ri].e : null;
        if (s.conn) { r.lastSeen = t; if (r.lost) { r.lost = false; emit('RECONNECT', lab(r) + ' is sharing its status again.', r.id, { robot: lab(r), co: r.coName, kind: 'resolved', status: 'reconnected' }); } }
      });
      R.forEach(function (r, id) { if (!seen[id]) R.delete(id); });   // keep its conflict records: a delivered robot counts as 'past the passage'
    }

    /* ---------- the decision loop ---------- */
    function decide() {
      // 1. decay shared observations
      Object.keys(seg).forEach(function (id) {
        var s = seg[id];
        if (s.crowd && t - s.crowdT > C.crowdTTL) s.crowd = 0;
        if (s.blocked && s.blocked !== 'offline robot' && s.blocked !== 'inspector report' && t - s.blockedT > C.obstacleTTL) s.blocked = null;
      });
      // 1b. crowd waits: release only on a FRESH report that the segment is no longer congested (unobserved ≠ clear), or after the max wait
      R.forEach(function (r) {
        var I = r.ins; if (!I || I.cmd !== 'hold' || !I.crowdE) return;
        var s = seg[I.crowdE], fresh = s && s.crowdT > I.t + 1 && t - s.crowdT <= C.crowdTTL;
        if (fresh && status(I.crowdE) !== 'congested') instruct(r, 'go', null, eLabel(I.crowdE) + ' has cleared (robots report ' + s.crowd + ' people)');
        else if (t - I.t > C.crowdMaxWait) instruct(r, 'go', null, 'waited ' + C.crowdMaxWait + ' s: proceed slowly, yielding to every person');
      });
      // 2. lost contact
      R.forEach(function (r) {
        if (!r.lost && t - r.lastSeen > C.lostAfter) {
          r.lost = true;
          var aff = 0, e = r.edge;
          if (e && seg[e]) { seg[e].blocked = 'offline robot'; seg[e].blockedT = t; seg[e].src = r.id; }
          {   // it also physically occupies the sidewalk segments around where it stopped
            var nn = graphNearestXY(G, r.x, r.y, 90);
            if (nn) G.adj[nn].forEach(function (id) { if (!G.edges[id].cross && seg[id] && !seg[id].blocked) { seg[id].blocked = 'offline robot'; seg[id].blockedT = t; seg[id].src = r.id; } });
          }
          R.forEach(function (q) { if (q !== r && q.route && q.route.slice(q.ri).some(function (s) { return s.e === e; })) aff++; });
          emit('DISCONNECT', 'Lost contact with ' + lab(r) + ' (no status for ' + C.lostAfter + ' s). Last known position kept; ' + eLabel(e) + ' marked blocked. ' + aff + ' approaching robot(s) notified not to rely on old route data.', r.id,
            { robot: lab(r), co: r.coName, kind: 'alert', observed: 'no status messages', conflict: 'stale position on ' + eLabel(e), why: 'a silent robot may be stopped in the way', status: aff + ' robot(s) notified' });
          r.lostT = t;
        }
        if (r.lost && !r.autoEsc && t - r.lostT > C.autoEscalate) { r.autoEsc = true; emit('ESCALATE', 'No response from ' + lab(r) + ' for ' + C.autoEscalate + ' s. Grid requested ' + r.coName + '\'s remote operator and a street marshal.', r.id, { robot: lab(r), co: r.coName, kind: 'alert', status: 'escalated automatically' }); if (o.onEscalate) o.onEscalate(r.id, 'auto'); }
      });
      // 3. compliance + follow-through
      R.forEach(function (r) {
        var I = r.ins; if (!I || r.lost) return;
        if (I.cmd === 'hold') {
          if (r.inUnit === I.unit && !r.flagged && I.acked && I.startedOutside && t - I.t > 1) violation(r, 'entered ' + G.units[I.unit].label + ' while told to wait');   // only if it was outside when told, and confirmed
          else if (r.atHold && I.followed === null) { I.followed = true; emit('FOLLOW', lab(r) + ' is waiting in the ' + I.holdLabel + ' as instructed.', r.id, { robot: lab(r), co: r.coName, kind: 'follow', status: 'instruction followed' }); }
        } else if (I.cmd === 'reroute' && I.acked) {
          var cur = r.route && r.route[r.ri], turned = I.fromCurrent && cur && cur.e === I.from && I.to0 != null && cur.to !== I.to0;   // turned back on the same segment
          var onNew = I.route.some(function (s) { return s.e === r.edge; }) || (I.fromCurrent && (r.edge !== I.from || turned));
          if (onNew && I.followed === null && t - I.t > 0.5) { I.followed = true; emit('FOLLOW', lab(r) + ' is following the updated route.', r.id, { robot: lab(r), co: r.coName, kind: 'follow', status: 'instruction followed' }); }
          else if (I.followed !== true && !onNew && t - (I.t0 || I.t) > 3 && !r.flagged && r.edge && I.route.length && r.edge !== I.from) violation(r, 'kept its old route after confirming the reroute');   // once seen following, finishing that route is not a violation
          else if (I.followed !== true && I.fromCurrent && !onNew && t - (I.t0 || I.t) > 6 && !r.flagged && cur && cur.e === I.from && cur.to === I.to0) violation(r, 'kept driving toward the blocked segment after confirming the reroute');
        }
      });
      // a hold for a unit that is no longer on the robot's route (it rerouted) is released
      R.forEach(function (r) { var I = r.ins; if (I && I.cmd === 'hold' && I.unit && r.route && unitIdx(r, I.unit) < 0 && r.inUnit !== I.unit) instruct(r, 'go', null, 'route no longer uses ' + G.units[I.unit].label, true); });
      // 4. passages: predict conflicts before robots meet, then grant / hold / reroute
      Object.keys(G.units).forEach(function (uid) { coordinateUnit(uid); });
      // 5. congestion / blockage ahead: reroute early (and back again when clear)
      R.forEach(function (r) { if (!r.lost && r.compliant) rerouteCheck(r); });
    }

    function violation(r, what) {
      r.flagged = true; r.compliant = false; r.violT = t;
      emit('VIOLATION', lab(r) + ' did not follow its Grid instruction: ' + what + '.', r.id,
        { robot: lab(r), co: r.coName, kind: 'alert', observed: 'position vs instructed route', conflict: what, why: 'robot firmware ignored the shared instruction', status: 'NOT followed: nearby robots told to hold; inspector review needed' });
      // protect everyone else: robots heading into the same passage hold
      R.forEach(function (q) {
        if (q === r || q.lost || !q.compliant) return;
        var uid = r.inUnit || (r.ins && r.ins.unit); if (!uid) return;
        var i = unitIdx(q, uid); if (i < 0 || q.inUnit === uid) return;
        var h = holdFor(q, uid, i);
        instruct(q, 'hold', { unit: uid, hold: h.pt, holdLabel: h.label }, 'non-compliant ' + lab(r) + ' is in ' + G.units[uid].label + '; waiting is safer than meeting it head-on');
      });
      if (o.onViolation) o.onViolation(r.id);
    }

    function holdFor(r, uid, i) {   // queue positions in the pocket so held robots don't stack on one spot
      var d = unitDir(r, i), u = G.units[uid], side = d > 0 ? 'W' : 'E', p = u.pockets[side], k = 0, ax = u.axis === 'y' ? 'y' : 'x', mid = (u.lo + u.hi) / 2;
      R.forEach(function (q) { if (q !== r && q.ins && q.ins.cmd === 'hold' && q.ins.unit === uid && q.ins.hold && Math.sign(q.ins.hold[ax] - mid) === (side === 'W' ? -1 : 1)) k++; });
      var off = (side === 'W' ? -1 : 1) * 54 * k, pt = ax === 'x' ? { x: p.x + off, y: p.y + (u.narrow ? 0 : (k % 2) * 34) } : { x: p.x, y: p.y + off };
      var nm = p.label || ((side === 'W' ? (ax === 'x' ? 'west' : 'north') : (ax === 'x' ? 'east' : 'south')) + ' pull-over pocket');
      return { pt: pt, label: nm + (k ? ' (queue ' + (k + 1) + ')' : '') };
    }

    function coordinateUnit(uid) {
      var use = unitUse(uid), uL = unitLen(uid), cands = [];
      R.forEach(function (r) {
        if (r.lost || r.inUnit === uid) return;
        var i = unitIdx(r, uid); if (i < 0) return;
        if (i === r.ri && (r.prog || 0) > 0.5 && !(G.units[uid].edges && G.edges[r.route[r.ri].e].unit === uid && unitIdx({ ri: i + 1, route: r.route }, uid) >= 0)) {   // already on the passage's last segment, past halfway: it is LEAVING, not approaching
          if (r.ins && r.ins.cmd === 'hold' && r.ins.unit === uid) instruct(r, 'go', null, 'already leaving ' + G.units[uid].label, true);
          return;
        }
        var eta = etaTo(r, i); if (eta > C.horizon) return;
        cands.push({ r: r, i: i, d: unitDir(r, i), eta: eta, tOut: eta + uL + 1 });
      });
      cands.sort(function (a, b) { return a.eta - b.eta; });
      var lanes = use.inside.map(function (r) { var i = unitIdx(r, uid); return { r: r, d: i >= 0 ? unitDir(r, i) : 0, eta: 0, tOut: uL * (1 - (r.prog || 0)) + 1, inside: true }; });
      R.forEach(function (r) {   // just leaving: still on the passage's last segment, or within ~3 m past its end. The exit is shared with the pocket, so it still counts as occupied.
        if (r.lost || r.inUnit === uid || !r.route) return;
        var cur = r.route[r.ri], prev = r.route[r.ri - 1], e0 = cur && G.edges[cur.e];
        var onLast = e0 && e0.unit === uid && (r.prog || 0) > 0.5, past = prev && G.edges[prev.e].unit === uid && e0 && !e0.unit && (r.prog || 0) * e0.len < 90;
        if (!onLast && !past) return;
        var sg = onLast ? cur : prev, ax = G.units[uid].axis === 'y' ? 'y' : 'x';
        lanes.push({ r: r, d: G.nodes[sg.to][ax] > G.nodes[sg.from][ax] ? 1 : -1, eta: 0, tOut: 1.5, inside: true });
      });
      var considered = lanes.slice();   // robots inside or committed to entering (predicted, not yet granted)
      var movers = lanes.concat(cands.filter(function (c) { return !(c.r.ins && c.r.ins.cmd === 'hold'); }));   // anyone waiting in a pocket is not oncoming traffic
      // fairness: once a robot has waited 20 s, new arrivals from the other direction wait for it (no starvation)
      var starved = cands.filter(function (c) { return c.r.ins && c.r.ins.cmd === 'hold' && c.r.ins.unit === uid && t - c.r.ins.t > 20; });
      cands.forEach(function (c) {
        if (!starved.some(function (s) { return s.d !== c.d; }) || (c.r.ins && c.r.ins.cmd === 'hold') || c.eta > C.claimWindow) return;
        var s0 = starved.filter(function (s) { return s.d !== c.d; })[0], h = holdFor(c.r, uid, c.i);
        instruct(c.r, 'hold', { unit: uid, hold: h.pt, holdLabel: h.label }, 'fairness: ' + lab(s0.r) + ' has waited ' + Math.round(t - s0.r.ins.t) + ' s for this passage');
        if (c.r.ins) c.r.ins.fairFor = s0.r.id;   // keep this hold until that robot has had its turn
      });
      movers = lanes.concat(cands.filter(function (c) { return !(c.r.ins && c.r.ins.cmd === 'hold'); }));
      cands.forEach(function (c) {
        var r = c.r, I = r.ins;
        var opp = considered.filter(function (g) { return g.d !== c.d && g.tOut > c.eta - 0.5; });
        if (I && I.cmd === 'hold' && I.unit === uid) {
          var still = movers.filter(function (g) { return g.d !== c.d && g.tOut > c.eta - 0.5; });   // anyone still due through the passage the other way?
          if (still.length && t - I.t > 30 && !I.rerouteTried && !lanes.some(function (l) { return !l.r.stopped; })) {   // waited too long and whoever is in the passage has stopped (e.g. a broken robot): try a detour instead. Never while a robot is still moving out through the shared exit.
            I.rerouteTried = true; var from = r.route[r.ri] ? r.route[r.ri].to : null, alt = from && plan(from, r.dest, r, true, uid);
            if (alt) { emit('DECIDE', lab(r) + ' has waited ' + Math.round(t - I.t) + ' s for ' + G.units[uid].label + '. AI rerouted it around instead (' + routeLabel(alt.edges) + ').', r.id, { robot: lab(r), co: r.coName, kind: 'decide', why: 'passage still occupied', status: 'reroute chosen' }); instruct(r, 'reroute', { route: alt.edges, from: r.edge, detour: true }, 'waited too long for the passage'); return; }
          }
          if (I.fairFor) { var fr = R.get(I.fairFor); if (fr && !fr.lost && fr.ins && fr.ins.cmd === 'hold' && fr.ins.unit === uid) return; I.fairFor = null; }   // fairness hold: the starved robot goes first
          if (!still.length && c.eta <= C.claimWindow) { // slot frees up
            instruct(r, 'go', null, 'passage clear', true);
            emit('SLOT', G.units[uid].label + ' is clear. ' + lab(r) + ' cleared to go (time slot granted).', r.id, { robot: lab(r), co: r.coName, kind: 'decide', status: 'proceeding' });
            considered.push(c);
          }
          return;
        }
        if (!opp.length) { considered.push(c); return; }
        // potential conflict, predicted before the robots meet
        var p = opp[0], pr = p.r, key = [r.id, pr.id].sort().join('|') + uid;
        if (conflicts.some(function (k) { return k.key === key && !k.done; })) return;
        var choice = choose(c, p, uid);
        conflicts.push({ key: key, a: r.id, b: pr.id, unit: uid, t: t, yielder: choice.loser.r.id, mode: choice.mode, headOn: false });
        emit('PREDICT', 'Potential conflict: ' + lab(r) + ' and ' + lab(pr) + ' are approaching ' + G.units[uid].label + ' from opposite ends (ETA ' + Math.round(c.eta) + ' s / ' + (p.inside ? 'already inside' : Math.round(p.eta) + ' s') + '). It fits only one robot.', r.id,
          { robot: lab(r) + ' & ' + lab(pr), co: r.coName + ' / ' + pr.coName, kind: 'predict', observed: 'registered routes + live positions', conflict: 'opposite directions in a 1-robot passage', status: 'predicted ' + Math.round(c.eta) + ' s ahead' });
        var L = choice.loser, W = choice.winner;
        ledger[L.r.co] = (ledger[L.r.co] || 0) + 1;
        if (choice.mode === 'reroute') {
          emit('DECIDE', 'AI found an alternative route for ' + lab(L.r) + ' (' + routeLabel(choice.alt.edges) + ', ' + (choice.altExtra < 0 ? Math.round(-choice.altExtra) + ' s shorter' : '+' + Math.round(choice.altExtra) + ' s') + '). Cheaper than waiting ' + Math.round(choice.wait) + ' s.', L.r.id,
            { robot: lab(L.r), co: L.r.coName, kind: 'decide', from: routeLabel(L.r.route.slice(L.r.ri)), to: routeLabel(choice.alt.edges), why: choice.why, status: 'reroute chosen' });
          instruct(L.r, 'reroute', { route: choice.alt.edges, from: L.r.edge, detour: true }, choice.why);
        } else {
          var h = holdFor(L.r, uid, L.i);
          emit('DECIDE', lab(W.r) + ' gets the first slot; ' + lab(L.r) + ' waits in the ' + h.label + ' (≈' + Math.round(choice.wait) + ' s, cheaper than a +' + (isFinite(choice.altExtra) ? Math.round(choice.altExtra) + ' s' : 'no') + ' detour).', L.r.id,
            { robot: lab(L.r), co: L.r.coName, kind: 'decide', from: 'enter ' + G.units[uid].label, to: 'wait in the ' + h.label + ', then go', why: choice.why, status: 'yield chosen' });
          instruct(L.r, 'hold', { unit: uid, hold: h.pt, holdLabel: h.label }, choice.why);
        }
        if (L === c) return;
        considered = considered.filter(function (g) { return g.r !== L.r; }); considered.push(c);
      });
      // a conflict is "prevented" once both robots are past the passage without meeting head-on
      conflicts.forEach(function (k) {
        if (k.done || k.unit !== uid) return;
        var a = R.get(k.a), b = R.get(k.b);
        if (a && a.headOn || b && b.headOn) k.headOn = true;
        var past = function (r) { return !r || (unitIdx(r, uid) < 0 && r.inUnit !== uid); };
        if (past(a) && past(b)) {
          k.done = true;
          emit(k.headOn ? 'RESOLVED' : 'PREVENTED', k.headOn ? 'Conflict resolved after a close encounter in ' + G.units[uid].label + '.' : 'Conflict prevented. ' + (a ? lab(a) : 'robot') + ' and ' + (b ? lab(b) : 'robot') + ' passed ' + G.units[uid].label + ' without meeting; both continue their deliveries.', k.a,
            { robot: (a ? lab(a) : '') + ' & ' + (b ? lab(b) : ''), kind: 'resolved', status: k.headOn ? 'resolved (not prevented)' : 'conflict prevented' });
        }
      });
    }

    /* who gives way: cheapest to yield (wait vs detour), cargo slack, fairness ledger. Registration time is NOT used. */
    function choose(c, p, uid) {
      function opt(x, y) {
        var wait = Math.max(0, y.tOut - x.eta) + 1.5, alt = null, altExtra = Infinity;
        if (!x.inside) {
          var from = x.r.route[x.r.ri] ? x.r.route[x.r.ri].to : null;
          if (from) { alt = plan(from, x.r.dest, x.r, true, uid); if (alt) altExtra = alt.cost - (remCost(x.r, true) - edgeRem(x.r)); }
        }
        var best = Math.min(wait, altExtra), score = best + (x.r.hot ? 3 : 0) + 2 * ((ledger[x.r.co] || 0) - minLedger());   // a company that already yielded more is less likely to yield again
        return { x: x, wait: wait, alt: alt, altExtra: altExtra, best: best, score: score };
      }
      function edgeRem(r) { var s = r.route[r.ri]; return s ? edgeCost(G.edges[s.e], r, s.from, s.to, true) * (1 - (r.prog || 0)) : 0; }
      var oc = opt(c, p), op = p.inside ? null : opt(p, c);
      var lose = (!op || oc.score <= op.score) ? oc : op, win = lose === oc ? p : c;
      var mode = lose.altExtra + C.improveAbs < lose.wait ? 'reroute' : 'hold';
      var why = p.inside && lose === oc ? lab(p.r) + ' is already in the passage and clears it first'
        : (mode === 'reroute' ? 'a detour costs less than waiting' : 'waiting ≈' + Math.round(lose.wait) + ' s costs less than a detour') +
          (lose.x.r.hot ? '' : '; its cargo can wait') + '; booking time not used';
      return { loser: lose.x, winner: win, mode: mode, alt: lose.alt, altExtra: lose.altExtra, wait: lose.wait, why: why };
    }
    function minLedger() { var m = Infinity; for (var k in ledger) m = Math.min(m, ledger[k]); return isFinite(m) ? m : 0; }

    /* Crowd-Aware Sidewalk Management: no safe detour and the very next segment is severely congested →
       wait at a safe spot before it (never push into a dense crowd); released when a fresh report says it cleared */
    function crowdWait(r) {
      if (!C.crowdAware || (r.ins && r.ins.cmd === 'hold')) return false;
      var nx = r.route[r.ri + 1]; if (!nx || status(nx.e) !== 'congested' || G.edges[nx.e].cross || (r.prog || 0) < 0.4) return false;
      instruct(r, 'hold', { hold: { x: r.x, y: r.y }, holdLabel: 'safe spot before the crowd' }, eLabel(nx.e) + ' is too crowded for safe robot movement (' + seg[nx.e].crowd + ' people reported, count only) and there is no reasonable detour');
      if (!r.ins || r.ins.cmd !== 'hold') return false;   // hold suppressed (robot reported its waiting point unreachable)
      r.ins.crowdE = nx.e;
      emit('DECIDE', lab(r) + ' told to WAIT before ' + eLabel(nx.e) + ': severe pedestrian congestion, no safe detour. It resumes when robots report the sidewalk has cleared.', r.id,
        { robot: lab(r), co: r.coName, kind: 'decide', observed: seg[nx.e].crowd + ' people (aggregate count)', conflict: 'segment unsafe for robots', why: 'people first: robots never force through a crowd', status: 'crowd wait' });
      return true;
    }
    function rerouteCheck(r) {
      if (!r.route || !(r.ri >= 0) || !r.route[r.ri] || (r.ins && r.ins.cmd === 'hold') || r.inUnit) return;
      var urgent = r.route.slice(r.ri, r.ri + 2).some(function (q) { return status(q.e) === 'blocked'; });   // safety: a blocked path is never held back by the anti-flip-flop cooldown
      if (!urgent && t - r.lastReroute < C.cooldown) return;
      // the segment the robot is about to use is blocked (e.g. a silent robot on the crossing): re-plan from its start
      var cur = r.route[r.ri];
      if (cur && status(cur.e) === 'blocked' && (r.prog || 0) < 0.9 && seg[cur.e].src !== r.id && t - r.lastReroute > 2) {
        var alt0 = graphPath(G, cur.from, r.dest, function (e, a, b) { return e.id === cur.e ? Infinity : edgeCost(e, r, a, b, true); });
        if (alt0) {
          var why0 = eLabel(cur.e) + ' is blocked (' + seg[cur.e].blocked + '); robots must not rely on that path';
          emit('DECIDE', 'Blocked ahead: AI re-planned ' + lab(r) + ' before it enters ' + eLabel(cur.e) + ' (' + routeLabel(alt0.edges) + ').', r.id,
            { robot: lab(r), co: r.coName, kind: 'decide', observed: 'blocked: ' + seg[cur.e].blocked, conflict: 'next segment unusable', from: routeLabel(r.route.slice(r.ri)), to: routeLabel(alt0.edges), why: why0, status: 'reroute chosen' });
          instruct(r, 'reroute', { route: alt0.edges, from: r.edge, detour: true, fromCurrent: true }, why0);
        }
        return;
      }
      if (r.ri >= r.route.length - 1) return;
      var ahead = r.route.slice(r.ri + 1), bad = ahead.filter(function (s) { var st = status(s.e); return st === 'blocked' || st === 'congested'; });
      if (!bad.length && !r.detour) return;
      var from = r.route[r.ri].to, best = plan(from, r.dest, r, true);
      if (!best) { crowdWait(r); return; }
      var cur = 0; ahead.forEach(function (s) { cur += edgeCost(G.edges[s.e], r, s.from, s.to, true); });
      var gain = cur - best.cost, need = Math.max(C.improveAbs, C.improveRel * (isFinite(cur) ? cur : best.cost));
      if (!(gain > need)) { crowdWait(r); return; }
      var same = best.edges.length === ahead.length && best.edges.every(function (s, i) { return s.e === ahead[i].e; });
      if (same) { crowdWait(r); return; }
      var bs = bad[0], st = bs ? status(bs.e) : null, src = bs ? seg[bs.e].src : '';
      var srcR = src && R.get(src), back = !bad.length;
      var why = back ? 'the original path is clear again (saves ' + Math.round(gain) + ' s)'
        : eLabel(bs.e) + ' is ' + st + (seg[bs.e].blocked ? ' (' + seg[bs.e].blocked + ')' : ' (' + seg[bs.e].crowd + ' people reported)') + (srcR && srcR !== r ? ', reported by ' + lab(srcR) + '\'s sensors' : '');
      emit('DECIDE', (back ? 'Path clear again: ' : 'Congestion ahead: ') + 'AI identified a better route for ' + lab(r) + ' (' + routeLabel(best.edges) + (isFinite(gain) ? ', saves ' + Math.round(gain) + ' s' : '') + ').', r.id,
        { robot: lab(r), co: r.coName, kind: 'decide', observed: back ? 'segment reports cleared' : st + ' on ' + eLabel(bs.e), conflict: back ? '' : 'route passes a ' + st + ' segment', from: routeLabel(ahead), to: routeLabel(best.edges), why: why, status: 'reroute chosen' });
      instruct(r, 'reroute', { route: best.edges, from: r.edge, detour: !back }, why);
    }

    /* ---------- public API ---------- */
    return {
      cfg: C,
      tick: function (dt, snaps) { t += dt; sync(snaps); acc += dt; if (acc >= 0.25) { acc = 0; decide(); } },
      instruction: function (id) { var r = R.get(id); return r && r.ins; },
      ack: function (id, sq, accepted) {
        var r = R.get(id); if (!r || !r.ins || r.ins.seq !== sq || r.ins.acked) return;
        r.ins.acked = true; if (r.ins.cmd === 'go') return;
        emit('ACK', lab(r) + (accepted ? ' confirmed the ' + (r.ins.cmd === 'reroute' ? 'updated route.' : 'yield instruction.') : ' acknowledged but its firmware reports "override active".'), r.id,
          { robot: lab(r), co: r.coName, kind: 'ack', status: accepted ? 'confirmed' : 'acknowledged only' });
      },
      /* sensor observation from a robot: aggregate counts / obstacles only */
      observe: function (id, obs) {
        var r = R.get(id); if (!r || r.lost) return;
        (obs.crowd || []).forEach(function (cw) {
          var s = seg[cw.e]; if (!s) return; var before = status(cw.e);
          s.crowd = cw.n; s.crowdT = t; s.src = id;
          var after = status(cw.e);
          if (after !== before && (after === 'congested' || before === 'congested'))
            emit('OBSERVE', lab(r) + '\'s sensors report ' + eLabel(cw.e) + (after === 'congested' ? ' is congested (' + cw.n + ' people nearby, count only). Shared with all fleets.' : ' is moving again.'), id,
              { robot: lab(r), co: r.coName, kind: 'observe', observed: cw.n + ' people (aggregate count, no identities)', status: 'segment ' + after });
        });
        (obs.blocked || []).forEach(function (e) {
          var s = seg[e]; if (!s || s.blocked) return; s.blocked = 'obstacle'; s.blockedT = t; s.src = id;
          emit('OBSERVE', lab(r) + '\'s sensors detected an obstacle on ' + eLabel(e) + '. Segment marked blocked and shared with all fleets.', id,
            { robot: lab(r), co: r.coName, kind: 'observe', observed: 'obstacle shape on its route', status: 'segment blocked' });
        });
        (obs.clear || []).forEach(function (e) {
          var s = seg[e]; if (!s || s.blocked !== 'obstacle') return; s.blocked = null; s.blockedT = t;
          emit('OBSERVE', lab(r) + ' passed ' + eLabel(e) + ': no obstacle any more. Segment reopened.', id, { robot: lab(r), co: r.coName, kind: 'observe', status: 'segment reopened' });
        });
      },
      /* inspector / operator inputs */
      markBlocked: function (e, by) { if (seg[e]) { seg[e].blocked = by || 'inspector report'; seg[e].blockedT = t; seg[e].src = ''; } },
      clearBlocked: function (e) { if (seg[e]) seg[e].blocked = null; },
      clearFor: function (id) { Object.keys(seg).forEach(function (k) { if (seg[k].src === id && seg[k].blocked) seg[k].blocked = null; }); },
      review: function (id, why) { var r = R.get(id); if (!r) return false; r.lastReroute = -99; r.flagged = false; r.compliant = true; r.ins = null; rerouteCheck(r); return true; },
      holdRobot: function (id, uid, side, why) { var r = R.get(id); if (!r) return; var u = G.units[uid]; instruct(r, 'hold', { unit: uid, hold: u.pockets[side], holdLabel: u.pockets[side].label || 'pull-over pocket' }, why); },
      /* the robot adopted a (possibly re-planned) version of a reroute: judge compliance against what it actually adopted */
      adopt: function (id, sq, edges) { var r = R.get(id); if (r && r.ins && r.ins.seq === sq && edges && edges.length) { r.ins.route = edges; r.ins.from = r.edge; r.ins.t = t; } },   // still finishing its current segment is not disobedience
      /* the robot changed route by itself for safety/recovery: the previous instruction is superseded, not disobeyed */
      localReplan: function (id, edges, why) { var r = R.get(id); if (!r) return; if (r.ins && r.ins.cmd !== 'go' && !r.flagged) r.ins = null; r.lastReroute = t; },
      /* the robot's own sensors say the hold point can't be reached safely (obstacle in between): drop the hold, try other measures */
      holdUnreachable: function (id, why) { var r = R.get(id); if (!r) return; r.noHoldT = t + 20; if (r.ins && r.ins.cmd === 'hold') r.ins = null; r.lastReroute = t;
        emit('OBSERVE', lab(r) + ' cannot reach its waiting point safely (' + (why || 'obstacle in the way') + '). Grid drops the hold and lets it re-plan.', id, { robot: lab(r), co: r.coName, kind: 'observe', status: 'hold unreachable' }); },
      restore: function (id) { var r = R.get(id); if (r) { r.compliant = true; r.flagged = false; r.ins = null; } },
      forget: function (id) { R.delete(id); },
      status: status,
      seg: function () { return seg; },
      robots: function () { return Array.from(R.values()); },
      robot: function (id) { return R.get(id); },
      conflicts: function () { return conflicts; },
      ledger: function () { return ledger; },
      edgeLabel: eLabel,
      planCompany: function (from, to) { return plan(from, to, null, false); },   // a company's own shortest-route planner (no shared data)
      plan: function (from, to, avoidUnit) { return plan(from, to, null, true, avoidUnit); }
    };
  }

  root.createCoordinator = createCoordinator;
})(typeof globalThis !== 'undefined' ? globalThis : this);
