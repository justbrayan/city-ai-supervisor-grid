// [UNITY CHANGE] Square playable map. The converter's box (map-metadata bounds_m) is 896.7 × 974.0 m; the map is cropped to a
// square of the shorter side, centred on the same centre (the north and south ends lose 38.7 m each), so Free Roam and the
// Protocol Grid show the same square footprint at true scale (nothing is stretched). Pure logic, no Unity types.
//   Streets: kept whole inside; a street that crosses the edge is cut exactly at it and ends at a new map-edge node
//   (InBounds = false, so cars enter and leave there like at the old box edge); streets wholly outside are dropped.
//   Buildings, businesses: kept when their centroid / point is inside (a building on the edge stays whole: no cut-open
//   buildings). Land use: clipped to the square (it is only ground colour).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using STP.Core.Nav;

namespace STP.Core.Map
{
    public static class MapSquare
    {
        public sealed class Box
        {
            public Vector2 Min, Max;
            public float Size => Max.X - Min.X;
            public Vector2 Centre => (Min + Max) / 2;
            public bool Contains(Vector2 p) => p.X >= Min.X && p.X <= Max.X && p.Y >= Min.Y && p.Y <= Max.Y;
            // what the crop removed / added (MapValidation compares the loaded counts with the source counts less these)
            public int SegmentsDropped, SegmentsAdded, SegmentsCut, NodesDropped, NodesAdded, BuildingsDropped, BusinessesDropped, LandUseDropped;
        }

        /// <summary>The square: side = the shorter side of the converter box, same centre.</summary>
        public static Box For(MapMeta me)
        {
            float w = (float)me.WidthM, h = (float)me.HeightM;
            if (!(w > 0) || !(h > 0)) return null;
            float half = Math.Min(w, h) / 2;   // the converter's origin is the centre of its box
            return new Box { Min = new Vector2(-half, -half), Max = new Vector2(half, half) };
        }

        public static void Crop(CityMap map, Box q)
        {
            if (q == null) return;
            map.Square = q;
            long nextId = -1; var oldIds = new HashSet<string>(map.Segments.Keys);
            var cars = map.CarEdges.ToList(); map.CarEdges.Clear();
            var renamed = new Dictionary<string, List<MapSegment>>();
            foreach (var s in map.Segments.Values.ToList())
            {
                if (s.Points.All(q.Contains)) continue;   // wholly inside: untouched
                var pieces = Clip(s.Points, q).Where(pc => Polyline.Length(pc) > 0.5f).ToList();
                map.Segments.Remove(s.Id);
                if (pieces.Count == 0) { q.SegmentsDropped++; continue; }
                q.SegmentsCut++; var list = new List<MapSegment>();
                for (int k = 0; k < pieces.Count; k++)
                {
                    var pc = pieces[k]; var c = s.Copy();
                    c.Id = k == 0 ? s.Id : s.Id + "_sq" + k; c.Points = pc; c.Length = Polyline.Length(pc);
                    c.A = Vector2.Distance(pc[0], s.Points[0]) < 1e-3f ? s.A : EdgeNode(map, pc[0], ref nextId, q);
                    c.B = Vector2.Distance(pc[pc.Count - 1], s.Points[s.Points.Count - 1]) < 1e-3f ? s.B : EdgeNode(map, pc[pc.Count - 1], ref nextId, q);
                    map.Segments[c.Id] = c; list.Add(c); if (k > 0) q.SegmentsAdded++;
                }
                renamed[s.Id] = list;
            }
            // edge sets follow the pieces
            foreach (var kv in cars)
            {
                List<MapSegment> l;
                if (renamed.TryGetValue(kv.Key, out l)) foreach (var c in l) map.CarEdges.Add(new KeyValuePair<string, bool>(c.Id, kv.Value));
                else if (map.Segments.ContainsKey(kv.Key)) map.CarEdges.Add(kv);
            }
            foreach (var set in new[] { map.FootEdges, map.RobotEdges })
            {
                var ids = set.ToList(); set.Clear();
                foreach (var id in ids) { List<MapSegment> l; if (renamed.TryGetValue(id, out l)) foreach (var c in l) set.Add(c.Id); else if (map.Segments.ContainsKey(id)) set.Add(id); }
            }
            // nodes no street uses any more (outside the square)
            var used = new HashSet<long>(); foreach (var s in map.Segments.Values) { used.Add(s.A); used.Add(s.B); }
            foreach (var id in map.Nodes.Keys.ToList()) if (!used.Contains(id) && !q.Contains(map.Nodes[id].P)) { map.Nodes.Remove(id); q.NodesDropped++; }
            foreach (var n in map.Nodes.Values) if (n.InBounds && !q.Contains(n.P)) n.InBounds = false;
            q.BuildingsDropped = map.Buildings.RemoveAll(b => !q.Contains(b.Centroid));
            q.BusinessesDropped = map.Businesses.RemoveAll(z => !q.Contains(z.P));
            foreach (var z in map.Businesses)
            {   // access street cut by the edge: the piece nearest the access point
                List<MapSegment> l; if (string.IsNullOrEmpty(z.AccessSegment) || !renamed.TryGetValue(z.AccessSegment, out l)) continue;
                float bd = float.MaxValue; foreach (var c in l) { float d; Polyline.Project(c.Points, z.AccessPoint, out d); if (d < bd) { bd = d; z.AccessSegment = c.Id; } }
            }
            foreach (var a in map.LandUse) a.Polygon = ClipPolygon(a.Polygon, q);
            q.LandUseDropped = map.LandUse.RemoveAll(a => a.Polygon.Count < 3);
        }

