/* Shanghai Trust Protocol v6 — Protocol Grid view (map-style) + Live Map overlays + AI Decision Console.
 * Both views read the same simulation state; switching never changes the simulation.
 * The Protocol Grid shows robots and coordination data only: no individual pedestrians.
 */
var SEGC = { free: '#34a853', busy: '#f9ab00', congested: '#ea4335', blocked: '#3c4043' };

function drawGridView() {
  var G = g, live = !!LW, P = live ? protocolOn() : gridOn();
  if (live && CITY) { drawCity(true); lvl.obst.forEach(function (o) { if (!o.tmp) { ctx.fillStyle = '#e3e5e8'; ctx.fillRect(o.x, o.y, o.w, o.h); } }); }   // the same city, map style
  else { ctx.fillStyle = '#e8eaed'; ctx.fillRect(-G.CTX, -G.CTX, G.WW + 2 * G.CTX, G.WH + 2 * G.CTX); lvl.obst.forEach(function (o) { ctx.fillStyle = '#e3e5e8'; ctx.fillRect(o.x, o.y, o.w, o.h); }); }
  if (live && P) drawSegments();
  if (live && !P) { // OFF: the city sees nothing
    lvl.obst.forEach(function (o) { if (o.tmp) { ctx.fillStyle = 'rgba(60,64,67,.25)'; ctx.fillRect(o.x, o.y, o.w, o.h); } });
  }
  // robots
  robots.forEach(function (r) {
    if (r.delay > 0) return;
    var known = P && (!r.fleet || (LW && LW.coord.robot(r.id)));
    if (live && r.fleet && P) {
      var cr = LW.coord.robot(r.id);
      if (r.path.length && !r.outT) { // planned route
        ctx.strokeStyle = r.col; ctx.globalAlpha = .55; ctx.lineWidth = 6; ctx.lineCap = 'round'; ctx.beginPath(); ctx.moveTo(r.x, r.y); r.path.forEach(function (p) { ctx.lineTo(p.x, p.y); }); ctx.stroke(); ctx.globalAlpha = 1; ctx.lineCap = 'butt';
        var dp = r.path[r.path.length - 1]; ctx.fillStyle = r.col; ctx.beginPath(); ctx.arc(dp.x, dp.y, 7, 0, 7); ctx.fill();
      }
      if (r.oldPath && simT < r.oldPathT) { ctx.strokeStyle = '#9aa0a6'; ctx.setLineDash([6, 8]); ctx.lineWidth = 4; ctx.beginPath(); ctx.moveTo(r.x, r.y); r.oldPath.forEach(function (p) { ctx.lineTo(p.x, p.y); }); ctx.stroke(); ctx.setLineDash([]); }
      if (cr && cr.ins && cr.ins.cmd === 'hold' && cr.ins.hold) { var h = cr.ins.hold; ctx.strokeStyle = '#0d9488'; ctx.setLineDash([3, 5]); ctx.lineWidth = 3; ctx.beginPath(); ctx.moveTo(r.x, r.y); ctx.lineTo(h.x, h.y); ctx.stroke(); ctx.setLineDash([]); tag(h.x, h.y - 26, 'WAIT HERE', '#0d9488'); }
      var lost = cr && cr.lost;
      var kz = Math.max(1, .55 / cam.z);   // icons stay readable when zoomed out
      ctx.fillStyle = lost ? '#bdc1c6' : r.col; ctx.beginPath(); ctx.arc(r.x, r.y, 15 * kz, 0, 7); ctx.fill();
      ctx.lineWidth = 4 * kz; ctx.strokeStyle = lost ? '#5f6368' : (cr && !cr.compliant) ? '#d93025' : r.curIns ? '#0d9488' : '#fff'; if (lost) ctx.setLineDash([4, 4]); ctx.beginPath(); ctx.arc(r.x, r.y, 19 * kz, 0, 7); ctx.stroke(); ctx.setLineDash([]);
      if (LW.sel === r) { ctx.strokeStyle = '#7c3aed'; ctx.lineWidth = 3 * kz; ctx.setLineDash([6, 4]); ctx.beginPath(); ctx.arc(r.x, r.y, 30 * kz, 0, 7); ctx.stroke(); ctx.setLineDash([]); }
      var hd = heading(r); if (!lost && r.path.length) { ctx.fillStyle = '#202124'; ctx.beginPath(); ctx.moveTo(r.x + hd.x * 28, r.y + hd.y * 28); ctx.lineTo(r.x + hd.x * 18 - hd.y * 7, r.y + hd.y * 18 + hd.x * 7); ctx.lineTo(r.x + hd.x * 18 + hd.y * 7, r.y + hd.y * 18 - hd.x * 7); ctx.fill(); }
      var lb = r.name + (lost ? ' · NO SIGNAL ' + Math.round(simT - (r.discT || simT)) + ' s (last known)' : cr && !cr.compliant ? ' · NOT COMPLYING' : r.curIns ? ' · YIELDING' : (r.flash && simT < r.flash.t) ? ' · REROUTED' : r.status === 'done' ? ' · DELIVERED' : '');
      tag(r.x, r.y - 30 * kz, lb, lost ? '#5f6368' : (cr && !cr.compliant) ? '#d93025' : '#202124');
    } else if (live && r.fleet && !P) {
      ctx.strokeStyle = '#9aa0a6'; ctx.lineWidth = 3; ctx.setLineDash([4, 4]); ctx.beginPath(); ctx.arc(r.x, r.y, 15, 0, 7); ctx.stroke(); ctx.setLineDash([]);
      txt('?', r.x, r.y + 6, { s: 16, b: 1, a: 'center', c: '#9aa0a6' });
    } else { // classic levels
      ctx.fillStyle = r.col; ctx.beginPath(); ctx.arc(r.x, r.y, 15, 0, 7); ctx.fill();
      if (r.path.length) { ctx.strokeStyle = r.col; ctx.globalAlpha = .5; ctx.lineWidth = 5; ctx.beginPath(); ctx.moveTo(r.x, r.y); r.path.forEach(function (p) { ctx.lineTo(p.x, p.y); }); ctx.stroke(); ctx.globalAlpha = 1; }
      tag(r.x, r.y - 30, r.name, '#202124');
    }
  });
  // predicted conflicts
  if (live && P) LW.coord.conflicts().forEach(function (k) {
    if (k.done) return; var u = LW.G.units[k.unit], ub = unitBox(u), a = robotById(k.a), b = robotById(k.b);
    var pr = .5 + .5 * Math.sin(simT * 4); ctx.strokeStyle = 'rgba(217,48,37,' + (.5 + pr * .4) + ')'; ctx.lineWidth = 4; ctx.setLineDash([10, 7]); ctx.strokeRect(ub.x0, ub.y0, ub.x1 - ub.x0, ub.y1 - ub.y0); ctx.setLineDash([]);
    tag((ub.x0 + ub.x1) / 2, ub.y0 - 12, '⚠ CONFLICT PREDICTED: ' + (a ? a.name : '?') + ' × ' + (b ? b.name : '?') + ' → ' + (k.mode === 'reroute' ? 'reroute' : 'time slot + pocket'), '#d93025');
  });
  // pedestrian privacy note, legend
  ctx.setTransform(DPR, 0, 0, DPR, 0, 0);
  ctx.fillStyle = 'rgba(255,255,255,.95)'; rr(12, H - 104, 540, 92, 10); ctx.fill(); ctx.strokeStyle = '#dadce0'; ctx.lineWidth = 1; ctx.stroke();
  txt('PROTOCOL GRID · what the City Grid sees', 24, H - 82, { s: 13, b: 1, c: '#1a73e8' });
  if (live && !P) { txt('Protocol OFF: the Grid receives nothing. Robots are not registered (shown as "?").', 24, H - 62, { s: 12.5, c: '#d93025', b: 1 }); txt('Each company sees only its own robots; nobody can predict a conflict.', 24, H - 44, { s: 12.5, c: '#3c4043' }); }
  else {
    var x0 = 24;[['free', 'clear'], ['busy', 'busy'], ['congested', 'congested'], ['blocked', 'blocked']].forEach(function (s) { ctx.fillStyle = SEGC[s[0]]; rr(x0, H - 70, 26, 8, 4); ctx.fill(); txt(s[1], x0 + 32, H - 62, { s: 12, c: '#3c4043' }); x0 += 100; });
    txt('Robots: registered route (line), destination (dot), teal ring = yielding, red ring = not complying.', 24, H - 44, { s: 12, c: '#3c4043' });
  }
  txt('People are never shown or tracked here: robots report only anonymous crowd counts per segment.', 24, H - 24, { s: 12, c: '#5f6368' });
}
function tag(x, y, s, col) { var k = Math.max(1, .55 / cam.z); ctx.save(); ctx.translate(x, y); ctx.scale(k, k); ctx.font = '800 12px -apple-system,Segoe UI,sans-serif'; var w = ctx.measureText(s).width + 14; ctx.fillStyle = col; rr(-w / 2, -16, w, 20, 6); ctx.fill(); ctx.fillStyle = '#fff'; ctx.textAlign = 'center'; ctx.fillText(s, 0, -2); ctx.textAlign = 'left'; ctx.restore(); }

