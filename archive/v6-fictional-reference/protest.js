/* Shanghai Trust Protocol v6 — Protocol Testing mode.
 * Pick a protocol, read what it does, run its scenario with the protocol OFF and ON from identical
 * conditions (same seed, same robots, same schedule), and compare what was actually measured.
 * Every number in the comparison comes from the simulation run (LW.stats, Grid events, incidents,
 * per-tick sampling here); nothing is pre-written. Tests whose protocol is only partly built say so.
 */
var PTS = { pid: 0, sel: null, cfg: '', run: null, res: {}, hist: {} };
var PM = {   // metric: label, unit, which direction is better
  delivered: ['Deliveries completed', '', 1], wait: ['Total robot waiting time', 's', -1], jam: ['Time with robots jammed', 's', -1], headOn: ['Head-on stop-and-go time (narrow units)', 's', -1],
  stuckMax: ['Most robots stuck at once', '', -1], predicted: ['Conflicts predicted in advance', '', 1], prevented: ['Conflicts prevented', '', 1], reroutes: ['Reroutes chosen by the Grid', '', 0],
  observed: ['Shared observations', '', 1], reachedObst: ['Robots that drove up to the obstacle', '', -1], violations: ['Instruction violations flagged', '', 1],
  yieldM: ['Times Meituan was told to yield', '', 0], yieldE: ['Times Ele.me was told to yield', '', 0], waitM: ['Meituan robots waiting time', 's', 0], waitE: ['Ele.me robots waiting time', 's', 0],
  minGap: ['Closest robot–person gap', 'm', 1], contacts: ['Robot–person contacts', '', -1],
  detect: ['Time until the problem was detected', 's', -1], notify: ['Time until the company was notified', 's', -1], warned: ['Approaching robots warned', '', 1],
  approached: ['Robots that came within 2 m of the incident', '', -1], resolved: ['Time until the street was clear', 's', -1], alerts: ['Inspector alerts sent', '', 0],
  corrob: ['Independent corroborations', '', 1], conf: ['Grid confidence at confirmation', '%', 1], record: ['Shared incident record', '', 1],
  conflicts: ['Robot conflicts (robots blocking each other > 1 s)', '', -1], pedObst: ['People who had to wait for a robot', '', -1], pedObstT: ['Time people spent waiting for robots', 's', -1],
  crowdT: ['Robot time moving inside dense crowds', 's', -1], held: ['Orders held by restaurants (route congested)', '', 0], resumed: ['Held orders dispatched once safe', '', 1], cwait: ['Robots told to wait before a crowd', '', 0],
  incDet: ['Incidents detected', '', 1], incRes: ['Incidents resolved', '', 1], incTot: ['Incidents that happened', '', 0] };
/* did the run avoid / fix the problem this test is about? (judged only from the measured values) */
var PT_GOAL = { conflict: function (r) { return r.headOn < 5; }, observe: function (r) { return r.jam < 15 && r.reachedObst <= 1; }, fair: function (r) { return r.jam < 40 && r.delivered >= 6; },
  headon: function (r) { return r.headOn < 5; }, comply: function (r) { return r.violations > 0; }, lost: function (r) { return r.detect != null && r.resolved != null; }, people: function (r) { return r.contacts === 0 && r.jam < 30; },
  report: function (r) { return r.reachedObst === 0; }, crowd: function (r) { return r.crowdT < 8 && r.held >= 1 && r.resumed >= 1; }, stranded: function (r) { return r.detect != null && r.resolved != null; }, interfere: function (r) { return r.corrob >= 1 && r.resolved != null; } };
