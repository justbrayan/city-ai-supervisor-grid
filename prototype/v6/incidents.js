/* Shanghai Trust Protocol v6 — incident response workflows on top of the shared incident list (LW.incidents,
 * opened by openIncident in events.js). Two protocols live here:
 *   • Stranded Robot Response: a robot stops unexpectedly where it obstructs a sidewalk / crossing / narrow passage.
 *   • Physical Interference Response: a robot is knocked over or pushed (simulated sensors: impact, tilt,
 *     displacement, no traction), nearby connected robots corroborate, the Grid raises its confidence.
 * Both reuse the coordinator's segment blocking (markBlocked → approaching robots reroute), the existing
 * operator / street-marshal escalation (operatorTakeover / runOps) and the inspector's verify step.
 * Protocol OFF: the physical incident still happens, but there is no Grid record, no corroboration,
 * no rerouting and no inspector alert; only the robot's own company may notice (its own telemetry, slower).
 * The Grid never records who caused an interference: people are never identified.
 */
var INC_STAGES = ['suspected', 'confirmed', 'company', 'inspector', 'recovery_req', 'recovery', 'resolved', 'verified'];
var INC_LABEL = { suspected: 'Suspected', confirmed: 'Confirmed', company: 'Company notified', inspector: 'Inspector notified', recovery_req: 'Recovery requested', recovery: 'Recovery in progress', resolved: 'Resolved', verified: 'Verified by inspector', local: 'No Grid record' };
var INC_KIND = { stranded: { icon: '🛑', name: 'Stranded robot' }, interference: { icon: '⚠️', name: 'Suspected physical interference' },
  offline: { icon: '📡', name: 'Robot offline' }, abnormal: { icon: '⏸', name: 'Abnormal inactivity' }, stuck: { icon: '🛑', name: 'Robot stopped' }, deadlock: { icon: '🔁', name: 'Deadlock' }, ignored: { icon: '🚫', name: 'Ignoring Grid instruction' } };
var INC_CFG = { strandAfter: 12, companyAck: 3, diagnose: 5, offHotline: 20, crewSpeed: 120, crewWork: 4, crewWorkReal: 12,   /* real map: the technician repairs on site for 12 s [ASSUMPTION], with a progress bar */
   corrDelay: [1, 3], confirmAt: 0.7,
  foodOK: 0.5, foodForce: null,      // chance the food survives an overturn; foodForce true/false fixes the outcome for testing
  damageP: 0.2, damageForce: null };  // chance an overturned robot is mechanically damaged (cannot be restored)
var CREW_ST = ['Dispatched', 'Traveling', 'Arrived', 'Recovering robot', 'Completed'];
function crewStatus(inc, st) { if (inc.crewSt === st) return; inc.crewSt = st; inc.crewLog = inc.crewLog || []; inc.crewLog.push({ t: simT, st: st }); incLog(inc, null, 'Recovery personnel: ' + st + '.'); }

/* the incident's place, in words */
function roleWord() { return mode === 'live' ? 'Operator' : 'Inspector'; }
function placeWord(r) {
  var s0 = r.route && r.route[r.ri], e = s0 && LW.G.edges[s0.e];
  if (e && e.cross) return 'crosswalk';
  if (onRamp(r)) return 'curb ramp';
  if (unitAt(r)) return 'narrow sidewalk';
  return 'sidewalk';
}
function curEdge(r) { var s = r.route && r.route[curEdgeIdx(r)]; return s ? s.e : null; }
function incLog(inc, stage, txt) {
  inc.log.push({ t: simT, stage: stage, txt: txt });
  if (stage && INC_STAGES.indexOf(stage) > INC_STAGES.indexOf(inc.stage || 'suspected')) inc.stage = stage;
}
/* a workflow incident: an entry in LW.incidents with a stage, an evidence list and a company / inspector trail */
function openFlow(r, kind, text, cause) {
  var old = LW.incidents.filter(function (i) { return i.robot === r && i.flow && i.stage !== 'verified' && i.stage !== 'resolved'; })[0];
  if (old) return old;
  var inc = { id: ++EV.seq, robot: r, rid: r.id, rname: r.label, co: r.co, coName: r.coName, kind: kind, text: text, cause: cause || '', t0: simT, status: 'open', flow: true,
    stage: 'suspected', grid: false, x: r.x, y: r.y, where: placeWord(r), edge: curEdge(r), segs: [], evidence: [], conf: 0, log: [], company: {}, alert: null, corr: {}, approached: 0 };
  LW.incidents.forEach(function (i) { if (i.robot === r && !i.flow && i.status !== 'verified') i.merged = inc.id; });
  LW.incidents.push(inc);
  return inc;
}
function incById(id) { return LW && LW.incidents.filter(function (i) { return i.id === id; })[0]; }
function incEvidence(inc, src, txt, w) {
  if (inc.evidence.some(function (e) { return e.src === src && e.txt === txt; })) return;
  inc.evidence.push({ t: simT, src: src, txt: txt, w: w || 0 }); inc.conf = Math.min(0.97, inc.conf + (w || 0));
}
function stageLabel(inc) { var t = stageLabel0(inc); return mode === 'live' && t ? t.replace(/inspector/i, function (m) { return m[0] === 'I' ? 'Operator' : 'operator'; }) : t; }
function stageLabel0(inc) { return inc.flow ? (inc.grid || inc.stage === 'verified' || inc.stage === 'resolved' ? INC_LABEL[inc.stage] : INC_LABEL.local) : { open: 'Open', resolved: 'Resolved, needs verifying', verified: 'Verified' }[inc.status]; }

