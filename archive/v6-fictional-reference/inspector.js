/* Shanghai Trust Protocol v6 — City Robot / Protocol Inspector.
 * Selection + inspection panel + sensor view + inspector actions + missions.
 * The inspector never drives robots: reports trigger reviews/operators; robots'
 * own obstacle detection and pedestrian safety always take precedence.
 */
var REACH = 180;   // px (~6 m): actions need the inspector on site
var FINDINGS = [
  ['deadlock', 'Deadlock: robots can\'t see each other\'s plans'],
  ['ignored', 'Ignoring a City Grid instruction'],
  ['mismatch', 'Sensors see an obstacle the Grid doesn\'t know about'],
  ['blocking', 'Blocking a curb ramp or crossing'],
  ['offline', 'Disconnected: not sharing its status'],
  ['stuck', 'Stopped although its path is clear'],
  ['stranded', 'Stranded: stopped where it obstructs the path'],
  ['interference', 'Overturned or displaced: suspected physical interference'],
  ['ok', 'Operating correctly / following the Grid']];
var STATE_TXT = { moving: 'Moving', waiting: 'Waiting', yielding: 'Yielding', rerouting: 'Rerouting', stopped: 'Stopped', disconnected: 'Disconnected', delivered: 'Delivered', stuck: 'Stuck' };

/* ---------- what is actually true about a robot (used to judge reports) ---------- */
function mismatch(r) {
  var out = {}, P = protocolOn(), sn = r.lastSense || sense(r);
  if (!r.conn) out.silent = 'Not sharing status for ' + Math.round(simT - (r.discT || simT)) + ' s. The Grid only has its last known position.';
  if (r.conn) {
    var ob = obstaclesAhead(r, sn);
    var unknown = ob.hit.filter(function (e) { return !P || LW.coord.status(e) !== 'blocked'; });
    if (unknown.length) out.obst = 'Its sensors see an obstacle on ' + (P ? LW.coord.edgeLabel(unknown[0]) : 'its route') + ' that ' + (P ? 'the Grid has not registered yet.' : 'no one else knows about (protocol OFF).');
    if (P) {
      var cr = LW.coord.robot(r.id), ins = cr && cr.ins;
      if (ins && ins.cmd !== 'go' && (r.rogue || !ins.acked)) out.notUpdated = 'The Grid sent a ' + ins.cmd + ' instruction (' + ins.why + ') but the robot ' + (r.rogue ? 'kept its old plan.' : 'hasn\'t confirmed it yet.');
    }
    var h = heading(r), blocked = false;
    sn.people.concat(sn.robots).forEach(function (o) { var dx = o.x - r.x, dy = o.y - r.y, d = Math.hypot(dx, dy); if (d < 70 && (dx * h.x + dy * h.y) / (d || 1) > 0.3) blocked = true; });
    sn.obst.forEach(function (o) { if (r.x + h.x * 60 > o.x - 25 && r.x + h.x * 60 < o.x + o.w + 25 && r.y + h.y * 60 > o.y - 25 && r.y + h.y * 60 < o.y + o.h + 25) blocked = true; });
    var waitingOK = r.curIns || (r.ov && /CROSSING|RED SIGNAL|YIELD|BACKING/.test(r.ov[0])) || r.status === 'done';
    if (r.stillT > 3 && !blocked && !waitingOK) out.stopped = 'Stopped for ' + Math.round(r.stillT) + ' s although nothing is in front of it.';
  }
  return out;
}
function truth(r) {
  var f = {}, m = mismatch(r), P = protocolOn();
  if (!r.conn) f.offline = 1;
  if (r.fault === 'stuck' || m.stopped) f.stuck = 1;
  if (r.tipped) f.interference = 1;
  else if (r.fault === 'motor' || (strandCause(r) && r.stillT > INC_CFG.strandAfter)) f.stranded = 1;
  if (!P && (r.headOnT > 1 || r.stuck) && (inPassage(r) || Math.abs(r.x - 1200) < 420 && r.y < g.y0)) f.deadlock = 1;
  if (r.rogue && r.lastIns && r.lastIns.cmd !== 'go') f.ignored = 1;
  if (m.obst) f.mismatch = 1;
  if (onRamp(r) && (r.stillT > 2 || !r.conn)) f.blocking = 1;
  if (!Object.keys(f).length) f.ok = 1;
  return f;
}

