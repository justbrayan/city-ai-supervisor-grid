/* Shanghai Trust Protocol v6 — Inspector mode: short tutorial, then a continuous city shift.
 * • Tutorial (4 steps on the vendor-stall passage): restaurants deploy robots → robots plan alone (OFF) →
 *   they get stuck in the narrow passage → the Grid (ON) predicts and prevents the conflict.
 * • Continuous shift: restaurants keep dispatching, people and traffic keep moving, random incidents
 *   happen anywhere. Protocol ON: Grid alerts arrive by the mini-map. Protocol OFF: no alerts at all.
 * • HUD: mini-map (bottom-left of the map), Grid alerts above it, incident card in the side column.
 * Rule from bug #2: lists are rebuilt only when their content changes; numbers update in place.
 */
var TUT = null, CONT = { on: false, next: 0, target: 12 };
var TUT_STEPS = [
  { title: 'Restaurants deploy robots', text: '① Restaurants deploy delivery robots. Lao Wang (Meituan) and Jing\'an Apartments (Ele.me) have just dispatched orders. Watch the robots leave their doors.',
    done: function (s) { return s > 7; } },
  { title: 'Robots plan alone', text: '② The protocol is OFF. Each company plans its own route; neither knows the other\'s robots are heading for the same one-robot vendor-stall passage on Wuding Rd.',
    done: function (s) { return robots.some(function (r) { return r.fleet && (inPassage(r) || Math.abs(r.x - 1200) < 380 && r.y < g.y0) && (r.headOnT > 1 || r.stuck || r.blk > 1.5); }) || s > 40; } },
  { title: 'Stuck in a narrow space', text: '③ They met head-on in the narrow passage. Each robot only sees "something in the way": it stops, inches forward, freezes. Nobody can see the other company\'s plan.',
    enter: function () { cam.hold = 4; cam.fx = 1200; cam.fy = g.y0 - 70; cam.zt = Math.max(cam.base, .9); },
    done: function (s) { return s > 9; } },
  { title: 'The Grid prevents conflicts', text: '④ Protocol ON. Every robot registers its route with the City Grid. The Grid predicts meetings in narrow spaces before they happen, gives one robot a time slot and parks the other in a pull-over pocket. Watch the passage clear.',
    enter: function () { setProtocol(true); renderProtoBtn(); TUT.ev0 = GRID.events().length; [['Hema', 'M', 'Lao Wang', 4], ['Lao Wang', 'E', 'Building 7', 8]].forEach(function (d) { var r = deployRobot(nb(d[0]), d[1], nb(d[2]), { hot: true }); if (r) r.delay = d[3]; }); },
    done: function (s) { var pre = GRID.events().slice(TUT.ev0 || 0).some(function (e) { return e.tag === 'PREDICT' || e.tag === 'SLOT' || e.tag === 'PREVENTED'; }); return (pre && passageClear() && s > 12) || s > 70; } }];

function tutSpawn(f) { TUT.spawning = true; var n0 = robots.length; try { f(); } finally { TUT.spawning = false; } robots.slice(n0).forEach(function (r) { r.tut = 1; }); }
/* Seed 7 places one wheelchair user inside the one-robot vendor-stall passage (wudingN ≈ x 1249). The tutorial and the
 * Conflict Prediction test send two robots head-on through exactly that spot, so this one person ended up boxed in between
 * them. Only that scripted-seed instance is removed; wheelchair users everywhere else are untouched. */
