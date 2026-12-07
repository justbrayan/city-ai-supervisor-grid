/* Shanghai Trust Protocol v6 — ONE shared city for every mode and protocol setting.
 * Data + geometry: roads (type, lanes, speed, traffic), sidewalks ("walks": width class,
 * robot lanes, pedestrian density), four building rows, zebra crossings and junctions.
 * Also: pedestrians walking the whole sidewalk network, and drawing for both map views.
 * Robots (fleet.js), cars (traffic.js) and the City Grid (coord.js) all read this one model.
 */
var CITY = null;

/* building rows: [name, has door, kind]. 16 per row: 8 west of Shaanxi N Rd, 4 between, 4 east of Xikang Rd */
var ROWS = {
  A: [['Lao Wang Noodles 老王面馆', 1, 'restaurant'], ['Hema Fresh 盒马', 1, 'store'], ['Community Clinic 社区医院', 1, 'clinic'], ['Changde Wet Market 菜场', 0, 'market'],
      ['Lane 168 弄堂', 0, 'home'], ['Dumpling House 饺子馆', 1, 'restaurant'], ['Building 7 Offices', 1, 'office'], ['Jing\'an Apartments 公寓', 1, 'home'],
      ['Xiaolongbao House 小笼包', 1, 'restaurant'], ['Convenience Store 便利店', 1, 'store'], ['Shikumen Lane 石库门', 1, 'home'], ['Hotpot 火锅', 1, 'restaurant'],
      ['Corner Café 咖啡', 1, 'restaurant'], ['Bookstore 书店', 1, 'store'], ['Kindergarten 幼儿园', 1, 'school'], ['Jing\'an Towers 公寓', 1, 'home']],
  B: [['Shengjian Buns 生煎', 1, 'restaurant'], ['Milk Tea 奶茶铺', 1, 'restaurant'], ['Noodle House 面馆', 1, 'restaurant'], ['Florist 花店', 1, 'store'],
      ['Sichuan Kitchen 川菜', 1, 'restaurant'], ['Egg Waffles 鸡蛋仔', 1, 'restaurant'], ['Phone Shop 手机', 1, 'store'], ['Wonton King 馄饨', 1, 'restaurant'],
      ['Dim Sum 点心', 1, 'restaurant'], ['FreshMart 生鲜', 1, 'store'], ['Barbecue 烧烤', 1, 'restaurant'], ['Hair Salon 理发', 1, 'office'],
      ['Coffee Lab 咖啡', 1, 'restaurant'], ['Fruit Corner 水果', 1, 'store'], ['Pharmacy Plus 药房', 1, 'store'], ['Spicy Pot 麻辣烫', 1, 'restaurant']],
  C: [['Metro Exit 地铁口', 1, 'transit'], ['Bubble Tea 奶茶', 1, 'restaurant'], ['School Gate 校门', 1, 'school'], ['Bakery 面包', 1, 'store'],
      ['Pharmacy 药房', 1, 'store'], ['Hotel 酒店', 1, 'hotel'], ['Office Tower 写字楼', 1, 'office'], ['Residences 小区', 1, 'home'],
      ['Noodle Bar 面馆', 1, 'restaurant'], ['Fruit & Veg 水果店', 1, 'store'], ['Bank 银行', 1, 'office'], ['East Residences 小区', 1, 'home'],
      ['Tea House 茶馆', 1, 'restaurant'], ['Electronics 数码', 1, 'store'], ['Community Hospital 医院', 1, 'clinic'], ['Metro Line 7 地铁7号线', 1, 'transit']],
  D: [['Lane 2 弄', 1, 'home'], ['Lane 6 弄', 1, 'home'], ['Corner Grocer 杂货店', 1, 'store'], ['Lane 12 弄', 1, 'home'],
      ['Community Centre 社区中心', 1, 'office'], ['Lane 20 弄', 1, 'home'], ['Laundry 洗衣店', 1, 'store'], ['Lane 26 弄', 1, 'home'],
      ['Garden Homes 花园住宅', 1, 'home'], ['Noodle Stall 面摊', 1, 'restaurant'], ['Lane 40 弄', 1, 'home'], ['Elder Care 养老院', 1, 'clinic'],
      ['Lane 52 弄', 1, 'home'], ['Kids Library 图书馆', 1, 'school'], ['Lane 60 弄', 1, 'home'], ['Riverside Flats 滨河公寓', 1, 'home']]
};
var STREET_TYPE = {
  main: { label: 'main road · 4 lanes + bike lanes', asphalt: '#4b5563', walk: '#ebe2cf' },
  commercial: { label: 'commercial street · shops, frequent crossings, busy', asphalt: '#5b6170', walk: '#e9cdb4' },
  connector: { label: 'connecting road · 2 lanes, wide sidewalks', asphalt: '#525a68', walk: '#e7e0d2' },
  residential: { label: 'residential street · narrow sidewalks, quiet', asphalt: '#666d78', walk: '#dcd8cf' }
};

