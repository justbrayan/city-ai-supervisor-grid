/* Shanghai Trust Protocol v6 — Protocol Testing scenes on the REAL West Nanjing Rd map.
 * Same runner, measurements and comparison as protest.js; only the schedule differs: every scene is built from real
 * places (a real 弄 lane, a real sidewalk segment, the busiest food street) chosen deterministically from the map data,
 * so a Without run and a With run start from identical conditions.
 * Places: realLanePair() — a narrow lane with a street segment before each end; ptCorridor() — the longest regular
 * sidewalk segment with a street before and after it (a robot route that must use it unless it reroutes).
 */
function ptCorridor(prefer) {   // a sidewalk segment (30–90 m) with a short street before and after it and a detour around it
  var G = REAL.G, PX = REAL.PX, cand = Object.keys(G.edges).filter(function (id) { var sg = REAL.segs[id]; return !sg.narrow && !sg.shared && sg.len > 30 * PX && sg.len < 90 * PX; })
    .sort(function (a, b) { return (prefer && prefer(b) ? 1 : 0) - (prefer && prefer(a) ? 1 : 0) || REAL.segs[b].len - REAL.segs[a].len || (a < b ? -1 : 1); });
  for (var i = 0; i < cand.length; i++) {
    var e = G.edges[cand[i]], near = function (n) { return G.adj[n].filter(function (x) { return x !== e.id && !G.edges[x].unit && G.edges[x].len > 10 * PX && G.edges[x].len < 70 * PX; }).sort()[0]; };
    var ua = near(e.a), ub = near(e.b); if (!ua || !ub) continue;
    var A = G.edges[ua].a === e.a ? G.edges[ua].b : G.edges[ua].a, B = G.edges[ub].a === e.b ? G.edges[ub].b : G.edges[ub].a;
    var alt = graphPath(G, A, B, function (q) { return q.id === e.id ? Infinity : q.len; }); if (!alt || alt.cost > 3.5 * (G.edges[ua].len + e.len + G.edges[ub].len)) continue;   // a reasonable detour must exist
    var fwd = [{ e: ua, from: A, to: e.a }, { e: e.id, from: e.a, to: e.b }, { e: ub, from: e.b, to: B }];
    return { e: e.id, A: A, B: B, seg: REAL.segs[e.id], ab: fwd, ba: fwd.slice().reverse().map(function (s) { return { e: s.e, from: s.to, to: s.from }; }) };
  }
  return null;
}
function ptGo2(c, dir, co) { return realSend(dir ? c.A : c.B, dir ? c.B : c.A, co, 'test destination', dir ? c.ab : c.ba); }   // through the corridor unless the Grid reroutes
function ptRealVan(c) {   // a delivery van parks across the corridor's sidewalk; its box is what "robots that reached the obstacle" measures
  var sg = c.seg, s = sg.len / 2, p = rsPoint(sg, s, true, sg.off), o = { e: c.e, s: s, fwd: true, x: p.x, y: p.y, until: simT + 999, where: sg.en || sg.name || sg.hw };
  REAL.obst.push(o); PTS.run.obst = { x: o.x - 3 * REAL.PX, y: o.y - 1.2 * REAL.PX, w: 6 * REAL.PX, h: 2.4 * REAL.PX };
  GRID.emit('EVENT', 'Test: a delivery van unloads across the sidewalk of ' + o.where + '.', null, { kind: 'event', status: 'active' });
  return o;
}
function ptOnSeg(r, e) { return r && REAL.robots.indexOf(r) >= 0 && r.route[r.ri] && r.route[r.ri].e === e; }
function ptFood() { var best = null, bc = -1, PX = REAL.PX; Object.keys(REAL.G.edges).forEach(function (e) { var sg = REAL.segs[e]; if (sg.narrow || sg.shared || sg.len < 25 * PX) return; var m = [(sg.pts[0][0] + sg.pts[sg.pts.length - 1][0]) / 2, (sg.pts[0][1] + sg.pts[sg.pts.length - 1][1]) / 2];
  var n = REAL.D.biz.filter(function (b) { return b[1] === 'food' && Math.hypot(b[4] * PX - m[0], b[5] * PX - m[1]) < 60 * PX; }).length; if (n > bc || (n === bc && e < best)) { bc = n; best = e; } }); return best; }

