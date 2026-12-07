/* Shanghai Trust Protocol v6 — Operator Mode: the player IS the human operator of the City AI Supervisor Grid.
 * The operator sees ONLY what registered robots have reported (GK = Grid Knowledge), never the physical world:
 *   • robot telemetry (heartbeat): last reported position, state, route, destination, self-diagnosed faults, tilt;
 *   • robot sensor reports: aggregate crowd counts per segment, obstacles in sensor range, "path clear" reports;
 *   • incidents the Grid recorded (LW.incidents with a Grid record).
 * Every observation is timestamped. Unobserved segments are UNKNOWN (not clear), old ones OUTDATED, a disconnected
 * robot keeps only its last known position. Several robots reporting the same thing raises confidence; a robot
 * reporting the opposite is shown as CONFLICTING. People are never shown or identified: counts only.
 * Operator actions: request observations, take manual control of a responsive robot, return it to autonomous
 * mode, dispatch recovery personnel, notify / escalate to the company, flag conflicting reports, verify resolution.
 * Reuses incidents.js (openFlow, sendCrew, recovery outcome), fleet.js (replanFromHere) and the coordinator.
 */
var GK = null;
var GK_CFG = { beat: 0.25, lostAfter: 3, fresh: 20, outdated: 90, keepReps: 12, repAge: 120, obsKeep: 6, crewFallback: 90 };
var OPS = { ctl: null, msg: null, key: '', ctlT: 0, ctlFrom: null, tick: 0 };
/* Free Roam's Protocol Grid view is the operator's workplace (opView in liveui.js); the operator exists in the city
   whenever the Grid runs (opCity), whichever view is on screen, so switching views never changes the simulation */
function opCity() { return mode === 'live' && protocolOn(); }

function gkReset() { GK = { rob: {}, seg: {}, obst: [] }; OPS.ctl = null; OPS.msg = null; OPS.key = ''; }
function gkOn() { return !!(GK && LW && protocolOn()); }
function gkAge(t) { return t == null ? Infinity : simT - t; }
function ago(t) { var a = gkAge(t); return a === Infinity ? 'never' : a < 1.5 ? 'just now' : Math.round(a) + ' s ago'; }

/* ---------- robot → Grid reports ---------- */
function gkBeat(r, dt) {   // telemetry heartbeat: only connected robots, only with the protocol ON
  if (!gkOn() || !r.fleet || !r.conn) return;
  r.beatT = (r.beatT || 0) - dt; if (r.beatT > 0) return; r.beatT = GK_CFG.beat;
  var e = GK.rob[r.id] || (GK.rob[r.id] = { id: r.id, name: r.name, label: r.label, co: r.co, coName: r.coName, col: r.col, obs: [], first: simT });
  e.x = r.x; e.y = r.y; e.t = simT; e.state = r.ov ? r.ov[0] : (r.state || 'moving'); e.life = lifeLabelSafe(r); e.stillT = r.stillT || 0;
  e.edge = curEdge(r); e.route = r.route.slice(r.ri).map(function (s) { return s.e; }); e.path = r.real ? realRoutePts(r, 60) : r.path.slice(0, 60).map(function (p) { return [p.x, p.y]; });
  e.dest = r.destB ? r.destB.name : (r.destName || ''); e.destXY = r.destB ? [r.destB.dx, r.destB.dy] : null; e.order = r.order ? r.order.id : null; e.cargo = r.cargo;
  e.fault = r.tipped ? 'tilt ' + Math.round(Math.abs(r.tipped.ang) * 57) + '° · impact detected · no traction' : r.fault === 'motor' ? 'drive motor fault' : r.fault === 'stuck' ? 'navigation fault (localization lost)' : '';
  e.opCtl = !!r.opCtl; e.docked = null; e.maint = false; e.code = r.storeCode || ''; e.ring = r.ringCol || ''; e.origin = r.originName || '';
  e.reroute = r.oldPath && simT < r.oldPathT ? { t: r.oldPathT, pts: r.oldPath.slice(0, 40).map(function (p) { return [p.x, p.y]; }) } : null;   // the robot confirms the Grid's new route: old route shown dashed
}
function lifeLabelSafe(r) { return typeof lifeLabel === 'function' ? lifeLabel(r) : (r.state || ''); }
function gkObs(e, txt) { if (e.obs[0] && e.obs[0].txt === txt) { e.obs[0].t = simT; return; } e.obs.unshift({ t: simT, txt: txt }); if (e.obs.length > GK_CFG.obsKeep) e.obs.pop(); }
function segRep(id, r, rep) {
  var S = GK.seg[id] || (GK.seg[id] = { reps: [], t: null, n: null, nT: null });
  rep.id = r.id; rep.name = r.name; rep.t = simT;
  var last = S.reps[S.reps.length - 1];
  if (last && last.id === r.id && !!last.blocked === !!rep.blocked && !!last.clear === !!rep.clear && simT - last.t < 3) S.reps[S.reps.length - 1] = rep;   // same robot, same report: refresh, don't flood
  else S.reps.push(rep);
  S.reps = S.reps.filter(function (q) { return simT - q.t < GK_CFG.repAge; }).slice(-GK_CFG.keepReps);
  S.t = simT; if (rep.n != null) { S.n = rep.n; S.nT = simT; }
}
function gkSense(r, sn, ob, cw) {   // a sensor report (once per second per robot, protocol ON)
  if (!gkOn()) return;
  var e = GK.rob[r.id]; if (!e) { gkBeat(r, 1); e = GK.rob[r.id]; }
  (cw || []).forEach(function (c) { segRep(c.e, r, { n: c.n }); });
  ob.hit.forEach(function (id) { segRep(id, r, { blocked: true }); });
  ob.clear.forEach(function (id) { segRep(id, r, { clear: true }); });
  var tmp = sn.obst.filter(function (o) { return o.tmp; });
  tmp.forEach(function (o) {
    var key = Math.round(o.x / 40) + ':' + Math.round(o.y / 40), k = GK.obst.filter(function (q) { return q.key === key; })[0];
    if (!k) { k = { key: key, x: o.x, y: o.y, w: o.w, h: o.h, first: simT, by: {} }; GK.obst.push(k); if (GK.obst.length > 30) GK.obst.shift(); }
    k.by[r.id] = simT; k.t = simT; k.cleared = null;
  });
  GK.obst.forEach(function (k) {   // a robot that looks at a reported obstacle's spot and no longer sees it reports it cleared
    if (k.cleared || Math.hypot(k.x + k.w / 2 - r.x, k.y + k.h / 2 - r.y) > SENSE_R - 40) return;
    if (!tmp.some(function (o) { return Math.round(o.x / 40) + ':' + Math.round(o.y / 40) === k.key; })) { k.cleared = simT; k.clearBy = r.name; }
  });
  var n0 = cw && cw[0] ? cw[0].n : 0;
  gkObs(e, tmp.length ? 'obstacle within ' + Math.round(SENSE_R / 30) + ' m' : ob.hit.length ? 'path ahead obstructed' : n0 >= 6 ? n0 + ' people nearby (count only), slowing down' : n0 >= 3 ? n0 + ' people nearby (count only)' : 'path ahead clear');
  // an incident area kept blocked after recovery reopens only on a robot's report that it is clear
  LW.incidents.forEach(function (inc) {
    if (!inc.awaitClear || !inc.awaitClear.length || Math.hypot(inc.x - r.x, inc.y - r.y) > SENSE_R - 40) return;
    var still = robots.some(function (q) { return q.fleet && (q.fault || q.tipped || !q.conn) && Math.hypot(q.x - inc.x, q.y - inc.y) < 60; }) || lvl.obst.some(function (o) { return o.tmp && Math.hypot(o.x + o.w / 2 - inc.x, o.y + o.h / 2 - inc.y) < 120; });
    if (still) return;
    inc.awaitClear.forEach(function (id) { if (LW.coord.status(id) === 'blocked') LW.coord.clearBlocked(id); segRep(id, r, { clear: true }); });
    inc.awaitClear = []; inc.clearBy = r.label; inc.clearT = simT;
    incLog(inc, null, r.label + '\'s sensors report the ' + inc.where + ' clear. Segment reopened on that evidence.');
    GRID.emit('OBSERVE', r.label + ' reports the ' + inc.where + ' of incident #' + inc.id + ' clear (own sensors). Segment reopened.', r.id, { robot: r.label, co: r.coName, kind: 'observe', status: 'segment reopened' });
  });
}
function gkDock(r, where) {   // docking / leaving the bay / maintenance are reported by the company's fleet system
  if (!GK) return; var e = GK.rob[r.id]; if (!e) return;
  if (where === 'maintenance') { e.maint = true; e.docked = null; e.t = simT; return; }
  e.docked = where ? where.name : null; e.t = simT; if (where) { e.x = where.dx; e.y = where.dy; e.path = []; e.route = []; e.life = 'Available'; }
}
function gkLink(e) { return e.maint ? 'maintenance' : e.docked ? 'docked' : gkAge(e.t) <= GK_CFG.lostAfter ? 'connected' : 'disconnected'; }