function clearPassageWheelchair() {
  var n0 = peds.length; peds = peds.filter(function (p) { return !(p.t === 'wheel' && p.walk === 'wudingN' && p.x > 880 && p.x < 1520); });
  return n0 - peds.length;
}
function startTutorial() {
  closeDlg(); if (typeof closeQR === 'function' && modal === 'qr') closeQR();
  MS = null; CONT.on = false; EV.on = false; EV.active = []; EV.done = [];
  loadLive({ seed: 7, protocol: false, px: 560 }); clearPassageWheelchair();
  TUT = { i: 0, t0: simT, st: simT, done: false };
  TUT.sched = passageScene();
  GRID.emit('SYSTEM', 'Inspector tutorial started (protocol OFF for the first part).', null, { kind: 'system' });
  say('info', TUT_STEPS[0].text, 'Inspector tutorial · 1 of 4');
  renderMission(); renderLivePanel();
}
function tutTick() {
  if (!TUT || TUT.done) return;
  TUT.sched = TUT.sched.filter(function (s) { if (simT - TUT.t0 >= s.t) { tutSpawn(s.f); return false; } return true; });
  var st = TUT_STEPS[TUT.i]; if (!st.done(simT - TUT.st)) return;
  TUT.i++; TUT.st = simT;
  if (TUT.i >= TUT_STEPS.length) { endTutorial(false); return; }
  var nx = TUT_STEPS[TUT.i]; if (nx.enter) tutSpawn(nx.enter);
  say('info', nx.text, 'Inspector tutorial · ' + (TUT.i + 1) + ' of 4');
  renderLivePanel(); renderMission();
}
function endTutorial(skipped) {
  if (TUT) TUT.done = true;
  if (skipped || !LW) { loadLive({ protocol: true, px: 560 }); seedFleet(); }
  else if (!protocolOn()) { setProtocol(true); renderProtoBtn(); }
  startShift();
  say('ok', (skipped ? '' : 'Tutorial complete. ') + 'Your inspection shift has started. The city keeps running: restaurants keep dispatching robots, people and traffic keep moving, and incidents can happen anywhere.\n\n• Protocol ON: the City Grid alerts you next to the mini-map (bottom-left). Click an alert to locate the robot.\n• Protocol OFF: no alerts. You only find problems by walking the city.\n• You are a person on the street: you can\'t walk through robots, people or buildings.', 'Inspector shift');
  renderMission(); renderLivePanel();
}
function seedFleet() {
  var B = LW.B.filter(function (b) { return b.door; }), pick = function (nm) { return B.filter(function (b) { return b.name.indexOf(nm) === 0; })[0]; };
  [['Lao Wang', 'M', 'Jing\'an Apart'], ['Shengjian', 'E', 'Lane 2 '], ['Dumpling House', 'M', 'Office Tower'], ['Tea House', 'E', 'Lao Wang'], ['Coffee Lab', 'M', 'Riverside'], ['Noodle Stall', 'E', 'Metro Line 7']].forEach(function (d, i) {
    var from = pick(d[0]), r = from && deployRobot(from, d[1], pick(d[2])); if (r) r.delay = i * 1.5; });
}
function startShift() {
  CONT.on = true; CONT.next = 4; CONT.t0 = simT; CONT.queue = null; CONT.used = {}; CONT.last = {}; EV.on = true; EV.rate = 70; EV.next = 18; EV.active = []; EV.done = [];
  GRID.emit('SYSTEM', 'City running: continuous restaurant deliveries and random events across the district.', null, { kind: 'system' });
}
/* restaurants keep generating deliveries all over the city: a rotation over every store, interleaved by
 * district (building row × 1.4 km band) so consecutive deliveries start in different parts of the map */
