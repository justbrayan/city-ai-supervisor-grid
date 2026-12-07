# West Nanjing Road map data: specification and Unity import

All values from `data/osm/map-metadata.json` and `tools/osm/build_map.py` unless marked. **[OSM]** mapped data · **[ASSUMPTION]** simulation assumption (not mapped) · **[REC]** recommendation.

## 1. Source and licence
- Original: `data/osm/source/map.osm` (also a copy at the repo root `map.osm`), exported by `openstreetmap-cgimap 2.1.1`. Never edited.
- Licence: ODbL 1.0. Attribution "© OpenStreetMap contributors" linking to https://www.openstreetmap.org/copyright must stay visible (V6: footer of `index.html`). Derived files are a Derivative Database: if published, offer them under ODbL.
- OSM IDs are preserved in every derived record (`osm_way`, `osm: {type, id}`, segment ids `w<wayId>_<n>`, node ids = OSM node ids).

## 2. Bounds and projection
- Bounds [OSM]: lat 31.22627 – 31.23502, lon 121.45227 – 121.46169 (≈ 896.7 m × 974.0 m).
- Projection: local equirectangular tangent plane at the bounds centre, origin lat 31.230645, lon 121.45698.
  - `x = (lon − 121.45698) × 95187.857` (metres, east)
  - `y = −(lat − 31.230645) × 111319.491` (metres, **south** — screen convention)
  - Error over < 1 km is negligible for this use (sub-decimetre) [ASSUMPTION reasoned from the method].
- Unity [REC]: 1 Unity unit = 1 m; `unity.x = x`, `unity.z = −y` (north = +z), `unity.y = 0` ground. Keep lat/lon on every node so the dataset can be re-projected.
- V6 rendering scale: 1 m = 30 px (`REAL.PX`). Internal positions in `realmap.js` are metres × 30; divide by 30 when exporting runtime state.

## 3. Files

| File | Contents | Counts |
|---|---|---|
| `street-network.json` | `nodes` (id, x, y, lat, lon, degree, in_bounds), `segments` (id, osm_way, a, b, name, name_en, highway, length_m, oneway, lanes, width_m (null: none tagged), carriageway_m_est, cycleway, maxspeed, geometry…), `car_graph` (directed), `turn_restrictions` | 199 nodes, 221 segments, 5 restrictions |
| `pedestrian-network.json` | `foot_graph`, `robot_graph`, `crossings`, `narrow_segments` (same node ids) | 16 crossings, 76 narrow segments |
| `buildings.json` | footprint polygons (m and lat/lon), name, building, levels, area_m2, centroid | 439 |
| `businesses.json` | category (food / shop / service), type, name, cuisine, x, y, snapped node | 217 (112 food, 74 shops, 31 services) |
| `shanghai-map.geojson` | Same layers in WGS84 for GIS / QGIS: building, business, crossing, street, transit | 926 features |
| `map-metadata.json` | Projection, licence, counts, street list, network statistics, data gaps, assumptions | — |
| `prototype/v6/realmap-data.js` | Browser bundle generated from the same data (`REAL.D`) | — |

Regenerate with `python3 tools/osm/build_map.py` (offline, Python standard library only).

## 4. Networks [OSM + ASSUMPTION]
- Car graph: 189 nodes, 353 directed edges, 6 components (largest 94.7 %). Oneways kept. Service / living_street excluded for cars in the simulation (`REAL_DIMS.carExcluded`).
- Foot graph: 199 nodes, 221 edges, largest component 96 %.
- Robot graph: 198 nodes, 220 edges, largest component 96 %; excludes steps, private ways, `wheelchair=no`, footpaths narrower than a robot + clearance (`REAL_DIMS.robotW` 1.4 m + `clear` 0.2 m).
- Route check: 132 candidate depots, 784 pairs, 94.3 % routable; 84.5 % of tested routes have an alternative.
- Narrow units: real narrow lanes ≥ 12 m become 1-robot Grid units (58–70 depending on threshold; `REAL.G.units`).
- Crossings: OSM maps 7 crossing nodes and 9 signal nodes (12 signal nodes used). [ASSUMPTION] every junction of 3+ vehicle roads is signalised (`REAL_SIG.allJunctions`: 20 junctions) with zebra crossings on each road arm (78).
- Signals [ASSUMPTION]: two phases, cycle 32 s, 14 s green, 2 s amber (`RSIG`).
- Turn restrictions [OSM]: 5 relations, applied to cars (`realTurnOK`; via-way restrictions approximated at a shared node).
- Curb ramps [ASSUMPTION]: OSM has no `kerb=*` here. Ramps placed at mapped crossing / signal nodes and where a sidewalk meets a road at a junction (58), plus a hand-editable list (`REAL_CURB.extra`). Keep-clear zone 3 m, robots wait behind it while people are within 4 m.
- Bike lanes [OSM]: only as `cycleway=*` tags on 36 road segments; no separate geometry. Not simulated.

## 5. Physical dimensions

| Item | Value | Source |
|---|---|---|
| Sidewalk width (both sides) | primary 5.0, secondary 4.5, tertiary 4.0, unclassified 3.5, residential 3.0 m | [ASSUMPTION] OSM has no sidewalk ways or widths |
| Shared lanes (no separate sidewalk) | alley 2.5, living_street 3.5, service 4, pedestrian 4, footway/path/steps 1.5 m | [ASSUMPTION] `REAL_DIMS.shared` |
| Carriageway | lanes × 3.2 m, else by class | [OSM lanes] + [ASSUMPTION] |
| Robot | body radius 0.7 m (1.4 m footprint used for access), 2.2 m/s | [ASSUMPTION] typical sidewalk delivery robot |
| Person | radius 0.3 m, 1.0–1.6 m/s; crews 1.8 m/s | [ASSUMPTION] |
| Car | 4.4 × 1.8 m, follows at ≥ 4.5 m, stop line 1.5 m before the zebra | [ASSUMPTION] |
| Robot lateral placement | sidewalk centre offset `seg.off` per side; step-aside ≤ half width − 0.75 m | [CODE] |

## 6. Known data gaps (from `map-metadata.json`)
Sidewalks not mapped (positions and widths are assumptions); no `width=*`; few crossings / signals mapped; many unnamed shops; building names / levels sparse; bike lanes only as tags; some ways extend beyond the box (`in_bounds=false`); subway is context only; many lane (弄) interiors missing, so some buildings snap to the nearest street.

## 7. Unity import method [REC]
1. Keep `tools/osm/build_map.py` as the single converter; Unity reads its JSON (no manual street drawing).
2. `CityMapManager` (editor + runtime) parses `street-network.json`, `pedestrian-network.json`, `buildings.json`, `businesses.json` into plain C# structs (`Node`, `Segment`, `Building`, `Business`).
3. Geometry generation: road meshes from segment polylines with carriageway width; sidewalk ribbons offset by `off = cw/2 + sw/2` on both sides (shared lanes: one ribbon); zebra quads at crossing arms; building footprints extruded (`levels × 3 m` where known, else a default [ASSUMPTION]).
4. Navigation: build the car / foot / robot graphs and units from the same rules as `realInit` (port the code, do not use NavMesh). Entities move along segment polylines with a lateral offset, as in V6.
5. Spawn points: pedestrian entry points (`REAL.pedPts`: building entrances, transit stops, streets leaving the area — 153), car entries (20 road entries), robot depots (132 candidate food / grocery businesses).
6. Test: import, then run the C# port of the D8/D14 network checks (every entity on its own network, one-ways, turn restrictions) before any visuals.