/* ---------- Grid side: record, block, notify, warn (Protocol ON only) ---------- */
function gridTakeOver(inc) {
  var r = inc.robot; inc.grid = true; inc.gridT = simT;
  if (inc.kind === 'interference') {
    incLog(inc, 'suspected', r.label + ' reported an impact, abnormal tilt and displacement. Classified as suspected physical interference (cause unknown; no person is identified).');
    GRID.emit('OBSERVE', r.label + ' reports: sudden impact, tilt ' + inc.tilt + '°, displaced ' + inc.disp + ' m, wheels without traction. Recorded as SUSPECTED physical interference (no person identified). Waiting for nearby robots to corroborate.', r.id, { robot: r.label, co: r.coName, kind: 'observe', observed: 'impact · tilt · displacement', status: 'suspected' });
  } else {
    incLog(inc, 'confirmed', 'Grid checked movement history (stopped ' + Math.round(r.stillT) + ' s), status (' + (r.conn ? 'connected, not holding, no red light' : 'not sharing status') + ') and surroundings (path ahead clear). Robot is stranded on a ' + inc.where + '.');
    GRID.emit('OBSERVE', r.label + ' has stopped for ' + Math.round(r.stillT) + ' s on a ' + inc.where + ' with no Grid instruction, no red light and a clear path ahead. Recorded as a STRANDED ROBOT (' + (inc.cause || 'cause unknown') + ').', r.id, { robot: r.label, co: r.coName, kind: 'observe', observed: 'stopped ' + Math.round(r.stillT) + ' s', status: 'confirmed stranded' });
    blockAndNotify(inc);
  }
}
function blockAndNotify(inc) {
  var r = inc.robot, e = inc.edge || curEdge(r);
  if (e && LW.coord.status(e) !== 'blocked') { LW.coord.markBlocked(e, inc.kind === 'interference' ? 'overturned robot' : 'stranded robot'); inc.segs.push(e); }
  inc.blockedEdge = e;   // blocked by this workflow, or already by the coordinator's stopped-robot rule
  var aff = robots.filter(function (q) { return q.fleet && q !== r && q.status !== 'done' && q.route && q.route.slice(q.ri).some(function (s) { return s.e === e; }); });
  inc.warned = aff.length;
  GRID.emit('DECIDE', (e ? LW.coord.edgeLabel(e) : 'This segment') + ' marked ' + (inc.kind === 'interference' ? 'OBSTRUCTED' : 'potentially BLOCKED') + '. ' + aff.length + ' approaching robot(s) warned: reroute, or wait at a safe distance if no detour exists.', r.id,
    { robot: r.label, co: r.coName, kind: 'decide', why: 'keep other robots away from the ' + inc.where, status: aff.length + ' warned' });
  inc.company = { notified: simT, ack: null, diag: null };
  incLog(inc, 'company', r.coName + ' notified through the Grid.');
  GRID.emit('NOTIFY', r.coName + ' notified: ' + INC_KIND[inc.kind].name.toLowerCase() + ' ' + r.label + ' on a ' + inc.where + '. Awaiting acknowledgement.', r.id, { robot: r.label, co: r.coName, kind: 'alert', status: 'company notified' });
  inc.alert = { t: simT, ack: false };
  incLog(inc, 'inspector', roleWord() + ' alerted at the same time (location, robot, company).');
  GRID.emit('ALERT', roleWord() + ' alert: ' + INC_KIND[inc.kind].name + ' · ' + r.label + ' · ' + inc.where + '. Investigate and verify the area.', r.id, { robot: r.label, co: r.coName, kind: 'alert', status: 'inspector notified' });
}