function shuffleArr(a) { for (var i = a.length - 1; i > 0; i--) { var j = Math.floor(Math.random() * (i + 1)), t = a[i]; a[i] = a[j]; a[j] = t; } return a; }
function storeRotation() {
  var S = LW.B.filter(isStore), bk = {};
  S.forEach(function (b) { var k = b.row + ':' + Math.floor(b.cx / 1400); (bk[k] = bk[k] || []).push(b); });
  var keys = shuffleArr(Object.keys(bk)), out = []; keys.forEach(function (k) { shuffleArr(bk[k]); });
  while (keys.some(function (k) { return bk[k].length; })) keys.forEach(function (k) { if (bk[k].length) out.push(bk[k].shift()); });
  return out;
}
function contTick(dt) {
  if (!CONT.on || !(mode === 'inspect' || mode === 'live') || !LW) return;
  CONT.next -= dt; if (CONT.next > 0) return;
  CONT.next = 5 + Math.random() * 4;
  var act = robots.filter(function (r) { return r.fleet && r.status !== 'done' && !r.outT; });
  var load = LW.cycle ? LW.orders.filter(function (o) { return o.status === 'queued' || o.status === 'assigned' || o.status === 'delivering'; }).length : act.length;
  if (load >= CONT.target) return;
  CONT.used = CONT.used || {}; CONT.last = CONT.last || {};
  for (var tries = 0; tries < 6; tries++) {
    if (!CONT.queue || !CONT.queue.length) CONT.queue = storeRotation();
    var from = CONT.queue.shift();
    var busyDoor = act.some(function (r) { return Math.hypot(r.x - from.dx, r.y - from.dy) < 70; });
    if (busyDoor || simT - (CONT.last[from.i] || -99) < 25) { CONT.queue.push(from); continue; }   // don't stack robots at one door
    var nM = act.filter(function (r) { return r.co === 'M'; }).length, nE = act.length - nM, co = nM === nE ? (Math.random() < .5 ? 'M' : 'E') : nM < nE ? 'M' : 'E';
    if (from.only) co = from.only;   // exclusive restaurants only use their partner company
    var D = LW.B.filter(function (b) { return b.door && b !== from; }), r = null;
    for (var k = 0; k < 4 && !r; k++) { var to = D[Math.floor(Math.random() * D.length)], d = Math.abs(to.cx - from.cx) + Math.abs(to.dy - from.dy); if (k < 3 && (d < 300 || d > 3200)) continue; r = LW.cycle ? orderNew(from, co, to) : deployRobot(from, co, to); }
    if (r) { CONT.used[from.i] = (CONT.used[from.i] || 0) + 1; CONT.last[from.i] = simT; return; }
  }
}
function inspModeTick(dt) { if (mode === 'live') { contTick(dt); opTick(dt); return; } if (mode !== 'inspect') return; tutTick(); contTick(dt); trackMarkers(dt); if (LW && LW.sel && dist(LW.sel) < REACH) LW.incidents.forEach(function (i) { if (i.robot === LW.sel) i.found = true; }); }

