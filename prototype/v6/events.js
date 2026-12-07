/* Shanghai Trust Protocol v6 — Live Map events (random + forced).
 * Random events are rate-limited: at most one active random event, a cooldown
 * between them, and hard caps on robots/pedestrians, so the street stays readable.
 */
var EVT = {
  crowd: { label: 'Pedestrian surge', desc: 'A crowd leaves the metro and fills a sidewalk for ~35 s.', p: 30, run: function () {
    var top = Math.random() < .6, x = top ? 1000 + Math.random() * 400 : 300 + Math.random() * 1600;
    var n = spawnPedsAt(x, top ? g.y0 - 60 : g.y1 + 120, 14, { stay: 0 });
    return { where: top ? 'the vendor-stall passage' : 'the south sidewalk', until: simT + 35, n: n };
  } },
  congest: { label: 'Sidewalk congestion', desc: 'A queue forms at a stall and stands still for ~40 s.', p: 25, run: function () {
    var x = 1080 + Math.random() * 260, n = spawnPedsAt(x, g.y0 - 52, 9, { stay: 40 });
    return { where: 'the vendor-stall passage', until: simT + 40, n: n };
  } },
  obstacle: { label: 'Temporary obstacle', desc: 'A delivery van unloads boxes across a sidewalk for ~45 s.', p: 25, run: function () {
    var top = Math.random() < .65, x = top ? 1120 + Math.random() * 180 : 400 + Math.random() * 1500;
    var o = { x: x, y: top ? g.y0 - 70 : g.y1 + 40, w: 90, h: top ? 64 : 120, t: 'works', tmp: 1 };
    lvl.obst.push(o);
    return { where: top ? 'the vendor-stall passage' : 'the south sidewalk', until: simT + 45, obst: o };
  }, end: function (ev) { lvl.obst = lvl.obst.filter(function (o) { return o !== ev.obst; }); } },
  converge: { label: 'Robots converge on a narrow lane', desc: 'Orders from both ends route several robots through a 1-robot lane (弄) at once.', p: 30, run: function () {
    var W = LW.B.filter(function (b) { return isStore(b) && b.row === 'A' && b.cx < 900; }), E = LW.B.filter(function (b) { return b.door && b.row === 'A' && b.cx > 1500 && b.cx < 2400; });
    var out = [];
    out = out.concat(deployMany(W[Math.floor(Math.random() * W.length)], 'M', 1, E[E.length - 1]));
    out = out.concat(deployMany(E[Math.floor(Math.random() * E.length)], 'E', 1, W[0]));
    out = out.concat(deployMany(W[0], 'E', 1, E[Math.floor(Math.random() * E.length)]));
    return { where: 'the vendor-stall passage', until: simT + 50, robots: out };
  } },
  demand: { label: 'Demand spike', desc: 'A lunch rush sends several robots to one building.', p: 20, run: function () {
    var D = LW.B.filter(function (b) { return b.door; }), S = LW.B.filter(isStore), dest = D[Math.floor(Math.random() * D.length)], out = [];
    for (var i = 0; i < 3; i++) { var from = S[Math.floor(Math.random() * S.length)]; if (from === dest) continue; var r = deployRobot(from, i % 2 ? 'E' : 'M', dest); if (r) { r.delay = i * 1.5; out.push(r); } }
    return { where: dest.name, until: simT + 50, robots: out };
  } },
  disconnect: { label: 'Robot loses connection', desc: 'A robot drops off the network and safe-stops where it is.', p: 15, run: function () {
    var r = pickRobot(function (q) { return onRamp(q) || (q.y > g.y0 && q.y < g.y1); }) || pickRobot();
    if (!r) return null;
    r.conn = false; r.discT = simT; openIncident(r, 'offline', r.label + ' lost connection' + (onRamp(r) ? ' on a curb ramp' : ''));
    return { where: r.label, robot: r, until: simT + 999 };
  } },
  stuck: { label: 'Robot gets stuck', desc: 'A robot\'s navigation faults: it stops although its path is clear.', p: 10, run: function () {
    var r = pickRobot(); if (!r) return null;
    r.fault = 'stuck'; openIncident(r, 'stuck', r.label + ' stopped although its path is clear');
    return { where: r.label, robot: r, until: simT + 999 };
  } },
  rogue: { label: 'Robot ignores Grid instructions', desc: 'One robot\'s firmware confirms instructions but doesn\'t follow them.', p: 10, run: function () {
    var r = pickRobot(function (q) { return !q.rogue; }); if (!r) return null;
    r.rogue = true; return { where: r.label, robot: r, until: simT + 60 };
  } },
  motor: { label: 'Robot breaks down (stranded)', desc: 'A robot\'s drive motor fails where it stands: it obstructs the path until people move it (Stranded Robot Response).', p: 15, run: function () { return motorFault(); } },
  interference: { label: 'Robot knocked over (interference)', desc: 'An angry passer-by kicks a robot over or pushes it toward the curb (Physical Interference Response).', p: 15, run: function () { return interferenceEvent(); } }
};
/* Inspector mode: the city keeps producing incidents for the inspector (robots + streets, never people) */
var INSP_EV = { crowd: 1, congest: 1, obstacle: 1, converge: 1, demand: 0, disconnect: 1, stuck: 1, rogue: 1, motor: 1, interference: 1 };
var EV = { on: false, rate: 40, enabled: {}, active: [], done: [], next: 25, seq: 0 };
/* Sandbox default (2026-12-02): every event type in EVT enabled and random events on. Called at the start of every Free Roam / Sandbox session. */
function evDefaults() { EV.on = true; EV.enabled = {}; Object.keys(EVT).forEach(function (k) { EV.enabled[k] = 1; }); EV.active = []; EV.done = []; }
evDefaults(); EV.on = false;   // until a Sandbox session starts

