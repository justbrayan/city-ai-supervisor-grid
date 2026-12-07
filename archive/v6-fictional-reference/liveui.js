/* Shanghai Trust Protocol v6 — live-mode UI glue: modes, sandbox toolbar (Deploy Robots / Deploy People /
 * Events / Reset), placement mode, events panel, scripted demos, map clicks, popover.
 * Rule learned from bug #2: never rebuild interactive controls on a timer (it swallows clicks).
 */
var SBX = { co: 'M', n: 1, dest: 'auto', pn: 10, events: true, map: 'real' };   // the real West Nanjing Rd map is the default (2026-11-30)
var EV_CATS = [['🚶 Pedestrian events', ['crowd']], ['🚦 Traffic and congestion', ['congest', 'converge', 'demand']], ['🤖 Robot malfunctions', ['disconnect', 'stuck', 'rogue', 'motor']], ['⚠️ Physical interference', ['interference']], ['🚧 Environmental obstacles', ['obstacle']]];

/* Free Roam (mode 'live') = the ONE city. Live Map: walk with WASD. Protocol Grid: the City Grid operator view
 * (operator.js: robot reports only). Sandbox Settings: a collapsible panel under the map (SBX.open). */
function opView() { return mode === 'live' && view === 'grid'; }   // the operator works in the Protocol Grid view, on either map
function setBodyMode() {
  document.body.classList.toggle('live', isLive());
  document.body.classList.toggle('sb', mode === 'live' && !!SBX.open);   // Deploy Robots / People / Events / Reset only while Sandbox Settings are open
  document.body.classList.toggle('ins', mode === 'inspect');
  document.body.classList.toggle('pt', mode === 'test');
  document.body.classList.toggle('opv', opView());
  document.body.classList.toggle('real', mode === 'live' && typeof REAL !== 'undefined' && REAL.on);
  document.querySelectorAll('#viewSeg button').forEach(function (x) { x.classList.toggle('on', x.dataset.v === view); });
  document.querySelectorAll('#modeSeg button').forEach(function (x) { x.classList.toggle('on', x.dataset.m === mode); });
  var mt = $('misTitle'); if (mt) mt.textContent = mode === 'live' ? (view === 'grid' ? '🛰 Protocol Grid · operator' : '🚶 Free Roam') : mode === 'inspect' ? '🕵 Scripted scene' : mode === 'test' ? '🧪 Protocol test' : '';
  renderProtoBtn(); renderLvSeg(); renderToolbar();
}
/* switching Live Map ↔ Protocol Grid never touches the simulation; only panels and the popup change */
function onViewChange() {
  if (!LW) return;
  if (OPS.ctl && view !== 'grid') { opReturn(OPS.ctl); toast('Manual control ended: switch to the Protocol Grid to drive robots.'); }
  setBodyMode(); renderLivePanel(true); LW.panelFor = null; renderInspPanel();
  if (opView()) intro('grid');
}
function renderProtoBtn() {
  var b = $('protoBtn'); if (!b) return;
  if (isLive() && LW) { b.disabled = false; b.title = ''; b.className = 'protoBtn ' + (LW.on ? 'on' : 'off'); b.textContent = LW.on ? '🛰 Protocol: ON' : '⛔ Protocol: OFF'; }
  else { b.disabled = true; b.className = 'protoBtn dis'; b.textContent = 'Protocol'; }
}
function renderToolbar() {
  var t = $('tRobots'); if (!t) return;
  var placing = !!(LW && LW.place === 'robot');
  t.classList.toggle('on', placing); t.textContent = placing ? '✓ Placing robots… (Esc to finish)' : '🤖 Deploy Robots';
  $('tEvents').classList.toggle('on', SBX.events);
  var chip = $('placeChip'); if (chip) { chip.classList.toggle('show', placing); chip.textContent = '🤖 Click a highlighted store or restaurant to deploy a robot · Esc to finish'; }
}
function enterInspect(id) {   // no id: tutorial, then the continuous shift. An id runs a scripted assignment (kept for tests / Protocol Testing).
  mode = 'inspect'; hidePop(); EV.on = false; EV.active = []; EV.done = []; if (LW) LW.place = null; PTS.run = null;
  if (id) { TUT = null; CONT.on = false; startMission(id); } else startTutorial();
  setBodyMode(); renderLivePanel(true);
}
function enterOperator(seed) { enterLive(seed, true); if (view !== 'grid') { switchView('grid'); } }   // kept for tests: Free Roam in the Protocol Grid view
function enterRoam(seed) { enterLive(seed, true); if (view === 'grid') switchView('ped'); }
function enterLive(seed, quiet) {
  mode = 'live'; MS = null; TUT = null; PTS.run = null; hidePop(); if (I) abortIncident();
  loadLive({ protocol: true, seed: seed }); LW.cycle = true; LW.place = null;
  seedFleet(); startShift(); CONT.on = SBX.deliv !== false; EV.rate = SBX.rate != null ? SBX.rate : 50; EV.next = 30;   // restaurants keep delivering; random events on
  if (SBX.map === 'real' && realAvailable()) realInit();   // the Map switch: real West Nanjing Rd (default) or the fictional district
  setBodyMode(); renderLivePanel(true); renderMission();
  if (!quiet) intro(view === 'grid' ? 'grid' : 'roam');
}
function renderLivePanel(full) {
  var el = $('livePanel'); if (!el) return;
  if (!isLive()) { el.innerHTML = ''; return; }
  if (mode === 'test') { renderTestPanel(el); return; }
  if (mode === 'inspect' && !MS) {
    var tut = TUT && !TUT.done;
    el.innerHTML = '<div class="lp"><div class="lprow"><span class="sblab">' + (tut ? 'Tutorial' : 'Inspector shift') + '</span>' +
      (tut ? '<span class="small">Step ' + (TUT.i + 1) + ' of ' + TUT_STEPS.length + ': ' + TUT_STEPS[TUT.i].title + '</span><button class="tbtn2" id="tutSkip">⏭ Skip tutorial, start the shift</button>' :
        '<label class="small"><input type="checkbox" id="shiftEv" ' + (EV.on ? 'checked' : '') + '> Random incidents across the city</label><span class="small">Deliveries keep coming from restaurants. Switch the protocol any time: the city and the incidents stay the same, only the response changes.</span>') +
      '<button class="tbtn2" id="tutRestart">↻ Restart tutorial</button></div></div>';
    return;
  }
  if (mode === 'inspect') {
    el.innerHTML = '<div class="lp"><div class="lprow"><span class="sblab">Assignments</span>' + MISSIONS.filter(function (m) { return m.id === 'A' || m.id === 'B'; }).map(function (m) { return '<button class="opt ' + (MS && MS.m.id === m.id ? 'on' : '') + '" data-mis="' + m.id + '">' + (MRES[m.id] ? '✓ ' : '') + m.title + '<span class="tag">ACTIVE</span></button>'; }).join('') +
      '<button class="tbtnTop" id="misRestart">↻ Restart assignment</button></div><div class="small" style="margin-top:6px">A and B start from identical conditions (same robots, same seed) so you can compare the street without and with the protocol.</div></div>';
    return;
  }
  var grid = view === 'grid', real = typeof REAL !== 'undefined' && REAL.on;
  var mapRow = realAvailable() ? '<div class="lprow"><span class="sblab">🗺 Map</span><button class="opt' + (real ? ' on' : '') + '" data-map="real">West Nanjing Rd (real)</button><button class="opt' + (real ? '' : ' on') + '" data-map="fict">Fictional district</button>' +
    '<label class="small">🚶 Your speed <select id="pSpeed">' + [[.5, 'Slow'], [1, 'Normal'], [2, 'Fast'], [3.5, 'Very fast']].map(function (o) { return '<option value="' + o[0] + '"' + ((SBX.pspeed || 1) === o[0] ? ' selected' : '') + '>' + o[1] + '</option>'; }).join('') + '</select></label>' + '</div>' : '';
  if (real) {
    el.innerHTML = '<div class="lp frbar">' + mapRow + '<div class="lprow"><button class="tbtn2' + (SBX.open ? ' on' : '') + '" id="sbxTog">⚙ Sandbox Settings ' + (SBX.open ? '▴' : '▾') + '</button><span class="small">' + (grid ? '🛰 Protocol Grid: you are the City Grid operator. You see only what robots report.' : '🚶 Live Map: walk with WASD; click a robot to follow its route.') + '</span></div></div>' + (grid ? opPanelHTML() : '') +
      (SBX.open ? '<div class="lp" id="evPanel"><div class="lprow"><span class="sblab">⚙ Simulation</span><label class="small"><input type="checkbox" id="delivOn" ' + (SBX.deliv !== false ? 'checked' : '') + '> Restaurant deliveries</label><label class="small">Traffic <select id="traffic">' + [[30, 1.4, 'Light'], [60, .7, 'Normal'], [90, .4, 'Heavy']].map(function (o) { return '<option value="' + o[0] + '|' + o[1] + '"' + (REAL_DIMS.cars === o[0] ? ' selected' : '') + '>' + o[2] + '</option>'; }).join('') + '</select></label></div>' +
        '<div class="lprow"><span class="sblab">➕ Add to the city</span><label class="small">People <input type="number" id="nPeople" min="1" max="50" value="' + (SBX.np || 20) + '" style="width:56px"></label><button class="tbtn2" data-real="spawn">👥 Spawn People</button>' +
        '<label class="small">Robots <input type="number" id="nRobots" min="1" max="10" value="' + (SBX.nr || 4) + '" style="width:48px"></label><select id="rCo"><option value="mixed">Both companies</option><option value="M">Meituan</option><option value="E">Ele.me</option></select><button class="tbtn2" data-real="dispatch">🤖 Dispatch Robots</button>' +
        '<button class="tbtn2" data-real="interfere">⚠️ Physical Interference</button></div>' +
        '<div class="lprow"><span class="sblab">📍 Click to place</span><button class="tbtn2' + (SBX.placeReal === 'robot' ? ' on' : '') + '" data-real="placeR">🤖 Robot at a restaurant</button><button class="tbtn2' + (SBX.placeReal === 'people' ? ' on' : '') + '" data-real="placeP">👥 People on a sidewalk</button><span class="small">' + (SBX.placeReal ? 'Click the Live Map (company / number of people from the row above). Click the button again to stop.' : '') + '</span></div>' +
        '<div class="lprow"><span class="sblab">👥 People</span><label class="small">Activity <select id="pedLevel">' + Object.keys(RPED.levels).map(function (k) { return '<option value="' + k + '"' + (RPED.level === k ? ' selected' : '') + '>' + RPED.label[k] + '</option>'; }).join('') + '</select></label><button class="tbtn2" data-real="people">👥 +20 people near you</button><button class="tbtn2" data-real="robot">🤖 Dispatch from the restaurant nearest you</button></div>' +
        '<div class="lprow"><span class="sblab">⚡ Events</span><button class="tbtn2" data-real="block">🚧 Van blocks a sidewalk</button><button class="tbtn2" data-real="crowd">👥 Crowd on a food street</button><button class="tbtn2" data-real="clear">Clear obstacles</button></div></div>' : '');
    if (grid) { OPS.key = ''; opRefresh(); }   /* operator incident cards: the same panel on every map */
    return;
  }
  el.innerHTML = '<div class="lp frbar">' + mapRow + '<div class="lprow"><button class="tbtn2' + (SBX.open ? ' on' : '') + '" id="sbxTog" aria-expanded="' + !!SBX.open + '">⚙ Sandbox Settings ' + (SBX.open ? '▴' : '▾') + '</button>' +
    '<span class="small">' + (grid ? '🛰 Protocol Grid: you are the City Grid operator. You see only what robots report.' : '🚶 Live Map: walk with WASD. Switch to 🛰 Protocol Grid to supervise robots and incidents.') + '</span></div></div>' +
    (grid ? opPanelHTML() : '') +
    (SBX.open ? '<div class="lp" id="evPanel">' +
      '<div class="lprow"><span class="sblab">⚙ Simulation</span><label class="small"><input type="checkbox" id="delivOn" ' + (CONT.on ? 'checked' : '') + '> Restaurant deliveries</label>' +
      '<span class="small">Use 🤖 Deploy Robots / 👥 Deploy People / ↺ Reset above the panel.</span><span class="small" id="sbCounts"></span></div>' +
      '<div class="lprow"><span class="sblab">⚡ Events</span><label class="small"><input type="checkbox" id="evOn" ' + (EV.on ? 'checked' : '') + '> Random events</label>' +
      '<label class="small">Chance per check <input type="range" id="evRate" min="0" max="100" step="10" value="' + EV.rate + '"> <b id="evRateV">' + EV.rate + '%</b></label><span class="small">(checks every 20–35 s, max one random event at a time)</span></div>' +
      '<div class="lprow evcats">' + EV_CATS.map(function (c, ci) { return '<details class="evcat"' + (ci === 0 ? ' open' : '') + '><summary>' + c[0] + '</summary>' + c[1].map(function (k) { return '<div class="evrow"><label title="' + EVT[k].desc + '"><input type="checkbox" data-ek="' + k + '" ' + (EV.enabled[k] ? 'checked' : '') + '> ' + EVT[k].label + '</label><button class="tbtn2" data-fire="' + k + '" title="' + EVT[k].desc + '">▶ Trigger</button></div>'; }).join('') + '</details>'; }).join('') + '</div>' +
      '<div class="lprow" id="evLists"></div></div>' : '');
  if (grid) { OPS.key = ''; opRefresh(); }
  renderLiveLists();
}
function renderLiveLists() {
  if (mode !== 'live' || !LW) return;
  var c = $('sbCounts'); if (c) c.textContent = ' · Robots ' + robots.filter(function (r) { return r.fleet && r.status !== 'done'; }).length + '/' + LIM.robots + ' · People ' + peds.length + '/' + LIM.peds;
  var l = $('evLists'); if (!l) return;
  var html = '<div><b class="small">Active events</b> ' + (EV.active.length ? EV.active.map(function (e) { return '<span class="evt on">' + (e.random ? '🎲 ' : '👆 ') + e.label + ' · ' + e.res.where + '</span>'; }).join('') : '<span class="small">none</span>') + '</div>' +
    '<div><b class="small">Completed</b> ' + (EV.done.length ? EV.done.slice(0, 6).map(function (e) { return '<span class="evt">' + e.label + ' (' + fmt(e.at) + ')</span>'; }).join('') : '<span class="small">none</span>') + '</div>';
  if (l.innerHTML !== html) l.innerHTML = html;
}

