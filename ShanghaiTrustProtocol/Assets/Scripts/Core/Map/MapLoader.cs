// Builds a CityMap from the converter's JSON files (data/osm → StreamingAssets/Map). No engine dependency:
// the caller passes the file texts. Widths follow the V6 rules (prototype/v6/realmap.js realInit).
using System;
using System.Collections.Generic;
using System.Numerics;
using STP.Core.Json;
using J = STP.Core.Json.Json;

namespace STP.Core.Map
{
    public sealed class MapSources
    {
        public string StreetNetwork, PedestrianNetwork, Buildings, Businesses, Metadata;
        public string LandUse;   // optional: landuse.json (land-use / leisure areas from the same OSM extract)
    }

    public static class MapLoader
    {
        static Vector2 P(double x, double ySouth) => new Vector2((float)x, (float)-ySouth);   // flip y: source is y-south

        public static CityMap Load(MapSources src, SimDims dims, bool square = true)
        {
            var map = new CityMap();
            var street = J.Obj(J.Parse(src.StreetNetwork));
            var ped = J.Obj(J.Parse(src.PedestrianNetwork));
            LoadMeta(map, J.Obj(J.Parse(src.Metadata)));

            foreach (var o in J.Arr(J.Get(street, "nodes")))
            {
                var d = J.Obj(o);
                var n = new MapNode { Id = J.Long(d, "id"), P = P(J.Num(d, "x"), J.Num(d, "y")), Lat = J.Num(d, "lat"), Lon = J.Num(d, "lon"), InBounds = J.Bool(d, "in_bounds") };
                map.Nodes[n.Id] = n;
            }
            foreach (var o in J.Arr(J.Get(ped, "crossings")))
            {
                var d = J.Obj(o); MapNode n;
                if (map.Nodes.TryGetValue(J.Long(d, "id"), out n)) { n.Crossing = true; n.Signal = J.Bool(d, "signals"); }
            }
            foreach (var o in J.Arr(J.Get(street, "segments")))
            {
                var d = J.Obj(o);
                var s = new MapSegment
                {
                    Id = J.Str(d, "id"), OsmWay = J.Long(d, "osm_way"), A = J.Long(d, "a"), B = J.Long(d, "b"),
                    Name = J.Str(d, "name"), NameEn = J.Str(d, "name_en"), Highway = J.Str(d, "highway"), Service = J.Str(d, "service"),
                    SidewalkKind = J.Str(d, "sidewalk"), Length = J.Num(d, "length_m"), Oneway = J.Bool(d, "oneway"), Narrow = J.Bool(d, "narrow"),
                    Cycleway = J.Str(d, "cycleway")
                };
                var acc = J.Obj(J.Get(d, "access"));
                s.CarFwd = J.Bool(acc, "car_fwd"); s.CarBwd = J.Bool(acc, "car_bwd"); s.Foot = J.Bool(acc, "foot"); s.Robot = J.Bool(acc, "robot");
                s.BikeFwd = J.Bool(acc, "bike_fwd"); s.BikeBwd = J.Bool(acc, "bike_bwd");
                foreach (var p in J.Arr(J.Get(d, "geometry"))) { var a = J.Arr(p); s.Points.Add(P((double)a[0], (double)a[1])); }
                foreach (var nid in J.Arr(J.Get(d, "osm_nodes"))) s.OsmNodes.Add((long)(double)nid);
                var tags = J.Obj(J.Get(d, "tags")); if (tags != null) foreach (var kv in tags) s.Tags[kv.Key] = Convert.ToString(kv.Value);
                ApplyDimensions(s, J.Num(d, "carriageway_m_est"), J.Num(d, "sidewalk_w_est"), J.Num(d, "width_m"), dims);
                if (map.Nodes.ContainsKey(s.A) && map.Nodes.ContainsKey(s.B) && s.Points.Count >= 2) map.Segments[s.Id] = s;
            }
            foreach (var o in J.Arr(J.Get(J.Obj(J.Get(street, "car_graph")), "edges")))
            {
                var d = J.Obj(o); MapSegment s;
                if (map.Segments.TryGetValue(J.Str(d, "seg"), out s)) map.CarEdges.Add(new KeyValuePair<string, bool>(s.Id, J.Long(d, "from") == s.A));
            }
            foreach (var o in J.Arr(J.Get(J.Obj(J.Get(ped, "foot_graph")), "edges"))) { var id = J.Str(J.Obj(o), "seg"); if (map.Segments.ContainsKey(id)) map.FootEdges.Add(id); }
            foreach (var o in J.Arr(J.Get(J.Obj(J.Get(ped, "robot_graph")), "edges"))) { var id = J.Str(J.Obj(o), "seg"); if (map.Segments.ContainsKey(id)) map.RobotEdges.Add(id); }
            foreach (var o in J.Arr(J.Get(street, "turn_restrictions")))
            {
                var d = J.Obj(o);
                map.TurnRestrictions.Add(new TurnRestriction { Relation = J.Long(d, "osm_relation"), Kind = J.Str(d, "restriction"), FromWay = J.Long(d, "from_way"), ViaNode = J.Long(d, "via_node"), ToWay = J.Long(d, "to_way") });
            }
            foreach (var o in J.Arr(J.Parse(src.Buildings)))
            {
                var d = J.Obj(o); var osm = J.Obj(J.Get(d, "osm")); var c = J.Arr(J.Get(d, "centroid"));
                var b = new Building { Id = J.Str(d, "id"), OsmType = J.Str(osm, "type"), OsmId = J.Long(osm, "id"), Name = J.Str(d, "name"), NameEn = J.Str(d, "name_en"), Kind = J.Str(d, "building"), Centroid = P((double)c[0], (double)c[1]) };
                double lv; if (NumOrText(J.Get(d, "levels"), out lv) && lv > 0) b.Levels = (int)Math.Round(lv);   // stored as text in buildings.json ("28")
                double hm; if (NumOrText(J.Get(J.Obj(J.Get(d, "tags")), "height"), out hm) && hm > 0) b.HeightM = hm;
                foreach (var p in J.Arr(J.Get(d, "footprint"))) { var a = J.Arr(p); b.Footprint.Add(P((double)a[0], (double)a[1])); }
                if (b.Footprint.Count >= 3) map.Buildings.Add(b);
            }
            if (!string.IsNullOrEmpty(src.LandUse))
                foreach (var o in J.Arr(J.Parse(src.LandUse)))
                {
                    var d = J.Obj(o); var a = new LandUse { Id = J.Str(d, "id"), Kind = J.Str(d, "kind"), Name = J.Str(d, "name") };
                    foreach (var p in J.Arr(J.Get(d, "polygon"))) { var q = J.Arr(p); a.Polygon.Add(P((double)q[0], (double)q[1])); }
                    if (a.Polygon.Count >= 3) map.LandUse.Add(a);
                }
            foreach (var o in J.Arr(J.Parse(src.Businesses)))
            {
                var d = J.Obj(o); var osm = J.Obj(J.Get(d, "osm")); var ra = J.Obj(J.Get(d, "robot_access"));
                var z = new Business
                {
                    Id = J.Str(d, "id"), OsmType = J.Str(osm, "type"), OsmId = J.Long(osm, "id"), Category = J.Str(d, "category"), Type = J.Str(d, "type"),
                    Name = J.Str(d, "name"), NameEn = J.Str(d, "name_en"), Cuisine = J.Str(d, "cuisine"), P = P(J.Num(d, "x"), J.Num(d, "y")),
                    DepotCandidate = J.Bool(d, "robot_depot_candidate")
                };
                if (ra != null) { z.AccessSegment = J.Str(ra, "seg"); z.AccessNode = J.Long(ra, "node"); z.AccessPoint = P(J.Num(ra, "x"), J.Num(ra, "y")); }
                map.Businesses.Add(z);
            }
            map.Straightened = Straighten.Apply(map);   // [UNITY CHANGE 2026-12-03] straighten slight bends in the map data first
            if (square) MapSquare.Crop(map, MapSquare.For(map.Meta));   // [UNITY CHANGE] square playable map (MapSquare)
            map.Link();
            BuildingClearance.Apply(map, dims);   // [Derived] clip assumed sidewalks at mapped buildings; widen roads to two cars where they fit
            return map;
        }

