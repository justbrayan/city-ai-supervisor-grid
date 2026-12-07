// [UNITY CHANGE] Trees and greenery placed by rule (deterministic, no random generator): pure logic, no Unity types.
// MapRenderer / Trees3D draw exactly these trees; the headless runner checks them. The road, sidewalk and crossing geometry is
// never changed: trees only go where nobody walks or drives.
//
// Rules
//  • Candidates on a 6 m lattice over the map square, each shifted by a stable hash of its lattice cell (no visible grid).
//    Kept with a probability by area: green land use (pitch, recreation ground, park, grass, garden) 90 %, residential 55 %,
//    other ground 35 %, construction sites none. So greenery is spread over the whole city, densest in its green spaces.
//  • Three kinds for variety (by hash): broad plane trees (7–11 m), round camphor-like trees (5–8 m), shrubs (2.5–4 m); a spot
//    too tight for a tree may still take a shrub.
//  • Valid = the trunk stands outside every building / placeholder block (crown at most half over a wall), outside every
//    carriageway with its crown clear of the traffic lanes, outside every walkway band (pedestrian and robot networks, corners
//    included) with the trunk ≥ 0.6 m from the walking band, ≥ 2 m (+ crown) from every zebra, ≥ 10 m from every road junction
//    (sight lines), ≥ 2 m from street lights and signal poles, ≥ 3 m from business entrances / restaurant bays, and not
//    crowding another tree. Trees are therefore never on pedestrian ground: the walker, people and robots never reach them.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using STP.Core.Map;

namespace STP.Core.Nav
{
    public sealed class Tree
    {
        public Vector2 P;          // trunk centre
        public float Height;       // m, top of the crown
        public float Crown;        // crown radius (m)
        public float CrownBase;    // height of the crown's lowest point (m)
        public float Trunk;        // trunk radius (m): the collider used by the first-person walker
        public int Kind;           // 0 plane tree, 1 round tree, 2 shrub
        public float Tint;         // 0..1 stable colour variation
    }

    /// <summary>[UNITY CHANGE 2026-12-03] A flat irregular grass patch (drawn on the ground under everything else).</summary>
    public sealed class GrassPatch { public Vector2 C; public float R; public List<Vector2> Poly; public float Tint; }
    /// <summary>[UNITY CHANGE 2026-12-03] A small flower bed: Count low flowers (≤ 0.5 m) within R of P, one colour palette.</summary>
    public sealed class FlowerBed { public Vector2 P; public float R; public int Count, Palette; public float Seed; }

    public static class Greenery
    {
        public const float Step = 6f, NodeClear = 10f, WalkGap = 0.6f, ZebraGap = 2f, PoleGap = 2f, BizGap = 3f;

        static readonly HashSet<string> Green = new HashSet<string> { "pitch", "recreation_ground", "park", "grass", "garden", "village_green", "playground" };

        sealed class Grid<T>
        {
            const float C = 20; readonly Dictionary<long, List<T>> cells = new Dictionary<long, List<T>>();
            static long K(int x, int y) => ((long)x << 32) ^ (uint)y;
            public void Add(T it, Vector2 lo, Vector2 hi)
            {
                for (int x = (int)Math.Floor(lo.X / C); x <= (int)Math.Floor(hi.X / C); x++)
                    for (int y = (int)Math.Floor(lo.Y / C); y <= (int)Math.Floor(hi.Y / C); y++)
                    { List<T> l; if (!cells.TryGetValue(K(x, y), out l)) cells[K(x, y)] = l = new List<T>(); l.Add(it); }
            }
            public List<T> At(Vector2 p) { List<T> l; return cells.TryGetValue(K((int)Math.Floor(p.X / C), (int)Math.Floor(p.Y / C)), out l) ? l : Empty; }
            static readonly List<T> Empty = new List<T>();
        }

        static void Box(IEnumerable<Vector2> pts, float m, out Vector2 lo, out Vector2 hi)
        {
            lo = new Vector2(float.MaxValue); hi = new Vector2(float.MinValue);
            foreach (var q in pts) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
            lo -= new Vector2(m); hi += new Vector2(m);
        }

        static uint Hash(int x, int y, int k)
        {
            unchecked { uint h = 2166136261; h = (h ^ (uint)x) * 16777619; h = (h ^ (uint)y) * 16777619; h = (h ^ (uint)k) * 16777619; h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; return h; }
        }
        static float U(int x, int y, int k) => (Hash(x, y, k) % 10000) / 10000f;