/* ---------- Deploy Robots: placement mode ---------- */
function startPlacing() { if (mode !== 'live' || !LW) return; LW.place = LW.place === 'robot' ? null : 'robot'; hidePop(); if (view === 'grid') { switchView('ped'); document.querySelectorAll('#viewSeg button').forEach(function (b) { b.classList.toggle('on', b.dataset.v === 'ped'); }); } renderToolbar(); }
function stopPlacing() { if (LW) LW.place = null; hidePop(); renderToolbar(); }
function storeMenu(b) {   // {head, items} for a building in placement mode: only stores/restaurants offer robots
  if (!isStore(b)) return { head: '<b>' + (KIND_ICON[b.kind] || '🏢') + ' ' + b.name + '</b><div class="small">Robots only start at stores and restaurants (highlighted).</div>', items: [] };
  var dests = LW.B.filter(function (x) { return x.door && x !== b; });
  var head = '<b>' + (KIND_ICON[b.kind] || '') + ' ' + b.name + '</b><div class="small" style="margin:4px 0">How many <select id="popN">' + [1, 2, 3, 4].map(function (n) { return '<option ' + (SBX.n === n ? 'selected' : '') + '>' + n + '</option>'; }).join('') + '</select> → <select id="popDest" style="max-width:150px"><option value="auto">any building (random)</option>' +
    dests.map(function (x) { return '<option value="' + x.i + '" ' + (String(SBX.dest) === String(x.i) ? 'selected' : '') + '>' + x.name + '</option>'; }).join('') + '</select></div><div class="small">Choose the company to deploy:</div>';
  return { head: head, items: [['🟨 Deploy Meituan', function () { readPop(); doDeploy(b, 'M'); }], ['🟦 Deploy Ele.me', function () { readPop(); doDeploy(b, 'E'); }]] };
}
function readPop() { var n = $('popN'), d = $('popDest'); if (n && n.value) SBX.n = +n.value; if (d && d.value) SBX.dest = d.value; }
function doDeploy(b, co) {
  if (!isStore(b)) { toast('Robots only start at stores and restaurants.'); return []; }
  var to = SBX.dest === 'auto' ? null : LW.B[+SBX.dest];
  if (to === b) { toast('Pick a different destination than the start building.'); return []; }
  var out = [], D = LW.B.filter(function (x) { return x.door && x !== b; });
  for (var i = 0; i < SBX.n; i++) {   // restaurants use an available (docked) robot first, then add a new one
    var o = orderNew(b, co, to || D[Math.floor(Math.random() * D.length)], { manual: true }), r = o && robots.filter(function (q) { return q.order === o; })[0];
    if (!r) { if (o && o.heldWhy) toast('⏸ ' + b.name + ' holds the order: route congested (' + o.heldWhy + '). It goes out when a safe route exists.'); break; }
    if (r.life === 'delivering' && Math.hypot(r.x - b.dx, r.y - b.dy) < 30) r.delay = i * 2.2; out.push(r);
  }
  if (out.length) { GRID.emit('EVENT', 'Sandbox: ' + out.length + ' ' + COMPANY[co].name + ' robot(s) dispatched from ' + b.name + '.', null, { kind: 'event' }); toast('✓ ' + out.length + ' ' + COMPANY[co].name + ' robot(s) dispatched from ' + b.name.split(' ')[0] + '. Click another store, or Esc to finish.'); }
  renderLiveLists(); return out;
}