/* ---------- company side: acknowledge, remote diagnosis, recovery ---------- */
function companyStep(inc) {
  var r = inc.robot, c = inc.company, alive = robots.indexOf(r) >= 0;
  if (!c.notified) return;
  var ackAfter = inc.grid ? INC_CFG.companyAck : 0;
  if (c.ack == null && simT - c.notified >= ackAfter) {
    c.ack = simT; incLog(inc, null, r.coName + ' acknowledged' + (inc.grid ? ' on the Grid (' + Math.round(c.ack - c.notified) + ' s after notification).' : ' (own telemetry; no shared record).'));
    if (inc.grid) GRID.emit('ACK', r.coName + ' acknowledged the incident for ' + r.label + ' and started a remote diagnosis.', r.id, { robot: r.label, co: r.coName, kind: 'ack', status: 'company acknowledged' });
  }
  if (c.ack != null && c.diag == null && simT - c.ack >= INC_CFG.diagnose) {
    c.diag = simT;
    var fixable = alive && r.conn && r.fault === 'stuck';
    if (opCity() && alive && (inc.kind === 'abnormal' || fixable)) {   // Operator Mode: remote reset doesn't help; the City operator can drive it clear
      c.result = inc.kind === 'abnormal' ? 'no fault found remotely' : 'remote reset failed';
      incLog(inc, null, r.coName + ' remote diagnosis: ' + (inc.kind === 'abnormal' ? 'no fault found.' : 'the navigation fault comes back after a reset.') + ' The robot is connected and can move: the City operator may take manual control.');
      if (inc.grid) GRID.emit('ACK', r.coName + ' reports ' + r.label + ' is responsive; asks the City operator to drive it clear manually.', r.id, { robot: r.label, co: r.coName, kind: 'ack', status: 'manual control requested' });
    } else if (fixable) {   // remote reset works for a navigation fault: reuse the operator path (backs out, clears the fault)
      c.result = 'remote reset'; incLog(inc, 'recovery', 'Remote diagnosis: navigation fault. ' + r.coName + ' operator is resetting the robot remotely.');
      operatorTakeover(r, inc.grid ? 'auto' : 'company');
    } else {
      c.result = 'needs people';
      incLog(inc, 'recovery_req', 'Remote diagnosis: ' + (!alive ? 'robot already removed.' : !r.conn ? 'no connection, the robot cannot be reached remotely.' : r.tipped ? 'robot is on its side and cannot right itself.' : 'drive motor fault, cannot move.') + ' Escalated to human recovery.');
      if (inc.grid) GRID.emit('ESCALATE', r.coName + ' cannot recover ' + r.label + ' remotely. Human recovery team requested; the Grid keeps the segment blocked until the robot is gone.', r.id, { robot: r.label, co: r.coName, kind: 'alert', status: 'recovery requested' });
      if (opCity() && alive) { inc.needPeople = true; inc.needT = simT; incLog(inc, null, 'Waiting for the City operator to dispatch recovery personnel.'); }
      else if (alive && !r.conn) operatorTakeover(r, 'auto');   // offline: the existing street-marshal path moves it
      else if (alive) sendCrew(inc);
    }
  }
  if (r.marshal && inc.stage !== 'recovery' && inc.stage !== 'resolved') incLog(inc, 'recovery', 'Street marshal on the way to move ' + r.label + ' by hand.');
}
function sendCrew(inc) {
  var r = inc.robot;
  if (r.marshal || r.crew) return;
  var side = r.real ? 0 : cityRoadAt(r.x, r.y - 120) ? 1 : -1, sx = r.real ? r.x + (Math.random() < .5 ? -1 : 1) * 520 : Math.max(30, Math.min(g.WW - 30, r.x + (r.x < g.WW - 700 ? 520 : -520)));
  var K = r.real ? realSpawnCrew(r) : addNpc('worker', sx, r.y, { speed: INC_CFG.crewSpeed });   /* real map: a person who walks the pedestrian network from a random place in the city */
  if (!K) return; K.inc = inc.id; K.kind = r.real ? 'ped' : 'worker'; K.assist = 1; K.crew = 1; if (!r.real) { K.ghost = 1; go(K, [[r.x + 40, r.y + side * 4]]); } pill(K, '🧰 ' + r.coName.toUpperCase() + ' RECOVERY CREW', 'purple'); r.crew = K; inc.crewT = simT; K.inc = inc.id;
  incLog(inc, 'recovery', r.coName + ' recovery crew on the way (~' + Math.round(Math.hypot(K.x - r.x, K.y - r.y) / INC_CFG.crewSpeed) + ' s).'); crewStatus(inc, 'Dispatched');
}
function crewWorkT(r) { return r.real ? INC_CFG.crewWorkReal : INC_CFG.crewWork; }
function crewProgress(inc) { return inc && inc.workT && inc.crewSt !== 'Completed' ? Math.max(0, Math.min(1, (simT - inc.workT) / crewWorkT(inc.robot))) : null; }   // repair progress 0–1 while the crew works
function crewStep(inc) {
  var r = inc.robot, K = r.crew; if (!K) return;
  if (inc.crewSt === 'Dispatched' && simT - inc.crewT > 1) crewStatus(inc, 'Traveling');
  if (!idle(K)) return;
  if (r.real && !(K.atRobot && Math.hypot(K.x - r.x, K.y - r.y) < r.r + 2.5 * REAL.PX)) return;   // real map: work starts only when the technician physically stands beside the robot
  if (!inc.workT) { inc.workT = simT; crewStatus(inc, 'Arrived'); pill(K, '🧰 RECOVERING ' + r.name, 'purple'); r.ov = ['RECOVERY CREW ON SITE', 'purple']; return; }
  if (inc.crewSt === 'Arrived' && simT - inc.workT >= 1) crewStatus(inc, 'Recovering robot');
  if (r.real && inc.workT) r.ov = ['UNDER REPAIR ' + Math.round(100 * crewProgress(inc)) + ' %', 'purple'];   // out of service while the technician works
  if (simT - inc.workT < crewWorkT(r)) return;
  recoverOutcome(inc, K);
}
/* the crew's on-site findings: can the robot be restored safely, and (after an overturn) is the food still deliverable? */
function recoverOutcome(inc, K) {
  var r = inc.robot, over = !!r.tipped, pick = function (force, p) { return force != null ? !!force : Math.random() < p; };
  var mechOK = r.fault === 'motor' ? false : over ? !pick(INC_CFG.damageForce, INC_CFG.damageP) : true;   // motor fault: never safe to drive on
  var foodOK = over ? pick(INC_CFG.foodForce, INC_CFG.foodOK) : true;
  inc.outcome = { mechOK: mechOK, foodOK: foodOK, over: over, t: simT };
  crewStatus(inc, 'Completed'); r.crew = null; pill(K, null); K.crewDone = true; if (!r.real) go(K, [[K.x < g.WW / 2 ? -60 : g.WW + 60, K.y]], 130);
  if (r.real && protocolOn()) GRID.emit('RESOLVED', 'Repair completed on site: recovery technician finished work on ' + r.label + ' (' + (mechOK ? 'robot ' + (foodOK ? 'back in service' : 'working, food disposed') : 'not safe to operate, collected') + ').', r.id, { robot: r.label, co: r.coName, kind: 'resolved', status: 'repair completed' });   // the Grid / operator is told the repair is done
  if (over) incLog(inc, null, 'Crew report: food ' + (foodOK ? 'checked and still in good condition, safe to deliver.' : 'damaged or spilled in the overturn, cannot be delivered.'));
  incLog(inc, null, 'Crew report: robot ' + (mechOK ? 'mechanically safe' + (over ? ' after being set upright' : '') + '.' : 'not safe to operate (' + (r.fault === 'motor' ? 'drive motor fault' : 'damaged in the overturn') + ').'));
  if (LW.coord && protocolOn()) LW.coord.clearFor(r.id);
  var keepBlocked = opCity();   // Operator Mode: the segment reopens only when a robot reports it clear (gkSense)
  if (keepBlocked) inc.awaitClear = inc.segs.slice();
  else inc.segs.forEach(function (e) { if (LW.coord) LW.coord.clearBlocked(e); });
  var order = r.order;
  if (mechOK && foodOK) {   // A: back in service, original delivery continues
    r.tipped = null; r.fault = null; r.conn = true; r.stuck = false; r.stillT = 0; r.headOnT = 0; r.ov = ['RESTORED: RESUMING DELIVERY', 'green'];
    if (!replanFromHere(r, 'RESTORED BY RECOVERY CREW')) resumePath(r);
    finishFlow(inc, r.label + ' restored by the recovery crew' + (over ? ', food OK' : '') + '. ' + (r.life === 'delivering' || !r.life ? 'Original delivery continues.' : 'Back in service.'));
    return;
  }
  if (order && (r.life === 'delivering' || !r.life)) orderCompromised(r, inc, foodOK ? 'robot out of service' : 'food damaged in an overturn');
  if (mechOK) {   // B with a working robot: food disposed, robot returns empty to a restaurant
    r.tipped = null; r.fault = null; r.conn = true; r.stuck = false; r.stillT = 0; r.cargo = 'empty (food disposed)';
    if (typeof lifeReturn === 'function' && LW.cycle) lifeReturn(r, 'food disposed'); else { r.outT = simT; r.status = 'disc'; r.gone = 1; }
    finishFlow(inc, r.label + ' set upright; food could not be delivered and was disposed. Replacement order created.');
    return;
  }
  r.tipped = null; r.fault = null; r.outT = simT; r.status = 'disc'; r.life = 'maintenance'; r.ov = ['COLLECTED BY RECOVERY CREW', 'grey'];
  r.gone = 1;   // lifted onto the crew's cart (out of service: under maintenance)
  if (typeof fleetMaint === 'function') fleetMaint(r);
  finishFlow(inc, 'Recovery crew collected ' + r.label + ' (out of service, under maintenance). ' + inc.where[0].toUpperCase() + inc.where.slice(1) + ' physically cleared.');
}
/* the delivery cannot be completed: tell the company and the restaurant, then a NEW order with a new robot and route */
function orderCompromised(r, inc, why) {
  if (r.real) return realReplacement(r, inc, why);
  var o = r.order; if (!o || o.status === 'cancelled') return null;
  o.status = 'cancelled'; o.why = why; o.t1 = simT;
  var msg = 'Order #' + o.id + ' (' + o.from.name + ' → ' + o.to.name + ') cancelled: ' + why + '. ' + r.coName + ' and ' + o.from.name + ' notified.';
  if (inc) incLog(inc, null, msg);
  GRID.emit('NOTIFY', msg, r.id, { robot: r.label, co: r.coName, kind: 'alert', status: 'order compromised' });
  var n = typeof orderNew === 'function' ? orderNew(o.from, r.co, o.to, { replaces: o.id }) : null;
  if (!n) { var nr = deployRobot(o.from, r.co, o.to); if (nr) { nr.order = { id: 'R' + o.id, from: o.from, to: o.to, status: 'delivering', replaces: o.id }; } }
  if (inc) incLog(inc, null, 'Replacement delivery ' + (n ? '#' + n.id + ' ' + n.status : 'dispatched') + ' from ' + o.from.name + ' (new robot, new route).');
  if (inc) inc.replacement = n ? n.id : 'R' + o.id;
  return n;
}
function finishFlow(inc, txt) {
  if (inc.stage === 'resolved' || inc.stage === 'verified') return;
  inc.status = 'resolved'; inc.resT = simT; incLog(inc, 'resolved', txt);
  if (!inc.awaitClear) inc.segs.forEach(function (e) { if (LW.coord && LW.coord.status(e) === 'blocked') LW.coord.clearBlocked(e); });
  if (inc.grid && protocolOn()) GRID.emit('RESOLVED', txt + ' Segment reopened. Inspector: please verify the area is safe.', inc.rid, { robot: inc.rname, co: inc.coName, kind: 'resolved', status: 'resolved, needs verifying' });
}