/* what the Grid knows about one sidewalk segment */
function gkSeg(id) {
  var S = GK && GK.seg[id], age = S ? gkAge(S.t) : Infinity, st = LW.coord.status(id);
  var recent = S ? S.reps.filter(function (q) { return simT - q.t < 30; }) : [];
  var ids = {}; recent.forEach(function (q) { ids[q.id] = 1; });
  var bl = {}, cl = {}; recent.forEach(function (q) { if (q.blocked) bl[q.id] = 1; if (q.clear) cl[q.id] = 1; });
  var conflict = Object.keys(bl).some(function (k) { return Object.keys(cl).some(function (c) { return c !== k; }); });
  var fresh = age < GK_CFG.fresh ? 'recent' : age < GK_CFG.outdated ? 'outdated' : 'unknown';
  var n = S && S.nT != null && gkAge(S.nT) < GK_CFG.outdated ? S.n : null;
  return { age: age, fresh: fresh, n: n, st: st, robots: Object.keys(ids).length, conflict: conflict,
    word: st === 'blocked' ? 'Blocked (Grid record)' : fresh === 'unknown' ? 'Unknown: not recently observed' : conflict ? 'Conflicting reports' : (fresh === 'outdated' ? 'Outdated · ' : '') + (Object.keys(ids).length >= 2 ? 'Confirmed by ' + Object.keys(ids).length + ' robots' : 'Reported by one robot') };
}

/* ---------- Grid inference: abnormal inactivity (never legitimate waiting) ---------- */
function legitWhy(r) {
  if (r.curIns) return 'following an active Grid instruction';
  var o = r.ov && r.ov[0] || '';
  if (/RED SIGNAL/.test(o)) return 'waiting at a red signal';
  if (/PEOPLE|PEDESTRIAN|PERSON/.test(o)) return 'yielding to pedestrians';
  if (/ROBOT AHEAD|SLOT|POCKET|GIVING WAY/.test(o)) return 'waiting for another robot to clear';
  if (/OBSTACLE/.test(o)) return 'paused for an obstacle its sensors detect';
  if (r.bk && r.blk > 0) return r.bk.kind === 'robot' ? 'waiting for another robot to clear' : 'yielding to someone in its path';
  return null;
}
function opAbnormal(r) {
  if (!r || !r.fleet || !r.conn || r.opCtl || r.crew || r.outT || r.status === 'done' || r.delay > 0) return null;
  if (r.fault === 'stuck') return 'navigation fault: stopped although its path is clear';
  if (r.headOnT > 8) return 'repeated stop–advance–freeze cycle (' + Math.round(r.headOnT) + ' s)';
  if ((r.turnN || 0) >= 3 && simT - r.turnLast < 30) return 'keeps trying to enter a blocked passage';
  if (r.stillT > 25 && !legitWhy(r) && !r.fault && !r.tipped) return 'idle ' + Math.round(r.stillT) + ' s with no valid reason reported';
  return null;
}
function opCanManual(r) {
  if (!r || robots.indexOf(r) < 0) return { ok: false, why: 'Robot is not on the street.' };
  var e = GK && GK.rob[r.id];
  if (r.opCtl) return { ok: false, why: 'Already under your manual control.' };
  if (!r.conn || !e || gkLink(e) !== 'connected') return { ok: false, why: 'Disconnected: there is no control link. Dispatch recovery personnel.' };
  if (r.tipped) return { ok: false, why: 'Overturned: it cannot move. Dispatch recovery personnel.' };
  if (r.fault === 'motor') return { ok: false, why: 'Drive motor fault: physically unable to move. Dispatch recovery personnel.' };
  if (r.crew || r.manual || r.outT) return { ok: false, why: 'People are handling this robot on site.' };
  if (gkAge(e.t) > 1.5) return { ok: false, why: 'Telemetry is outdated. Request a fresh observation first.' };
  var ab = opAbnormal(r); if (ab) return { ok: true, why: 'Grid flagged: ' + ab + '.' };
  var lw = legitWhy(r);
  return { ok: false, why: 'Operating normally' + (lw ? ' (' + lw + ')' : '') + ': manual control is only for robots the Grid flags as stuck.' };
}
function opNeedsPeople(r) { return !!(r && (r.tipped || r.fault === 'motor' || !r.conn || (r.fault === 'stuck' && r.stillT > 60))); }

