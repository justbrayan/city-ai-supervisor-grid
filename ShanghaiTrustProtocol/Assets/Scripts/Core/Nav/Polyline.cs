// Polyline helpers: length, point at distance, sub-polyline, parallel offset, nearest point.
using System;
using System.Collections.Generic;
using System.Numerics;

namespace STP.Core.Nav
{
    public static class Polyline
    {
        public static float Length(IList<Vector2> p) { float L = 0; for (int i = 1; i < p.Count; i++) L += Vector2.Distance(p[i - 1], p[i]); return L; }

        /// <summary>Point and unit direction at distance d from the start (clamped).</summary>
        public static Vector2 At(IList<Vector2> p, float d, out Vector2 dir)
        {
            dir = new Vector2(1, 0);
            if (p.Count == 1) return p[0];
            if (d <= 0) { dir = Norm(p[1] - p[0]); return p[0]; }
            for (int i = 1; i < p.Count; i++)
            {
                float L = Vector2.Distance(p[i - 1], p[i]);
                if (L <= 1e-6f) continue;
                dir = (p[i] - p[i - 1]) / L;
                if (d <= L) return p[i - 1] + dir * d;
                d -= L;
            }
            return p[p.Count - 1];
        }

        /// <summary>Point at distance d and a SMOOTHED direction (the chord from d − w to d + w): an agent walking with a sideways
        /// offset turns round a kink in its walkway's centre line instead of hopping across it.</summary>
        public static Vector2 AtSmooth(IList<Vector2> p, float d, out Vector2 dir, float w = 1.2f)
        {
            var q = At(p, d, out dir); if (p.Count < 3) return q;
            float L = Length(p); Vector2 t; var a = At(p, Math.Max(0, d - w), out t); var b = At(p, Math.Min(L, d + w), out t);
            if (Vector2.DistanceSquared(a, b) > 1e-6f) dir = Norm(b - a);
            return q;
        }

        public static List<Vector2> Sub(IList<Vector2> p, float d0, float d1)
        {
            var o = new List<Vector2>(); Vector2 dir;
            o.Add(At(p, d0, out dir));
            float acc = 0;
            for (int i = 1; i < p.Count; i++) { acc += Vector2.Distance(p[i - 1], p[i]); if (acc > d0 + 1e-4f && acc < d1 - 1e-4f) o.Add(p[i]); }
            o.Add(At(p, d1, out dir));
            return o;
        }

        public static List<Vector2> Reverse(IList<Vector2> p) { var o = new List<Vector2>(p); o.Reverse(); return o; }

        /// <summary>Parallel offset: positive = left of the direction of travel (counter-clockwise normal).</summary>
        public static List<Vector2> Offset(IList<Vector2> p, float off)
        {
            var o = new List<Vector2>(p.Count);
            if (Math.Abs(off) < 1e-6f) { o.AddRange(p); return o; }
            for (int i = 0; i < p.Count; i++)
            {
                Vector2 n;
                if (i == 0) n = Left(Norm(p[1] - p[0]));
                else if (i == p.Count - 1) n = Left(Norm(p[i] - p[i - 1]));
                else
                {
                    Vector2 n1 = Left(Norm(p[i] - p[i - 1])), n2 = Left(Norm(p[i + 1] - p[i])), m = Norm(n1 + n2);
                    float c = Vector2.Dot(m, n1); n = m / Math.Max(0.5f, c);   // mitre, limited for sharp bends
                }
                o.Add(p[i] + n * off);
            }
            return o;
        }

        /// <summary>Distance along the polyline of the point nearest to q, and that distance to q.</summary>
        public static float Project(IList<Vector2> p, Vector2 q, out float dist)
        {
            float best = float.MaxValue, at = 0, acc = 0;
            for (int i = 1; i < p.Count; i++)
            {
                Vector2 a = p[i - 1], b = p[i], ab = b - a; float L2 = ab.LengthSquared(), L = (float)Math.Sqrt(L2);
                float u = L2 < 1e-9f ? 0 : Math.Max(0, Math.Min(1, Vector2.Dot(q - a, ab) / L2));
                float d = Vector2.Distance(a + ab * u, q);
                if (d < best) { best = d; at = acc + u * L; }
                acc += L;
            }
            dist = best; return at;
        }

        public static Vector2 Norm(Vector2 v) { float L = v.Length(); return L < 1e-9f ? new Vector2(1, 0) : v / L; }
        public static Vector2 Left(Vector2 d) => new Vector2(-d.Y, d.X);

        public static bool PointInPolygon(Vector2 q, IList<Vector2> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if (((poly[i].Y > q.Y) != (poly[j].Y > q.Y)) && (q.X < (poly[j].X - poly[i].X) * (q.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)) inside = !inside;
            return inside;
        }

        public static bool SegmentsIntersect(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float d1 = Cross(d - c, a - c), d2 = Cross(d - c, b - c), d3 = Cross(b - a, c - a), d4 = Cross(b - a, d - a);
            return ((d1 > 0) != (d2 > 0)) && ((d3 > 0) != (d4 > 0));
        }
        static float Cross(Vector2 u, Vector2 v) => u.X * v.Y - u.Y * v.X;
    }
}
