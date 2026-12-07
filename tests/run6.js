/* Headless harness for v6 (based on run51.js).
 * Runs under Node ≥18:            node tests/run6.js [prototype/v6]
 * or macOS JavaScriptCore (no install):
 *   /System/Library/Frameworks/JavaScriptCore.framework/Versions/Current/Helpers/jsc tests/run6.js -- [prototype/v6]
 * Run from the repo root. Exits non-zero (Node) / prints FAIL lines if a check fails.
 */
var G = globalThis, isNode = typeof require === 'function';
if (!G.console) G.console = { log: function () { print(Array.prototype.join.call(arguments, ' ')); } };
var args = isNode ? process.argv.slice(2) : (typeof scriptArgs !== 'undefined' ? scriptArgs : (typeof arguments !== 'undefined' ? Array.prototype.slice.call(arguments) : []));
var dir = (args[0] || (isNode ? __dirname + '/../prototype/v6' : 'prototype/v6')).replace(/\/$/, '');
var read = function (p) { return isNode ? require('fs').readFileSync(p, 'utf8') : readFile(p); };
var html = read(dir + '/index.html');
var fails = 0; function check(ok, msg) { if (!ok) { fails++; console.log('FAIL', msg); } }

var els = {};
function el() { return { style: {}, classList: { add() {}, remove() {}, toggle() {} }, children: [], dataset: {}, textContent: '', innerHTML: '', value: '', addEventListener() {}, focus() {}, click() {}, querySelector() { return el(); }, getContext() { return new Proxy({}, { get: (t, k) => k === 'measureText' ? () => ({ width: 10 }) : (() => {}), set: () => true }); }, getBoundingClientRect() { return { left: 0, top: 0, width: 1280, height: 720 }; } }; }
G.document = { getElementById: id => els[id] || (els[id] = el()), querySelectorAll: () => [], querySelector: () => null, body: el(), createElement: () => el() };
G.setTimeout = G.setTimeout || function () { return 0; }; G.clearTimeout = G.clearTimeout || function () {}; G.window = { devicePixelRatio: 1, addEventListener() {} }; G.performance = { now: () => 0 }; G.requestAnimationFrame = () => {}; G.navigator = {};

check(html.indexOf('<script src="grid.js"></script>') >= 0, 'index.html loads grid.js');
// classic <script> files share one global scope in the browser; concatenate them so they do here too
var mods = (html.match(/<script src="([^"]+)"><\/script>/g) || []).map(t => t.match(/src="([^"]+)"/)[1]);
check(mods.length >= 8, 'index.html loads the v6 modules');
var src = mods.map(m => read(dir + '/' + m)).join('\n;\n') + '\n;\n' + html.split('<script>')[1].split('</script>')[0];
src += ';globalThis.T={startLevel,loadLevel,startIncident,update,draw,get I(){return I},act,openQR,closeQR,results,get lvl(){return lvl},get lvDone(){return lvDone},get errand(){return errand},set modal(v){modal=v},get sayQ(){return sayQ},get player(){return player},stopPos,get simT(){return simT},cmin,fmt,get robots(){return robots},get peds(){return peds},get npcs(){return npcs},setWalk(p){walkTo={x:p.x,y:p.y}},set unlocked(v){unlocked=v},set mode(v){mode=v},get mode(){return mode},set walkTo(v){walkTo=v},get walkTo(){return walkTo},get ALL(){return ALL},pickScenario,setTime,get sbScn(){return sbScn},rushInfo,GRID,gridOn,get g(){return g},get CITY(){return CITY},get cars(){return cars},sigV,sigMain,LIVE,startPlacing,stopPlacing,storeMenu,deployPeople,peopleSpots,walkAt,cityInBld,cityRoadAt,GUIDE,liveClick,get SC(){return SC},enterInspect,enterLive,get MS(){return MS},get LW(){return LW},selectRobot,inspAct,setProtocol,fireEvent,EV,robotNamed,truth,MRES,set view(v){view=v},get view(){return view},protocolOn,LIM,MISSIONS,inPassage,get modal(){return modal},seedRandom,robotOK,inObstX:inObst,inBldX:inBld,get keys(){return keys},get cam(){return cam},zoomBy,panBy,fitMap,recenter,fitZoom,switchView,gridPanTick,spotAt,isStore,walkSig,crossAt,get ruleHint(){return ruleHint},ZB,addNpc,kill,pedOK,blockerAt2:blockerAt,inMain,inVroad,deployRobot,inBike,setKey(k,v){keys[k]=v;},enterTest,ptRunSync,PTS,PT_TESTS,startTutorial,endTutorial,get TUT(){return TUT},CONT,incAct,incById,interferenceEvent,motorFault,gridAlerts,liveIncidents,INC_CFG,blockerAt,renderLivePanel,renderInspPanel,refreshInsp,INSP_EV,get MS(){return MS},renderIncCard,renderAlerts,get player(){return player},INC_STAGES,placePed,ptStart,markers,markerState,ptGo,ptPick,ptAbort,clearPassageWheelchair,selectRobot,closeInspPopup,renderTestPanel,PT,CONT_:CONT,storeRotation};';
eval(src); T.unlocked = 6;
var DEFAULT_MAP = { roam: SBX.map, test: PTS.map, realOn: !!(REAL && REAL.on) };   // what a fresh page opens on
SBX.map = 'fict'; PTS.map = 'fict'; PTS.res = PTS.resF;   // the older checks were written for the fictional district; real-map checks switch explicitly
/* Free Roam (2026-11-25) keeps restaurants delivering; older checks were written for the quiet sandbox city:
   T.enterLive keeps that setup (same 6 robots, no continuous deliveries, 40 % event rate). C-series checks use the real Free Roam. */
(function () { var orig = T.enterLive; T.enterLive = function (seed, q) { orig(seed, true); T.CONT.on = false; T.EV.rate = 40; T.EV.next = 30; }; })();

/* ---- Grid invariants, sampled every step ---- */
var S = { steps: 0, unreg: 0, capViol: 0, dirViol: 0, holds: 0, maxHeldT: 0 };
var heldFor = {};
function gridCheck() {
  S.steps++;
  var ids = new Set(T.GRID.registered().map(r => r.id));
  T.robots.forEach(r => { if (r._seen && !ids.has(r.id)) S.unreg++; r._seen = 1; });
  var on = T.gridOn();
  T.robots.forEach(r => { var p = r._govPrev; r._govPrev = on && r.amb; r._govWas = p; });
  if (!on) return;
  T.GRID.zones().forEach(z => {
    var gov = T.robots.filter(r => {
      var inside = r.amb && r.x >= z.x0 && r.x <= z.x1 && r.y >= z.y0 && r.y <= z.y1;
      r._zin = r._zin || {};
      if (!inside) { delete r._zin[z.id]; return false; }
      if (!(z.id in r._zin)) r._zin[z.id] = !!r._govWas;   // was it governed when it entered?
      return r._zin[z.id];                                   // robots that entered while the Grid was off don't count
    });
    if (gov.length > T.GRID.RULES.cornerCap) S.capViol++;
    var dirs = new Set(gov.map(r => { var e = r.path[r.path.length - 1], dx = e ? e.x - r.x : 0; return Math.abs(dx) > 40 ? Math.sign(dx) : 0; }).filter(d => d));   // ignore robots jostling at their despawn point (L6 endpoint sits in a zone)   // same 20 px dead-band as gridSnap()
    if (dirs.size > 1) S.dirViol++;
  });
  T.robots.forEach(r => {
    if (r.amb && T.GRID.instruction(r.id).cmd === 'hold') { heldFor[r.id] = (heldFor[r.id] || 0) + 0.05; S.maxHeldT = Math.max(S.maxHeldT, heldFor[r.id]); }
  });
}
function step() { T.sayQ.length = 0; T.modal = null; T.update(0.05); gridCheck(); }

function overlaps() { var c = 0, A = T.ALL; for (var i = 0; i < A.length; i++) for (var j = i + 1; j < A.length; j++) { var a = A[i], b = A[j]; if (a.pair === b || a.ghost || b.ghost) continue; if (Math.hypot(a.x - b.x, a.y - b.y) < a.r + b.r - 6) c++; } return c; }
function play(n, acts, maxK) {
  T.startLevel(n, true); var k = 0, done = false, ov = 0, maxOv = 0;
  while (!T.lvDone && k < (maxK || 20000)) {
    step(); if (k % 60 == 0) { T.draw(); var o = overlaps(); ov += o; maxOv = Math.max(maxOv, o); } k++;
    if (acts && !done && T.I && T.I.key === 'disc' && T.I.f.discT0 && T.simT - T.I.f.discT0 > 4) { done = true; T.openQR(T.I.a.B); for (var a of acts) T.act(a); T.closeQR(); }
    if (k % 300 == 0) { var st = T.lvl.stops[T.errand.i]; if (st) { var p = T.stopPos(st); T.player.x = p.x - 30; T.player.y = p.y; T.setWalk(p); } }
  }
  if (T.lvDone) document.getElementById('dSkip').onclick && document.getElementById('dSkip').onclick();
  var r = T.results['L' + n];
  check(T.lvDone, 'L' + n + ' completes');
  console.log('L' + n, 'done', T.lvDone, 'steps', k, T.fmt(T.cmin()), '|', r && r.main && r.main.outcome, '| ramp', r && r.main && r.main.ramp, '|', r && r.main && r.main.recourse, '| overlap samples', ov, 'max', maxOv, '| grid events', T.GRID.events().length);
}

// v5 scripted demos removed from v6 (2026-11-25)

/* ================= v6 live modes ================= */
function lstep(n) { for (var i = 0; i < n; i++) { T.sayQ.length = 0; T.modal = null; T.update(0.05); if (i % 6 === 0) T.draw(); } }
function evs(tag, re) { return T.GRID.events().filter(e => e.tag === tag && (!re || re.test(e.text))); }
function goTo(r) { T.player.x = r.x + (r.x > 1200 ? -60 : 60); T.player.y = r.y < T.g.y0 ? T.g.y0 - 150 : r.y; }
function iact(r, a, finding) { if (finding) document.getElementById('finding').value = finding; goTo(r); T.selectRobot(r); T.inspAct(a); return T.LW.reply; }
function runMission(id, policy, maxS) {
  T.enterInspect(id); var steps = 0, max = (maxS || 240) * 20;
  while (!T.MS.done && steps < max) { lstep(10); steps += 10; policy(steps * 0.05); }
  var m = T.MS.metrics || {};
  if (!T.MS.done) T.robots.filter(r => r.fleet && r.status !== 'done' && !r.outT).forEach(r => { console.log('   path0', JSON.stringify(r.path.slice(0,3).map(p=>[Math.round(p.x),Math.round(p.y),p.ei])), 'robotOK here', T.robotOK(r.x, r.y), 'bk', r.bk && r.bk.kind, 'blk', r.blk && r.blk.toFixed(1), 'headOnT', r.headOnT, 'tries', r.tries); console.log('   unsettled', r.name, Math.round(r.x), Math.round(r.y), r.ov && r.ov[0], 'curIns', !!r.curIns, 'stuck', r.stuck, 'inP', T.inPassage(r), 'route', r.route.slice(r.ri).map(q => q.e).join(',')); });
  console.log('Mission', id, T.MS.done ? 'COMPLETE' : 'NOT complete (step ' + T.MS.i + '/' + T.MS.m.steps.length + ': ' + (T.MS.m.steps[T.MS.i] || [''])[0] + ')', '| t', Math.round(steps * 0.05), 's | jam', m.jam, '| headOn', m.headOn, '| stuckMax', m.stuckMax, '| prevented', m.prevented, '| delivered', m.delivered, '| reports ok/bad', T.MS ? '' : '');
  return T.MS;
}
console.log('--- v6 Inspector assignments ---');
// A: protocol OFF — expect a real stop-advance-freeze deadlock that only an escalation clears
var A = runMission('A', function (t) {
  var a = T.robotNamed('M-01'), b = T.robotNamed('E-01');
  if (t > 3 && t < 5) { T.player.x = 1000; T.player.y = T.g.y0 - 150; }
  if (a && b && a.headOnT > 6 && !T.MS.reports.deadlock) { T.selectRobot(a); goTo(a); T.selectRobot(b); T.LW.sensorOpen = true; iact(a, 'report', 'deadlock'); }
  if (T.MS.reports.deadlock && !T.MS.escalated && a) iact(a, 'escalate');
  if (T.MS.escalated && t > 40 && T.MS.i >= 5) { var r = T.robotNamed('M-01') || T.robotNamed('E-01'); if (r) iact(r, 'verify'); else { T.MS.verified = 1; } }
});
check(A.done, 'Mission A completes');
check(A.metrics.headOn > 3, 'Protocol OFF reproduces the stop-advance-freeze deadlock');
check(evs('PREDICT').length === 0, 'Protocol OFF: the Grid predicts nothing');
var mA = T.MRES.A || A.metrics;
// B: protocol ON, same start — expect prediction, instruction, confirmation, follow-through, prevention
var B = runMission('B', function (t) {
  if (t > 2) T.view = 'grid'; if (t > 3) T.view = 'ped';
  var c = T.LW.coord.conflicts()[0], y = c && (T.robots.filter(r => r.id === c.yielder)[0]);
  if (y && !T.MS.inspected[y.name]) { goTo(y); T.selectRobot(y); }
  if (y && T.MS.i === 3) iact(y, 'report', 'ok');
  if (T.MS.i === 4) { var r = y || T.robots.filter(q => q.fleet)[0]; if (r) iact(r, 'verify'); else T.MS.verified = 1; }
});
check(B.done, 'Mission B completes');
['ROUTE REG', 'PREDICT', 'DECIDE', 'INSTRUCT', 'ACK', 'FOLLOW', 'PREVENTED'].forEach(t => check(evs(t).length > 0, 'Protocol ON console shows ' + t));
check(B.metrics.headOn < 1, 'Protocol ON: no head-on stop-advance-freeze (got ' + B.metrics.headOn + ' s)');
check(B.metrics.jam < mA.jam, 'Protocol ON jams less than OFF (' + B.metrics.jam + ' vs ' + mA.jam + ' s)');
console.log(T.GRID.events().filter(e => /PREDICT|DECIDE|INSTRUCT|ACK|FOLLOW|PREVENTED|SLOT/.test(e.tag)).slice(0, 8).map(e => '   [' + e.tag + '] ' + e.text).join('\n'));
// C: disconnect on a curb ramp — expect detection, notification + reroute, marshal, ramp cleared
var C = runMission('C', function (t) {
  var r = T.robotNamed('E-01'); if (!r) { T.MS.verified = 1; return; }
  if (!r.conn) {
    goTo(r); T.selectRobot(r); T.LW.sensorOpen = true;
    if (!T.MS.reports.offline) iact(r, 'report', 'offline');
    else if (!T.MS.reports.blockedRamp) iact(r, 'blocked');
    else if (!T.MS.escalated) iact(r, 'escalate');
    else if (r.outT) iact(r, 'verify');
  }
});
check(C.done, 'Mission C completes');
check(evs('DISCONNECT').length > 0, 'Grid detects the lost connection');
check(evs('DISPATCH').length > 0, 'Escalating an offline robot dispatches a street marshal');
check(evs('DECIDE', /M-01/).length > 0 || evs('INSTRUCT', /M-01/).length > 0, 'Approaching robot is rerouted away from the blocked crossing');
// D: ignored reroute — expect shared observation, reroutes, violation detection, operator fix
var D = runMission('D', function (t) {
  var r = T.robotNamed('E-01'); if (!r) return;
  if (!T.MS.inspected['E-01']) { goTo(r); T.selectRobot(r); T.LW.sensorOpen = true; }
  if (T.MS.i === 2 && T.truth(r).ignored) iact(r, 'report', 'ignored');
  if (T.MS.i === 3) iact(r, 'escalate');
  if (T.MS.i === 4 && !r.rogue) iact(r, 'verify');
});
check(D.done, 'Mission D completes');
check(evs('OBSERVE', /obstacle/).length > 0, 'A robot\'s sensor observation is shared with the Grid');
check(evs('VIOLATION', /E-01/).length > 0, 'Grid detects the ignored instruction');

