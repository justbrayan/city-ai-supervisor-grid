#!/usr/bin/env python3
"""Shanghai Trust Protocol — convert an OpenStreetMap export into simulation map data (run offline, once).

    python3 tools/osm/build_map.py [data/osm/source/map.osm] [data/osm]

Standard library only. Reads the raw OSM XML (never modified) and writes:
    map-metadata.json       bounds, projection, source, licence, counts, data gaps, assumptions
    street-network.json     graph nodes + road segments; directed CAR graph (one-ways, access), turn restrictions
    pedestrian-network.json undirected FOOT and ROBOT graphs on the same node ids, crossings
    buildings.json          footprints (local metres + lat/lon centroid)
    businesses.json         restaurants / cafes / shops / services, snapped to the robot network
    shanghai-map.geojson    everything above as WGS84 GeoJSON (for GIS / Unity importers)
    preview-data.js         compact copy for preview.html (file:// friendly, no XML parsing in the browser)

Every feature keeps its OSM id and original tags. Anything NOT in the OSM data is marked as an assumption
("assumed": true / "source": "assumption") and listed in map-metadata.json — nothing is invented and presented as real.

Projection: local tangent-plane (equirectangular about the bounds centre), metres, x east, y SOUTH (canvas / screen
convention; Unity importers flip y). Error < 0.05 % across 1 km. Lat/lon kept on every node as source metadata.
"""
import json, math, os, sys, xml.etree.ElementTree as ET
from collections import defaultdict, deque
import heapq

SRC = sys.argv[1] if len(sys.argv) > 1 else 'data/osm/source/map.osm'
OUT = sys.argv[2] if len(sys.argv) > 2 else 'data/osm'
R = 6378137.0

root = ET.parse(SRC).getroot()
b = root.find('bounds')
BOUNDS = {k: float(b.get(k)) for k in ('minlat', 'minlon', 'maxlat', 'maxlon')}
LAT0 = (BOUNDS['minlat'] + BOUNDS['maxlat']) / 2
LON0 = (BOUNDS['minlon'] + BOUNDS['maxlon']) / 2
KX = math.cos(math.radians(LAT0)) * R * math.pi / 180
KY = R * math.pi / 180

def xy(lat, lon):
    return (round((lon - LON0) * KX, 2), round(-(lat - LAT0) * KY, 2))

def tags(e):
    return {t.get('k'): t.get('v') for t in e.findall('tag')}

NODES = {}
NTAGS = {}
for n in root.findall('node'):
    nid = int(n.get('id')); lat = float(n.get('lat')); lon = float(n.get('lon'))
    NODES[nid] = (lat, lon)
    t = tags(n)
    if t: NTAGS[nid] = t
WAYS = {}
for w in root.findall('way'):
    WAYS[int(w.get('id'))] = {'nodes': [int(nd.get('ref')) for nd in w.findall('nd')], 'tags': tags(w)}
RELS = []
for r in root.findall('relation'):
    RELS.append({'id': int(r.get('id')), 'tags': tags(r), 'members': [{'type': m.get('type'), 'ref': int(m.get('ref')), 'role': m.get('role')} for m in r.findall('member')]})

def inside(nid):
    lat, lon = NODES[nid]
    return BOUNDS['minlat'] <= lat <= BOUNDS['maxlat'] and BOUNDS['minlon'] <= lon <= BOUNDS['maxlon']

def seglen(a, b):
    (x1, y1), (x2, y2) = xy(*NODES[a]), xy(*NODES[b])
    return math.hypot(x2 - x1, y2 - y1)

# ---------------------------------------------------------------- access rules (documented in metadata)
CAR = {'motorway', 'trunk', 'primary', 'secondary', 'tertiary', 'unclassified', 'residential', 'living_street', 'service',
       'motorway_link', 'trunk_link', 'primary_link', 'secondary_link', 'tertiary_link'}
FOOT_ONLY = {'footway', 'pedestrian', 'path', 'steps', 'corridor'}
NO_FOOT = {'motorway', 'motorway_link', 'trunk', 'trunk_link'}
SIDEWALK_ASSUMED = {'primary', 'secondary', 'tertiary', 'unclassified', 'residential',
                    'primary_link', 'secondary_link', 'tertiary_link'}   # streets in central Shanghai have sidewalks; geometry not mapped here