        static float DistToRing(Vector2 p, List<Vector2> f)
        {
            float best = float.MaxValue;
            for (int i = 0, j = f.Count - 1; i < f.Count; j = i++)
            {
                var a = f[j]; var ab = f[i] - a; float t = ab.LengthSquared() > 1e-9f ? Math.Max(0, Math.Min(1, Vector2.Dot(p - a, ab) / ab.LengthSquared())) : 0;
                best = Math.Min(best, Vector2.Distance(p, a + ab * t));
            }
            return best;
        }

        sealed class Index
        {
            public Grid<Building> Blds; public Grid<MapSegment> Roads; public Grid<WalkEdge> Walks; public Grid<Vector2> Nodes, Poles, Biz; public Grid<LandUse> Areas;
            public Vector2 Min, Max;
        }

        static Index Indexes(CityMap map, WalkNetwork ped, WalkNetwork robot)
        {
            // spatial indexes of everything greenery must keep clear of
            var blds = new Grid<Building>(); foreach (var b in map.Buildings.Concat(map.Placeholders ?? new List<Building>())) { Vector2 lo, hi; Box(b.Footprint, 4, out lo, out hi); blds.Add(b, lo, hi); }
            var roads = new Grid<MapSegment>(); foreach (var s in map.Segments.Values.Where(x => x.IsRoad)) { Vector2 lo, hi; Box(s.Points, (float)(s.CarriagewayW / 2 + Math.Abs(s.CarOffset)) + 5, out lo, out hi); roads.Add(s, lo, hi); }
            var walks = new Grid<WalkEdge>(); foreach (var net in new[] { ped, robot }) foreach (var e in net.Edges) { Vector2 lo, hi; Box(e.Pts, Math.Max(e.Width, WalkNetwork.CrossingWidth) / 2 + 5, out lo, out hi); walks.Add(e, lo, hi); }
            var spots = new Grid<Vector2>();
            var deg = new Dictionary<long, int>(); foreach (var sg in map.Segments.Values.Where(x => x.IsRoad)) foreach (var id in new[] { sg.A, sg.B }) { int c; deg.TryGetValue(id, out c); deg[id] = c + 1; }
            foreach (var kv in deg) { MapNode n; if (kv.Value >= 2 && map.Nodes.TryGetValue(kv.Key, out n)) spots.Add(n.P, n.P - new Vector2(NodeClear), n.P + new Vector2(NodeClear)); }   // road junctions and bends
            var poles = new Grid<Vector2>();
            foreach (var l in map.StreetLights ?? new List<StreetLight>()) poles.Add(l.P, l.P - new Vector2(PoleGap), l.P + new Vector2(PoleGap));
            foreach (var q in map.SignalPoles ?? new List<SignalPole>()) poles.Add(q.P, q.P - new Vector2(PoleGap), q.P + new Vector2(PoleGap));
            var biz = new Grid<Vector2>(); foreach (var z in map.Businesses) biz.Add(z.P, z.P - new Vector2(BizGap), z.P + new Vector2(BizGap));
            var areas = new Grid<LandUse>(); foreach (var a in map.LandUse) { Vector2 lo, hi; Box(a.Polygon, 0, out lo, out hi); areas.Add(a, lo, hi); }
            Vector2 min, max;
            if (map.Square != null) { min = map.Square.Min; max = map.Square.Max; } else Box(map.Segments.Values.SelectMany(s => s.Points), 0, out min, out max);
            return new Index { Blds = blds, Roads = roads, Walks = walks, Nodes = spots, Poles = poles, Biz = biz, Areas = areas, Min = min, Max = max };
        }

        public static List<Tree> Build(CityMap map, WalkNetwork ped, WalkNetwork robot)
        {
            var idx = Indexes(map, ped, robot); var blds = idx.Blds; var roads = idx.Roads; var walks = idx.Walks; var spots = idx.Nodes; var poles = idx.Poles; var biz = idx.Biz; var areas = idx.Areas;
            Vector2 min = idx.Min, max = idx.Max;
            var placed = new Grid<Tree>();

            var trees = new List<Tree>();
            for (int ix = 0; min.X + ix * Step <= max.X; ix++)
                for (int iy = 0; min.Y + iy * Step <= max.Y; iy++)
                {
                    var p = new Vector2(min.X + (ix + 0.15f + 0.7f * U(ix, iy, 1)) * Step, min.Y + (iy + 0.15f + 0.7f * U(ix, iy, 2)) * Step);
                    if (p.X > max.X - 2 || p.Y > max.Y - 2) continue;
                    string kind = null; foreach (var a in areas.At(p)) if (Polyline.PointInPolygon(p, a.Polygon)) { kind = a.Kind; if (Green.Contains(kind)) break; }
                    float keep = kind == null ? 0.35f : Green.Contains(kind) ? 0.9f : kind == "residential" ? 0.55f : kind == "construction" ? 0f : 0.35f;
                    if (U(ix, iy, 3) >= keep) continue;
                    int k0 = (int)(U(ix, iy, 4) * 3); if (k0 > 2) k0 = 2;
                    float s1 = U(ix, iy, 5), s2 = U(ix, iy, 6);
                    for (int kind2 = k0; kind2 <= 2; kind2++)   // a tight spot: try a smaller kind before giving up
                    {
                        var t = Make(kind2, s1, s2); t.P = p; t.Tint = U(ix, iy, 7);
                        if (!Valid(t, blds, roads, walks, spots, poles, biz, placed)) continue;
                        trees.Add(t); placed.Add(t, p - new Vector2(4), p + new Vector2(4)); break;
                    }
                }
            return trees;
        }

