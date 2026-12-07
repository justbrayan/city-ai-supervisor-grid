# Unity handoff checklist

Tick each item before Unity development starts.

## Reference implementation
- [x] `prototype/v6/` runs West Nanjing Road only (no fictional-district option in the UI) — test D9, D13
- [x] `tests/run6.js` passes in full (`jsc tests/run6.js -- prototype/v6`, ~5 min) — see `UNITY_TEST_BASELINE.md`
- [x] Fictional district archived: `archive/v6-fictional-reference/` (runnable, with its own README and test copy)
- [x] Pre-migration backup: `backups/v6-pre-migration-2026-11-30.tar.gz`
- [ ] **Commit the v6 work** (nothing under `prototype/v6/`, `tests/run6.js`, `data/`, `tools/`, `docs/`, `Unity_Migration/`, `archive/` is committed yet; branch `v6-shanghai-migration`)
- [ ] Shareable build refreshed: `sh build-site.sh` → `dist/`

## Data
- [x] `data/osm/source/map.osm` (original, ODbL)
- [x] `data/osm/street-network.json`, `pedestrian-network.json`, `buildings.json`, `businesses.json`, `shanghai-map.geojson`, `map-metadata.json`
- [x] `tools/osm/build_map.py` (regenerates all of the above)
- [ ] Simulation constants exported to one config file for Unity (currently JS objects; values listed in `UNITY_PROTOCOL_SPEC.md` and `UNITY_MAP_DATA_SPEC.md`)
- [ ] Attribution plan in the Unity UI ("© OpenStreetMap contributors", link)

## Documentation (this folder)
- [x] `UNITY_MIGRATION_READINESS.md` · `UNITY_FEATURE_PARITY.md` · `UNITY_SYSTEM_ARCHITECTURE.md` · `UNITY_MAP_DATA_SPEC.md` · `UNITY_PROTOCOL_SPEC.md`
- [x] `FICTIONAL_TO_SHANGHAI_PROTOCOL_TRANSFER.md` · `SHANGHAI_PROTOCOL_PARITY_TESTS.md` · `UNITY_ASSET_INVENTORY.md` · `UNITY_TEST_BASELINE.md` · `UNITY_MIGRATION_ROADMAP.md`
- [x] `PROJECT_MEMORY.md` updated; `docs/REAL_MAP_MIGRATION.md` (feature-parity history)

## Team decisions still open
- [ ] Unity version, 2D vs 2.5D, render pipeline (roadmap phase 0)
- [ ] Whether to build corner capacity / rule-breach fines / city priority weights (currently partial or planned, see `UNITY_PROTOCOL_SPEC.md` #16–18)
- [ ] Visual style and asset source (no V6 art files exist)
- [ ] Play-test on a real screen of the Shanghai-only web build (headless tests do not check visuals)