SHARED = {'service', 'living_street'}   # lanes (弄) / alleys: people, bikes and robots share the carriageway
NARROW = {'alley', 'parking_aisle', 'driveway'}
# [ASSUMPTION, 2026-12] sidewalk width per street class (OSM has no width / sidewalk tags here). Design target: about five people
# abreast on a standard sidewalk and two delivery robots passing; relative order kept; lanes / alleys stay narrow (shared space).
ASSUMED_SIDEWALK_W = {'primary': 5.0, 'secondary': 4.5, 'tertiary': 4.0, 'unclassified': 3.5, 'residential': 3.0}
LANE_W = 3.2

def no(v): return v in ('no', 'private')

def access(t):
    h = t.get('highway')
    a = {'car_fwd': False, 'car_bwd': False, 'foot': False, 'bike_fwd': False, 'bike_bwd': False, 'robot': False}
    if not h or t.get('area') == 'yes' or h in ('construction', 'proposed', 'platform', 'bus_stop', 'elevator'): return None
    gen = t.get('access')
    car = h in CAR and not no(gen) and not no(t.get('motor_vehicle')) and not no(t.get('vehicle')) and t.get('motorcar') != 'no'
    ow = t.get('oneway', 'no'); fwd, bwd = True, True
    if ow in ('yes', 'true', '1'): bwd = False
    elif ow == '-1': fwd = False
    if car: a['car_fwd'], a['car_bwd'] = fwd, bwd
    foot = h not in NO_FOOT and t.get('foot') != 'no' and not (no(gen) and t.get('foot') not in ('yes', 'designated', 'permissive'))
    a['foot'] = foot
    bike = (h not in NO_FOOT and h != 'steps' and t.get('bicycle') != 'no' and not no(gen)) or t.get('bicycle') in ('yes', 'designated')
    if h in ('footway', 'pedestrian') and t.get('bicycle') not in ('yes', 'designated'): bike = False
    if bike:
        a['bike_fwd'] = fwd or t.get('oneway:bicycle') == 'no'
        a['bike_bwd'] = bwd or t.get('oneway:bicycle') == 'no' or t.get('cycleway') in ('opposite', 'opposite_lane', 'opposite_track')
    # robots: on foot-accessible ways, never on steps, never on private ways; on streets they use the (assumed) sidewalk
    a['robot'] = foot and h != 'steps' and not no(gen) and t.get('wheelchair') != 'no'
    return a

# ---------------------------------------------------------------- split ways into graph segments at shared nodes
HW = {wid: w for wid, w in WAYS.items() if 'highway' in w['tags'] and access(w['tags']) is not None
      and w['tags'].get('tunnel') != 'yes' and w['tags'].get('railway') is None}
use = defaultdict(int)
for w in HW.values():
    for i, nid in enumerate(w['nodes']):
        use[nid] += 1 if 0 < i < len(w['nodes']) - 1 else 2   # endpoints always graph nodes
crossing_nodes = {nid for nid, t in NTAGS.items() if t.get('highway') in ('crossing', 'traffic_signals') or 'crossing' in t}
gnodes = {nid for nid, c in use.items() if c >= 2} | {nid for nid in crossing_nodes if nid in use}

SEG = []
for wid, w in sorted(HW.items()):
    t = w['tags']; a = access(t); ns = [n for n in w['nodes'] if n in NODES]
    start = 0
    for i in range(1, len(ns)):
        if ns[i] in gnodes or i == len(ns) - 1:
            part = ns[start:i + 1]
            if len(part) >= 2 and part[0] != part[-1]:
                L = sum(seglen(part[k], part[k + 1]) for k in range(len(part) - 1))
                h = t['highway']
                lanes = t.get('lanes')
                width = t.get('width')
                cw = None
                if width:
                    try: cw = float(width.replace('m', '').strip())
                    except ValueError: cw = None
                seg = {'id': 'w%d_%d' % (wid, len(SEG)), 'osm_way': wid, 'a': part[0], 'b': part[-1], 'nodes': part,
                       'name': t.get('name', ''), 'name_en': t.get('name:en', ''), 'highway': h, 'length_m': round(L, 2),
                       'oneway': not (a['car_fwd'] and a['car_bwd']) and (a['car_fwd'] or a['car_bwd']),
                       'lanes': int(lanes) if lanes and lanes.isdigit() else None,
                       'width_m': cw, 'width_source': 'osm' if cw else None,
                       'carriageway_m_est': (cw or (int(lanes) * LANE_W if lanes and lanes.isdigit() else None)),
                       'cycleway': t.get('cycleway') or t.get('cycleway:both') or t.get('cycleway:left') or t.get('cycleway:right'),
                       'maxspeed': t.get('maxspeed'), 'service': t.get('service'),
                       'sidewalk': t.get('sidewalk') or ('assumed_both' if h in SIDEWALK_ASSUMED else 'shared_space' if h in SHARED else 'n/a'),
                       'sidewalk_mapped': 'sidewalk' in t,
                       'sidewalk_w_est': ASSUMED_SIDEWALK_W.get(h) if h in SIDEWALK_ASSUMED else None,
                       'narrow': (t.get('service') in NARROW) or h in ('footway', 'path', 'steps') or (h == 'living_street'),
                       'access': a, 'tags': t}
                SEG.append(seg)
            start = i