/* ---------- Deploy People: n people spread over valid spots across the city ---------- */
function peopleSpots() {
  var spots = [];
  LW.B.forEach(function (b) { if (b.door) spots.push({ w: CITY.walk[b.walk], u: b.cx }); });
  Object.keys(LW.G.nodes).forEach(function (id) { var n = LW.G.nodes[id]; if (n.junction) { spots.push({ w: CITY.walk[n.hw], u: n.x }); if (n.vw) spots.push({ w: CITY.walk[n.vw], u: n.y + (n.y > 0 && n.y < g.y0 ? -80 : 80) }); } });
  return spots;
}
function deployPeople(n) {
  n = Math.max(0, Math.min(n, LIM.peds - peds.length)); if (!n) { toast('People limit reached (' + LIM.peds + ').'); return 0; }
  var spots = peopleSpots(), made = 0, used = {};
  for (var i = 0; i < n * 4 && made < n; i++) {
    var k = Math.floor(Math.random() * spots.length), sp = spots[k];
    if (used[k] >= 2) continue;   // spread out: at most two per spot
    if (placePed(sp.w, sp.u)) { made++; used[k] = (used[k] || 0) + 1; }
  }
  GRID.emit('EVENT', 'Sandbox: ' + made + ' pedestrians added at entrances and corners across the city.', null, { kind: 'event' });
  toast('✓ ' + made + ' pedestrians added across the city'); renderLiveLists();
  return made;
}
function peopleMenu() {
  var r = $('tPeople').getBoundingClientRect(), st = $('stage').getBoundingClientRect();
  var p = $('pop'); p.innerHTML = '<b>👥 Deploy people</b><div class="small" style="margin:4px 0">They appear at building entrances and street corners all over the map.</div><label class="small">How many <select id="popPN">' + [5, 10, 20, 40].map(function (v) { return '<option ' + (SBX.pn === v ? 'selected' : '') + '>' + v + '</option>'; }).join('') + '</select></label>';
  var go2 = document.createElement('button'); go2.className = 'btn pri'; go2.textContent = '✓ Spawn people'; go2._fn = function () { var s2 = $('popPN'); SBX.pn = +(s2 && s2.value || SBX.pn); deployPeople(SBX.pn); }; p.appendChild(go2);
  var c = document.createElement('button'); c.className = 'btn'; c.textContent = '✕ Close'; c._fn = function () {}; p.appendChild(c);
  p.style.left = Math.max(8, Math.min(st.width - 250, r.left - st.left)) + 'px'; p.style.top = Math.max(8, Math.min(st.height - 200, r.top - st.top - 190)) + 'px'; p.classList.add('show');
}