/* ---------- the surrounding city: context streets + blocks (drawn in both views; no simulation there) ---------- */
var CITY_TOP = [['Jing\'an Temple 静安寺', '#e9d5c3'], ['Wuding Park 武定公园', 'park'], ['Yuyuan Rd shops 愚园路', '#e3d9c6'], ['Changde Apartments 常德公寓', '#d8cdb9'], ['Jing\'an Sculpture Park 雕塑公园', 'park'], ['Xinzha Rd Lanes 新闸路弄堂', '#ecd6b0']];
var CITY_BOT = [['Beijing West Rd offices 北京西路', '#d6d9e8'], ['Wet market 菜场', '#e3d9c6'], ['Residential compound 小区', '#d8cdb9'], ['Hospital 医院', '#cfe5dd'], ['Shopping mall 商场', '#e9d5c3'], ['School 学校', '#ecd6b0']];
function ctxSegs() { var out = [], sx = 0; g.vs.forEach(function (v) { out.push([sx, v.x0]); sx = v.x1; }); out.push([sx, g.WW]); return out; }
function drawCityContext(grid) {
  var G = g, ex = G.CTX, road = grid ? '#ffffff' : '#4b5563';
  lvl.ctxStreets.forEach(function (cs) {
    var a = cs.y0 != null ? cs.y0 : G.WH + cs.dy0, b = cs.y1 != null ? cs.y1 : G.WH + cs.dy1;
    ctx.fillStyle = road; ctx.fillRect(-ex, a, G.WW + 2 * ex, b - a);
    ctx.strokeStyle = grid ? '#fbbc04' : '#facc15'; ctx.lineWidth = 3; ctx.beginPath(); ctx.moveTo(-ex, (a + b) / 2); ctx.lineTo(G.WW + ex, (a + b) / 2); ctx.stroke();
    if (grid) { ctx.strokeStyle = '#dadce0'; ctx.lineWidth = 2; ctx.strokeRect(-ex, a, G.WW + 2 * ex, b - a); }
  });
  var top0 = lvl.ctxStreets[0].y0, bot1 = G.WH + lvl.ctxStreets[1].dy1, segs = ctxSegs(), i = 0;
  [[-ex, top0 - 20, CITY_TOP], [bot1 + 20, G.WH + ex, CITY_BOT]].forEach(function (band) {
    segs.forEach(function (sg) {
      var w = sg[1] - sg[0] - 40, n = Math.max(1, Math.round(w / 700));
      for (var k = 0; k < n; k++) {
        var x0 = sg[0] + 20 + k * w / n, x1 = x0 + w / n - 16, info = band[2][(i++) % band[2].length], park = info[1] === 'park';
        ctx.fillStyle = park ? (grid ? '#ceead6' : '#a7c99a') : (grid ? '#e3e5e8' : info[1]); ctx.fillRect(x0, band[0], x1 - x0, band[1] - band[0]);
        if (park && !grid) { ctx.fillStyle = '#7fae6e'; for (var t = 0; t < 6; t++) { ctx.beginPath(); ctx.arc(x0 + 40 + t * (x1 - x0 - 80) / 5, (band[0] + band[1]) / 2 + (t % 2 ? 40 : -40), 26, 0, 7); ctx.fill(); } }
        var ly = band === undefined ? 0 : (band[0] < 0 ? band[1] - 40 : band[0] + 50);
        txt(info[0], (x0 + x1) / 2, ly, { s: 18, b: 1, a: 'center', c: grid ? '#5f6368' : '#3f3a33' });
      }
    });
  });
  // Suzhou Creek along the bottom edge
  ctx.fillStyle = grid ? '#aecbfa' : '#7fb3d5'; ctx.fillRect(-ex, G.WH + ex - 150, G.WW + 2 * ex, 150);
  txt('Suzhou Creek 苏州河', G.WW / 2, G.WH + ex - 65, { s: 24, b: 1, a: 'center', c: grid ? '#1967d2' : '#0b3d5c' });
}
function drawStreetNames(grid) {
  var col = grid ? '#5f6368' : 'rgba(255,255,255,.85)', k = Math.max(1, .5 / cam.z);
  for (var x = 900; x < g.WW; x += 1800) txt(lvl.mainName, x, (g.y0 + g.y1) / 2 + 30 + (grid ? 0 : 0), { s: 20 * k, b: 1, a: 'center', c: col });
  lvl.ctxStreets.forEach(function (cs) { var a = cs.y0 != null ? cs.y0 : g.WH + cs.dy0, b = cs.y1 != null ? cs.y1 : g.WH + cs.dy1; for (var x = 600; x < g.WW; x += 1800) txt(cs.name, x, (a + b) / 2 - 12, { s: 18 * k, b: 1, a: 'center', c: col }); });
  g.vs.forEach(function (v) { [[-300], [g.WH + 60]].forEach(function (p) { ctx.save(); ctx.translate((v.x0 + v.x1) / 2, p[0]); ctx.rotate(-Math.PI / 2); txt(v.name, 0, 7, { s: 18 * k, b: 1, a: 'center', c: col }); ctx.restore(); }); });
}
function unitBox(u) { var w = CITY.walk[u.walk]; return w.axis === 'x' ? { x0: u.lo, x1: u.hi, y0: w.a, y1: w.b } : { x0: w.a, x1: w.b, y0: u.lo, y1: u.hi }; }
function edgeLine(e) {   // where to draw a graph edge: along its sidewalk's middle, or across its zebra
  if (e.cross) { var z = e.zb; return z.main ? [z.cx, z.y - 20, z.cx, z.y + z.h + 20] : [z.x - 20, z.cy, z.x + z.w + 20, z.cy]; }
  var w = CITY.walk[e.walk], m = (w.a + w.b) / 2; return w.axis === 'x' ? [e.x0 + 6, m, e.x1 - 6, m] : [m, e.y0 + 6, m, e.y1 - 6];
}
function drawSegments() {
  var Gr = LW.G;
  Object.keys(Gr.edges).forEach(function (id) {
    var e = Gr.edges[id], st = LW.coord.status(id), col = SEGC[st], L = edgeLine(e);
    ctx.strokeStyle = col; ctx.lineWidth = e.unit ? 16 : e.narrow ? 8 : 12; ctx.lineCap = 'round'; ctx.globalAlpha = st === 'free' ? .45 : .9;
    ctx.beginPath(); ctx.moveTo(L[0], L[1]); ctx.lineTo(L[2], L[3]); ctx.stroke(); ctx.globalAlpha = 1; ctx.lineCap = 'butt';
    var mx = (L[0] + L[2]) / 2, my = (L[1] + L[3]) / 2;
    if (st === 'blocked') tag(mx, my - 14, '✕ BLOCKED' + (LW.coord.seg()[id].blocked ? ': ' + LW.coord.seg()[id].blocked : ''), '#3c4043');
    else if (st === 'congested' || st === 'busy') { var s = LW.coord.seg()[id]; tag(mx, my - 14, (st === 'congested' ? 'CONGESTED' : 'BUSY') + ' · ' + s.crowd + ' people (count)', col); }
  });
  Object.keys(Gr.units).forEach(function (k) {   // 1-robot units: the stall passage and every narrow-sidewalk segment
    var u = Gr.units[k], ub = unitBox(u); ctx.strokeStyle = '#7c3aed'; ctx.lineWidth = 2; ctx.setLineDash([6, 4]); ctx.strokeRect(ub.x0, ub.y0, ub.x1 - ub.x0, ub.y1 - ub.y0); ctx.setLineDash([]);
    if (k === 'P1') txt('1-robot passage · one direction at a time', (ub.x0 + ub.x1) / 2, ub.y0 - 8, { s: 12, b: 1, a: 'center', c: '#7c3aed' });
    ['W', 'E'].forEach(function (s2) { var p = u.pockets[s2]; if (!p) return; ctx.strokeStyle = '#0d9488'; ctx.setLineDash([4, 4]); ctx.strokeRect(p.x - 24, p.y - 22, 48, 44); ctx.setLineDash([]); });
  });
  var nr = CITY.walk.beijingN; txt('narrow sidewalk: robots in single file, one direction at a time (purple boxes)', g.WW / 2, nr.a - 8, { s: 13 * Math.max(1, .45 / cam.z), b: 1, a: 'center', c: '#7c3aed' });
}