var RSCENE_DUR = 180;   // real distances: a scene needs a little longer than on the compact fictional street
var RSCENE = {
  conflict: function () { var lp = realLanePair(true);   /* a real lane with no reasonable way around (like the fictional stall passage): the Grid must make one robot wait and grant time slots */ return [ptAt(0, function () { realSendPair(lp).forEach(function (r) { if (!r) return; r.wait = 0; r.s = Math.max(0, REAL.segs[r.route[0].e].len - 8 * REAL.PX); realPlace(r); }); }) /* both 8 m from the lane: they meet inside unless the Grid intervenes */, ptAt(4, function () { var ab = realSendPair(lp); ab.forEach(function (r) { if (r) r.wait = (r.wait || 0); }); })]; },
  observe: function () { var c = ptCorridor(); return [ptAt(0, function () { ptRealVan(c); }), ptAt(0, function () { ptGo2(c, true, 'M'); }), ptAt(2, function () { ptGo2(c, true, 'E'); }), ptAt(4, function () { ptGo2(c, true, 'M'); }), ptAt(6, function () { ptGo2(c, true, 'E'); }), ptAt(8, function () { ptGo2(c, true, 'M'); }), ptAt(9, function () { ptGo2(c, false, 'E'); })]; },
  fair: function () { var lp = realLanePair(), o = []; for (var k = 0; k < 8; k++) (function (k) { o.push(ptAt(k * 7, function () { var west = k % 2 === 0, co = (k >> 1) % 2 ? 'E' : 'M'; realSend(west ? lp.ea : lp.eb, west ? lp.eb : lp.ea, co, 'lane test', realLaneRoute(lp, west)); })); })(k); return o; },
  headon: function () { var lp = realLanePair(), ra = realLaneRoute(lp, true), rb = realLaneRoute(lp, false);   // two robots per side step into the lane at the same moment: a head-on meeting is unavoidable
    return [ptAt(0, function () { realSend(lp.a, lp.eb, 'M', 'lane test A', ra.slice(1)); realSend(lp.b, lp.ea, 'E', 'lane test B', rb.slice(1)); }), ptAt(2, function () { realSend(lp.a, lp.eb, 'E', 'lane test A', ra.slice(1)); realSend(lp.b, lp.ea, 'M', 'lane test B', rb.slice(1)); })]; },
  comply: function () { var c = ptCorridor(); return [ptAt(0, function () { ptRealVan(c); }), ptAt(0, function () { ptGo2(c, true, 'M'); }), ptAt(2, function () { var r = ptGo2(c, true, 'E'); if (r) r.rogue = true; }), ptAt(4, function () { ptGo2(c, false, 'M'); })]; },
  lost: function () { var c = ptCorridor(); return [ptAt(0, function () { PTS.run.subject = ptGo2(c, true, 'E'); }), ptAt(4, function () { ptGo2(c, true, 'M'); }), ptAt(8, function () { ptGo2(c, true, 'E'); }),
    ptWhen(function () { return ptOnSeg(PTS.run.subject, c.e); }, function () { var r = PTS.run.subject; r.conn = false; r.discT = simT; PTS.run.faultT = simT; openIncident(r, 'offline', r.label + ' lost connection'); })]; },
  people: function () { var c = ptCorridor(function (x) { return REAL.segs[x].sw >= 3 * REAL.PX; }); /* a sidewalk wide enough for a robot and a person side by side */ return [ptAt(0, function () { for (var i = 0; i < 16; i++) { var p = realSpawnPed(c.e, c.seg.len * (.35 + i * .02), 70); p.side = i % 2 ? 1 : -1; realPedPos(p); } }),
    ptAt(1, function () { ptGo2(c, true, 'M'); }), ptAt(3, function () { ptGo2(c, false, 'E'); }), ptAt(6, function () { ptGo2(c, true, 'E'); })]; },
  stranded: function () { var c = ptCorridor(); return [ptAt(0, function () { PTS.run.subject = ptGo2(c, true, 'M'); }), ptAt(5, function () { ptGo2(c, true, 'E'); }), ptAt(9, function () { ptGo2(c, true, 'M'); }),
    ptWhen(function () { var r = PTS.run.subject; return ptOnSeg(r, c.e) && r.s > c.seg.len * .4; }, function () { var r = PTS.run.subject; r.fault = 'motor'; PTS.run.faultT = simT; GRID.emit('EVENT', 'Test: ' + r.label + '\'s drive motor fails on ' + (c.seg.en || c.seg.name) + '.', r.id, { kind: 'event', status: 'active' }); })]; },
  interfere: function () { var c = ptCorridor(); return [ptAt(0, function () { PTS.run.subject = ptGo2(c, true, 'M'); }), ptAt(1.5, function () { ptGo2(c, true, 'E'); }), ptAt(3, function () { ptGo2(c, false, 'M'); }),
    ptWhen(function () { var r = PTS.run.subject; return ptOnSeg(r, c.e) && r.s > c.seg.len * .4; }, function () { var r = PTS.run.subject; PTS.run.faultT = simT; var res = interferenceEvent(r); PTS.run.inc = res && res.inc; })]; },
  report: function () { var c = ptCorridor();   // a human report (the City Grid operator, from a resident's call) arrives before any robot has seen the van
    return [ptAt(0, function () { ptRealVan(c); }), ptAt(0, function () { ptGo2(c, true, 'M'); }), ptAt(2, function () { ptGo2(c, true, 'E'); }),
      ptAt(4, function () { var where = c.seg.en || c.seg.name || c.seg.hw;
        if (protocolOn()) { REAL.coord.markBlocked(c.e, 'operator report'); GRID.emit('REPORT', 'Operator report: a delivery van blocks the sidewalk of ' + where + '. Segment marked blocked (shared record, timestamped).', null, { kind: 'report', status: 'segment blocked, robots rerouted' }); PTS.run.record = 1; }
        else { GRID.emit('REPORT', 'Report: a van blocks the sidewalk of ' + where + '. No shared system: ticket sent to a company hotline only.', null, { kind: 'report', status: 'hotline only' }); PTS.run.record = 0; } }),
      ptAt(6, function () { ptGo2(c, true, 'M'); }), ptAt(8, function () { ptGo2(c, true, 'E'); })]; },
  crowd: function () { var e = ptFood(), c = ptCorridor(function (x) { return x === e; });   // the busiest food street if it qualifies, else the nearest corridor; the crowd stands on the corridor
    return [ptAt(0, function () { var sg = c.seg; for (var i = 0; i < 24; i++) { var p = realSpawnPed(c.e, sg.len * (.25 + Math.random() * .5), 55); p.side = Math.random() < .5 ? 1 : -1; p.jit = (Math.random() - .5) * 2 * REAL.PX; realPedPos(p); } PTS.run.crowd = 1;
        GRID.emit('EVENT', 'Test: busy period on ' + (sg.en || sg.name) + ' (about 24 people standing and walking slowly).', null, { kind: 'event', status: 'active' }); }),
      ptAt(1, function () { ptGo2(c, true, 'M'); }), ptAt(3, function () { ptGo2(c, false, 'E'); }), ptAt(6, function () { ptGo2(c, true, 'E'); }),
      ptAt(14, function () { realOrder(c.A, c.B, 'M', 'a building past the crowd'); }), ptAt(20, function () { realOrder(c.B, c.A, 'E', 'a building past the crowd'); })]; }
};