/* the crowd: people standing outside the hotel / office tower (they leave after ~55 s), plus slow walkers; some step aside for robots (city.js) */
function ptCrowd() {
  var y = g.y1 + 60, n = 0;
  [1700, 1810, 1920].forEach(function (x) { n += spawnPedsAt(x, y, 7, { stay: 55 }); });
  n += spawnPedsAt(1780, y, 6, {});
  PTS.run.crowd = { x0: 1600, x1: 2020, y0: g.y1, y1: g.y1 + 200 };
  GRID.emit('EVENT', 'Test: busy period outside the hotel and office tower on the Wuding Rd south sidewalk (' + n + ' people).', null, { kind: 'event', status: 'active' });
}
function ptAt(t, f) { return { t: t, f: f }; }
function ptWhen(w, f) { return { when: w, f: f }; }
function ptVan(x, y) { var o = { x: x, y: y, w: 90, h: 64, t: 'works', tmp: 1 }; lvl.obst.push(o); PTS.run.obst = o; GRID.emit('EVENT', 'Test: a delivery van unloads inside the vendor-stall passage (temporary obstacle).', null, { kind: 'event', status: 'active' }); }
var PT_TESTS = [
  { id: 'conflict', name: 'Conflict Prediction and Yielding', status: 'impl', seed: 7, px: 560, dur: 110, clearWheel: true,
    explain: 'Four robots from two companies need the one-robot vendor-stall passage. ON: routes are registered, the Grid predicts who meets whom inside the passage and tells one robot to wait in a pull-over pocket until its slot. OFF: each company plans alone and they meet head-on.',
    sched: function () { return passageScene(); }, show: ['predicted', 'prevented', 'headOn', 'jam', 'wait', 'stuckMax', 'delivered'] },
  { id: 'observe', name: 'Shared Observations and Dynamic Rerouting', status: 'impl', seed: 21, px: 700, dur: 110,
    explain: 'A van unloads inside the passage. ON: the first robot that senses it reports it, the Grid marks the segment blocked and reroutes everyone heading that way before they arrive. OFF: every robot discovers the van itself and replans on the spot.',
    sched: function () { return [ptAt(0, function () { ptVan(1180, g.y0 - 70); }), ptAt(0, function () { deployRobot(nb('Hema'), 'M', nb('Building 7'), { hot: true }); }), ptAt(1.5, function () { deployRobot(nb('Lao Wang'), 'E', nb('Jing\'an Apart'), { hot: false }); }), ptAt(3, function () { deployRobot(nb('Jing\'an Apart'), 'M', nb('Lao Wang'), { hot: false }); }), ptAt(9, function () { deployRobot(nb('Building 7'), 'E', nb('Lao Wang'), { hot: false }); })]; },
    show: ['observed', 'reroutes', 'reachedObst', 'wait', 'jam', 'delivered'] },
  { id: 'fair', name: 'Fairness Between Companies', status: 'part', seed: 13, px: 700, dur: 170,
    note: 'The fairness ledger (who yielded last) decides ties. The 20 s "fair turn" hold exists in the code but has not been observed in a run yet.',
    explain: 'Robots of both companies keep arriving at the passage from both ends. ON: when a robot must yield, the Grid uses a fairness ledger so the same company is not always the one waiting. OFF: whoever pushes in first wins and the rest freeze.',
    sched: function () { var o = [], W = ['Lao Wang', 'Hema'], E = ['Jing\'an Apart', 'Building 7']; for (var k = 0; k < 8; k++) (function (k) { o.push(ptAt(k * 7, function () { var west = k % 2 === 0, co = (k >> 1) % 2 ? 'E' : 'M'; deployRobot(nb(west ? W[k % 4 >> 1] : E[k % 4 >> 1]), co, nb(west ? E[(k >> 1) % 2] : W[(k >> 1) % 2]), { hot: k % 3 === 0 }); })); })(k); return o; },
    show: ['yieldM', 'yieldE', 'waitM', 'waitE', 'jam', 'delivered'] },
  { id: 'headon', name: 'Head-On Recovery and Untangling', status: 'impl', seed: 5, px: 700, dur: 120,
    explain: 'Two robots per side enter the passage at the same moment, so a head-on meeting is unavoidable. ON: the Grid picks one robot to back out to a pocket, the queue behind it follows, and the others pass. OFF: stop–advance–freeze until a company operator steps in.',
    sched: function () { return [ptAt(0, function () { deployRobot(nb('Lao Wang'), 'M', nb('Jing\'an Apart'), { hot: true }); }), ptAt(0, function () { deployRobot(nb('Jing\'an Apart'), 'E', nb('Lao Wang'), { hot: true }); }), ptAt(2, function () { deployRobot(nb('Hema'), 'E', nb('Building 7'), { hot: false }); }), ptAt(2, function () { deployRobot(nb('Building 7'), 'M', nb('Hema'), { hot: false }); })]; },
    show: ['headOn', 'stuckMax', 'jam', 'wait', 'delivered'] },
  { id: 'comply', name: 'Compliance Monitoring', status: 'impl', seed: 21, px: 700, dur: 110,
    explain: 'A van blocks the passage and the Grid reroutes robots around it. One Ele.me robot confirms the reroute but keeps its old route. ON: the Grid compares position with the instruction, flags the violation and tells nearby robots to hold. OFF: there is no instruction to break and nobody notices.',
    sched: function () { return [ptAt(0, function () { ptVan(1180, g.y0 - 70); }), ptAt(0, function () { deployRobot(nb('Hema'), 'M', nb('Building 7'), { hot: true }); }), ptAt(1.5, function () { deployRobot(nb('Lao Wang'), 'E', nb('Jing\'an Apart'), { hot: false, rogue: true }); }), ptAt(3, function () { deployRobot(nb('Jing\'an Apart'), 'M', nb('Lao Wang'), { hot: false }); })]; },
    show: ['violations', 'reroutes', 'reachedObst', 'jam', 'delivered'] },
  { id: 'lost', name: 'Lost-Contact Handling and Escalation', status: 'impl', seed: 11, px: 1900, dur: 120,
    explain: 'An Ele.me robot loses its connection 12 s into its trip and safe-stops. ON: the Grid notices the silence within 1.5 s, keeps the last known position blocked, warns approaching robots and escalates after 30 s (operator, then a street marshal). OFF: nobody knows it is there until they run into it.',
    sched: function () { return [ptAt(0, function () { PTS.run.subject = deployRobot(nb('Hotel'), 'E', nb('Building 7'), { hot: false }); }), ptAt(4, function () { deployRobot(nb('Dumpling'), 'M', nb('Office Tower'), { hot: true }); }), ptAt(8, function () { deployRobot(nb('Hotel'), 'M', nb('Building 7'), { hot: false }); }),
      ptAt(12, function () { var r = PTS.run.subject; if (r && robots.indexOf(r) >= 0 && r.status !== 'done') { r.conn = false; r.discT = simT; PTS.run.faultT = simT; openIncident(r, 'offline', r.label + ' lost connection'); } })]; },
    show: ['detect', 'warned', 'resolved', 'stuckMax', 'wait', 'delivered'] },
  { id: 'people', name: 'People-First Safety', status: 'part', seed: 9, px: 700, dur: 100,
    note: 'Robots always yield to people locally (protocol ON or OFF). The Grid adds crowd-aware rerouting from anonymous counts; keep-clear zones exist only in the scripted demos.',
    explain: 'A crowd leaves the metro into the vendor-stall passage while four robots need it. Both modes: robots yield to people with their own sensors. ON: robots also report anonymous crowd counts, the segment turns congested and later robots are routed around it.',
    sched: function () { return passageScene().concat([ptAt(5, function () { spawnPedsAt(1200, g.y0 - 60, 14, { stay: 0 }); GRID.emit('EVENT', 'Test: a crowd fills the vendor-stall passage.', null, { kind: 'event' }); })]); },
    show: ['minGap', 'contacts', 'reroutes', 'wait', 'delivered'] },
  { id: 'report', name: 'Inspector Reporting and Accountability', status: 'impl', seed: 17, px: 700, dur: 100,
    note: 'The inspector\'s report is scripted here (at 4 s) so both runs get the same report at the same time.',
    explain: 'The inspector reports the van in the passage before any robot has seen it. ON: the report is a shared, timestamped record; the Grid blocks the segment and reroutes robots. OFF: the report goes to a company hotline and no robot is told.',
    sched: function () { return [ptAt(0, function () { ptVan(1180, g.y0 - 70); }), ptAt(0, function () { deployRobot(nb('Lao Wang'), 'M', nb('Building 7'), { hot: true }); }), ptAt(2, function () { deployRobot(nb('Hema'), 'E', nb('Jing\'an Apart'), { hot: false }); }),
      ptAt(4, function () { if (protocolOn()) { (LW.G.units.P1.edges || []).forEach(function (e) { LW.coord.markBlocked(e, 'inspector report'); }); GRID.emit('REPORT', 'Inspector: van blocking the vendor-stall passage. Segment marked blocked (shared record, timestamped).', null, { kind: 'report', status: 'segment blocked, robots rerouted' }); PTS.run.record = 1; } else { GRID.emit('REPORT', 'Inspector: van blocking the passage. No shared system: ticket sent to a company hotline only.', null, { kind: 'report', status: 'hotline only' }); PTS.run.record = 0; } }),
      ptAt(6, function () { deployRobot(nb('Jing\'an Apart'), 'M', nb('Lao Wang'), { hot: false }); })]; },
    show: ['record', 'reroutes', 'reachedObst', 'wait', 'delivered'] },
  { id: 'stranded', name: 'Stranded Robot Response', status: 'impl', seed: 7, px: 700, dur: 130,
    explain: 'A Meituan robot\'s drive motor fails inside the narrow passage. ON: the Grid checks it is not just waiting, marks the segment blocked, notifies Meituan and the inspector, warns approaching robots; remote diagnosis fails, a recovery crew removes it. OFF: other robots find it themselves and Meituan only notices from its own telemetry.',
    sched: function () { return passageScene().concat([ptWhen(function () { var r = robotNamed('M-01'); return r && inPassage(r) && r.x > 1050; }, function () { var r = robotNamed('M-01'); r.fault = 'motor'; PTS.run.faultT = simT; PTS.run.subject = r; GRID.emit('EVENT', 'Test: ' + r.label + '\'s drive motor fails inside the passage.', null, { kind: 'event' }); })]); },
    show: ['detect', 'notify', 'warned', 'approached', 'resolved', 'alerts', 'jam', 'delivered'] },
  { id: 'interfere', name: 'Physical Interference Response', status: 'impl', seed: 7, px: 700, dur: 110,
    explain: 'A passer-by knocks a Meituan robot over on Wuding Rd while other robots are close. ON: the robot reports impact, tilt and displacement; nearby robots corroborate with their own sensors; the Grid confirms (as suspected interference, nobody accused), blocks the spot, notifies company and inspector together and sends recovery. OFF: only Meituan\'s own alarm, late.',
    sched: function () { return passageScene().concat([ptWhen(function () { var r = robotNamed('M-01'); return r && r.x > 700 && r.x < 880; }, function () { var r = robotNamed('M-01'); PTS.run.faultT = simT; PTS.run.subject = r; var res = interferenceEvent(r); PTS.run.inc = res && res.inc; })]); },
    show: ['detect', 'corrob', 'conf', 'notify', 'approached', 'resolved', 'alerts', 'delivered'] },
  { id: 'crowd', name: 'Crowd-Aware Sidewalk Management', status: 'impl', seed: 31, px: 1800, dur: 130,
    explain: 'A busy period on the commercial Wuding Rd south sidewalk: about twenty people stand and walk slowly outside the hotel and the office tower, some step aside. Robots approach from both ends and two restaurants get orders for buildings inside the crowd. ON: robots slow down near people, report anonymous counts, the Grid marks the sidewalk highly congested, reroutes or holds robots before it, and restaurants hold the orders until the crowd clears, then dispatch them. OFF: every robot drives in and squeezes through, orders go out at once.',
    sched: function () { return [ptAt(0, function () { ptCrowd(); }), ptAt(0, function () { deployRobot(nb('Bakery'), 'M', nb('Residences'), { hot: true }); }), ptAt(1, function () { deployRobot(nb('Noodle Bar'), 'E', nb('Pharmacy 药房'), { hot: false }); }),
      ptAt(5, function () { deployRobot(nb('Bubble Tea'), 'E', nb('Fruit & Veg'), { hot: true }); }), ptAt(9, function () { deployRobot(nb('Fruit & Veg'), 'M', nb('Bakery'), { hot: false }); }),
      ptAt(14, function () { orderNew(nb('Bakery'), 'M', nb('Office Tower')); }), ptAt(20, function () { orderNew(nb('Noodle Bar'), 'E', nb('Hotel')); })]; },
    show: ['crowdT', 'contacts', 'minGap', 'cwait', 'reroutes', 'held', 'resumed', 'pedObstT', 'delivered'] },
  { id: 'weights', name: 'City Priority Weights', status: 'plan', explain: 'Planned: the city sets weights (schools, hospitals, rush hours) that the Grid uses when it chooses who yields. Not built yet, so there is nothing to test.' }];