used_nodes = sorted({s['a'] for s in SEG} | {s['b'] for s in SEG})
def node_rec(nid):
    lat, lon = NODES[nid]; x, y = xy(lat, lon); t = NTAGS.get(nid, {})
    deg = sum(1 for s in SEG if s['a'] == nid or s['b'] == nid)
    r = {'id': nid, 'x': x, 'y': y, 'lat': lat, 'lon': lon, 'degree': deg, 'in_bounds': inside(nid)}
    if t.get('highway') == 'traffic_signals': r['signals'] = True
    if t.get('highway') == 'crossing' or 'crossing' in t: r['crossing'] = t.get('crossing', 'yes')
    if t: r['tags'] = t
    return r
GN = {nid: node_rec(nid) for nid in used_nodes}

def poly(ns): return [list(xy(*NODES[n])) for n in ns if n in NODES]

# ---------------------------------------------------------------- graphs
def graph(mode):
    E = []
    for s in SEG:
        a = s['access']
        if mode == 'car':
            if a['car_fwd']: E.append({'seg': s['id'], 'from': s['a'], 'to': s['b'], 'len': s['length_m']})
            if a['car_bwd']: E.append({'seg': s['id'], 'from': s['b'], 'to': s['a'], 'len': s['length_m']})
        elif mode == 'foot' and a['foot']:
            E.append({'seg': s['id'], 'a': s['a'], 'b': s['b'], 'len': s['length_m'], 'kind': s['sidewalk'] if s['highway'] not in FOOT_ONLY else s['highway']})
        elif mode == 'robot' and a['robot']:
            E.append({'seg': s['id'], 'a': s['a'], 'b': s['b'], 'len': s['length_m'], 'narrow': s['narrow'], 'kind': s['sidewalk'] if s['highway'] not in FOOT_ONLY else s['highway']})
    return E
CARG, FOOTG, ROBOTG = graph('car'), graph('foot'), graph('robot')

def adj_of(E, directed):
    adj = defaultdict(list)
    for e in E:
        if directed: adj[e['from']].append((e['to'], e['len'], e['seg']))
        else:
            adj[e['a']].append((e['b'], e['len'], e['seg'])); adj[e['b']].append((e['a'], e['len'], e['seg']))
    return adj

def components(E):
    adj = adj_of(E, False) if 'a' in (E[0] if E else {}) else adj_of([{'a': e['from'], 'b': e['to'], 'len': e['len'], 'seg': e['seg']} for e in E], False)
    seen, comps = set(), []
    for n in adj:
        if n in seen: continue
        q = deque([n]); seen.add(n); c = []
        while q:
            u = q.popleft(); c.append(u)
            for v, _, _ in adj[u]:
                if v not in seen: seen.add(v); q.append(v)
        comps.append(c)
    comps.sort(key=len, reverse=True)
    return comps

def dijkstra(adj, s, t, banned=frozenset()):
    D = {s: 0}; P = {}; pq = [(0, s)]
    while pq:
        d, u = heapq.heappop(pq)
        if u == t: break
        if d > D.get(u, 1e18): continue
        for v, L, sid in adj[u]:
            if sid in banned: continue
            nd = d + L
            if nd < D.get(v, 1e18): D[v] = nd; P[v] = (u, sid); heapq.heappush(pq, (nd, v))
    if t not in D: return None
    path, u = [], t
    while u != s: u, sid = P[u]; path.append(sid)
    return D[t], path[::-1]