/* ---------- selection + panel ---------- */
function selectRobot(r) { if (!LW) return; LW.sel = r; LW.selPed = null; LW.reply = null; if (MS && MS.inspected) MS.inspected[r.name] = 1; renderInspPanel(); }
function selectPed(p) { if (!LW) return; LW.selPed = p; LW.sel = null; LW.reply = null; renderInspPanel(); }
function dist(r) { return Math.hypot(r.x - player.x, r.y - player.y); }
function robotWhere(r) { var s0 = r.route && r.route[r.ri], e = s0 && LW.G.edges[s0.e]; if (!e) return 'at ' + Math.round(r.x / 30) + ' m'; return (e.cross ? 'on the zebra across ' + CITY.road[e.zb.road].name : 'on the ' + CITY.walk[e.walk].name) + ', ' + Math.round(r.x / 30) + ' m east'; }
function setHTML(el, h) { if (el && el.innerHTML !== h) el.innerHTML = h; }
/* full render (selection change / after an action): static controls + dynamic info */
function renderInspPanel() {
  var el = $('inspBody'); if (!el || !LW) return;
  var r = LW.sel;
  if (LW.selPed || !r || robots.indexOf(r) < 0) { el.innerHTML = '<div id="inspInfo"></div>'; LW.panelFor = null; refreshInsp(); return; }
  LW.panelFor = r;
  if (opView()) { el.innerHTML = opPopupBody(); refreshInsp(); return; }
  if (mode === 'live') { el.innerHTML = '<div id="inspInfo"></div><label class="sv"><input type="checkbox" id="svTog" ' + (LW.sensorOpen ? 'checked' : '') + '> Show robot sensor view</label>' + (LW.sensorOpen ? '<canvas id="sensorCv" width="300" height="210"></canvas>' : '') + '<div class="small">Free Roam: you are a spectator. Switch to 🛰 Protocol Grid to act as the City Grid operator.</div>'; refreshInsp(); return; }
  el.innerHTML = '<div id="inspInfo"></div>' +
    '<label class="sv"><input type="checkbox" id="svTog" ' + (LW.sensorOpen ? 'checked' : '') + '> Show robot sensor view</label>' +
    (LW.sensorOpen ? '<canvas id="sensorCv" width="300" height="210"></canvas><div class="small">● people (shape only) · ■ robots · ▬ obstacles · <span style="color:#dc2626">red dashes</span> = what the Grid marks blocked · line = planned path</div>' : '') +
    '<div class="acts"><div class="small warn" id="farNote"></div>' +
    '<select id="finding">' + FINDINGS.map(function (f) { return '<option value="' + f[0] + '">' + f[1] + '</option>'; }).join('') + '</select>' +
    '<button class="ib" data-a="report">📝 Submit inspection report</button>' +
    '<button class="ib" data-a="mismatch">🔍 Flag sensor / Grid mismatch</button>' +
    '<button class="ib" data-a="blocked">🚧 Report blocked sidewalk / ramp</button>' +
    '<button class="ib" data-a="review">🔁 Request route review</button>' +
    '<button class="ib red" data-a="escalate">🚨 Escalate to remote operator</button>' +
    '<button class="ib green" data-a="verify">✅ Verify incident resolved</button></div>' +
    (LW.reply ? '<div class="reply ' + LW.reply.v + '"><div class="verdict">' + LW.reply.h + '</div>' + LW.reply.t + '</div>' : '');
  refreshInsp();
}
/* periodic refresh: text, flags, sensor canvas, button enabled state — never rebuilds controls */
function inspPopup() {   // the inspection popup is open exactly while a robot (or person) is selected
  var c = $('inspCard'); if (!c) return;
  var on = !!(LW && isLive() && (LW.selPed || (LW.sel && robots.indexOf(LW.sel) >= 0)));
  if (c._on !== on) { c._on = on; c.classList.toggle('show', on); }
}
function closeInspPopup() { if (LW) { LW.sel = null; LW.selPed = null; LW.reply = null; } renderInspPanel(); inspPopup(); cv.focus({ preventScroll: true }); }
function refreshInsp() {
  inspPopup();
  if (!LW) return; var info = $('inspInfo'); if (!info) { renderInspPanel(); return; }
  var r = LW.sel, P = protocolOn();
  if (LW.selPed) {
    var p = LW.selPed, kind = { wheel: 'wheelchair user', stroller: 'parent with stroller', elder: 'older walker', std: 'commuter', fast: 'jogger' }[p.t] || p.kind;
    setHTML(info, '<div class="ih"><b>Pedestrian</b> · ' + kind + '</div><div class="irow"><span>Status</span>' + (p.stay > simT ? 'standing in a queue' : p.det ? 'detouring' : 'walking') + '</div>' +
      '<div class="irow"><span>City Grid</span>Not tracked. People never appear in the Grid; robots only report anonymous counts of people near them.</div>');
    return;
  }
  if (!r || robots.indexOf(r) < 0) {
    if (LW.panelFor) { LW.sel = null; renderInspPanel(); return; }
    setHTML(info, '<div class="small">Click a robot (or walk up to one and press <kbd>E</kbd>) to inspect it. Click a person to see what the Grid knows about them.</div>'); return;
  }
  if (LW.panelFor !== r) { renderInspPanel(); return; }
  if (opView()) { opPopupInfo(r); return; }
  if (r.real) { setHTML(info, realPopupInfo(r)); if (LW.sensorOpen) LW.sensorOpen = false; return; }   // real map, Live Map view: spectator facts
  var cr = P ? LW.coord.robot(r.id) : null, ins = cr && cr.ins, mm = mismatch(r), d = dist(r), far = d > REACH;
  var sn = r.lastSense || sense(r), st = r.stuck ? 'stuck' : (r.state || 'moving');
  var routeTxt = r.route.slice(r.ri).filter(function (s) { return LW.G.edges[s.e].cross || LW.G.edges[s.e].unit; }).map(function (s) { var e = LW.G.edges[s.e]; return e.cross ? 'crosswalk at ' + Math.round(e.x0 / 30) + ' m' : 'stall passage'; }).filter(function (v, i, a) { return a.indexOf(v) === i; }).join(' → ') || 'same sidewalk, no crossings';
  var insTxt = !P ? '<span class="bad">None. Protocol OFF: no shared instructions.</span>' : !ins ? 'None needed so far.' :
    ({ hold: 'Yield: wait in the ' + ((ins.hold && ins.hold.x < 1200) ? 'west' : 'east') + ' pocket', reroute: 'Reroute', go: 'Go ahead (slot granted)' }[ins.cmd] || ins.cmd) + ' <span class="small">· ' + ins.why + '</span>';
  var follow = !P || !ins || ins.cmd === 'go' ? '—' : r.rogue ? '<b class="bad">✗ Not following</b> (confirmed, then ignored)' : ins.followed ? '<b class="good">✓ Following</b>' : ins.acked ? 'Confirmed, carrying out…' : 'Not confirmed yet';
  var flags = [['obst', '🟥 Sensor sees an obstacle the Grid hasn\'t registered'], ['notUpdated', '🟧 Grid predicted a problem, robot hasn\'t updated'], ['stopped', '🟨 Stopped although its path looks clear'], ['silent', '⬛ Disconnected: no longer sharing status']]
    .filter(function (f) { return mm[f[0]]; }).map(function (f) { return '<div class="flag"><b>' + f[1] + '</b><br>' + mm[f[0]] + '</div>'; }).join('');
  setHTML(info,
    '<div class="ih"><span class="dot" style="background:' + r.col + '"></span><b>' + r.label + '</b> <span class="stchip st-' + st + '">' + (STATE_TXT[st] || st) + '</span></div>' +
    '<div class="irow"><span>Position</span>' + robotWhere(r) + (inPassage(r) ? ' · <b>in the stall passage</b>' : '') + (onRamp(r) ? ' · <b>on a curb ramp</b>' : '') + '</div>' +
    '<div class="irow"><span>Destination</span>' + r.destB.name + ' · ' + r.cargo + '</div>' +
    '<div class="irow"><span>Condition</span><div>' + condTxt(r) + '</div></div>' +
    '<div class="irow"><span>Planned route</span>' + routeTxt + '</div>' +
    '<div class="irow"><span>Onboard sensors</span>' + sn.people.length + ' people · ' + sn.robots.length + ' robots · ' + sn.obst.filter(function (o) { return o.tmp; }).length + ' temporary obstacles in range</div>' +
    '<div class="irow"><span>Last Grid instruction</span>' + insTxt + '</div>' +
    '<div class="irow"><span>Following it?</span>' + follow + '</div>' +
    '<div class="irow"><span>Incident history</span><div>' + incHistTxt(r) + '</div></div>' +
    '<div class="irow"><span>Company response</span><div>' + coRespTxt(r) + '</div></div>' + (flags ? '<div class="flags">' + flags + '</div>' : ''));
  if (mode === 'live') { if (LW.sensorOpen) drawSensor(r); return; }
  var fn = $('farNote'); if (fn) fn.textContent = far ? 'You are ' + Math.round(d / 30) + ' m away. Walk within ' + Math.round(REACH / 30) + ' m to act.' : '';
  document.querySelectorAll('#inspBody .ib, #finding').forEach(function (b) { b.disabled = far; });
  if (LW.sensorOpen) drawSensor(r);
}
function drawSensor(r) {
  var c = $('sensorCv'); if (!c || !c.getContext) return; var x = c.getContext('2d'); if (!x || !x.fillRect) return;
  var k = 0.36, cx = 150, cy = 105, sn = r.lastSense || sense(r), P = protocolOn();
  var X = function (wx) { return cx + (wx - r.x) * k; }, Y = function (wy) { return cy + (wy - r.y) * k; };
  x.fillStyle = '#0b1220'; x.fillRect(0, 0, 300, 210);
  x.strokeStyle = 'rgba(126,240,212,.35)'; x.beginPath(); x.arc(cx, cy, SENSE_R * k, 0, 7); x.stroke();
  x.fillStyle = 'rgba(126,240,212,.08)'; x.beginPath(); x.arc(cx, cy, SENSE_R * k, 0, 7); x.fill();
  x.strokeStyle = 'rgba(255,255,255,.15)'; x.beginPath(); x.moveTo(0, Y(g.y0)); x.lineTo(300, Y(g.y0)); x.moveTo(0, Y(g.y1)); x.lineTo(300, Y(g.y1)); x.stroke();
  if (P) Object.keys(LW.G.edges).forEach(function (id) { var e = LW.G.edges[id]; if (e.cross || LW.coord.status(id) !== 'blocked') return; var y = laneY(e.side, 1, e.x0); x.strokeStyle = '#ef4444'; x.setLineDash([5, 4]); x.lineWidth = 3; x.beginPath(); x.moveTo(X(e.x0), Y(y)); x.lineTo(X(e.x1), Y(y)); x.stroke(); x.setLineDash([]); });
  sn.obst.forEach(function (o) { x.fillStyle = o.tmp ? '#f97316' : '#8b6b4a'; x.fillRect(X(o.x), Y(o.y), o.w * k, o.h * k); });
  sn.people.forEach(function (h) { x.fillStyle = '#cbd5e1'; x.beginPath(); x.arc(X(h.x), Y(h.y), Math.max(2.5, h.r * k), 0, 7); x.fill(); });
  sn.robots.forEach(function (o) { x.fillStyle = o.col; x.fillRect(X(o.x) - 7, Y(o.y) - 6, 14, 12); });
  x.strokeStyle = '#38bdf8'; x.lineWidth = 2; x.beginPath(); x.moveTo(cx, cy); r.path.slice(0, 4).forEach(function (p) { x.lineTo(X(p.x), Y(p.y)); }); x.stroke();
  var h = heading(r); x.fillStyle = r.col; x.fillRect(cx - 9, cy - 7, 18, 14);
  x.strokeStyle = '#fff'; x.lineWidth = 3; x.beginPath(); x.moveTo(cx, cy); x.lineTo(cx + h.x * 26, cy + h.y * 26); x.stroke();
  x.fillStyle = '#7ef0d4'; x.font = '700 11px sans-serif'; x.fillText('SENSOR VIEW · ' + r.name + (r.conn ? '' : ' · NO UPLINK'), 8, 15);
  x.fillStyle = '#94a3b8'; x.fillText(sn.people.length + ' people · ' + sn.robots.length + ' robots in 8.7 m', 8, 202);
}