        static void LoadMeta(CityMap map, Dictionary<string, object> m)
        {
            var me = map.Meta; me.Name = J.Str(m, "name");
            var b = J.Obj(J.Get(m, "bounds")); me.MinLat = J.Num(b, "minlat"); me.MinLon = J.Num(b, "minlon"); me.MaxLat = J.Num(b, "maxlat"); me.MaxLon = J.Num(b, "maxlon");
            var pr = J.Obj(J.Get(m, "projection")); var org = J.Obj(J.Get(pr, "origin"));
            me.OriginLat = J.Num(org, "lat"); me.OriginLon = J.Num(org, "lon"); me.MPerDegLat = J.Num(pr, "m_per_deg_lat"); me.MPerDegLon = J.Num(pr, "m_per_deg_lon");
            var lic = J.Obj(J.Get(m, "licence")); me.Licence = J.Str(lic, "data"); me.Attribution = J.Str(lic, "attribution"); me.AttributionUrl = J.Str(lic, "attribution_url");
            foreach (var g in J.Arr(J.Get(m, "data_gaps"))) me.DataGaps.Add(Convert.ToString(g));
            var bm = J.Obj(J.Get(m, "bounds_m")); me.WidthM = J.Num(bm, "width"); me.HeightM = J.Num(bm, "height");
            var cn = J.Obj(J.Get(m, "counts")); if (cn != null) foreach (var kv in cn) if (kv.Value is double) me.SourceCounts[kv.Key] = (int)(double)kv.Value;
            foreach (var o in J.Arr(J.Get(m, "networks"))) { var nw = J.Obj(o); me.SourceComponents[J.Str(nw, "graph")] = (int)J.Num(nw, "components", 0); }
            var asm = J.Obj(J.Get(m, "assumptions")); if (asm != null) foreach (var kv in asm) me.Assumptions[kv.Key] = Convert.ToString(kv.Value);
        }

