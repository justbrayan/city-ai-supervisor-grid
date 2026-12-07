/* Shanghai Trust Protocol v6 — street graph (pure logic, no DOM).
 * Sidewalk robot lanes are split into segments (edges) between key x positions;
 * crosswalks connect the north (N) and south (S) sidewalks. "Units" are narrow
 * passages that only fit one robot at a time (both directions share one lane).
 */
(function (root) {
  'use strict';

  /* spec = { sides:{N:[x...], S:[x...]}, crossings:[x...], crossLen, units:[{id,side,x0,x1,label,pockets:{W:{x,y},E:{x,y}}}] } */
  function buildGraph(spec) {
    var nodes = {}, edges = {}, adj = {};
    function node(side, x) {
      var id = side + x;
      if (!nodes[id]) { nodes[id] = { id: id, side: side, x: x }; adj[id] = []; }
      return id;
    }
    function edge(id, a, b, len, extra) {
      var e = { id: id, a: a, b: b, len: len };
      for (var k in extra) e[k] = extra[k];
      edges[id] = e; adj[a].push(id); adj[b].push(id);
    }
    ['N', 'S'].forEach(function (side) {
      var xs = (spec.sides[side] || []).concat(spec.crossings).slice().sort(function (p, q) { return p - q; })
        .filter(function (x, i, arr) { return i === 0 || x !== arr[i - 1]; });
      xs.forEach(function (x) { node(side, x); });
      for (var i = 1; i < xs.length; i++) {
        var x0 = xs[i - 1], x1 = xs[i], unit = null, vc = null;
        (spec.units || []).forEach(function (u) { if (u.side === side && x0 >= u.x0 && x1 <= u.x1) unit = u.id; });
        (spec.vroads || []).forEach(function (v) { if (x0 <= v.x0 && x1 >= v.x1) vc = { x0: v.x0, x1: v.x1 }; });   // crosses a side street on its zebra
        edge(side + x0 + '-' + x1, side + x0, side + x1, x1 - x0, { side: side, x0: x0, x1: x1, unit: unit, vcross: vc });
      }
    });
    spec.crossings.forEach(function (x) {
      edge('X' + x, 'N' + x, 'S' + x, spec.crossLen, { cross: true, x0: x, x1: x });
    });
    var units = {};
    (spec.units || []).forEach(function (u) {
      units[u.id] = { id: u.id, label: u.label || u.id, side: u.side, x0: u.x0, x1: u.x1, pockets: u.pockets,
        edges: Object.keys(edges).filter(function (k) { return edges[k].unit === u.id; }) };
    });
    return { nodes: nodes, edges: edges, adj: adj, units: units };
  }

  function other(e, n) { return e.a === n ? e.b : e.a; }

  /* Dijkstra. cost(edge, fromNode, toNode) -> seconds (Infinity = unusable).
   * Returns { edges:[{e,from,to}], cost } or null. */
  function graphPath(G, from, to, cost) {
    if (from === to) return { edges: [], cost: 0 };
    var dist = {}, prev = {}, done = {}, q = [from];
    dist[from] = 0;
    while (q.length) {
      var bi = 0;
      for (var i = 1; i < q.length; i++) if (dist[q[i]] < dist[q[bi]]) bi = i;
      var n = q.splice(bi, 1)[0];
      if (done[n]) continue;
      done[n] = true;
      if (n === to) break;
      G.adj[n].forEach(function (eid) {
        var e = G.edges[eid], m = other(e, n), c = cost(e, n, m);
        if (!isFinite(c) || done[m]) return;
        var d = dist[n] + c;
        if (dist[m] === undefined || d < dist[m]) { dist[m] = d; prev[m] = { e: eid, from: n }; q.push(m); }
      });
    }
    if (dist[to] === undefined) return null;
    var out = [], cur = to;
    while (cur !== from) { var p = prev[cur]; out.unshift({ e: p.e, from: p.from, to: cur }); cur = p.from; }
    return { edges: out, cost: dist[to] };
  }

  /* nearest node on a side to x */
  function nearestNode(G, side, x) {
    var best = null, bd = Infinity;
    for (var id in G.nodes) { var nd = G.nodes[id]; if (nd.side === side && Math.abs(nd.x - x) < bd) { bd = Math.abs(nd.x - x); best = id; } }
    return best;
  }

  /* the whole-city sidewalk graph (v6): built from CITY (city.js). Pure: no drawing, no DOM.
   * opt = { units: [P1 definition], zebraLen(z), step } */
  function buildCityGraph(C, opt) {
    var nodes = {}, edges = {}, adj = {}, units = {}, step = opt.step || 420;
    function node(id, x, y, info) { if (!nodes[id]) { nodes[id] = { id: id, x: x, y: y }; adj[id] = []; } for (var k in info) nodes[id][k] = info[k]; return id; }
    function edge(id, a, b, len, extra) { var e = { id: id, a: a, b: b, len: len }; for (var k in extra) e[k] = extra[k]; edges[id] = e; adj[a].push(id); adj[b].push(id); return e; }
    var RW = C.walks.filter(function (w) { return w.robot; }), H = RW.filter(function (w) { return w.axis === 'x'; }), V = RW.filter(function (w) { return w.axis === 'y'; });
    var mid = function (w) { return (w.a + w.b) / 2; };
    var touches = function (vw, hw) { return vw.pieces.some(function (p) { return Math.abs(p[0] - hw.b) < 4 || Math.abs(p[1] - hw.a) < 4; }); };
    var stationLists = [];
    // horizontal sidewalks
    H.forEach(function (w) {
      w.pieces.forEach(function (pc, pi) {
        var st = [];
        V.forEach(function (vw) { var c = mid(vw); if (c > pc[0] && c < pc[1] && touches(vw, w)) st.push({ u: c, id: node('J:' + w.id + '/' + vw.id, c, mid(w), { hw: w.id, vw: vw.id, junction: true }) }); });
        C.B.forEach(function (b) { if (b.door && b.walk === w.id && b.cx > pc[0] && b.cx < pc[1]) { b.node = node('D' + b.i, b.cx, mid(w), { hw: w.id, door: b.i, pocket: b.pocket || null }); st.push({ u: b.cx, id: b.node }); } });
        C.zebras.forEach(function (z) { if (z.main && z.road === 'wuding' && (w.id === 'wudingN' || w.id === 'wudingS') && z.cx > pc[0] && z.cx < pc[1] && !st.some(function (s) { return Math.abs(s.u - z.cx) < 1; })) st.push({ u: z.cx, id: node('Z' + w.id + '@' + z.cx, z.cx, mid(w), { hw: w.id }) }); });
        (opt.units || []).forEach(function (u) { if (u.walk === w.id) [u.x0, (u.x0 + u.x1) / 2, u.x1].forEach(function (x) { if (x > pc[0] && x < pc[1]) st.push({ u: x, id: node(w.id + '@' + x, x, mid(w), { hw: w.id }) }); }); });
        [pc[0] + 40, pc[1] - 40].forEach(function (x) { if (!st.some(function (s) { return Math.abs(s.u - x) < 70; })) st.push({ u: x, id: node(w.id + '@' + Math.round(x), x, mid(w), { hw: w.id }) }); });
        st.sort(function (p, q) { return p.u - q.u; });
        st = st.filter(function (s, i) { return i === 0 || Math.abs(s.u - st[i - 1].u) > 1 || s.id !== st[i - 1].id; });
        if (!w.narrow) for (var i = 1; i < st.length; i++) if (st[i].u - st[i - 1].u > step) { var x = (st[i].u + st[i - 1].u) / 2; st.splice(i, 0, { u: x, id: node(w.id + '@' + Math.round(x), x, mid(w), { hw: w.id }) }); }
        stationLists.push({ w: w, st: st });
      });
    });
    // vertical sidewalks (along the cross streets): from corner to corner
    V.forEach(function (w) {
      w.pieces.forEach(function (pc) {
        var st = [];
        H.forEach(function (hw) { if ((Math.abs(pc[0] - hw.b) < 4 || Math.abs(pc[1] - hw.a) < 4)) st.push({ u: mid(hw), id: 'J:' + hw.id + '/' + w.id }); });
        st.forEach(function (s) { if (!nodes[s.id]) node(s.id, mid(w), s.u, { vw: w.id, junction: true }); });
        st.sort(function (p, q) { return p.u - q.u; });
        if (!w.narrow && st.length === 2 && st[1].u - st[0].u > step) { var y = (st[0].u + st[1].u) / 2; st.splice(1, 0, { u: y, id: node(w.id + '@' + Math.round(y), mid(w), y, { vw: w.id }) }); }
        stationLists.push({ w: w, st: st });
      });
    });
    // edges along sidewalks
    stationLists.forEach(function (sl) {
      var w = sl.w;
      for (var i = 1; i < sl.st.length; i++) {
        var a = sl.st[i - 1], b = sl.st[i], id = w.id + ':' + Math.round(a.u) + '-' + Math.round(b.u);
        var ex = { walk: w.id, axis: w.axis, narrow: !!w.narrow, x0: w.axis === 'x' ? a.u : mid(w), x1: w.axis === 'x' ? b.u : mid(w), y0: w.axis === 'y' ? a.u : mid(w), y1: w.axis === 'y' ? b.u : mid(w) };
        (opt.units || []).forEach(function (u) { if (u.walk === w.id && a.u >= u.x0 && b.u <= u.x1) ex.unit = u.id; });
        var e = edge(id, a.id, b.id, b.u - a.u, ex);
        if (w.narrow) {   // a narrow sidewalk fits one robot: each segment is a coordination unit
          var uid = 'U:' + id, pk = function (nid, toward) {
            var n = nodes[nid]; if (n.pocket) return { x: n.pocket.x, y: n.pocket.y, label: 'doorway recess' };
            if (n.junction && w.axis === 'x') { var vw2 = C.walk[n.vw]; return { x: n.x, y: n.y + (vw2.pieces.some(function (p) { return Math.abs(p[1] - w.a) < 4; }) ? -58 : 58), label: 'corner' }; }
            if (n.junction) return { x: n.x + (w.side === 'W' ? -62 : 62), y: n.y, label: 'corner' };
            return { x: n.x, y: n.y, label: 'stop point' };
          };
          e.unit = uid;
          units[uid] = { id: uid, label: 'the narrow ' + w.name.replace(' (narrow)', '') + ' (' + Math.round(a.u / 30) + '–' + Math.round(b.u / 30) + ' m)', axis: w.axis, lo: a.u, hi: b.u, walk: w.id, narrow: true, pockets: { W: pk(a.id), E: pk(b.id) }, edges: [id] };
        }
      }
    });
    // zebra edges: across the main road, and across each cross street at every sidewalk level
    C.zebras.forEach(function (z) {
      if (z.main && z.road === 'wuding') {
        var na = nodeAt('wudingN', z.cx), nb = nodeAt('wudingS', z.cx); if (na && nb) edge('X' + z.cx, na, nb, opt.zebraLen, { cross: true, zb: z, axis: 'y', x0: z.cx, x1: z.cx, y0: z.y, y1: z.y + z.h });
      } else if (!z.main) {
        H.forEach(function (hw) {
          if (z.y > hw.b - 2 || z.y + z.h < hw.a + 2) return;
          var vs = V.filter(function (vw) { return vw.road === z.road; }), wl = vs.filter(function (v) { return v.side === 'W'; })[0], el = vs.filter(function (v) { return v.side === 'E'; })[0];
          if (!wl || !el) return;
          var a = 'J:' + hw.id + '/' + wl.id, b = 'J:' + hw.id + '/' + el.id;
          if (nodes[a] && nodes[b]) edge('Z:' + hw.id + ':' + z.road, a, b, (el.a + el.b) / 2 - (wl.a + wl.b) / 2 + 40, { cross: true, side: true, zb: z, walk: hw.id, axis: 'x', x0: (wl.a + wl.b) / 2, x1: (el.a + el.b) / 2, y0: mid(hw), y1: mid(hw) });
        });
      }
    });
    function nodeAt(wid, x) { var best = null, bd = 2; for (var id in nodes) { var n = nodes[id]; if (n.hw === wid && Math.abs(n.x - x) < bd) { bd = Math.abs(n.x - x); best = id; } } return best; }
    (opt.units || []).forEach(function (u) { units[u.id] = { id: u.id, label: u.label, axis: 'x', lo: u.x0, hi: u.x1, walk: u.walk, pockets: u.pockets, edges: Object.keys(edges).filter(function (k) { return edges[k].unit === u.id; }) }; });
    return { nodes: nodes, edges: edges, adj: adj, units: units };
  }
  function nearestXY(G, x, y, maxd) { var best = null, bd = maxd || Infinity; for (var id in G.nodes) { var n = G.nodes[id], d = Math.hypot(n.x - x, n.y - y); if (d < bd) { bd = d; best = id; } } return best; }
  root.buildCityGraph = buildCityGraph;
  root.graphNearestXY = nearestXY;
  root.buildGraph = buildGraph;
  root.graphPath = graphPath;
  root.graphNearest = nearestNode;
})(typeof globalThis !== 'undefined' ? globalThis : this);