/* goals that need the real map's wording: on real streets a congested segment usually has a detour, so the crowd protocol may reroute instead of holding orders */
var PT_GOAL_REAL = { report: function (r) { return r.record === 'yes' && r.reroutes >= 1 && r.reachedObst === 0; }, crowd: function (r) { return r.crowdT < 8 && (r.held + r.reroutes + r.cwait) >= 1; },
  people: function (r) { return r.contacts === 0; } };   // real map: robots' own sensors keep people safe in both modes; the Grid's extra waits are not a failure

/* What each scene does at its real West Nanjing Rd place (shown in Protocol Testing instead of the fictional-district text) */
var RTEXT = {
  conflict: 'Two robots from opposite ends need the same real narrow lane (弄), one with no reasonable way around it, so only one fits at a time. ON: routes are registered, the Grid predicts the meeting, tells one robot to wait beside the lane entrance and grants it a time slot when the lane is clear. OFF: both enter and freeze head-on.',
  observe: 'A delivery van unloads across a real sidewalk segment with a detour around it, while six robots are routed through it. ON: the first robot that senses it reports it, the Grid marks the segment blocked and reroutes every robot heading that way. OFF: each robot finds the van with its own sensors and turns back alone.',
  fair: 'Eight robots of both companies arrive at a real narrow lane from both ends, 7 s apart. ON: whenever someone must give way, the Grid\'s fairness ledger makes the company that yielded less yield next, and a robot that has waited 20 s goes first. OFF: robots meet in the lane and stall.',
  headon: 'Two robots per side step into a real narrow lane at the same moment, so a head-on meeting is unavoidable. ON: the Grid backs one robot (and the queue behind it) out after 4 s. OFF: a 15 s stand-off, then one company\'s robot gives up.',
  comply: 'A van blocks a real sidewalk and the Grid reroutes robots around it. One Ele.me robot confirms the reroute but keeps its old route. ON: the Grid compares what it was told with what it does, flags the violation and its company takes over. OFF: nobody notices.',
  lost: 'An Ele.me robot loses its connection on a real sidewalk segment. ON: the Grid notices the silence, keeps the last known position (condition unknown), blocks the segment, reroutes approaching robots and escalates to the operator. OFF: nobody knows it is there.',
  people: 'Sixteen people stand and walk on a real sidewalk at least 3 m wide while robots pass from both ends. Both modes: robots yield to people with their own sensors and never touch anyone. ON: robots also report anonymous counts and the Grid can slow, hold or reroute them.',
  report: 'A delivery van blocks a real sidewalk and a human report reaches the City Grid operator before any robot has seen it. ON: the report becomes a shared, timestamped record; the Grid blocks the segment and reroutes robots. OFF: the report goes to a company hotline and no robot is told.',
  stranded: 'A Meituan robot\'s drive motor fails halfway along a real sidewalk segment. ON: the Grid detects the unexpected stop, blocks the segment, notifies the company and the operator, and recovery personnel walk there. OFF: robots queue behind it.',
  interfere: 'A passer-by knocks a robot over on a real sidewalk while other robots are close. ON: the robot reports impact and tilt, nearby robots independently corroborate, the Grid blocks the segment and the operator can dispatch recovery and a replacement delivery. OFF: only the company hears about it.',
  crowd: 'A busy period on the busiest real food street: about 24 people stand and walk slowly, robots approach from both ends and restaurants get orders past the crowd. ON: robots slow down, report anonymous counts, the Grid marks the sidewalk congested, reroutes or holds robots and holds new orders until it clears. OFF: robots keep arriving and wait among the people (their own sensors still stop them before anyone).'
};