/* ---------- alerts: Grid ON only; persist until acknowledged or resolved ---------- */
function liveIncidents() { return LW ? LW.incidents.filter(function (i) { return !i.merged; }) : []; }
function stKey(i) { return i.flow ? i.stage : i.status === 'open' ? 'inspector' : i.status; }
function incOpen(i) { return i.flow ? i.stage !== 'resolved' && i.stage !== 'verified' : i.status === 'open'; }
function gridAlerts() {
  if (!LW || mode !== 'inspect' || !protocolOn()) return [];
  return liveIncidents().filter(function (i) { return i.alert && !i.alert.ack && incOpen(i); });
}
/* assignment markers (Inspector mode, protocol ON only): new → on site → done; resolved-but-never-visited → verify */
function markerState(i) {
  if (mode !== 'inspect' || !protocolOn() || !LW || i.merged || i.status === 'verified' || i.stage === 'verified') return null;
  if (i.flow && !i.grid) return null;   // the Grid never knew about it
  if (!incOpen(i)) return i.investigated ? null : 'verify';
  return i.investigated ? 'onsite' : 'new';
}
function markers() { return liveIncidents().filter(function (i) { return markerState(i); }); }
function trackMarkers(dt) {
  liveIncidents().forEach(function (i) {
    if (!i.flow && robots.indexOf(i.robot) >= 0) { i.x = i.robot.x; i.y = i.robot.y; }
    if (i.investigated || !markerState(i)) return;
    if (Math.hypot(i.x - player.x, i.y - player.y) < REACH) { i.onT = (i.onT || 0) + dt; if (i.onT >= 1) { i.investigated = simT; i.found = true; if (i.flow) incLog(i, null, 'Inspector reached the site and is investigating.'); } } else i.onT = 0;
  });
}
function markerAt(x, y) {
  var best = null, bd = 34 * Math.max(1, .55 / cam.z);
  markers().forEach(function (i) { var d = Math.hypot(i.x - x, i.y - y); if (d < bd) { bd = d; best = i; } });
  return best;
}
function pickIncident(i) {
  LW.selInc = i.id; LW.target = i.id; LW.incReply = null; i.found = true;
  if (i.alert) i.alert.seen = simT;
  if (robots.indexOf(i.robot) >= 0) selectRobot(i.robot);
  var k = INC_KIND[i.kind] || { icon: '⚠️', name: i.kind };
  toast(k.icon + ' ' + k.name + ' · ' + (i.rname || '') + ' · ' + incWhere(i));
  if ($('incBody')) $('incBody')._sig = null; renderIncCard();
}
function dirWord(dx, dy) { var a = Math.atan2(dy, dx) * 180 / Math.PI, k = Math.round(((a + 360) % 360) / 45) % 8; return ['→ E', '↘ SE', '↓ S', '↙ SW', '← W', '↖ NW', '↑ N', '↗ NE'][k]; }
function incWhere(i) { var d = Math.hypot(i.x - player.x, i.y - player.y); return Math.round(d / 30) + ' m ' + dirWord(i.x - player.x, i.y - player.y); }
function renderAlerts() {
  var el = $('alertBox'); if (!el) return;
  var A = gridAlerts(), show = mode === 'inspect' && LW && protocolOn() && !!(TUT ? TUT.done : true);
  el.classList.toggle('show', show && A.length > 0);
  var sig = A.map(function (i) { return i.id + stKey(i); }).join(',');
  if (el._sig !== sig) {
    el._sig = sig;
    el.innerHTML = '<div class="alh" title="Click to fold / unfold">🛰 Grid alerts <b>' + A.length + '</b><span class="alf"></span></div>' + A.map(function (i) {
      var k = INC_KIND[i.kind] || { icon: '⚠️', name: i.kind };
      return '<div class="al" data-inc="' + i.id + '"><div class="alt">' + k.icon + ' <b>' + k.name + '</b> <span class="ichip s-' + stKey(i) + '">' + stageLabel(i) + '</span></div>' +
        '<div class="small">' + i.rname + ' · ' + i.where + ' · <b data-d="' + i.id + '"></b></div>' +
        '<div class="alb"><button class="ab pri" data-ia="go" data-id="' + i.id + '">📍 Investigate</button><button class="ab" data-ia="ack" data-id="' + i.id + '">✓ Acknowledge</button></div></div>';
    }).join('');
  }
  A.forEach(function (i) { var d = el.querySelector('[data-d="' + i.id + '"]'); if (d) d.textContent = incWhere(i); });
}