        static long EdgeNode(CityMap map, Vector2 p, ref long nextId, Box q)
        {
            foreach (var n in map.Nodes.Values) if (n.Id < 0 && Vector2.Distance(n.P, p) < 0.05f) return n.Id;   // two pieces meeting at one edge point
            double lat, lon; Projection.ToLatLon(map.Meta, p, out lat, out lon);
            var nd = new MapNode { Id = nextId--, P = p, Lat = lat, Lon = lon, InBounds = false };
            map.Nodes[nd.Id] = nd; q.NodesAdded++; return nd.Id;
        }

        /// <summary>The parts of a polyline inside the box (Liang–Barsky per piece), in order.</summary>
        public static List<List<Vector2>> Clip(List<Vector2> pts, Box q)
        {
            var res = new List<List<Vector2>>(); List<Vector2> cur = null;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector2 a = pts[i], b = pts[i + 1]; float t0, t1;
                if (!ClipSeg(a, b, q, out t0, out t1)) { cur = null; continue; }
                var p0 = a + (b - a) * t0; var p1 = a + (b - a) * t1;
                if (cur == null || t0 > 1e-6f) { cur = new List<Vector2> { p0 }; res.Add(cur); }
                if (Vector2.Distance(cur[cur.Count - 1], p1) > 1e-4f) cur.Add(p1);
                if (t1 < 1 - 1e-6f) cur = null;
            }
            return res.Where(l => l.Count >= 2).ToList();
        }

        static bool ClipSeg(Vector2 a, Vector2 b, Box q, out float t0, out float t1)
        {
            t0 = 0; t1 = 1; var d = b - a;
            float[] p = { -d.X, d.X, -d.Y, d.Y }, r = { a.X - q.Min.X, q.Max.X - a.X, a.Y - q.Min.Y, q.Max.Y - a.Y };
            for (int k = 0; k < 4; k++)
            {
                if (Math.Abs(p[k]) < 1e-9f) { if (r[k] < 0) return false; continue; }
                float t = r[k] / p[k];
                if (p[k] < 0) { if (t > t1) return false; if (t > t0) t0 = t; } else { if (t < t0) return false; if (t < t1) t1 = t; }
            }
            return t1 - t0 > 1e-7f;
        }

        /// <summary>Sutherland–Hodgman clip of a polygon to the box.</summary>
        public static List<Vector2> ClipPolygon(List<Vector2> poly, Box q)
        {
            var o = poly;
            for (int e = 0; e < 4 && o.Count > 0; e++)
            {
                Func<Vector2, float> f = v => e == 0 ? v.X - q.Min.X : e == 1 ? q.Max.X - v.X : e == 2 ? v.Y - q.Min.Y : q.Max.Y - v.Y;
                var inp = o; o = new List<Vector2>();
                for (int i = 0; i < inp.Count; i++)
                {
                    var cur = inp[i]; var prev = inp[(i + inp.Count - 1) % inp.Count]; float fc = f(cur), fp = f(prev);
                    if (fc >= 0) { if (fp < 0) o.Add(prev + (cur - prev) * (fp / (fp - fc))); o.Add(cur); }
                    else if (fp >= 0) o.Add(prev + (cur - prev) * (fp / (fp - fc)));
                }
            }
            return o;
        }
    }
}
