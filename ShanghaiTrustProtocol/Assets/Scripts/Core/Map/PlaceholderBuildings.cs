// Placeholder buildings [ASSUMPTION]: OSM maps only 439 building outlines in this area, so large blocks look empty in 3D.
// The web prototype fills those blocks with its land-use layer (V6 "ctx": residential / retail / commercial areas). Here each
// such area gets simple rectangular blocks laid out on a grid along the area's main direction, sized and given heights by
// land-use type (lilong terraces 2–3 storeys, large estates 8–24, commercial 5–15, retail 2–3). A block is kept only if it is
// wholly inside its land-use area, clear of every street corridor (carriageway + sidewalks + 1.5 m), clear of every mapped
// building (1 m) and business point (3 m), and — checked again after the walk networks exist — clear of every walkway,
// corner and crossing of the pedestrian and robot networks (0.8 m). Placeholders are never destinations, never counted as
// OSM data, and are colliders for the first-person walker and technicians (Simulation.InBuilding).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using STP.Core.Nav;

namespace STP.Core.Map
{
    public static class PlaceholderBuildings
    {
        public const float Storey = 3.2f;

        sealed class Spec { public float W, D, Gap; public int MinSt, MaxSt; }

        static Spec For(LandUse a, float area)
        {
            switch (a.Kind)
            {
                case "residential": return area > 30000 ? new Spec { W = 30, D = 14, Gap = 16, MinSt = 8, MaxSt = 24 } : new Spec { W = 26, D = 9, Gap = 4, MinSt = 2, MaxSt = 3 };   // estate slabs / lilong rows
                case "commercial": return new Spec { W = 28, D = 20, Gap = 10, MinSt = 5, MaxSt = 15 };
                case "retail": return new Spec { W = 18, D = 12, Gap = 5, MinSt = 2, MaxSt = 3 };
                default: return null;   // pitches, construction sites, parks: open ground
            }
        }

        public static List<Building> Generate(CityMap map, SimDims dims)
        {
            var outp = new List<Building>();
            var segs = map.Segments.Values.Select(s => (s, half: (float)(s.IsRoad && !s.Shared ? s.CarriagewayW / 2 + Math.Abs(s.CarOffset) + Math.Max(s.SidewalkW, dims.SidewalkDefault) : Math.Max(s.SharedW, 3) / 2) + 1.5f, lo: Lo(s.Points), hi: Hi(s.Points))).ToList();
            var blds = map.Buildings.Select(b => (b, lo: Lo(b.Footprint), hi: Hi(b.Footprint))).ToList();
            foreach (var a in map.LandUse)
            {
                if (a.Polygon.Count < 3) continue;
                float area = Math.Abs(Area(a.Polygon)); var sp = For(a, area); if (sp == null) continue;
                // main direction: the longest edge
                Vector2 u = new Vector2(1, 0); float best = 0;
                for (int i = 0; i < a.Polygon.Count; i++) { var e = a.Polygon[(i + 1) % a.Polygon.Count] - a.Polygon[i]; if (e.Length() > best) { best = e.Length(); u = Vector2.Normalize(e); } }
                var v = new Vector2(-u.Y, u.X);
                float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
                foreach (var p in a.Polygon) { float pu = Vector2.Dot(p, u), pv = Vector2.Dot(p, v); u0 = Math.Min(u0, pu); u1 = Math.Max(u1, pu); v0 = Math.Min(v0, pv); v1 = Math.Max(v1, pv); }
                var rng = new Random(Hash(a.Id)); int n = 0;
                for (float cv = v0 + sp.D / 2 + 2; cv + sp.D / 2 <= v1 - 2; cv += sp.D + sp.Gap)
                    for (float cu = u0 + sp.W / 2 + 2; cu + sp.W / 2 <= u1 - 2; cu += sp.W + sp.Gap)
                    {
                        // vary each block a little (size and position) so the fill does not look stamped
                        float w = sp.W * (0.75f + 0.25f * (float)rng.NextDouble()), d = sp.D * (0.8f + 0.2f * (float)rng.NextDouble());
                        var c = u * cu + v * cv; var hw = u * (w / 2); var hd = v * (d / 2);
                        var rect = new List<Vector2> { c - hw - hd, c + hw - hd, c + hw + hd, c - hw + hd };
                        if (!rect.All(q => Polyline.PointInPolygon(q, a.Polygon)) || !Polyline.PointInPolygon(c, a.Polygon)) continue;
                        if (!Clear(rect, c, segs, blds, map)) continue;
                        int st = sp.MinSt + rng.Next(sp.MaxSt - sp.MinSt + 1);
                        outp.Add(new Building { Id = "ph:" + a.Id + ":" + (n++), Kind = "placeholder:" + a.Kind, Name = null, Levels = st, HeightM = st * Storey + 0.6, Centroid = c, Footprint = rect, Placeholder = true });
                    }
            }
            return outp;
        }