# ---------------------------------------------------------------- buildings
def ring_area(pts):
    return abs(sum(pts[i][0] * pts[(i + 1) % len(pts)][1] - pts[(i + 1) % len(pts)][0] * pts[i][1] for i in range(len(pts)))) / 2
def centroid(pts):
    x = sum(p[0] for p in pts) / len(pts); y = sum(p[1] for p in pts) / len(pts); return [round(x, 2), round(y, 2)]
def pip(x, y, pts):
    c = False; j = len(pts) - 1
    for i in range(len(pts)):
        xi, yi = pts[i]; xj, yj = pts[j]
        if ((yi > y) != (yj > y)) and (x < (xj - xi) * (y - yi) / ((yj - yi) or 1e-9) + xi): c = not c
        j = i
    return c

BLD = []
for wid, w in sorted(WAYS.items()):
    t = w['tags']
    if 'building' not in t and 'building:part' not in t: continue
    ns = [n for n in w['nodes'] if n in NODES]
    if len(ns) < 4: continue
    pts = poly(ns[:-1] if ns[0] == ns[-1] else ns)
    c = centroid(pts); lat0 = sum(NODES[n][0] for n in ns) / len(ns); lon0 = sum(NODES[n][1] for n in ns) / len(ns)
    BLD.append({'id': 'w%d' % wid, 'osm': {'type': 'way', 'id': wid}, 'name': t.get('name', ''), 'name_en': t.get('name:en', ''),
                'building': t.get('building') or 'part', 'levels': t.get('building:levels'), 'area_m2': round(ring_area(pts), 1),
                'centroid': c, 'lat': round(lat0, 7), 'lon': round(lon0, 7), 'footprint': pts, 'tags': t})
for r in RELS:
    t = r['tags']
    if t.get('type') == 'multipolygon' and 'building' in t:
        outers = [m['ref'] for m in r['members'] if m['type'] == 'way' and m['role'] == 'outer' and m['ref'] in WAYS]
        for ow in outers:
            ns = [n for n in WAYS[ow]['nodes'] if n in NODES]
            if len(ns) < 4: continue
            pts = poly(ns[:-1]); BLD.append({'id': 'r%d_%d' % (r['id'], ow), 'osm': {'type': 'relation', 'id': r['id'], 'outer_way': ow}, 'name': t.get('name', ''), 'name_en': t.get('name:en', ''),
                'building': t.get('building'), 'levels': t.get('building:levels'), 'area_m2': round(ring_area(pts), 1), 'centroid': centroid(pts),
                'lat': round(sum(NODES[n][0] for n in ns) / len(ns), 7), 'lon': round(sum(NODES[n][1] for n in ns) / len(ns), 7), 'footprint': pts, 'tags': t})

# ---------------------------------------------------------------- businesses (POIs)
FOOD = {'restaurant', 'cafe', 'fast_food', 'bar', 'ice_cream', 'food_court', 'pub'}
SERVICE = {'bank', 'school', 'kindergarten', 'hospital', 'clinic', 'pharmacy', 'post_office', 'arts_centre', 'atm', 'library', 'cinema', 'theatre'}
STREET_FURNITURE = {'waste_basket', 'telephone', 'bicycle_parking', 'post_box', 'toilets', 'bench', 'vending_machine', 'parking'}
radj = adj_of(ROBOTG, False)
robot_nodes = [GN[n] for n in radj]
def snap(x, y):
    best, bd = None, 1e18
    for s in SEG:
        if not s['access']['robot']: continue
        pts = poly(s['nodes'])
        for k in range(len(pts) - 1):
            (x1, y1), (x2, y2) = pts[k], pts[k + 1]; dx, dy = x2 - x1, y2 - y1; L2 = dx * dx + dy * dy or 1e-9
            u = max(0, min(1, ((x - x1) * dx + (y - y1) * dy) / L2)); px, py = x1 + u * dx, y1 + u * dy; d = math.hypot(px - x, py - y)
            if d < bd:
                ends = (s['a'], s['b']); da = math.hypot(GN[s['a']]['x'] - px, GN[s['a']]['y'] - py); db = math.hypot(GN[s['b']]['x'] - px, GN[s['b']]['y'] - py)
                bd, best = d, {'seg': s['id'], 'x': round(px, 2), 'y': round(py, 2), 'dist_m': round(d, 1), 'node': ends[0] if da <= db else ends[1], 'street': s['name'] or s['name_en']}
    return best

