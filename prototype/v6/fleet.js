/* Shanghai Trust Protocol v6 — Live Map world + fleet robots.
 * Robot behaviour = each company's own navigation (always on: local obstacle
 * detection, safe stop) + optional City Grid client (Protocol ON).
 * Uses engine globals from index.html (g, lvl, robots, peds, simT, addRobot, ...).
 */
var COMPANY = { M: { name: 'Meituan', col: '#d99a00', ink: '#1c2230' }, E: { name: 'Ele.me', col: '#1677ff', ink: '#ffffff' } };
var LIVE = {
  n: 0, type: 'Inspection district', title: 'Jing\'an Inspection District', street: 'Wuding Rd 武定路 (fictional blocks)', scn: 'live', start: 720, dl: 99999,
  WW: 5600, sw: 250, lanes: 4, lw: 110, bike: 56, swB: 250, cws: [700, 1700, 2460, 2800, 3470, 4205, 4415, 5070], bay: { x: 850, y: 285 }, doors: { R: 150, A: 2250, B: 450 }, stops: [],
  vroads: [{ x0: 2520, x1: 2740, sw: 120, mode: 'X', id: 'shaanxi', type: 'connector', name: 'Shaanxi North Rd 陕西北路' }, { x0: 4240, x1: 4380, sw: 70, mode: 'X', id: 'xikang', type: 'residential', name: 'Xikang Rd 西康路' }], vcw: 1, ctx: 900,
  obst: [
    { x: 940, y: 150, w: 120, h: 182, t: 'stall', lab: 'Fruit 水果' }, { x: 1070, y: 150, w: 120, h: 182, t: 'stall', lab: 'Snacks 小吃' },
    { x: 1200, y: 150, w: 120, h: 182, t: 'stall', lab: 'Tea 茶' }, { x: 1330, y: 150, w: 130, h: 182, t: 'stall', lab: 'Phones 手机' }],
  crowd: 70, mix: [.2, .55, .25], cyc: 4, amb: 0, diff: [3, 3, 3], names: ['—'], errand: '', watch: ''
};
var LIM = { robots: 24, peds: 160, deployMax: 4, pedSpawnMax: 40 };
var KIND_ICON = { restaurant: '🍜', store: '🛒', clinic: '🏥', market: '🥬', home: '🏠', office: '🏢', transit: '🚇', school: '🏫', hotel: '🏨' };
function isStore(b) { return !!b && b.door && (b.kind === 'restaurant' || b.kind === 'store'); }   // only these dispatch delivery robots
var LW = null;   // live world state (null outside the live modes)

function isLive() { return mode === 'inspect' || mode === 'live' || mode === 'test'; }
function protocolOn() { return !!(LW && LW.on); }
function fmtS(m) { var s = Math.floor((m % 1) * 60); return fmt(m).replace(/ (AM|PM)$/, ':' + String(s).padStart(2, '0') + ' $1'); }

/* ---------- deterministic randomness for comparable OFF/ON runs ---------- */
var _origRandom = Math.random;
function seedRandom(seed) { var a = seed >>> 0; Math.random = function () { a |= 0; a = a + 0x6D2B79F5 | 0; var t = Math.imul(a ^ a >>> 15, 1 | a); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }; }
function unseedRandom() { Math.random = _origRandom; }

/* ---------- world ---------- */
/* lanes: every sidewalk has a robot lane per direction (narrow ones: one shared lane) */
function laneCoord(w, d, u) { if (w.single) for (var i = 0; i < w.single.length; i++) { var q = w.single[i]; if (u >= q[0] && u <= q[1]) return q[2]; } return d > 0 ? w.lanes.pos : w.lanes.neg; }
function laneY(side, dir, x) { return laneCoord(CITY.walk[side === 'N' ? 'wudingN' : 'wudingS'], dir, x); }   // kept for the stall-passage code
function buildingList() { return CITY.B; }
function loadLive(opts) {
  opts = opts || {}; if (typeof REAL !== 'undefined' && REAL.on) realOff();   // every scene load starts on the fictional district; Free Roam re-applies the Map switch
  if (opts.seed != null) { seedRandom(opts.seed); simT = Math.ceil(simT / 24) * 24 + (opts.phase || 0); } else unseedRandom();   // seeded scenes also start at the same traffic-signal phase → identical runs
  lvl = LIVE; lvl.obst = lvl.obst.filter(function (o) { return !o.tmp; });
  g = buildGeo(lvl); if (I) abortIncident();
  robots = []; npcs = []; pulses = []; sayQ = []; hideSay(); lvT0 = simT; tOff = 0; lvDone = false; lvRes = {}; bikeWarned = false;
  GRID.reset([]);
  errand = { i: 0, done: 1, at: null }; score = 100; safety = 0; choices = { ok: 0, bad: 0 }; honk = null; prevRoad = false; status('');
  CITY = buildCity(g); var B = buildingList();
  var G = buildCityGraph(CITY, { zebraLen: (g.y1 - g.y0) + 190,
    units: [{ id: 'P1', walk: 'wudingN', x0: 900, x1: 1500, label: 'the vendor-stall passage', pockets: { W: { x: 850, y: g.y0 - 105, label: 'west pull-over pocket' }, E: { x: 1550, y: g.y0 - 105, label: 'east pull-over pocket' } } }] });
  LW = { G: G, B: B, on: opts.protocol !== false, seq: { M: 0, E: 0 }, ops: [], incidents: [], stats: { delivered: 0, headOnT: 0, stuckMax: 0, jamT: 0, firstStop: null, clearT: null },
    sel: null, selPed: null, t0: simT, sensorOpen: false, cycle: false, dock: [], orders: [], oseq: 0 };
  LW.coord = newCoord(G); if (typeof gkReset === 'function') gkReset(); if (typeof netInit === 'function') netInit();
  player = { x: opts.px || 380, y: opts.py || g.y0 - 160, r: 12, kind: 'player' }; walkTo = null; cam.cx = player.x; cam.cy = player.y; cam.hold = 0;   // player r = a pedestrian's body (PT.std.r)
  initStreet(); cars = trafficInit(); peds = []; for (var pi = 0; pi < (opts.crowd != null ? opts.crowd : lvl.crowd); pi++) spawnPedCity();   // one city: cars on the road network, people on every sidewalk
  GRID.emit('SYSTEM', 'Live Map loaded: ' + lvl.title + '. Protocol ' + (LW.on ? 'ON: robots share routes and status with the City Grid.' : 'OFF: robots rely only on their own company navigation.'), null, { kind: 'system' });
  renderLvSeg(); renderInspector(); updObj(); renderInj(); renderSbPill();
}
function setProtocol(on) {
  if (!LW || LW.on === on) return;
  LW.on = on;
  robots.forEach(function (r) { if (r.fleet) { r.curIns = null; r.insSeq = 0; } });
  if (on) LW.coord = newCoord(LW.G);
  GRID.emit('SYSTEM', on ? 'Protocol switched ON: every robot now registers its route; the Grid predicts conflicts and coordinates.' : 'Protocol switched OFF: the City Grid receives nothing. Each robot follows its own company\'s plan and local sensors only.', null, { kind: 'system' });
}
function newCoord(G) { return createCoordinator({ graph: G, emit: GRID.emit, now: cmin, walkName: function (id) { return CITY.walk[id] ? CITY.walk[id].name : id; }, roadName: function (id) { return CITY.road[id] ? CITY.road[id].name : id; }, onEscalate: function (id) { var r = robotById(id); if (r) operatorTakeover(r, 'auto'); } }); }
function robotById(id) { for (var i = 0; i < robots.length; i++) if (robots[i].id === id) return robots[i]; return null; }
function bldAt(x, y) { return LW ? bldAtCity(x, y) : null; }