function condTxt(r) {
  var c = r.tipped ? '<b class="bad">On its side / displaced</b> (' + r.tipped.how + ')' : r.fault === 'motor' ? '<b class="bad">Drive motor fault</b>' : r.fault === 'stuck' ? '<b class="bad">Navigation fault</b>' : r.outT ? 'Out of service' : '<span class="good">No fault reported</span>';
  var mv = r.status === 'done' ? 'delivered' : r.stillT > 1 ? 'stopped ' + Math.round(r.stillT) + ' s' : 'moving';
  return c + ' · ' + (r.conn ? 'connected' : '<b class="bad">no connection</b>') + ' · ' + mv;
}
function robotIncs(r) { return LW.incidents.filter(function (i) { return i.robot === r && !i.merged; }); }
function incHistTxt(r) {
  var L = robotIncs(r); if (!L.length) return 'None';
  return L.map(function (i) { return (INC_KIND[i.kind] ? INC_KIND[i.kind].icon + ' ' + INC_KIND[i.kind].name : i.text) + ' · <span class="ichip s-' + (i.flow ? i.stage : i.status === 'open' ? 'suspected' : i.status) + '">' + stageLabel(i) + '</span>'; }).join('<br>');
}
function coRespTxt(r) {
  var i = robotIncs(r).filter(function (x) { return x.flow; }).slice(-1)[0];
  if (!i) return r.opPending ? r.coName + ' operator requested' : '—';
  var c = i.company; if (!c.notified || c.notified > simT) return '<span class="bad">' + r.coName + ' not notified' + (protocolOn() ? ' yet' : ' (no Grid)') + '</span>';
  return r.coName + ' notified +' + Math.round(c.notified - i.t0) + ' s · ' + (c.ack ? 'acknowledged +' + Math.round(c.ack - i.t0) + ' s' : '<b class="warn">not acknowledged</b>') + (c.result ? ' · ' + c.result : '') + (r.crew ? ' · recovery crew on the way' : r.marshal ? ' · street marshal on the way' : '');
}