/* ---------- per-frame operator logic ---------- */
function opTick(dt) {
  if (mode !== 'live' || !LW) return;
  var R = OPS.ctl;
  if (R) { if (robots.indexOf(R) < 0) { OPS.ctl = null; } else if (view === 'grid') { cam.follow = false; cam.tx = R.x; cam.ty = R.y; } }
  if (OPS.popInc) {   // a popup opened from an incident closes as soon as that incident is resolved
    var pi = incById(OPS.popInc); if (!pi || !opIncActive(pi)) { OPS.popInc = null; if (LW.sel) closeInspPopup(); }
  }
  if (!protocolOn()) return;
  OPS.tick -= dt; if (OPS.tick > 0) return; OPS.tick = 1;
  robots.forEach(function (r) {   // abnormal inactivity → an incident the operator is alerted to (once per robot until resolved)
    var why = opAbnormal(r); if (!why || r.fault === 'stuck') return;   // nav faults already open a Stranded Robot incident
    if (LW.incidents.some(function (i) { return i.flow && i.robot === r && i.stage !== 'resolved' && i.stage !== 'verified'; })) return;
    var inc = openFlow(r, 'abnormal', r.label + ': ' + why, why); inc.grid = true; inc.gridT = simT;
    incLog(inc, 'confirmed', 'Grid compared ' + r.label + '\'s reports (stopped ' + Math.round(r.stillT) + ' s, no red light, no Grid hold, nothing in its path reported). Classified as abnormal inactivity.');
    GRID.emit('OBSERVE', 'Abnormal inactivity: ' + r.label + ' (' + why + '). Operator alerted; manual control available while it stays connected.', r.id, { robot: r.label, co: r.coName, kind: 'alert', status: 'abnormal' });
    inc.alert = { t: simT, ack: false }; incLog(inc, 'inspector', 'Operator alerted.');
  });
  LW.incidents.forEach(function (inc) {   // the operator is the dispatcher; if nobody acts for 90 s the company sends its own crew
    var r = inc.robot; if (!inc.flow || !inc.needPeople || r.crew || robots.indexOf(r) < 0 || inc.stage === 'resolved' || inc.stage === 'verified') return;
    if (simT - inc.needT > GK_CFG.crewFallback) { incLog(inc, null, r.coName + ' sent its own crew: no operator dispatch for ' + GK_CFG.crewFallback + ' s.'); sendCrew(inc); }
  });
  LW.incidents.forEach(function (inc) {   // stuck but responsive robot and no operator drives it: after 90 s the company retries remotely (backs it out)
    var r = inc.robot, c = inc.company || {};
    if (!inc.flow || inc.fallback || inc.manualT || r.opCtl || robots.indexOf(r) < 0 || inc.stage === 'resolved' || inc.stage === 'verified') return;
    if (!(c.result === 'no fault found remotely' || c.result === 'remote reset failed') || simT - c.diag < GK_CFG.crewFallback) return;
    inc.fallback = true; if (r.fault === 'stuck') r.fault = null;
    if (r.real) { incLog(inc, 'recovery', r.coName + ' reset ' + r.label + ' remotely after ' + GK_CFG.crewFallback + ' s without operator action.'); realReattach(r, 'REMOTE RESET BY COMPANY'); return; }
    incLog(inc, 'recovery', r.coName + ' retried remotely after ' + GK_CFG.crewFallback + ' s without operator action: backing the robot out.');
    operatorTakeover(r, 'company');
  });
}

/* ---------- manual control (remote driving, local safety always on) ---------- */
function opDrive(r, dt) {
  if (r.real) return realOpDrive(r, dt);
  if (!r.conn || r.tipped || r.fault === 'motor' || r.crew) { opRelease(r, 'Control link lost or the robot can no longer move. Manual control ended; the robot holds still.'); return true; }
  r.state = 'manual'; r.ov = ['MANUAL CONTROL: CITY OPERATOR', 'purple'];
  var kx = (keys.d || keys.arrowright ? 1 : 0) - (keys.a || keys.arrowleft ? 1 : 0), ky = (keys.s || keys.arrowdown ? 1 : 0) - (keys.w || keys.arrowup ? 1 : 0);
  if (!kx && !ky) return true;
  var n = Math.hypot(kx, ky), ux = kx / n, uy = ky / n, sp = 45 * dt, nx = r.x + ux * sp, ny = r.y + uy * sp;
  var stop = function (t) { r.ov = [t, 'amber']; OPS.safety = { t: simT, txt: t }; return true; };
  if (!robotOK(nx, ny) || inTmpObst(nx, ny)) return stop('MANUAL: BLOCKED, NOT A SIDEWALK / OBSTACLE');
  var c = crossAt(nx, ny); if (c && !crossAt(r.x, r.y) && !walkSig(c)) return stop('MANUAL: RED SIGNAL, HOLDING');
  var person = peds.concat(npcs).some(function (p) { var dx = p.x - r.x, dy = p.y - r.y, d = Math.hypot(dx, dy); return d < r.r + p.r + 24 && (dx * ux + dy * uy) > 0; });
  if (person) return stop('MANUAL: PERSON AHEAD, HOLDING');
  if (blockerAt(r, nx, ny)) return stop('MANUAL: SOMETHING IN THE WAY');
  r.x = nx; r.y = ny; r.h = Math.atan2(uy, ux); return true;
}
function opTake(r) {
  var c = opCanManual(r); if (!c.ok) return c;
  if (OPS.ctl && OPS.ctl !== r) opReturn(OPS.ctl);
  OPS.ctl = r; r.opCtl = true; r.curIns = null; OPS.ctlT = simT; OPS.ctlFrom = { x: r.x, y: r.y };
  if (LW.coord.localReplan) LW.coord.localReplan(r.id, r.route.slice(r.ri), 'manual control');
  var inc = LW.incidents.filter(function (i) { return i.flow && i.robot === r && i.stage !== 'verified'; })[0]; if (inc) { inc.manualT = simT; incLog(inc, 'recovery', 'Operator took manual control of ' + r.label + '.'); }
  GRID.emit('OPERATOR', 'City operator took manual control of ' + r.label + '. Collision avoidance, pedestrian safety and signals stay active.', r.id, { robot: r.label, co: r.coName, kind: 'alert', status: 'manual control' });
  keys = {}; return { ok: true, why: 'You are driving ' + r.name + ' (WASD / arrows). Safety stops stay on. Press Return to Autonomous when it is clear.' };
}
function opRelease(r, why) { r.opCtl = false; if (OPS.ctl === r) OPS.ctl = null; r.speed = r.base || 80; OPS.msg = why; }
function opReturn(r) {
  if (!r || !r.opCtl) return { ok: false, why: 'Not under manual control.' };
  var moved = OPS.ctlFrom ? Math.hypot(r.x - OPS.ctlFrom.x, r.y - OPS.ctlFrom.y) : 0;
  opRelease(r, null);
  if (r.fault === 'stuck' && moved >= 30) { r.fault = null; r.stuck = false; }   // moved clear: it re-localizes and its navigation recovers
  r.stillT = 0; r.headOnT = 0; r.turnN = 0; r.blk = 0; r.stuck = false;
  if (!replanFromHere(r, 'AUTONOMOUS AGAIN: NEW GRID ROUTE')) resumePath(r);
  if (LW.coord.restore) LW.coord.restore(r.id);
  var inc = LW.incidents.filter(function (i) { return i.flow && i.robot === r && i.stage !== 'verified'; })[0];
  if (inc) incLog(inc, null, 'Operator returned ' + r.label + ' to autonomous mode after moving it ' + Math.round(moved / 30) + ' m.' + (r.fault === 'stuck' ? ' Navigation fault persists.' : ''));
  GRID.emit('OPERATOR', r.label + ' returned to autonomous mode' + (r.fault ? ' (fault persists)' : '') + '; it resumes on an updated Grid route.', r.id, { robot: r.label, co: r.coName, kind: 'resolved', status: 'autonomous' });
  return { ok: true, why: r.fault === 'stuck' ? 'Back in autonomous mode, but the navigation fault persists (move it at least 1 m clear first).' : 'Back in autonomous mode on an updated Grid route.' };
}

