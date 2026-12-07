// [UNITY CHANGE 2026-12-03] Straightens slight, unnecessary bends in the mapped street centrelines (OSM digitising wiggles),
// on the MAP DATA itself, before the square crop, building clearance and every network are built — so roads, sidewalks,
// crosswalks, lights, trees, buildings' clearance and the car / foot / robot / bike networks all follow the new lines.
//   1. Inside each segment: Douglas–Peucker with a 1.5 m tolerance — a point is dropped only if the line without it stays
//      within 1.5 m of it. Real bends (a corner, a curved street) deviate more and are kept.
//   2. Through-nodes (exactly two segments, not a crossing, not a signal): a node whose turn is under 12° and that lies
//      within 1.5 m of the straight line between its neighbours is moved onto that line, so a street made of several
//      segments runs straight across them. Junctions, crossings and signals never move, so every connection stays.
// Lengths are recomputed. Purely geometric and deterministic; no engine dependency.
using System;
using System.Collections.Generic;
using System.Numerics;
using STP.Core.Nav;

namespace STP.Core.Map
{
    public static class Straighten
    {
        public const float Tolerance = 1.5f;      // metres: the largest sideways change a straightened point may make
        public const float MaxNodeTurn = 12f;     // degrees: a through-node turning more than this is a real bend

        public sealed class Report { public int PointsBefore, PointsAfter, NodesMoved, SegmentsChanged; public float MaxShift; public readonly HashSet<long> Moved = new HashSet<long>(); }

        public static Report Apply(CityMap map)
        {
            var rep = new Report();
            map.Link();
            foreach (var s in map.Segments.Values) rep.PointsBefore += s.Points.Count;
            // 2. through-nodes first (uses the original neighbours), twice so chains settle
            for (int pass = 0; pass < 2; pass++)
                foreach (var n in map.Nodes.Values)
                {
                    if (n.Segments.Count != 2 || n.Crossing || n.Signal) continue;
                    var s1 = n.Segments[0]; var s2 = n.Segments[1]; if (s1 == s2) continue;
                    Vector2 a = Neighbour(s1, n.Id), b = Neighbour(s2, n.Id);
                    var d1 = n.P - a; var d2 = b - n.P; if (d1.LengthSquared() < 1e-4f || d2.LengthSquared() < 1e-4f) continue;
                    float turn = MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(d1), Vector2.Normalize(d2)), -1, 1)) * 180 / MathF.PI;
                    if (turn > MaxNodeTurn || turn < 0.3f) continue;
                    var ab = b - a; float L2 = ab.LengthSquared(); if (L2 < 1) continue;
                    float t = Math.Clamp(Vector2.Dot(n.P - a, ab) / L2, 0.05f, 0.95f); var q = a + ab * t;
                    float shift = Vector2.Distance(q, n.P); if (shift > Tolerance) continue;
                    n.P = q; if (rep.Moved.Add(n.Id)) rep.NodesMoved++; rep.MaxShift = Math.Max(rep.MaxShift, shift);
                    foreach (var s in n.Segments) { if (s.A == n.Id) s.Points[0] = q; if (s.B == n.Id) s.Points[s.Points.Count - 1] = q; }
                }
            // 1. inside each segment
            foreach (var s in map.Segments.Values)
            {
                if (map.Nodes.TryGetValue(s.A, out var na)) s.Points[0] = na.P;
                if (map.Nodes.TryGetValue(s.B, out var nb)) s.Points[s.Points.Count - 1] = nb.P;
                if (s.Points.Count > 2)
                {
                    var keep = new bool[s.Points.Count]; keep[0] = keep[keep.Length - 1] = true;
                    Dp(s.Points, 0, s.Points.Count - 1, keep);
                    var o = new List<Vector2>(); for (int i = 0; i < keep.Length; i++) if (keep[i]) o.Add(s.Points[i]);
                    if (o.Count != s.Points.Count)
                    {
                        for (int i = 0; i < s.Points.Count; i++) if (!keep[i]) { float d; Polyline.Project(o, s.Points[i], out d); rep.MaxShift = Math.Max(rep.MaxShift, d); }
                        s.Points = o; rep.SegmentsChanged++;
                        if (s.OsmNodes.Count > 0) { var on = new List<long>(); for (int i = 0; i < keep.Length && i < s.OsmNodes.Count; i++) if (keep[i]) on.Add(s.OsmNodes[i]); if (on.Count == o.Count) s.OsmNodes = on; }
                    }
                }
                s.Length = Polyline.Length(s.Points);
                rep.PointsAfter += s.Points.Count;
            }
            return rep;
        }

        /// <summary>The polyline point next to node id on segment s (the far end if s has only two points).</summary>
        static Vector2 Neighbour(MapSegment s, long id) => s.A == id ? s.Points[1] : s.Points[s.Points.Count - 2];

        static void Dp(List<Vector2> p, int i, int j, bool[] keep)
        {
            if (j <= i + 1) return;
            float best = -1; int k = -1;
            for (int m = i + 1; m < j; m++) { float d = SegDist(p[m], p[i], p[j]); if (d > best) { best = d; k = m; } }
            if (best > Tolerance) { keep[k] = true; Dp(p, i, k, keep); Dp(p, k, j, keep); }
        }

        static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a; float L2 = ab.LengthSquared(); if (L2 < 1e-8f) return Vector2.Distance(p, a);
            float t = Math.Clamp(Vector2.Dot(p - a, ab) / L2, 0, 1); return Vector2.Distance(p, a + ab * t);
        }
    }
}