/* one delegated handler per panel: survives re-renders */
function wireLivePanel() {
  var el = $('livePanel'); if (!el || el._wired) return; el._wired = true;
  el.addEventListener('click', function (e) {
    var b = e.target.closest('button'); if (!b || b.disabled) return;
    if (b.dataset.mis) { enterInspect(b.dataset.mis); return; }
    if (b.id === 'tutSkip') { endTutorial(true); return; }
    if (b.id === 'tutRestart') { enterInspect(); return; }
    if (b.dataset.ptmap) { ptSetMap(b.dataset.ptmap); return; }
    if (b.dataset.pt) { ptPick(b.dataset.pt); return; }
    if (b.dataset.op) { opIncAct(+b.dataset.inc, b.dataset.op); return; }
    if (b.id === 'ptGo') { ptGo(); return; }
    if (b.id === 'ptStop') { ptAbort(); return; }
    if (b.id === 'misRestart' && MS) { enterInspect(MS.m.id); return; }
    if (b.dataset.fire) { fireEvent(b.dataset.fire, false); renderLiveLists(); return; }
    if (b.dataset.map) { var want = b.dataset.map; if ((want === 'real') !== !!(typeof REAL !== 'undefined' && REAL.on)) { SBX.map = want; var on0 = LW ? LW.on : true; enterLive(undefined, true); if (!on0) setProtocol(false); renderProtoBtn(); if (want === 'real') fitMap(); } return; }
    if (b.dataset.real === 'spawn') { var np = Math.max(1, Math.min(50, +($('nPeople').value) || 1)); SBX.np = np; toast('✓ ' + realSpawnMany(np) + ' people added across the city'); return; }
    if (b.dataset.real === 'dispatch') { var nr = Math.max(1, Math.min(10, +($('nRobots').value) || 1)); SBX.nr = nr; var got = realDispatchMany(nr, $('rCo').value); toast(got.length ? '✓ ' + got.length + ' robot(s) dispatched from ' + got.map(function (r) { return r.storeCode; }).join(', ') : 'No robot could be dispatched (fleet limit 24 or no free route).'); return; }
    if (b.dataset.real === 'placeR' || b.dataset.real === 'placeP') { var want = b.dataset.real === 'placeR' ? 'robot' : 'people'; SBX.placeReal = SBX.placeReal === want ? null : want; SBX.np = Math.max(1, Math.min(50, +($('nPeople').value) || 5)); SBX.rco = $('rCo').value; if (SBX.placeReal && view === 'grid') switchView('ped'); renderLivePanel(true); return; }
    if (b.dataset.real === 'interfere') { var ev = fireEvent('interference', false); toast(ev ? '⚠️ ' + ev.res.where + ' knocked over' : 'No moving robot to knock over right now.'); return; }
    if (b.dataset.real) { var rk = b.dataset.real; if (rk === 'block') realBlock(); else if (rk === 'crowd') realCrowd(); else if (rk === 'people') toast('✓ ' + realPeopleHere(20) + ' people start walking near you'); else if (rk === 'robot') { var rr0 = realRobotHere(); toast(rr0 ? '✓ ' + rr0.label + ' dispatched from ' + rr0.depotName : 'No robot available right now (fleet limit or no route).'); } else { REAL.obst = []; } return; }
    if (b.id === 'sbxTog') { SBX.open = !SBX.open; if (!SBX.open) { stopPlacing(); SBX.placeReal = null; } setBodyMode(); renderLivePanel(true); if (SBX.open) intro('sandbox'); return; }
  });
  el.addEventListener('change', function (e) {
    var t = e.target;
    if (t.id === 'ptCfg') { PTS.cfg = t.value; var gb = $('ptGo'); if (gb) gb.disabled = !PTS.cfg; var ps = $('ptStat'); if (ps) ps.textContent = ptStatusText(); return; }
    if (t.id === 'pSpeed') { SBX.pspeed = +t.value; return; }
    if (t.id === 'traffic') { var tv = t.value.split('|'); REAL_DIMS.cars = +tv[0]; REAL_DIMS.carEvery = +tv[1]; return; }
    if (t.id === 'pedLevel') { RPED.level = t.value; return; }
    if (t.id === 'delivOn') { SBX.deliv = t.checked; CONT.on = t.checked; return; }
    if (t.id === 'shiftEv') { EV.on = t.checked; if (EV.on) EV.next = Math.min(EV.next, 10); }
    else if (t.id === 'evOn') { EV.on = t.checked; if (EV.on) EV.next = Math.min(EV.next, 8); }
    else if (t.dataset && t.dataset.ek) EV.enabled[t.dataset.ek] = t.checked ? 1 : 0;
  });
  el.addEventListener('input', function (e) { if (e.target.id === 'evRate') { EV.rate = SBX.rate = +e.target.value; $('evRateV').textContent = EV.rate + '%'; } });
  var ib = $('inspBody');
  ib.addEventListener('click', function (e) { var b = e.target.closest('button'); if (b && b.dataset.a && !b.disabled) inspAct(b.dataset.a); });
  ib.addEventListener('change', function (e) { if (e.target.id === 'svTog') { LW.sensorOpen = e.target.checked; renderInspPanel(); } });
  $('pop').addEventListener('click', function (e) { var b = e.target.closest('button'); if (b && b._fn) { b._fn(); hidePop(); } });
  $('tRobots').onclick = function () { startPlacing(); cv.focus({preventScroll:true}); };
  $('tPeople').onclick = function () { stopPlacing(); peopleMenu(); };
  $('tEvents').onclick = function () { SBX.events = !SBX.events; var p = $('evPanel'); if (p) p.classList.toggle('hidden', !SBX.events); renderToolbar(); };
  $('tReset').onclick = function () { var on = LW.on; enterLive(undefined, true); if (!on) setProtocol(false); renderProtoBtn(); toast('↺ City reset: fresh robots, people and orders.'); };
  $('guideBtn').onclick = function () { openGuide(); };
  $('helpTop').onclick = function () { intro(mode === 'test' ? 'test' : opView() ? 'grid' : SBX.open ? 'sandbox' : 'roam', true); };
  wireIntro();
  wireInspHud();
  $('inspClose').onclick = closeInspPopup;
}