/* ---------- inspector actions ---------- */
function inspAct(a) {
  if (/^op-/.test(a)) { opAct(a); return; }
  var r = LW.sel; if (!r || robots.indexOf(r) < 0) return;
  if (dist(r) > REACH) { LW.reply = { v: 'info', h: 'Too far away', t: 'Walk closer first. Inspections happen on site.' }; renderInspPanel(); return; }
  var P = protocolOn(), f = truth(r), mm = mismatch(r), e = r.route[r.ri] && r.route[r.ri].e;
  var ok = function (h, t) { choices.ok++; LW.reply = { v: 'ok', h: h, t: t }; }, bad = function (h, t) { choices.bad++; LW.reply = { v: 'bad', h: h, t: t }; }, info = function (h, t) { LW.reply = { v: 'info', h: h, t: t }; };
  var logR = function (txt, st) { GRID.emit('REPORT', 'Inspector: ' + txt, r.id, { robot: r.label, co: r.coName, kind: 'report', status: st }); };
  if (a === 'report') {
    var k = $('finding').value, lab = FINDINGS.filter(function (x) { return x[0] === k; })[0][1];
    if (f[k]) {
      robotIncs(r).forEach(function (i) { i.found = true; if (i.flow && !i.company.notified && !P) { i.company = { notified: simT, ack: simT + 20, diag: null }; incLog(i, null, 'Inspector report sent to the ' + r.coName + ' hotline (no Grid).'); } });
      ok('✅ Report accepted', lab + '. ' + (P ? 'Logged to the City Grid with a timestamp. ' + r.coName + ' must respond.' : 'Without the protocol there is no shared record: the report goes to ' + r.coName + '\'s hotline only.'));
      logR(r.label + ': ' + lab + (P ? '' : ' (no shared record: sent to company hotline)'), 'report verified');
      if (MS) MS.reports[k] = (MS.reports[k] || 0) + 1, MS.reportOn[k] = r.name;
      if (k === 'ignored' && P) { var cr = LW.coord.robot(r.id); if (cr && !cr.flagged) GRID.emit('VIOLATION', r.label + ' flagged by the inspector for ignoring Grid instructions.', r.id, { robot: r.label, kind: 'alert', status: 'flagged' }); }
    } else bad('❌ Report rejected', 'That\'s not what is happening with ' + r.name + '. Look again: ' + Object.keys(f).map(function (x) { return FINDINGS.filter(function (y) { return y[0] === x; })[0][1].split(':')[0]; }).join(', ').toLowerCase() + '? Check the flags and the sensor view.');
  } else if (a === 'mismatch') {
    if (mm.obst && P) {
      var ob = obstaclesAhead(r, r.lastSense || sense(r)); LW.coord.observe(r.id, { blocked: ob.hit });
      ok('✅ Mismatch flagged', 'The Grid now uses ' + r.name + '\'s sensor reading: the segment is marked blocked and approaching robots will be rerouted.'); logR('sensor/Grid mismatch on ' + r.label + ' → Grid updated', 'grid updated');
      if (MS) MS.flagged = 1;
    } else if (mm.obst) info('ℹ️ No Grid to update', 'Protocol OFF: there is no shared map to correct. Other robots will only find the obstacle when they reach it.');
    else bad('❌ No mismatch', 'What ' + r.name + ' senses matches what the Grid knows.');
  } else if (a === 'blocked') {
    if (f.blocking || f.offline || (f.deadlock && inPassage(r)) || mm.obst) {
      if (P && e) LW.coord.markBlocked(e, 'inspector report');
      ok('✅ Blockage reported', P ? 'The Grid marked this segment blocked. Other robots are rerouted away from it.' : 'Reported to the city hotline. Without the protocol, robots are not told.');
      logR('blocked ' + (P ? LW.coord.edgeLabel(e) : 'sidewalk') + ' near ' + r.label, P ? 'segment blocked, robots rerouted' : 'hotline only');
      if (MS) MS.reports.blockedRamp = 1;
    } else bad('❌ Nothing blocked here', r.name + ' isn\'t blocking a ramp, crossing or passage right now.');
  } else if (a === 'review') {
    if (!P) {
      info('ℹ️ Ticket sent', 'No shared system: a review request was sent to ' + r.coName + ' only. It can\'t see other companies\' robots, so it can\'t coordinate them.');
      logR('route review requested for ' + r.label + ' (company only, no Grid)', 'company ticket');
    } else if (f.stuck || f.deadlock || r.stuck) {
      r.fault = null; r.stuck = false; r.tries = 0; LW.coord.review(r.id); r.path = pathFor(r, r.ri);
      ok('✅ Route reviewed', 'The Grid re-planned ' + r.name + ' with current segment data. Watch whether it moves.'); logR('route review for ' + r.label + ': re-planned', 'review done');
      if (MS) MS.reviewed = 1;
    } else if (f.offline) bad('❌ Can\'t review', r.name + ' is offline: it can\'t receive a new route. Escalate instead.');
    else { LW.coord.review(r.id); info('ℹ️ Reviewed: no change', 'The Grid checked ' + r.name + '\'s route; it is already the best option.'); logR('route review for ' + r.label + ': no change needed', 'no change'); }
  } else if (a === 'escalate') {
    if (f.offline || f.stuck || f.deadlock || f.ignored || r.stuck || f.stranded || f.interference) {
      operatorTakeover(r, 'inspector');
      ok('✅ Escalated', f.offline ? 'The remote operator can\'t reach an offline robot, so a street marshal will come in person.' : r.coName + '\'s remote operator will take over ' + (P ? 'in ~4 s.' : 'in ~20 s (company hotline, no shared system).'));
      if (MS) MS.escalated = 1;
    } else bad('❌ Unnecessary escalation', r.name + ' is working normally. Escalations cost operator time; report or review first.');
  } else if (a === 'verify') {
    var open = LW.incidents.filter(function (i) { return i.robot === r && i.status !== 'verified'; });
    var still = Object.keys(f).filter(function (k) { return k !== 'ok'; });
    if (r.outT) still = [];
    if (!still.length) {
      open.forEach(function (i) { i.status = 'verified'; if (i.flow) { if (i.stage !== 'resolved') finishFlow(i, 'Inspector confirmed the robot is clear.'); incLog(i, 'verified', 'Inspector verified on site.'); } });
      ok('✅ Verified resolved', r.name + (r.outT ? ' is out of service and off the crossing.' : ' is operating normally now.') + ' Incident closed in the log.'); logR('verified ' + r.label + ' resolved', 'verified');
      if (MS) MS.verified = 1;
    } else bad('❌ Not resolved yet', r.name + ' still shows: ' + still.map(function (k) { return FINDINGS.filter(function (y) { return y[0] === k; })[0][1].split(':')[0].toLowerCase(); }).join(', ') + '.');
  }
  renderInspPanel(); renderTop();
}