/* ---------- routes → waypoints ---------- */
function routeDir(G, s) { var e = G.edges[s.e], ax = e.axis === 'y' ? 'y' : 'x'; return G.nodes[s.to][ax] >= G.nodes[s.from][ax] ? 1 : -1; }
function lanePt(G, e, nid, d) { var n = G.nodes[nid], w = CITY.walk[(e && !e.cross && e.walk) || n.hw || n.vw]; return w.axis === 'x' ? { x: n.x, y: laneCoord(w, d, n.x) } : { x: laneCoord(w, d, n.y), y: n.y }; }
function nodePt(G, nid, dir, e) { var n = G.nodes[nid]; e = e || { walk: n.hw || n.vw }; return lanePt(G, e, nid, dir); }
function pathFor(r, fromIdx) {
  var G = LW.G, pts = [];
  for (var i = fromIdx; i < r.route.length; i++) {
    var s = r.route[i], e = G.edges[s.e], A = G.nodes[s.from], Bn = G.nodes[s.to];
    if (e.cross) {
      var z = e.zb, nx = r.route[i + 1], after;
      if (nx && !G.edges[nx.e].cross) after = lanePt(G, G.edges[nx.e], s.to, routeDir(G, nx));
      else { var wk = CITY.walk[Bn.hw || Bn.vw], dd = wk.axis === 'x' ? (r.destB.cx >= Bn.x ? 1 : -1) : (r.destB.dy >= Bn.y ? 1 : -1); after = lanePt(G, { walk: wk.id }, s.to, dd); }
      if (z.main) { var down = Bn.y > A.y, x = z.cx + (down ? -24 : 24);
        pts.push({ x: x, y: down ? z.y - 54 : z.y + z.h + 54, ei: i, curb: 1 });   // wait for the signal behind the curb ramp, never on it (people first)
        pts.push({ x: x, y: down ? z.y + z.h + 30 : z.y - 30, ei: i, gate: 1, cw: z });
        after.x = x;
      } else { var right = Bn.x > A.x, ly = laneCoord(CITY.walk[e.walk], right ? 1 : -1, z.cx);
        pts.push({ x: right ? z.x - 26 : z.x + z.w + 26, y: ly, ei: i, curb: 1 });
        pts.push({ x: right ? z.x + z.w + 26 : z.x - 26, y: ly, ei: i, gate: 1, cw: z });
      }
      after.ei = i; pts.push(after);
    } else {
      var d = routeDir(G, s), p = lanePt(G, e, s.to, d);
      if (e.walk === 'wudingN' && (e.unit === 'P1' || e.x1 === 900 || e.x0 === 1500)) {
        var bb = d > 0 ? 880 : 1520; if ((d > 0 && A.x < bb && p.x > bb) || (d < 0 && A.x > bb && p.x < bb)) pts.push({ x: bb, y: g.y0 - 38, ei: i });
      }
      p.ei = i; pts.push(p);
    }
  }
  pts.push({ x: r.destB.dx, y: r.destB.dy, ei: r.route.length - 1, door: 1 });
  return pts;
}
/* resume after waiting in a pocket: step back onto the robot lane first, never cut through the stalls */
function resumePath(r) { if (r.real) return;   // real map: robots stay on their route
  // back onto the lane of the current segment first (never cut through stalls / buildings)
  var s0 = r.route[r.ri], e0 = s0 && LW.G.edges[s0.e], first = [];
  if (e0 && !e0.cross) { var w0 = CITY.walk[e0.walk], lc = laneCoord(w0, routeDir(LW.G, s0), w0.axis === 'x' ? r.x : r.y), pt = w0.axis === 'x' ? { x: r.x, y: lc } : { x: lc, y: r.y }; if (Math.hypot(pt.x - r.x, pt.y - r.y) > 20) { pt.ei = r.ri; first.push(pt); } }
  r.path = first.concat(pathFor(r, r.ri));
  var p0 = r.path[0]; if (p0 && (Math.hypot(p0.x - r.x, p0.y - r.y) > 160 || !segClear(r.x, r.y, p0.x, p0.y))) replanFromHere(r);   // route index out of step with where it is
}
/* fail-safe: re-plan from the nearest street node the robot can actually reach in a straight line */
/* a robot changed its own route (safety / recovery): tell the Grid so it doesn't mistake it for disobedience */
function reportLocalReplan(r, why) { if (protocolOn() && LW.coord.localReplan) LW.coord.localReplan(r.id, r.route.slice(r.ri), why); }
/* temporary obstacles (vans, works, fallen items): robots must never drive through them (Compliance test bug) */
function inTmpObst(x, y) { for (var i = 0; i < lvl.obst.length; i++) { var o = lvl.obst[i]; if (o.tmp && x > o.x - 18 && x < o.x + o.w + 18 && y > o.y - 18 && y < o.y + o.h + 18) return true; } return false; }
function tmpClear(x0, y0, x1, y1) { var L = Math.hypot(x1 - x0, y1 - y0); for (var t = 0; t <= L; t += 12) { var x = x0 + (x1 - x0) * t / (L || 1), y = y0 + (y1 - y0) * t / (L || 1); if (inTmpObst(x, y) && !inTmpObst(x0, y0)) return false; } return true; }
function segClear(x0, y0, x1, y1) { var L = Math.hypot(x1 - x0, y1 - y0); for (var t = 10; t < L; t += 20) { var x = x0 + (x1 - x0) * t / L, y = y0 + (y1 - y0) * t / L; if (!robotOK(x, y)) return false; } return true; }
function replanFromHere(r, why, avoid) {
  if (r.real) return realReattach(r, why);   // real map: re-plan on the real network
  var G = LW.G, best = null, bd = Infinity;
  Object.keys(G.nodes).forEach(function (id) { var n = G.nodes[id], d = Math.hypot(n.x - r.x, n.y - r.y); if (d < bd && d < 600 && segClear(r.x, r.y, n.x, n.y)) { bd = d; best = id; } });
  if (!best) return false;
  var p = avoid ? graphPath(G, best, r.dest, function (e) { return e.id === avoid || (protocolOn() && LW.coord.status(e.id) === 'blocked') ? Infinity : e.len / 80 * (e.narrow ? 1.3 : 1) + (e.cross ? 6 : 0); }) : (protocolOn() ? LW.coord.plan(best, r.dest) : LW.coord.planCompany(best, r.dest)); if (!p) return false;
  var n0 = G.nodes[best];
  if (p.edges.length) { r.route = p.edges; r.ri = 0; r.path = [{ x: n0.x, y: n0.y, ei: 0 }].concat(pathFor(r, 0)); }
  else { r.ri = Math.max(0, r.route.length - 1); r.path = [{ x: n0.x, y: n0.y, ei: r.ri }, { x: r.destB.dx, y: r.destB.dy, ei: r.ri, door: 1 }]; }   // already at its destination's node: keep the route, just walk to the door
  r.curIns = null; r.blk = 0; reportLocalReplan(r, why); r.flash = { t: simT + 2.5, txt: why || 'RE-PLANNING FROM HERE' }; return true;
}
function setRoute(r, route, why) {
  r.oldPath = r.path.map(function (p) { return { x: p.x, y: p.y }; }); r.oldPathT = simT + 5;
  r.route = route; r.ri = 0; r.path = pathFor(r, 0); if (why) r.flash = { t: simT + 2.5, txt: why };
}