/* ---------- Live Map overlays ---------- */
function drawLiveBuildings() {
  LW.B.forEach(function (b, i) {
    var top = b.side === 'N', y0 = top ? -440 : g.y1 + g.swB, h = top ? g.bt + 440 : 260;
    ctx.fillStyle = BCOL[i % BCOL.length]; ctx.fillRect(b.x0 + 4, y0, b.x1 - b.x0 - 8, h);
    txt((KIND_ICON[b.kind] || '') + ' ' + b.name, b.x0 + 16, top ? g.bt - 18 : g.y1 + g.swB + 30, { s: 15 * Math.max(1, .45 / cam.z), b: 1, c: '#3f3a33' });
    if (b.door) { ctx.fillStyle = '#7a5a3a'; ctx.fillRect(b.cx - 18, top ? g.bt - 10 : g.y1 + g.swB - 2, 36, 12); }
  });
}
function drawLiveOverlay() {
  var u = LW.G.units.P1; u.x0 = u.lo; u.x1 = u.hi;
  if (mode === 'live' && LW.place === 'robot') {   // Deploy Robots: every store / restaurant on the map lights up, others dim
    var pr = .5 + .5 * Math.sin(simT * 5), h = LW.hover;
    LW.B.forEach(function (b) {
      if (isStore(b)) { ctx.strokeStyle = 'rgba(13,148,136,' + (.55 + .45 * pr) + ')'; ctx.lineWidth = h && h.b === b ? 10 : 5; ctx.strokeRect(b.x0 + 6, b.y0 + 2, b.x1 - b.x0 - 12, b.y1 - b.y0 - 4); if (h && h.b === b) { ctx.fillStyle = 'rgba(13,148,136,.15)'; ctx.fillRect(b.x0 + 6, b.y0 + 2, b.x1 - b.x0 - 12, b.y1 - b.y0 - 4); } tag(b.cx, (b.y0 + b.y1) / 2, '🤖 deploy here', '#0d9488'); }
      else { ctx.fillStyle = 'rgba(28,34,48,.28)'; ctx.fillRect(b.x0 + 4, b.y0, b.x1 - b.x0 - 8, b.y1 - b.y0); }
    });
  }
  ctx.fillStyle = 'rgba(255,255,255,.92)'; rr(u.x0 + 120, g.y0 - 30, 360, 22, 6); ctx.fill();
  txt('narrow passage: room for ONE robot (≈1.3 m)', (u.x0 + u.x1) / 2, g.y0 - 14, { s: 12.5, b: 1, a: 'center', c: '#7c2d12' });
  ['E'].forEach(function (k) { var p = u.pockets[k]; ctx.strokeStyle = '#0d9488'; ctx.setLineDash([7, 5]); ctx.lineWidth = 2; ctx.strokeRect(p.x - 36, p.y - 28, 72, 56); ctx.setLineDash([]); txt('pull-over pocket', p.x, p.y - 34, { s: 11.5, b: 1, a: 'center', c: '#0d9488' }); });
  lvl.obst.forEach(function (o) { if (!o.tmp) return; ctx.fillStyle = '#f97316'; rr(o.x, o.y, o.w, o.h, 6); ctx.fill(); ctx.fillStyle = '#fff'; for (var s = 0; s < o.w; s += 18) ctx.fillRect(o.x + s, o.y + o.h / 2 - 4, 9, 8); txt('🚚 unloading', o.x + o.w / 2, o.y - 6, { s: 12, b: 1, a: 'center', c: '#9a3412' }); });
  if (LW.sel && robots.indexOf(LW.sel) >= 0) { var r = LW.sel; ctx.strokeStyle = '#7c3aed'; ctx.lineWidth = 4; ctx.setLineDash([8, 5]); ctx.beginPath(); ctx.arc(r.x, r.y, 42, 0, 7); ctx.stroke(); ctx.setLineDash([]); if (LW.sensorOpen) { ctx.strokeStyle = 'rgba(56,189,248,.5)'; ctx.lineWidth = 2; ctx.beginPath(); ctx.arc(r.x, r.y, SENSE_R, 0, 7); ctx.stroke(); } }
  if (LW.selPed && peds.indexOf(LW.selPed) >= 0) { var p = LW.selPed; ctx.strokeStyle = '#7c3aed'; ctx.lineWidth = 3; ctx.beginPath(); ctx.arc(p.x, p.y, p.r + 10, 0, 7); ctx.stroke(); }
}