/* ---------- incident card (side column, Inspector mode) ---------- */
function incListFor() {
  var P = protocolOn();
  return liveIncidents().filter(function (i) { return P ? (i.flow ? i.grid || i.found : true) : i.found; }).slice(-8).reverse();
}
function renderIncCard() {
  var el = $('incBody'); if (!el || !LW) return;
  if (TUT && !TUT.done) { if (el._sig !== 'tut') { el._sig = 'tut'; el.innerHTML = ''; } return; }
  var L = incListFor(), sel = LW.selInc && incById(LW.selInc);
  var sig = L.map(function (i) { return i.id + (i.stage || i.status); }).join(',') + '|' + (sel ? sel.id + sel.stage + sel.evidence.length + sel.log.length + (sel.company.ack || '') + (sel.company.diag || '') : '') + '|' + protocolOn();
  if (el._sig !== sig) {
    el._sig = sig;
    var list = L.length ? L.map(function (i) { var k = INC_KIND[i.kind] || { icon: '•', name: i.kind };
      return '<button class="incrow' + (sel === i ? ' on' : '') + '" data-pick="' + i.id + '"><span>' + k.icon + ' ' + (i.flow ? k.name : i.text) + '<br><span class="small">' + (i.rname || (i.robot && i.robot.label) || '') + '</span></span><span class="ichip s-' + (i.flow ? i.stage : i.status === 'open' ? 'suspected' : i.status) + '">' + stageLabel(i) + '</span></button>'; }).join('') :
      '<div class="small">' + (protocolOn() ? 'No incidents yet. Grid alerts appear by the mini-map; resolved ones stay here until you verify them.' : 'Protocol OFF: the Grid sends no alerts. Walk the city, inspect robots that look wrong; what you find is listed here.') + '</div>';
    el.innerHTML = '<div class="inclist">' + list + '</div>' + (sel ? incDetail(sel) : '');
  }
  if (sel) { var d = $('incDist'); if (d) d.textContent = incWhere(sel); var far = incDist(sel) > REACH * 1.4; el.querySelectorAll('[data-near]').forEach(function (b) { b.disabled = far; }); }
}
function incDetail(i) {
  var k = INC_KIND[i.kind] || { icon: '•', name: i.kind }, r = i.robot, alive = robots.indexOf(r) >= 0;
  if (!i.flow) return '<div class="incd"><div class="mt">' + k.icon + ' ' + i.text + '</div><div class="small">Inspect the robot and use the robot panel actions (report, escalate, verify).</div></div>';
  var stages = i.grid ? INC_STAGES : ['suspected', 'company', 'recovery_req', 'recovery', 'resolved', 'verified'];
  var reached = function (s) { return i.log.some(function (l) { return l.stage === s; }); };
  var tl = stages.map(function (s) { var l = i.log.filter(function (x) { return x.stage === s; })[0]; return '<li class="' + (l ? 'ok' : '') + '">' + (l ? '✓ ' : '') + INC_LABEL[s] + (l ? ' <span class="small">+' + Math.round(l.t - i.t0) + ' s</span>' : '') + '</li>'; }).join('');
  var corr = i.evidence.filter(function (e) { return e.src !== i.rname; });
  var ev = i.evidence.map(function (e) { return '<div class="evr' + (e.src === i.rname ? '' : ' cor') + '"><b>' + (e.src === i.rname ? 'Own sensors' : e.src) + '</b> ' + e.txt + '</div>'; }).join('') || '<div class="small">' + (i.kind === 'stranded' ? 'Movement history: stopped ' + (alive ? Math.round(r.stillT) : '–') + ' s · status ' + (alive && r.conn ? 'connected' : 'not sharing') + ' · cause: ' + (i.cause || 'unknown') : 'none') + '</div>';
  var gridRec = i.grid ? (i.kind === 'interference' ? 'Suspected physical interference · confidence ' + Math.round(i.conf * 100) + '% · ' + corr.length + ' corroboration(s)' : 'Stranded robot · segment ' + (i.blockedEdge && i.stage !== 'resolved' ? 'blocked (' + LW.coord.edgeLabel(i.blockedEdge) + ')' : i.stage === 'resolved' ? 'reopened' : 'not blocked')) + (i.warned != null ? ' · ' + i.warned + ' robot(s) warned' : '') : '<span class="bad">No Grid record (protocol OFF)</span>';
  var co = i.company.notified ? (i.company.ack ? '✓ ' + i.coName + ' acknowledged' + (i.company.result ? ' · ' + i.company.result : ' · diagnosing') : i.coName + ' notified, not acknowledged yet') : '<span class="bad">' + i.coName + ' not told yet</span>';
  return '<div class="incd"><div class="mt">' + k.icon + ' ' + k.name + '</div>' +
    '<div class="irow"><span>Robot</span>' + i.rname + (alive ? '' : ' (removed)') + '</div><div class="irow"><span>Where</span>' + i.where + ' · <b id="incDist"></b></div>' +
    '<div class="irow"><span>Robot sensors</span><div>' + ev + '</div></div>' +
    '<div class="irow"><span>Grid record</span>' + gridRec + '</div>' +
    '<div class="irow"><span>Company</span>' + co + '</div>' +
    '<ol class="steps tl">' + tl + '</ol>' +
    '<div class="acts"><button class="ib" data-ia="go" data-id="' + i.id + '">📍 Locate / investigate</button>' + (alive ? '<button class="ib" data-ia="robot" data-id="' + i.id + '">🔍 Open robot panel</button>' : '') +
    '<button class="ib red" data-near="1" data-ia="escalate" data-id="' + i.id + '">🚨 Escalate to recovery</button><button class="ib green" data-near="1" data-ia="verify" data-id="' + i.id + '">✅ Verify area safe</button></div>' +
    (LW.incReply ? '<div class="reply ' + LW.incReply.v + '"><div class="verdict">' + LW.incReply.h + '</div>' + LW.incReply.t + '</div>' : '') + '</div>';
}
function wireInspHud() {
  var hud = $('alertBox'), mb = $('missionBody'); if (!hud || hud._wired) return; hud._wired = true;
  var onAct = function (e) {
    if (e.target.closest('.alh')) { hud.classList.toggle('fold'); return; }
    var b = e.target.closest('button'); if (!b || b.disabled) return;
    if (b.id === 'tutSkip') { endTutorial(true); return; }
    if (b.dataset.pick) { LW.selInc = +b.dataset.pick; LW.incReply = null; renderIncCard(); return; }
    if (!b.dataset.ia) return;
    var id = +b.dataset.id, inc = incById(id); if (!inc) return;
    LW.selInc = id;
    if (b.dataset.ia === 'robot') { if (robots.indexOf(inc.robot) >= 0) selectRobot(inc.robot); return; }
    if (b.dataset.ia === 'go') { pickIncident(inc); cam.follow = true; }
    LW.incReply = incAct(id, b.dataset.ia);
    $('incBody')._sig = null; renderIncCard(); renderAlerts(); renderTop();
  };
  hud.addEventListener('click', onAct); mb.addEventListener('click', onAct);
}