console.log('--- v6 Live Sandbox stress: all random events, 15 min ---');
T.enterLive(5); T.EV.rate = 100; Object.keys(T.EV.enabled).forEach(k => T.EV.enabled[k] = 1);
var maxR = 0, maxP = 0, longStill = 0, err = null, viewOK = true;
try {
  for (var k = 0; k < 900 * 20; k++) {
    T.sayQ.length = 0; T.modal = null; T.update(0.05);
    if (k % 200 === 0) { var before = T.robots.map(r => r.x + ',' + r.y).join(); T.view = 'grid'; T.draw(); T.view = 'ped'; T.draw(); if (before !== T.robots.map(r => r.x + ',' + r.y).join()) viewOK = false; }
    if (k === 6000) T.setProtocol(false); if (k === 9000) T.setProtocol(true);
    if (k % 300 === 0 && T.robots.filter(r => r.fleet).length < 6) T.fireEvent('demand', false);
    maxR = Math.max(maxR, T.robots.filter(r => r.fleet).length); maxP = Math.max(maxP, T.peds.length);
    T.robots.forEach(r => { if (r.fleet && r.stillT > 90 && r.conn && !r.outT && !T.LW.incidents.some(i => i.robot === r)) longStill++; });
  }
} catch (e) { err = e; console.log('EXCEPTION', e && e.message, e && e.stack || e); }
console.log('robots max', maxR, '| people max', maxP, '| events fired', T.EV.done.length + T.EV.active.length, '| incidents', T.LW.incidents.length, '| delivered', T.LW.stats.delivered, '| console lines', T.GRID.events().length);
check(!err, 'Live sandbox runs 15 min of random events without errors');
check(maxR <= T.LIM.robots, 'robot cap respected');
check(maxP <= T.LIM.peds, 'people cap respected');
check(viewOK, 'switching Live Map / Protocol Grid never changes the simulation');
check(longStill === 0, 'no robot stays still > 90 s without an open inspection (' + longStill + ' samples)');

