// The Free Roam player ("YOU", the inspector walker), ported from V6 realPlayerStep: a ghost for the simulation (not in
// Peds / Robots: nobody yields to it, it never blocks or touches anyone, robots and the Grid never see it), but it walks
// only on pedestrian ground — sidewalks, corners, shared lanes / footpaths and zebra strips of the people's walk network —
// never inside a building (footprint + clearance) and never on the carriageway outside a zebra. It does not step onto a
// signalised zebra while the walk signal is red (one already on it finishes crossing).
// Engine-free: the Unity first-person camera only feeds it a move direction and reads its position.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using STP.Core.Map;
using STP.Core.Nav;

namespace STP.Core.Sim
{
    public sealed class PlayerWalker
    {
        public Vector2 Pos;
        public float Yaw;                 // heading, radians, 0 = east, counter-clockwise (north = π/2)
        public float Speed;               // m/s: SimConfig.PlayerWalkSpeed (3 × 1.4 m/s); Shift = SimConfig.PlayerRunSpeed; × the Sandbox slider
        public float Radius = 0.25f;      // body clearance kept from building walls
        public string Status = "WALKING";
        public int OnCrossing = -1;       // zebra edge it is on (it may finish crossing when the light changes)

        readonly Simulation sim;
        readonly List<Map.Building> solids; readonly List<Tree> trees; readonly Dictionary<long, List<int>> treeGrid = new Dictionary<long, List<int>>();
        const float Cell = 10;
        readonly Dictionary<long, List<int>> edgeGrid = new Dictionary<long, List<int>>(), bldGrid = new Dictionary<long, List<int>>();

        public PlayerWalker(Simulation sim, Vector2? start = null)
        {
            this.sim = sim; Speed = (float)sim.Cfg.PlayerWalkSpeed;
            var net = sim.PedNet;
            foreach (var e in net.Edges) { float r = e.Width / 2 + 0.5f; Index(edgeGrid, e.Pts, r, e.Id); }
            solids = new List<Map.Building>(sim.Map.Buildings); if (sim.Map.Placeholders != null) solids.AddRange(sim.Map.Placeholders);   // mapped buildings + placeholder blocks
            for (int i = 0; i < solids.Count; i++) Index(bldGrid, solids[i].Footprint, Radius + 0.5f, i);
            trees = sim.Map.Trees ?? new List<Tree>();   // [UNITY CHANGE] tree trunks are solid (they stand off the walkways anyway)
            for (int i = 0; i < trees.Count; i++) Index(treeGrid, new[] { trees[i].P }, trees[i].Trunk + Radius + 0.5f, i);
            // start: the walkway spot nearest the requested point (default: the middle of the map), on the walkway's centre line
            Vector2 q = start ?? Centre(sim.Map);
            Map.MapSegment sg;   // [UNITY CHANGE] a street sidewalk (not a back alley) when there is one
            var s = net.Nearest(q, e => e.Kind == EdgeKind.Along && e.Width >= 1.2f && sim.Map.Segments.TryGetValue(e.Seg, out sg) && !sg.Shared);
            if (s.Edge < 0) s = net.Nearest(q, e => e.Kind == EdgeKind.Along && e.Width >= 1.2f);
            Pos = s.Edge >= 0 ? net.PointAt(s) : q;
            if (s.Edge >= 0) { Vector2 d; Polyline.At(net.Edges[s.Edge].Pts, s.At, out d); Yaw = (float)Math.Atan2(d.Y, d.X); }
        }

        static Vector2 Centre(CityMap m)
        {
            if (m.Square != null) return m.Square.Centre;   // [UNITY CHANGE] the square map's centre
            Vector2 lo = new Vector2(float.MaxValue), hi = new Vector2(float.MinValue);
            foreach (var s in m.Segments.Values) foreach (var p in s.Points) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            return (lo + hi) / 2;
        }