        /// <summary>Same width rules as V6 realInit (all widths are assumptions: OSM has no width=* or sidewalk ways here).</summary>
        public static void ApplyDimensions(MapSegment s, double cwEst, double swEst, double widthTag, SimDims dims)
        {
            s.Shared = s.SidewalkKind == "shared_space" || s.Highway == "footway" || s.Highway == "path" || s.Highway == "pedestrian" || s.Highway == "steps";
            if (s.Shared)
            {
                string key = s.Highway == "service" ? (string.IsNullOrEmpty(s.Service) ? "service" : "alley") : s.Highway;
                double w; s.SharedW = dims.SharedWidth.TryGetValue(key, out w) ? w : dims.SharedDefault;
                if (!double.IsNaN(widthTag)) { s.SharedW = widthTag; s.SidewalkSource = Provenance.Mapped; } else s.SidewalkSource = Provenance.Assumed;
                s.CarriagewayW = s.SharedW; s.CarriagewaySource = s.SidewalkSource; s.SidewalkW = 0;
                return;
            }
            double cw;
            if (!double.IsNaN(cwEst)) { s.CarriagewayW = cwEst; s.CarriagewaySource = Provenance.Assumed; }   // lanes × 3.2 m: lanes mapped, lane width assumed
            else { s.CarriagewayW = dims.CarriagewayByClass.TryGetValue(s.Highway, out cw) ? cw : dims.CarriagewayDefault; s.CarriagewaySource = Provenance.Assumed; }
            s.SidewalkW = !double.IsNaN(swEst) ? swEst : dims.SidewalkDefault; s.SidewalkSource = Provenance.Assumed;
        }
        static bool NumOrText(object v, out double x)
        {
            x = double.NaN; if (v is double) { x = (double)v; return true; }
            var t = v as string; if (string.IsNullOrEmpty(t)) return false;
            t = t.Trim().Split(' ', ';')[0].TrimEnd('m');
            return double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x);
        }
    }
}