function buildCity(g) {
  var V = g.vs, bt = g.bt, y0 = g.y0, y1 = g.y1, WH = g.WH, sB = y1 + g.swB;
  var XZ = { a: -570, b: -450 }, BJ = { a: WH + 360, b: WH + 480 }, xzW = { a: -450, b: -340 }, bjW = { a: WH + 276, b: WH + 360 };
  var mainLanes = []; for (var i = 0; i < lvl.lanes; i++) mainLanes.push({ c: g.carTop + g.lw * (i + .5), dir: i < lvl.lanes / 2 ? -1 : 1 });
  var roads = [
    { id: 'xinzha', name: 'Xinzha Rd 新闸路', type: 'commercial', axis: 'x', a: XZ.a, b: XZ.b, lanes: [{ c: XZ.a + 30, dir: -1 }, { c: XZ.b - 30, dir: 1 }], speed: 70, cars: 10 },
    { id: 'wuding', name: 'Wuding Rd 武定路', type: 'main', axis: 'x', a: y0, b: y1, lanes: mainLanes, speed: 125, cars: 14, bike: true },
    { id: 'beijing', name: 'Beijing West Rd 北京西路', type: 'residential', axis: 'x', a: BJ.a, b: BJ.b, lanes: [{ c: BJ.a + 30, dir: -1 }, { c: BJ.b - 30, dir: 1 }], speed: 85, cars: 3 }
  ];
  V.forEach(function (v) {
    var w = v.x1 - v.x0;
    roads.push({ id: v.id, name: v.name, type: v.type, axis: 'y', a: v.x0, b: v.x1, lanes: [{ c: v.x0 + w / 4, dir: 1 }, { c: v.x1 - w / 4, dir: -1 }], speed: v.type === 'connector' ? 110 : 80, cars: v.type === 'connector' ? 7 : 3, lo: -g.CTX, hi: WH + g.CTX });
  });
  var roadById = {}; roads.forEach(function (r) { roadById[r.id] = r; });
  // horizontal sidewalk pieces are cut by the cross streets
  var hp = []; var sx = 0; V.forEach(function (v) { hp.push([sx, v.x0]); sx = v.x1; }); hp.push([sx, g.WW]);
  var walks = [
    { id: 'xinzhaN', name: 'Xinzha Rd north sidewalk', type: 'commercial', axis: 'x', a: -630, b: XZ.a, pieces: hp, robot: false, peds: .5 },
    { id: 'xinzhaS', name: 'Xinzha Rd sidewalk', type: 'commercial', axis: 'x', a: xzW.a, b: xzW.b, pieces: hp, lanes: { pos: xzW.b - 40, neg: xzW.a + 25 }, peds: 2.2, robot: true },
    { id: 'wudingN', name: 'Wuding Rd north sidewalk', type: 'main', axis: 'x', a: bt, b: y0, pieces: hp, lanes: { pos: y0 - 38, neg: y0 - 94 }, single: [[890, 1510, y0 - 38]], peds: 1, robot: true, bike: { c: y0 + 28 } },
    { id: 'wudingS', name: 'Wuding Rd south sidewalk', type: 'main', axis: 'x', a: y1, b: sB, pieces: hp, lanes: { pos: y1 + 118, neg: y1 + 68 }, peds: 1, robot: true, bike: { c: y1 - 28 } },
    { id: 'beijingN', name: 'Beijing West Rd sidewalk (narrow)', type: 'residential', axis: 'x', a: bjW.a, b: bjW.b, pieces: hp, lanes: { pos: bjW.a + 42, neg: bjW.a + 42 }, narrow: true, peds: .45, robot: true }
  ];
  V.forEach(function (v) {
    var sw = v.sw, narrow = v.type === 'residential';
    [['W', v.x0 - sw, v.x0], ['E', v.x1, v.x1 + sw]].forEach(function (s) {
      walks.push({ id: v.id + s[0], name: v.name.split(' ')[0] + ' ' + (v.name.split(' ')[1] || '') + ' ' + (s[0] === 'W' ? 'west' : 'east') + ' sidewalk' + (narrow ? ' (narrow)' : ''), type: v.type, axis: 'y', a: s[1], b: s[2],
        pieces: [[xzW.b, bt], [sB, bjW.a]], lanes: narrow ? { pos: (s[1] + s[2]) / 2, neg: (s[1] + s[2]) / 2 } : { pos: s[1] + 30, neg: s[2] - 30 }, narrow: narrow, peds: narrow ? .4 : .8, robot: true, road: v.id, side: s[0] });
    });
  });
  var walkById = {}; walks.forEach(function (w) { walkById[w.id] = w; });
  // building rows
  var segs = g.segs, counts = [8, 4, 4], rows = { A: { y0: -130, y1: bt, face: 1, walk: 'wudingN' }, B: { y0: xzW.b, y1: -150, face: -1, walk: 'xinzhaS' }, C: { y0: sB, y1: 1420, face: -1, walk: 'wudingS' }, D: { y0: 1440, y1: bjW.a, face: 1, walk: 'beijingN' } };
  var B = [];
  Object.keys(ROWS).forEach(function (rk) {
    var row = rows[rk], k = 0;
    segs.forEach(function (sg, si) {
      var n = counts[si] || 4, w = (sg[1] - sg[0]) / n;
      for (var j = 0; j < n; j++, k++) {
        var d = ROWS[rk][k]; if (!d) continue;
        var x0 = sg[0] + j * w, x1 = x0 + w, cx = (x0 + x1) / 2, doorEdge = row.face > 0 ? row.y1 : row.y0;
        var b = { i: B.length, row: rk, side: (rk === 'A' || rk === 'B') ? 'N' : 'S', x0: x0, x1: x1, y0: row.y0, y1: row.y1, cx: cx, name: d[0], door: !!d[1], kind: d[2], face: row.face, walk: row.walk,
          dx: cx, dy: doorEdge + row.face * 28, recess: rk === 'D' };
        if (b.recess) b.pocket = { x: cx, y: doorEdge - 28 };   // a doorway recess on the narrow street: room for one robot to pull in
        B.push(b);
      }
    });
  });
  // zebras: Wuding's come from buildGeo; add the side-street zebras at every sidewalk level, and the commercial/residential street zebras
  var zebras = g.cws;
  zebras.forEach(function (c) { if (c.main && !c.road) c.road = 'wuding'; if (!c.main && !c.road) c.road = (V.filter(function (v) { return c.x === v.x0; })[0] || {}).id; });
  V.forEach(function (v) {
    [[xzW.a, xzW.b], [bjW.a, bjW.b], [-630, XZ.a]].forEach(function (yy) { zebras.push({ x: v.x0, y: yy[0], w: v.x1 - v.x0, h: yy[1] - yy[0], cx: (v.x0 + v.x1) / 2, cy: (yy[0] + yy[1]) / 2, main: 0, road: v.id }); });
  });
  [500, 1150, 1850, 3200, 3700, 4900].forEach(function (x) { zebras.push({ x: x - 38, y: XZ.a, w: 76, h: XZ.b - XZ.a, cx: x, cy: (XZ.a + XZ.b) / 2, main: 1, road: 'xinzha' }); });
  [1300, 3500].forEach(function (x) { zebras.push({ x: x - 38, y: BJ.a, w: 76, h: BJ.b - BJ.a, cx: x, cy: (BJ.a + BJ.b) / 2, main: 1, road: 'beijing' }); });
  // junction boxes where an x-road meets a y-road
  var junctions = [];
  roads.filter(function (r) { return r.axis === 'x'; }).forEach(function (h) { roads.filter(function (r) { return r.axis === 'y'; }).forEach(function (vr) {
    junctions.push({ id: h.id + '×' + vr.id, h: h.id, v: vr.id, x0: vr.a, x1: vr.b, y0: h.a, y1: h.b });
  }); });
  return { roads: roads, road: roadById, walks: walks, walk: walkById, B: B, rows: rows, zebras: zebras, junctions: junctions, XZ: XZ, BJ: BJ, top: -630, bottom: BJ.b };
}