/* ---------- operator actions ---------- */
function opIncFor(r) { return LW.incidents.filter(function (i) { return i.flow && i.robot === r && i.stage !== 'verified'; })[0] || null; }
function opRequestObs(x, y, inc) {   // ask robots near a spot to report what their own sensors see there right now
  var near = robots.filter(function (q) { return q.fleet && q.conn && !q.tipped && !(q.delay > 0) && Math.hypot(q.x - x, q.y - y) < SENSE_R; });
  near.forEach(function (q) { var sn = sense(q); q.lastSense = sn; var ob = obstaclesAhead(q, sn); var e = curEdge(q); gkSense(q, sn, ob, e ? [{ e: e, n: sn.people.filter(function (h) { return Math.hypot(h.x - q.x, h.y - q.y) < 170; }).length }] : []); if (inc && inc.robot !== q) incEvidence(inc, q.label, 'requested scan: ' + (sn.obst.some(function (o) { return o.tmp; }) ? 'obstacle in view' : 'no obstacle in view') + ', ' + sn.people.length + ' people (count)', 0.1); });
  var all = robots.filter(function (q) { return q.fleet && q.conn && !(q.delay > 0); }).sort(function (a, b) { return Math.hypot(a.x - x, a.y - y) - Math.hypot(b.x - x, b.y - y); });
  var txt = near.length ? near.length + ' robot(s) in sensor range reported: ' + near.map(function (q) { return q.name; }).join(', ') + '.' : 'No registered robot is within sensor range' + (all[0] ? ' (nearest ' + Math.round(Math.hypot(all[0].x - x, all[0].y - y) / 30) + ' m away)' : '') + '. The area stays unknown.';
  if (inc) incLog(inc, null, 'Operator requested fresh observations: ' + txt);
  GRID.emit('OPERATOR', 'Operator requested fresh observations near ' + Math.round(x / 30) + ' m: ' + txt, null, { kind: 'observe', status: near.length ? near.length + ' report(s)' : 'no robot in range' });
  return { ok: near.length > 0, why: txt };
}
function opDispatch(r, inc) {
  if (!r || robots.indexOf(r) < 0) return { ok: false, why: 'The robot is no longer on the street.' };
  if (r.crew || r.marshal) return { ok: false, why: 'Recovery personnel are already assigned.' };
  if (r.opCtl) return { ok: false, why: 'Return it to autonomous mode first.' };
  inc = inc || opIncFor(r) || openFlow(r, r.tipped ? 'interference' : 'stranded', r.label + ' needs human recovery', r.tipped ? 'external force (suspected)' : r.fault === 'motor' ? 'drive motor fault' : !r.conn ? 'lost connection' : 'cannot proceed');
  if (!inc.grid) { inc.grid = true; inc.gridT = simT; }
  if (!inc.company.notified) inc.company = { notified: simT, ack: simT, diag: simT, result: 'operator dispatch' };
  incLog(inc, 'recovery_req', 'Operator dispatched recovery personnel to ' + r.label + ' (last reported ' + ago(GK.rob[r.id] && GK.rob[r.id].t) + ').');
  GRID.emit('DISPATCH', 'Operator dispatched recovery personnel to ' + r.label + '. Physical conditions stay unknown until a robot or the crew reports.', r.id, { robot: r.label, co: r.coName, kind: 'alert', status: 'recovery dispatched' });
  inc.needPeople = false; sendCrew(inc);
  return { ok: true, why: 'Recovery personnel dispatched. Track them on the map.' };
}
function opNotify(inc) {
  if (!inc) return { ok: false, why: 'No incident.' };
  if (!inc.company.notified || inc.company.notified > simT) { inc.company = { notified: simT, ack: null, diag: null }; incLog(inc, 'company', inc.coName + ' notified by the operator.'); GRID.emit('NOTIFY', 'Operator notified ' + inc.coName + ' about ' + inc.rname + '.', inc.rid, { robot: inc.rname, co: inc.coName, kind: 'alert', status: 'company notified' }); return { ok: true, why: inc.coName + ' notified.' }; }
  inc.escalated = simT; incLog(inc, null, 'Operator escalated to ' + inc.coName + '\'s duty manager' + (inc.company.ack ? '' : ' (no acknowledgement yet)') + '.');
  GRID.emit('ESCALATE', 'Operator escalated incident #' + inc.id + ' (' + inc.rname + ') to ' + inc.coName + '\'s duty manager.', inc.rid, { robot: inc.rname, co: inc.coName, kind: 'alert', status: 'escalated' });
  return { ok: true, why: 'Escalated to ' + inc.coName + '.' };
}
function opVerify(inc) {
  if (!inc) return { ok: false, why: 'No incident.' };
  if (inc.stage !== 'resolved' && inc.status !== 'resolved') return { ok: false, why: 'Not resolved yet: nothing reported as fixed.' };
  if (inc.awaitClear && inc.awaitClear.length) return { ok: false, why: 'Not enough evidence: no robot has reported the area clear since recovery. Request observations.' };
  var by = inc.clearBy || (inc.outcome && inc.outcome.mechOK ? inc.rname + ' (back in service, reporting)' : 'recovery crew report');
  if (inc.flow) incLog(inc, 'verified', 'Operator verified the resolution based on: ' + by + '.'); else inc.status = 'verified';
  inc.status = 'verified'; inc.stage = inc.flow ? 'verified' : inc.stage;
  return { ok: true, why: 'Verified on reported evidence (' + by + ').' };
}
function opFlag(inc) { inc.flagged = !inc.flagged; incLog(inc, null, inc.flagged ? 'Operator flagged the reports as conflicting / suspicious for review.' : 'Operator cleared the flag.'); return { ok: true, why: inc.flagged ? 'Flagged for review.' : 'Flag cleared.' }; }
function opIncAct(id, a) {
  var inc = incById(id); if (!inc) return;
  var r = inc.robot, res;
  if (a === 'sel') { if (robots.indexOf(r) >= 0) { selectRobot(r); OPS.popInc = inc.id; cam.follow = false; cam.tx = GK.rob[r.id] ? GK.rob[r.id].x : inc.x; cam.ty = GK.rob[r.id] ? GK.rob[r.id].y : inc.y; } else { cam.follow = false; cam.tx = inc.x; cam.ty = inc.y; } if (inc.alert) inc.alert.ack = true; res = { ok: true, why: 'Showing ' + inc.rname + ' at its last reported position.' }; }
  else if (a === 'obs') res = opRequestObs(inc.x, inc.y, inc);
  else if (a === 'crew') res = opDispatch(r, inc);
  else if (a === 'notify') res = opNotify(inc);
  else if (a === 'flag') res = opFlag(inc);
  else if (a === 'verify') res = opVerify(inc);
  OPS.msg = res && res.why; OPS.key = ''; opRefresh();
}
function opAct(a) {   // buttons in the robot popup
  var r = LW.sel; if (!r) return; var res;
  if (a === 'op-manual') res = opTake(r);
  else if (a === 'op-auto') res = opReturn(r);
  else if (a === 'op-obs') { var e = GK.rob[r.id]; res = opRequestObs(e ? e.x : r.x, e ? e.y : r.y, opIncFor(r)); if (r.conn) gkBeat(r, 1); }
  else if (a === 'op-crew') res = opDispatch(r);
  else if (a === 'op-notify') { var inc = opIncFor(r); res = inc ? opNotify(inc) : { ok: false, why: 'No open incident for this robot.' }; }
  LW.reply = res ? { v: res.ok ? 'ok' : 'info', h: res.ok ? 'Done' : 'Not available', t: res.why } : null;
  renderInspPanel(); OPS.key = '';
}