        // ---------------- [UNITY CHANGE 2026-12-03] grass patches and flower beds ----------------
        public const float GrassStep = 5f, FlowerStep = 7f, GroundWalkGap = 0.4f, GroundZebraGap = 1.5f, GroundNodeClear = 4f, GroundPoleGap = 0.8f, GroundBizGap = 3f;

        /// <summary>Grass patches and flower beds, by the same rules as the trees: deterministic hash lattice (5 m for grass, 7 m for
        /// flowers, each point jittered), more of them in green land use, none on construction sites. Every point of a patch
        /// outline and the whole of a flower bed stay ≥ 0.4 m off every walkway band (pedestrian and robot networks), ≥ 1.5 m
        /// off zebras, off every carriageway (+0.3 m), outside buildings, ≥ 4 m from road junctions, ≥ 0.8 m from street lights
        /// and signal poles, ≥ 3 m from business entrances; flower beds also keep 0.5 m from tree trunks. Shapes, sizes, tints
        /// and flower colours vary by hash, so no two neighbours repeat. Grass is flat (drawn on the ground); flowers are low
        /// (≤ 0.5 m), so nothing hides a signal, junction or entrance or touches anyone's path.</summary>
        public static void Ground(CityMap map, WalkNetwork ped, WalkNetwork robot, List<Tree> trees, out List<GrassPatch> grass, out List<FlowerBed> flowers)
        {
            var ix = Indexes(map, ped, robot); grass = new List<GrassPatch>(); flowers = new List<FlowerBed>();
            var tg = new Grid<Tree>(); foreach (var t in trees ?? new List<Tree>()) tg.Add(t, t.P - new Vector2(1), t.P + new Vector2(1));
            var placedF = new Grid<FlowerBed>();
            for (int ix0 = 0; ix.Min.X + ix0 * GrassStep <= ix.Max.X; ix0++)
                for (int iy = 0; ix.Min.Y + iy * GrassStep <= ix.Max.Y; iy++)
                {
                    var p = new Vector2(ix.Min.X + (ix0 + 0.1f + 0.8f * U(ix0, iy, 11)) * GrassStep, ix.Min.Y + (iy + 0.1f + 0.8f * U(ix0, iy, 12)) * GrassStep);
                    if (p.X > ix.Max.X - 2 || p.Y > ix.Max.Y - 2) continue;
                    float keep = Keep(ix, p, 0.75f, 0.4f, 0.25f); if (U(ix0, iy, 13) >= keep) continue;
                    float r = 1.0f + 1.6f * U(ix0, iy, 14);
                    for (int tries = 0; tries < 2; tries++, r *= 0.6f)   // a tight spot: a smaller patch
                    {
                        var poly = new List<Vector2>(); int n = 9; float rot = U(ix0, iy, 15) * 6.283f;
                        for (int k = 0; k < n; k++) { float a = rot + k * 6.283f / n, rr = r * (0.72f + 0.45f * U(ix0 * 31 + k, iy, 16)); poly.Add(p + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * rr); }
                        if (!poly.All(q => Clear(ix, q, 0f)) || !Clear(ix, p, 0f)) continue;
                        grass.Add(new GrassPatch { C = p, R = r, Poly = poly, Tint = U(ix0, iy, 17) }); break;
                    }
                }
            for (int ix0 = 0; ix.Min.X + ix0 * FlowerStep <= ix.Max.X; ix0++)
                for (int iy = 0; ix.Min.Y + iy * FlowerStep <= ix.Max.Y; iy++)
                {
                    var p = new Vector2(ix.Min.X + (ix0 + 0.15f + 0.7f * U(ix0, iy, 21)) * FlowerStep, ix.Min.Y + (iy + 0.15f + 0.7f * U(ix0, iy, 22)) * FlowerStep);
                    if (p.X > ix.Max.X - 2 || p.Y > ix.Max.Y - 2) continue;
                    float keep = Keep(ix, p, 0.45f, 0.22f, 0.08f); if (U(ix0, iy, 23) >= keep) continue;
                    float r = 0.5f + 0.7f * U(ix0, iy, 24);
                    if (!Clear(ix, p, r)) continue;
                    if (tg.At(p).Any(t => Vector2.Distance(t.P, p) < r + t.Trunk + 0.5f)) continue;
                    if (placedF.At(p).Any(f => Vector2.Distance(f.P, p) < f.R + r + 2f)) continue;
                    var fb = new FlowerBed { P = p, R = r, Count = 5 + (int)(U(ix0, iy, 25) * 9), Palette = (int)(U(ix0, iy, 26) * 6), Seed = U(ix0, iy, 27) };
                    flowers.Add(fb); placedF.Add(fb, p - new Vector2(3), p + new Vector2(3));
                }
        }