def bld_of(x, y):
    for bl in BLD:
        if pip(x, y, bl['footprint']): return bl['id']
    return None

BIZ = []
def add_poi(kind, oid, lat, lon, t, fromway=None):
    am, sh = t.get('amenity'), t.get('shop')
    if am in STREET_FURNITURE: return
    if am in FOOD: cat = 'food'
    elif sh: cat = 'shop'
    elif am in SERVICE or t.get('tourism') or t.get('office'): cat = 'service'
    else: return
    x, y = xy(lat, lon)
    rec = {'id': '%s%d' % (kind[0], oid), 'osm': {'type': kind, 'id': oid}, 'category': cat,
           'type': am or ('shop:' + sh if sh else t.get('tourism') or ('office:' + t.get('office', ''))),
           'name': t.get('name', ''), 'name_en': t.get('name:en', ''), 'cuisine': t.get('cuisine'), 'x': x, 'y': y, 'lat': lat, 'lon': lon,
           'in_bounds': BOUNDS['minlat'] <= lat <= BOUNDS['maxlat'] and BOUNDS['minlon'] <= lon <= BOUNDS['maxlon'],
           'building': bld_of(x, y), 'robot_access': snap(x, y), 'tags': t}
    # deployment = an ASSUMPTION: food businesses and grocery-type shops could dispatch delivery robots
    rec['robot_depot_candidate'] = cat == 'food' or sh in ('convenience', 'supermarket', 'bakery', 'greengrocer', 'tea', 'deli')
    rec['robot_depot_source'] = 'assumption (business type)' if rec['robot_depot_candidate'] else None
    BIZ.append(rec)
for nid, t in sorted(NTAGS.items()):
    if 'amenity' in t or 'shop' in t or 'tourism' in t or 'office' in t:
        add_poi('node', nid, NODES[nid][0], NODES[nid][1], t)
for wid, w in sorted(WAYS.items()):
    t = w['tags']
    if ('amenity' in t or 'shop' in t) and 'highway' not in t:
        ns = [n for n in w['nodes'] if n in NODES]
        if ns: add_poi('way', wid, sum(NODES[n][0] for n in ns) / len(ns), sum(NODES[n][1] for n in ns) / len(ns), t)

# ---------------------------------------------------------------- other context (landuse, rail, transit)
CTX = []
for wid, w in sorted(WAYS.items()):
    t = w['tags']
    if any(k in t for k in ('landuse', 'leisure')) and len(w['nodes']) > 3:
        CTX.append({'id': 'w%d' % wid, 'kind': t.get('landuse') or t.get('leisure'), 'name': t.get('name', ''), 'polygon': poly(w['nodes']), 'tags': t})
TRANSIT = []
for nid, t in sorted(NTAGS.items()):
    if t.get('railway') == 'subway_entrance' or t.get('highway') == 'bus_stop' or t.get('railway') == 'station':
        x, y = xy(*NODES[nid]); TRANSIT.append({'id': nid, 'kind': t.get('railway') or t.get('highway'), 'name': t.get('name', ''), 'name_en': t.get('name:en', ''), 'x': x, 'y': y, 'lat': NODES[nid][0], 'lon': NODES[nid][1], 'tags': t})
RAIL = [{'osm_way': wid, 'name': w['tags'].get('name', ''), 'tunnel': w['tags'].get('tunnel'), 'line': poly(w['nodes'])} for wid, w in sorted(WAYS.items()) if w['tags'].get('railway') == 'subway']
TURN = [{'osm_relation': r['id'], 'restriction': r['tags'].get('restriction'), 'from_way': next((m['ref'] for m in r['members'] if m['role'] == 'from'), None),
         'via_node': next((m['ref'] for m in r['members'] if m['role'] == 'via' and m['type'] == 'node'), None), 'to_way': next((m['ref'] for m in r['members'] if m['role'] == 'to'), None)}
        for r in RELS if r['tags'].get('type') == 'restriction']

# ---------------------------------------------------------------- checks: connectivity, routes, alternatives
def comp_stats(E, name):
    if not E: return {'graph': name, 'edges': 0}
    cs = components(E); tot = sum(len(c) for c in cs)
    return {'graph': name, 'edges': len(E), 'nodes': tot, 'components': len(cs), 'largest_component_nodes': len(cs[0]), 'largest_share': round(len(cs[0]) / tot, 3)}