/* ---------- the operator map: City Grid knowledge only ---------- */
function opRobotAt(x, y) {
  var best = null, bd = 40 * Math.max(1, .55 / cam.z);
  Object.keys(GK.rob).forEach(function (id) { var e = GK.rob[id]; if (e.docked || e.maint) return; var d = Math.hypot(e.x - x, e.y - y); if (d < bd) { bd = d; best = e; } });
  return best;
}
function opClick(x, y) {
  var e = opRobotAt(x, y);
  if (e) { var r = robotById(+e.id) || robotById(e.id); if (r) { selectRobot(r); return; } toast(e.label + ': no longer on the street (last report ' + ago(e.t) + ').'); return; }
  var inc = liveIncidents().filter(function (i) { return opIncVisible(i) && Math.hypot(i.x - x, i.y - y) < 60; })[0];
  if (inc) { opIncAct(inc.id, 'sel'); return; }
  toast('Operator view: you only see what robots report. Click a robot or an incident. Grey dashed = not recently observed.');
}
function opIncKnown(i) { return !i.merged && (i.flow ? i.grid : !!i.alert); }   // the Grid has a record of it
function opIncActive(i) { return opIncKnown(i) && (i.flow ? i.stage !== 'resolved' && i.stage !== 'verified' : i.status === 'open'); }
function opIncVisible(i) { return opIncActive(i); }   // map markers and the outstanding list: active incidents only (resolved ones live in the history)
function edgePts(e) { return [lanePt(LW.G, e, e.a, 1), lanePt(LW.G, e, e.b, 1)]; }
function drawOperatorView() {
  var G = LW.G;
  drawCity(true);
  lvl.obst.forEach(function (o) { if (!o.tmp) { ctx.fillStyle = '#e3e5e8'; ctx.fillRect(o.x, o.y, o.w, o.h); } });   // permanent stalls: map context
  var kz = Math.max(1, .55 / cam.z);
  Object.keys(G.edges).forEach(function (id) {   // what robots have reported about every sidewalk segment
    var e = G.edges[id]; if (e.cross) return;
    var k = gkSeg(id), p = edgePts(e);
    ctx.lineCap = 'round'; ctx.lineWidth = 9 * kz;
    if (k.st === 'blocked') { ctx.strokeStyle = SEGC.blocked; ctx.globalAlpha = .9; ctx.setLineDash([]); }
    else if (k.fresh === 'unknown') { ctx.strokeStyle = '#9aa0a6'; ctx.globalAlpha = .75; ctx.setLineDash([12 * kz, 10 * kz]); }
    else { var col = k.n == null ? SEGC.free : k.n >= 7 ? SEGC.congested : k.n >= 4 ? SEGC.busy : SEGC.free; if (k.st === 'congested') col = SEGC.congested; ctx.strokeStyle = col; ctx.globalAlpha = k.fresh === 'outdated' ? .35 : .85; ctx.setLineDash([]); }
    ctx.beginPath(); ctx.moveTo(p[0].x, p[0].y); ctx.lineTo(p[1].x, p[1].y); ctx.stroke();
    if (k.conflict) { ctx.strokeStyle = '#7c3aed'; ctx.lineWidth = 3; ctx.setLineDash([4, 5]); ctx.globalAlpha = 1; ctx.beginPath(); ctx.moveTo(p[0].x, p[0].y - 9); ctx.lineTo(p[1].x, p[1].y - 9); ctx.stroke(); tag((p[0].x + p[1].x) / 2, p[0].y - 18, '⚠ CONFLICTING REPORTS', '#7c3aed'); }
    ctx.globalAlpha = 1; ctx.setLineDash([]); ctx.lineCap = 'butt';
    if (k.st === 'blocked') tag((p[0].x + p[1].x) / 2, (p[0].y + p[1].y) / 2 - 14, '⛔ BLOCKED', SEGC.blocked);
    else if (k.st === 'congested' && k.fresh !== 'unknown') tag((p[0].x + p[1].x) / 2, (p[0].y + p[1].y) / 2 - 14, '👥 ' + (k.n != null ? k.n : '?') + ' PEOPLE (COUNT) · ' + Math.round(k.age) + ' s', SEGC.congested);
  });
  GK.obst.forEach(function (o) {   // obstacles exactly as robots reported them
    if (o.cleared && simT - o.cleared > 20) return;
    var n = Object.keys(o.by).length, a = gkAge(o.t);
    ctx.globalAlpha = o.cleared ? .25 : a > GK_CFG.fresh ? .45 : .9; ctx.fillStyle = '#f97316'; ctx.fillRect(o.x, o.y, o.w, o.h); ctx.globalAlpha = 1;
    tag(o.x + o.w / 2, o.y - 10, o.cleared ? 'REPORTED CLEARED by ' + o.clearBy : 'OBSTACLE · ' + (n >= 2 ? 'confirmed by ' + n + ' robots' : 'reported by 1 robot') + ' · ' + ago(o.t), o.cleared ? '#5f6368' : '#c2410c');
  });
  liveIncidents().filter(opIncVisible).forEach(function (i) {   // incidents the Grid has a record of
    var pr = .5 + .5 * Math.sin(simT * 4), res = i.status === 'resolved' || i.stage === 'resolved';
    ctx.strokeStyle = res ? 'rgba(22,163,74,.8)' : 'rgba(220,38,38,' + (.5 + pr * .45) + ')'; ctx.lineWidth = 4 * kz; ctx.beginPath(); ctx.arc(i.x, i.y, (34 + pr * 8) * kz, 0, 7); ctx.stroke();
    tag(i.x, i.y + 52 * kz, (INC_KIND[i.kind] ? INC_KIND[i.kind].icon + ' ' : '') + '#' + i.id + ' ' + stageLabel(i).toUpperCase() + (i.crewSt ? ' · CREW ' + i.crewSt.toUpperCase() : ''), res ? '#15803d' : '#b91c1c');
  });
  Object.keys(GK.rob).forEach(function (id) {   // robots at their LAST REPORTED position
    var e = GK.rob[id], L = gkLink(e); if (L === 'docked' || L === 'maintenance') return;
    var r = robotById(e.id), sel = LW.sel && LW.sel.id === e.id;
    if (!r && L === 'disconnected' && gkAge(e.t) > 120) return;   // long gone: no longer shown
    if (L === 'connected' && e.path && e.path.length) { ctx.strokeStyle = e.col; ctx.globalAlpha = .5; ctx.lineWidth = 5; ctx.lineCap = 'round'; ctx.beginPath(); ctx.moveTo(e.x, e.y); e.path.forEach(function (p) { ctx.lineTo(p[0], p[1]); }); ctx.stroke(); ctx.globalAlpha = 1; ctx.lineCap = 'butt';
      var dp = e.path[e.path.length - 1]; ctx.fillStyle = e.col; ctx.beginPath(); ctx.arc(dp[0], dp[1], 6, 0, 7); ctx.fill(); }
    if (L === 'connected' && e.reroute && simT < e.reroute.t) { ctx.strokeStyle = '#7c3aed'; ctx.lineWidth = 4 * kz; ctx.setLineDash([8 * kz, 7 * kz]); ctx.beginPath(); ctx.moveTo(e.x, e.y); e.reroute.pts.forEach(function (p) { ctx.lineTo(p[0], p[1]); }); ctx.stroke(); ctx.setLineDash([]); }
    var lost = L === 'disconnected';
    ctx.fillStyle = lost ? '#bdc1c6' : e.col; ctx.beginPath(); ctx.arc(e.x, e.y, 14 * kz, 0, 7); ctx.fill();
    ctx.lineWidth = 4 * kz; ctx.strokeStyle = lost ? '#5f6368' : e.opCtl ? '#7c3aed' : e.fault ? '#dc2626' : /WAIT|YIELD|HOLD/.test(e.state) ? '#0d9488' : '#fff'; if (lost) ctx.setLineDash([4, 4]); ctx.beginPath(); ctx.arc(e.x, e.y, 18 * kz, 0, 7); ctx.stroke(); ctx.setLineDash([]);
    if (lost) txt('?', e.x, e.y + 6 * kz, { s: 16 * kz, b: 1, a: 'center', c: '#3c4043' });
    if (sel) { ctx.strokeStyle = '#7c3aed'; ctx.lineWidth = 3 * kz; ctx.setLineDash([6, 4]); ctx.beginPath(); ctx.arc(e.x, e.y, 30 * kz, 0, 7); ctx.stroke(); ctx.setLineDash([]); }
    var lab = e.name + (lost ? ' · NO SIGNAL · LAST SEEN ' + Math.round(gkAge(e.t)) + ' s AGO · CONDITION UNKNOWN' : e.opCtl ? ' · MANUAL' : e.fault ? ' · ' + e.fault.split(' ·')[0].toUpperCase() : /WAIT|YIELD|HOLD/.test(e.state) ? ' · WAITING' : '');
    tag(e.x, e.y - 30 * kz, lab, lost ? '#5f6368' : e.opCtl ? '#7c3aed' : e.fault ? '#b91c1c' : '#202124');
  });
  npcs.forEach(function (K) {   // recovery personnel: their dispatch app reports their position
    if (!K.crew) return; var inc = incById(K.inc);
    ctx.fillStyle = '#7c3aed'; ctx.beginPath(); ctx.arc(K.x, K.y, 10 * kz, 0, 7); ctx.fill(); ctx.strokeStyle = '#fff'; ctx.lineWidth = 3; ctx.stroke();
    tag(K.x, K.y - 22 * kz, '🧰 RECOVERY · ' + (inc && inc.crewSt ? inc.crewSt.toUpperCase() : 'DISPATCHED'), '#7c3aed');
  });
  LW.B.filter(isStore).forEach(function (b) {   // restaurants: docked (available) robots and held orders, from the fleet systems
    var d = dockedAt(b), q = LW.orders.filter(function (o) { return o.status === 'queued' && o.from === b; });
    if (d.length) tag(b.dx, b.dy + b.face * 34, '🤖×' + d.length + ' AVAILABLE', '#0f766e');
    if (q.length) tag(b.dx, b.dy + b.face * 56, '⏸ ' + q.length + ' ORDER(S) HELD' + (q[0].heldWhy ? ': ROUTE CONGESTED' : ''), '#b45309');
  });
  // compact legend (screen space): the map stays the focus
  ctx.setTransform(DPR, 0, 0, DPR, 0, 0);
  var items = [['dot', '#1677ff', 'moving'], ['ring', '#0d9488', 'waiting'], ['ring', '#5f6368', 'stopped / offline'], ['ring', '#dc2626', 'incident'], ['bar', SEGC.congested, 'congested'], ['bar', SEGC.blocked, 'blocked'], ['bar', '#9aa0a6', 'unknown'], ['dash', '#7c3aed', 'AI reroute']];
  var lx = 12, ly = H - 40; ctx.font = '600 12px -apple-system,Segoe UI,sans-serif'; var lw = 16; items.forEach(function (it) { lw += 22 + ctx.measureText(it[2]).width + 12; });
  ctx.fillStyle = 'rgba(255,255,255,.94)'; rr(lx, ly, lw, 28, 8); ctx.fill(); ctx.strokeStyle = '#dadce0'; ctx.lineWidth = 1; ctx.stroke();
  var cx0 = lx + 12; items.forEach(function (it) {
    var yc = ly + 14; ctx.fillStyle = it[1]; ctx.strokeStyle = it[1]; ctx.lineWidth = 3;
    if (it[0] === 'dot') { ctx.beginPath(); ctx.arc(cx0 + 7, yc, 6, 0, 7); ctx.fill(); }
    else if (it[0] === 'ring') { ctx.beginPath(); ctx.arc(cx0 + 7, yc, 6, 0, 7); ctx.stroke(); }
    else if (it[0] === 'bar') { rr(cx0, yc - 3, 16, 6, 3); ctx.fill(); }
    else { ctx.setLineDash([4, 3]); ctx.beginPath(); ctx.moveTo(cx0, yc); ctx.lineTo(cx0 + 16, yc); ctx.stroke(); ctx.setLineDash([]); }
    txt(it[2], cx0 + 22, yc + 4, { s: 12, c: '#3c4043' }); cx0 += 22 + ctx.measureText(it[2]).width + 12;
  });
  if (!protocolOn()) { ctx.fillStyle = 'rgba(217,48,37,.95)'; rr(W / 2 - 260, 14, 520, 30, 8); ctx.fill(); txt('Protocol OFF: robots report nothing to the City Grid. Last reports fade to unknown.', W / 2, 34, { s: 13, b: 1, a: 'center', c: '#fff' }); }
  if (OPS.ctl) { var by = H - 172; ctx.fillStyle = 'rgba(124,58,237,.95)'; rr(W / 2 - 250, by, 500, 34, 9); ctx.fill(); txt('🎮 MANUAL CONTROL · ' + OPS.ctl.name + ' · WASD / arrows · safety stops active', W / 2, by + 22, { s: 13, b: 1, a: 'center', c: '#fff' });
    if (OPS.safety && simT - OPS.safety.t < 1.2) { ctx.fillStyle = 'rgba(255,251,235,.95)'; rr(W / 2 - 200, by - 30, 400, 24, 7); ctx.fill(); txt(OPS.safety.txt, W / 2, by - 13, { s: 12.5, b: 1, a: 'center', c: '#b45309' }); } }
}