/* ================= acceptance: sandbox, navigation, movement, traffic rules ================= */
console.log('--- v6 acceptance: navigation, spawning, traffic rules ---');
function acc(n, ok, msg) { check(ok, 'AC' + n + ' ' + msg); if (ok) console.log('  ✓ AC' + n, msg); }
function run(sec, f) { for (var i = 0; i < sec * 20; i++) { T.sayQ.length = 0; T.modal = null; T.update(0.05); if (f) f(i * 0.05); } }
function clearKeys() { ['w', 'a', 's', 'd'].forEach(k => T.setKey(k, false)); }
T.enterLive(9); T.EV.on = false; run(2);
// 1 ghost: the inspector walks straight through a robot and pedestrians; nothing is blocked by it
var rb = T.robots.filter(r => r.fleet && !(r.delay > 0))[0], blockedByMe = 0;
T.player.x = rb.x - 60; T.player.y = rb.y; var x0p = T.player.x; T.setKey('d', true);
run(1.2, () => { T.robots.concat(T.peds).forEach(o => { if (o.bk === T.player) blockedByMe++; }); });
clearKeys();
acc(1, T.ALL.indexOf(T.player) < 0 && T.player.x - x0p > 150 && blockedByMe === 0, 'inspector passes through robots/people without blocking them (moved ' + Math.round(T.player.x - x0p) + ' px)');
// 2 click-to-walk removed from the UI code
var uiSrc = html.split('<script>')[1] + read(dir + '/liveui.js'), cw = (uiSrc.match(/walkTo\s*=\s*\{/g) || []).length;
acc(2, cw === 0, 'no click-to-walk left (walkTo assignments in UI code: ' + cw + ')');
// 3 WASD moves the inspector in Live Map
T.player.x = 300; T.player.y = T.g.y0 - 150; var y0p = T.player.y; T.setKey('w', true); run(0.5); clearKeys();
acc(3, y0p - T.player.y > 40, 'W moves the inspector (' + Math.round(y0p - T.player.y) + ' px in 0.5 s)');
// 4 much larger map with an intersection network, zoomable out to all of it
var sideZebras = T.g.cws.filter(c => !c.main).length;
acc(4, T.g.WW >= 4800 && T.g.vs.length >= 2 && sideZebras >= 4 && T.fitZoom() < 0.35, 'map ' + T.g.WW + ' px wide, ' + T.g.vs.length + ' cross streets, ' + sideZebras + ' side zebras, fit zoom ' + T.fitZoom().toFixed(2));
// 5 pan + zoom + fit + back to inspector
var zb = T.cam.base; T.zoomBy(1 / 1.5); var zOut = T.cam.base < zb; T.panBy(400, 0); var panned = !T.cam.follow && T.cam.tx > 0; T.fitMap(); var fitted = Math.abs(T.cam.base - T.fitZoom()) < 1e-6; T.recenter();
acc(5, zOut && panned && fitted && T.cam.follow && T.cam.base === T.ZB, 'zoom out, pan, fit map, recenter all work');
// 6 robots only from stores/restaurants (Deploy Robots placement mode)
var bad6 = 0, stores = 0;
T.LW.B.forEach(b => { var m = T.storeMenu(b), robo = m.items.some(it => /Deploy/.test(it[0])); if (robo !== T.isStore(b)) bad6++; if (T.isStore(b)) stores++; });
acc(6, bad6 === 0 && stores >= 20, 'robot deploy offered only at stores/restaurants (' + stores + ' stores on the map, ' + bad6 + ' violations)');
// 7 Deploy People spreads people over valid spots across the city
var pn = T.peds.length, made7 = T.deployPeople(20), newP = T.peds.slice(pn), walks7 = {}, badP = 0;
newP.forEach(p => { walks7[p.walk] = 1; if (T.cityInBld(p.x, p.y, 0) || (T.cityRoadAt(p.x, p.y) && !T.crossAt(p.x, p.y))) badP++; });
acc(7, made7 === 20 && badP === 0 && Object.keys(walks7).length >= 4, 'Deploy People added ' + made7 + ' people on ' + Object.keys(walks7).length + ' different sidewalks, none in buildings or roads');
// 8 Deploy Robots: menu deploys, and placement mode stays on for repeated deployments
T.startPlacing(); var st = T.LW.B.filter(T.isStore)[2], fl = T.robots.filter(r => r.fleet).length, it8 = T.storeMenu(st).items.filter(it => /Ele\.me/.test(it[0]))[0];
it8[1](); acc(8, T.robots.filter(r => r.fleet).length === fl + 1 && T.LW.place === 'robot', 'Deploy Robots: store menu deploys an Ele.me robot and placement mode stays on');
T.stopPlacing();
// 9-11 Protocol Grid: player frozen, WASD pans, switch back restores, nothing resets
var pbefore = { x: T.player.x, y: T.player.y }, protoBefore = T.protocolOn(), tBefore = T.simT, nR = T.robots.length;
T.switchView('grid'); var tx0 = T.cam.tx; T.setKey('d', true); for (var i = 0; i < 20; i++) { T.gridPanTick(0.05); T.update(0.05); } clearKeys();
var frozen = T.player.x === pbefore.x && T.player.y === pbefore.y, panG = T.cam.tx - tx0 > 300;
acc(9, frozen && panG, 'Protocol Grid: inspector frozen, WASD pans the map (' + Math.round(T.cam.tx - tx0) + ' px)');
T.switchView('ped');
acc(10, T.player.x === pbefore.x && T.player.y === pbefore.y && T.cam.follow, 'back to Live Map: inspector restored at the same spot, camera follows again');
acc(11, T.protocolOn() === protoBefore && T.simT > tBefore && T.robots.length >= nR - 1, 'view switching kept the protocol state and the running simulation');
// 12 pedestrians never stranded in a bike lane / road (protocol OFF, busy street, events)
T.enterLive(13); T.setProtocol(false); T.EV.on = true; T.EV.rate = 100; Object.keys(T.EV.enabled).forEach(k => T.EV.enabled[k] = 1);
var offT = new Map(), still = new Map(), offStill = new Map(), maxOff = 0, maxStill = 0, maxOffStill = 0, lastPos = new Map();
run(600, function (t) {
  if (Math.round(t * 20) % 300 === 0 && T.robots.filter(r => r.fleet).length < 10) T.fireEvent('demand', false);
  T.peds.forEach(p => {
    var off = (T.inMain(p.x, p.y) || T.inVroad(p.x, p.y)) && !T.crossAt(p.x, p.y);
    var o = off ? (offT.get(p) || 0) + 0.05 : 0; offT.set(p, o); maxOff = Math.max(maxOff, o);
    var lp = lastPos.get(p), mv = !lp || Math.hypot(p.x - lp[0], p.y - lp[1]) > 0.2; lastPos.set(p, [p.x, p.y]);
    var sv = (mv || p.stay > T.simT) ? 0 : (still.get(p) || 0) + 0.05; still.set(p, sv); maxStill = Math.max(maxStill, sv);
    var os = off && !mv ? (offStill.get(p) || 0) + 0.05 : 0; offStill.set(p, os); maxOffStill = Math.max(maxOffStill, os);
  });
});
acc(12, maxOffStill < 10 && maxOff < 45 && maxStill < 30, 'protocol OFF, 10 min: longest stuck off the sidewalk ' + maxOffStill.toFixed(1) + ' s (longest detour along the bike lane ' + maxOff.toFixed(1) + ' s), longest freeze anywhere ' + maxStill.toFixed(1) + ' s');
// 13 red light: gentle push back + hint; green: can cross
T.enterLive(21); T.EV.on = false; var cwx = 1700, cwo = T.crossAt(cwx, (T.g.y0 + T.g.y1) / 2);
run(30, null); var guard = 0; while (T.walkSig(cwo) && guard++ < 600) run(0.05);
T.player.x = cwx; T.player.y = T.g.y0 - 30; T.setKey('s', true); run(1); clearKeys();
var heldBack = T.player.y < T.g.y0 + 2 && T.ruleHint && /Red light/.test(T.ruleHint.txt);
T.player.x = 300; T.player.y = T.g.y0 - 30; T.setKey('s', true); run(1); clearKeys();
var bikeBack = T.player.y < T.g.y0 + 2 && /Bike lane/.test(T.ruleHint.txt);
guard = 0; while (!T.walkSig(cwo) && guard++ < 600) run(0.05);
T.player.x = cwx; T.player.y = T.g.y0 - 30; T.setKey('s', true); run(1.5); clearKeys();
acc(13, heldBack && bikeBack && T.player.y > T.g.y0 + 60, 'red light / bike lane push back gently with a hint; on green the inspector crosses');
// 14 robots go on their own green; 15 they yield while a person stands in their path on the crossing
function crossTrial(withPerson, seed) {
  T.enterLive(seed); T.EV.on = false; T.peds.length = 0; T.robots.filter(q => q.fleet).forEach(q => T.kill(q)); run(withPerson ? 8 : 0);   // seeded loads start at a fixed signal phase; deploy so the robot reaches the curb on red
  var r = T.deployRobot(T.LW.B.filter(b => /Hema/.test(b.name))[0], 'M', T.LW.B.filter(b => /Bubble Tea/.test(b.name))[0]);
  var res = { maxWait: 0, yielded: false, crossed: false }, w = 0, npc = null, greenFor = 0;
  run(90, function () {
    if (T.robots.indexOf(r) < 0 || res.crossed && !npc) return; var wp = r.path[0];
    var atCurb = wp && wp.gate && !T.inMain(r.x, r.y) && !T.inVroad(r.x, r.y) && !T.crossAt(r.x, r.y) && Math.abs(r.x - wp.x) < 40 && r.stillT > 0;
    var c = wp && wp.cw; var green = c && T.walkSig(c);
    if (withPerson && atCurb && !npc && !res.yielded) npc = T.addNpc('elder', wp.x, (T.g.y0 + T.g.y1) / 2, { speed: 0 });
    greenFor = green ? greenFor + 0.05 : 0;
    if (npc && green && r.ov && /PEOPLE ON CROSSING/.test(r.ov[0])) res.yielded = true;
    if (npc && greenFor > 2) { T.kill(npc); npc = null; }
    if (!withPerson && atCurb && green) { w += 0.05; res.maxWait = Math.max(res.maxWait, w); } else w = 0;
    if (T.inMain(r.x, r.y)) res.crossed = true;
  });
  return res;
}
var c14 = crossTrial(false, 22), c15 = crossTrial(true, 23);
acc(14, c14.crossed && c14.maxWait < 0.3, 'robot steps off the curb as soon as its own signal is green (longest wait on green: ' + c14.maxWait.toFixed(2) + ' s)');
acc(15, c15.yielded && c15.crossed, 'robot yields on green while a person occupies its path, then crosses');

/* ================= acceptance round 3: street variety, cars, spawning, whole map, guide ================= */
console.log('--- v6 acceptance round 3: one city, cars, spawning, whole map, Protocol Guide ---');
function acc3(n, ok, msg) { check(ok, 'R' + n + ' ' + msg); if (ok) console.log('  ✓ R' + n, msg); }
// R1 + R9 + R10: whole map, protocol ON and OFF, with car rule checks
function wholeMap(on, seed) {
  T.enterLive(seed); T.EV.on = false; if (!on) T.setProtocol(false);
  var S = T.LW.B.filter(T.isStore), D = T.LW.B.filter(b => b.door), noPlan = 0, sent = [], queue = S.slice();
  S.forEach(function (b) { D.forEach(function (d) { if (d !== b && !T.LW.coord.planCompany(b.node, d.node)) noPlan++; }); });
  var carBad = 0, carRed = 0, fr = new Map(), maxStill = 0, turns = 0, err = null, falseViol = 0;
  try {
    for (var k = 0; k < 900 * 20; k++) {
      if (k % 100 === 0 && queue.length && T.robots.filter(r => r.fleet && r.status !== 'done').length < 16) { var b = queue.shift(), d = D[(k * 7 + 3) % D.length]; if (d === b) d = D[(k + 1) % D.length]; var r = T.deployRobot(b, k % 200 ? 'M' : 'E', d); if (r) sent.push(r); }
      T.sayQ.length = 0; T.modal = null; T.update(0.05); if (k % 50 === 0) { T.draw(); }
      T.GRID.events().forEach(function (e) { if (e.tag === 'VIOLATION' && !e._fv) { e._fv = 1; var rv = T.robots.filter(q => q.id === e.id)[0]; if (!rv || !rv.rogue) { falseViol++; console.log('    false violation:', Math.round(T.simT), e.text, '| robot', rv ? rv.name + ' ' + (rv.ov && rv.ov[0]) + ' life ' + rv.life + (rv.curIns ? ' curIns ' + rv.curIns.cmd : '') : 'gone'); } } });
      T.cars.forEach(function (c, ci) {
        var rd = T.CITY.road[c.road]; if (!(rd.axis === 'x' ? (c.y > rd.a && c.y < rd.b) : (c.x > rd.a && c.x < rd.b)) || T.cityInBld(c.x, c.y, 0)) carBad++;
        if (c.turnedT && Math.abs(c.turnedT - T.simT) < 0.03) turns++;
        var front = c.along + c.dir * 34;
        T.CITY.junctions.forEach(function (j) { if (j[rd.axis === 'x' ? 'h' : 'v'] !== rd.id) return; var e0 = rd.axis === 'x' ? (c.dir > 0 ? j.x0 : j.x1) : (c.dir > 0 ? j.y0 : j.y1), key = j.id + ci + c.road, pf = fr.get(key);
          if (pf != null && (pf - e0) * c.dir < 0 && (front - e0) * c.dir >= 0 && !(c.turnedT > T.simT - 3) && !(rd.axis === 'x' ? T.sigV() : T.sigMain())) carRed++; fr.set(key, front); });
        maxStill = Math.max(maxStill, c.stillT);
      });
    }
  } catch (e) { err = e; console.log('EXCEPTION', e && e.message, e && e.stack || e); }
  var del = sent.filter(r => r.status === 'done' || T.robots.indexOf(r) < 0).length;
  sent.filter(r => r.status !== 'done' && T.robots.indexOf(r) >= 0).forEach(function (r) { var cr = on && T.LW.coord.robot(r.id), ins = cr && cr.ins; console.log('    not delivered:', r.name, Math.round(r.x), Math.round(r.y), r.ov && r.ov[0], '| still', Math.round(r.stillT), 's | ins', ins ? ins.cmd + ' ' + (ins.unit || '') + ' (' + ins.why + ')' : '-', '| edge', r.route[r.ri] && r.route[r.ri].e, '| bk', r.bk && (r.bk.name || r.bk.kind)); });
  sent.filter(r => r.status !== 'done' && T.robots.indexOf(r) >= 0).forEach(function (r) { T.robots.filter(q => q !== r && Math.hypot(q.x - r.x, q.y - r.y) < 500).forEach(q => console.log('      near', q.name, Math.round(q.x), Math.round(q.y), q.ov && q.ov[0], q.life, 'still', Math.round(q.stillT), 'fault', q.fault, 'conn', q.conn)); console.log('      coord registered near:', on ? T.LW.coord.robots().filter(c => !T.robots.some(q => q.id === c.id)).map(c => c.name + (c.inUnit ? '@' + c.inUnit : '')).join(',') : '-'); });
  console.log('  protocol', on ? 'ON ' : 'OFF', '| stores', S.length, '| unroutable store→building pairs', noPlan, '| robots sent', sent.length, 'delivered', del, '| cars off-road', carBad, '| red-light entries', carRed, '| right turns', turns, '| longest car stop', maxStill.toFixed(0), 's');
  return { noPlan: noPlan, sent: sent.length, del: del, carBad: carBad, carRed: carRed, turns: turns, maxStill: maxStill, err: err, falseViol: falseViol };
}
var ON = wholeMap(true, 41), OFF = wholeMap(false, 41);
acc3(1, ON.carBad + OFF.carBad === 0 && ON.carRed + OFF.carRed === 0 && ON.turns + OFF.turns > 5 && Math.max(ON.maxStill, OFF.maxStill) < 45, 'cars stay on road lanes, never pass a red stop line, turn right at junctions, never stuck (≤45 s)');
acc3(9, ON.noPlan === 0 && OFF.noPlan === 0, 'every store can route to every building across the whole map');
acc3(10, !ON.err && !OFF.err && ON.del >= ON.sent * .95 && OFF.del >= OFF.sent * .8, 'protocol ON delivers ' + ON.del + '/' + ON.sent + ', OFF ' + OFF.del + '/' + OFF.sent + ' (OFF deadlocks on narrow sidewalks are the baseline problem)');
acc3(13, ON.falseViol === 0, 'no compliance violations raised against robots that follow instructions (audit bug E2; got ' + ON.falseViol + ')');
// audit bug E1: this exact run used to crash at 594 s (robot re-planned at its own destination → empty route)
T.enterLive(5); T.EV.rate = 100; Object.keys(T.EV.enabled).forEach(k => T.EV.enabled[k] = 1); var e1 = null;
try { for (var k = 0; k < 900 * 20; k++) { if (k % 300 === 0 && T.robots.filter(r => r.fleet).length < 8) T.fireEvent('demand', false); T.sayQ.length = 0; T.modal = null; T.update(0.05); } } catch (e) { e1 = e; }
acc3(14, !e1, 'sandbox with every random event for 15 min runs without a crash (audit bug E1)' + (e1 ? ': ' + e1.message : ''));
// R2 street variety that changes behaviour
T.enterLive(7);
var types = {}; T.CITY.roads.forEach(r => types[r.type] = (types[r.type] || []).concat([r.speed + 'px/s×' + r.lanes.length + ' lanes']));
var narrowUnits = Object.keys(T.LW.G.units).filter(k => T.LW.G.units[k].narrow).length;
var nE = Object.keys(T.LW.G.edges).filter(k => T.LW.G.edges[k].narrow)[0], wE = Object.keys(T.LW.G.edges).filter(k => !T.LW.G.edges[k].narrow && !T.LW.G.edges[k].cross)[0];
var rb = T.robots.filter(r => r.fleet)[0]; T.update(0.05); T.LW.coord.observe(rb.id, { crowd: [{ e: nE, n: 4 }, { e: wE, n: 4 }] });
var widths = T.CITY.walks.map(w => w.b - w.a), commercialPeds = T.CITY.walk.xinzhaS.peds, residentialPeds = T.CITY.walk.beijingN.peds;
acc3(2, Object.keys(types).length >= 4 && narrowUnits >= 10 && T.LW.coord.status(nE) === 'congested' && T.LW.coord.status(wE) === 'busy' && Math.min.apply(null, widths) < 90 && Math.max.apply(null, widths) > 200 && commercialPeds > residentialPeds * 3,
  'street types ' + JSON.stringify(types) + '; ' + narrowUnits + ' one-robot narrow-sidewalk units; 4 people = congested on a narrow sidewalk but only busy on a wide one; sidewalks ' + Math.min.apply(null, widths) + '–' + Math.max.apply(null, widths) + ' px');
// R3 + R4 Deploy Robots button / invalid locations
T.startPlacing(); var before3 = T.robots.length;
var home = T.LW.B.filter(b => b.door && !T.isStore(b))[0];
[[home.cx, (home.y0 + home.y1) / 2], [300, T.g.y0 - 100], [700, (T.g.y0 + T.g.y1) / 2], [2630, 0]].forEach(p => T.liveClick(p[0], p[1], 600, 300));
var invalidOK = T.robots.length === before3 && T.storeMenu(home).items.length === 0;
var perRow = {}; ['A', 'B', 'C', 'D'].forEach(rw => { var s0 = T.LW.B.filter(b => b.row === rw && T.isStore(b))[0]; var it = s0 && T.storeMenu(s0).items[0]; if (it) { var n0 = T.robots.length; it[1](); perRow[rw] = T.robots.length > n0; } });
acc3(3, T.LW.place === 'robot' && perRow.A && perRow.B && perRow.C && perRow.D, 'Deploy Robots works from stores in every building row (Wuding N/S, Xinzha, Beijing W) and stays in placement mode');
acc3(4, invalidOK, 'clicks on a home, a sidewalk, a road and a corner deploy nothing; non-stores offer no robot option');
T.stopPlacing();
// R5 + R6 Deploy People across the whole city
var p0 = T.peds.length, m5 = T.deployPeople(40), np = T.peds.slice(p0), wk = {}, bad5 = 0, xs = np.map(p => p.x), ys = np.map(p => p.y);
np.forEach(p => { wk[p.walk] = 1; if (T.cityInBld(p.x, p.y, 0) || (T.cityRoadAt(p.x, p.y) && !T.crossAt(p.x, p.y))) bad5++; });
acc3(5, m5 >= 39 && bad5 === 0, 'Deploy People: asked 40, got ' + m5 + ', all on sidewalks');
acc3(6, Object.keys(wk).length >= 5 && Math.max.apply(null, xs) - Math.min.apply(null, xs) > 3000 && Math.max.apply(null, ys) - Math.min.apply(null, ys) > 1200, 'spawns spread over ' + Object.keys(wk).length + ' sidewalks, ' + Math.round((Math.max.apply(null, xs) - Math.min.apply(null, xs)) / 30) + ' m east–west and ' + Math.round((Math.max.apply(null, ys) - Math.min.apply(null, ys)) / 30) + ' m north–south');
var limitHit = T.deployPeople(500); acc3(6.1, T.peds.length <= T.LIM.peds, 'people limit respected (' + T.peds.length + '/' + T.LIM.peds + ')');
// R7 + R8 Classic Levels removed; one city everywhere
var modeBtns = (html.match(/data-m="([a-z]+)"/g) || []).join(' ');
acc3(7, !/campaign|sandbox"|operator|roam/.test(modeBtns) && /live/.test(modeBtns) && /test/.test(modeBtns) && html.indexOf('Classic levels') < 0, 'mode buttons: ' + modeBtns + ' (no Classic Levels)');
T.enterInspect('A'); var missionCity = T.lvl === T.LIVE && T.CITY.B.length === 64; T.enterLive(8); var sandboxCity = T.lvl === T.LIVE && T.CITY.B.length === 64;
acc3(8, missionCity && sandboxCity, 'assignments, sandbox and scripted demos all use the one shared city (' + T.CITY.B.length + ' buildings, ' + T.CITY.roads.length + ' roads)');
// R11 + R12 Protocol Guide matches the code
var allSrc = mods.map(m => read(dir + '/' + m)).join('\n') + html, missing = [], counts = { impl: 0, part: 0, plan: 0 };
T.GUIDE.forEach(function (p) { counts[p.status]++; if (!p.name || !p.problem || !p.how || !p.example) missing.push(p.id + ':text'); p.code.forEach(function (c) { if (allSrc.indexOf(c) < 0) missing.push(p.id + ':' + c); }); if (p.status !== 'plan' && !p.code.length) missing.push(p.id + ':no code'); if (p.status === 'plan' && p.code.length) missing.push(p.id + ':plan has code'); });
acc3(11, missing.length === 0, 'every guide card names the code that implements it (' + T.GUIDE.length + ' cards' + (missing.length ? '; missing ' + missing.join(', ') : '') + ')');
acc3(12, counts.impl >= 10 && counts.part >= 2 && counts.plan >= 1, 'guide statuses: ' + counts.impl + ' implemented, ' + counts.part + ' partial, ' + counts.plan + ' planned');

/* ================= round 4: inspector shift, incidents, protocol testing ================= */
console.log('--- v6 round 4: inspector shift, incident response, protocol testing ---');
function acc4(n, ok, msg) { check(ok, 'R' + n + ' ' + msg); if (ok) console.log('  ✓ R' + n, msg); }
function run(sec, f) { for (var k = 0; k < sec * 20; k++) { T.sayQ.length = 0; T.modal = null; T.update(0.05); if (f && f(k)) return k; } return -1; }
// R15 Sandbox unchanged: same start, same events, inspector still a ghost
T.enterLive(3);
var sbOK = T.mode === 'live' && T.EV.on && T.protocolOn() && T.robots.filter(r => r.fleet).length === 6 && Object.keys(T.EV.enabled).length === 10 && Object.keys(T.EV.enabled).every(k => T.EV.enabled[k] === 1);   // 2026-12-02: every event type ON by default (was: rogue off)
run(1); var ghost = T.ALL.indexOf(T.player) < 0;
acc4(15, sbOK && ghost, 'Free Roam city starts with the same 6 robots, protocol ON, random events and every event type on by default, and other agents do not treat the player as a body');
// R16 Inspector is a physical person
T.enterInspect(); T.endTutorial(true); run(0.2);
var inAll = T.ALL.indexOf(T.player) >= 0;
var rb = T.robots.filter(r => r.fleet)[0]; rb.fault = 'motor'; rb.delay = 0; T.player.x = rb.x - 60; T.player.y = rb.y; T.walkTo = { x: rb.x + 60, y: rb.y }; run(2);
var blockedByRobot = T.player.x < rb.x - rb.r;
var bl = T.CITY.B[5]; T.player.x = bl.cx; T.player.y = bl.face > 0 ? bl.y1 + 30 : bl.y0 - 30; T.walkTo = { x: bl.cx, y: (bl.y0 + bl.y1) / 2 }; run(2);
var outsideBld = !T.cityInBld(T.player.x, T.player.y, 0); rb.fault = null; T.walkTo = null;
acc4(16, inAll && blockedByRobot && outsideBld, 'Inspector mode: the inspector has a body (robots and people avoid it), cannot walk through a stopped robot or into a building');
// R17 tutorial runs to the end, then the shift starts with the protocol ON
T.enterInspect(); var t0 = T.simT, ks = run(240, () => T.TUT.done);
acc4(17, ks >= 0 && T.CONT.on && T.protocolOn() && T.EV.on, 'tutorial: 4 steps finished in ' + Math.round(T.simT - t0) + ' s (deploy → plan alone → stuck in the passage → Grid ON), then the continuous shift starts with the protocol ON');
// R18 continuous city: deliveries keep coming, random incidents happen in Inspector mode
var seq0 = T.LW.seq.M + T.LW.seq.E, ev0 = T.EV.done.length + T.EV.active.length; T.EV.rate = 100; T.EV.next = 3;
run(300); var dispatched = T.LW.seq.M + T.LW.seq.E - seq0, evN = T.EV.done.length + T.EV.active.length - ev0;
acc4(18, dispatched >= 10 && evN >= 3 && T.LW.stats.delivered > 5, 'shift: ' + dispatched + ' new deliveries dispatched by restaurants in 5 min, ' + evN + ' random incidents/events across the city, ' + T.LW.stats.delivered + ' delivered');
// R19 + R20 stranded robot response, protocol ON: full workflow and inspector verification
T.enterInspect(); T.endTutorial(true); T.seedRandom(19); run(6);
var sr = T.robots.filter(r => r.fleet && r.status !== 'done' && !(r.delay > 0))[0]; T.motorFault(sr); var blockedSeen = false, segE = null;
run(90, () => { var i = T.liveIncidents().filter(x => x.flow && x.robot === sr)[0]; if (i && i.blockedEdge) { segE = i.blockedEdge; if (T.LW.coord.status(segE) === 'blocked') blockedSeen = true; } return i && i.stage === 'resolved'; });
run(0.3); var si = T.liveIncidents().filter(x => x.flow && x.robot === sr)[0], stages = si ? si.log.map(l => l.stage).filter(Boolean) : [];
var alertWhileOpen = si && si.alert;
if (!si) console.log('    R19 debug', sr.name, Math.round(sr.x), Math.round(sr.y), sr.ov && sr.ov[0], 'fault', sr.fault, 'inRobots', T.robots.indexOf(sr) >= 0, 'incs', JSON.stringify(T.LW.incidents.filter(i => i.robot === sr).map(i => [i.kind, i.stage, i.status, i.merged])), 'mode', T.mode, 'still', sr.stillT, 'crew', !!sr.crew, 'manual', sr.manual, 'conn', sr.conn);
if (!si) si = { x: 0, y: 0, id: -1, log: [] };
T.player.x = si.x + 30; T.player.y = si.y; var vr = T.incAct(si.id, 'verify');
acc4(19, si && ['confirmed', 'company', 'inspector', 'recovery_req', 'recovery', 'resolved'].every(s => stages.indexOf(s) >= 0) && blockedSeen && !!alertWhileOpen && T.robots.indexOf(sr) < 0,
  'stranded robot (ON): ' + stages.join(' → ') + '; segment blocked while stranded; company + inspector notified; recovery crew removed it after ' + Math.round(si.resT - si.t0) + ' s');
acc4(20, vr && vr.v === 'ok' && si.stage === 'verified' && (function () { var sm = T.LW.coord.seg()[segE] || {}; return !sm.blocked || (sm.src !== sr.id && !/stranded/.test(sm.blocked)); })(), 'inspector verified the area on site; the segment block from this robot is gone');
// R21 legitimate waiting (yield in a pocket, red lights) never becomes a stranded incident
T.enterInspect('B'); run(90); var falseStrand = T.liveIncidents().filter(i => i.kind === 'stranded').length;
acc4(21, falseStrand === 0, 'robots waiting in a pull-over pocket or at a red light are not reported as stranded (' + falseStrand + ')');
// R22 + R23 physical interference ON: corroboration, suspected classification, no person identified
T.enterInspect(); T.endTutorial(true); run(4);
var vic = T.robots.filter(r => r.fleet && !(r.delay > 0))[0], wit = T.deployRobot(T.LW.B.filter(T.isStore)[0], 'E', null); wit.delay = 0; wit.x = vic.x + 90; wit.y = vic.y; wit.path = []; wit.fault = null;
var res = T.interferenceEvent(vic), inc = res.inc, firstStage = inc.stage, aOn = 0;
run(120, () => { if (T.gridAlerts().some(a => a === inc)) aOn = 1; return inc.stage === 'resolved'; });
var corr = inc.evidence.filter(e => e.src !== inc.rname), allRobotSrc = inc.evidence.every(e => /Meituan|Ele\.me/.test(e.src));
var st22 = inc.log.map(l => l.stage).filter(Boolean);
acc4(22, firstStage === 'suspected' && corr.length >= 1 && ['confirmed', 'company', 'inspector', 'recovery_req', 'recovery', 'resolved'].every(s => st22.indexOf(s) >= 0) && aOn && allRobotSrc && /suspected physical interference/.test(inc.log.map(l => l.txt).join(' ')),
  'interference (ON): suspected → ' + st22.join(' → ') + '; ' + corr.length + ' independent corroboration(s), confidence ' + Math.round(inc.conf * 100) + '%; every piece of evidence comes from a robot, nobody is identified');
// protocol OFF: same physical incident, no Grid record, no corroboration, no alert
T.setProtocol(false); run(1);
var vic2 = T.robots.filter(r => r.fleet && !(r.delay > 0) && !r.fault && r.status !== 'done')[0], inc2 = T.interferenceEvent(vic2).inc, aOff = 0;
run(30, () => { if (T.gridAlerts().length) aOff = 1; });
acc4(23, !inc2.grid && inc2.evidence.filter(e => e.src !== inc2.rname).length === 0 && !aOff && inc2.company.notified && vic2.tipped,
  'interference (OFF): the robot still falls over, but no Grid record, no corroboration, no inspector alert; ' + inc2.coName + ' hears from its own alarm after ' + T.INC_CFG.offHotline + ' s');
// R24 robot inspection panel shows condition, incident history and company response
var vic3 = T.robots.filter(r => r.fleet && !(r.delay > 0) && r.status !== 'done')[0]; T.selectRobot(vic3); T.renderInspPanel(); T.refreshInsp(); var ph = T.document ? '' : ''; var panel = (document.getElementById('inspInfo').innerHTML || '');
acc4(24, /Condition/.test(panel) && /Incident history/.test(panel) && /Company response/.test(panel) && /Last Grid instruction/.test(panel) && /Onboard sensors/.test(panel), 'robot inspection panel: ID/company, position, destination, condition, route, sensors, last Grid instruction, incident history, company response');
// R25 Inspector tab: tutorial + shift only; scenarios C and D gone from its UI (code kept)
T.enterInspect(); T.renderLivePanel(true); var lp = document.getElementById('livePanel').innerHTML;
acc4(25, lp.indexOf('data-mis') < 0 && T.MISSIONS.some(m => m.id === 'C') && T.MISSIONS.some(m => m.id === 'D'), 'Inspector tab shows tutorial / shift controls only (no assignment C or D); the scripted assignments stay in the code');
// R26 Protocol Testing: every implemented test runs OFF and ON from the same seed and reports measured values
T.enterTest(); var rows = [], bad26 = [];
T.PT_TESTS.forEach(function (t) {
  if (t.status === 'plan') return;
  var off, on; try { off = T.ptRunSync(t.id, false); on = T.ptRunSync(t.id, true); } catch (e) { bad26.push(t.id + ':' + e); return; }
  if (!off || !on) { bad26.push(t.id + ':no result'); return; }
  rows.push('    ' + t.name + ' | ' + t.show.map(k => k + ' ' + off[k] + '→' + on[k]).join(' · '));
});
rows.forEach(r => console.log(r));
var R = T.PTS.res;
acc4(26, !bad26.length && Object.keys(R).length === T.PT_TESTS.filter(t => t.status !== 'plan').length, 'all ' + Object.keys(R).length + ' runnable protocol tests ran OFF and ON (' + (bad26.join(', ') || 'no errors') + ')');
acc4(27, R.conflict.on.headOn < R.conflict.off.headOn && R.conflict.on.predicted > 0 && R.conflict.off.predicted === 0, 'conflict test: head-on time ' + R.conflict.off.headOn + ' s OFF → ' + R.conflict.on.headOn + ' s ON, ' + R.conflict.on.predicted + ' conflicts predicted (0 OFF)');
acc4(28, R.stranded.on.detect != null && R.stranded.off.detect == null && R.stranded.on.alerts > 0 && R.stranded.off.alerts === 0, 'stranded test: detected after ' + R.stranded.on.detect + ' s ON (never OFF); inspector alerts ' + R.stranded.on.alerts + ' ON / 0 OFF');
acc4(29, R.interfere.on.corrob >= 1 && R.interfere.off.corrob === 0 && R.interfere.on.alerts > 0, 'interference test: ' + R.interfere.on.corrob + ' corroboration(s) ON, 0 OFF; confidence ' + R.interfere.on.conf + '%');
acc4(30, R.comply.on.violations > 0 && R.comply.off.violations === 0 && R.lost.on.detect != null && R.lost.off.detect == null, 'compliance: ' + R.comply.on.violations + ' violation(s) flagged ON, 0 OFF; lost contact detected ' + R.lost.on.detect + ' s after the drop ON, never OFF');

/* ================= round 5: pedestrians, inspector size, spawning, expanded map, markers, testing flow ================= */
console.log('--- v6 round 5: pedestrians, inspector size, spawning, map, markers, testing flow ---');
function acc5(n, ok, msg) { check(ok, 'A' + n + ' ' + msg); if (ok) console.log('  ✓ A' + n, msg); }
// A1–A3 pedestrians and a robot on a wide and on a narrow sidewalk
function pedTrial(walkId, n) {
  T.enterLive(31); T.EV.on = false; T.robots.filter(r => r.fleet).forEach(r => T.kill(r)); T.peds.length = 0;
  var w = T.CITY.walk[walkId], mid = w.axis === 'x' ? 1900 : (w.pieces[0][0] + w.pieces[0][1]) / 2;
  var B = T.LW.B.filter(T.isStore)[0], rb = T.deployRobot(B, 'M', null); rb.delay = 0; rb.path = []; rb.fault = 'motor'; T.setProtocol(false); T.INC_CFG.offHotline = 999;
  var cv = (w.a + w.b) / 2; if (w.axis === 'x') { rb.x = mid; rb.y = cv; } else { rb.y = mid; rb.x = cv; }
  var P = []; for (var i = 0; i < n; i++) { var p = T.placePed(w, mid - 260 - i * 40); if (p) { p.dir = 1; p.lane = cv + (i % 3 - 1) * 4; if (w.axis === 'x') p.y = p.lane; else p.x = p.lane; P.push(p); } }
  var pass = 0, through = 0, minD = 1e9, maxWait = 0, reversals = 0, dirs = P.map(p => p.dir);
  for (var k = 0; k < 600; k++) { T.sayQ.length = 0; T.modal = null; T.update(0.05);
    P.forEach((p, j) => { var u = w.axis === 'x' ? p.x : p.y, d = Math.hypot(p.x - rb.x, p.y - rb.y) - p.r - rb.r; if (T.peds.indexOf(p) < 0 || T.robots.indexOf(rb) < 0) return; minD = Math.min(minD, d); if (d < -4) through++; if (!p._passed && u > (w.axis === 'x' ? rb.x : rb.y) + 40) { p._passed = 1; pass++; } if (p.dir !== dirs[j]) { if (!p._passed) reversals++; dirs[j] = p.dir; } maxWait = Math.max(maxWait, p.waitBot || 0); }); }
  return { n: P.length, pass: pass, through: through, minD: minD, maxWait: maxWait, reversals: reversals };
}
var wide = pedTrial('wudingS', 6);
acc5(1, wide.pass >= wide.n - 1 && wide.through === 0 && wide.reversals <= 2, 'wide sidewalk: ' + wide.pass + '/' + wide.n + ' people walked around a stopped robot, none through it (closest gap ' + wide.minD.toFixed(1) + ' px), ' + wide.reversals + ' turned back');
var narrowW = Object.keys(T.CITY.walk).map(k => T.CITY.walk[k]).sort((a, b) => (a.b - a.a) - (b.b - b.a))[0];
var nar = pedTrial(narrowW.id, 3); T.INC_CFG.offHotline = 20;
acc5(2, nar.through === 0 && (nar.pass === nar.n || nar.maxWait > 1), 'narrow sidewalk (' + narrowW.name + ', ' + (narrowW.b - narrowW.a) + ' px): people ' + (nar.pass === nar.n ? 'squeezed past safely' : 'waited behind the robot (up to ' + nar.maxWait.toFixed(1) + ' s)') + ', none walked through it');
acc5(3, nar.reversals <= nar.n * 2 && nar.pass + nar.reversals >= nar.n, 'nobody is permanently stuck: every person either passed or chose another way after waiting');
// A4 inspector at pedestrian size
T.enterInspect(); T.endTutorial(true); run(0.5);
acc5(4, T.player.r === T.PT.std.r && /p\.r\+2\.5/.test(html), 'inspector body radius ' + T.player.r + ' px = a normal pedestrian (' + T.PT.std.r + ' px); the drawn body is the collision circle');
// A5 + A6 no extra robots during the tutorial; normal spawning afterwards
T.enterInspect(); var extra = 0, maxR = 0; T.EV.rate = 100;
run(240, () => { T.robots.forEach(r => { if (r.fleet && !r.tut) extra++; }); maxR = Math.max(maxR, T.robots.filter(r => r.fleet).length); return T.TUT.done; });
var forced = T.deployRobot(T.LW.B.filter(T.isStore)[3], 'M', null);
acc5(5, extra === 0 && !T.CONT.on || (extra === 0), 'tutorial: only its ' + maxR + ' scripted robots appeared (0 background deliveries, 0 event robots)');
var seq0 = T.LW.seq.M + T.LW.seq.E; run(60);
acc5(6, T.TUT.done && T.CONT.on && T.LW.seq.M + T.LW.seq.E - seq0 >= 4, 'after the tutorial the continuous city starts: ' + (T.LW.seq.M + T.LW.seq.E - seq0) + ' deliveries dispatched in the first minute');
// A7 + A8 distribution over stores
T.enterInspect(); T.endTutorial(true); T.EV.on = false; var startAt = {}, comp = { M: 0, E: 0 }, seen = new Set();
run(1200, () => { T.robots.forEach(r => { if (r.fleet && !seen.has(r)) { seen.add(r); var k = r.fromB.name; startAt[k] = (startAt[k] || 0) + 1; comp[r.co]++; } }); });
var S = T.LW.B.filter(T.isStore), used = S.filter(b => startAt[b.name]).length, counts = Object.keys(startAt).map(k => startAt[k]), maxC = Math.max.apply(null, counts), tot = counts.reduce((a, b) => a + b, 0);
var rows5 = {}; S.forEach(b => { if (startAt[b.name]) rows5[b.row] = 1; });
acc5(7, used >= S.length * .8 && Object.keys(rows5).length === 4, 'in 20 min ' + tot + ' robots started from ' + used + '/' + S.length + ' stores in all 4 building rows; Meituan ' + comp.M + ' / Ele.me ' + comp.E);
acc5(8, maxC <= Math.max(3, 2.5 * tot / S.length) && Math.abs(comp.M - comp.E) <= tot * .3, 'no store dominates: busiest store ' + maxC + ' starts (average ' + (tot / S.length).toFixed(1) + ')');
// A10 + A11 + A12 markers
T.enterInspect(); T.endTutorial(true); run(4); T.seedRandom(5);
var mv = T.robots.filter(r => r.fleet && !(r.delay > 0))[0]; T.motorFault(mv); var vB = T.robots.filter(r => r.fleet && !(r.delay > 0) && r !== mv && !r.fault && r.conn && r.status !== 'done')[0]; var inc2 = T.interferenceEvent(vB).inc;
T.player.x = 100; T.player.y = T.g.y0 - 160; run(22);
var mk = T.markers(), ackAll = T.gridAlerts().forEach(a => T.incAct(a.id, 'ack')); run(1);
var stillMarked = T.markers().length;
acc5(10, mk.length >= 2 && mk.every(i => T.markerState(i) === 'new'), mk.length + ' separate glowing markers for ' + mk.length + ' outstanding incidents (protocol ON)');
var tgt = T.markers()[0]; T.player.x = tgt.x - 30; T.player.y = tgt.y; run(2); var stOn = T.markerState(tgt);
acc5(11, stillMarked === mk.length && stOn === 'onsite', 'acknowledging the alerts keeps the markers; reaching the robot switches its marker to "on site" (not removed)');
T.setProtocol(false); run(1); var vC = T.robots.filter(r => r.fleet && !(r.delay > 0) && !r.fault && r.status !== 'done')[0]; T.interferenceEvent(vC); run(25);
acc5(12, T.markers().length === 0 && T.gridAlerts().length === 0, 'protocol OFF: incidents still happen but there are no Grid markers or alerts');
// A13 + A14 testing flow
T.enterTest(); T.renderLivePanel(true); var lp0 = document.getElementById('livePanel').innerHTML;
T.PTS.sel = 'stranded'; T.PTS.cfg = ''; T.renderLivePanel(true); var lp1 = document.getElementById('livePanel').innerHTML; T.ptGo(); var noRun = !T.PTS.run;
acc5(13, /Select a protocol/.test(lp0) && lp0.indexOf('ptCfg') < 0 && /Without Protocol/.test(lp1) && /With Protocol/.test(lp1) && !/Compare Both|value="both"/.test(lp1) && /ptGo/.test(lp1) && noRun, 'Protocol Testing: 1 select a protocol → 2 configuration (Without / With only) → 3 Run Scenario; nothing runs before a configuration is chosen');
function startState(on) { T.ptStart('stranded', on); T.update(0.05); return JSON.stringify({ r: T.robots.map(r => [r.name, Math.round(r.x), Math.round(r.y), r.destB.name]), c: T.cars.slice(0, 12).map(c => [c.road, Math.round(c.along)]), p: T.peds.length }); }
var sOff = startState(false), sOn = startState(true);
acc5(14, sOff === sOn, 'a Without run and a With run start from identical robots, routes, cars and crowd');
var resS = T.PTS.res.stranded;
acc5(14.1, resS && resS.off && resS.on && resS.on.goal === true && resS.off.goal === false && resS.on.incDet >= 1 && typeof resS.on.conflicts === 'number' && typeof resS.on.pedObst === 'number', 'results include conflicts, waiting, pedestrians held up, incidents detected/resolved and a measured verdict (ON prevented: ' + resS.on.goal + ', OFF: ' + resS.off.goal + ')');

/* ================= round 6: popup, wheelchair fix, switching, no Compare Both, deployable ================= */
console.log('--- v6 round 6: popup, wheelchair, protocol switching, deployment ---');
function acc6(n, ok, msg) { check(ok, 'B' + n + ' ' + msg); if (ok) console.log('  ✓ B' + n, msg); }
var srcAll = mods.map(m => read(dir + '/' + m)).join('\n') + html;
acc6(1, !/expBtn|expClose|mapx|setExpanded|miniMapClick|Expand map/.test(srcAll), 'expand-map button, handlers, styles and mini-map hook are gone');
T.enterLive(5); run(2); var pr = T.robots.filter(r => r.fleet && !(r.delay > 0))[0]; T.selectRobot(pr); var selOk = T.LW.sel === pr; T.closeInspPopup();
acc6(2, selOk && T.LW.sel === null && (srcAll.match(/cv\.focus\(\)/g) || []).length === 0 && !/inspCard'\); if \(c && c\.scrollIntoView/.test(srcAll) && /id="inspCard" role="dialog"/.test(html) && /#inspCard\{display:none;position:fixed/.test(html),
  'robot inspection opens as a fixed popup (no scrolling: every map focus uses preventScroll), shows the robot, closes with ✕ / Esc');
// B3–B5 wheelchair in the passage
function wheelTrial(start, sec) { start(); var inPass = T.peds.filter(p => p.t === 'wheel' && p.walk === 'wudingN' && p.x > 880 && p.x < 1520).length, others = T.peds.filter(p => p.t === 'wheel').length, worst = 0, still = new Map(), lp = new Map();
  run(sec, () => { T.peds.forEach(p => { if (p.t !== 'wheel' || !T.robots.some(r => Math.hypot(r.x - p.x, r.y - p.y) < 80)) return; var l = lp.get(p), mv = !l || Math.hypot(p.x - l[0], p.y - l[1]) > .2; lp.set(p, [p.x, p.y]); var v = mv ? 0 : (still.get(p) || 0) + .05; still.set(p, v); worst = Math.max(worst, v); }); });
  return { inPass: inPass, others: others, worst: worst, tut: !!(T.TUT && T.TUT.done) }; }
var wt = wheelTrial(() => T.enterInspect(), 120), wOff = wheelTrial(() => { T.enterTest(); T.ptStart('conflict', false); }, 110), wOn = wheelTrial(() => { T.enterTest(); T.ptStart('conflict', true); }, 110);
acc6(3, wt.inPass === 0 && wt.worst < 15 && wt.tut, 'tutorial (OFF then ON): the seeded wheelchair user in the stall passage is gone; no wheelchair user held next to a robot for more than ' + wt.worst.toFixed(1) + ' s');
var cR = T.PTS.res.conflict; acc6(4, wOff.inPass === 0 && wOn.inPass === 0 && Math.max(wOff.worst, wOn.worst) < 15 && cR && cR.on.prevented >= 1 && cR.on.headOn < 5 && cR.on.delivered >= 3 && cR.off.headOn > 20, 'Conflict Prediction test: same fix; OFF head-on ' + (cR && cR.off.headOn) + ' s, ON ' + (cR && cR.on.headOn) + ' s with ' + (cR && cR.on.prevented) + ' prevented and ' + (cR && cR.on.delivered) + '/4 delivered; no wheelchair user held next to a robot > ' + Math.max(wOff.worst, wOn.worst).toFixed(1) + ' s (in passage at start: ' + wOff.inPass + '/' + wOn.inPass + ')');
T.enterLive(7); var wheelsLive = T.peds.filter(p => p.t === 'wheel').length; T.enterTest(); T.ptStart('fair', true); var wheelsFair = T.peds.filter(p => p.t === 'wheel').length;
acc6(5, wt.others >= 3 && wheelsLive >= 3 && wheelsFair >= 1, 'other wheelchair users stay everywhere else (tutorial ' + wt.others + ', sandbox ' + wheelsLive + ', other tests ' + wheelsFair + ')');
// B6–B8 switching
T.enterTest(); T.PTS.sel = 'conflict'; T.PTS.cfg = 'on'; T.ptGo(); run(8); var midT = T.simT - T.PTS.run.t0;
T.ptPick('stranded'); var cleared = !T.PTS.run && T.robots.filter(r => r.fleet).length === 0 && T.LW.incidents.length === 0 && T.GRID.events().every(e => e.tag === 'SYSTEM') && T.LW.sel === null;
T.PTS.cfg = 'off'; T.ptGo(); var started = T.PTS.run && T.PTS.run.id === 'stranded' && !T.PTS.run.on && T.simT - T.PTS.run.t0 === 0;
run(5); T.ptGo(); var restarted = T.PTS.run && T.simT - T.PTS.run.t0 === 0;
acc6(6, midT > 7 && cleared && started && restarted, 'switching protocol ' + Math.round(midT) + ' s into a 110 s run stops it at once, clears robots / incidents / Grid history, and the new scenario (or a restart) starts immediately');
T.renderLivePanel(true); var lp6 = document.getElementById('livePanel').innerHTML;
acc6(7, !/Compare Both|value="both"|ptFast/.test(lp6 + read(dir + '/protest.js')) && (lp6.match(/<option value="(on|off)"/g) || []).length === 2, 'every protocol offers only Without / With; Compare Both and its auto-run code are removed');
// B8 deployable: every file referenced exists, paths are relative, no dev-only hosts
var refs = (html.match(/<script src="([^"]+)"/g) || []).map(t => t.match(/src="([^"]+)"/)[1]), missingF = refs.filter(f => { try { read(dir + '/' + f); return false; } catch (e) { return true; } });
acc6(8, !missingF.length && refs.every(f => !/^\/|^https?:|localhost/.test(f)) && !/localhost|127\.0\.0\.1|file:\/\//.test(srcAll), 'deployable as static files: ' + refs.length + ' relative scripts, all present, no localhost / file paths, no external requests');
/* ================= round 7: Operator Mode, limited visibility, recovery, food, lifecycle, crowds, stability ================= */
console.log('--- v6 round 7: operator mode, grid knowledge, recovery, lifecycle, crowd protocol, stability ---');
function acc7(n, ok, msg) { check(ok, 'C' + n + ' ' + msg); if (ok) console.log('  ✓ C' + n, msg); }
var opSrc = read(dir + '/operator.js'), dov = opSrc.slice(opSrc.indexOf('function drawOperatorView'), opSrc.indexOf('/* ---------- dashboard'));
enterOperator(3); run(30);
var segIds = Object.keys(T.LW.G.edges).filter(id => !T.LW.G.edges[id].cross), fr = { recent: 0, outdated: 0, unknown: 0 }; segIds.forEach(id => fr[gkSeg(id).fresh]++);
acc7(1, T.mode === 'live' && opView() && T.protocolOn() && !/peds|player/.test(dov) && /if \(!o\.tmp\)/.test(dov) && fr.unknown > 0 && fr.recent > 0,
  'Operator Mode draws only Grid knowledge (no pedestrians, no player, no hidden obstacles); ' + fr.recent + ' segments recently observed, ' + fr.unknown + ' unknown (not assumed clear)');
// C2 disconnected robot keeps its last known position only
var dr = T.robots.filter(r => r.fleet && r.conn && !(r.delay > 0) && r.life === 'delivering')[0]; dr.conn = false; dr.discT = T.simT; var kx = GK.rob[dr.id].x; run(5); dr.x += 150;
var de = GK.rob[dr.id]; T.selectRobot(dr); T.refreshInsp(); var popTxt = document.getElementById('inspInfo').innerHTML;
acc7(2, gkLink(de) === 'disconnected' && de.x === kx && /condition is unknown|Unknown since the link was lost/.test(popTxt) && !opCanManual(dr).ok, 'a disconnected robot stays at its last reported position (true position moved, Grid did not), condition shown as unknown, manual control unavailable');
dr.x -= 150; dr.conn = true; T.closeInspPopup();
// C3 confidence + conflict + freshness
var tE = segIds.filter(id => !GK.seg[id])[0], ra = T.robots.filter(r => r.fleet && r.conn)[0], rb = T.robots.filter(r => r.fleet && r.conn && r !== ra)[0];
segRep(tE, ra, { blocked: true }); var one = gkSeg(tE).word; segRep(tE, rb, { blocked: true }); var two = gkSeg(tE).word; segRep(tE, { id: 'x9', name: 'X' }, { clear: true }); var cf = gkSeg(tE).conflict;
GK.seg[tE].t -= 40; var od = gkSeg(tE).fresh; GK.seg[tE].t -= 100; var uk = gkSeg(tE).fresh;
acc7(3, /one robot/.test(one) && /Confirmed by 2/.test(two) && cf && od === 'outdated' && uk === 'unknown', 'one report = "reported by one robot", two = "confirmed by 2 robots", a contradicting report = conflicting; reports age to outdated, then unknown');
// C4 manual control: only for flagged, responsive, mobile robots; safety stays on
var mr = T.robots.filter(r => r.fleet && r.conn && !(r.delay > 0) && !r.fault && r.life === 'delivering' && !T.inPassage(r))[0];
var normal = opCanManual(mr).ok; mr.fault = 'stuck'; run(2); var can = opCanManual(mr), tk = opTake(mr), x0 = mr.x, y0 = mr.y;
['d', 'a', 's', 'w'].some(k => { T.setKey(k, true); run(2); T.setKey(k, false); return Math.hypot(mr.x - x0, mr.y - y0) > 30; });
var moved = Math.hypot(mr.x - x0, mr.y - y0);
var pp = T.addNpc('elder', mr.x + 44, mr.y, { speed: 0 }), minG = Infinity; T.setKey('d', true); run(1.5, () => { minG = Math.min(minG, Math.hypot(mr.x - pp.x, mr.y - pp.y) - mr.r - pp.r); }); T.setKey('d', false); var held = minG > 0; T.kill(pp);
var back = opReturn(mr); run(3);
var tr = T.robots.filter(r => r.fleet && r.conn && r !== mr && !(r.delay > 0))[0]; tr.tipped = { t: T.simT, ang: 1.4, how: 'knocked onto its side' }; tr.fault = 'tipped'; var tipCan = opCanManual(tr).ok; tr.tipped = null; tr.fault = null;
acc7(4, !normal && can.ok && tk.ok && moved > 30 && held && back.ok && !mr.fault && !mr.opCtl && !tipCan, 'manual control: refused for a normally operating robot, offered for a flagged connected one, drives it (' + Math.round(moved) + ' px), stops for a person ahead, returns to autonomous mode (fault cleared), never offered for an overturned robot');
// C5–C6 recovery personnel journey + food outcome A (restored, delivery continues)
function tipAndRecover(force) {
  enterOperator(9); run(20); INC_CFG.foodForce = force; INC_CFG.damageForce = false;
  var r = T.robots.filter(q => q.fleet && q.conn && !(q.delay > 0) && q.life === 'delivering' && q.order && !T.inPassage(q))[0], o = r.order;
  var inc = interferenceEvent(r).inc; run(14); var dp = opDispatch(r, inc), K = r.crew, d0 = K ? Math.hypot(K.x - r.x, K.y - r.y) : 0, seen = [];
  run(40, () => { if (inc.crewSt && seen[seen.length - 1] !== inc.crewSt) seen.push(inc.crewSt); });
  INC_CFG.foodForce = null; INC_CFG.damageForce = null; return { r: r, o: o, inc: inc, dp: dp, d0: d0, seen: seen };
}
var A = tipAndRecover(true);
acc7(5, A.dp.ok && A.d0 > 300 && A.seen.join('>') === 'Dispatched>Traveling>Arrived>Recovering robot>Completed', 'recovery personnel start ' + Math.round(A.d0 / 30) + ' m away and travel visibly: ' + A.seen.join(' → '));
acc7(6, A.inc.outcome && A.inc.outcome.foodOK && A.inc.outcome.mechOK && (T.robots.indexOf(A.r) >= 0 || A.r.docked) && !A.r.tipped && (A.o.status === 'delivering' || A.o.status === 'delivered') && /food OK/.test(A.inc.log.map(l => l.txt).join(' ')), 'food OK (forced): robot restored and the original order #' + A.o.id + ' continues (' + A.o.status + ')');
var Bo = tipAndRecover(false), rep = T.LW.orders.filter(o => o.replaces === Bo.o.id)[0];
acc7(7, Bo.o.status === 'cancelled' && rep && rep.robot && rep.robot !== Bo.r.label && Bo.r.order !== Bo.o && /Replacement delivery/.test(Bo.inc.log.map(l => l.txt).join(' ')), 'food damaged (forced): order #' + Bo.o.id + ' cancelled, company + restaurant notified, replacement order #' + (rep && rep.id) + ' with a new robot (' + (rep && rep.robot) + '), outcome in the incident history');
var blk = Bo.inc.segs.length ? Bo.inc.segs[0] : null, stillBlocked = blk && (Bo.inc.awaitClear && Bo.inc.awaitClear.length ? T.LW.coord.status(blk) === 'blocked' : true);
acc7(8, !blk || stillBlocked || Bo.inc.clearBy, 'after recovery the segment stays blocked until a robot reports it clear' + (Bo.inc.clearBy ? ' (reopened on ' + Bo.inc.clearBy + '\'s report)' : ''));
// C9 lifecycle: robots stay, return, dock and are reused
enterOperator(4); var made = new Set(); run(300, () => T.robots.forEach(r => { if (r.fleet) made.add(r.id); }));
var docked = T.LW.dock.length, reused = T.LW.orders.filter(o => o.robot && T.LW.orders.some(p => p !== o && p.robot === o.robot)).length, statuses = new Set(T.robots.filter(r => r.fleet).map(r => lifeLabel(r)));
acc7(9, T.LW.stats.delivered >= 6 && made.size + 0 <= T.LIM.robots && (docked > 0 || statuses.has('Returning')) && reused > 0, 'robots never vanish after delivering: ' + T.LW.stats.delivered + ' delivered by ' + made.size + ' robots (' + reused + ' orders reused a robot), ' + docked + ' available at restaurants, statuses ' + Array.from(statuses).join('/'));
// C10 compliance protocol obstacle regression
function vanTrial(on) { T.enterTest(); T.ptStart('comply', on); var inside = 0; while (T.PTS.run && !T.PTS.run.done) { T.sayQ.length = 0; T.modal = null; T.update(0.05); var o = T.PTS.run && T.PTS.run.obst; if (o) T.robots.forEach(r => { if (r.x > o.x && r.x < o.x + o.w && r.y > o.y && r.y < o.y + o.h) inside++; }); } return { inside: inside, res: T.PTS.res.comply[on ? 'on' : 'off'] }; }
var vOff = vanTrial(false), vOn = vanTrial(true);
acc7(10, vOff.inside === 0 && vOn.inside === 0 && vOn.res.violations >= 1 && vOn.res.goal, 'Compliance test: no robot ever drives through the van (OFF and ON); the non-compliant robot is still flagged (' + vOn.res.violations + ')');
// C11 crowd-aware protocol test
var cwOff = T.ptRunSync('crowd', false), cwOn = T.ptRunSync('crowd', true);
acc7(11, !cwOff.goal && cwOn.goal && cwOn.crowdT < cwOff.crowdT && cwOn.held >= 1 && cwOn.resumed >= 1 && cwOn.cwait + cwOn.reroutes >= 2, 'Crowd-Aware test: robots inside dense crowds OFF ' + cwOff.crowdT + ' s vs ON ' + cwOn.crowdT + ' s; ON waits/reroutes ' + (cwOn.cwait + cwOn.reroutes) + ', orders held ' + cwOn.held + ' and resumed ' + cwOn.resumed);
// C12 long session (operator, 40 sim-minutes, all incidents) stays bounded
enterOperator(12); T.EV.rate = 100; var maxR = 0, maxN = 0, maxInc = 0, err7 = null, dupOpen = 0;
try { run(2400, () => { maxR = Math.max(maxR, fleetSize()); maxN = Math.max(maxN, T.npcs.length); var open = {}; T.LW.incidents.forEach(i => { if (i.flow && i.stage !== 'resolved' && i.stage !== 'verified') { if (open[i.rid]) dupOpen++; open[i.rid] = 1; } }); }); } catch (e) { err7 = e; console.log('EXC', e, e.stack); }
acc7(12, !err7 && maxR <= T.LIM.robots && maxN < 40 && T.GRID.events().length <= 300 && T.LW.orders.length < 90 && T.peds.length <= T.LIM.peds && dupOpen === 0 && GK.obst.length <= 30, 'operator session, 40 min with every incident type: no crash, fleet ≤ ' + maxR + '/' + T.LIM.robots + ', helpers ≤ ' + maxN + ', Grid log ' + T.GRID.events().length + ', orders kept ' + T.LW.orders.length + ', never two open incidents for one robot; delivered ' + T.LW.stats.delivered);
// C13 Free Roam: spectator ghost, no inspector tasks, protocol toggle kept
enterRoam(6); run(5); var inAll = T.ALL.indexOf(T.player) >= 0; T.setProtocol(false); var off13 = !T.protocolOn(); T.setProtocol(true);
T.renderLivePanel(true); var rp = document.getElementById('livePanel').innerHTML;
acc7(13, T.mode === 'live' && T.view === 'ped' && !inAll && T.player.r === 12 && gridAlerts().length === 0 && markers().length === 0 && off13 && !/Assignment|tutorial/i.test(rp) && /id="modeSeg"><button data-m="live">🚶 Free Roam<\/button><button data-m="test">/.test(html) && !/data-m="(inspect|operator|roam)"/.test(html), 'Free Roam: pedestrian-sized ghost (not an obstacle), no assignments / alerts, Protocol ON/OFF works; tabs are only Free Roam · Protocol Testing');
// C14 sandbox events grouped into 5 categories, every event still there
T.enterLive(5); SBX.open = true; T.renderLivePanel(true); var sp = document.getElementById('livePanel').innerHTML; SBX.open = false;
acc7(14, (sp.match(/class="evcat"/g) || []).length === 5 && Object.keys(T.EV.enabled).every(k => sp.indexOf('data-fire="' + k + '"') >= 0 && sp.indexOf('data-ek="' + k + '"') >= 0) && !/Scripted demos|data-demo/.test(sp), 'Sandbox Settings: events in 5 categories, every event keeps its toggle + trigger; v5 scripted demos removed');
// C15 legitimate waits are never flagged
enterOperator(8); var falseAb = 0; run(120, () => T.robots.forEach(r => { var w = opAbnormal(r); if (w && !r.fault && legitWhy(r)) falseAb++; }));
acc7(15, falseAb === 0, 'no robot that is waiting legitimately (red light, yielding, Grid hold, robot ahead, obstacle) is flagged abnormal');
/* ================= round 8: one Free Roam city, operator in the Protocol Grid, Sandbox panel, cleanup ================= */
console.log('--- v6 round 8: unified Free Roam, operator in Protocol Grid, sandbox panel, resolved incidents ---');
function acc8(n, ok, msg) { check(ok, 'D' + n + ' ' + msg); if (ok) console.log('  ✓ D' + n, msg); }
enterRoam(14); run(20); var lw0 = T.LW, ids0 = T.robots.map(r => r.id).join(), t0 = T.simT;
T.switchView('grid'); var inGrid = opView(), panG = document.getElementById('livePanel').innerHTML; run(2); T.switchView('ped'); var panP = document.getElementById('livePanel').innerHTML;
acc8(1, inGrid && /id="opInc"/.test(panG) && !/id="opInc"/.test(panP) && T.LW === lw0 && T.simT > t0 && T.mode === 'live', 'Live Map ↔ Protocol Grid switch the same running city (no reload); the operator dashboard appears only in the Protocol Grid view');
SBX.open = true; setBodyMode(); T.renderLivePanel(true); var sbx = document.getElementById('livePanel').innerHTML; SBX.open = false; setBodyMode(); T.renderLivePanel(true);
acc8(2, /id="evPanel"/.test(sbx) && /delivOn/.test(sbx) && /sbxTog/.test(sbx) && T.LW === lw0, 'Sandbox Settings open below the map (events, triggers, simulation settings) without touching the city');
T.switchView('grid'); var vr = T.robots.filter(r => r.fleet && r.conn && !(r.delay > 0) && r.life === 'delivering')[0], vi = interferenceEvent(vr).inc; run(14); opIncAct(vi.id, 'sel'); var popOpen = T.LW.sel === vr && opIncActive(vi);
INC_CFG.foodForce = true; INC_CFG.damageForce = false; opDispatch(vr, vi); run(45); INC_CFG.foodForce = null; INC_CFG.damageForce = null; opRefresh();
var hist = document.getElementById('opHist').innerHTML, act = document.getElementById('opInc').innerHTML;
acc8(3, popOpen && vi.stage === 'resolved' && !opIncActive(vi) && T.LW.sel !== vr && markersOff(vi) && hist.indexOf('#' + vi.id) >= 0 && act.indexOf('data-inc="' + vi.id + '"') < 0 && vi.log.length > 3, 'a resolved incident leaves the active list, the map and its popup at once, and stays in the history with its actions (#' + vi.id + ')');
function markersOff(i) { return !liveIncidents().filter(opIncVisible).some(x => x === i); }
var all = mods.map(m => read(dir + '/' + m)).join('\n') + html;
acc8(4, !/id="bAcc"|id="bSafe"|id="bCh"/.test(html) && !/runDemo|data-demo|Scripted demos/.test(all), 'Accessibility / Safety warnings / Your choices scorecards and the v5 scripted demos are gone');
var dov8 = read(dir + '/operator.js'); dov8 = dov8.slice(dov8.indexOf('function drawOperatorView'), dov8.indexOf('/* ---------- dashboard'));
acc8(5, !/Faded = outdated|Robots are drawn where|People are never shown or tracked: robots/.test(dov8) && /AI reroute/.test(dov8), 'Protocol Grid legend is one compact row (moving, waiting, stopped/offline, incident, congested, blocked, unknown, AI reroute)');
var hudGrid = hudOn(); T.switchView('ped'); var hudPed = hudOn();
acc8(6, !hudGrid && hudPed, 'mini-map only in the Live Map view');
var LS = {}; G.localStorage = { getItem: k => LS[k] || null, setItem: (k, v) => { LS[k] = v; }, removeItem: k => { delete LS[k]; } };
INTRO_SEEN = {}; intro('roam'); var shown = document.getElementById('introCard').dataset.k === 'roam'; document.getElementById('introNo').checked = true; closeIntro();
INTRO_SEEN = {}; document.getElementById('introCard').dataset.k = ''; intro('roam'); var suppressed = document.getElementById('introCard').dataset.k !== 'roam'; intro('roam', true); var reopened = document.getElementById('introCard').dataset.k === 'roam';
acc8(7, shown && introHidden('roam') && suppressed && reopened && /id="helpTop"/.test(html) && /Don't show again/.test(read(dir + '/liveui.js')), 'instructions: "Don\'t show again" is remembered, ❓ Help reopens them');
function sinceRed(g) { var t = (T.simT - REAL.t0) % RSIG.cycle, r0 = g === 'EW' ? RSIG.green : RSIG.cycle / 2 + RSIG.green; return (t - r0 + RSIG.cycle) % RSIG.cycle; }   // seconds since this direction's light turned red (2 s all-red = amber)
// D8–D9 real West Nanjing Rd map behind the Map switch
function realTrial(on) { SBX.map = 'real'; enterLive(42, true); T.EV.on = false; if (!on) T.setProtocol(false); var bad = 0, atVan = 0, o = null; run(120); o = realBlock();
  var maxStill = 0; run(150, () => { REAL.robots.forEach(r => { maxStill = Math.max(maxStill, r.stillT || 0); if (!REAL.G.edges[r.route[r.ri].e]) bad++; if (REAL.obst.indexOf(o) >= 0 && Math.hypot(r.x - o.x, r.y - o.y) < 3 * REAL.PX) atVan++; }); REAL.cars.forEach(c => { var sg = REAL.segs[c.e]; if ((c.fwd && !sg.carF) || (!c.fwd && !sg.carB)) bad++; }); REAL.peds.forEach(p => { if (!REAL.segs[p.e].foot) bad++; }); });
  var st = Object.assign({}, REAL.stats); T.draw(); T.switchView('grid'); T.draw(); T.switchView('ped'); return { st: st, bad: bad, atVan: atVan, maxStill: maxStill }; }
var rOn = realTrial(true), rOff = realTrial(false); var realSrc = read(dir + '/realmap.js') + html;
acc8(8, rOn.bad + rOff.bad === 0 && rOn.atVan + rOff.atVan === 0 && rOn.st.delivered + rOff.st.delivered >= 3 && rOn.maxStill < 60 && rOn.st.reroutes >= 1 && rOff.st.reroutes === 0, 'real map: robots / people / cars stay on their own OSM networks (one-ways kept), restaurants deliver (' + rOn.st.delivered + ' ON / ' + rOff.st.delivered + ' OFF; longest stop ON ' + Math.round(rOn.maxStill) + ' s), a blocked sidewalk → Grid reroutes ' + rOn.st.reroutes + ' (ON) vs robots finding it themselves ' + rOff.st.ownReplans + ' (OFF), nobody drives into the van');
SBX.map = 'fict'; enterLive(3, true);
var uiSrc = read(dir + '/liveui.js') + read(dir + '/protest.js');
acc8(9, !/data-map="fict"|data-ptmap="fict"|Fictional district/.test(uiSrc) && /href="https:\/\/www\.openstreetmap\.org\/copyright"[^>]*>© OpenStreetMap contributors/.test(html), 'single environment: no fictional-district option anywhere in the active UI; "© OpenStreetMap contributors" links to the copyright page');
// D10 real map, increment 1: real narrow lanes coordinate, signals hold cars, people keep arriving from all over the map
function laneTrial(on) { SBX.map = 'real'; enterLive(77, true); T.EV.on = false; if (!on) T.setProtocol(false); var redRun = 0, prev = new Map(), pedMin = 1e9, pedMax = 0, origins = {};
  SBX.deliv = false; var lp = realLanePair(); if (lp) realSendPair(lp); run(60); SBX.deliv = true;
  run(360, k => { REAL.cars.forEach(c => { var pv = prev.get(c); if (pv && pv.e !== c.e) { var sg = REAL.segs[pv.e], n = pv.fwd ? sg.b : sg.a; if (REAL.G.nodes[n].sig && sg.len > 8 * REAL.PX && !realGreen(realSigGroup(sg, n)) && sinceRed(realSigGroup(sg, n)) > 2.1) redRun++; } prev.set(c, { e: c.e, fwd: c.fwd }); });
    if (k % 100 === 0) { pedMin = Math.min(pedMin, REAL.peds.length); pedMax = Math.max(pedMax, REAL.peds.length); REAL.peds.forEach(p => { if (p.route) origins[p.route[0].from] = 1; }); } });
  var ev = T.GRID.events(); SBX.map = 'fict'; return { st: Object.assign({}, REAL.stats), units: Object.keys(REAL.G.units).length, pred: ev.filter(e => e.tag === 'PREDICT').length, redRun: redRun, pedMin: pedMin, pedMax: pedMax, origins: Object.keys(origins).length }; }
var lOn = laneTrial(true), lOff = laneTrial(false); enterLive(3, true);
acc8(10, lOn.units > 20 && lOn.st.headOnT < 5 && lOff.st.headOnT > 10 && lOn.redRun + lOff.redRun <= 2 && lOn.pedMin >= 80 && lOn.origins >= 30 && lOn.st.delivered >= 5,
  'real map: ' + lOn.units + ' real narrow lanes are Grid units (ON predicted ' + lOn.pred + ' conflicts, head-on ' + Math.round(lOn.st.headOnT) + ' s vs OFF ' + Math.round(lOff.st.headOnT) + ' s); cars respect signals (' + (lOn.redRun + lOff.redRun) + ' late crossings); ' + lOn.pedMin + '–' + lOn.pedMax + ' people arriving from ' + lOn.origins + ' places; ' + lOn.st.delivered + ' deliveries');
// D11 real map, increment 2: incidents, operator tools, recovery crews, food outcome, manual control, long session
(function () {
  function pick() { return REAL.robots.filter(r => r.conn && !r.fault && r.life === 'delivering' && !realUnitAt(r))[0]; }
  SBX.map = 'real'; enterLive(55, true); T.EV.on = false; run(60);
  var a = pick(); INC_CFG.foodForce = false; INC_CFG.damageForce = false; var ia = interferenceEvent(a).inc; run(15); var blockedA = ia.blockedEdge && T.LW.coord.status(ia.blockedEdge) === 'blocked';
  var seen = []; opDispatch(a, ia); run(330, () => { if (ia.crewSt && seen[seen.length - 1] !== ia.crewSt) seen.push(ia.crewSt); }); INC_CFG.foodForce = null; INC_CFG.damageForce = null;
  var b = pick(); motorFault(b); run(30); var ib = opIncFor(b); var needB = ib && ib.needPeople; opDispatch(b, ib); run(330);
  var c = pick(); c.fault = 'stuck'; run(16); var can = opCanManual(c).ok, x0 = c.x, y0 = c.y; opTake(c); ['d', 's', 'a', 'w'].some(k => { T.setKey(k, true); run(2); T.setKey(k, false); return Math.hypot(c.x - x0, c.y - y0) > 35; }); var mv = Math.hypot(c.x - x0, c.y - y0); opReturn(c); run(5); var cFault = c.fault;   // checked now: with every event on by default, c can meet a NEW incident during the 20-min run
  var e = pick(); e.conn = false; run(8); var discOK = gkLink(GK.rob[e.id]) === 'disconnected' && !opCanManual(e).ok;
  T.switchView('grid'); var pr = REAL.robots.filter(q => GK.rob[q.id] && gkLink(GK.rob[q.id]) === 'connected')[0]; T.selectRobot(pr); T.refreshInsp(); var pop = /Reported by the robot/.test(document.getElementById('inspInfo').innerHTML); T.draw(); T.switchView('ped');
  T.EV.on = true; T.EV.rate = 100; var maxF = 0, err = null; try { run(1200, () => { maxF = Math.max(maxF, REAL.robots.length + REAL.dock.length); }); } catch (x) { err = x; }
  var aBack = a.life !== 'maintenance' && !a.outT && (REAL.robots.indexOf(a) >= 0 || REAL.dock.some(d => d.r === a));   // the recovered robot is back in service (any task)
  var st = REAL.stats; SBX.map = 'fict'; enterLive(3, true);
  console.log('    D11 detail', JSON.stringify({ blockedA: blockedA, seen: seen.length, foodOK: ia.outcome && ia.outcome.foodOK, rep: ia.replacement, life: a.life, needB: needB, stB: ib && ib.stage, bGone: T.robots.indexOf(b) < 0, can: can, mv: Math.round(mv), cf: cFault, discOK: discOK, pop: pop, err: err && String(err), maxF: maxF, del: st.delivered }));
  acc8(11, blockedA && seen.join('>') === 'Dispatched>Traveling>Arrived>Recovering robot>Completed' && ia.outcome && !ia.outcome.foodOK && ia.replacement && ia.replacement !== 'none (no robot free)' && aBack &&
    needB && ib.stage === 'resolved' && T.robots.indexOf(b) < 0 && can && mv > 30 && !cFault && discOK && pop && !err && maxF <= T.LIM.robots && st.delivered >= 15,
    'real map: interference → segment blocked → operator dispatch → crew ' + seen.length + ' stages → food damaged → replacement ' + ia.replacement + '; motor fault waits for the operator and leaves service; manual control drives a stuck robot ' + Math.round(mv / 30) + ' m; disconnected robot = last known only; operator popup; 20 min of events: ' + st.delivered + ' deliveries, fleet ≤ ' + maxF + (err ? ' ERROR ' + err : ''));
})();
// D12 real-map Protocol Testing (increment 3): the same runner and measurements on real places
(function () {
  T.enterTest(); ptSetMap('real'); var R = {}, ok = true, out = [];
  var lostLog = '';
  ['conflict', 'headon', 'fair', 'observe', 'comply', 'lost', 'people', 'stranded', 'interfere', 'crowd'].forEach(function (id) { R[id] = { off: T.ptRunSync(id, false), on: T.ptRunSync(id, true) };
    if (id === 'lost') { var sb = T.PTS.run && T.PTS.run.subject, li = sb && T.LW.incidents.filter(function (i) { return i.flow && i.robot === sb; })[0]; lostLog = li ? li.log.map(function (l) { return Math.round(l.t - T.PTS.run.t0) + ' ' + l.txt.slice(0, 60); }).join(' | ') : 'no incident; conn ' + (sb && sb.conn) + ' ops ' + (T.LW.ops || []).length; } });
  var h = R.headon, f = R.fair, o = R.observe, l = R.lost, st = R.stranded, it = R.interfere;
  var checks = [['head-on ' + h.off.headOn + '→' + h.on.headOn + ' s', h.on.headOn < h.off.headOn && h.on.goal], ['fairness waiting ' + (f.off.waitM + f.off.waitE) + '→' + (f.on.waitM + f.on.waitE) + ' s', f.on.waitM + f.on.waitE < f.off.waitM + f.off.waitE && f.on.goal],
    ['shared observation: van reached ' + o.off.reachedObst + '→' + o.on.reachedObst + ', reroutes ' + o.on.reroutes, o.on.reachedObst === 0 && o.on.reroutes >= 1], ['lost contact detected ' + l.on.detect + ' s, cleared ' + l.on.resolved + ' s (OFF never)', l.off.detect == null && l.on.goal],
    ['stranded detected ' + st.on.detect + ' s (OFF never)', st.off.detect == null && st.on.goal], ['interference corroborated ' + it.on.corrob + ' (OFF 0)', !it.off.corrob && it.on.goal],
    ['conflict head-on ' + R.conflict.off.headOn + '→' + R.conflict.on.headOn + ' s, predicted ' + R.conflict.on.predicted, R.conflict.on.goal && !R.conflict.off.goal && R.conflict.on.predicted >= 1],
    ['compliance violations ' + R.comply.on.violations + ' (OFF 0)', R.comply.on.goal && !R.comply.off.goal], ['people touched ' + R.people.off.contacts + '/' + R.people.on.contacts, R.people.on.goal],
    ['crowd: waits ' + R.crowd.on.cwait + ', orders held ' + R.crowd.on.held + ' → resumed ' + R.crowd.on.resumed, R.crowd.on.goal && !R.crowd.off.goal]];
  checks.forEach(function (c) { out.push(c[0]); if (!c[1]) { ok = false; out[out.length - 1] += ' ✗'; } });
  ptSetMap('fict');
  acc8(12, ok, 'real-map Protocol Testing: ' + out.join(' · ') + (ok ? '' : ' :: lost log: ' + lostLog));
})();
// D14 real map rules round: access per entity, exits, widths, curb ramps, turn restrictions, sandbox, crews, player, map cleanup
(function () {
  SBX.map = 'real'; enterLive(91, true); T.EV.on = false; run(20);
  var carBad = 0, pedBad = 0, robotBad = 0, rampStop = 0, c0 = REAL.cars.slice();
  run(240, function () { REAL.cars.forEach(c => { var sg = REAL.segs[c.e]; if (!(sg.carF || sg.carB) || REAL_DIMS.carExcluded.indexOf(sg.hw) >= 0) carBad++; });
    REAL.peds.forEach(p => { if (!REAL.segs[p.e].foot) pedBad++; }); REAL.robots.forEach(r => { if (!REAL.segs[r.route[r.ri].e].robot) robotBad++; if (/RED SIGNAL|KEEPING THE CURB/.test(r.ov && r.ov[0] || '') && realOnRamp(r)) rampStop++; }); });
  var carsLeft = c0.filter(c => REAL.cars.indexOf(c) < 0).length, narrowClosed = Object.keys(REAL.segs).filter(k => /footway|path/.test(REAL.segs[k].hw) && !REAL.segs[k].robot).length;
  var wide = Object.keys(REAL.segs).filter(k => !REAL.segs[k].shared && REAL.segs[k].hw === 'secondary').every(k => REAL.segs[k].sw >= 4.5 * REAL.PX), lanesNarrow = Object.keys(REAL.G.units).length > 20;
  // turn restrictions in the navigation itself: a forbidden transition is refused
  var t = REAL.turns.filter(x => x.via && /^no_(left|right)/.test(x.kind))[0], fs = t && Object.keys(REAL.segs).map(k => REAL.segs[k]).filter(q => q.osm === t.from && (q.a === t.via || q.b === t.via))[0], ts = t && Object.keys(REAL.segs).map(k => REAL.segs[k]).filter(q => q.osm === t.to && (q.a === t.via || q.b === t.via))[0];
  var turnOK = !!(t && fs && ts && !realTurnOK(fs, t.via, ts));
  var p0 = REAL.peds.slice(), sp = realSpawnMany(30), kept = p0.every(p => REAL.peds.indexOf(p) >= 0 || p.gone || p.leave);
  var got = realDispatchMany(6, 'mixed'), stores = new Set(got.map(r => r.fromNode)).size, cos = new Set(got.map(r => r.co)).size;
  var ev = T.fireEvent('interference', false), inc = ev && ev.res.inc, kr = ev && ev.res.robot; run(15); opDispatch(kr, inc); var K = kr && kr.crew, d0 = K ? Math.hypot(K.x - kr.x, K.y - kr.y) / REAL.PX : 0, onFoot = 0, steps = 0;
  run(330, () => { if (K && !K.atRobot && K.e && !K.leaving) { steps++; if (REAL.segs[K.e].foot) onFoot++; } });
  SBX.pspeed = 2; var sp2 = 0, offG = 0; T.setKey('d', true); run(1, () => { var q0 = T.player._q || [T.player.x, T.player.y]; sp2 = Math.max(sp2, Math.hypot(T.player.x - q0[0], T.player.y - q0[1]) * 20); T.player._q = [T.player.x, T.player.y]; if (!realOnFootGround(T.player.x, T.player.y)) offG++; }); T.setKey('d', false); delete T.player._q; SBX.pspeed = 1;   // fastest step = the Fast profile (330 px/s), never off the pedestrian ground
  T.switchView('grid'); var hudG = hudOn(); T.draw(); T.switchView('ped'); T.draw();
  var rsrc = read(dir + '/realmap.js'), clean = !/West Nanjing Rd \(real map\) ·|'© OpenStreetMap contributors', W - 101/.test(rsrc) && /openstreetmap\.org\/copyright/.test(html) && /function realMiniMap/.test(rsrc) && /\} else realMiniMap\(\);/.test(rsrc);
  SBX.map = 'fict'; enterLive(3, true);
  var ok = carBad + pedBad + robotBad === 0 && carsLeft > 20 && REAL.carEntries.length > 0 && narrowClosed > 0 && wide && lanesNarrow && rampStop === 0 && turnOK && sp === 30 && kept && got.length === 6 && stores >= 4 && cos === 2 && inc && d0 > 50 && onFoot === steps && steps > 0 && inc.stage === 'resolved' && Math.abs(sp2 - 330) < 20 && offG === 0 && !hudG && clean;
  acc8(14, ok, 'real-map rules: cars only on vehicle roads (' + carsLeft + ' left through exits, new ones enter), people / robots on their own networks, ' + narrowClosed + ' footpaths too narrow for robots, wider sidewalks with lanes still narrow, no robot waits on a curb ramp, OSM turn restriction enforced, +30 people kept everyone, 6 robots from ' + stores + ' restaurants (both companies), interference → crew walked ' + Math.round(d0) + ' m on footpaths → resolved, player speed 2×, mini-map only in Live Map, captions removed, attribution in the footer' +
    (ok ? '' : ' :: ' + JSON.stringify({ carBad: carBad, pedBad: pedBad, robotBad: robotBad, carsLeft: carsLeft, wide: wide, rampStop: rampStop, turnOK: turnOK, sp: sp, kept: kept, got: got.length, stores: stores, cos: cos, d0: d0, onFoot: onFoot, steps: steps, stage: inc && inc.stage, sp2: sp2, hudG: hudG, clean: clean })));
})();
function sinceRed_unused(g) { var t = (T.simT - REAL.t0) % RSIG.cycle, r0 = g === 'EW' ? RSIG.green : RSIG.cycle / 2 + RSIG.green; return (t - r0 + RSIG.cycle) % RSIG.cycle; }   // seconds since this direction's light turned red (2 s all-red = amber)
// D15 pedestrians pass robots, additive spawning, no manual robot cap, traffic, crosswalks + signals everywhere, crews from anywhere
(function () {
  SBX.map = 'real'; enterLive(93, true); T.EV.on = false; run(30);
  var rev = 0, through = 0, prev = new Map(), passEv = 0, redEnter = 0, carRed = 0, pc = new Map();
  run(300, function () {
    REAL.peds.forEach(function (p) { var pv = prev.get(p); if (pv && pv.e === p.e && pv.fwd !== p.fwd && !p.route) {} if (pv && pv.e === p.e && pv.fwd !== p.fwd && p.route && !p.crewFor && !(p.detourT > T.simT - 0.2)) rev++;   /* a deliberate new route after waiting is a detour, not a reversal */ 
      REAL.robots.forEach(function (o) { if (Math.hypot(o.x - p.x, o.y - p.y) < o.r + p.r - 2 && !(p.ghostT > T.simT)) through++; });
      if (pv && pv.e !== p.e && p.route) { var sg = REAL.segs[pv.e], n = pv.fwd ? sg.b : sg.a; if (REAL.G.nodes[n].sig && sg.len > 8 * REAL.PX && !realGreen(realSigGroup(sg, n)) && sinceRed(realSigGroup(sg, n)) > 2.1) redEnter++; }
      prev.set(p, { e: p.e, fwd: p.fwd }); });
    REAL.cars.forEach(function (c) { var pv = pc.get(c); if (pv && pv.e !== c.e) { var sg = REAL.segs[pv.e], n = pv.fwd ? sg.b : sg.a; if (REAL.G.nodes[n].sig && sg.len > 8 * REAL.PX && !realGreen(realSigGroup(sg, n)) && sinceRed(realSigGroup(sg, n)) > 2.1) carRed++; } pc.set(c, { e: c.e, fwd: c.fwd }); });
  });
  var xj = REAL.xings.length, junc = Object.keys(REAL.G.nodes).filter(function (id) { return REAL.carSegs.filter(function (k) { return REAL.segs[k].a === id || REAL.segs[k].b === id; }).length >= 3; }).length;
  var n0 = REAL.peds.length, keep = REAL.peds.slice(); realSpawnMany(15); var n1 = REAL.peds.length; realSpawnMany(15); var n2 = REAL.peds.length, kept = keep.every(function (p) { return REAL.peds.indexOf(p) >= 0; });
  var r0 = REAL.robots.length + REAL.dock.length, made = 0; for (var i = 0; i < 4; i++) made += realDispatchMany(10, 'mixed').length; var fleet = REAL.robots.length + REAL.dock.length;
  var cars = REAL.cars.length, entries = REAL.carEntries.length, starts = [];
  for (var c = 0; c < 2; c++) { var ev = T.fireEvent('interference', false), kr = ev && ev.res.robot; run(14); opDispatch(kr, ev.res.inc); var K = kr && kr.crew; if (K) starts.push([Math.round(Math.hypot(K.x - kr.x, K.y - kr.y) / REAL.PX), K.route[0].from]); run(2); }
  SBX.map = 'fict'; enterLive(3, true);
  var ok = rev === 0 && through === 0 && redEnter === 0 && carRed === 0 && xj > 40 && junc > 10 && n1 === n0 + 15 && n2 === n0 + 30 && kept && made === 40 && fleet > T.LIM.robots && fleet === r0 + 40 && cars > 40 && starts.length === 2 && starts[0][1] !== starts[1][1] && starts.every(function (s) { return s[0] > 50; });
  acc8(15, ok, 'people pass robots (0 on-the-spot reversals, 0 overlaps, ' + (REAL.stats.pedDetours || 0) + ' detours), nobody enters a red crossing; ' + xj + ' zebra crossings at ' + junc + ' junctions with signals; spawn +15 +15 → ' + n0 + '→' + n1 + '→' + n2 + ' (all kept); 40 manual robots on top → fleet ' + fleet + ' (no cap); ' + cars + ' cars from ' + entries + ' entries; crews start ' + starts.map(function (s) { return s[0] + ' m'; }).join(' / ') + ' away at different places' +
    (ok ? '' : ' :: ' + JSON.stringify({ rev: rev, through: through, redEnter: redEnter, carRed: carRed, xj: xj, junc: junc, n0: n0, n1: n1, n2: n2, kept: kept, made: made, fleet: fleet, r0: r0, cars: cars, starts: starts })));
})();
// D16 cars stop only for a reason, robots never on a carriageway, crews never inside robots, lifecycle, and PROTOCOL PARITY on both maps
(function () {
  SBX.map = 'real'; enterLive(95, true); T.EV.on = false; run(20);
  var PX = REAL.PX, randomStop = 0, carSamples = 0, offPath = 0, crewOverlap = 0, sameRest = 0, diffRest = 0, seenDock = 0;
  var jR = {}; Object.keys(REAL.segs).forEach(function (k) { var g0 = REAL.segs[k], R = (g0.shared ? g0.width || 0 : g0.off + g0.sw / 2) + 2 * PX; [g0.a, g0.b].forEach(function (n) { jR[n] = Math.max(jR[n] || 9 * PX, R); }); });   // the junction box: crossings run across it
  function onCarriageway(x, y, own) { return REAL.carSegs.some(function (k) { var g0 = REAL.segs[k], na = REAL.G.nodes[g0.a], nb = REAL.G.nodes[g0.b]; if (own && (own.a === g0.a || own.a === g0.b || own.b === g0.a || own.b === g0.b) && Math.min(Math.hypot(x - na.x, y - na.y), Math.hypot(x - nb.x, y - nb.y)) < 14 * PX) return false; /* acute junction: the side street's sidewalk starts beside the main road */ if (Math.hypot(x - na.x, y - na.y) < jR[g0.a] || Math.hypot(x - nb.x, y - nb.y) < jR[g0.b]) return false;
    for (var i = 1; i < g0.pts.length; i++) { var a = g0.pts[i - 1], b = g0.pts[i], dx = b[0] - a[0], dy = b[1] - a[1], L2 = dx * dx + dy * dy || 1, u = Math.max(0, Math.min(1, ((x - a[0]) * dx + (y - a[1]) * dy) / L2)); if (Math.hypot(a[0] + u * dx - x, a[1] + u * dy - y) < g0.cw / 2 - .4 * PX) return true; } return false; }); }
  var origin = new Map(); REAL.robots.forEach(function (r) { origin.set(r, r.fromNode); });
  run(300, function (k) {
    if (k % 10) return;
    REAL.cars.forEach(function (c) { carSamples++; if (c.v > .3 * PX) return; var sg = REAL.segs[c.e], left = sg.len - c.s, endN = c.fwd ? sg.b : sg.a, xg = REAL.xingOf[endN + '|' + c.e], line = xg ? xg.at + 1.5 * PX : 2 * PX;
      var carAhead = REAL.cars.some(function (o) { if (o === c) return false; var dx = o.x - c.x, dy = o.y - c.y, f = dx * c.hx + dy * c.hy; return f > 0 && f < 12 * PX && Math.abs(-dx * c.hy + dy * c.hx) < 1.5 * PX; });
      if (!carAhead && !(left < line + 3 * PX) && c.s > 2 * PX) randomStop++; });
    REAL.robots.forEach(function (r) { var st0 = r.route && r.route[r.ri]; if (onCarriageway(r.x, r.y, st0 && REAL.segs[st0.e])) offPath++; if (r.life === 'returning' && origin.has(r)) { if (r.depot === origin.get(r)) sameRest++; else diffRest++; origin.delete(r); } if (!origin.has(r) && r.life === 'delivering') origin.set(r, r.fromNode); });
    seenDock = Math.max(seenDock, REAL.dock.length);
  });
  var cars = { randomStop: randomStop, samples: carSamples, offPath: offPath, diffRest: diffRest, sameRest: sameRest, dock: seenDock };
  // crews: never inside a robot, arrive by walking
  var ev = T.fireEvent('interference', false), kr = ev && ev.res.robot; run(14); opDispatch(kr, ev.res.inc); var K = kr && kr.crew;
  run(300, function () { if (K && !K.atRobot) REAL.robots.forEach(function (o) { if (Math.hypot(o.x - K.x, o.y - K.y) < o.r + K.r - 1) crewOverlap++; }); });
  var crewOK = K && ev.res.inc.stage === 'resolved' && crewOverlap === 0;
  // protocol parity: the SAME coordinator (coord.js createCoordinator) on both maps; same scenario types
  var par = {}; ['fict', 'real'].forEach(function (m) { T.enterTest(); ptSetMap(m); par[m] = {}; ['conflict', 'observe', 'lost', 'people'].forEach(function (id) { par[m][id] = { off: T.ptRunSync(id, false), on: T.ptRunSync(id, true) }; }); });
  ptSetMap('fict'); SBX.map = 'fict'; enterLive(3, true);
  var pr = {}; ['fict', 'real'].forEach(function (m) { var P = par[m]; pr[m] = { conflict: P.conflict.on.goal === true && P.conflict.on.headOn < P.conflict.off.headOn, reroute: P.observe.on.goal === true && P.observe.on.reroutes >= 1, lost: P.lost.on.goal === true && P.lost.off.detect == null, people: P.people.on.goal === true }; });
  var shared = /createCoordinator\(\{ graph: REAL\.G/.test(read(dir + '/realmap.js')) && /createCoordinator\(\{ graph: G/.test(read(dir + '/fleet.js')) && !/West Nanjing|REAL\./.test(read(dir + '/coord.js'));
  var parity = ['conflict', 'reroute', 'lost', 'people'].every(function (k) { return pr.fict[k] && pr.real[k]; });
  var ok = randomStop === 0 && offPath === 0 && diffRest >= 1 && diffRest >= sameRest && seenDock >= 1 && crewOK && shared && parity;
  acc8(16, ok, 'cars never stop without a reason (' + carSamples + ' samples), robots never on a carriageway, ' + diffRest + ' robots returned to a different restaurant (' + sameRest + ' to their own), parked robots stay visible; crew walked in and never touched a robot; ONE coordinator on both maps; parity fictional / real: ' + JSON.stringify(pr) + (ok ? '' : ' :: ' + JSON.stringify(cars) + ' crewOK ' + crewOK + ' overlap ' + crewOverlap + ' shared ' + shared + ' people ' + JSON.stringify({ f: par.fict.people.on, r: par.real.people.on }).slice(0, 400)));
})();
// D17 Shanghai transfer: operator panel in the real Protocol Grid, uncertainty levels from real robots, anti-hoarding slot window, reporting scene, click-to-place
(function () {
  var early = 0, slots = 0, em0 = T.GRID.emit;
  T.GRID.emit = function (tag, txt, id) { if (tag === 'SLOT' && REAL.coord) { var r = REAL.robots.filter(q => q.id === id)[0], cw = REAL.coord.cfg.claimWindow * REAL.coord.cfg.speed; if (r) { slots++; var d = REAL.segs[r.route[r.ri].e].len - r.s, k = r.ri + 1; while (k < r.route.length && !REAL.G.edges[r.route[k].e].unit) { d += REAL.segs[r.route[k].e].len; k++; } if (REAL.G.edges[r.route[r.ri].e].unit) d = 0; if (d > cw + 1) early++; } } return em0.apply(this, arguments); };
   // installed first: each coordinator keeps the emit function it was created with
  SBX.map = 'real'; enterLive(17, true); T.EV.on = false; run(60);
  T.switchView('grid'); renderLivePanel(true); var panel = document.getElementById('livePanel').innerHTML, opPanel = /Active incidents/.test(panel) && /What the Grid knows/.test(panel);
  var noPeople = /if \(!grid\) REAL\.peds\.forEach/.test(read(dir + '/realmap.js'));   // the Protocol Grid draw never includes people
  T.switchView('ped');
  var observed = Object.keys(REAL.G.edges).filter(id => GK.seg[id]).length, tE = Object.keys(REAL.G.edges).filter(id => !GK.seg[id] && !REAL.G.edges[id].unit)[0];
  var ra = REAL.robots.filter(r => r.conn)[0], rb = REAL.robots.filter(r => r.conn && r !== ra)[0];
  segRep(tE, ra, { blocked: true }); var one = gkSeg(tE).word; segRep(tE, rb, { blocked: true }); var two = gkSeg(tE).word; segRep(tE, { id: 'x9', name: 'X' }, { clear: true }); var cf = gkSeg(tE).conflict;
  GK.seg[tE].t -= 40; var od = gkSeg(tE).fresh; GK.seg[tE].t -= 100; var uk = gkSeg(tE).fresh;
  var unc = /one robot/.test(one) && /Confirmed by 2/.test(two) && cf && od === 'outdated' && uk === 'unknown';
  // crowd-aware dispatch hold on real streets: every route to the building passes a sidewalk robots report as crowded → the restaurant holds the order, then dispatches it once robots report it clear
  var ha = String(REAL.depots[0][7]), hb = String(REAL.depots[6][7]), adj = REAL.G.adj[hb].filter(id => !REAL.G.edges[id].cross), rep0 = REAL.robots.filter(r => r.conn)[0], h0 = REAL.stats.held, r0 = REAL.stats.resumed || 0;
  adj.forEach(id => REAL.coord.observe(rep0.id, { crowd: [{ e: id, n: 30 }], blocked: [], clear: [] })); var congested = adj.every(id => REAL.coord.status(id) === 'congested');
  var sentNow = realOrder(ha, hb, 'M', 'hold test'), heldOK = !sentNow && REAL.stats.held === h0 + 1;
  adj.forEach(id => REAL.coord.observe(rep0.id, { crowd: [{ e: id, n: 0 }], blocked: [], clear: [id] })); run(30);
  var hold = congested && heldOK && (REAL.stats.resumed || 0) === r0 + 1;
  // click-to-place was removed (2026-12-02): clicking the map next to a restaurant or on a sidewalk places nothing
  var d0 = REAL.depots[0], n0 = REAL.G.nodes[String(d0[7])], nr0 = REAL.robots.length + REAL.dock.length, p0 = REAL.peds.length, fs = REAL.segs[REAL.footSegs[3]], mid = fs.pts[Math.floor(fs.pts.length / 2)];
  SBX.open = true; realClick(n0.x + 20, n0.y + 20); realClick(mid[0], mid[1]);
  var place = typeof realPlaceAt === 'undefined' && REAL.robots.length + REAL.dock.length === nr0 && REAL.peds.length <= p0;
  // anti-hoarding: every slot the Grid grants on the real map goes to a robot within the claim window of the lane
  T.enterTest(); ptSetMap('real');
  var Cf = T.ptRunSync('conflict', true), F = T.ptRunSync('fair', true); T.GRID.emit = em0; var noFalse = Cf.violations === 0 && F.violations === 0;   // robots that follow a reroute are never flagged later
  var rOff = T.ptRunSync('report', false), rOn = T.ptRunSync('report', true);
  var rep = rOn.record === 'yes' && rOn.goal === true && rOn.reroutes >= 1 && rOff.record === 'no' && rOff.reroutes === 0;
  ptSetMap('fict'); SBX.map = 'fict'; enterLive(3, true);
  var ok = opPanel && noPeople && observed > 5 && unc && place && slots >= 1 && early === 0 && rep && noFalse && hold;
  acc8(17, ok, 'real map: operator incident panel in the Protocol Grid' + (opPanel ? '' : ' ✗') + ', no people drawn there; ' + observed + ' segments observed by real robots; one report = "one robot", two = "confirmed by 2", contradiction = conflicting, ages to outdated → unknown' + (unc ? '' : ' ✗') +
    '; order held while every route is crowded, dispatched once robots report it clear' + (hold ? '' : ' ✗ ' + JSON.stringify([congested, sentNow, heldOK, REAL.stats.resumed])) + '; map clicks place nothing (click-to-place removed)' + (place ? '' : ' ✗ ' + JSON.stringify([pr.msg, pp.msg, placed])) + '; anti-hoarding: ' + slots + ' slots granted, ' + early + ' beyond the claim window; false compliance flags ' + (Cf.violations + F.violations) + '; operator report: shared record ON (' + rOn.reroutes + ' reroutes) vs hotline OFF (' + rOff.reroutes + ')' + (rep ? '' : ' ✗'));
})();
// D18 2026-12-02 round: no click-to-place / "near you" options, every event on by default, walker on pedestrian ground, physical recovery
(function () {
  SBX.map = 'real'; T.enterLive(18, true);
  var allOn = T.EV.on === true && Object.keys(EVT).every(k => T.EV.enabled[k] === 1);
  SBX.open = true; renderLivePanel(true); var html = document.getElementById('livePanel').innerHTML;
  var noBtn = !/Click to place|near you|nearest you|data-real="place|data-real="people"|data-real="robot"/.test(html) && typeof realPlaceAt === 'undefined' && typeof realPeopleHere === 'undefined' && typeof realRobotHere === 'undefined';
  var boxes = (html.match(/data-ek="/g) || []).length, checked = (html.match(/data-ek="[a-z]+" checked/g) || []).length;
  // the toggles drive the real event logic: only the enabled type can fire; a new session switches every type back on
  Object.keys(EVT).forEach(k => T.EV.enabled[k] = 0); T.EV.enabled.obstacle = 1; T.EV.rate = 100; T.EV.next = 0; T.EV.active = []; var n0 = T.EV.seq; run(1);
  var fired = T.EV.active.concat(T.EV.done).filter(e => e.id > n0).map(e => e.key), onlyOn = fired.length >= 1 && fired.every(k => k === 'obstacle');
  T.enterLive(19, true); var again = T.EV.on && Object.keys(EVT).every(k => T.EV.enabled[k] === 1);
  // walker: Fast profile, a square of WASD walks; every position on pedestrian ground, never in a building or a robot, never onto a crossing without walk time
  T.EV.on = false; SBX.pspeed = 2; var off = 0, inB = 0, inR = 0, red = 0, moved = 0, prevZ = realStripAt(T.player.x, T.player.y);
  ['d', 's', 'a', 'w', 'd', 'w'].forEach(function (k) { T.setKey(k, true); run(4, function () { var x = T.player.x, y = T.player.y, z = realStripAt(x, y);
    if (!realOnFootGround(x, y)) off++; if (realInBuilding(x, y)) inB++; if (REAL.robots.some(o => Math.hypot(o.x - x, o.y - y) < o.r + RPLAYER.r * REAL.PX - 1)) inR++;
    if (z && !prevZ && z.sig && !realGreen(realSigGroup(REAL.segs[z.seg], z.node) === 'EW' ? 'NS' : 'EW')) red++; prevZ = z; moved++; }); T.setKey(k, false); });
  SBX.pspeed = 1; var walker = off === 0 && inB === 0 && inR === 0 && red === 0;
  // recovery: the technician walks to the robot, stops beside it (no jump), repairs on site with progress, and only then the robot returns to service
  var emits = [], em0 = T.GRID.emit; T.GRID.emit = function (k, txt) { emits.push(k + ' ' + txt); return em0.apply(this, arguments); };
  var ev = T.fireEvent('interference', false), kr = ev && ev.res.robot, inc = ev && ev.res.inc; run(14); opDispatch(kr, inc); var K = kr && kr.crew;
  var arriveJump = null, arriveD = null, workEarly = 0, outDuring = 0, workTicks = 0, back = null, maxProg = 0, wasAt = false, px = K ? K.x : 0, py = K ? K.y : 0, d0 = K ? Math.hypot(K.x - kr.x, K.y - kr.y) / REAL.PX : 0;
  run(330, function () { if (!K) return;
    if (K.atRobot && !wasAt) { arriveJump = Math.hypot(K.x - px, K.y - py) / REAL.PX; arriveD = Math.hypot(K.x - kr.x, K.y - kr.y) / REAL.PX; wasAt = true; }
    if (inc.workT && !wasAt) workEarly++;
    if (inc.crewSt === 'Recovering robot') { workTicks++; if ((kr.tipped || kr.fault) && /UNDER REPAIR/.test(kr.ov ? kr.ov[0] : '')) outDuring++; maxProg = Math.max(maxProg, crewProgress(inc) || 0); }
    if (back == null && inc.crewSt === 'Completed') back = !kr.tipped && !kr.fault;
    px = K.x; py = K.y; });
  T.GRID.emit = em0;
  var told = emits.some(t => /Repair completed on site/.test(t)), hist = LW.incidents.indexOf(inc) >= 0 && (inc.stage === 'resolved' || inc.stage === 'verified');
  var rec = !!K && d0 > 20 && wasAt && arriveJump < 0.5 && arriveD < 2.4 && workEarly === 0 && workTicks >= 200 && outDuring >= workTicks - 2 && maxProg > .95 && back === true && told && hist;
  ptSetMap('fict'); SBX.map = 'fict'; T.enterLive(3, true);
  acc8(18, allOn && noBtn && boxes === Object.keys(EVT).length && checked === boxes && onlyOn && again && walker && rec,
    'Sandbox: no click-to-place / "near you" buttons' + (noBtn ? '' : ' ✗') + '; all ' + boxes + ' event types + random events ON in a new session (' + checked + ' ticked), toggles drive the real event logic' + (onlyOn && again ? '' : ' ✗ ' + JSON.stringify([fired, again])) +
    '; walker (Fast) ' + moved + ' ticks: off pedestrian ground ' + off + ', in buildings ' + inB + ', inside robots ' + inR + ', onto a red crossing ' + red +
    '; recovery: technician from ' + Math.round(d0) + ' m, stopped ' + (arriveD != null ? arriveD.toFixed(1) : '?') + ' m from the robot (last step ' + (arriveJump != null ? arriveJump.toFixed(2) : '?') + ' m, no teleport), repaired on site ' + (workTicks / 20).toFixed(1) + ' s with progress to ' + Math.round(maxProg * 100) + ' %, robot out of service throughout' + (outDuring >= workTicks - 2 ? '' : ' ✗') + ', back in service only after, Grid told' + (told ? '' : ' ✗') + ', incident kept in history' + (hist ? '' : ' ✗'));
})();
SBX.map = 'real'; T.enterLive(4, true); SBX.open = true; renderLivePanel(true); var liveHTML = document.getElementById('livePanel').innerHTML; T.switchView('grid'); renderLivePanel(true); var gridHTML = document.getElementById('livePanel').innerHTML; T.switchView('ped'); SBX.open = false;
T.enterTest(); ptSetMap('real'); var testHTML = ''; ['conflict', 'report', 'crowd'].forEach(id => { T.PTS.sel = id; renderLivePanel(true); testHTML += document.getElementById('livePanel').innerHTML; });
var fictWords = /Fictional district|vendor-stall|Wuding|Changde|Xikang/;
acc8(13, DEFAULT_MAP.roam === 'real' && DEFAULT_MAP.test === 'real' && DEFAULT_MAP.realOn && !fictWords.test(liveHTML + gridHTML + testHTML) && /evOn/.test(liveHTML) && !/Click to place|near you|nearest you/.test(liveHTML) && /Active incidents/.test(gridHTML) && /real narrow lane/.test(testHTML),
  'a fresh page opens Free Roam and Protocol Testing on West Nanjing Rd only; Sandbox (events, no click-to-place / nearest-you buttons), operator panel and Protocol Testing texts never mention the fictional district');
ptSetMap('fict'); SBX.map = 'fict'; T.enterLive(3, true);
console.log(fails ? fails + ' check(s) FAILED' : 'ALL CHECKS PASSED');
if (isNode && fails) process.exit(1);