/* ---------- deploy ---------- */
function deployRobot(fromB, co, toB, opts) {
  opts = opts || {};
  if (!opts.manual && robots.filter(function (r) { return r.fleet; }).length + (LW.dock ? LW.dock.length : 0) >= LIM.robots) { toast('Robot limit reached (' + LIM.robots + '). Wait for deliveries to finish.'); return null; }
  if (!fromB.door) return null;
  if (typeof TUT !== 'undefined' && TUT && !TUT.done && mode === 'inspect' && !TUT.spawning) return null;   // the tutorial shows only its own robots
  if (!toB) { var cand = LW.B.filter(function (b) { return b.door && b !== fromB; }); toB = cand[Math.floor(Math.random() * cand.length)]; }
  var G = LW.G, plan = LW.coord.planCompany(fromB.node, toB.node); if (!plan) return null;
  var id = String(++LW.seq[co]).padStart(2, '0'), name = co + '-' + id;
  var hot = opts.hot != null ? opts.hot : Math.random() < .5;
  var r = addRobot(name, co, fromB.dx, fromB.dy, hot ? 'hot meal' : 'sealed groceries');
  r.col = COMPANY[co].col; r.fleet = 1; r.coName = COMPANY[co].name; r.label = COMPANY[co].name + ' ' + name; r.hot = hot;
  r.fromB = fromB; r.destB = toB; r.dest = toB.node; r.conn = true; r.rogue = !!opts.rogue; r.insSeq = 0; r.curIns = null; r.osc = 0; r.headOnT = 0; r.stillT = 0;
  r.speed = r.base = opts.speed || 80; r.t0 = simT; r.life = 'delivering'; r.hist = [];
  if (typeof orderBind === 'function') orderBind(r, opts.order, fromB, toB); r.route = plan.edges; r.ri = 0;
  r.path = [{ x: fromB.dx, y: fromB.dy + fromB.face * 12, ei: 0 }].concat(pathFor(r, 0));
  r.etaS = plan.cost; r.state = 'moving';
  if (opts.missionTag) r.tag = opts.missionTag;
  return r;
}
function deployMany(fromB, co, n, toB) { var out = []; for (var i = 0; i < n; i++) { var r = deployRobot(fromB, co, toB); if (!r) break; r.delay = i * 2.2; out.push(r); } return out; }

/* ---------- geometry helpers ---------- */
function curEdgeIdx(r) { var e = r.path.length ? r.path[0].ei : r.route.length - 1; return Math.max(0, e >= 0 ? Math.min(e, r.route.length - 1) : Math.min(r.ri || 0, r.route.length - 1)); }   // never negative (marshal pushes use plain waypoints)   // marshal pushes use plain waypoints
function inPassage(r) { if (r.real) return null; return r.y < g.y0 && r.x > 905 && r.x < 1495 ? 'P1' : null; }
function edgeProg(r) {
  var s = r.route[r.ri]; if (!s) return 1; var G = LW.G, e = G.edges[s.e], A = G.nodes[s.from], B = G.nodes[s.to];
  if (e.cross) { var z = e.zb, p = z.main ? (B.y > A.y ? (r.y - z.y) / z.h : (z.y + z.h - r.y) / z.h) : (B.x > A.x ? (r.x - z.x) / z.w : (z.x + z.w - r.x) / z.w); return Math.max(0, Math.min(1, p)); }
  var ax = e.axis === 'y' ? 'y' : 'x'; return Math.max(0, Math.min(1, (r[ax] - A[ax]) / (B[ax] - A[ax] || 1)));
}
/* the coordination unit (1-robot passage or narrow sidewalk segment) a robot is physically inside */
function unitAt(r) {
  if (r && r.real) return realUnitAt(r);
  if (!r || !r.route) return null; if (inPassage(r)) return 'P1';
  var s = r.route[r.ri], e = s && LW.G.edges[s.e]; if (!e || !e.unit || e.unit === 'P1') return null;
  var u = LW.G.units[e.unit], w = CITY.walk[e.walk], c = w.axis === 'x' ? r.x : r.y, v = w.axis === 'x' ? r.y : r.x;
  return c > u.lo + 25 && c < u.hi - 25 && v >= w.a - 4 && v <= w.b + 4 ? e.unit : null;
}
function heading(r) { var p = r.path[0]; if (!p) return { x: 0, y: 0 }; var dx = p.x - r.x, dy = p.y - r.y, d = Math.hypot(dx, dy) || 1; return { x: dx / d, y: dy / d }; }
function headOn(r, b) {   // facing each other AND each one is in front of the other (same-direction followers are not head-on)
  if (!b || b.kind !== 'robot' || !b.path || !b.path.length) return false;
  if (r.route && b.route && r.route[r.ri] && b.route[b.ri] && !LW.G.edges[r.route[r.ri].e].cross && routeDir(LW.G, r.route[r.ri]) === routeDir(LW.G, b.route[b.ri])) return false;   // travelling the same way on their current segment
  var h1 = heading(r), h2 = heading(b), dx = b.x - r.x, dy = b.y - r.y, d = Math.hypot(dx, dy) || 1;
  return h1.x * h2.x + h1.y * h2.y < -0.3 && (dx * h1.x + dy * h1.y) / d > 0.4 && (-dx * h2.x - dy * h2.y) / d > 0.4;
}
/* drop a waypoint the robot has already passed (e.g. after sidestepping around someone) so it never turns back for it */
function skipPassed(r) {
  while (r.path.length > 1 && !r.path[0].gate && !r.path[0].curb) {
    var a = r.path[0], b = r.path[1], ab = Math.hypot(b.x - a.x, b.y - a.y), rb = Math.hypot(b.x - r.x, b.y - r.y), ra = Math.hypot(a.x - r.x, a.y - r.y);
    if (ra < 40 && rb < ab) r.path.shift(); else break;
  }
}
function onRamp(r) { if (r.real) return realOnRamp(r); for (var i = 0; i < g.cws.length; i++) { var c = g.cws[i]; if (c.main ? (Math.abs(r.x - c.cx) < 46 && (Math.abs(r.y - (c.y - 14)) < 30 || Math.abs(r.y - (c.y + c.h + 14)) < 30)) : (Math.abs(r.y - c.cy) < 46 && (Math.abs(r.x - (c.x - 14)) < 30 || Math.abs(r.x - (c.x + c.w + 14)) < 30))) return c; } return null; }