/* ---------- AI Decision Console ---------- */
var CON_TAG = { 'ROUTE REG': ['Registered', '#1a73e8'], PREDICT: ['Predicted', '#d93025'], DECIDE: ['Decision', '#7c3aed'], INSTRUCT: ['Instruction', '#0d9488'], ACK: ['Confirmed', '#0f766e'], FOLLOW: ['Followed', '#188038'],
  PREVENTED: ['Prevented', '#188038'], RESOLVED: ['Resolved', '#188038'], SLOT: ['Slot', '#0d9488'], OBSERVE: ['Observed', '#b06000'], DISCONNECT: ['Lost contact', '#5f6368'], RECONNECT: ['Reconnected', '#188038'],
  VIOLATION: ['Not followed', '#d93025'], ESCALATE: ['Escalated', '#d93025'], DISPATCH: ['Dispatched', '#7c3aed'], REPORT: ['Inspector', '#1c2230'], EVENT: ['Event', '#b06000'], SYSTEM: ['System', '#5f6368'], DELIVERED: ['Delivered', '#5f6368'],
  CAPACITY: ['Corner hold', '#b06000'], SLOT2: ['Slot', '#0d9488'], 'ANTI-HOARDING': ['Anti-hoarding', '#d93025'], NOTIFY: ['Company notified', '#b06000'], ALERT: ['Inspector alert', '#d93025'] };
