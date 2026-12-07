// A compact, connected section of the real map (first Unity slice). Nothing is redrawn: the slice is a subset
// of the imported map with the same ids and geometry.
using System.Collections.Generic;
using System.Numerics;

namespace STP.Core.Map
{
    public sealed class SliceSpec
    {
        public long CenterNode = 109427633;   // West Nanjing Rd × Taixing Rd: OSM highway=traffic_signals, 4 arms
        public double NodeRadius = 130;       // nodes within this distance (m) of the centre
        public double FeatureMargin = 20;     // buildings / businesses within the slice extent + margin (m)
    }

    public static class MapSlice
    {
        /// <summary>Segments whose two ends are within the radius, plus every segment meeting at the centre node; then keep the connected part.</summary>
        public static CityMap Cut(CityMap full, SliceSpec spec)
        {
            var c = full.Nodes[spec.CenterNode].P;
            var near = new HashSet<long>();
            foreach (var n in full.Nodes.Values) if (Vector2.Distance(n.P, c) <= spec.NodeRadius) near.Add(n.Id);
            var keep = new List<MapSegment>();
            foreach (var s in full.Segments.Values)
                if ((near.Contains(s.A) && near.Contains(s.B)) || s.A == spec.CenterNode || s.B == spec.CenterNode) keep.Add(s);

            // connected component containing the centre
            var adj = new Dictionary<long, List<MapSegment>>();
            foreach (var s in keep) { Add(adj, s.A, s); Add(adj, s.B, s); }
            var seen = new HashSet<long> { spec.CenterNode }; var q = new Queue<long>(); q.Enqueue(spec.CenterNode);
            while (q.Count > 0) { var n = q.Dequeue(); List<MapSegment> l; if (!adj.TryGetValue(n, out l)) continue; foreach (var s in l) { var o = s.Other(n); if (seen.Add(o)) q.Enqueue(o); } }

            var m = new CityMap { Meta = full.Meta };
            foreach (var s in keep) if (seen.Contains(s.A) && seen.Contains(s.B)) m.Segments[s.Id] = s;
            foreach (var s in m.Segments.Values) foreach (var id in new[] { s.A, s.B })
                if (!m.Nodes.ContainsKey(id)) { var o = full.Nodes[id]; m.Nodes[id] = new MapNode { Id = o.Id, P = o.P, Lat = o.Lat, Lon = o.Lon, InBounds = o.InBounds, Signal = o.Signal, Crossing = o.Crossing }; }   // copies: the full map's links stay intact
            foreach (var kv in full.CarEdges) if (m.Segments.ContainsKey(kv.Key)) m.CarEdges.Add(kv);
            foreach (var id in full.FootEdges) if (m.Segments.ContainsKey(id)) m.FootEdges.Add(id);
            foreach (var id in full.RobotEdges) if (m.Segments.ContainsKey(id)) m.RobotEdges.Add(id);
            foreach (var t in full.TurnRestrictions) if (m.Nodes.ContainsKey(t.ViaNode)) m.TurnRestrictions.Add(t);

            Vector2 lo = new Vector2(float.MaxValue), hi = new Vector2(float.MinValue);
            foreach (var s in m.Segments.Values) foreach (var p in s.Points) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            var mg = new Vector2((float)spec.FeatureMargin);
            lo -= mg; hi += mg;
            foreach (var b in full.Buildings) if (Inside(b.Centroid, lo, hi)) m.Buildings.Add(b);
            foreach (var z in full.Businesses) if (Inside(z.P, lo, hi)) m.Businesses.Add(z);
            m.Link();   // note: node segment lists now refer to the slice only
            return m;
        }

        static void Add(Dictionary<long, List<MapSegment>> d, long k, MapSegment s) { List<MapSegment> l; if (!d.TryGetValue(k, out l)) d[k] = l = new List<MapSegment>(); l.Add(s); }
        static bool Inside(Vector2 p, Vector2 lo, Vector2 hi) => p.X >= lo.X && p.Y >= lo.Y && p.X <= hi.X && p.Y <= hi.Y;
    }

    public static class Projection
    {
        /// <summary>V6 / converter projection: local equirectangular plane at the map centre. Returns X east, Y north (m).</summary>
        public static Vector2 ToLocal(MapMeta m, double lat, double lon) => new Vector2((float)((lon - m.OriginLon) * m.MPerDegLon), (float)((lat - m.OriginLat) * m.MPerDegLat));
        public static void ToLatLon(MapMeta m, Vector2 p, out double lat, out double lon) { lon = m.OriginLon + p.X / m.MPerDegLon; lat = m.OriginLat + p.Y / m.MPerDegLat; }
    }
}