/* ---------- map clicks: select / inspect, or place in placement mode. Clicking never moves the inspector. ---------- */
function spotAt(x, y) {
  var b = bldAt(x, y); if (b) return { kind: isStore(b) ? 'store' : 'bld', b: b, x: x, y: y };
  var c = crossAt(x, y); if (c) return { kind: 'cross', c: c, x: x, y: y };
  if (cityRoadAt(x, y)) return { kind: 'road', x: x, y: y };
  return { kind: walkAt(x, y) ? 'walk' : 'city', x: x, y: y };
}
function liveHover(x, y) {
  if (!LW) return;
  var h = mode === 'live' && LW.place === 'robot' && view !== 'grid' ? spotAt(x, y) : null;
  LW.hover = h && h.b ? h : null;
  cv.style.cursor = (LW.hover && isStore(LW.hover.b)) || robots.some(function (r) { return Math.hypot(r.x - x, r.y - y) < 40; }) ? 'pointer' : LW.place ? 'crosshair' : 'grab';
}
function liveClick(x, y, sx, sy) {
  hidePop();
  if (opView() && !LW.place) { opClick(x, y); return; }
  if (typeof REAL !== 'undefined' && REAL.on) { realClick(x, y); return; }
  if (mode === 'inspect' && typeof markerAt === 'function') { var mk = markerAt(x, y); if (mk) { pickIncident(mk); return; } }
  var hit = null, bd = 40 * Math.max(1, .55 / cam.z);
  robots.forEach(function (r) { var d = Math.hypot(r.x - x, r.y - y); if (d < bd && !(r.delay > 0)) { bd = d; hit = r; } });
  if (hit && !LW.place) { if (hit.fleet) { selectRobot(hit); var hi = mode === 'inspect' && typeof markers === 'function' && markers().filter(function (i) { return i.robot === hit; })[0]; if (hi) pickIncident(hi); } else openQR(hit); return; }   // scripted v5 robots keep their QR phone
  if (LW.place === 'robot' && mode === 'live') {
    var b = bldAt(x, y);
    if (!b || !isStore(b)) { toast('Robots only start at stores and restaurants: click a highlighted building (Esc to finish).'); return; }
    var m = storeMenu(b); showPop(sx, sy, m.head, m.items); return;
  }
  if (view === 'grid') { toast('Protocol Grid: click a robot to inspect its coordination data. WASD / drag pans, wheel zooms.'); return; }
  var ph = null; peds.forEach(function (p) { if (Math.hypot(p.x - x, p.y - y) < p.r + 6) ph = p; });
  if (ph) { selectPed(ph); return; }
}
function showPop(sx, sy, head, items) {
  var p = $('pop'), rc = cv.getBoundingClientRect(), st = $('stage').getBoundingClientRect();
  p.innerHTML = head; items.forEach(function (it) { var b = document.createElement('button'); b.className = 'btn'; b.textContent = it[0]; b._fn = it[1]; p.appendChild(b); });
  var c = document.createElement('button'); c.className = 'btn'; c.textContent = '✕ Close'; c._fn = function () {}; p.appendChild(c);
  var left = rc.left - st.left + sx / W * rc.width, top = rc.top - st.top + sy / H * rc.height;
  p.style.left = Math.max(8, Math.min(left + 8, st.width - 250)) + 'px'; p.style.top = Math.max(8, Math.min(top + 8, st.height - 60 - items.length * 44 - 80)) + 'px'; p.classList.add('show');
}
function hidePop() { var p = $('pop'); if (p) p.classList.remove('show'); }
function liveTickUI() { renderProtoBtn(); if (!isLive()) return; renderMission(); refreshInsp(); renderConsole(); renderLiveLists(); renderAlerts(); renderIncCard(); ptRefresh(); opRefresh(); }