/* ---------- detection ---------- */
function legitStop(r) {   // waiting that is part of normal operation: never a stranded robot
  return !!(r.curIns || (r.ov && /CROSSING|RED SIGNAL|WAIT|YIELD|GIVING WAY|PEOPLE/i.test(r.ov[0])) || r.headOnT > 0.5 || (r.bk && r.blk > 0) || r.opPending);
}
function strandCause(r) {
  if (r.tipped) return null;
  if (r.fault === 'motor') return 'drive motor fault';
  if (r.fault === 'stuck') return 'navigation fault';
  if (!r.conn) return 'lost connection, safe-stopped';
  return null;
}
function incTick(dt) {
  if (!LW) return;
  var P = protocolOn();
  robots.forEach(function (r) {
    if (!r.fleet || r.status === 'done' || r.delay > 0 || r.outT || r.manual) return;
    var cause = strandCause(r);
    if (cause && r.stillT >= INC_CFG.strandAfter && (r.fault === 'motor' || !r.conn || !legitStop(r))) {   // a broken motor / lost link is never 'legitimate waiting', even with a robot in front
      var inc = openFlow(r, 'stranded', r.label + ' stranded on a ' + placeWord(r) + ' (' + cause + ')', cause);
      if (!inc.grid && P && !inc.gridT) gridTakeOver(inc);
      else if (!P && !inc.company.notified && r.conn && r.stillT >= INC_CFG.strandAfter + INC_CFG.offHotline) {   // OFF: the company notices its own robot, late
        inc.company = { notified: simT, ack: null, diag: null }; incLog(inc, null, r.coName + ' noticed its robot had stopped (own telemetry, no shared record, other companies not told).');
      }
    }
  });
  LW.incidents.forEach(function (inc) {
    if (!inc.flow || inc.stage === 'verified') return;
    var r = inc.robot, alive = robots.indexOf(r) >= 0;
    if (inc.stage !== 'resolved') {
      if (P && !inc.grid && !(inc.kind === 'interference' && !inc.reported)) gridTakeOver(inc);   // protocol switched ON mid-incident
      if (inc.kind === 'interference') interferenceStep(inc, P);
      if (inc.company.notified) companyStep(inc);
      crewStep(inc);
      // robots that drive into the obstructed spot while the incident is open (safety measure)
      robots.forEach(function (q) { if (q.fleet && q !== r && q.status !== 'done' && !(q.delay > 0) && Math.hypot(q.x - inc.x, q.y - inc.y) < 70) { if (!inc.corr['near' + q.id]) { inc.corr['near' + q.id] = 1; inc.approached++; } } });
      if (!alive) finishFlow(inc, inc.rname + ' is no longer on the street.');
      else if (inc.kind === 'abnormal' && !r.crew && !r.opCtl && r.stillT === 0 && !r.fault) finishFlow(inc, r.label + ' is moving normally again' + (inc.manualT ? ' (operator moved it manually, then returned it to autonomous mode)' : '') + '.');
      else if (inc.kind === 'stranded' && !strandCause(r) && !r.crew && r.stillT === 0) finishFlow(inc, r.label + ' is moving again (' + (inc.company.result || 'recovered') + ').');
      else if (r.outT && !r.crew) finishFlow(inc, r.label + ' moved off the ' + inc.where + ' and taken out of service.');
    }
  });
}