/* ---------- dashboard (below the map) ---------- */
function opPanelHTML() {
  return '<div class="lp op"><div class="opgrid">' +
    '<section><div class="sblab">🚨 Active incidents</div><div id="opInc"></div><details class="oph"><summary>📜 Incident history (resolved)</summary><div id="opHist"></div></details></section>' +
    '<section><div class="sblab">🛰 What the Grid knows</div><div id="opNet" class="small"></div>' +
    '<div class="sblab" style="margin-top:8px">📦 Orders & dispatch</div><div id="opOrd" class="small"></div><div class="reply info" id="opMsg" style="display:none"></div></section></div></div>';
}
function opIncKey(L) { return L.map(function (i) { return i.id + i.stage + i.status + (i.crewSt || '') + (i.company.ack ? 'a' : '') + (i.company.notified ? 'n' : '') + i.evidence.length + (i.flagged ? 'f' : '') + (i.awaitClear && i.awaitClear.length ? 'w' : '') + (i.needPeople ? 'p' : ''); }).join('|'); }
function opIncCard(i) {
  var r = i.robot, nObs = {}; i.evidence.forEach(function (e) { if (e.src !== i.rname) nObs[e.src] = 1; });
  var rec = i.crewSt ? 'Personnel: <b>' + i.crewSt + '</b>' + (i.crewSt === 'Traveling' && i.crewLeft != null ? ' · ' + i.crewLeft + ' m to go' : '') + (i.crewSt === 'Arrived' || i.crewSt === 'Recovering robot' ? ' · <span data-rep="' + i.id + '"></span>' : '') + (i.crewSt === 'Cannot reach the robot' ? ' · <b class="warn">not completed: retrying</b>' : '') : INC_STAGES.indexOf(i.stage) >= INC_STAGES.indexOf('recovery_req') ? 'Requested' : i.needPeople ? '<b class="warn">Needed: dispatch personnel</b>' : 'Not requested';
  var res = i.stage === 'resolved' || i.status === 'resolved';
  return '<div class="opinc' + (res ? ' res' : '') + '"><div class="oih">' + (INC_KIND[i.kind] ? INC_KIND[i.kind].icon + ' ' + INC_KIND[i.kind].name : i.text) + ' <span class="ichip s-' + (i.flow ? i.stage : 'suspected') + '">' + stageLabel(i) + '</span>' + (i.flagged ? ' <span class="ichip s-suspected">⚑ flagged</span>' : '') + '</div>' +
    '<div class="oir"><span>Robot</span>' + i.rname + ' · ' + i.coName + '</div>' +
    '<div class="oir"><span>Last reported</span>' + i.where + ', ' + Math.round(i.x / 30) + ' m E · detected <b data-age="' + i.t0 + '"></b></div>' +
    '<div class="oir"><span>Evidence</span>' + (i.flow ? i.evidence.length + ' report(s) · ' + Object.keys(nObs).length + ' independent robot observation(s)' + (i.conf ? ' · confidence ' + Math.round(i.conf * 100) + '%' : '') : 'robot status report') + '</div>' +
    '<div class="oir"><span>Company</span>' + (i.company && i.company.ack ? 'acknowledged' : i.company && i.company.notified ? '<b class="warn">notified, not acknowledged</b>' : 'not notified') + (i.company && i.company.result ? ' · ' + i.company.result : '') + '</div>' +
    '<div class="oir"><span>Recovery</span>' + rec + '</div>' +
    (i.outcome ? '<div class="oir"><span>Outcome</span>' + (i.outcome.over ? 'food ' + (i.outcome.foodOK ? 'OK' : '<b class="bad">damaged</b>') + ' · ' : '') + 'robot ' + (i.outcome.mechOK ? 'restored' : 'out of service') + (i.replacement ? ' · replacement order #' + i.replacement : '') + '</div>' : '') +
    (i.awaitClear && i.awaitClear.length ? '<div class="oir"><span>Segment</span><b class="warn">kept blocked until a robot reports it clear</b></div>' : '') +
    '<div class="oib"><button class="tbtn2" data-op="sel" data-inc="' + i.id + '">🔍 Show</button><button class="tbtn2" data-op="obs" data-inc="' + i.id + '">📡 Request observations</button>' +
    '<button class="tbtn2" data-op="crew" data-inc="' + i.id + '"' + (r.crew || robots.indexOf(r) < 0 || res ? ' disabled' : '') + '>🧰 Dispatch recovery</button><button class="tbtn2" data-op="notify" data-inc="' + i.id + '">📣 ' + (i.company && i.company.notified ? 'Escalate' : 'Notify company') + '</button>' +
    '<button class="tbtn2" data-op="flag" data-inc="' + i.id + '">⚑ Flag</button></div></div>';
}
function opRefresh() {
  if (!opView() || !LW) return;
  var box = $('opInc'); if (!box) return;
  var L = liveIncidents().filter(opIncVisible).sort(function (a, b) { return b.t0 - a.t0; }).slice(0, 8), key = opIncKey(L);
  if (key !== OPS.key) { OPS.key = key; box.innerHTML = L.length ? L.map(opIncCard).join('') : '<div class="small">' + (protocolOn() ? 'No active incidents. Robots report nothing abnormal.' : 'Protocol OFF: the City Grid receives no reports, so it cannot detect incidents.') + '</div>'; }
  var H = liveIncidents().filter(function (i) { return opIncKnown(i) && !opIncActive(i); }).sort(function (a, b) { return (b.resT || b.t0) - (a.resT || a.t0); }).slice(0, 12);
  setHTML($('opHist'), H.length ? H.map(function (i) { var acts = (i.log || []).filter(function (l) { return /Operator|crew|Recovery personnel|restored|Replacement/.test(l.txt); }).slice(-3).map(function (l) { return l.txt; }).join(' · ');
    return '<div class="ohi">' + (INC_KIND[i.kind] ? INC_KIND[i.kind].icon + ' ' : '') + '#' + i.id + ' ' + (INC_KIND[i.kind] ? INC_KIND[i.kind].name : i.text) + ' · ' + i.rname + ' · <b>' + stageLabel(i) + '</b>' + (i.resT ? ' at ' + fmt(i.resT) : '') + (acts ? '<div class="small">' + acts + '</div>' : '') + '</div>'; }).join('') : '<div class="small">No resolved incidents yet.</div>');
  box.querySelectorAll ? box.querySelectorAll('[data-age]').forEach(function (s) { s.textContent = ago(+s.dataset.age); }) : 0;
  if (box.querySelectorAll) box.querySelectorAll('[data-rep]').forEach(function (s) { var pg = crewProgress(incById(+s.dataset.rep)), t = pg != null ? 'repair ' + Math.round(100 * pg) + ' %' : ''; if (s.textContent !== t) s.textContent = t; });   // text only, never rebuilds the buttons
  var ids = Object.keys(GK.rob), c = { connected: 0, disconnected: 0, docked: 0, maintenance: 0 }; ids.forEach(function (id) { var e = GK.rob[id]; if (!robotById(e.id) && gkLink(e) === 'disconnected') return; c[gkLink(e)]++; });
  var segs = Object.keys(LW.G.edges).filter(function (id) { return !LW.G.edges[id].cross; }), f = { recent: 0, outdated: 0, unknown: 0 }; segs.forEach(function (id) { f[gkSeg(id).fresh]++; });
  var conflicts = segs.filter(function (id) { return gkSeg(id).conflict; }).length;
  setHTML($('opNet'), '<div>Robots: <b>' + c.connected + '</b> reporting · <b>' + c.disconnected + '</b> disconnected (last known only) · <b>' + c.docked + '</b> available at restaurants · <b>' + c.maintenance + '</b> under maintenance' + (OPS.ctl ? ' · 🎮 driving ' + OPS.ctl.name : '') + '</div>' +
    '<div>Sidewalk segments: <b>' + f.recent + '</b> recently observed · <b>' + f.outdated + '</b> outdated · <b>' + f.unknown + '</b> unknown' + (conflicts ? ' · <b class="bad">' + conflicts + ' with conflicting reports</b>' : '') + '</div>' +
    '<div>Reported obstacles: ' + GK.obst.filter(function (o) { return !o.cleared; }).length + ' active · ' + GK.obst.filter(function (o) { return o.cleared; }).length + ' reported cleared</div>');
  var Q = LW.orders.filter(function (o) { return o.status === 'queued'; }), act = LW.orders.filter(function (o) { return o.status === 'assigned' || o.status === 'delivering'; });
  setHTML($('opOrd'), '<div>' + act.length + ' in progress · ' + Q.length + ' queued · ' + LW.stats.delivered + ' delivered · ' + (LW.stats.held || 0) + ' held for crowds (' + (LW.stats.resumed || 0) + ' resumed)</div>' +
    Q.slice(0, 4).map(function (o) { return '<div>⏸ #' + o.id + ' ' + o.from.name + ' → ' + o.to.name + ': ' + (o.heldWhy ? 'held, route passes ' + o.heldWhy : o.wait || 'queued') + '</div>'; }).join('') +
    LW.orders.filter(function (o) { return o.replaces; }).slice(-2).map(function (o) { return '<div>🔁 Replacement #' + o.id + ' for #' + o.replaces + ' · ' + o.status + '</div>'; }).join(''));
  var m = $('opMsg'); if (m) { var t = OPS.msg || ''; if (m.textContent !== t) m.textContent = t; m.style.display = t ? 'block' : 'none'; }
}