/* ---------- local sensing (what the robot's own sensors detect) ---------- */
var SENSE_R = 260;
function sense(r) {
  var out = { people: [], robots: [], obst: [], range: SENSE_R };
  peds.concat(npcs.filter(function (n) { return n.delay <= 0; })).forEach(   /* the ghost inspector is not sensed */
    function (h) { if (Math.hypot(h.x - r.x, h.y - r.y) < SENSE_R) out.people.push({ x: h.x, y: h.y, r: h.r }); });
  robots.forEach(function (o) { if (o !== r && Math.hypot(o.x - r.x, o.y - r.y) < SENSE_R) out.robots.push(o); });
  lvl.obst.forEach(function (o) { var cx = Math.max(o.x, Math.min(r.x, o.x + o.w)), cy = Math.max(o.y, Math.min(r.y, o.y + o.h)); if (Math.hypot(cx - r.x, cy - r.y) < SENSE_R) out.obst.push(o); });
  return out;
}
/* which route edges ahead (in sensor range) pass through a temporary obstacle? */
function obstaclesAhead(r, sn) {
  var G = LW.G, hit = [], clear = [];
  for (var i = Math.max(0, r.ri); i < r.route.length && i < r.ri + 4; i++) {
    var e = r.route[i] && G.edges[r.route[i].e]; if (!e || e.cross) continue;
    var d = routeDir(G, r.route[i]), p0 = lanePt(G, e, r.route[i].from, d), p1 = lanePt(G, e, r.route[i].to, d), L = Math.hypot(p1.x - p0.x, p1.y - p0.y) || 1, seen = false, blocked = false;
    for (var t = 0; t <= L; t += 20) {
      var x = p0.x + (p1.x - p0.x) * t / L, y = p0.y + (p1.y - p0.y) * t / L;
      if (Math.hypot(x - r.x, y - r.y) > SENSE_R) continue; seen = true;
      sn.obst.forEach(function (o) { if (o.tmp && x > o.x - 22 && x < o.x + o.w + 22 && y > o.y - 22 && y < o.y + o.h + 22) blocked = true; });
    }
    if (blocked) hit.push(e.id); else if (seen) clear.push(e.id);
  }
  return { hit: hit, clear: clear };
}