/* ---------- Physical Interference: the event, the robot's own sensors, corroboration ---------- */
function knockOver(r, how) {
  var push = how === 'push', e = LW.G.edges[curEdge(r)], vert = e && e.axis === 'y', d = push ? 26 : 12;
  var side = vert ? (cityRoadAt(r.x + 90, r.y) ? 1 : cityRoadAt(r.x - 90, r.y) ? -1 : 1) : (cityRoadAt(r.x, r.y + 90) ? 1 : cityRoadAt(r.x, r.y - 90) ? -1 : 1);   // toward the curb
  var nx = r.x + (vert ? side * d : 0), ny = r.y + (vert ? 0 : side * d);
  if (!r.real && robotOK(nx, ny)) { r.x = nx; r.y = ny; } else d = 0;   // real map: stays on its sidewalk spot
  r.tipped = { t: simT, ang: (Math.random() < .5 ? -1 : 1) * (push ? 0.5 : 1.45), how: push ? 'pushed toward the curb' : 'knocked onto its side' };
  r.fault = 'tipped'; r.path = []; r.curIns = null; r.stillT = 0;
  var inc = openFlow(r, 'interference', r.label + ' ' + r.tipped.how + ' on a ' + placeWord(r), 'external force (suspected)');
  inc.tilt = push ? 31 : 82; inc.disp = Math.max(0.3, d / 30).toFixed(1); inc.x = r.x; inc.y = r.y; inc.how = r.tipped.how;
  incEvidence(inc, r.label, 'IMU: sudden impact (' + (push ? '2.6' : '4.1') + ' g)', 0.15);
  incEvidence(inc, r.label, 'Tilt sensor: ' + inc.tilt + '° from upright', 0.15);
  incEvidence(inc, r.label, 'Odometry vs position: displaced ' + inc.disp + ' m without driving', 0.1);
  incEvidence(inc, r.label, 'Drive: wheels spinning without traction, cannot move', 0.05);
  inc.reported = simT;
  if (protocolOn()) gridTakeOver(inc);
  else { incLog(inc, null, r.label + ' sent a tipping alarm to ' + r.coName + ' only (no Grid: other companies and the inspector are not told).'); inc.company = { notified: simT + INC_CFG.offHotline, ack: null, diag: null }; inc.offWait = true; }
  return inc;
}
function interferenceStep(inc, P) {
  var r = inc.robot; if (robots.indexOf(r) < 0) return;
  if (inc.offWait && simT >= inc.company.notified) { inc.offWait = false; incLog(inc, null, r.coName + ' picked up the alarm (company hotline, ' + INC_CFG.offHotline + ' s).'); }
  if (inc.offWait) return;
  if (!P || !inc.grid) return;
  // nearby connected robots corroborate independently (their own cameras / lidar), after a short sensing delay
  robots.forEach(function (q) {
    if (!q.fleet || q === r || !q.conn || q.status === 'done' || q.delay > 0 || q.tipped) return;
    var d = Math.hypot(q.x - r.x, q.y - r.y); if (d > SENSE_R) return;
    var k = 'c' + q.id; if (!inc.corr[k]) { inc.corr[k] = simT + INC_CFG.corrDelay[0] + Math.random() * (INC_CFG.corrDelay[1] - INC_CFG.corrDelay[0]); return; }
    if (inc.corr[k] > 0 && simT >= inc.corr[k]) {
      inc.corr[k] = -1;
      var n = inc.evidence.filter(function (e) { return e.src !== r.label; }).length;
      var txt = n % 2 === 0 ? 'camera: ' + r.name + ' lying ' + (r.tipped && Math.abs(r.tipped.ang) > 1 ? 'on its side' : 'tilted at the curb') + ', ' + Math.round(d / 30) + ' m ahead' : 'lidar: ' + inc.where + ' obstructed at ' + Math.round(r.x / 30) + ' m';
      incEvidence(inc, q.label, txt, 0.22);
      GRID.emit('OBSERVE', q.label + ' independently reports ' + txt + '. Confidence ' + Math.round(inc.conf * 100) + '%.', q.id, { robot: q.label, co: q.coName, kind: 'observe', observed: txt, status: 'corroboration' });
    }
  });
  if (inc.stage === 'suspected' && (inc.conf >= INC_CFG.confirmAt || simT - inc.gridT > 10)) {
    var nCorr = inc.evidence.filter(function (e) { return e.src !== r.label; }).length;
    incLog(inc, 'confirmed', nCorr ? 'Confirmed by ' + nCorr + ' nearby robot(s) from other sensors (confidence ' + Math.round(inc.conf * 100) + '%). Robot overturned / displaced; cause: suspected physical interference. No person is identified or recorded.' :
      'No other robot nearby to corroborate; the robot\'s own readings stayed abnormal for 10 s. Confirmed on its own evidence (confidence ' + Math.round(inc.conf * 100) + '%).');
    GRID.emit('DECIDE', 'Incident CONFIRMED: ' + r.label + ' ' + inc.how + ' (confidence ' + Math.round(inc.conf * 100) + '%, ' + nCorr + ' corroboration(s)). Classified as suspected physical interference; nobody is accused or identified.', r.id, { robot: r.label, co: r.coName, kind: 'decide', why: 'impact + tilt + displacement' + (nCorr ? ' + independent observations' : ''), status: 'confirmed' });
    blockAndNotify(inc);
  }
}
/* the interference event: someone kicks or pushes a robot. The person is a normal pedestrian who walks on;
 * the simulation never gives them an identity and the Grid never sees them. */
