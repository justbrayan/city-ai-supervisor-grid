/* Shanghai Trust Protocol v6 — the continuous delivery network (orders + robot lifecycle).
 * Lifecycle (LW.cycle, on in Operator / Free Roam / Sandbox; off in controlled Protocol Tests and scripted scenes):
 *   order → an available robot is assigned → drives to the restaurant (Assigned) → collects → delivers (Delivering)
 *   → heads to the nearest reachable restaurant that accepts its company (Returning) → docks there (Available) → reused.
 * Docked robots leave the street (they wait inside the restaurant's robot bay) but stay in the fleet: LW.dock.
 * Crowd-Aware dispatch restriction (Protocol ON): a restaurant does not send a robot when every route needs a
 * severely congested (or blocked) segment; the order is queued and dispatched when a safe route exists.
 * Pure-ish logic on top of fleet.js (deployRobot, pathFor) and the coordinator (plan / status); no DOM.
 */
var NET = { dockMax: 3, assignRange: 1800, retry: 2, queueMax: 24, keepDone: 40 };
var LIFE_TXT = { assigned: 'Assigned', delivering: 'Delivering', returning: 'Returning', available: 'Available', waiting: 'Waiting', maintenance: 'Under maintenance', manual: 'Manual control' };

function netInit() {   // a few restaurants work with one company only (exclusive contracts): robots prefer restaurants that accept them
  LW.B.filter(isStore).forEach(function (b, i) { b.only = i % 7 === 3 ? 'M' : i % 7 === 5 ? 'E' : null; });
  LW.stats.held = 0; LW.stats.resumed = 0; LW.netT = 0;
}
function storeAccepts(b, co) { return isStore(b) && (!b.only || b.only === co); }
function dockedAt(b) { return LW.dock.filter(function (d) { return d.b === b; }); }
function fleetSize() { return robots.filter(function (r) { return r.fleet && !r.outT; }).length + LW.dock.length; }
function lifeLabel(r) {
  if (r.opCtl) return LIFE_TXT.manual;
  if (r.outT || r.life === 'maintenance') return LIFE_TXT.maintenance;
  if (r.life === 'available' || r.docked) return LIFE_TXT.available;
  if (r.life === 'assigned') return LIFE_TXT.assigned;
  if (r.life === 'returning') return LIFE_TXT.returning;
  if (r.stillT > 3 && !r.fault && r.status !== 'done') return LIFE_TXT.waiting;
  return LIFE_TXT.delivering;
}