/* ---------- per-frame robot step: returns true when it handled movement itself ---------- */
function fleetStep(r, dt) {
  if (r.delay > 0) { r.delay -= dt; return true; }
  if (typeof gkBeat === 'function') gkBeat(r, dt);   // telemetry heartbeat to the City Grid (protocol ON, connected only)
  if (r.opCtl) return opDrive(r, dt);   // Operator Mode: remote manual control (local safety stays on)
  if (r.status === 'done') { r.ov = ['DELIVERED ✓', 'green']; return true; }
  skipPassed(r); r.ri = curEdgeIdx(r);
  if (r.outT) { r.ov = ['OUT OF SERVICE', 'grey']; r.state = 'disconnected'; return true; }
  if (r.manual) { r.state = 'disconnected'; return false; }
  if (!r.conn) { r.status = 'disc'; r.ov = ['OFFLINE: NOT SHARING STATUS', 'red']; r.state = 'disconnected'; return true; }
  if (r.fault === 'stuck') { r.ov = ['STOPPED: NAVIGATION FAULT', 'red']; r.state = 'stopped'; r.stillT += dt; return true; }
  if (r.fault === 'motor') { r.ov = ['STOPPED: DRIVE MOTOR FAULT', 'red']; r.state = 'stopped'; return true; }   // stranded: needs people (incidents.js)
  if (r.fault === 'tipped') { r.ov = [r.crew ? 'RECOVERY CREW ON SITE' : 'IMPACT DETECTED: TIPPED OVER', 'red']; r.state = 'stopped'; return true; }   // physical interference (incidents.js)
  var P = protocolOn(), sn = null;
  // sensors → shared observations (Protocol ON only), or the company's own late replanning (OFF)
  r.senseT = (r.senseT || 0) - dt;
  if (r.senseT <= 0) {
    r.senseT = 1; sn = sense(r); r.lastSense = sn;
    var ob = obstaclesAhead(r, sn);
    if (P) {
      var e = r.route[r.ri] && r.route[r.ri].e, n = sn.people.filter(function (h) { return Math.hypot(h.x - r.x, h.y - r.y) < 170 && (h.y < g.y0) === (r.y < g.y0); }).length;
      var cw = e ? [{ e: e, n: n }] : [], nx = r.route[r.ri + 1], nE = nx && LW.G.edges[nx.e];
      if (nE && !nE.cross) {   // Crowd-Aware: also count people at the start of the next segment, if it is inside sensor range
        var np = lanePt(LW.G, nE, nx.from, routeDir(LW.G, nx)), lead = { x: np.x + (nE.axis === 'y' ? 0 : routeDir(LW.G, nx) * 90), y: np.y + (nE.axis === 'y' ? routeDir(LW.G, nx) * 90 : 0) };
        if (Math.hypot(lead.x - r.x, lead.y - r.y) < SENSE_R - 60) cw.push({ e: nx.e, n: sn.people.filter(function (h) { return Math.hypot(h.x - lead.x, h.y - lead.y) < 150; }).length });
      }
      LW.coord.observe(r.id, { crowd: cw, blocked: ob.hit, clear: ob.clear });
      // Crowd-Aware Sidewalk Management, normal crowds: slow down near people (safe distance), full speed when clear
      var near = sn.people.filter(function (h) { var dx = h.x - r.x, dy = h.y - r.y; return Math.hypot(dx, dy) < 120; }).length;
      r.crowdK = LW.coord.cfg.crowdAware ? (near >= 6 ? 0.45 : near >= 3 ? 0.7 : 1) : 1;
      if (!r.opCtl) r.speed = (r.base || 80) * r.crowdK;
      if (typeof gkSense === 'function') gkSense(r, sn, ob, cw);
    } else if (ob.hit.length && !r.ownReplan) {
      var avoid = ob.hit, s0 = r.route[r.ri];
      var alt = graphPath(LW.G, s0.to, r.dest, function (ed) { return avoid.indexOf(ed.id) >= 0 ? Infinity : ed.len / 80 + (ed.cross ? 6 : 0); });
      if (alt) { r.ownReplan = true; setRoute(r, [s0].concat(alt.edges), 'REROUTING (OWN SENSORS ONLY)'); r.ri = 0; }
    }
  }
  // Grid instructions
  if (P && r.curIns && r.curIns.local) {   // a remote-operator back-out / untangling step is in progress: tell the Grid its instruction is superseded (not disobeyed)
    var ci = LW.coord.instruction(r.id);
    if (ci && ci.cmd !== 'go' && ci.seq !== r.locSeq) { r.locSeq = ci.seq; r.insSeq = ci.seq; LW.coord.localReplan(r.id, r.route.slice(r.ri), 'local hold in progress'); }
  } else if (P) {
    var ins = LW.coord.instruction(r.id);
    if (ins && ins.seq !== r.insSeq) {
      r.insSeq = ins.seq; LW.coord.ack(r.id, ins.seq, !r.rogue);
      if (!r.rogue) applyIns(r, ins);
      r.lastIns = ins;
    }
  }
  // a hold from the Grid (ON), or an operator back-out (works with the protocol OFF too)
  if (r.curIns && r.curIns.cmd === 'hold' && (P || r.curIns.local)) return goHold(r, dt);
  // ONE crossing decision (v6 fix: robots no longer wait on green). Before stepping off the curb:
  //   1. the signal that faces this robot (its own crosswalk) must be green — nothing else is checked;
  //   2. onboard sensors: nobody standing in its path on that crossing, and no robot stuck on it.
  var wp = r.path[0];
  if (wp && wp.gate && !inMain(r.x, r.y) && !inVroad(r.x, r.y) && !crossAt(r.x, r.y)) {
    var c = wp.cw || crossAt(wp.x, (g.y0 + g.y1) / 2), green = !!c && walkSig(c);
    var inPath = function (o) { return crossAt(o.x, o.y) === c && (c.main ? Math.abs(o.x - wp.x) < 46 : Math.abs(o.y - wp.y) < 46); };
    var people = green && peds.concat(npcs.filter(function (n) { return n.delay <= 0; })).some(inPath);
    var stuckBot = green && robots.some(function (o) { return o !== r && o.fleet && o.stillT > 3 && inPath(o); });
    r.crossBusyT = stuckBot ? (r.crossBusyT || 0) + dt : 0;
    if (r.crossBusyT > 12) {   // something is stuck on the crossing: replan via another crossing (own sensors see it)
      var s0 = r.route[r.ri], cx = s0 && s0.e;
      var alt = s0 && graphPath(LW.G, s0.from, r.dest, function (ed, a, b) { return ed.id === cx ? Infinity : (protocolOn() && LW.coord.status(ed.id) === 'blocked') ? Infinity : ed.len / 80 + (ed.cross || ed.vcross ? 6 : 0); });
      if (alt) { r.route = r.route.slice(0, r.ri).concat(alt.edges); r.path = pathFor(r, r.ri); r.flash = { t: simT + 3, txt: 'REROUTING: CROSSING BLOCKED' }; r.crossBusyT = 0; reportLocalReplan(r, 'crossing blocked');
        if (protocolOn()) GRID.emit('OBSERVE', r.label + ' sees a robot stuck on the crossing and takes another crossing.', r.id, { robot: r.label, co: r.coName, kind: 'observe', status: 'rerouted (local)' }); return true; }
    }
    if (!green) { r.ov = ['WAITING: RED SIGNAL', 'amber']; r.state = 'waiting'; return true; }
    if (people) { r.ov = ['YIELDING: PEOPLE ON CROSSING', 'teal']; r.state = 'yielding'; return true; }
    if (stuckBot) { r.ov = ['WAITING: CROSSING BLOCKED', 'amber']; r.state = 'waiting'; return true; }
  }
  // blocked by a fixed obstacle (stall corner, van): slide back onto the lane line, else reverse a little
  if (r.bk && r.bk.kind === 'obst' && r.blk > 6 && replanFromHere(r)) return true;   // still physically blocked: start again from the nearest reachable node
  if (r.bk && r.bk.kind === 'obst' && r.blk > 0.3) {
    var cs1 = r.route[r.ri], ce1 = cs1 && LW.G.edges[cs1.e];
    if (ce1 && !ce1.cross) { var w1 = CITY.walk[ce1.walk], key = w1.axis === 'x' ? 'y' : 'x', lc1 = laneCoord(w1, routeDir(LW.G, cs1), w1.axis === 'x' ? r.x : r.y), dl = lc1 - r[key], st1 = Math.sign(dl) * Math.min(Math.abs(dl), r.speed * dt * .6), nx1 = key === 'x' ? r.x + st1 : r.x, ny1 = key === 'y' ? r.y + st1 : r.y;
      if (Math.abs(dl) > 2 && robotOK(nx1, ny1) && !blockerAt(r, nx1, ny1)) { r.x = nx1; r.y = ny1; r.ov = ['STEERING AROUND OBSTACLE', 'teal']; return true; } }
    if (r.blk > 3 && !r.turnedT || r.blk > 3 && simT - r.turnedT > 15) {   // the way ahead is physically blocked: own sensors → turn back and re-plan (works with the protocol OFF too)
      var cs = r.route[r.ri], obs = obstaclesAhead(r, r.lastSense || sense(r)).hit.concat(cs ? [cs.e] : []);
      var alt2 = cs && graphPath(LW.G, cs.from, r.dest, function (ed) { return obs.indexOf(ed.id) >= 0 ? Infinity : ed.len / 80 + (ed.cross || ed.vcross ? 6 : 0); });
      if (alt2) { r.turnedT = simT; r.turnN = simT - (r.turnLast || -99) < 60 ? (r.turnN || 0) + 1 : 1; r.turnLast = simT; var bp = lanePt(LW.G, LW.G.edges[cs.e], cs.from, -routeDir(LW.G, cs)); r.route = r.route.slice(0, r.ri).concat(alt2.edges); r.path = [{ x: bp.x, y: bp.y, ei: r.ri }].concat(pathFor(r, r.ri)); r.blk = 0; r.flash = { t: simT + 3, txt: 'TURNING BACK: WAY BLOCKED' }; reportLocalReplan(r, 'way physically blocked'); if (protocolOn()) LW.coord.observe(r.id, { blocked: obs.slice(0, -1) }); return true; }
    }
    if (r.blk > 2.5 && r.blk < 3.5) { var hh = heading(r), bx = r.x - hh.x * r.speed * dt * .5, by = r.y - hh.y * r.speed * dt * .5; if (robotOK(bx, by) && !blockerAt(r, bx, by)) { r.x = bx; r.y = by; r.blk += dt; r.ov = ['REVERSING: OBSTACLE AHEAD', 'amber']; return true; } }
  }
  // protocol ON: robots tangled together for >10 s (e.g. at a narrow corner) → the Grid re-plans one of them around the spot
  if (P && r.bk && r.bk.kind === 'robot' && r.blk > 10 && !r.curIns && !(r.untangleT > simT) && (r.id > r.bk.id || r.bk.blk < 1)) {
    r.untangleT = simT + 20;
    var hv2 = heading(r), back = null;   // first make physical room: step ~2 m back (or sideways), then re-plan from there
    [[-hv2.x, -hv2.y], [-hv2.y, hv2.x], [hv2.y, -hv2.x]].some(function (v) { var bx = r.x + v[0] * 60, by = r.y + v[1] * 60; if (robotOK(bx, by) && segClear(r.x, r.y, bx, by) && !robots.some(function (o) { return o !== r && Math.hypot(o.x - bx, o.y - by) < 46; })) { back = { x: bx, y: by }; return true; } return false; });
    if (back) {
      r.curIns = { cmd: 'hold', hold: back, local: true, backout: true, until: simT + 3, replan: true };
      GRID.emit('DECIDE', r.label + ' and ' + r.bk.label + ' were blocking each other for 10 s; Grid moved ' + r.name + ' back to make room and re-planned it.', r.id, { robot: r.label, co: r.coName, kind: 'decide', conflict: 'robots tangled', why: 'no progress for 10 s', status: 'untangling' });
      return goHold(r, dt);
    }
  }
  // stop-advance-freeze when two robots meet head-on with no shared plan
  if (r.bk && r.bk.kind === 'robot' && (robots.indexOf(r.bk) < 0 || Math.hypot(r.bk.x - r.x, r.bk.y - r.y) > r.r + r.bk.r + 14)) { r.bk = null; r.blk = 0; if (r.stuck && !r.fault) { r.stuck = false; r.headOnT = 0; } }   // whoever blocked it has moved away
  var hb = r.bk && isHuman(r.bk) ? robots.filter(function (o) { return o !== r && o.fleet && headOn(r, o) && Math.hypot(o.x - r.x, o.y - r.y) < r.r + o.r + 2 * r.bk.r + 20; })[0] || r.bk : r.bk;   // a person squeezed between two robots that face each other: still a head-on meeting
  if (r.bk && r.blk > 0.6 && headOn(r, hb) && hb.fleet) {
    r.headOnT += dt; if (unitAt(r) || unitAt(hb)) LW.stats.headOnT += dt / 2;   // a stop-advance-freeze happens in the 1-robot passage if (LW.stats.firstStop == null) LW.stats.firstStop = simT;
    if (P && !r.rogue) {   // protocol ON: the Grid resolves a head-on meeting (e.g. with a non-compliant robot) by backing one out
      var other = hb, backMe = other.rogue || !other.conn ? true : (r.id > other.id);
      var uid = unitAt(r) || unitAt(other);
      if (backMe && !r.curIns && uid) {   // only a 1-robot unit needs a back-out; elsewhere they sidestep
        var uu = LW.G.units[uid], hv = heading(r), d = (uu.axis === 'y' ? hv.y : hv.x) > 0 ? 1 : -1, pk = uu.pockets[d > 0 ? 'W' : 'E'];
        r.curIns = { cmd: 'hold', hold: pk, unit: uid, backout: true };   // until the Grid's own hold instruction arrives (next tick)
        LW.coord.holdRobot(r.id, uid, d > 0 ? 'W' : 'E', 'head-on with ' + other.label + ' in ' + uu.label + '; backing out is the only safe move');
        GRID.emit('DECIDE', 'Head-on meeting in ' + uu.label + ': Grid told ' + r.label + ' to back out to the ' + (pk.label || 'pocket') + ' so ' + other.label + ' can clear.', r.id,
          { robot: r.label, co: r.coName, kind: 'decide', conflict: 'head-on with ' + other.label, why: other.rogue ? other.label + ' is not following instructions' : 'one robot has to give way', status: 'backing out' });
        return goHold(r, dt);
      }
    } else if (!P) {
      var ph = r.headOnT % 3.2, h = heading(r);
      if (r.headOnT > 22) { r.ov = ['STUCK: DEADLOCK, NO SHARED PLAN', 'red']; r.state = 'stuck'; r.stuck = true; return true; }
      if (ph < 1.2) { r.ov = ['FROZEN: OBSTACLE AHEAD', 'amber']; r.state = 'stopped'; return true; }
      if (ph < 1.8) { var bx = r.x - h.x * 30 * dt, by = r.y - h.y * 30 * dt; if (!blockerAt(r, bx, by)) { r.x = bx; r.y = by; } r.ov = ['BACKING UP… RETRYING', 'amber']; r.state = 'stopped'; return true; }
      r.ov = ['ADVANCING…', 'amber'];
    }
  } else if (!r.bk || r.blk === 0) { if (r.headOnT > 0 && !r.stuck) r.headOnT = Math.max(0, r.headOnT - dt * 2); }
  return false;
}
function applyIns(r, ins) {
  if (ins.cmd === 'reroute' && ins.fromCurrent) {   // turn back before entering a blocked segment
    var st = r.route[r.ri], tl = ins.route;
    if (!tl.length || !st || tl[0].from !== st.from) { var p0 = st && LW.coord.plan(st.from, r.dest); tl = p0 ? p0.edges : r.route.slice(r.ri); }
    r.oldPath = r.path.map(function (p) { return { x: p.x, y: p.y }; }); r.oldPathT = simT + 5;
    var back = st ? lanePt(LW.G, LW.G.edges[st.e].cross ? { walk: LW.G.nodes[st.from].hw || LW.G.nodes[st.from].vw } : LW.G.edges[st.e], st.from, -routeDir(LW.G, st)) : null;
    r.route = r.route.slice(0, r.ri).concat(tl); r.path = (back ? [{ x: back.x, y: back.y, ei: r.ri }] : []).concat(pathFor(r, r.ri)); LW.coord.adopt(r.id, ins.seq, r.route.slice(r.ri));
    r.flash = { t: simT + 3, txt: 'REROUTING: GRID INSTRUCTION' }; r.curIns = null;
  } else if (ins.cmd === 'reroute') {
    var keep = r.route.slice(0, r.ri + 1), nxt = keep[keep.length - 1].to, tail = ins.route;
    if (!tail.length || tail[0].from !== nxt) { var p = LW.coord.plan(nxt, r.dest); tail = p ? p.edges : []; }   // robot moved on since the decision: re-plan from where it is
    r.route = keep.concat(tail); LW.coord.adopt(r.id, ins.seq, tail); r.oldPath = r.path.map(function (p) { return { x: p.x, y: p.y }; }); r.oldPathT = simT + 5;
    var rest = pathFor(r, r.ri + 1), first = r.path.filter(function (p) { return p.ei === r.ri; });
    r.path = first.concat(rest); r.flash = { t: simT + 3, txt: 'REROUTING: GRID INSTRUCTION' }; r.curIns = null;
  } else if (ins.cmd === 'hold') { r.curIns = ins; }
  else if (ins.cmd === 'go') { if (r.curIns && r.curIns.cmd === 'hold') { r.curIns = null; resumePath(r); } }
}
function goHold(r, dt) {
  if (r.curIns.local && r.curIns.until && simT > r.curIns.until) {   // short untangling step is over: continue on a fresh plan
    var rp = r.curIns.replan; r.curIns = null; r.headOnT = 0; if (!(rp && replanFromHere(r, 'RE-PLANNED BY GRID: UNTANGLING'))) resumePath(r); return true;
  }
  var h = r.curIns.hold;
  if (inPassage(r)) h = { x: h.x < 1200 ? 880 : 1520, y: g.y0 - 38 };   // inside the stall passage: back out along the lane first, never through a stall
  if (!r.curIns.local && !tmpClear(r.x, r.y, h.x, h.y) && !(tmpClear(r.x, r.y, h.x, r.y) && tmpClear(h.x, r.y, h.x, h.y))) {   // own sensors: an obstacle lies between the robot and its waiting point
    r.curIns = null; r.ov = ['OBSTACLE: WAITING POINT UNREACHABLE', 'amber'];
    if (protocolOn() && LW.coord.holdUnreachable) LW.coord.holdUnreachable(r.id, 'obstacle between it and the waiting point');
    if (!replanFromHere(r, 'RE-PLANNED: OBSTACLE IN THE WAY')) resumePath(r);
    return true;
  }
  var dx = h.x - r.x, dy = h.y - r.y, d = Math.hypot(dx, dy);
  r.state = 'yielding';
  if (d > 6) {
    var s = Math.min(d, r.speed * dt * (r.curIns.backout ? 0.6 : 1)), nx = r.x + dx / d * s, ny = r.y + dy / d * s;
    // v6 fix (Compliance test bug): the straight line to the pocket can cross an obstacle (e.g. the van) — never drive through it.
    var okXY = function (x, y) { return (!inTmpObst(x, y) || inTmpObst(r.x, r.y)) && !blockerAt(r, x, y); };
    if (okXY(nx, ny)) { r.x = nx; r.y = ny; r.blk = 0; }
    else if (okXY(nx, r.y) && Math.abs(nx - r.x) > 0.01) { r.x = nx; r.blk = 0; }   // slide along the obstacle
    else if (okXY(r.x, ny) && Math.abs(ny - r.y) > 0.01) { r.y = ny; r.blk = 0; }
    else {
      r.blk += dt;
      var hb = blockerAt(r, nx, ny);
      if (hb && hb.kind === 'robot' && r.blk > 8 && !r.curIns.local) {   // another robot (e.g. the one waiting for this slot) sits between it and the waiting point: don't wait on each other forever
        r.curIns = null; r.blk = 0; r.ov = ['ROBOT IN THE WAY: RE-PLANNING', 'amber'];
        if (protocolOn() && LW.coord.holdUnreachable) LW.coord.holdUnreachable(r.id, hb.label + ' is in the way');
        if (!replanFromHere(r, 'RE-PLANNED: ROBOT IN THE WAY')) resumePath(r);
        return true;
      }
      if (inTmpObst(nx, ny) && r.blk > 4) {   // the pocket is behind an obstacle: stay safe, drop this hold and plan again from here
        r.curIns = null; r.blk = 0; r.ov = ['OBSTACLE: HOLD POINT UNREACHABLE', 'amber'];
        if (!replanFromHere(r, 'RE-PLANNED: OBSTACLE IN THE WAY')) resumePath(r);
        return true;
      }
      if (inTmpObst(nx, ny)) { r.ov = ['STOPPED: OBSTACLE AHEAD', 'amber']; return true; }
    }
    r.ov = [r.curIns.backout ? (r.curIns.local ? 'BACKING OUT: REMOTE OPERATOR' : 'BACKING OUT: GRID INSTRUCTION') : 'YIELDING: TO POCKET (GRID)', 'teal'];
  } else {
    if (!r.curIns.anchored && !r.curIns.crowdE) {   // (crowd waits hold where they stand: no re-anchoring)   // re-anchor the route at the passage entrance, so the Grid's ETA and the resume path are right
      r.curIns.anchored = true;
      for (var ui = 1; ui < r.route.length; ui++) if (LW.G.edges[r.route[ui].e].unit === r.curIns.unit) { r.ri = ui - 1; r.path = pathFor(r, ui - 1); break; }   // the unit it is waiting for
    }
    r.ov = [r.curIns.local ? 'WAITING: OPERATOR HOLD' : 'YIELDING: WAITING FOR SLOT', 'teal'];
    if (r.curIns.local && r.curIns.until) { /* released at the top of goHold */ }
    else if (r.curIns.local) {   // backed out after a head-on meeting: go again once the passage is empty the other way
      var busy = robots.some(function (o) { return o !== r && inPassage(o); });
      if (!busy) { r.curIns = null; r.headOnT = 0; resumePath(r); }
    }
  }
  return true;
}