/* ---------- geometry queries used by robots, people, the inspector and cars ---------- */
function cityRoadAt(x, y, m) {   // the road at a point (m = extra margin around roads)
  m = m || 0; if (!CITY) return null;
  for (var i = 0; i < CITY.roads.length; i++) { var r = CITY.roads[i]; if (r.axis === 'x' ? (y > r.a - m && y < r.b + m) : (x > r.a - m && x < r.b + m)) return r; }
  return null;
}
function cityInBld(x, y, rad) {
  rad = rad || 0; if (!CITY) return false;
  if (y - rad < CITY.top || y + rad > CITY.bottom) { if (!cityRoadAt(x, y)) return true; }   // the outskirts are drawn, not walkable
  for (var i = 0; i < CITY.B.length; i++) {
    var b = CITY.B[i];
    if (x + rad > b.x0 && x - rad < b.x1 && y + rad > b.y0 && y - rad < b.y1) {
      if (b.recess && x - rad > b.cx - 38 && x + rad < b.cx + 38 && (b.face > 0 ? y - rad > b.y1 - 52 : y + rad < b.y0 + 52)) continue;   // inside the doorway recess
      return true;
    }
  }
  if ((y + rad > -150 && y - rad < -130) || (y + rad > 1420 && y - rad < 1440)) { for (var s = 0; s < g.segs.length; s++) if (x + rad > g.segs[s][0] && x - rad < g.segs[s][1]) return true; }   // back alleys
  return false;
}
function walkAt(x, y) {   // which sidewalk is this point on (for people)?
  if (!CITY) return null;
  for (var i = 0; i < CITY.walks.length; i++) {
    var w = CITY.walks[i], u = w.axis === 'x' ? x : y, v = w.axis === 'x' ? y : x;
    if (v >= w.a && v <= w.b && w.pieces.some(function (p) { return u >= p[0] && u <= p[1]; })) return w;
  }
  return null;
}
function bldAtCity(x, y) { if (!CITY) return null; for (var i = 0; i < CITY.B.length; i++) { var b = CITY.B[i]; if (x >= b.x0 && x <= b.x1 && y >= b.y0 && y <= b.y1) return b; } return null; }