/* ---------- mini-map (canvas, screen space) + incident markers (world space) ---------- */
var MM = { w: 270, h: 180, span: 2000 };
function hudOn() { return (mode === 'inspect' || mode === 'live') && view !== 'grid' && LW && CITY; }   // mini-map: Live Map only
function drawIncWorld() {
  if (!LW) return;
  if (mode !== 'inspect') {   // Sandbox / testing: plain rings as before
    liveIncidents().forEach(function (i) {
      if (!i.flow || i.stage === 'verified' || i.stage === 'resolved' || !i.grid) return;   // resolved incidents leave the map at once (kept in the history)
      var a = .5 + .5 * Math.sin(simT * 5), res = i.stage === 'resolved';
      ctx.strokeStyle = res ? 'rgba(21,128,61,.8)' : 'rgba(220,38,38,' + (.35 + .5 * a) + ')'; ctx.lineWidth = 4; ctx.setLineDash(res ? [8, 6] : []);
      ctx.beginPath(); ctx.arc(i.x, i.y, 46 + a * 8, 0, 7); ctx.stroke(); ctx.setLineDash([]);
    });
    return;
  }
  var k = Math.max(1, .55 / cam.z);
  markers().forEach(function (i) {
    var st = markerState(i), a = .5 + .5 * Math.sin(simT * 4 + i.id), col = st === 'new' ? '220,38,38' : st === 'verify' ? '22,163,74' : '217,119,6';
    ctx.save(); ctx.translate(i.x, i.y - 30 * k); ctx.scale(k, k);
    if (st !== 'onsite') { var gr = ctx.createRadialGradient ? ctx.createRadialGradient(0, 0, 2, 0, 0, 22 + 8 * a) : null; if (gr) { gr.addColorStop(0, 'rgba(' + col + ',.85)'); gr.addColorStop(1, 'rgba(' + col + ',0)'); ctx.fillStyle = gr; } else ctx.fillStyle = 'rgba(' + col + ',.4)'; ctx.beginPath(); ctx.arc(0, 0, 22 + 8 * a, 0, 7); ctx.fill(); }
    ctx.fillStyle = 'rgb(' + col + ')'; ctx.strokeStyle = '#fff'; ctx.lineWidth = 2.5; ctx.beginPath(); ctx.arc(0, 0, 8, 0, 7); ctx.fill(); ctx.stroke();
    if (st === 'onsite') { ctx.strokeStyle = 'rgb(' + col + ')'; ctx.lineWidth = 2; ctx.beginPath(); ctx.arc(0, 0, 14, 0, 7); ctx.stroke(); }
    if (st !== 'new' || LW.selInc === i.id) { var lab = st === 'new' ? (INC_KIND[i.kind] || { name: i.kind }).name : st === 'onsite' ? 'on site · investigating' : 'resolved · verify'; ctx.font = '800 10.5px -apple-system,sans-serif'; var w = ctx.measureText(lab).width + 12; ctx.fillStyle = 'rgba(17,24,39,.82)'; rr(-w / 2, -30, w, 16, 5); ctx.fill(); txt(lab, 0, -18.5, { s: 10.5, b: 1, a: 'center', c: '#fff' }); }
    if (LW.target === i.id) txt('📍', 0, -34, { s: 22, a: 'center' });
    ctx.restore();
  });
}
/* markers outside the view: small chips on the map edge with distance (closest four) */
function drawIncEdges() {
  if (mode !== 'inspect' || !LW) return;
  markers().map(function (i) { return { i: i, d: Math.hypot(i.x - player.x, i.y - player.y) }; }).sort(function (a, b) { return a.d - b.d; }).slice(0, 4).forEach(function (o) {
    var i = o.i, sx = (i.x - cam.cx) * cam.z + W / 2, sy = (i.y - cam.cy) * cam.z + H / 2; if (sx > 0 && sx < W && sy > 0 && sy < H) return;
    var ex = Math.max(60, Math.min(W - 60, sx)), ey = Math.max(30, Math.min(H - 30, sy)), st = markerState(i), col = st === 'new' ? '#dc2626' : st === 'verify' ? '#15803d' : '#d97706';
    if (ex < MM.w + 30 && ey > H - MM.h - 30) ey = H - MM.h - 34;   // keep clear of the mini-map
    ctx.fillStyle = col; rr(ex - 50, ey - 12, 100, 24, 9); ctx.fill(); txt('⚠ ' + Math.round(o.d / 30) + ' m ' + dirWord(i.x - player.x, i.y - player.y).split(' ')[0], ex, ey + 4.5, { s: 12, b: 1, a: 'center', c: '#fff' });
  });
}
function drawMiniMap() {
  if (!hudOn()) return;
  var x0 = 12, y0 = H - MM.h - 12, s = MM.w / MM.span, cx = player.x, cy = player.y;
  var X = function (wx) { return x0 + MM.w / 2 + (wx - cx) * s; }, Y = function (wy) { return y0 + MM.h / 2 + (wy - cy) * s; };
  ctx.save(); rr(x0, y0, MM.w, MM.h, 12); ctx.fillStyle = '#dfe3ea'; ctx.fill(); ctx.clip();
  CITY.roads.forEach(function (r) {
    ctx.fillStyle = r.type === 'main' ? '#4b5563' : '#6b7280';
    if (r.axis === 'x') ctx.fillRect(X(-200), Y(r.a), (g.WW + 400) * s, (r.b - r.a) * s); else ctx.fillRect(X(r.a), Y(r.lo), (r.b - r.a) * s, (r.hi - r.lo) * s);
  });
  CITY.zebras.forEach(function (z) { ctx.fillStyle = '#f8fafc'; ctx.fillRect(X(z.x), Y(z.y), Math.max(2, z.w * s), Math.max(2, z.h * s)); });
  LW.B.forEach(function (b) { ctx.fillStyle = isStore(b) ? '#f59e0b' : b.door ? '#cbb89a' : '#b8ad99'; ctx.fillRect(X(b.x0) + .5, Y(b.y0) + .5, Math.max(1, (b.x1 - b.x0) * s - 1), Math.max(1, (b.y1 - b.y0) * s - 1)); });
  ctx.font = '700 9.5px -apple-system,sans-serif'; ctx.fillStyle = '#fff'; ctx.textAlign = 'center';
  CITY.roads.forEach(function (r) { if (r.axis === 'x') { var ty = Y((r.a + r.b) / 2) + 3; if (ty > y0 + 8 && ty < y0 + MM.h - 4) ctx.fillText(r.name.split(' (')[0], x0 + MM.w / 2, ty); } else { var tx = X((r.a + r.b) / 2); if (tx > x0 + 10 && tx < x0 + MM.w - 10) { ctx.save(); ctx.translate(tx + 3, y0 + 40); ctx.rotate(Math.PI / 2); ctx.fillText(r.name.split(' (')[0], 0, 0); ctx.restore(); } } });
  robots.forEach(function (r) { if (!r.fleet || r.delay > 0 || r.status === 'done') return; ctx.fillStyle = r.col; ctx.fillRect(X(r.x) - 2.5, Y(r.y) - 2.5, 5, 5); });
  ctx.restore();
  // incidents (inside or pointing from the edge)
  liveIncidents().forEach(function (i) {
    var mst = markerState(i); if (!mst) return;
    var px = X(i.x), py = Y(i.y), inside = px > x0 + 6 && px < x0 + MM.w - 6 && py > y0 + 6 && py < y0 + MM.h - 6;
    var col = mst === 'new' ? '#dc2626' : mst === 'verify' ? '#15803d' : '#d97706';
    if (inside) { ctx.fillStyle = col; ctx.beginPath(); ctx.arc(px, py, 5 + 2 * Math.sin(simT * 6), 0, 7); ctx.fill(); ctx.strokeStyle = '#fff'; ctx.lineWidth = 1.5; ctx.stroke(); }
    else { var a = Math.atan2(py - (y0 + MM.h / 2), px - (x0 + MM.w / 2)), ex = Math.max(x0 + 9, Math.min(x0 + MM.w - 9, px)), ey = Math.max(y0 + 9, Math.min(y0 + MM.h - 9, py));
      ctx.save(); ctx.translate(ex, ey); ctx.rotate(a); ctx.fillStyle = col; ctx.beginPath(); ctx.moveTo(8, 0); ctx.lineTo(-5, -6); ctx.lineTo(-5, 6); ctx.fill(); ctx.restore(); }
  });
  // the inspector: position + facing
  var fx = player.fx || 1, fy = player.fy || 0, a0 = Math.atan2(fy, fx), pcx = x0 + MM.w / 2, pcy = y0 + MM.h / 2;
  ctx.save(); ctx.translate(pcx, pcy); ctx.rotate(a0); ctx.fillStyle = 'rgba(13,148,136,.25)'; ctx.beginPath(); ctx.moveTo(0, 0); ctx.arc(0, 0, 26, -.5, .5); ctx.fill();
  ctx.fillStyle = '#111827'; ctx.strokeStyle = '#fff'; ctx.lineWidth = 2; ctx.beginPath(); ctx.moveTo(9, 0); ctx.lineTo(-6, -6); ctx.lineTo(-3, 0); ctx.lineTo(-6, 6); ctx.closePath(); ctx.fill(); ctx.stroke(); ctx.restore();
  ctx.strokeStyle = 'rgba(17,24,39,.6)'; ctx.lineWidth = 2; rr(x0, y0, MM.w, MM.h, 12); ctx.stroke();
  ctx.fillStyle = 'rgba(17,24,39,.78)'; rr(x0 + 6, y0 + 6, 66, 18, 6); ctx.fill(); txt('MINI-MAP', x0 + 39, y0 + 19, { s: 10, b: 1, a: 'center', c: '#7ef0d4' });
  txt('N ↑', x0 + MM.w - 18, y0 + 18, { s: 10.5, b: 1, a: 'center', c: '#111827' });
}