/* ---------- operator / street marshal response ---------- */
function operatorTakeover(r, who) {
  if (r.opPending) return false;
  var P = protocolOn(), delay = P ? 4 : 20;
  r.opPending = simT + delay;
  LW.ops.push({ r: r, t: simT + delay, who: who });
  GRID.emit('ESCALATE', (who === 'auto' ? 'Grid escalated ' : 'Inspector escalated ') + r.label + ' to ' + r.coName + '\'s remote operator' + (P ? ' (via the City Grid, response ≈4 s).' : ' (no shared system: company hotline, response ≈20 s).'), r.id,
    { robot: r.label, co: r.coName, kind: 'alert', status: 'operator requested' });
  return true;
}
function runOps() {
  LW.ops = LW.ops.filter(function (op) {
    if (simT < op.t) return true;
    var r = op.r; r.opPending = 0; if (robots.indexOf(r) < 0 || r.crew) return false;   // a recovery crew already has it
    if (opCity() && (!r.conn || r.fault === 'motor' || r.fault === 'tipped')) {   // Operator Mode: people are sent by the City operator (fallback in operator.js)
      var oi = LW.incidents.filter(function (i) { return i.flow && i.robot === r && i.stage !== 'resolved' && i.stage !== 'verified'; })[0] || openFlow(r, r.fault === 'tipped' ? 'interference' : 'stranded', r.label + ' needs human recovery', !r.conn ? 'lost connection' : r.fault === 'tipped' ? 'external force (suspected)' : 'drive motor fault');
      if (!oi.grid && protocolOn()) { oi.grid = true; oi.gridT = simT; }
      if (!oi.needPeople) { oi.needPeople = true; oi.needT = simT; incLog(oi, null, r.coName + '\'s remote operator cannot recover ' + r.label + ' remotely. City operator: dispatch recovery personnel.'); }
      return false;
    }
    if (!r.conn) {   // remote operator cannot reach an offline robot → a street marshal goes in person
      var mx = Math.max(30, Math.min(g.WW - 30, r.x + (r.x < g.WW - 700 ? 620 : -620))), my = r.y < g.y0 ? g.y0 - 160 : g.y1 + 160;   // nearest marshal post, ~20 m away
      var K = addNpc('worker', mx, my, { speed: 110 }); K.kind = 'worker'; K.ghost = 1; K.assist = 1;   // the marshal moves through traffic (like the inspector) so nobody waits on them
      go(K, [[r.x + 90, r.y < g.y0 ? g.y0 - 160 : g.y1 + 160], [r.x + 50, r.y + (r.y < g.y0 ? -8 : 8)]]);
      pill(K, '👮 STREET MARSHAL ON THE WAY', 'purple'); r.marshal = K;
      GRID.emit('DISPATCH', r.coName + '\'s operator cannot reach offline ' + r.label + '. Street marshal (Public Security) dispatched in person.', r.id, { robot: r.label, co: r.coName, kind: 'alert', status: 'marshal dispatched' });
    } else if (r.rogue) {
      r.rogue = false; if (protocolOn()) { LW.coord.restore(r.id); r.insSeq = 0; }
      r.path = pathFor(r, r.ri); r.curIns = null; r.flash = { t: simT + 3, txt: 'OPERATOR OVERRIDE: FOLLOWING GRID' };
      GRID.emit('RESOLVED', r.coName + ' operator took control of ' + r.label + '; it now follows Grid instructions.', r.id, { robot: r.label, co: r.coName, kind: 'resolved', status: 'compliant again' });
    } else if (r.fault === 'motor' || r.fault === 'tipped') {   // a remote operator can't fix hardware or right a robot: people go
      var fi = LW.incidents.filter(function (i) { return i.flow && i.robot === r && i.stage !== 'resolved' && i.stage !== 'verified'; })[0] || openFlow(r, r.fault === 'tipped' ? 'interference' : 'stranded', r.label + ' needs human recovery', r.fault === 'tipped' ? 'external force (suspected)' : 'drive motor fault');
      GRID.emit('ESCALATE', r.coName + '\'s operator cannot recover ' + r.label + ' remotely (' + (r.fault === 'tipped' ? 'on its side' : 'motor fault') + '). Recovery crew sent.', r.id, { robot: r.label, co: r.coName, kind: 'alert', status: 'recovery requested' });
      if (!fi.company.notified) fi.company = { notified: simT, ack: simT, diag: simT, result: 'needs people' };
      incLog(fi, 'recovery_req', 'Operator could not recover it remotely; human recovery requested.'); sendCrew(fi);
    } else {
      // stuck / deadlocked: back the robot out to the pocket behind it, then let it try again
      var hq = heading(r), d = hq.x > 0 ? 1 : -1, nearP = inPassage(r) || Math.abs(r.x - 1200) < 420 && r.y < g.y0 && r.y > g.bt;
      var mine = nearP ? robots.filter(function (q) { return q.fleet && q.co === r.co && q.conn && q.y < g.y0 && Math.abs(q.x - 1200) < 520 && Math.sign(q.destB.dx - q.x) === Math.sign(r.destB.dx - r.x); }) : [r];
      mine.sort(function (a, b) { return d > 0 ? b.x - a.x : a.x - b.x; });
      mine.forEach(function (q, k) {
        var hk = heading(q), pk = nearP ? { x: LW.G.units.P1.pockets[d > 0 ? 'W' : 'E'].x - d * 56 * k, y: g.y0 - 105 + (k % 2) * 40 } : { x: q.x - hk.x * 70, y: q.y - hk.y * 70 };
        q.fault = null; q.stuck = false; q.headOnT = 0; q.tries = 0; q.curIns = { cmd: 'hold', hold: pk, local: true, backout: true };
      });
      if (mine.length > 1) GRID.emit('RESOLVED', r.coName + ' operator also backed out ' + (mine.length - 1) + ' more of its own robots queued behind.', r.id, { robot: r.label, co: r.coName, kind: 'resolved', status: 'company-only action' });
      GRID.emit('RESOLVED', r.coName + ' remote operator backed ' + r.label + ' out' + (protocolOn() ? '' : ' (company action, not coordinated with other fleets)') + '.', r.id, { robot: r.label, co: r.coName, kind: 'resolved', status: 'operator intervened' });
    }
    return false;
  });
  robots.forEach(function (r) {   // marshal arrives → pushes offline robot off the ramp into the nearest pocket / sidewalk edge
    var K = r.marshal; if (!K || !idle(K) || r.manual) return;
    r.manual = true; r.status = 'manual'; r.pair = K; K.pair = r; pill(K, 'MANUAL RELEASE', 'purple');
    var sgn = r.y < g.y0 ? -1 : 1, cy0 = r.y < g.y0 ? g.y0 - 30 : g.y1 + 30;   // push to the nearest clear spot off the ramp and out of the robot lane
    var spots = [[r.x + 110, cy0], [r.x - 110, cy0], [r.x + 60, cy0 + sgn * 120], [r.x - 60, cy0 + sgn * 120]], best = spots[0];
    for (var si = 0; si < spots.length; si++) { var sp = spots[si]; if (robotOK(sp[0], sp[1]) && !onRamp({ x: sp[0], y: sp[1] }) && !ALL.some(function (o) { return o !== r && o !== K && Math.hypot(o.x - sp[0], o.y - sp[1]) < 50; })) { best = sp; break; } }
    go(r, [best], 40); go(K, [[best[0] + 40, best[1] + sgn * 10]], 40); r.ghost = 1;
    r.ov = ['MARSHAL MOVING ROBOT', 'purple'];
  });
  npcs.forEach(function (K) {   // a marshal squeezes past people instead of waiting forever (people step aside)
    if (K.kind !== 'worker') return;
    if (K.blk > 3) { K.ghost = 1; K.ghostT = simT + 1.5; K.blk = 0; }
    if (K.ghost && K.ghostT && simT > K.ghostT) { K.ghost = 0; K.ghostT = 0; }
  });
  robots.forEach(function (r) {
    if (r.manual && r.blk > 3) { r.ghostT = simT + 1.5; r.ghost = 1; r.blk = 0; }
    if (r.manual && r.ghost && simT > r.ghostT) r.ghost = 0;
    if (r.manual && idle(r) && !r.outT) {
      r.outT = simT; r.ov = ['OUT OF SERVICE', 'grey']; r.status = 'disc';
      if (protocolOn()) LW.coord.clearFor(r.id);
      GRID.emit('RESOLVED', 'Marshal moved ' + r.label + ' off the crossing. Ramp and sidewalk clear; ' + r.coName + ' must collect it (logged, ' + r.coName + ' responsible).', r.id, { robot: r.label, co: r.coName, kind: 'resolved', status: 'ramp clear' });
      r.ghost = 0; var K = r.marshal; if (K) { K.pair = null; pill(K, null); go(K, [[K.x, r.y < g.y0 ? g.y0 - 160 : g.y1 + 160], [Math.min(g.WW + 40, K.x + 700), r.y < g.y0 ? g.y0 - 160 : g.y1 + 160]], 100); }
    }
    if (r.outT && simT - r.outT > 12) { r.gone = 1; }
  });
}