function pickRobot(f) {
  var c = robots.filter(function (r) { return r.fleet && r.conn && r.status !== 'done' && !(r.delay > 0) && !r.fault && !r.manual && !r.opCtl && !r.crew && r.life !== 'returning' && !LW.incidents.some(function (i) { return i.robot === r && (i.flow ? i.stage !== 'resolved' && i.stage !== 'verified' : i.status === 'open'); }) && (!f || f(r)); });
  return c.length ? c[Math.floor(Math.random() * c.length)] : null;
}
function spawnPedsAt(x, y, n, opts) {   // n people on the sidewalk at (x, y) — never in a building, road or obstacle
  opts = opts || {}; var w = walkAt(x, y) || CITY.walk[y < g.y0 ? 'wudingN' : 'wudingS'], made = 0;
  for (var i = 0; i < n * 2 && made < n && peds.length < LIM.peds; i++) {
    var p = placePed(w, (w.axis === 'x' ? x : y) + (Math.random() - .5) * 120);
    if (p) { made++; p.spawned = 1; if (opts.stay) p.stay = simT + opts.stay * (0.8 + Math.random() * .4); }
  }
  return made;
}
function fireEvent(key, random) {
  var d = EVT[key]; if (!d || !LW) return null;
  // real map: geography-specific events use real places
  var res = typeof REAL !== 'undefined' && REAL.on && REAL_EVT[key] ? REAL_EVT[key]() : d.run();
  if (!res) { toast('Can\'t trigger "' + d.label + '" right now (needs a moving robot).'); return null; }
  var ev = { id: ++EV.seq, key: key, label: d.label, random: !!random, t0: simT, at: cmin(), res: res };
  EV.active.push(ev);
  GRID.emit('EVENT', (random ? 'Random event: ' : 'Forced event: ') + d.label + ' at ' + res.where + '.', null, { kind: 'event', observed: d.desc, status: 'active' });
  return ev;
}
function eventsTick(dt) {
  if (!LW) return;
  EV.active = EV.active.filter(function (ev) {
    var over = simT > ev.res.until || (ev.res.robot && (robots.indexOf(ev.res.robot) < 0 || (ev.key === 'disconnect' && ev.res.robot.outT) || (ev.key === 'stuck' && !ev.res.robot.fault) || (ev.key === 'rogue' && !ev.res.robot.rogue) || (ev.key === 'motor' && !ev.res.robot.fault) || (ev.key === 'interference' && !ev.res.robot.tipped)));
    if (over) { var d = EVT[ev.key]; if (d.end) d.end(ev); ev.t1 = simT; EV.done.unshift(ev); if (EV.done.length > 12) EV.done.pop(); }
    return !over;
  });
  peds.forEach(function (p) { if (p.spawned && !p.stay && peds.length > LIM.peds * .7 && Math.random() < dt * .02) p.gone = 1; });
  peds = peds.filter(function (p) { return !p.gone; });
  var insp = (mode === 'inspect' || mode === 'live') && typeof CONT !== 'undefined' && CONT.on;   // continuous city (Free Roam / Operator; Inspector shift kept for scripted runs)
  if (!EV.on || !(mode === 'live' || insp)) return;
  EV.next -= dt;
  if (EV.next > 0 || EV.active.some(function (e) { return e.random; })) return;
  EV.next = 20 + Math.random() * 15;
  if (Math.random() * 100 > EV.rate) return;
  var en = mode === 'inspect' ? INSP_EV : EV.enabled, keys = Object.keys(EVT).filter(function (k) { return en[k]; }), tot = 0;
  keys.forEach(function (k) { tot += EVT[k].p; });
  var u = Math.random() * tot;
  for (var i = 0; i < keys.length; i++) { u -= EVT[keys[i]].p; if (u <= 0) { fireEvent(keys[i], true); break; } }
}
/* incidents = things an inspector should look at (open → resolved → verified) */
function openIncident(r, kind, text) {
  if (LW.incidents.some(function (i) { return i.robot === r && i.kind === kind && i.status !== 'verified'; })) return;
  LW.incidents.push({ id: ++EV.seq, robot: r, kind: kind, text: text, t0: simT, status: 'open', rname: r.label, coName: r.coName, x: r.x, y: r.y, where: typeof placeWord === 'function' ? placeWord(r) : 'sidewalk', alert: protocolOn() ? { t: simT, ack: false } : null, company: {}, evidence: [], log: [], segs: [] });
}