/* ---------- orders ---------- */
function orderBind(r, o, fromB, toB) {   // called by deployRobot: every robot on the street carries exactly one order (or none while returning)
  if (!LW) return;
  if (!o) { o = { id: ++LW.oseq, from: fromB, to: toB, co: r.co, status: 'delivering', t: simT, adhoc: true }; LW.orders.push(o); }
  r.order = o; o.robot = r.label; o.status = 'delivering'; o.t1 = null; netTrim();
}
function orderNew(from, co, to, opts) {
  opts = opts || {}; if (!LW || !from || !to) return null;
  var o = { id: ++LW.oseq, from: from, to: to, co: co, status: 'queued', t: simT, replaces: opts.replaces || null, robot: null, manual: !!opts.manual };
  LW.orders.push(o); netTrim();
  orderTry(o); return o;
}
function netTrim() {   // bounded history (long sessions): keep open orders + the last few finished ones
  var open = LW.orders.filter(function (o) { return o.status === 'queued' || o.status === 'assigned' || o.status === 'delivering'; });
  if (LW.orders.length <= NET.keepDone + open.length) return;
  var done = LW.orders.filter(function (o) { return open.indexOf(o) < 0; }).slice(-NET.keepDone);
  LW.orders = LW.orders.filter(function (o) { return open.indexOf(o) >= 0 || done.indexOf(o) >= 0; });
}
/* Crowd-Aware dispatch restriction: the best route the Grid can offer still needs a congested / blocked segment */
function routeHold(from, to) {
  if (!protocolOn() || !LW.coord.cfg.crowdAware) return null;
  var p = LW.coord.plan(from.node, to.node); if (!p) return 'no safe route';
  var bad = p.edges.filter(function (s) { var st = LW.coord.status(s.e); return st === 'congested' || st === 'blocked'; })[0];
  if (bad) return LW.coord.edgeLabel(bad.e) + ' (' + LW.coord.status(bad.e) + ')';
  // the last robot report said "crowded" and nobody has looked since: unobserved is not clear — keep holding for a while
  var stale = typeof gkSeg === 'function' && GK && p.edges.filter(function (s) { var k = gkSeg(s.e); return k.n != null && k.n >= Math.ceil(LW.coord.cfg.congested * (LW.G.edges[s.e].narrow ? .5 : 1)) && k.age > LW.coord.cfg.crowdTTL && k.age < 60; })[0];
  return stale ? LW.coord.edgeLabel(stale.e) + ' (last report: crowded, not re-observed)' : null;
}
function orderTry(o) {
  if (o.status !== 'queued') return false;
  var why = routeHold(o.from, o.to);
  if (why) {
    if (!o.held) { o.held = simT; LW.stats.held++; GRID.emit('DISPATCH', o.from.name + ' holds order #' + o.id + ': every route to ' + o.to.name + ' passes ' + why + '. Queued until a safe route is available.', null, { kind: 'decide', status: 'dispatch held', why: 'robots never force their way through dense crowds' }); }
    o.heldWhy = why; return false;
  }
  var d = netAvailable(o), r = null;
  if (d) r = undock(d, o);
  else if (o.manual || fleetSize() < LIM.robots) r = deployRobot(o.from, o.co, o.to, { order: o, manual: o.manual });   // manual deploys have no fixed cap
  if (!r) { o.wait = 'waiting for a free robot'; return false; }
  if (o.held) { LW.stats.resumed++; GRID.emit('DISPATCH', 'Route safe again: ' + o.from.name + ' dispatched order #' + o.id + ' after ' + Math.round(simT - o.held) + ' s in the queue.', r.id, { robot: r.label, co: r.coName, kind: 'resolved', status: 'dispatch resumed' }); }
  o.heldWhy = null; o.wait = null; return true;
}
function netAvailable(o) {   // a docked robot of the right company: at this restaurant first, else the nearest one in range
  var mine = LW.dock.filter(function (d) { return d.r.co === o.co; }); if (!mine.length) return null;
  var here = mine.filter(function (d) { return d.b === o.from; })[0]; if (here) return here;
  mine.sort(function (a, b) { return Math.hypot(a.b.dx - o.from.dx, a.b.dy - o.from.dy) - Math.hypot(b.b.dx - o.from.dx, b.b.dy - o.from.dy); });
  return Math.hypot(mine[0].b.dx - o.from.dx, mine[0].b.dy - o.from.dy) < NET.assignRange ? mine[0] : null;
}
function netTick(dt) {
  if (!LW) return;   // queue retries run in every mode (Protocol Testing holds orders too); the lifecycle itself needs LW.cycle
  LW.netT = (LW.netT || 0) - dt; if (LW.netT > 0) return; LW.netT = NET.retry;
  var Q = LW.orders.filter(function (o) { return o.status === 'queued'; });
  if (Q.length > NET.queueMax) Q.slice(0, Q.length - NET.queueMax).forEach(function (o) { o.status = 'cancelled'; o.why = 'queue full (timed out)'; });
  Q.forEach(orderTry);
}