/* ---------- robot popup (operator version): reported data vs Grid inference ---------- */
function opPopupBody() {
  return '<div id="inspInfo"></div><div class="acts opacts">' +
    '<button class="ib" data-a="op-manual">🎮 Take Manual Control</button><button class="ib" data-a="op-auto">↩ Return to Autonomous Mode</button>' +
    '<button class="ib" data-a="op-obs">📡 Request fresh observation</button><button class="ib red" data-a="op-crew">🧰 Dispatch Recovery Personnel</button>' +
    '<button class="ib" data-a="op-notify">📣 Notify / escalate company</button><div class="small" id="opWhy"></div></div>' +
    (LW.reply ? '<div class="reply ' + LW.reply.v + '"><div class="verdict">' + LW.reply.h + '</div>' + LW.reply.t + '</div>' : '');
}
function opPopupInfo(r) {
  var e = GK.rob[r.id], info = $('inspInfo'); if (!info) return;
  if (!e) { setHTML(info, '<div class="ih"><b>' + r.label + '</b></div><div class="small">The Grid has no report from this robot yet.</div>'); return; }
  var L = gkLink(e), lost = L === 'disconnected', cr = LW.coord.robot(r.id), ins = cr && cr.ins;
  var rt = (e.route || []).slice(0, 4).map(function (id) { return LW.coord.edgeLabel(id); }).filter(function (v, i, a) { return a.indexOf(v) === i; }).join(' → ') || '—';
  var where = e.edge ? LW.coord.edgeLabel(e.edge) : Math.round(e.x / 30) + ' m E';
  var inf = lost ? '<b class="bad">No reports for ' + Math.round(gkAge(e.t)) + ' s.</b> Shown at its last known position. Its current condition is unknown.' : opAbnormal(r) ? '<b class="warn">Abnormal: ' + opAbnormal(r) + '.</b>' : legitWhy(r) ? 'Legitimate wait: ' + legitWhy(r) + '.' : 'Nothing abnormal in its reports.';
  setHTML(info,
    '<div class="ih"><span class="dot" style="background:' + e.col + '"></span><b>' + e.label + '</b> <span class="stchip">' + (lost ? 'Disconnected' : e.life) + '</span></div>' +
    '<div class="sec">📡 Reported by the robot <span class="small">(last report ' + ago(e.t) + ')</span></div>' +
    '<div class="irow"><span>Last position</span>' + where + '</div>' +
    (e.origin ? '<div class="irow"><span>From</span>' + e.origin + ' <b>(' + e.code + ')</b></div>' : '') +
    '<div class="irow"><span>Destination</span>' + (e.dest || '—') + (e.order ? ' · order #' + e.order : '') + ' · ' + (e.cargo || '') + '</div>' +
    '<div class="irow"><span>Condition</span>' + (lost ? '<b class="bad">Unknown since the link was lost</b> (last: ' + (e.fault || 'no fault') + ')' : e.fault ? '<b class="bad">' + e.fault + '</b>' : '<span class="good">No fault reported</span>') + '</div>' +
    '<div class="irow"><span>Movement</span>' + (lost ? 'unknown' : e.state + (e.stillT > 2 ? ' · stopped ' + Math.round(e.stillT) + ' s' : '')) + '</div>' +
    '<div class="irow"><span>Planned route</span>' + rt + '</div>' +
    '<div class="irow"><span>Connection</span>' + (lost ? '<b class="bad">Disconnected</b>' : 'Connected') + ' · last communication ' + ago(e.t) + '</div>' +
    '<div class="irow"><span>Sensor reports</span><div>' + (e.obs.length ? e.obs.map(function (o) { return o.txt + ' <span class="small">(' + ago(o.t) + ')</span>'; }).join('<br>') : '—') + '</div></div>' +
    '<div class="sec">🧠 Grid records & inference</div>' +
    '<div class="irow"><span>Last instruction</span>' + (!ins ? 'None' : ({ hold: 'Wait (' + (ins.holdLabel || 'safe spot') + ')', reroute: 'Reroute', go: 'Go ahead' }[ins.cmd] || ins.cmd) + ' <span class="small">· ' + ins.why + '</span>') + '</div>' +
    '<div class="irow"><span>Following it?</span>' + (!ins || ins.cmd === 'go' ? '—' : cr.compliant === false ? '<b class="bad">✗ Position does not match the instruction</b>' : ins.followed ? '<b class="good">✓ Following</b>' : ins.acked ? 'Confirmed, carrying out…' : 'Not confirmed yet') + '</div>' +
    '<div class="irow"><span>Inference</span><div>' + inf + '</div></div>' +
    '<div class="irow"><span>Incident history</span><div>' + incHistTxt(r) + '</div></div>' +
    '<div class="irow"><span>Company</span><div>' + coRespTxt(r) + '</div></div>');
  var mc = opCanManual(r), can = function (a, on) { var b = document.querySelector ? document.querySelector('#inspBody [data-a="' + a + '"]') : null; if (b) b.disabled = !on; };
  can('op-manual', mc.ok); can('op-auto', !!r.opCtl); can('op-crew', !r.crew && !r.opCtl); can('op-notify', !!opIncFor(r)); can('op-obs', true);
  var w = $('opWhy'); if (w) { var t = r.opCtl ? 'You are driving this robot. Safety stops stay active.' : mc.why; if (w.textContent !== t) w.textContent = t; }
}
