// Derives how much room there really is beside each street from the MAPPED building footprints (no invented data):
// rays are cast sideways from the centreline every 2 m; the nearest footprint on each side bounds that side's sidewalk.
// Car-free streets that are not already shared (e.g. Wujiang Rd food street: foot + robot only in OSM) become one shared
// walkway between the buildings instead of an assumed carriageway with two sidewalks.
using System;
using System.Collections.Generic;
using System.Numerics;
using STP.Core.Nav;

namespace STP.Core.Map
{
    public static class BuildingClearance
    {
        public const float MaxRay = 30f, SampleEvery = 2f, NodeSkip = 2f;

        public static void Apply(CityMap map, SimDims dims = null)
        {
            var cycleNames = new HashSet<string>(); foreach (var q in map.Segments.Values) if (!string.IsNullOrEmpty(q.Name) && BikeNetwork.HasCycleTags(q)) cycleNames.Add(q.Name);
            var boxes = new List<(Building b, Vector2 lo, Vector2 hi)>();
            foreach (var b in map.Buildings)
            {
                Vector2 lo = new Vector2(float.MaxValue), hi = new Vector2(float.MinValue);
                foreach (var p in b.Footprint) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
                boxes.Add((b, lo, hi));
            }
            foreach (var s in map.Segments.Values)
            {
                float cl = float.PositiveInfinity, cr = float.PositiveInfinity;
                foreach (var q in Profile(s, boxes)) { cl = Math.Min(cl, q.left); cr = Math.Min(cr, q.right); }
                s.ClearLeft = cl; s.ClearRight = cr;
                if (s.Shared) { if (dims != null) s.SharedW = Math.Max(s.SharedW, dims.MixedWalkway); FitShared(s, cl, cr); Note(map, s, dims); continue; }   // mapped alleys / footpaths: keep their walkway between the buildings (2026-12-02); [UNITY CHANGE] at least one person + two robots wide where the buildings allow   // mapped alleys / footpaths: keep their walkway between the buildings (2026-12-02)
                if (!s.IsRoad)
                {   // no cars here: the whole space between the buildings is one walkway
                    double room = 2 * (Math.Min(cl, cr) - 0.2), nominal = s.CarriagewayW + 2 * s.SidewalkW;
                    s.Shared = true; s.SharedW = Math.Max(0, Math.Min(nominal, room)); s.SidewalkW = 0; s.CarriagewayW = s.SharedW;
                    s.SidewalkSource = s.CarriagewaySource = Provenance.Derived;
                    FitShared(s, cl, cr); Note(map, s, dims);
                }
                else
                {
                    if (dims != null) Fit(map, s, cl, cr, dims, cycleNames);
                    if (cl < s.CarriagewayW / 2 + s.SidewalkW + 0.2 || cr < s.CarriagewayW / 2 + s.SidewalkW + 0.2) s.SidewalkSource = Provenance.Derived;
                }
            }
        }

        /// <summary>Clearance to the nearest footprint on each side, sampled every SampleEvery m along the centreline.</summary>
        public static List<(float at, float left, float right)> Profile(MapSegment s, List<(Building b, Vector2 lo, Vector2 hi)> boxes)
        {
            var r = new List<(float, float, float)>(); float L = Polyline.Length(s.Points);
            for (float d = Math.Min(NodeSkip, L / 2); d <= L - Math.Min(NodeSkip, L / 2); d += SampleEvery)
            {
                Vector2 dir; var o = Polyline.At(s.Points, d, out dir); var n = Polyline.Left(dir); float cl = float.PositiveInfinity, cr = float.PositiveInfinity;
                foreach (var bx in boxes)
                {
                    if (o.X < bx.lo.X - MaxRay || o.X > bx.hi.X + MaxRay || o.Y < bx.lo.Y - MaxRay || o.Y > bx.hi.Y + MaxRay) continue;
                    cl = Math.Min(cl, Ray(o, n, bx.b.Footprint)); cr = Math.Min(cr, Ray(o, -n, bx.b.Footprint));
                }
                r.Add((d, cl, cr));
            }
            return r;
        }