/* ---------- pedestrians walking the sidewalk network ---------- */
function pickWalk() { var ws = CITY.walks, tot = 0; ws.forEach(function (w) { tot += w.peds; }); var u = Math.random() * tot; for (var i = 0; i < ws.length; i++) { u -= ws[i].peds; if (u <= 0) return ws[i]; } return ws[0]; }
function pedOK(p, x, y) { return !inObst(x, y, p.r) && !cityInBld(x, y, p.r) && (!cityRoadAt(x, y) || !!crossAt(x, y) || (p.det && inBike(x, y))); }
function placePed(w, u, t) {   // a pedestrian on walk w near position u (along it); returns it or null
  var tt = t || pickType(), T = PT[tt]; var piece = w.pieces.filter(function (p) { return u >= p[0] && u <= p[1]; })[0] || w.pieces[0];
  u = Math.max(piece[0] + 14, Math.min(piece[1] - 14, u));
  for (var k = 0; k < 12; k++) {
    var v = w.a + T.r + 4 + Math.random() * (w.b - w.a - 2 * T.r - 8), x = w.axis === 'x' ? u : v, y = w.axis === 'x' ? v : u;
    var probe = { x: x, y: y, r: T.r };
    if (pedOK(probe, x, y) && !blockerAt(probe, x, y)) {
      var p = { kind: 'ped', t: tt, x: x, y: y, r: T.r, v: T.v[0] + Math.random() * (T.v[1] - T.v[0]), dir: Math.random() < .5 ? 1 : -1, lane: v, walk: w.id, piece: piece, blk: 0, det: 0, top: w.id === 'wudingN' };
      peds.push(p); return p;
    }
    u = Math.max(piece[0] + 14, Math.min(piece[1] - 14, u + (Math.random() - .5) * 80));
  }
  return null;
}
function spawnPedCity() { var w = pickWalk(), pc = w.pieces[Math.floor(Math.random() * w.pieces.length)]; return placePed(w, pc[0] + Math.random() * (pc[1] - pc[0])); }
/* ---------- pedestrians and delivery robots: look ahead, pick a side, keep it; wait if there is no room ----------
 * Each person gets their own look-ahead distance, preferred passing side and reaction delay, so a crowd does
 * not react in lock-step. Robots are never walked through (no "squeeze past" ghosting near a robot). */
