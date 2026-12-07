# V6 asset inventory

Finding [CODE]: **V6 contains no image, sprite, texture, audio, animation or font files.** A search of the project for `*.png, *.jpg, *.gif, *.svg, *.woff*, *.ttf` returned nothing. Every visual is drawn procedurally on an HTML `<canvas>` or written as inline SVG / CSS / emoji. Nothing can be imported into Unity directly; the table records what each visual is so it can be recreated faithfully.

## Data assets (reuse directly)

| File | Format | Purpose | Reuse in Unity |
|---|---|---|---|
| `data/osm/source/map.osm` | OSM XML | Original geography (ODbL) | Keep as source; never edited |
| `data/osm/street-network.json`, `pedestrian-network.json`, `buildings.json`, `businesses.json` | JSON | Map, networks, buildings, restaurants | **Direct import** (`CityMapManager`) |
| `data/osm/shanghai-map.geojson` | GeoJSON (WGS84) | GIS check / alternative import | Optional |
| `data/osm/map-metadata.json` | JSON | Projection, licence, counts, gaps, assumptions | Direct (config + attribution) |
| `tools/osm/build_map.py` | Python 3 (stdlib) | Converter OSM → JSON | Keep as the map pipeline |
| `prototype/v6/realmap-data.js` | JS bundle | Browser copy of the same data | Not needed (use the JSON) |
| Simulation constants | JS objects | `REAL_DIMS`, `REAL_CURB`, `REAL_CREW`, `RSIG`, `RPED`, `GK_CFG`, `INC_CFG`, `EV`/`EVT`, coordinator `DEF` | Move to ScriptableObject / JSON config (values listed in `UNITY_PROTOCOL_SPEC.md`, `UNITY_MAP_DATA_SPEC.md`) |
| Protocol Testing scenes | JS functions | `RSCENE`, `RTEXT`, `PT_TESTS` metrics / goals | Port as scenario definitions |

## Visual elements (recreate in Unity)

| Element | Where (code) | Current look | Unity |
|---|---|---|---|
| Delivery robot | `realDraw` (`realmap.js` ~l.640) | Filled circle, company colour (Meituan `#d99a00`, Ele.me `#1677ff`), white M / E letter, ring in the origin restaurant's colour, label "ID·store code" when zoomed in; status overlay text (`r.ov`) | Recreate: 2D sprite or simple 3D model + company decal; status icons |
| Overturned robot | `realDraw` | Rotated rectangle | Tip-over animation |
| Parked robot | `realDraw` | Small rounded square beside the restaurant | Sprite |
| Pedestrian | `realDraw` | Dark dot (purple when standing) 0.3 m | Sprite / low-poly figure |
| Recovery personnel | `realDraw` (crew peds) | Person marker distinct from pedestrians | Sprite / figure with vest |
| Car | `realDraw` | Rotated 4.4 × 1.8 m rectangle, random colour | Sprite / model |
| Player (Free Roam) | `realDraw` | Larger marker with halo, facing tick, "YOU" | Avatar / camera target |
| Streets, sidewalks, zebras, signals | `realDraw` | Polylines with widths, zebra stripes, signal dots | Generated meshes from map data |
| Buildings | `realDraw` | Footprint polygons | Extruded meshes |
| Restaurants / shops | `realDraw` | Dots (1.6–5 px by zoom), names when zoomed in | Icons + labels |
| Street names | `realDraw` | Text along streets, thinned by zoom | TextMeshPro labels |
| Protocol Grid view | `realDraw(grid)`, `gridview.js` | Reported segments (fresh / outdated / unknown dashed), blocked red, robots at last report, incident markers, no people | Separate render layer reading `GridKnowledge` |
| Mini-map | `realMiniMap` | Inset canvas | Render texture / UI map |
| Guide diagrams | `guide.js` (inline SVG strings) | Small explanatory diagrams | Recreate as UI images |
| Icons | Emoji in UI text (🚶 🛰 🧪 ⚙ 🤖 👥 📍 ⚡ 🚧 …) | System emoji | Icon set (license-free) |
| Colours / theme | CSS variables in `index.html` (`--bg #f3efe6`, `--ink #1c2230`, `--grid #0d9488`, status colours `--st-*`) | — | UI theme asset |
| Fonts | System stacks: `-apple-system, Segoe UI, Roboto, PingFang SC, Microsoft YaHei`; clock `ui-monospace, Menlo` | — | Choose a font with Chinese glyphs (e.g. Noto Sans SC, OFL) |
| Company logos | None (only colours + letters) | — | Do not use real company logos without permission [REC] |