        static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;
        static void Index(Dictionary<long, List<int>> g, IList<Vector2> pts, float r, int id)
        {
            Vector2 lo = new Vector2(float.MaxValue), hi = new Vector2(float.MinValue);
            foreach (var p in pts) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            for (int x = (int)Math.Floor((lo.X - r) / Cell); x <= (int)Math.Floor((hi.X + r) / Cell); x++)
                for (int y = (int)Math.Floor((lo.Y - r) / Cell); y <= (int)Math.Floor((hi.Y + r) / Cell); y++)
                {
                    List<int> l; long k = Key(x, y); if (!g.TryGetValue(k, out l)) g[k] = l = new List<int>();
                    l.Add(id);
                }
        }
        static List<int> At(Dictionary<long, List<int>> g, Vector2 p) { List<int> l; return g.TryGetValue(Key((int)Math.Floor(p.X / Cell), (int)Math.Floor(p.Y / Cell)), out l) ? l : null; }

        static float DistToPolyline(Vector2 q, IList<Vector2> pts)
        {
            float best = float.MaxValue;
            for (int i = 1; i < pts.Count; i++)
            {
                var a = pts[i - 1]; var ab = pts[i] - a; float L2 = ab.LengthSquared();
                float t = L2 < 1e-9f ? 0 : Math.Max(0, Math.Min(1, Vector2.Dot(q - a, ab) / L2));
                best = Math.Min(best, Vector2.Distance(q, a + ab * t));
            }
            return best;
        }

        /// <summary>Inside a building footprint or closer than Radius to its wall.</summary>
        public bool InBuilding(Vector2 p)
        {
            var tl = At(treeGrid, p); if (tl != null) foreach (int i in tl) if (Vector2.Distance(trees[i].P, p) < trees[i].Trunk + Radius) return true;   // a tree trunk
            var l = At(bldGrid, p); if (l == null) return false;
            foreach (int i in l)
            {
                var f = solids[i].Footprint;
                if (Polyline.PointInPolygon(p, f)) return true;
                var ring = new List<Vector2>(f) { f[0] };
                if (DistToPolyline(p, ring) < Radius) return true;
            }
            return false;
        }

        /// <summary>Pedestrian ground: on a sidewalk / corner / shared way (sidewalk = true) or on a zebra strip (crossing ≥ 0).</summary>
        public bool OnGround(Vector2 p, out bool sidewalk, out int crossing)
        {
            sidewalk = false; crossing = -1;
            var l = At(edgeGrid, p); if (l == null) return false;
            foreach (int id in l)
            {
                var e = sim.PedNet.Edges[id];
                if (DistToPolyline(p, e.Pts) > e.Width / 2) continue;
                if (e.Kind == EdgeKind.Crossing) { if (crossing < 0 || e.Signalised) crossing = id; } else sidewalk = true;
            }
            return sidewalk || crossing >= 0;
        }

        /// <summary>Allowed to stand at p (coming from the current position): pedestrian ground, not in a building, not stepping onto a red zebra.</summary>
        public bool Allowed(Vector2 p, out string why)
        {
            bool sw; int cr; why = null;
            if (!OnGround(p, out sw, out cr)) { why = "EDGE OF THE WALKWAY"; return false; }
            if (InBuilding(p)) { why = "BUILDING"; return false; }
            if (!sw && cr >= 0 && cr != OnCrossing)
            {
                var z = sim.PedNet.Edges[cr];
                if (z.Signalised && !(sim.Signals.WalkLeft(z.Node, z.Seg, sim.Time) > 0)) { why = "WAIT: RED SIGNAL"; return false; }
            }
            return true;
        }