function robotBlocks(p, x, y) {   // would this step move p closer into a robot's body?
  if (p.boxedT && simT < p.boxedT) return null;   // last resort: boxed in by stopped robots for ~16 s → squeeze through the gap
  for (var i = 0; i < robots.length; i++) { var r = robots[i]; if (r.delay > 0 || r.ghost) continue; var m = r.r + p.r + 2, dN = Math.hypot(x - r.x, y - r.y); if (dN < m && dN < Math.hypot(p.x - r.x, p.y - r.y) - 0.01) return r; }
  return null;
}
function robotAhead(p, U, Vk, look) {   // nearest robot in p's walking corridor, ahead of it
  var best = null, bd = look;
  for (var i = 0; i < robots.length; i++) { var r = robots[i]; if (r.delay > 0) continue; var du = (r[U] - p[U]) * p.dir, dv = Math.abs(r[Vk] - p[Vk]);
    if (du > -r.r * .3 && du < bd && dv < r.r + p.r + 10) { bd = du; best = r; } }
  return best ? { r: best, d: bd } : null;
}
function pedAvoid(p, U, Vk, lo, hi, dt) {   // → lateral target (or null), and whether to wait
  if (p.look == null) { p.look = 55 + Math.random() * 45; p.sidePref = Math.random() < .5 ? -1 : 1; p.react = Math.random() * .4; }
  var a = robotAhead(p, U, Vk, p.look); if (!a) { p.avoid = null; return null; }
  var r = a.r, gap = r.r + p.r + 8;
  if (!p.avoid || p.avoid.id !== r.id) {   // new robot ahead: notice it after a short, personal reaction time, then commit to a side
    if (!p.seenT || p.seenId !== r.id) { p.seenT = simT; p.seenId = r.id; }
    if (simT - p.seenT < p.react) return null;
    var room = function (s) { var v = r[Vk] + s * gap; return v > lo && v < hi; };
    var s0 = room(p.sidePref) ? p.sidePref : room(-p.sidePref) ? -p.sidePref : 0;
    if (!s0 && Math.abs(p[Vk] - r[Vk]) > r.r) s0 = Math.sign(p[Vk] - r[Vk]);   // already off to one side: keep going on that side
    p.avoid = { id: r.id, side: s0 };
  }
  if (!p.avoid.side) {   // no room to pass on either side
    var h = typeof heading === 'function' && r.path && r.path.length ? heading(r) : { x: 0, y: 0 }, toward = (U === 'x' ? h.x : h.y) * p.dir < -0.3;
    if (toward) return { turn: a.d < r.r + p.r + 40 };   // a robot coming the other way and no room to pass (1-robot passage): turn back and let it through
    return { wait: a.d < r.r + p.r + 14, target: null, stalled: (r.stillT || 0) > 1.5 };   // slow down and wait behind it
  }
  var tv = Math.max(lo, Math.min(hi, r[Vk] + p.avoid.side * gap));
  return { wait: false, target: tv };
}
function updPedCity(p, dt) {
  if (p.stay > simT) return;
  var w = CITY.walk[p.walk]; if (!w) return;
  if (p.det && !w.bike) p.det = 0;   // only the main road has bike lanes to step into
  var ax = w.axis, U = ax === 'x' ? 'x' : 'y', Vk = ax === 'x' ? 'y' : 'x';
  // stuck inside an obstacle (a van dropped on them): step out the shortest way
  for (var oi = 0; oi < lvl.obst.length; oi++) { var o = lvl.obst[oi]; if (p.x + p.r > o.x && p.x - p.r < o.x + o.w && p.y + p.r > o.y && p.y - p.r < o.y + o.h) {
    var opts = [[o.x - p.r - 2 - p.x, 0], [o.x + o.w + p.r + 2 - p.x, 0], [0, o.y - p.r - 2 - p.y], [0, o.y + o.h + p.r + 2 - p.y]].filter(function (v) { return !cityInBld(p.x + v[0], p.y + v[1], p.r) && !cityRoadAt(p.x + v[0], p.y + v[1]); }).sort(function (a, b) { return Math.hypot(a[0], a[1]) - Math.hypot(b[0], b[1]); });
    if (!opts.length) { p.x += (p[U] < o.x + o.w / 2 && U === 'x' ? -1 : U === 'x' ? 1 : 0) * p.v * dt * 1.5; p.y += (U === 'y' ? (p.y < o.y + o.h / 2 ? -1 : 1) : 0) * p.v * dt * 1.5; return; }   // no clean exit: walk out along the sidewalk
    var vv = opts[0], dd = Math.hypot(vv[0], vv[1]) || 1, st = Math.min(dd, p.v * dt * 1.5); p.x += vv[0] / dd * st; p.y += vv[1] / dd * st; p.lane = p[Vk]; return; } }
  if (p.ghostT && simT > p.ghostT) { p.ghost = 0; p.ghostT = 0; }
  // overlapping a robot (it drove into them, or both squeezed in a crowd): step straight out of its body first
  for (var ri = 0; ri < robots.length; ri++) { var rb = robots[ri]; if (rb.delay > 0) continue; var ox = p.x - rb.x, oy = p.y - rb.y, od = Math.hypot(ox, oy), om = rb.r + p.r - 2;
    if (od < om) { if (od < .5) { ox = Vk === 'y' ? 0 : 1; oy = Vk === 'y' ? 1 : 0; od = 1; } var stp = Math.min(om - od + 1, p.v * dt * 1.6), nx = p.x + ox / od * stp, ny = p.y + oy / od * stp;
      if (pedOK(p, nx, ny)) { p.x = nx; p.y = ny; return; }
      var ax2 = p.x + (U === 'x' ? Math.sign(ox || 1) * stp : 0), ay2 = p.y + (U === 'y' ? Math.sign(oy || 1) * stp : 0); if (pedOK(p, ax2, ay2)) { p.x = ax2; p.y = ay2; return; }
      break; } }   // no room to step out: carry on with the normal rules below (they never move further into the robot)
  // off the sidewalk (bike lane / road): always allowed to walk straight back
  var off = !!cityRoadAt(p.x, p.y) && !crossAt(p.x, p.y);
  if (off && !p.det) { var tv = Math.max(w.a + p.r + 4, Math.min(w.b - p.r - 4, p[Vk])), sgn = Math.sign(tv - p[Vk]) || (p[Vk] < (w.a + w.b) / 2 ? 1 : -1); p[Vk] += sgn * p.v * dt; return; }
  var lo = w.a + p.r + 4, hi = w.b - p.r - 4, home = Math.max(lo, Math.min(hi, p.lane));
  var av = p.det ? null : pedAvoid(p, U, Vk, lo, hi, dt);
  if (av && av.turn) { p.dir *= -1; p.avoid = null; p.waitBot = 0; p.blk = 0; }
  else if (av && av.wait) { p.waitBot = (p.waitBot || 0) + dt; p.lx = p.x; p.ly = p.y; if (p.waitBot > (av.stalled ? 3 + (p.react || 0) * 6 : 10 + (p.react || 0) * 10)) { p.dir *= -1; p.waitBot = 0; p.avoid = null; } return; }   // waiting for the robot to move; after ~10 s choose another way
  if (!(av && av.turn)) p.waitBot = 0;
  if (av && av.turn) av = null;
  var tv2 = p.det ? w.bike.c : av && av.target != null ? av.target : home, du = p.dir * p.v * dt * (av && av.target != null && Math.abs(av.target - p[Vk]) > 6 ? .75 : 1), dv = Math.max(-p.v * dt * .9, Math.min(p.v * dt * .9, tv2 - p[Vk]));
  var cand = {}; cand[U] = p[U] + du; cand[Vk] = p[Vk] + dv;
  var free = function (x, y) { return pedOK(p, x, y) && !robotBlocks(p, x, y) && (p.ghost || !blockerAt(p, x, y)); };
  if (free(cand.x, cand.y)) { p.x = cand.x; p.y = cand.y; p.blk = Math.max(0, p.blk - dt); if (av && av.target != null) p.lane = p[Vk]; if (p.det) { p.detT += dt; var back = {}; back[U] = p[U] + p.dir * 40; back[Vk] = home; if (p.detT > 4 && !blockerAt(p, back.x, back.y)) p.det = 0; } }
  else {
    p.blk += dt; var moved = false;
    var sp = p.sidePref || -1;
    for (var sd = sp; sd === sp || sd === -sp; sd = sd === sp ? -sp : 9) {   // try the person's preferred side first
      if (moved) break; var c2 = {}; c2[U] = p[U] + du * .3; c2[Vk] = p[Vk] + sd * p.v * dt * 1.5; var inBand = c2[Vk] > lo && c2[Vk] < hi; if ((inBand || p.det) && free(c2.x, c2.y)) { p.x = c2.x; p.y = c2.y; if (!p.det) p.lane = c2[Vk]; moved = true; } }
    if (!moved && robotBlocks(p, cand.x, cand.y)) {   // a robot right in front: slide sideways, or take a small step back
      var tries = [[0, sp], [0, -sp], [-1, 0]];
      for (var ti = 0; ti < tries.length && !moved; ti++) { var c3 = {}; c3[U] = p[U] + tries[ti][0] * p.dir * p.v * dt * .5; c3[Vk] = p[Vk] + tries[ti][1] * p.v * dt; if ((c3[Vk] > lo - 6 && c3[Vk] < hi + 6) && pedOK(p, c3.x, c3.y) && !robotBlocks(p, c3.x, c3.y) && !blockerAt(p, c3.x, c3.y)) { p.x = c3.x; p.y = c3.y; moved = true; } }
    }
    if (moved) p.blk = Math.max(0, p.blk - dt * .5);
    if (!moved && p.blk > 1.8 && !p.det && w.bike && (p.t === 'std' || p.t === 'fast')) { p.det = 1; p.detT = 0; }
    if (p.blk > 4.5 + (p.react || 0) * 5) {   // personal patience, always below the 8 s squeeze timer
    p.dir *= -1; p.blk = 0; p.avoid = null; }
  }
  // end of this piece of sidewalk: turn onto a crossing sidewalk at the corner, or turn around
  var pc = p.piece, u = p[U];
  if (u < pc[0] + 8 || u > pc[1] - 8) {
    var nxt = null;
    if (Math.random() < .55) nxt = cornerWalk(w, p);
    if (nxt) { p.walk = nxt.w.id; p.piece = nxt.piece; p.dir = nxt.dir; p.lane = nxt.lane; p.det = 0; }
    else p.dir = u < pc[0] + 8 ? 1 : -1;
  }
  var mv = p.lx == null || Math.hypot(p.x - p.lx, p.y - p.ly) > 0.2; p.lx = p.x; p.ly = p.y; p.stillT = mv ? 0 : (p.stillT || 0) + dt;
  if (mv && !p.ghost) p.boxN = 0;
  if (p.stillT > 8) { p.stillT = 0; p.blk = 0; p.ghost = 1; p.ghostT = simT + 2; p.boxN = (p.boxN || 0) + 1; if (p.boxN >= 2 && robots.every(function (r) { return Math.hypot(r.x - p.x, r.y - p.y) > 90 || (r.stillT || 0) > 5; })) { p.boxedT = simT + 2.5; p.boxN = 0; } if (robotAhead(p, U, Vk, 70)) { p.dir *= -1; p.avoid = null; }   /* squeeze past people (never robots); boxed in by a robot: also turn around */ }   // boxed in by a crowd: squeeze past; boxed in by a robot: turn around (never through a robot)
}
/* at a sidewalk end: is there a connecting sidewalk around the corner? */
function cornerWalk(w, p) {
  var opts = [];
  CITY.walks.forEach(function (o) {
    if (o === w || o.axis === w.axis) return;
    // o crosses w's band near p, and one of o's pieces ends at w's band
    var oc = w.axis === 'x' ? p.x : p.y, wv = w.axis === 'x' ? p.y : p.x;
    if (oc < o.a - 6 || oc > o.b + 6) return;
    o.pieces.forEach(function (pc) {
      if (Math.abs(pc[0] - w.b) < 14 || Math.abs(pc[0] - w.a) < 14) opts.push({ w: o, piece: pc, dir: 1, lane: Math.max(o.a + p.r + 4, Math.min(o.b - p.r - 4, oc)) });
      else if (Math.abs(pc[1] - w.a) < 14 || Math.abs(pc[1] - w.b) < 14) opts.push({ w: o, piece: pc, dir: -1, lane: Math.max(o.a + p.r + 4, Math.min(o.b - p.r - 4, oc)) });
    });
  });
  return opts.length ? opts[Math.floor(Math.random() * opts.length)] : null;
}
/* walking past a cross street mid-piece: sometimes turn the corner (people explore the whole network) */
function pedCornerChance(p) {
  var w = CITY.walk[p.walk]; if (!w || p.det || Math.random() > .004) return;
  var nxt = cornerWalk(w, p); if (nxt) { var u = w.axis === 'x' ? p.x : p.y; if (u > nxt.w.a && u < nxt.w.b) { p.walk = nxt.w.id; p.piece = nxt.piece; p.dir = nxt.dir; p.lane = nxt.lane; } }
}