/* ---------- missions ---------- */
var MS = null, MRES = {};
function nb(name) { return LW.B.filter(function (b) { return b.name.indexOf(name) === 0; })[0]; }
function robotNamed(n) { for (var i = 0; i < robots.length; i++) if (robots[i].name === n) return robots[i]; return null; }
function passageScene() {
  return [
    { t: 0, f: function () { deployRobot(nb('Lao Wang'), 'M', nb('Jing\'an Apart'), { hot: true }); } },
    { t: 0, f: function () { deployRobot(nb('Jing\'an Apart'), 'E', nb('Hema'), { hot: false }); } },
    { t: 5, f: function () { deployRobot(nb('Hema'), 'M', nb('Building 7'), { hot: false }); } },
    { t: 7, f: function () { deployRobot(nb('Building 7'), 'E', nb('Community Clinic'), { hot: true }); } }];
}
function passageClear() { return !robots.some(function (r) { return r.fleet && (inPassage(r) && (r.stuck || r.headOnT > 0.5)); }) && ['M-01', 'E-01'].every(function (n) { var r = robotNamed(n); return !r || r.x > 1510 || r.x < 890 || r.status === 'done'; }); }
var MISSIONS = [
  { id: 'A', title: 'A · Without the protocol', protocol: false, seed: 7, px: 560, sched: passageScene,
    brief: 'Assignment A: two delivery robots keep stopping in the narrow vendor-stall passage on Changde Rd. The protocol is OFF here: each company plans alone.\n\nGo there, inspect the robots, compare what they sense with what the city knows, report what is wrong, get it cleared, and verify it.',
    steps: [
      ['Go to the vendor-stall passage', function () { return player.x > 820 && player.x < 1580 && player.y < g.y0; }],
      ['Inspect both robots stopping there (click them)', function () { return MS.inspected['M-01'] && MS.inspected['E-01']; }],
      ['Compare: open the sensor view or the Protocol Grid', function () { return MS.compared; }],
      ['File a report: what is wrong?', function () { return MS.reports.deadlock; }],
      ['Escalate one robot to its remote operator', function () { return MS.escalated; }],
      ['Verify the passage is clear again', function () { return MS.verified && passageClear(); }]] },
  { id: 'B', title: 'B · With the protocol', protocol: true, seed: 7, px: 560, sched: passageScene,
    brief: 'Assignment B: same street, same robots, same start. This time the protocol is ON: every robot registers its route with the City Grid.\n\nOpen the Protocol Grid, find the robot the Grid told to give way, check that it received and followed the instruction, and verify the conflict was prevented.',
    steps: [
      ['Open the Protocol Grid view', function () { return MS.viewedGrid; }],
      ['Inspect the robot the Grid told to give way', function () { var y = yielderName(); return y && MS.inspected[y]; }],
      ['Check it confirmed and followed the instruction', function () { var y = yielderName(), r = y && robotNamed(y), cr = r && LW.coord.robot(r.id); return MS.inspected[y] && cr && cr.ins && (cr.ins.followed || cr.ins.cmd === 'go'); }],
      ['Report: is it operating correctly?', function () { return MS.reports.ok; }],
      ['Verify the conflict was prevented', function () { return MS.verified && GRID.events().some(function (e) { return e.tag === 'PREVENTED'; }); }]] },
  { id: 'C', title: 'C · Failure: robot offline on a curb ramp', protocol: true, seed: 11, px: 1980,
    sched: function () { return [
      { t: 0, f: function () { deployRobot(nb('Hotel'), 'E', nb('Building 7'), { hot: false }); } },
      { when: function () { var e = robotNamed('E-01'); return e && !e.conn && simT - e.discT > 1; }, f: function () { deployRobot(nb('Dumpling'), 'M', nb('Office Tower'), { hot: true }); } },
      { t: 9, f: function () { var w = addNpc('wheel', 1980, g.y0 - 120, { speed: 34 }); w.mission = 1; go(w, [[1760, g.y0 - 120], [1700, g.y0 - 60]]); MS.wheel = w; } }]; },
    brief: 'Assignment C: protocol ON, but systems fail. A robot is about to lose its connection right on the crosswalk ramp at Hotel / Dumpling House, where a wheelchair user needs to cross.\n\nFind it, see what the Grid still knows, report it, get it moved, and verify the ramp is clear.',
    steps: [
      ['Find the robot stopped at the east crosswalk', function () { var r = robotNamed('E-01'); return r && !r.conn && dist(r) < 260; }],
      ['Inspect it and compare with the Grid (sensor view or Protocol Grid)', function () { return MS.inspected['E-01'] && MS.compared; }],
      ['Report it as disconnected', function () { return MS.reports.offline; }],
      ['Report the blocked curb ramp', function () { return MS.reports.blockedRamp; }],
      ['Escalate it', function () { return MS.escalated; }],
      ['Verify the ramp is clear', function () { var r = robotNamed('E-01'); return MS.verified && (!r || r.outT); }]] },
  { id: 'D', title: 'D · Failure: robot ignores a reroute', protocol: true, seed: 21, px: 700,
    sched: function () { return [
      { t: 0, f: function () { var o = { x: 1180, y: g.y0 - 70, w: 90, h: 64, t: 'works', tmp: 1 }; lvl.obst.push(o); GRID.emit('EVENT', 'A delivery van is unloading boxes inside the vendor-stall passage (temporary obstacle).', null, { kind: 'event', status: 'active' }); } },
      { t: 0, f: function () { deployRobot(nb('Hema'), 'M', nb('Building 7'), { hot: true }); } },
      { t: 1.5, f: function () { deployRobot(nb('Lao Wang'), 'E', nb('Jing\'an Apart'), { hot: false, rogue: true }); } },
      { t: 3, f: function () { deployRobot(nb('Jing\'an Apart'), 'M', nb('Lao Wang'), { hot: false }); } }]; },
    brief: 'Assignment D: protocol ON. A van is unloading inside the stall passage. Robots that see it report it, and the Grid reroutes everyone heading that way. One Ele.me robot confirms the reroute but keeps driving its old route.\n\nInspect it, compare its sensors with the Grid, report it, escalate, and verify it follows the Grid again.',
    steps: [
      ['Inspect the Ele.me robot heading for the passage', function () { return MS.inspected['E-01']; }],
      ['Compare its sensor view with the Grid', function () { return MS.compared; }],
      ['Report: it is ignoring a Grid instruction', function () { return MS.reports.ignored; }],
      ['Escalate it to Ele.me\'s remote operator', function () { return MS.escalated; }],
      ['Verify it now follows the Grid', function () { var r = robotNamed('E-01'); return MS.verified && r && !r.rogue; }]] }];