var conLast = -1, conFilter = 'key';
function renderConsole(force) {
  var el = $('console'); if (!el) return;
  var ev = GRID.events(); var lastN = ev.length ? ev[ev.length - 1].n : 0;
  if (!force && lastN === conLast) return; conLast = lastN;
  var show = ev.filter(function (e) { return conFilter === 'all' || ['DELIVERED', 'SLOT', 'CAPACITY'].indexOf(e.tag) < 0 || e.tag === 'SLOT'; }).slice(-90);
  var atBottom = el.scrollHeight - el.scrollTop - el.clientHeight < 40;
  el.innerHTML = show.length ? show.map(function (e) {
    var tg = CON_TAG[e.tag] || [e.tag, '#5f6368'], x = e.x || {};
    var det = [x.observed ? 'Observed: ' + x.observed : '', x.conflict ? 'Conflict: ' + x.conflict : '', x.from ? 'Original: ' + x.from : '', x.to ? 'New: ' + x.to : '', x.why ? 'Why: ' + x.why : '', x.status ? 'Status: ' + x.status : ''].filter(Boolean).join(' · ');
    return '<div class="ce" data-id="' + (e.id || '') + '"><span class="ct">[' + fmtS(e.t) + ']</span> <span class="cg" style="background:' + tg[1] + '">' + tg[0] + '</span> ' + e.text + (det ? '<div class="cd">' + det + '</div>' : '') + '</div>';
  }).join('') : '<div class="small">The City Grid\'s decisions appear here as they happen.</div>';
  if (atBottom || force) el.scrollTop = el.scrollHeight;
}