        public static List<(Building b, Vector2 lo, Vector2 hi)> Boxes(CityMap map)
        {
            var boxes = new List<(Building b, Vector2 lo, Vector2 hi)>();
            foreach (var b in map.Buildings) { Vector2 lo = new Vector2(float.MaxValue), hi = new Vector2(float.MinValue); foreach (var p in b.Footprint) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); } boxes.Add((b, lo, hi)); }
            return boxes;
        }

        /// <summary>[UNITY CHANGE] Road → sidewalk → buildings. Chooses the carriageway width and its sideways shift (CarOffset)
        /// inside the space between the mapped buildings, so that both sidewalks border the carriageway directly and are wide
        /// enough. Tried in this order (people first), the first that fits wins:
        ///   1. two car lanes (+ bike lanes, or the mapped width if wider) and full sidewalks (≥ MixedWalkway)
        ///   2. the same carriageway, sidewalks MixedWalkway (one person + two robots side by side)
        ///   3. two car lanes (+ bikes), sidewalks MixedWalkway
        ///   4. two car lanes (+ bikes), sidewalks TwoPeopleWalkway
        ///   5. a narrow two-way carriageway where cars still pass slowly (PassingCarSpace), sidewalks TwoPeopleWalkway
        ///   6. one shared car lane (SingleLaneW), sidewalks TwoPeopleWalkway
        ///   7. one shared car lane, a TwoPeopleWalkway sidewalk on the roomier side only (the other kerb meets the buildings)
        ///   8. nothing fits: one car lane centred between the buildings (people use the narrow-lane band, MapSegment.PersonSide)
        /// The centreline stays inside the carriageway and the shift is small (|CarOffset| ≤ min(CarriagewayW / 2 − 0.5, MaxCarShift)). Everything built later (walk
        /// networks, crossings, bike lanes, car lanes, lights, drawing) reads these widths and the shifted kerbs.</summary>
        /// <summary>[UNITY CHANGE] Largest sideways shift of a carriageway from the mapped centreline. Larger shifts put its lanes
        /// out of line with the next street's at a junction (cars met inside the box), so a wider road gives up width first.</summary>
        public const double MaxCarShift = 1.0;

        static void Fit(CityMap map, MapSegment s, float cl, float cr, SimDims dims, HashSet<string> cycleNames)
        {
            double bikes = 0;
            if (!BikeNetwork.Prohibited(s))
            {
                if (BikeNetwork.HasCycleTags(s)) foreach (int side in new[] { +1, -1 }) { var l = BikeNetwork.FromTags(s, side); if (l != null) bikes += (l.Kind == BikeLaneKind.Track ? BikeNetwork.TrackW + BikeNetwork.TrackBuffer : BikeNetwork.LaneW); }
                else if (!string.IsNullOrEmpty(s.Name) && cycleNames.Contains(s.Name)) bikes = 2 * BikeNetwork.LaneW;   // may carry an inferred continuation
            }
            double car = dims.MinCarSpace + bikes, full = Math.Max(s.CarriagewayW, car), one = dims.SingleLaneW, pass = Math.Min(car, dims.PassingCarSpace);
            double mix = dims.MixedWalkway, two = dims.TwoPeopleWalkway, nominal = Math.Max(s.SidewalkW, mix);
            double L = cl - 0.2, R = cr - 0.2;   // room each side of the centreline before the buildings
            var tries = new[] { (full, nominal, nominal), (full, mix, mix), (car, mix, mix), (car, two, two), (pass, two, two), (one, two, two), (one, L >= R ? two : 0, L >= R ? 0 : two) };
            double cw = 0, off = 0; int level = 0;
            for (int i = 0; i < tries.Length && level == 0; i++)
            {
                var (w, sl, sr) = tries[i]; double lim = Math.Min(w / 2 - 0.5, MaxCarShift);
                double hi = Math.Min(L - sl - w / 2, lim), lo = Math.Max(-(R - sr - w / 2), -lim);
                if (sl == 0) lo = Math.Max(lo, w / 2 - L); if (sr == 0) hi = Math.Min(hi, R - w / 2);   // no sidewalk there: the kerb may reach the building line, not beyond
                if (lo <= hi + 1e-9) { cw = w; off = Math.Max(lo, Math.Min(hi, 0)); level = i + 1; }
            }
            if (level == 0) { cw = Math.Max(one, Math.Min(full, L + R)); double lim8 = Math.Min(cw / 2 - 0.5, MaxCarShift); off = Math.Max(-lim8, Math.Min(lim8, (L - R) / 2)); level = 8; }
            if (cw < car - 1e-6) map.WidthNotes.Add(string.Format("{0} {1}: {2:0.0} m (target {3:0.0} m); mapped buildings {4:0.0} / {5:0.0} m from the centreline", s.Id, s.Name ?? s.Highway, cw, car, cl, cr));
            if (Math.Abs(cw - s.CarriagewayW) > 1e-6) s.CarriagewaySource = Provenance.Assumed;
            s.CarriagewayW = cw; s.CarOffset = off; s.SidewalkW = nominal; s.FitLevel = level;
            s.NoWalkSide = level == 7 ? (L >= R ? -1 : +1) : 0;
            Note(map, s, dims);
        }

        /// <summary>Walkways narrower than two people side by side (with why), for the headless report.</summary>
        static void Note(CityMap map, MapSegment s, SimDims dims)
        {
            if (dims == null || !map.FootEdges.Contains(s.Id)) return;
            if (s.Shared) { if (s.SharedW < dims.TwoPeopleWalkway - 1e-6) map.SidewalkNotes.Add(string.Format("{0} {1}: shared way {2:0.0} m between buildings {3:0.0} / {4:0.0} m from the centreline", s.Id, s.Name ?? s.Highway, s.SharedW, s.ClearLeft, s.ClearRight)); return; }
            foreach (int sd in new[] { +1, -1 })
                if (sd != s.NoWalkSide && s.SideW(sd) < dims.TwoPeopleWalkway - 1e-6) map.SidewalkNotes.Add(string.Format("{0} {1} {2}: sidewalk {3:0.0} m (fit level {4}); buildings {5:0.0} / {6:0.0} m from the centreline", s.Id, s.Name ?? s.Highway, sd > 0 ? "left" : "right", s.SideW(sd), s.FitLevel, s.ClearLeft, s.ClearRight));
        }

        /// <summary>Shared way: the walkway band [−width/2, +width/2] around the centreline, cut 0.2 m before the nearest building
        /// on each side; if that leaves less than the full width, the band moves toward the side with room.</summary>
        static void FitShared(MapSegment s, float cl, float cr)
        {
            double w = s.SharedW, left = cl - 0.2, right = cr - 0.2;            // free room on each side of the centreline
            if (left >= w / 2 && right >= w / 2) return;                         // the full assumed width fits: unchanged
            double width = Math.Min(w, Math.Max(0, left + right));
            double mid = Math.Max(-right + width / 2, Math.Min(left - width / 2, 0));   // as close to the centreline as the buildings allow
            s.SharedW = width; s.CarriagewayW = width; s.SharedOffset = mid;
            s.SidewalkSource = s.CarriagewaySource = Provenance.Derived;
        }

        /// <summary>Distance along the ray to the first footprint edge (or +inf within MaxRay). A start point inside a footprint counts as 0.</summary>
        static float Ray(Vector2 o, Vector2 n, List<Vector2> poly)
        {
            if (Polyline.PointInPolygon(o, poly)) return 0;
            float best = float.PositiveInfinity;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                Vector2 a = poly[j], e = poly[i] - poly[j];
                float den = n.X * e.Y - n.Y * e.X; if (Math.Abs(den) < 1e-9f) continue;
                Vector2 w = a - o;
                float t = (w.X * e.Y - w.Y * e.X) / den, u = (w.X * n.Y - w.Y * n.X) / den;
                if (t >= 0 && t <= MaxRay && u >= 0 && u <= 1) best = Math.Min(best, t);
            }
            return best;
        }
    }
}