/* ---------- first-time instructions: "Don't show again" (remembered in this browser), ❓ Help reopens them ---------- */
var INTRO = {
  roam: ['🚶 Free Roam', ['One shared Shanghai district. Restaurants keep sending delivery robots; they return to a restaurant after each delivery.',
    'Walk with <b>WASD</b>. You are a spectator: you pass through people and robots and change nothing.',
    '<b>Protocol ON/OFF</b> (above the map) changes how robots coordinate. <b>Map view</b> switches between the street (🗺 Live Map) and the City Grid operator view (🛰 Protocol Grid). Neither restarts the city.',
    '<b>⚙ Sandbox Settings</b> under the map: deploy robots and people, trigger events, adjust the simulation.']],
  grid: ['🛰 Protocol Grid: you are the operator', ['You see only what registered robots have <b>reported</b>, each with a timestamp. Grey dashed sidewalks are unknown, not clear. People are never shown.',
    'A disconnected robot stays where it last reported ("?"): its condition is unknown.',
    'Click a robot or an incident. <b>Take Manual Control</b> of a stuck but responsive robot (WASD drives it, safety stops stay on); <b>Dispatch Recovery Personnel</b> for robots that are overturned, broken or offline.',
    'Request observations when the picture is incomplete. Resolved incidents move to the history below the map.']],
  sandbox: ['⚙ Sandbox Settings', ['🤖 <b>Deploy Robots</b>: click it, then a highlighted store or restaurant (an available robot there is used first).',
    '👥 <b>Deploy People</b>: they appear at entrances and corners across the city.',
    '⚡ <b>Events</b>: switch random events on or off, or trigger one now. ↺ <b>Reset</b> starts a fresh city.']],
  test: ['🧪 Protocol Testing', ['Pick one protocol, choose <b>Without</b> or <b>With</b>, then press <b>▶ Run Scenario</b>.',
    'Every run starts from identical conditions, so you can compare the two results.']]
};
function introHidden(k) { try { return localStorage.getItem('stp.intro.' + k) === '1'; } catch (e) { return false; } }
function introHide(k, on) { try { if (on) localStorage.setItem('stp.intro.' + k, '1'); else localStorage.removeItem('stp.intro.' + k); } catch (e) {} }
function intro(k, force) {
  var d = INTRO[k], el = $('introCard'); if (!d || !el) return;
  if (!force && (introHidden(k) || (INTRO_SEEN[k]))) return;
  INTRO_SEEN[k] = 1;
  el.innerHTML = '<div class="ich"><b>' + d[0] + '</b><button id="introX" title="Close">✕</button></div><ul>' + d[1].map(function (t) { return '<li>' + t + '</li>'; }).join('') + '</ul>' +
    '<div class="icf"><label class="small"><input type="checkbox" id="introNo" ' + (introHidden(k) ? 'checked' : '') + '> Don\'t show again</label><button class="btn pri" id="introOk">Got it</button></div>';
  el.dataset.k = k; el.classList.add('show');
}
var INTRO_SEEN = {};   // once per page visit, even without "Don't show again"
function closeIntro() { var el = $('introCard'); if (!el) return; var c = $('introNo'); if (c) introHide(el.dataset.k, c.checked); el.classList.remove('show'); try { cv.focus({ preventScroll: true }); } catch (e) {} }
function wireIntro() { var el = $('introCard'); if (!el || el._wired) return; el._wired = true; el.addEventListener('click', function (e) { var b = e.target.closest('button'); if (b && (b.id === 'introOk' || b.id === 'introX')) closeIntro(); }); }