        /// <summary>Drop any placeholder that touches a walkway, corner or crossing of the given walk networks (0.8 m margin).</summary>
        public static int Prune(List<Building> ph, IEnumerable<WalkNetwork> nets)
        {
            var pts = new List<(Vector2 p, float r)>();
            foreach (var net in nets) foreach (var e in net.Edges)
                {
                    float L = e.Length; for (float s = 0; s <= L; s += 1f) { Vector2 d; pts.Add((Polyline.At(e.Pts, s, out d), e.Width / 2 + 0.8f)); }
                }
            int before = ph.Count;
            ph.RemoveAll(b =>
            {
                var lo = Lo(b.Footprint); var hi = Hi(b.Footprint);
                foreach (var (p, r) in pts)
                {
                    if (p.X < lo.X - r || p.Y < lo.Y - r || p.X > hi.X + r || p.Y > hi.Y + r) continue;
                    if (b.Contains(p) || DistToPoly(p, b.Footprint) < r) return true;
                }
                return false;
            });
            return before - ph.Count;
        }

        static bool Clear(List<Vector2> rect, Vector2 c, List<(MapSegment s, float half, Vector2 lo, Vector2 hi)> segs, List<(Building b, Vector2 lo, Vector2 hi)> blds, CityMap map)
        {
            var lo = Lo(rect); var hi = Hi(rect);
            var samples = new List<Vector2> { c };
            for (int i = 0; i < 4; i++) { var a = rect[i]; var b = rect[(i + 1) % 4]; float L = Vector2.Distance(a, b); for (float s = 0; s < L; s += 2) samples.Add(a + (b - a) * (s / L)); }
            foreach (var (s, half, slo, shi) in segs)
            {
                if (slo.X - half > hi.X || shi.X + half < lo.X || slo.Y - half > hi.Y || shi.Y + half < lo.Y) continue;
                foreach (var q in samples) { float dist; Polyline.Project(s.Points, q, out dist); if (dist < half) return false; }
                foreach (var q in s.Points) if (Polyline.PointInPolygon(q, rect)) return false;
            }
            foreach (var (b, blo, bhi) in blds)
            {
                if (blo.X - 1 > hi.X || bhi.X + 1 < lo.X || blo.Y - 1 > hi.Y || bhi.Y + 1 < lo.Y) continue;
                foreach (var q in samples) if (b.Contains(q) || DistToPoly(q, b.Footprint) < 1) return false;
                foreach (var q in b.Footprint) if (Polyline.PointInPolygon(q, rect)) return false;
            }
            foreach (var z in map.Businesses)
                if (z.P.X > lo.X - 3 && z.P.X < hi.X + 3 && z.P.Y > lo.Y - 3 && z.P.Y < hi.Y + 3 && (Polyline.PointInPolygon(z.P, rect) || DistToPoly(z.P, rect) < 3)) return false;
            return true;
        }

        static float DistToPoly(Vector2 q, IList<Vector2> poly)
        {
            float best = float.MaxValue;
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % poly.Count]; var ab = b - a; float t = ab.LengthSquared() < 1e-9f ? 0 : Math.Max(0, Math.Min(1, Vector2.Dot(q - a, ab) / ab.LengthSquared()));
                best = Math.Min(best, Vector2.Distance(q, a + ab * t));
            }
            return best;
        }
        static float Area(IList<Vector2> p) { float s = 0; for (int i = 0, k = p.Count - 1; i < p.Count; k = i++) s += p[k].X * p[i].Y - p[i].X * p[k].Y; return s / 2; }
        static Vector2 Lo(IEnumerable<Vector2> p) { var r = new Vector2(float.MaxValue); foreach (var q in p) r = Vector2.Min(r, q); return r; }
        static Vector2 Hi(IEnumerable<Vector2> p) { var r = new Vector2(float.MinValue); foreach (var q in p) r = Vector2.Max(r, q); return r; }
        static int Hash(string s) { unchecked { int h = 17; foreach (char ch in s ?? "") h = h * 31 + ch; return h; } }
    }
}