/* ---------- drawing: one city, two styles (Live Map = physical, Protocol Grid = map style) ---------- */
function drawCity(grid) {
  var C = CITY, G = g, ex = G.CTX, k = Math.max(1, .5 / cam.z);
  // outskirts: city blocks, parks, the creek
  ctx.fillStyle = grid ? '#e8eaed' : '#d9d3c4'; ctx.fillRect(-ex, -ex - 200, G.WW + 2 * ex, G.WH + 2 * ex + 400);
  var oseg = []; var sx = 0; G.vs.forEach(function (v) { oseg.push([sx, v.x0]); sx = v.x1; }); oseg.push([sx, G.WW]);
  var names = [['Jing\'an Temple 静安寺', '#e9d5c3'], ['Wuding Park 武定公园', 'park'], ['Yuyuan Rd shops 愚园路', '#e3d9c6'], ['Sculpture Park 雕塑公园', 'park'], ['Changde Apartments 常德公寓', '#d8cdb9'], ['Lanes 新闸路弄堂', '#ecd6b0']], ni = 0;
  [[-ex - 200, -650], [C.BJ.b + 20, G.WH + ex - 160]].forEach(function (band) {
    oseg.forEach(function (sg) { var n = Math.max(1, Math.round((sg[1] - sg[0]) / 700)); for (var j = 0; j < n; j++) {
      var x0 = sg[0] + 20 + j * (sg[1] - sg[0] - 40) / n, x1 = x0 + (sg[1] - sg[0] - 40) / n - 16, nm = names[(ni++) % names.length], park = nm[1] === 'park';
      ctx.fillStyle = park ? (grid ? '#ceead6' : '#a7c99a') : (grid ? '#e3e5e8' : nm[1]); ctx.fillRect(x0, band[0], x1 - x0, band[1] - band[0]);
      txt(nm[0], (x0 + x1) / 2, band[0] < 0 ? band[1] - 40 : band[0] + 50, { s: 18 * k, b: 1, a: 'center', c: grid ? '#5f6368' : '#3f3a33' });
    } });
  });
  ctx.fillStyle = grid ? '#aecbfa' : '#7fb3d5'; ctx.fillRect(-ex, G.WH + ex - 150, G.WW + 2 * ex, 190);
  txt('Suzhou Creek 苏州河', G.WW / 2, G.WH + ex - 65, { s: 24 * k, b: 1, a: 'center', c: grid ? '#1967d2' : '#0b3d5c' });
  // sidewalks (colour by street type)
  C.walks.forEach(function (w) { ctx.fillStyle = grid ? '#f8f9fa' : STREET_TYPE[w.type].walk; w.pieces.forEach(function (pc) { if (w.axis === 'x') ctx.fillRect(pc[0], w.a, pc[1] - pc[0], w.b - w.a); else ctx.fillRect(w.a, pc[0], w.b - w.a, pc[1] - pc[0]); }); });
  if (!grid) { ctx.strokeStyle = 'rgba(0,0,0,.05)'; ctx.lineWidth = 1; for (var x = 0; x < G.WW; x += 40) { ctx.beginPath(); ctx.moveTo(x, C.top); ctx.lineTo(x, C.bottom); ctx.stroke(); } }
  // roads
  C.roads.forEach(function (r) {
    var col = grid ? '#ffffff' : STREET_TYPE[r.type].asphalt;
    ctx.fillStyle = col; if (r.axis === 'x') ctx.fillRect(-ex, r.a, G.WW + 2 * ex, r.b - r.a); else ctx.fillRect(r.a, r.lo, r.b - r.a, r.hi - r.lo);
    if (grid) { ctx.strokeStyle = '#dadce0'; ctx.lineWidth = 2; if (r.axis === 'x') ctx.strokeRect(-ex, r.a, G.WW + 2 * ex, r.b - r.a); else ctx.strokeRect(r.a, r.lo, r.b - r.a, r.hi - r.lo); }
  });
  C.roads.forEach(function (r) {   // markings: centre line + lane dashes, not drawn inside junction boxes
    var mid = r.lanes.length === 4 ? (r.lanes[1].c + r.lanes[2].c) / 2 : (r.a + r.b) / 2;
    ctx.strokeStyle = grid ? '#fbbc04' : '#facc15'; ctx.lineWidth = r.type === 'main' ? 4 : 3; line(r, mid);
    if (r.lanes.length === 4 && !grid) { ctx.strokeStyle = '#e5e7eb'; ctx.setLineDash([34, 22]); ctx.lineWidth = 3; line(r, (r.lanes[0].c + r.lanes[1].c) / 2); line(r, (r.lanes[2].c + r.lanes[3].c) / 2); ctx.setLineDash([]); }
  });
  function line(r, c) { ctx.beginPath(); if (r.axis === 'x') { ctx.moveTo(-ex, c); ctx.lineTo(G.WW + ex, c); } else { ctx.moveTo(c, r.lo); ctx.lineTo(c, r.hi); } ctx.stroke(); }
  if (!grid) {   // bike lanes on the main road (clearly green), curbs
    ctx.fillStyle = '#577261'; ctx.fillRect(-ex, G.y0, G.WW + 2 * ex, lvl.bike); ctx.fillRect(-ex, G.y1 - lvl.bike, G.WW + 2 * ex, lvl.bike);
    for (var bx = 40; bx < G.WW; bx += 700) { txt('🚲 bike lane', bx, G.y0 + lvl.bike / 2 + 5, { s: 13, c: '#d1fae5', b: 1 }); txt('🚲 bike lane', bx, G.y1 - lvl.bike / 2 + 5, { s: 13, c: '#d1fae5', b: 1 }); }
  }
  C.junctions.forEach(function (j) { ctx.fillStyle = grid ? '#ffffff' : STREET_TYPE[C.road[j.v].type].asphalt; ctx.fillRect(j.x0, j.y0, j.x1 - j.x0, j.y1 - j.y0); });
  // zebras, ramps, signals
  C.zebras.forEach(function (c) {
    ctx.fillStyle = grid ? 'rgba(60,64,67,.15)' : '#f3f4f6';
    if (c.main) { for (var y = c.y + 8; y < c.y + c.h - 6; y += 22) ctx.fillRect(c.x + 2, y, c.w - 4, 12); }
    else { for (var x = c.x + 6; x < c.x + c.w - 6; x += 22) ctx.fillRect(x, c.y + 2, 12, c.h - 4); }
    if (grid) return;
    if (c.main) { ramp(c.cx, c.y - 14, 1); ramp(c.cx, c.y + c.h + 14, 1); } else { ramp(c.x - 14, c.cy, 0); ramp(c.x + c.w + 14, c.cy, 0); }
    var gw = walkSig(c), cyc = simT % 24, left = Math.ceil(c.main ? (gw ? 12 - cyc : 24 - cyc) : (gw ? 24 - cyc : 12 - cyc));
    var sx2 = c.main ? c.cx + 52 : c.x + c.w + 30, sy2 = c.main ? c.y - 36 : c.cy - 50;
    ctx.fillStyle = '#111827'; rr(sx2 - 6, sy2 - 18, 62, 36, 9); ctx.fill(); ctx.fillStyle = gw ? '#22c55e' : '#ef4444'; ctx.beginPath(); ctx.arc(sx2 + 11, sy2, 11, 0, 7); ctx.fill();
    txt(gw ? '🚶' : '✋', sx2 + 11, sy2 + 5, { s: 12, a: 'center', c: '#fff' }); txt(Math.max(0, left) + 's', sx2 + 38, sy2 + 5, { s: 13, b: 1, a: 'center', c: gw ? '#86efac' : '#fca5a5' });
  });
  // building rows
  var BC = ['#ecd6b0', '#d8cdb9', '#e3d9c6', '#cfe5dd', '#d6d9e8', '#e9d5c3', '#d4d0e8'];
  C.B.forEach(function (b, i) {
    ctx.fillStyle = grid ? (b.door ? '#dadce0' : '#e3e5e8') : BC[i % BC.length]; ctx.fillRect(b.x0 + 4, b.y0, b.x1 - b.x0 - 8, b.y1 - b.y0);
    if (b.recess) { ctx.fillStyle = grid ? '#f8f9fa' : STREET_TYPE.residential.walk; ctx.fillRect(b.cx - 38, b.face > 0 ? b.y1 - 52 : b.y0, 76, 52); }
    if (!grid && b.row === 'B') { for (var s = 0; s < (b.x1 - b.x0 - 8) / 16; s++) { ctx.fillStyle = s % 2 ? '#fff' : ['#dc2626', '#0d9488', '#d97706'][i % 3]; ctx.fillRect(b.x0 + 4 + s * 16, b.y0, 16, 14); } }   // shop awnings on the commercial street
    if (!grid && b.door) { ctx.fillStyle = '#7a5a3a'; ctx.fillRect(b.cx - 18, b.face > 0 ? b.y1 - 10 : b.y0 - 2, 36, 12); }
    // labels: readable at any zoom (constant on-screen size), less important places hidden when zoomed far out
    var key = isStore(b) || b.kind === 'transit' || b.kind === 'clinic' || b.kind === 'school', z = cam.z;
    if (z < 0.3 && !key) return;
    var nm = z < 0.55 ? b.name.replace(/\s*[\u3000-\u9fff].*$/, '') || b.name : b.name, fs = Math.max(17, (key ? 13 : 11.5) / z);
    var ly = b.face > 0 ? b.y1 - 12 - fs * .5 : b.y0 + 14 + fs;
    txt((KIND_ICON[b.kind] || '') + ' ' + nm, b.cx, ly, { s: fs, b: 1, a: 'center', c: grid ? (isStore(b) ? '#137333' : '#5f6368') : '#3f3a33' });
  });
  ctx.fillStyle = grid ? '#e3e5e8' : '#a39e92'; G.segs.forEach(function (sg) { ctx.fillRect(sg[0] + 4, -150, sg[1] - sg[0] - 8, 20); ctx.fillRect(sg[0] + 4, 1420, sg[1] - sg[0] - 8, 20); });   // back alleys
  // street names with their type, and turn rules at junctions
  C.roads.forEach(function (r) {
    var lab = r.name + '  ·  ' + STREET_TYPE[r.type].label, col = grid ? '#5f6368' : 'rgba(255,255,255,.88)';
    var sk = Math.max(20, 15 / cam.z), shortLab = cam.z < 0.4 ? r.name : lab;   // street names: biggest labels on the map; type info only when zoomed in
    if (r.axis === 'x') { for (var x = 900; x < G.WW; x += 1900) txt(shortLab, x, (r.lanes.length === 4 ? (r.lanes[1].c + r.lanes[2].c) / 2 : (r.a + r.b) / 2) + sk * .3, { s: sk, b: 1, a: 'center', c: col }); }
    else [[-250], [G.y1 + G.swB + 120]].forEach(function (p) { ctx.save(); ctx.translate((r.a + r.b) / 2 + sk * .3, p[0]); ctx.rotate(-Math.PI / 2); txt(shortLab, 0, 0, { s: Math.max(18, 14 / cam.z), b: 1, a: 'center', c: col }); ctx.restore(); });
  });
  if (!grid) C.junctions.forEach(function (j) { tag2(j.x1 + 40, j.y0 - 18, '🚫↰ no left turn'); });
}
function tag2(x, y, s) { if (cam.z < .45) return; ctx.font = '700 11px -apple-system,sans-serif'; var w = ctx.measureText(s).width + 12; ctx.fillStyle = 'rgba(255,255,255,.92)'; rr(x - w / 2, y - 13, w, 18, 5); ctx.fill(); ctx.fillStyle = '#b91c1c'; ctx.textAlign = 'center'; ctx.fillText(s, x, y); ctx.textAlign = 'left'; }