        static float Keep(Index ix, Vector2 p, float green, float resid, float other)
        {
            string kind = null; foreach (var a in ix.Areas.At(p)) if (Polyline.PointInPolygon(p, a.Polygon)) { kind = a.Kind; if (Green.Contains(kind)) break; }
            return kind == null ? other : Green.Contains(kind) ? green : kind == "residential" ? resid : kind == "construction" ? 0f : other;
        }

        /// <summary>Point p, with margin r around it, is clear of everything greenery on the ground must not touch.</summary>
        static bool Clear(Index ix, Vector2 p, float r)
        {
            foreach (var b in ix.Blds.At(p)) if (b.Contains(p) || DistToRing(p, b.Footprint) < r + 0.1f) return false;
            foreach (var s in ix.Roads.At(p)) if (s.CarLateral(p) < s.CarriagewayW / 2 + r + 0.3f) return false;
            foreach (var e in ix.Walks.At(p))
            {
                float d; Polyline.Project(e.Pts, p, out d);
                if (e.Kind == EdgeKind.Crossing) { if (d < WalkNetwork.CrossingWidth / 2 + GroundZebraGap + r) return false; }
                else if (d < e.Width / 2 + GroundWalkGap + r) return false;
            }
            foreach (var n in ix.Nodes.At(p)) if (Vector2.Distance(n, p) < GroundNodeClear + r) return false;
            foreach (var q in ix.Poles.At(p)) if (Vector2.Distance(q, p) < GroundPoleGap + r) return false;
            foreach (var z in ix.Biz.At(p)) if (Vector2.Distance(z, p) < GroundBizGap + r) return false;
            return true;
        }

        static Tree Make(int kind, float a, float b)
        {
            switch (kind)
            {
                case 0: return new Tree { Kind = 0, Height = 7 + 4 * a, Crown = 2.4f + 1.0f * b, CrownBase = 2.6f + 0.6f * b, Trunk = 0.22f };   // plane tree
                case 1: return new Tree { Kind = 1, Height = 5 + 3 * a, Crown = 1.8f + 0.8f * b, CrownBase = 1.8f + 0.5f * a, Trunk = 0.17f };   // round tree
                default: return new Tree { Kind = 2, Height = 2.5f + 1.5f * a, Crown = 1.0f + 0.6f * b, CrownBase = 0.3f, Trunk = 0.08f };      // shrub
            }
        }

        static bool Valid(Tree t, Grid<Building> blds, Grid<MapSegment> roads, Grid<WalkEdge> walks, Grid<Vector2> nodes, Grid<Vector2> poles, Grid<Vector2> biz, Grid<Tree> placed)
        {
            var p = t.P;
            foreach (var b in blds.At(p)) { if (b.Contains(p) || DistToRing(p, b.Footprint) < Math.Max(t.Trunk + 0.4f, t.Crown * 0.5f)) return false; }
            foreach (var s in roads.At(p)) if (s.CarLateral(p) < s.CarriagewayW / 2 + Math.Max(0.8f, t.Crown * 0.75f)) return false;
            foreach (var e in walks.At(p))
            {
                float d; Polyline.Project(e.Pts, p, out d);
                if (e.Kind == EdgeKind.Crossing) { if (d < WalkNetwork.CrossingWidth / 2 + ZebraGap + t.Crown * 0.5f) return false; }
                else if (d < e.Width / 2 + t.Trunk + WalkGap) return false;
            }
            foreach (var n in nodes.At(p)) if (Vector2.Distance(n, p) < NodeClear) return false;
            foreach (var q in poles.At(p)) if (Vector2.Distance(q, p) < PoleGap + t.Trunk) return false;
            foreach (var z in biz.At(p)) if (Vector2.Distance(z, p) < BizGap) return false;
            foreach (var o in placed.At(p)) if (Vector2.Distance(o.P, p) < (o.Crown + t.Crown) * 0.75f) return false;
            return true;
        }
    }
}