STATS = [comp_stats(CARG, 'car'), comp_stats(FOOTG, 'foot'), comp_stats(ROBOTG, 'robot')]
main_robot = set(components(ROBOTG)[0])
depots = [b for b in BIZ if b['robot_depot_candidate'] and b['in_bounds'] and b['robot_access']]
dests = [b for b in BLD if b['area_m2'] > 60]
pairs, ok, alt_ok, alt_tested = 0, 0, 0, 0
import random
rng = random.Random(1)
for d in depots:
    for bl in rng.sample(dests, min(6, len(dests))):
        s = d['robot_access']['node']; sb = snap(*bl['centroid']); t = sb and sb['node']
        if not t or s == t: continue
        pairs += 1; r = dijkstra(radj, s, t)
        if r:
            ok += 1
            if len(r[1]) >= 2 and alt_tested < 200:   # block the busiest segment of the route: is there still a way?
                alt_tested += 1; mid = r[1][len(r[1]) // 2]
                if dijkstra(radj, s, t, frozenset([mid])): alt_ok += 1
ROUTES = {'robot_depots_tested': len(depots), 'pairs': pairs, 'routable': ok, 'routable_share': round(ok / pairs, 3) if pairs else None,
          'alternative_tests': alt_tested, 'alternative_found': alt_ok, 'alternative_share': round(alt_ok / alt_tested, 3) if alt_tested else None}

# ---------------------------------------------------------------- write files
os.makedirs(OUT, exist_ok=True)
def dump(name, obj, compact=True):
    with open(os.path.join(OUT, name), 'w', encoding='utf-8') as f:
        json.dump(obj, f, ensure_ascii=False, separators=(',', ':') if compact else None, indent=None if compact else 1)

dump('landuse.json', [{'id': c['id'], 'kind': c['kind'], 'name': c['name'], 'polygon': c['polygon']} for c in CTX])   # land-use / leisure areas (Unity: placeholder blocks where OSM has no building outlines)
street_names = sorted({(s['name'], s['name_en'], s['highway']) for s in SEG if s['name'] or s['name_en']})
GAPS = [
    'Sidewalks are not mapped as separate ways (0 ways with sidewalk=* or footway=sidewalk). Robot/pedestrian routes follow street centrelines; sidewalk position and width are simulation assumptions.',
    'No width=* tags on any street; carriageway width is estimated from lanes=* (3.2 m per lane) where present, otherwise unknown.',
    'Only %d mapped crossing nodes and %d traffic-signal nodes; most intersections have no mapped crossings. Crossing at junctions is an assumption.' % (sum(1 for n in GN.values() if 'crossing' in n), sum(1 for n in GN.values() if n.get('signals'))),
    'Many restaurants/shops have no name (only amenity/shop type). Opening hours, entrances and delivery access are not mapped.',
    'Building footprints rarely carry names or addresses; building:levels is sparse.',
    'Bike lanes only as tags on %d road segments (cycleway=*); no separate cycleway geometry.' % sum(1 for s in SEG if s['cycleway']),
    'The export includes whole ways that cross the bounding box, so some streets extend outside it (in_bounds=false on those nodes).',
    'Subway lines are underground (tunnel); they are context only and not part of any surface network.',
    'Lanes (弄, service=alley) are mapped only partly; many residential lane interiors are missing, so some buildings snap to the nearest street instead of their real entrance.']
ASSUME = {
    'sidewalk': 'streets of class %s are assumed to have sidewalks on both sides (estimated widths %s m); service/living_street are shared space' % (sorted(SIDEWALK_ASSUMED), ASSUMED_SIDEWALK_W),
    'robots': 'robots may use foot-accessible ways except steps, private ways and wheelchair=no; on streets they stay on the (assumed) sidewalk, never the carriageway',
    'cars': 'cars use motor-vehicle highway classes; oneway respected; access/motor_vehicle=no respected; turn restrictions exported but not yet applied by the router',
    'crossing': 'pedestrians/robots may cross at any shared graph node (junction); mapped crossing/signal nodes are flagged',
    'robot_depots': 'food businesses and grocery-type shops are candidate robot dispatch points (business type only; no real robot operator data)',
    'lane_width': '3.2 m per car lane when only lanes=* is known'}
META = {'name': 'West Nanjing Road, Jing\'an District, Shanghai', 'source_file': os.path.relpath(SRC, OUT), 'generator': root.get('generator'),
        'bounds': BOUNDS, 'bounds_m': {'width': round((BOUNDS['maxlon'] - BOUNDS['minlon']) * KX, 1), 'height': round((BOUNDS['maxlat'] - BOUNDS['minlat']) * KY, 1)},
        'projection': {'type': 'local equirectangular (tangent plane at bounds centre)', 'origin': {'lat': LAT0, 'lon': LON0}, 'units': 'metres', 'x': 'east', 'y': 'south (screen convention; flip for Unity z-forward/north)',
                       'm_per_deg_lon': round(KX, 3), 'm_per_deg_lat': round(KY, 3), 'earth_radius_m': R,
                       'formula': 'x = (lon - lon0) * m_per_deg_lon ; y = -(lat - lat0) * m_per_deg_lat'},
        'licence': {'data': 'ODbL 1.0', 'url': 'https://opendatacommons.org/licenses/odbl/1-0/', 'attribution': '© OpenStreetMap contributors', 'attribution_url': 'https://www.openstreetmap.org/copyright',
                    'note': 'Derived files are a Derivative Database under ODbL: keep the attribution visible and offer the derived data under ODbL if published.'},
        'counts': {'osm_nodes': len(NODES), 'osm_ways': len(WAYS), 'osm_relations': len(RELS), 'street_segments': len(SEG), 'graph_nodes': len(GN), 'buildings': len(BLD),
                   'businesses': len(BIZ), 'food': sum(1 for b in BIZ if b['category'] == 'food'), 'shops': sum(1 for b in BIZ if b['category'] == 'shop'), 'services': sum(1 for b in BIZ if b['category'] == 'service'),
                   'transit_points': len(TRANSIT), 'turn_restrictions': len(TURN)},
        'streets': [{'name': n, 'name_en': e, 'highway': h} for n, e, h in street_names],
        'networks': STATS, 'route_check': ROUTES, 'data_gaps': GAPS, 'assumptions': ASSUME,
        'files': ['street-network.json', 'pedestrian-network.json', 'buildings.json', 'businesses.json', 'shanghai-map.geojson', 'preview-data.js']}
dump('map-metadata.json', META, compact=False)
seg_out = [{k: v for k, v in s.items() if k != 'nodes'} | {'geometry': poly(s['nodes']), 'osm_nodes': s['nodes']} for s in SEG]
dump('street-network.json', {'meta': 'see map-metadata.json', 'nodes': list(GN.values()), 'segments': seg_out, 'car_graph': {'directed': True, 'edges': CARG}, 'turn_restrictions': TURN})
dump('pedestrian-network.json', {'meta': 'nodes + geometry: see street-network.json (same ids)', 'foot_graph': {'directed': False, 'edges': FOOTG}, 'robot_graph': {'directed': False, 'edges': ROBOTG},
     'crossings': [n for n in GN.values() if 'crossing' in n or n.get('signals')], 'restricted': [s['id'] for s in SEG if not s['access']['foot']],
     'narrow_segments': [s['id'] for s in SEG if s['narrow'] and s['access']['robot']]})
dump('buildings.json', BLD)
dump('businesses.json', BIZ)
# GeoJSON (WGS84)
def ll(ns): return [[NODES[n][1], NODES[n][0]] for n in ns if n in NODES]
F = []
for s in SEG: F.append({'type': 'Feature', 'properties': {'layer': 'street', 'id': s['id'], 'osm_way': s['osm_way'], 'name': s['name'], 'name_en': s['name_en'], 'highway': s['highway'], 'oneway': s['oneway'], 'narrow': s['narrow'], 'sidewalk': s['sidewalk'], 'access': s['access']}, 'geometry': {'type': 'LineString', 'coordinates': ll(s['nodes'])}})
for bl in BLD:
    wid = bl['osm'].get('outer_way', bl['osm']['id'])
    F.append({'type': 'Feature', 'properties': {'layer': 'building', 'id': bl['id'], 'name': bl['name'], 'building': bl['building'], 'osm': bl['osm']}, 'geometry': {'type': 'Polygon', 'coordinates': [ll(WAYS[wid]['nodes'])]}})
for bz in BIZ: F.append({'type': 'Feature', 'properties': {'layer': 'business', 'id': bz['id'], 'category': bz['category'], 'type': bz['type'], 'name': bz['name'], 'name_en': bz['name_en'], 'robot_depot_candidate': bz['robot_depot_candidate']}, 'geometry': {'type': 'Point', 'coordinates': [bz['lon'], bz['lat']]}})
for n in GN.values():
    if 'crossing' in n or n.get('signals'): F.append({'type': 'Feature', 'properties': {'layer': 'crossing', 'id': n['id'], 'crossing': n.get('crossing'), 'signals': n.get('signals', False)}, 'geometry': {'type': 'Point', 'coordinates': [n['lon'], n['lat']]}})
for tr in TRANSIT: F.append({'type': 'Feature', 'properties': {'layer': 'transit', 'id': tr['id'], 'kind': tr['kind'], 'name': tr['name']}, 'geometry': {'type': 'Point', 'coordinates': [tr['lon'], tr['lat']]}})
dump('shanghai-map.geojson', {'type': 'FeatureCollection', 'attribution': '© OpenStreetMap contributors (ODbL)', 'bbox': [BOUNDS['minlon'], BOUNDS['minlat'], BOUNDS['maxlon'], BOUNDS['maxlat']], 'features': F})
# compact preview bundle (file:// friendly)
PV = {'meta': {k: META[k] for k in ('name', 'bounds', 'bounds_m', 'counts', 'networks', 'route_check', 'data_gaps', 'licence')},
      'nodes': {n['id']: [n['x'], n['y'], 1 if n.get('signals') else 0, 1 if 'crossing' in n else 0] for n in GN.values()},
      'segs': [[s['id'], s['highway'], s['name'], s['name_en'], poly(s['nodes']), int(s['oneway']), int(s['narrow']), s['access']['car_fwd'], s['access']['car_bwd'], s['access']['foot'], s['access']['robot'], s['cycleway'] or '', s['a'], s['b'], s['length_m'], s['lanes'], s['osm_way'], s['sidewalk']] for s in SEG],
      'blds': [[b['id'], b['name'] or b['name_en'], b['building'], b['footprint']] for b in BLD],
      'biz': [[b['id'], b['category'], b['type'], b['name'] or b['name_en'], b['x'], b['y'], int(b['robot_depot_candidate']), b['robot_access']['node'] if b['robot_access'] else None, b['osm']['id'], b['cuisine'] or ''] for b in BIZ],
      'ctx': [[c['kind'], c['name'], c['polygon']] for c in CTX], 'transit': [[t['kind'], t['name'] or t['name_en'], t['x'], t['y']] for t in TRANSIT], 'rail': [r['line'] for r in RAIL]}
# simulation bundle (prototype/v6/realmap-data.js): same data + widths + where each building connects to the robot network
main_ids = set(components(ROBOTG)[0])
SIM = dict(PV)
SIM['segs'] = [row + [s['sidewalk_w_est'], s['carriageway_m_est'], s['access']['bike_fwd'] or s['access']['bike_bwd']] for row, s in zip(PV['segs'], SEG)]
SIM['blds'] = []
for bl in BLD:
    sn = snap(*bl['centroid'])
    SIM['blds'].append([bl['id'], bl['name'] or bl['name_en'], bl['building'], bl['footprint'], sn['node'] if sn and sn['node'] in main_ids else None, sn['dist_m'] if sn else None])
SIM['main'] = sorted(main_ids)
SIM['turns'] = TURN   # OSM turn restrictions (from_way / via_node / to_way), enforced by the car network in realmap.js
SIM_OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'prototype', 'v6', 'realmap-data.js')
with open(SIM_OUT, 'w', encoding='utf-8') as f:
    f.write('/* generated by tools/osm/build_map.py — West Nanjing Rd, © OpenStreetMap contributors (ODbL 1.0, https://www.openstreetmap.org/copyright). Do not edit by hand. */\nvar REALMAP_DATA = ' + json.dumps(SIM, ensure_ascii=False, separators=(',', ':')) + ';\n')
with open(os.path.join(OUT, 'preview-data.js'), 'w', encoding='utf-8') as f:
    f.write('/* generated by tools/osm/build_map.py from ' + os.path.basename(SRC) + ' — © OpenStreetMap contributors (ODbL) */\nwindow.SHANGHAI_MAP = ' + json.dumps(PV, ensure_ascii=False, separators=(',', ':')) + ';\n')
print(json.dumps({'counts': META['counts'], 'networks': STATS, 'routes': ROUTES, 'bounds_m': META['bounds_m']}, ensure_ascii=False, indent=1))