/* ---------- robot lifecycle ---------- */
function setLeg(r, fromB, toB, startAtDoor) {
  var plan = LW.coord.planCompany(fromB.node, toB.node); if (!plan) return false;
  r.fromB = fromB; r.destB = toB; r.dest = toB.node; r.route = plan.edges; r.ri = 0; r.t0 = simT; r.etaS = plan.cost;
  r.path = (startAtDoor ? [{ x: fromB.dx, y: fromB.dy + fromB.face * 12, ei: 0 }] : []).concat(pathFor(r, 0));
  r.status = 'ok'; r.state = 'moving'; r.stillT = 0; r.curIns = null; r.insSeq = 0; r.ownReplan = false; r.stuck = false; r.headOnT = 0;
  return true;
}
function undock(d, o) {
  var r = d.r, b = d.b, pickup = b !== o.from;
  LW.dock = LW.dock.filter(function (x) { return x !== d; });
  r.docked = null; r.gone = 0; r.x = b.dx; r.y = b.dy + b.face * 12; r.lx = null; r.delay = 0; r.ov = null; r.flash = null;
  if (!setLeg(r, b, pickup ? o.from : o.to, true)) { LW.dock.push(d); r.docked = b; return null; }
  r.life = pickup ? 'assigned' : 'delivering'; r.order = o; o.robot = r.label; o.status = pickup ? 'assigned' : 'delivering';
  r.cargo = pickup ? 'empty (to pickup)' : (r.hot ? 'hot meal' : 'sealed groceries');
  r.flash = { t: simT + 3, txt: pickup ? 'ASSIGNED: TO ' + o.from.name.toUpperCase() : 'ORDER COLLECTED' };
  robots.push(r);
  if (typeof gkDock === 'function') gkDock(r, null);
  return r;
}
/* the robot reached its destination door with an empty path (fleetPost) */
function lifeArrive(r) {
  if (r.life === 'assigned') {   // collected the order at the restaurant → deliver it
    var o = r.order; r.life = 'delivering'; if (o) o.status = 'delivering';
    r.cargo = r.hot ? 'hot meal' : 'sealed groceries';
    if (!o || !setLeg(r, r.destB, o.to, false)) { lifeReturn(r, 'order lost'); return; }
    r.flash = { t: simT + 3, txt: 'ORDER COLLECTED AT ' + r.fromB.name.toUpperCase() };
    return;
  }
  if (r.life === 'returning') { dockAt(r, r.destB); return; }
  // delivered (status 'done' for 3 s): order complete → head back to a restaurant
  if (r.order) { r.order.status = 'delivered'; r.order.t1 = simT; }
  r.delivered = (r.delivered || 0) + 1;
  lifeReturn(r, 'delivered');
}
function lifeReturn(r, why) {
  if (r.real) { realReturn(r, why); return; }
  var S = LW.B.filter(function (b) { return isStore(b) && dockedAt(b).length < NET.dockMax; }), best = null, bc = Infinity;
  var near = LW.B.filter(function (b) { return b.door; }).sort(function (a, b) { return Math.hypot(a.dx - r.x, a.dy - r.y) - Math.hypot(b.dx - r.x, b.dy - r.y); })[0];
  var atDoor = r.destB && Math.hypot(r.x - r.destB.dx, r.y - r.destB.dy) < 30, start = atDoor ? r.destB : near;
  [true, false].some(function (pref) {   // prefer restaurants that accept this company; otherwise any reachable one
    S.forEach(function (b) { if (pref && !storeAccepts(b, r.co)) return; var p = LW.coord.planCompany(start.node, b.node); if (p && p.cost < bc) { bc = p.cost; best = b; } });
    return !!best;
  });
  r.order = null;
  if (!best) { r.gone = 1; return; }   // nowhere to go (should not happen on this map)
  if (best === start && Math.hypot(r.x - best.dx, r.y - best.dy) < 40) { dockAt(r, best); return; }
  if (atDoor) setLeg(r, start, best, false);
  else { r.destB = best; r.dest = best.node; r.status = 'ok'; if (!replanFromHere(r, 'RETURNING TO A RESTAURANT')) { r.gone = 1; return; } }   // mid-street (e.g. after a recovery): plan from where it stands
  r.life = 'returning'; r.cargo = 'empty';
  r.flash = { t: simT + 3, txt: 'RETURNING TO ' + best.name.toUpperCase() + (why === 'food disposed' ? ' (FOOD DISPOSED)' : '') };
}
function dockAt(r, b) {
  if (dockedAt(b).length >= NET.dockMax) { lifeReturn(r, 'bay full'); return; }
  r.life = 'available'; r.docked = b; r.status = 'ok'; r.path = []; r.curIns = null;
  LW.dock.push({ r: r, b: b, t: simT });
  if (LW.coord && LW.coord.forget) LW.coord.forget(r.id);
  if (LW.sel === r) LW.sel = null;
  kill(r);   // off the street, still in the fleet (LW.dock)
  if (typeof gkDock === 'function') gkDock(r, b);
}
function fleetMaint(r) { LW.maint = (LW.maint || []).concat([{ name: r.label, co: r.co, t: simT }]).slice(-10); if (typeof gkDock === 'function') gkDock(r, 'maintenance'); }