function interferenceEvent(r) {
  r = r || pickRobot(function (q) { return !unitAt(q) && !(LW.G.edges[curEdge(q)] || {}).cross && !onRamp(q); }) || pickRobot();
  if (!r) return null;
  var w = walkAt(r.x, r.y), p = w && placePed(w, (w.axis === 'x' ? r.x : r.y) + 26);
  if (p) { p.angry = simT + 4; p.spawned = 1; }
  var inc = knockOver(r, Math.random() < .5 ? 'push' : 'kick');
  return { where: r.label, robot: r, until: simT + 999, inc: inc };
}
/* the robot's motor fails: a stranded robot that needs people to move it */
function motorFault(r) {
  r = r || pickRobot(); if (!r) return null;
  r.fault = 'motor';
  return { where: r.label, robot: r, until: simT + 999 };
}

/* ---------- inspector actions on an incident (alerts / incident card) ---------- */
function incDist(inc) { return Math.hypot(inc.x - player.x, inc.y - player.y); }
function incAct(id, a) {
  var inc = incById(id); if (!inc) return null;
  var r = inc.robot, alive = robots.indexOf(r) >= 0, near = incDist(inc) <= REACH * 1.4;
  if (a === 'ack') { if (inc.alert) inc.alert.ack = true; inc.found = true; incLog(inc, null, 'Inspector acknowledged the alert.'); return { v: 'info', h: 'Alert acknowledged', t: 'It stays in your list until the incident is resolved and verified.' }; }
  if (a === 'go') { inc.found = true; LW.target = inc.id; if (alive) selectRobot(r); return { v: 'info', h: 'Marked on the mini-map', t: 'Walk to the 📍 marker (' + Math.round(incDist(inc) / 30) + ' m). Actions work on site.' }; }
  if (!near) return { v: 'info', h: 'Too far away', t: 'Walk to the incident first (' + Math.round(incDist(inc) / 30) + ' m away).' };
  inc.found = true;
  if (a === 'escalate') {
    if (inc.stage === 'resolved' || inc.stage === 'verified') return { v: 'bad', h: 'Already resolved', t: 'Nothing to escalate: verify the area instead.' };
    if (r.crew || r.marshal) return { v: 'info', h: 'Recovery already on the way', t: 'A recovery crew is already assigned.' };
    incLog(inc, 'recovery_req', 'Inspector escalated to human recovery' + (inc.company.ack ? '' : ' (company had not acknowledged yet)') + '.');
    GRID.emit('ESCALATE', 'Inspector escalated ' + inc.rname + ' to a human recovery team.', inc.rid, { robot: inc.rname, co: inc.coName, kind: 'alert', status: 'recovery requested' });
    if (!inc.company.notified) inc.company = { notified: simT, ack: simT, diag: simT, result: 'inspector escalation' };
    if (alive) sendCrew(inc); return { v: 'ok', h: 'Escalated', t: 'Recovery crew dispatched. The incident stays open until the robot is cleared.' };
  }
  if (a === 'verify') {
    var robotOk = !alive || r.outT || (!r.tipped && !strandCause(r));
    var blockers = robots.filter(function (q) { return q !== r && q.fleet && q.status !== 'done' && (q.tipped || strandCause(q)) && Math.hypot(q.x - inc.x, q.y - inc.y) < 120; }).length;
    if (inc.stage !== 'resolved' && !robotOk) return { v: 'bad', h: 'Not safe yet', t: (r.tipped ? r.name + ' is still on its side.' : r.name + ' is still stopped here.') + ' Wait for recovery or escalate.' };
    if (blockers) return { v: 'bad', h: 'Area not clear', t: 'Another faulty robot is still within 4 m.' };
    if (inc.stage !== 'resolved') finishFlow(inc, 'Inspector confirmed the robot is clear.');
    inc.status = 'verified'; incLog(inc, 'verified', 'Inspector verified on site: robot ' + (alive && !r.outT ? 'operating normally' : 'removed') + ', ' + inc.where + ' clear and safe.');
    if (alive && LW.coord && protocolOn()) LW.coord.clearFor(r.id);
    if (protocolOn()) GRID.emit('RESOLVED', 'Inspector verified ' + inc.rname + ' incident closed: ' + inc.where + ' safe.', inc.rid, { robot: inc.rname, co: inc.coName, kind: 'resolved', status: 'verified' });
    choices.ok++; return { v: 'ok', h: '✅ Verified', t: 'Incident closed in the log. Company responsibility recorded.' };
  }
  return null;
}