function ptTest(id) { return PT_TESTS.filter(function (t) { return t.id === id; })[0]; }
function enterTest(id) {
  mode = 'test'; MS = null; TUT = null; CONT.on = false; hidePop(); EV.on = false; EV.active = []; EV.done = [];
  PTS.sel = id || null; PTS.cfg = '';   // step 1 always starts with a fresh choice
  PTS.run = null; loadLive({ protocol: true, crowd: 40 }); ptRealCity();   // a quiet, empty city until a test run starts
  setBodyMode(); renderLivePanel(true); renderMission(); intro('test');
}
function ptStart(id, on) {
  var T = ptTest(id); if (!T || T.status === 'plan') return;
  PTS.sel = id; closeDlg(); if (I) abortIncident();
  if (PTS.map === 'real') simT = 7200;   // real-map scenes always start at the same clock value: identical runs, whatever ran before
  loadLive({ seed: T.seed, protocol: on, px: T.px, crowd: 40, phase: PTS.phase || 0 }); var realRun = ptRealCity(); if (T.clearWheel && !realRun) clearPassageWheelchair(); EV.on = false; EV.active = []; EV.done = [];   // same seed + same signal phase → identical starting conditions
  PTS.run = { id: id, on: on, t0: simT, dur: T.dur, done: false, lastN: 0, cnt: {}, hist: [], m: { wait: 0, waitM: 0, waitE: 0, minGap: Infinity, contacts: 0, pairs: {}, near: {}, conf: {}, ped: {}, pedT: 0 } };
  PTS.run.sched = realRun ? RSCENE[id]() : T.sched(); PTS.run.map = realRun ? 'real' : 'fict'; if (realRun) PTS.run.dur = RSCENE_DUR;
  GRID.emit('SYSTEM', 'Protocol test "' + T.name + '" started with the protocol ' + (on ? 'ON' : 'OFF') + ' (seed ' + T.seed + ', ' + T.dur + ' s).', null, { kind: 'system' });
  renderProtoBtn(); renderLivePanel(true); renderMission();
}
function ptTick(dt) {
  var R = PTS.run; if (mode !== 'test' || !R || R.done || !LW) return;
  var el = simT - R.t0;
  R.sched = R.sched.filter(function (s) { if (s.when ? s.when() : el >= s.t) { s.f(); return false; } return true; });
  var m = R.m;
  robots.forEach(function (r) {
    if (!r.fleet || r.delay > 0 || r.status === 'done' || r.outT) return;
    if (r.bk && r.bk.fleet && r.blk > 1) m.conf[[r.id, r.bk.id].sort().join('-')] = 1;
    if (R.crowd && r.stillT === 0 && peds.filter(function (p) { return Math.hypot(p.x - r.x, p.y - r.y) < 75; }).length >= 4) m.crowdT = (m.crowdT || 0) + dt;
    if (r.stillT > 0.5) { m.wait += dt; if (r.co === 'M') m.waitM += dt; else m.waitE += dt; }
    if (R.obst && !m.near[r.id] && r.x > R.obst.x - 80 && r.x < R.obst.x + R.obst.w + 80 && r.y > R.obst.y - 70 && r.y < R.obst.y + R.obst.h + 70) m.near[r.id] = 1;
    ptPeds().forEach(function (p) { if (!p._pid) { p._pid = ++PTS.pid; p._seen = simT; } if (simT - p._seen < 1) return; var d = Math.hypot(p.x - r.x, p.y - r.y); if (d > 120) return; var gap = d - r.r - p.r; if (gap < m.minGap) m.minGap = gap; var k = r.id + ':' + p._pid; if (gap < 0 && !m.pairs[k]) { m.pairs[k] = 1; m.contacts++; } });
  });
  ptPeds().forEach(function (p) {   // people held up by a robot (waiting behind it, or blocked with a robot right there)
    if (!p._pid) { p._pid = ++PTS.pid; p._seen = simT; }
    var held = p.waitBot > 0.3 || p.waitT > 0.3 || (p.blk > 0.3 && robots.some(function (r) { return !(r.delay > 0) && Math.hypot(r.x - p.x, r.y - p.y) < r.r + p.r + 16; }));
    if (held) { m.pedT += dt; m.ped[p._pid] = 1; }
  });
  var E = GRID.events(); E.forEach(function (e) { if (e.n <= R.lastN) return; R.lastN = e.n; R.cnt[e.tag] = (R.cnt[e.tag] || 0) + 1;
    if (e.tag === 'INSTRUCT' && /^Yield/.test(e.text)) R.cnt['yield' + (e.x && e.x.co === 'Meituan' ? 'M' : 'E')] = (R.cnt['yield' + (e.x && e.x.co === 'Meituan' ? 'M' : 'E')] || 0) + 1;
    if (e.x && e.x.status === 'crowd wait') R.cnt.cwait = (R.cnt.cwait || 0) + 1;
    if (e.tag === 'DECIDE' && e.x && /reroute/.test(e.x.status || '')) R.cnt.rer = (R.cnt.rer || 0) + 1;
    if (e.tag === 'DISCONNECT' && R.detectT == null) { R.detectT = simT; R.warnedN = parseInt((e.x && e.x.status) || '0', 10) || 0; }
    if (['SYSTEM', 'DELIVERED'].indexOf(e.tag) < 0) R.hist.push({ s: Math.round(simT - R.t0), tag: e.tag, text: e.text }); });
  if (el >= R.dur) ptFinish();
}
function ptFinish() {
  var R = PTS.run; if (!R || R.done) return; R.done = true;
  var m = R.m, c = R.cnt, inc = liveIncidents().filter(function (i) { return i.flow && R.subject && i.robot === R.subject; })[0] || R.inc, f0 = R.faultT;
  var rel = function (t) { return t != null && f0 != null ? Math.round(t - f0) : null; };
  var lostInc = R.id === 'lost' && R.subject;
  var out = { delivered: LW.stats.delivered, wait: Math.round(m.wait), jam: Math.round(LW.stats.jamT), headOn: Math.round(LW.stats.headOnT), stuckMax: LW.stats.stuckMax,
    predicted: c.PREDICT || 0, prevented: c.PREVENTED || 0, reroutes: c.rer || 0, observed: c.OBSERVE || 0, reachedObst: Object.keys(m.near).length, violations: c.VIOLATION || 0,
    crowdT: Math.round(m.crowdT || 0), held: LW.stats.held || 0, resumed: LW.stats.resumed || 0, cwait: c.cwait || 0,
    yieldM: c.yieldM || 0, yieldE: c.yieldE || 0, waitM: Math.round(m.waitM), waitE: Math.round(m.waitE),
    minGap: m.minGap === Infinity ? null : Math.max(0, m.minGap / 30).toFixed(2) * 1, contacts: m.contacts, alerts: c.ALERT || 0,
    detect: lostInc ? (R.on && R.detectT != null ? rel(R.detectT) : null) : inc ? (inc.grid ? rel(inc.gridT) : null) : null,
    notify: inc && inc.company.notified ? rel(inc.company.notified) : null, warned: lostInc ? (R.on ? R.warnedN || 0 : 0) : inc ? (inc.warned || 0) : 0,
    approached: inc ? inc.approached : null, resolved: inc ? rel(inc.resT) : lostInc ? rel(R.subject.outT || null) : null,
    corrob: inc ? inc.evidence.filter(function (e) { return e.src !== inc.rname; }).length : null, conf: inc && inc.grid ? Math.round(inc.conf * 100) : null,
    record: R.record != null ? (R.record ? 'yes' : 'no') : null, simS: Math.round(simT - R.t0),
    conflicts: Object.keys(m.conf).length, pedObst: Object.keys(m.ped).length, pedObstT: Math.round(m.pedT) };
  var allInc = liveIncidents();
  out.incTot = allInc.length; out.incDet = allInc.filter(function (i) { return i.flow ? i.grid || (i.company.notified && i.company.notified <= simT) : !!i.alert; }).length; out.incRes = allInc.filter(function (i) { return !incOpen(i); }).length;
  var GL = R.map === 'real' && typeof PT_GOAL_REAL !== 'undefined' && PT_GOAL_REAL[R.id] ? PT_GOAL_REAL[R.id] : PT_GOAL[R.id]; out.goal = GL ? !!GL(out) : null;
  (PTS.res[R.id] = PTS.res[R.id] || {})[R.on ? 'on' : 'off'] = out;
  (PTS.hist[R.id] = PTS.hist[R.id] || {})[R.on ? 'on' : 'off'] = R.hist.slice(-60);
  GRID.emit('SYSTEM', 'Protocol test finished (' + (R.on ? 'ON' : 'OFF') + '). Results recorded.', null, { kind: 'system' });
  toast('✓ Test run finished (protocol ' + (R.on ? 'ON' : 'OFF') + '). Results are below the map.');
  renderLivePanel(true); renderMission();
}
/* run a test to the end without waiting (headless steps, chunked so the page stays responsive) */
function ptRunSync(id, on) { ptStart(id, on); var guard = 0; while (PTS.run && !PTS.run.done && guard++ < 20000) { sayQ.length = 0; modal = null; update(0.05); } return PTS.res[id] && PTS.res[id][on ? 'on' : 'off']; }
/* stop the running test now and leave an empty, quiet city (no robots, incidents, instructions or Grid history) */
function ptAbort(quiet) {
  var was = PTS.run && !PTS.run.done; PTS.run = null;
  loadLive({ protocol: true, crowd: 40 }); ptRealCity(); EV.on = false; EV.active = []; EV.done = [];
  if (was && !quiet) toast('■ Test stopped. Pick a configuration and press ▶ Run Scenario.');
  renderProtoBtn(); renderLivePanel(true); renderMission();
}
function fmtM(k, v) { if (v == null) return '<span class="small">—</span>'; var u = PM[k] ? PM[k][1] : ''; return v + (u ? ' ' + u : ''); }
function ptCompare(T, keys) {
  var r = PTS.res[T.id] || {}; keys = keys || T.show;
  if (!r.off && !r.on) return '<div class="small">No results yet. Run the test Without and With the protocol.</div>';
  return '<table class="mini ptt"><tr><th>Measured in this run</th><th>Without protocol</th><th>With protocol</th></tr>' + keys.map(function (k) {
    var a = r.off ? r.off[k] : null, b = r.on ? r.on[k] : null, d = PM[k][2], cls = '';
    if (typeof a === 'number' && typeof b === 'number' && d && a !== b) cls = (b - a) * d > 0 ? 'good' : 'bad';
    return '<tr><td>' + PM[k][0] + '</td><td>' + (r.off ? fmtM(k, a) : '<span class="small">not run</span>') + '</td><td class="' + cls + '">' + (r.on ? fmtM(k, b) : '<span class="small">not run</span>') + '</td></tr>'; }).join('') +
    '<tr><td class="small">Simulated time</td><td class="small">' + (r.off ? r.off.simS + ' s' : '') + '</td><td class="small">' + (r.on ? r.on.simS + ' s' : '') + '</td></tr></table>' +
    '<div class="small">Green / red on the ON column = better / worse than OFF for that measure. "—" = did not happen in that run (for example: never detected).</div>';
}
function ptHistory(T) {
  if (!T) return '';
  var h = PTS.hist[T.id] || {}, pick = PTS.run && PTS.run.id === T.id && !PTS.run.done ? PTS.run.hist : (h.on || h.off || []);
  var lab = PTS.run && PTS.run.id === T.id && !PTS.run.done ? 'live, protocol ' + (PTS.run.on ? 'ON' : 'OFF') : h.on ? 'last ON run' : h.off ? 'last OFF run' : '';
  if (!pick.length) return '<div class="small">No Grid decisions recorded yet' + (h.off && !h.on ? ' (the OFF run has no Grid: robots decide alone).' : '.') + '</div>';
  return '<div class="small">' + lab + '</div><div class="pth">' + pick.slice(-40).map(function (e) { return '<div><span class="ct">+' + e.s + ' s</span> <span class="cg" style="background:' + ((typeof CON_TAG !== 'undefined' && CON_TAG[e.tag] && CON_TAG[e.tag][1]) || '#475569') + '">' + e.tag + '</span> ' + e.text + '</div>'; }).join('') + '</div>';
}
var PT_CORE = ['conflicts', 'wait', 'pedObst', 'incDet', 'incRes', 'delivered'];
function ptStory(T, r, on) {   // plain-language summary built only from the measured values
  var s = [];
  s.push(r.conflicts ? 'Robots got in each other\'s way ' + r.conflicts + ' time(s)' + (r.headOn ? ', stuck head-on for ' + r.headOn + ' s' : '') + '.' : 'No robot blocked another robot.');
  if (on) s.push(r.predicted ? 'The Grid predicted ' + r.predicted + ' conflict(s) in advance and prevented ' + r.prevented + '.' : r.reroutes ? 'The Grid rerouted robots ' + r.reroutes + ' time(s).' : 'The Grid did not need to intervene in the robots\' routes.');
  else s.push('Without the protocol no robot knew another company\'s plan; each relied on its own sensors.');
  s.push('Robots waited ' + r.wait + ' s in total.');
  s.push(r.pedObst ? r.pedObst + ' pedestrian(s) had to wait for a robot (' + r.pedObstT + ' s in total).' : 'No pedestrian was held up by a robot.');
  if (r.incTot) s.push(r.incTot + ' incident(s): ' + r.incDet + ' detected, ' + r.incRes + ' resolved.');
  s.push(r.delivered + ' deliveries completed.');
  return s.join(' ');
}
function ptRunCard(T, r, on) {
  if (!r) return '';
  var v = r.goal == null ? '' : '<div class="ptv ' + (r.goal ? 'good' : 'bad') + '">' + (r.goal ? (on ? '✅ The intended problem was prevented or resolved.' : '✅ The problem did not cause trouble in this run.') : (on ? '⚠️ The intended problem was not fully prevented.' : '❌ The intended problem happened and was not resolved.')) + '</div>';
  return '<div class="ptrun ' + (on ? 'on' : 'off') + '"><div class="mt">' + (on ? '🛰 With protocol' : '⛔ Without protocol') + ' <span class="small">· ' + r.simS + ' s simulated</span></div>' + v +
    '<div style="font-size:13px;margin:4px 0">' + ptStory(T, r, on) + '</div><div class="ptk">' + PT_CORE.map(function (k) { return '<span><b>' + fmtM(k, r[k]) + '</b>' + PM[k][0] + '</span>'; }).join('') + '</div></div>';
}
function ptResults(T) {
  var r = PTS.res[T.id] || {}; if (!r.off && !r.on) return '<div class="small">No results yet. Choose a configuration and press ▶ Run Scenario.</div>';
  var keys = PT_CORE.concat(T.show.filter(function (k) { return PT_CORE.indexOf(k) < 0; }));
  return '<div class="ptruns">' + ptRunCard(T, r.off, false) + ptRunCard(T, r.on, true) + '</div>' + (r.off && r.on ? '<h2 style="margin-top:10px">Your two runs side by side (same seed, robots and schedule)</h2>' + ptCompare(T, keys) : '');
}
function renderTestPanel(el) {
  var T = ptTest(PTS.sel), st = { impl: ['Implemented', 'impl'], part: ['Partly implemented', 'part'], plan: ['Planned', 'plan'] };
  var cards = PT_TESTS.map(function (t, n) { var r = PTS.res[t.id] || {}; return '<button class="ptc' + (t.id === PTS.sel ? ' on' : '') + (t.status === 'plan' ? ' plan' : '') + '" data-pt="' + t.id + '"><span class="ptn">' + (n + 1) + '</span><b>' + t.name + '</b><span class="gst ' + st[t.status][1] + '">' + st[t.status][0] + '</span>' + (r.off || r.on ? '<span class="small">results: ' + (r.off ? 'without ✓ ' : '') + (r.on ? 'with ✓' : '') + '</span>' : '') + '</button>'; }).join('');
  var step2 = !T ? '' : T.status === 'plan' ? '<div class="ptstep"><h3 class="t">' + T.name + '</h3><div style="font-size:13.5px">' + T.explain + '</div></div>' :
    '<div class="ptstep"><div class="ptsn">2</div><div style="flex:1"><h3 class="t">' + T.name + ' <span class="gst ' + st[T.status][1] + '">' + st[T.status][0] + '</span></h3><div style="font-size:13.5px">' + T.explain + '</div>' + (T.note ? '<div class="small warn" style="margin-top:4px">' + T.note + '</div>' : '') +
    '<label class="ptcfg">Testing configuration <select id="ptCfg"><option value="" ' + (!PTS.cfg ? 'selected' : '') + '>Choose…</option><option value="off" ' + (PTS.cfg === 'off' ? 'selected' : '') + '>Without Protocol</option><option value="on" ' + (PTS.cfg === 'on' ? 'selected' : '') + '>With Protocol</option></select></label></div></div>' +
    '<div class="ptstep"><div class="ptsn">3</div><div style="flex:1"><button class="btn pri big" id="ptGo" ' + (PTS.cfg ? '' : 'disabled') + '>' + (PTS.run && !PTS.run.done && PTS.run.id === T.id ? '↻ Restart Scenario' : '▶ Run Scenario') + '</button> <button class="btn" id="ptStop" ' + (PTS.run && !PTS.run.done ? '' : 'disabled') + '>■ Stop</button> <span class="small" id="ptStat"></span>' +
    '<div class="small" style="margin-top:4px">To compare, run it once Without and once With the protocol: every run starts from identical conditions (same seed, robots, routes, traffic and events). You can switch protocol or restart at any time.</div></div></div>' +
    '<h2 style="margin-top:12px">Results</h2><div id="ptCmp">' + ptResults(T) + '</div><h2 style="margin-top:12px">Grid decision history</h2><div id="ptHist">' + ptHistory(T) + '</div>';
  el.innerHTML = '<div class="lp pt2">' + (typeof realAvailable === 'function' && realAvailable() ? '<div class="lprow"><span class="sblab">🗺 Map</span><button class="opt' + (PTS.map === 'real' ? ' on' : '') + '" data-ptmap="real">West Nanjing Rd (real)</button><button class="opt' + (PTS.map === 'real' ? '' : ' on') + '" data-ptmap="fict">Fictional district</button>' + (PTS.map === 'real' ? '<span class="small">Scenes run at real places (a 弄 lane, a West Nanjing Rd sidewalk, the Wujiang Rd food street). Results are kept separately per map.</span>' : '') + '</div>' : '') + '<div class="ptstep"><div class="ptsn">1</div><div style="flex:1"><b>Select a protocol to test</b><div class="ptcards">' + cards + '</div></div></div>' + step2 + '</div>';
}
function ptGo() {   // always allowed: a running test is simply replaced (ptStart reloads the city from the scenario seed)
  if (!PTS.sel || !PTS.cfg || (ptTest(PTS.sel) || {}).status === 'plan') return;
  if (PTS.map === 'real' && !(typeof RSCENE !== 'undefined' && RSCENE[PTS.sel])) { toast('This protocol has no real-map scene yet: switch the map to the fictional district to run it.'); return; }
  ptStart(PTS.sel, PTS.cfg === 'on');
}
function ptPick(id) {   // choosing another protocol abandons the running test at once
  if (PTS.sel === id) return;
  if (PTS.run && !PTS.run.done) ptAbort(true), toast('Previous test stopped. Choose a configuration for the new protocol.');
  PTS.sel = id; PTS.cfg = ''; renderLivePanel(true); renderMission();
}
function ptStatusText() {
  var R = PTS.run; if (!R) return PTS.sel ? (PTS.cfg ? 'Ready.' : 'Choose a configuration.') : 'Select a protocol.';
  if (R.done) return 'Last run: protocol ' + (R.on ? 'ON' : 'OFF') + ', finished.';
  return '▶ Running with protocol ' + (R.on ? 'ON' : 'OFF') + ': ' + Math.round(simT - R.t0) + ' / ' + R.dur + ' s';
}
function ptRefresh() {
  if (mode !== 'test') return;
  var s = $('ptStat'); if (s) s.textContent = ptStatusText();
  var g2 = $('ptGo'), running = !!(PTS.run && !PTS.run.done); if (g2) { g2.disabled = !PTS.cfg; var lb = running && PTS.run.id === PTS.sel ? '↻ Restart Scenario' : '▶ Run Scenario'; if (g2.textContent !== lb) g2.textContent = lb; }
  var sp = $('ptStop'); if (sp) sp.disabled = !running;
  var h = $('ptHist'), T = ptTest(PTS.sel); if (h && T && PTS.run && !PTS.run.done && PTS.run.id === T.id) { var html = ptHistory(T); if (h._h !== html) { h._h = html; h.innerHTML = html; } }
}

/* ---------- real-map Protocol Testing (scenes in realtests.js) ---------- */
PTS.resF = PTS.res; PTS.resR = {}; PTS.map = 'real'; PTS.res = PTS.resR;   // real map is the default; results are kept per map
function ptRealCity() { if (PTS.map !== 'real' || typeof realInit !== 'function' || !realAvailable()) return false; realInit(); REAL.auto = false; return true; }   // no automatic deliveries in a controlled scene
function ptPeds() { return typeof REAL !== 'undefined' && REAL.on ? REAL.peds : peds; }
function ptSetMap(m) { if (PTS.map === m) return; PTS.map = m; PTS.res = m === 'real' ? PTS.resR : PTS.resF; ptAbort(true); if (m === 'real') fitMap(); }