        /// <summary>Move by input fwd / right (each −1…1, combined length capped at 1) for dt seconds, sliding along walls and
        /// walkway edges. Returns the distance moved.</summary>
        public float Move(float fwd, float right, double dt, float speedFactor = 1)
        {
            var h = new Vector2((float)Math.Cos(Yaw), (float)Math.Sin(Yaw)); var rt = new Vector2(h.Y, -h.X);
            var v = h * fwd + rt * right; float m = v.Length(); if (m < 1e-4f) { Status = "STANDING"; return 0; }
            if (m > 1) v /= m;
            float total = Speed * speedFactor * (float)dt; int n = Math.Max(1, (int)Math.Ceiling(total / 0.1f)); float moved = 0;
            for (int i = 0; i < n; i++)
            {
                var step = v * (total / n); string why;
                if (Try(step, out why) || Try(new Vector2(step.X, 0), out _) || Try(new Vector2(0, step.Y), out _)) { moved += total / n; Status = "WALKING"; }
                else { Status = why ?? "BLOCKED"; break; }
            }
            return moved;
        }

        bool Try(Vector2 step, out string why)
        {
            why = null; if (step.LengthSquared() < 1e-10f) return false;
            var p = Pos + step; if (!Allowed(p, out why)) return false;
            bool sw; int cr; OnGround(p, out sw, out cr);
            OnCrossing = !sw && cr >= 0 ? cr : -1;
            Pos = p; return true;
        }

        /// <summary>Protocol Tests: stand at a safe viewing spot near `focus` — on pedestrian ground, 8–20 m away (about 12 m
        /// preferred), clear of buildings, people, robots and obstacles — facing it. Only the viewer moves; nothing in the
        /// simulation is changed. False if no such spot exists (then the viewer stays where it is).</summary>
        public bool ViewPoint(Vector2 focus)
        {
            var net = sim.PedNet; Vector2 best = default; float bestScore = float.MaxValue; bool found = false;
            foreach (var e in net.Edges)
            {
                if (e.Kind != EdgeKind.Along || e.Width < 1.2f) continue;
                for (float s = 0.5f; s < e.Length - 0.5f; s += 2f)
                {
                    var p = Polyline.At(e.Pts, s, out _); float d = Vector2.Distance(p, focus);
                    if (d < 8 || d > 20) continue;
                    string why; if (!Allowed(p, out why) || InBuilding(p)) continue;
                    if (sim.Peds.Any(q => Vector2.Distance(q.Pos, p) < 1.5f) || sim.Robots.Any(q => Vector2.Distance(q.Pos, p) < 2f) || sim.Obstacles.Any(o => Vector2.Distance(o.P, p) < o.Radius + 1.5f)) continue;
                    float score = Math.Abs(d - 12) + (Sight(p, focus) ? 0 : 1000);   // [UNITY CHANGE] never behind a building: a clear line of sight wins
                    if (score < bestScore) { bestScore = score; best = p; found = true; }
                }
            }
            if (!found) return false;
            Pos = best; OnCrossing = -1; Status = "STANDING"; var dir = focus - best; Yaw = (float)Math.Atan2(dir.Y, dir.X);
            return true;
        }

        /// <summary>[UNITY CHANGE] True when no building or placeholder block stands between a and b (eye-level line of sight).</summary>
        public bool Sight(Vector2 a, Vector2 b)
        {
            var seen = new HashSet<int>(); float len = Vector2.Distance(a, b);
            for (float t = 0; t <= len + Cell; t += Cell / 2)
            {
                var q = a + (b - a) * Math.Min(1, len > 0 ? t / len : 0); var l = At(bldGrid, q); if (l == null) continue;
                foreach (int i in l)
                {
                    if (!seen.Add(i)) continue; var f = solids[i].Footprint;
                    if (Polyline.PointInPolygon(b, f)) return false;
                    for (int k = 0, j = f.Count - 1; k < f.Count; j = k++) if (Polyline.SegmentsIntersect(a, b, f[j], f[k])) return false;
                }
            }
            return true;
        }

        public void Turn(float yawDelta) { Yaw += yawDelta; if (Yaw > Math.PI) Yaw -= (float)(2 * Math.PI); if (Yaw < -Math.PI) Yaw += (float)(2 * Math.PI); }
    }
}
