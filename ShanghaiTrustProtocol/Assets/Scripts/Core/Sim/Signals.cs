// Traffic signals at mapped highway=traffic_signals nodes [OSM]; timing is an [ASSUMPTION] (V6 RSIG: two phases,
// 32 s cycle, 14 s green + 2 s amber each, never both green). Arms are grouped by axis (roughly parallel arms share a phase).
using System;
using System.Collections.Generic;
using System.Numerics;
using STP.Core.Map;
using STP.Core.Nav;

namespace STP.Core.Sim
{
    public enum SignalLight { Green, Amber, Red }

    public sealed class SignalSystem
    {
        readonly SimConfig cfg;
        public readonly Dictionary<long, Dictionary<string, int>> Group = new Dictionary<long, Dictionary<string, int>>();   // node → road arm → phase group 0/1

        public SignalSystem(CityMap map, SimConfig cfg)
        {
            this.cfg = cfg;
            foreach (var n in map.Nodes.Values)
            {
                if (!n.Signal) continue;
                var g = new Dictionary<string, int>(); Vector2? refDir = null;
                foreach (var s in n.Segments)
                {
                    if (!s.IsRoad) continue;
                    var d = WalkNetwork.OutDir(s, n.Id);
                    if (refDir == null) refDir = d;
                    g[s.Id] = Math.Abs(Vector2.Dot(d, refDir.Value)) >= 0.7071f ? 0 : 1;
                }
                if (g.Count > 0) Group[n.Id] = g;
            }
        }

        /// <summary>Car light for a road arm at a signal node.</summary>
        public SignalLight CarLight(long node, string seg, double t)
        {
            Dictionary<string, int> g; int grp;
            if (!Group.TryGetValue(node, out g) || !g.TryGetValue(seg, out grp)) return SignalLight.Green;
            double half = cfg.SignalCycle / 2, u = t % cfg.SignalCycle, inPhase = grp == 0 ? u : (u + half) % cfg.SignalCycle;
            return inPhase < cfg.SignalGreen ? SignalLight.Green : inPhase < half ? SignalLight.Amber : SignalLight.Red;
        }

        /// <summary>Walk signal for the zebra across a road arm: only while the crossing traffic (that arm) is red and the other phase is green.
        /// Returns seconds of walk time left (0 = don't walk).</summary>
        public double WalkLeft(long node, string seg, double t)
        {
            Dictionary<string, int> g; int grp;
            if (!Group.TryGetValue(node, out g) || !g.TryGetValue(seg, out grp)) return double.PositiveInfinity;   // unsignalised
            double half = cfg.SignalCycle / 2, u = t % cfg.SignalCycle, other = grp == 0 ? (u + half) % cfg.SignalCycle : u;   // phase time of the other group
            return other < cfg.SignalGreen ? cfg.SignalGreen - other : 0;
        }

        /// <summary>Seconds until the walk signal of that zebra turns green again (0 while it is green; unsignalised = 0).</summary>
        public double WalkWait(long node, string seg, double t)
        {
            Dictionary<string, int> g; int grp;
            if (!Group.TryGetValue(node, out g) || !g.TryGetValue(seg, out grp)) return 0;
            double half = cfg.SignalCycle / 2, u = t % cfg.SignalCycle, other = grp == 0 ? (u + half) % cfg.SignalCycle : u;
            return other < cfg.SignalGreen ? 0 : cfg.SignalCycle - other;
        }
    }
}