function yielderName() { var c = LW.coord.conflicts()[0]; if (!c) return null; var r = robotById(c.yielder); return r ? r.name : (MS.yName || null); }

function startMission(id) {
  var m = MISSIONS.filter(function (x) { return x.id === id; })[0]; if (!m) return;
  closeDlg(); if (typeof closeQR === 'function' && modal === 'qr') closeQR();
  loadLive({ seed: m.seed, protocol: m.protocol, px: m.px }); if (m.sched === passageScene) clearPassageWheelchair();   // same seed-7 passage scene as the tutorial
  MS = { m: m, i: 0, t0: simT, sched: m.sched ? m.sched() : [], inspected: {}, reports: {}, reportOn: {}, compared: false, viewedGrid: false, escalated: false, verified: false, done: false };
  LW.on = m.protocol; renderProtoBtn();
  GRID.emit('SYSTEM', 'Inspector assignment ' + m.title + ' started. Protocol ' + (m.protocol ? 'ON' : 'OFF') + '.', null, { kind: 'system' });
  say('info', m.brief, 'Inspector assignment');
  renderMission(); renderLivePanel();
}
function missionTick(dt) {
  if (!LW) return;
  // incidents from live behaviour
  robots.forEach(function (r) {
    if (!r.fleet) return;
    if (!protocolOn() && r.headOnT > 4 && inPassage(r)) openIncident(r, 'deadlock', r.label + ' is stuck in a stop-advance-freeze loop');
    if (r.stuck && r.conn && !r.fault) openIncident(r, 'stuck', r.label + ' has not moved for 15 s');
    if (protocolOn()) { var cr = LW.coord.robot(r.id); if (cr && cr.flagged) openIncident(r, 'ignored', r.label + ' did not follow a Grid instruction'); }
  });
  LW.incidents.forEach(function (i) { if (i.status === 'open' && (robots.indexOf(i.robot) < 0 || (truth(i.robot).ok))) i.status = 'resolved'; });
  if (view === 'grid' && MS) { MS.viewedGrid = true; MS.compared = true; }
  if (LW.sensorOpen && MS) MS.compared = true;
  if (!MS || MS.done) return;
  var el = simT - MS.t0;
  MS.sched = MS.sched.filter(function (s) { if (s.when ? s.when() : el >= s.t) { s.f(); return false; } return true; });
  if (MS.m.id === 'C') {
    var r = robotNamed('E-01');
    if (r && r.conn && !r.discT && r.y < g.y0 - 8 && r.y > g.y0 - 60 && Math.abs(r.x - 1700) < 40) { r.conn = false; r.discT = simT; openIncident(r, 'offline', r.label + ' lost connection on the east crosswalk ramp'); }
    var w = MS.wheel;
    if (w && r) { var blockedR = !r.outT && Math.hypot(r.x - 1700, r.y - (g.y0 - 30)) < 60; if (idle(w) && w.state === 'go' && blockedR) { w.state = 'wait'; } if (w.state === 'wait') { w.wt = (w.wt || 0) + dt; pill(w, 'PATH BLOCKED! ' + Math.floor(w.wt) + ' s', 'red'); if (!blockedR) { w.state = 'gone'; pill(w, null); go(w, [[1700, g.y1 + 40], [1700, g.y1 + 160], [1500, g.y1 + 160]]); } } }
  }
  if (MS.m.id === 'B' && !MS.yName) { var c = LW.coord.conflicts()[0]; if (c) { var yr = robotById(c.yielder); if (yr) MS.yName = yr.name; } }
  while (MS.i < MS.m.steps.length && MS.m.steps[MS.i][1]()) { MS.i++; if (MS.i < MS.m.steps.length) toast('✓ Step done. Next: ' + MS.m.steps[MS.i][0]); }
  if (MS.i >= MS.m.steps.length) {
    var settled = !robots.some(function (r) {   // the scene is only complete when the street has actually settled
      if (!r.fleet || r.outT || r.status === 'done') return false;
      var viaP = (MS.m.id === 'A' || MS.m.id === 'B') && (inPassage(r) || r.route.slice(r.ri).some(function (q) { return LW.G.edges[q.e].unit; }));
      return r.stuck || r.headOnT > 1 || (r.conn && r.rogue) || r.curIns || viaP;
    });
    MS.waitSettle = !settled;
    if (settled) { MS.done = true; MS.tEnd = simT; finishMission(); }
  }
  MS.metrics = { jam: Math.round(LW.stats.jamT), headOn: Math.round(LW.stats.headOnT), stuckMax: LW.stats.stuckMax, prevented: GRID.events().filter(function (e) { return e.tag === 'PREVENTED'; }).length, delivered: LW.stats.delivered, time: Math.round(simT - MS.t0) };
}
function renderMission() {
  var el = $('missionBody'); if (!el) return;
  if (mode === 'inspect' && !MS) {
    var tut = TUT && !TUT.done, P = protocolOn();
    if (!$('incBody')) el.innerHTML = '<div id="shiftHead"></div><div id="incBody"></div>';
    setHTML($('shiftHead'), tut ? '<div class="mt">Tutorial <span class="proto ' + (P ? 'on' : 'off') + '">Protocol ' + (P ? 'ON' : 'OFF') + '</span></div><ol class="steps">' + TUT_STEPS.map(function (s, i) { return '<li class="' + (i < TUT.i ? 'ok' : i === TUT.i ? 'cur' : '') + '">' + (i < TUT.i ? '✓ ' : '') + s.title + '</li>'; }).join('') + '</ol>' :
      '<div class="mt">Shift · incidents <span class="proto ' + (P ? 'on' : 'off') + '">Protocol ' + (P ? 'ON' : 'OFF') + '</span></div><div class="small">' + robots.filter(function (r) { return r.fleet && r.status !== 'done'; }).length + ' robots on the street · ' + liveIncidents().filter(function (i) { return i.stage !== 'verified' && i.status !== 'verified'; }).length + ' open incident(s) in the city' + (P ? '' : ' (the Grid is OFF: you only see what you found yourself)') + '</div>');
    return;
  }
  if (mode === 'test') {
    var R = PTS.run, T = ptTest(PTS.sel);
    setHTML(el, '<div class="mt">Protocol test</div><div class="small">' + (T ? T.name : '') + '</div><div style="margin-top:6px">' + ptStatusText() + '</div><div class="small" style="margin-top:6px">Choose a protocol and run it below the map. Robot panel and AI console work as usual during a run.</div>');
    return;
  }
  if (mode === 'inspect' && MS) {
    var m = MS.m;
    setHTML(el, '<div class="mt">' + m.title + ' <span class="proto ' + (protocolOn() ? 'on' : 'off') + '">Protocol ' + (protocolOn() ? 'ON' : 'OFF') + '</span></div><ol class="steps">' +
      m.steps.map(function (s, i) { return '<li class="' + (i < MS.i ? 'ok' : i === MS.i ? 'cur' : '') + '">' + (i < MS.i ? '✓ ' : '') + s[0] + '</li>'; }).join('') + '</ol>' +
      (MS.waitSettle ? '<div class="small warn">All steps done. The scene completes when every robot has cleared the area (still waiting / moving: ' + robots.filter(function (r) { return r.fleet && r.status !== 'done' && !r.outT; }).length + ').</div>' : '') +
      (MS.done ? '<div class="small good">Assignment complete.</div>' : ''));
  } else if (mode === 'live' && typeof REAL !== 'undefined' && REAL.on) { setHTML(el, realSideCard());
  } else if (mode === 'live') {   // Free Roam side card: active incidents only (resolved ones are in the Protocol Grid history)
    var act = LW ? liveIncidents().filter(opIncActive).slice(-5).reverse() : [];
    setHTML(el, '<div class="mt">' + (protocolOn() ? 'Active incidents (' + act.length + ')' : 'Incidents') + '</div>' + (!protocolOn() ? '<div class="small">Protocol OFF: the City Grid receives no reports, so it records no incidents.</div>' : act.length ? act.map(function (i) { return '<div class="inc open"><b>' + (INC_KIND[i.kind] ? INC_KIND[i.kind].icon + ' ' : '') + stageLabel(i) + '</b> · ' + i.rname + '</div>'; }).join('') + '<div class="small">Handle them in the 🛰 Protocol Grid view.</div>' :
      '<div class="small">None right now. Incidents appear here while they need attention and disappear when resolved.</div>'));
  }
}
function finishMission() {
  var m = MS.m, me = MS.metrics; MRES[m.id] = me;
  var cmp = '';
  if (MRES.A && MRES.B) cmp = '<table class="mini"><tr><th></th><th>A · Protocol OFF</th><th>B · Protocol ON</th></tr>' +
    '<tr><td>Time robots spent jammed</td><td>' + MRES.A.jam + ' s</td><td>' + MRES.B.jam + ' s</td></tr>' +
    '<tr><td>Head-on stop-advance-freeze</td><td>' + MRES.A.headOn + ' s</td><td>' + MRES.B.headOn + ' s</td></tr>' +
    '<tr><td>Most robots stuck at once</td><td>' + MRES.A.stuckMax + '</td><td>' + MRES.B.stuckMax + '</td></tr>' +
    '<tr><td>Conflicts prevented in advance</td><td>' + MRES.A.prevented + '</td><td>' + MRES.B.prevented + '</td></tr>' +
    '<tr><td>Who could see the problem coming?</td><td>Nobody</td><td>The City Grid, from shared routes</td></tr></table>';
  var next = { A: 'B', B: 'C', C: 'D' }[m.id];
  $('dlg').innerHTML = '<div class="kick">Assignment complete</div><h3>' + m.title + '</h3>' +
    '<div class="box">' + { A: 'Without shared plans, both robots only saw "something in the way". They froze, backed up and retried in sync, and others piled in behind. Only a company operator, called by you, cleared it.', B: 'The Grid compared registered routes, predicted the meeting ' + 'before it happened, and gave one robot a time slot while the other waited in a pocket. Nobody froze.', C: 'An offline robot can\'t receive commands. The Grid noticed the silence, warned other robots and rerouted them, but only a human could move the robot off the ramp.', D: 'The Grid rerouted everyone around the obstacle, but one robot ignored it. The Grid detected the violation and protected others; your report and escalation brought it back under control.' }[m.id] + '</div>' +
    '<div class="small">Jammed: ' + me.jam + ' s · stuck at once (max): ' + me.stuckMax + ' · conflicts prevented: ' + me.prevented + ' · your reports ✅ ' + choices.ok + ' ❌ ' + choices.bad + ' · ' + me.time + ' s</div>' + cmp +
    '<p style="font-weight:800;margin:14px 0 4px">How much do you trust delivery robots to share this sidewalk safely after what just happened?</p><div class="rate" id="rateRow">' +
    ['Not at all', 'A little', 'Somewhat', 'Mostly', 'Completely'].map(function (l, i) { return '<button class="tbtn" data-v="' + (i + 1) + '"><b>' + (i + 1) + '</b><span>' + l + '</span></button>'; }).join('') + '</div>' +
    '<div id="rateSel" class="small" style="min-height:18px"></div><div style="display:flex;gap:8px;flex-wrap:wrap;margin-top:10px"><button class="btn pri big" id="rateGo" disabled>Submit & Continue</button><button class="btn" id="rateSkip">Skip</button></div>';
  modal = 'dlg'; $('dlgOv').classList.add('show');
  var picked = 0;
  $('rateRow').onclick = function (e) { var b = e.target.closest('button'); if (!b) return; picked = +b.dataset.v; document.querySelectorAll('#rateRow button').forEach(function (x) { x.classList.toggle('on', x === b); }); $('rateSel').textContent = 'You selected: ' + picked + '/5'; $('rateGo').disabled = false; };
  var cont = function () { closeDlg(); if (next) startMission(next); else { say('ok', 'All four inspector assignments done. Try the 🗺 Live Sandbox to build your own scenarios.'); } };
  $('rateGo').onclick = function () { ratings.push(picked); (results['ins' + m.id] = results['ins' + m.id] || {}).trust = picked; $('rateSel').textContent = '✓ Your rating of ' + picked + '/5 was saved'; renderTop(); setTimeout(cont, 600); };
  $('rateSkip').onclick = cont;
}