/* ---------- live update hooks called from update() ---------- */
function fleetPre(dt) {
  if (!LW) return;
  if (protocolOn()) {
    var snaps = robots.filter(function (r) { return r.fleet && !(r.delay > 0) && r.status !== 'done' && !r.outT; }).map(function (r) {
      var ri = curEdgeIdx(r);
      return { id: r.id, name: r.name, co: r.co, coName: r.coName, x: r.x, y: r.y, route: r.route, ri: ri, prog: (r.ri = ri, edgeProg(r)), inUnit: unitAt(r), hot: r.hot,
        stopped: r.stillT > 2, blocking: !!r.fault || (r.stillT > 12 && !r.curIns && r.status !== 'done' && !(r.ov && /CROSSING|RED SIGNAL/.test(r.ov[0]))), dest: r.dest, destLabel: r.destB.name, headOn: r.headOnT > 0.5 && !!unitAt(r), atHold: !!(r.curIns && r.curIns.hold && Math.hypot(r.curIns.hold.x - r.x, r.curIns.hold.y - r.y) < 10), conn: r.conn };
    });
    LW.coord.tick(dt, snaps);
  }
}
function fleetPost(dt) {
  if (!LW) return;
  runOps();
  robots.forEach(function (r) {
    if (!r.fleet) return;
    if (r.flash && simT < r.flash.t && !r.curIns && r.conn && r.status !== 'done' && !r.headOnT) r.ov = [r.flash.txt, 'purple'];
    var moved = r.lx == null || Math.hypot(r.x - r.lx, r.y - r.ly) > 0.5; r.lx = r.x; r.ly = r.y;
    r.stillT = moved ? 0 : r.stillT + dt;
    if (r.status !== 'done' && !r.path.length && !r.manual && r.conn && Math.hypot(r.x - r.destB.dx, r.y - r.destB.dy) < 8 && LW.cycle && typeof lifeArrive === 'function' && r.life !== 'delivering') { lifeArrive(r); return; }   // pickup / return legs of the delivery lifecycle
    if (r.status !== 'done' && !r.path.length && !r.manual && r.conn && Math.hypot(r.x - r.destB.dx, r.y - r.destB.dy) < 8) {
      r.status = 'done'; r.doneT = simT; r.state = 'delivered'; LW.stats.delivered++;
      if (protocolOn()) GRID.emit('DELIVERED', r.label + ' delivered to ' + r.destB.name + ' (' + Math.round(simT - r.t0) + ' s, planned ' + Math.round(r.etaS) + ' s).', r.id, { robot: r.label, co: r.coName, kind: 'resolved', status: 'delivered' });
    }
    if (r.status === 'done' && simT - r.doneT > 3) { if (LW.cycle && typeof lifeArrive === 'function' && !r.outT) lifeArrive(r); else r.gone = 1; }   // lifecycle: robots stay in the city and head back to a restaurant
    if (!r.state || moved) r.state = r.curIns ? 'yielding' : (r.flash && simT < r.flash.t ? 'rerouting' : 'moving');
    if (!moved && r.conn && r.status !== 'done' && !r.curIns && r.state === 'moving') r.state = 'waiting';
    if (r.stillT > 15 && r.conn && r.status !== 'done' && !r.curIns && !r.stuck && !(r.ov && /CROSSING|RED SIGNAL/.test(r.ov[0]))) { r.stuck = true; }
    if (moved && r.stillT === 0 && r.stuck && !r.fault) r.stuck = false;
  });
  robots.forEach(function (r) { if (r.fleet && r.conn && !r.outT && r.status !== 'done' && r.stillT > 60) openIncident(r, 'stuck', r.label + ' has not moved for 60 s'); });   // every long stop gets an inspection (recovery path)
  var stuckN = robots.filter(function (r) { return r.fleet && (r.stuck || r.headOnT > 3); }).length;
  LW.stats.stuckMax = Math.max(LW.stats.stuckMax, stuckN);
  if (stuckN) LW.stats.jamT += dt;
  robots.filter(function (r) { return r.gone; }).forEach(function (r) { if (LW.sel === r) LW.sel = null; if (r.marshal) kill(r.marshal); kill(r); });
  if (typeof netTick === 'function') netTick(dt);
  if (typeof eventsTick === 'function') eventsTick(dt);
  if (typeof missionTick === 'function') missionTick(dt);
  if (typeof incTick === 'function') incTick(dt);
  if (typeof inspModeTick === 'function') inspModeTick(dt);
  if (typeof ptTick === 'function') ptTick(dt);
}
