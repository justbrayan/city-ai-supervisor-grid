/* Shanghai Trust Protocol v6 — road vehicles on the shared city road network (city.js).
 * Cars only ever exist on a road lane. Rules: drive on the right in your lane, follow the car ahead,
 * stop for red at junctions and for zebras (walk signal or someone on it), never enter a junction
 * box you can't leave, right turns from the outer lane only, no left turns (signposted).
 * Junction phases match the pedestrian signals: east–west roads move while the side-street zebras
 * show walk (sigV), north–south roads move while the main zebras show walk (sigMain).
 * Roads continue beyond the map edge, so cars leaving the district re-enter as new through traffic.
 */
var CAR_COLS = ['#94a3b8', '#e5e7eb', '#cbd5e1', '#9fb4c7', '#f1f5f9', '#1f2937', '#b91c1c', '#1d4ed8'];
var CAR_HALF = 34;

function roadGreen(r) { return r.axis === 'x' ? sigV() : sigMain(); }
function greenLeft(r) { var t = simT % 24; return r.axis === 'x' ? 24 - t : 12 - t; }   // seconds of green left (phases are 12 s each)
function roadSpan(r) { return r.axis === 'x' ? [-120, g.WW + 120] : [r.lo + 40, r.hi - 40]; }
function carXY(c) { var r = CITY.road[c.road], ln = r.lanes[c.li]; if (r.axis === 'x') { c.x = c.along; c.y = ln.c; } else { c.y = c.along; c.x = ln.c; } c.vert = r.axis === 'y' ? 1 : 0; c.v = c.dir * Math.max(.1, c.spd); }
function mkCar(r, li, along) { var c = { road: r.id, li: li, dir: r.lanes[li].dir, along: along, top: r.speed * (.85 + Math.random() * .3), spd: r.speed * .6, c: CAR_COLS[Math.floor(Math.random() * CAR_COLS.length)], stillT: 0 }; carXY(c); return c; }
function trafficInit() {
  var out = [];
  CITY.roads.forEach(function (r) {
    var per = Math.max(1, Math.round(r.cars / r.lanes.length)), sp = roadSpan(r);
    r.lanes.forEach(function (ln, li) { for (var k = 0; k < per; k++) out.push(mkCar(r, li, sp[0] + (k + .2 + Math.random() * .5) * (sp[1] - sp[0]) / per)); });
  });
  return out;
}
/* the outermost (right-hand) lane for a direction on a road */
function outerLane(r, dir) {
  var best = -1;
  r.lanes.forEach(function (ln, i) {
    if (ln.dir !== dir) return;
    // right-hand side: eastbound → south (bigger y), westbound → north, southbound → west (smaller x), northbound → east
    var score = r.axis === 'x' ? (dir > 0 ? ln.c : -ln.c) : (dir > 0 ? -ln.c : ln.c);
    if (best < 0 || score > (r.axis === 'x' ? (dir > 0 ? r.lanes[best].c : -r.lanes[best].c) : (dir > 0 ? -r.lanes[best].c : r.lanes[best].c))) best = i;
  });
  return best;
}
function rightTurnOf(r, dir) {   // the road direction you end up in after a right turn
  if (r.axis === 'x') return { axis: 'y', dir: dir > 0 ? 1 : -1 };     // east → south, west → north
  return { axis: 'x', dir: dir > 0 ? -1 : 1 };                           // south → west, north → east
}
function trafficTick(dt) {
  CITY.zebras.forEach(function (z) {   // is anyone (person, robot, inspector) on this zebra?
    z._occ = ALL.some(function (e) { return e.x > z.x - 4 && e.x < z.x + z.w + 4 && e.y > z.y - 4 && e.y < z.y + z.h + 4; }) || (player.x > z.x && player.x < z.x + z.w && player.y > z.y && player.y < z.y + z.h);
  });
  var byLane = {};
  cars.forEach(function (c) { var k = c.road + ':' + c.li; (byLane[k] = byLane[k] || []).push(c); });
  cars.forEach(function (c) {
    var r = CITY.road[c.road], stopAt = Infinity, red = false, turnAt = null;
    // 1) follow the car ahead in this lane
    if (!(c.ghostT > simT)) (byLane[c.road + ':' + c.li] || []).forEach(function (o) { if (o === c) return; var d = (o.along - c.along) * c.dir; if (d > 0 && d < 260) stopAt = Math.min(stopAt, d - 2 * CAR_HALF - 16); });
    // 2) junctions on this road: red light, no box blocking, right turns
    CITY.junctions.forEach(function (j) {
      if (j[r.axis === 'x' ? 'h' : 'v'] !== r.id) return;
      var e0 = r.axis === 'x' ? (c.dir > 0 ? j.x0 : j.x1) : (c.dir > 0 ? j.y0 : j.y1), e1 = r.axis === 'x' ? (c.dir > 0 ? j.x1 : j.x0) : (c.dir > 0 ? j.y1 : j.y0);
      var dEntry = (e0 - c.along) * c.dir - CAR_HALF, inside = (c.along - e0) * c.dir > -CAR_HALF && (c.along - e1) * c.dir < CAR_HALF;
      if (dEntry > -3 && dEntry < 160) {
        if (c.turnJ !== j.id) { c.turnJ = j.id; c.turnR = c.li === outerLane(r, c.dir) && Math.random() < (r.type === 'main' ? .3 : .45); }
        var exitBlocked = (byLane[c.road + ':' + c.li] || []).some(function (o) { if (o === c) return false; var d = (o.along - e1) * c.dir; return d > -CAR_HALF && d < 2 * CAR_HALF + 24 && o.spd < 20; });
        var canStop = dEntry > c.spd * c.spd / (2 * 520) + 4;   // amber: in the last 1.5 s of green, stop if you still can
        var crossBusy = cars.some(function (o) { return o.road !== c.road && o.road === j[r.axis === 'x' ? 'v' : 'h'] && o.x > j.x0 && o.x < j.x1 && o.y > j.y0 && o.y < j.y1; });
        if (!roadGreen(r) || (greenLeft(r) < 1.5 && canStop)) { stopAt = Math.min(stopAt, dEntry - 2); red = true; }
        else if ((exitBlocked && !c.turnR) || (crossBusy && canStop)) stopAt = Math.min(stopAt, dEntry - 2);
      }
      if ((inside || (dEntry > -3 && dEntry < 160)) && c.turnJ === j.id && c.turnR) {
        var tr = rightTurnOf(r, c.dir), nr = CITY.road[r.axis === 'x' ? j.v : j.h], nl = outerLane(nr, tr.dir);
        if (nl >= 0) turnAt = { road: nr, li: nl, dir: tr.dir, at: nr.lanes[nl].c };
      }
    });
    // 3) zebras on this road: stop on walk, or when someone is on it
    CITY.zebras.forEach(function (z) {
      if (z.road !== r.id) return;
      var zc = r.axis === 'x' ? z.cx : z.cy, half = (r.axis === 'x' ? z.w : z.h) / 2, dEntry = ((zc - half * c.dir) - c.along) * c.dir - CAR_HALF, onIt = Math.abs(c.along - zc) < half + CAR_HALF;
      if (dEntry > -3 && dEntry < 130 && !onIt && (walkSig(z) || z._occ)) { stopAt = Math.min(stopAt, dEntry - 2); if (walkSig(z)) red = true; }
    });
    // speed: brake to the stop point, otherwise accelerate to this road's speed
    var want = stopAt < 0 ? 0 : Math.min(c.top, stopAt * 2.4);
    c.spd = want < c.spd ? Math.max(want, c.spd - 520 * dt) : Math.min(want, c.spd + 150 * dt);
    var step = c.spd * dt; if (stopAt >= 0 && step > stopAt) step = Math.max(0, stopAt);
    var before = c.along; c.along += step * c.dir;
    // right turn: switch roads when the car reaches the target lane's line
    if (turnAt && (before - turnAt.at) * c.dir <= 0 && (c.along - turnAt.at) * c.dir >= 0) {
      var pos = r.axis === 'x' ? r.lanes[c.li].c : r.lanes[c.li].c;
      c.road = turnAt.road.id; c.li = turnAt.li; c.dir = turnAt.dir; c.along = pos; c.turnJ = null; c.turnR = false; c.spd *= .6; c.turnedT = simT;
      r = turnAt.road;
    }
    var sp = roadSpan(r); if (c.dir > 0 && c.along > sp[1]) c.along = sp[0]; if (c.dir < 0 && c.along < sp[0]) c.along = sp[1];   // through traffic
    carXY(c);
    // fail-safe: stopped for a long time without a red light → creep past (no permanent jams)
    c.stillT = c.spd < 2 ? c.stillT + dt : 0;
    if (c.stillT > 25 && !red) { c.ghostT = simT + 2.5; c.stillT = 0; }
  });
}
