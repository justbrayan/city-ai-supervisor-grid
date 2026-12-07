// What the human operator may know (V6 operator.js GK): ONLY what registered robots reported through the Grid.
// The operator view never reads Simulation entities (no people, no hidden obstacles, no true robot positions).
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace STP.Core.Grid
{
    public enum Link { Connected, Disconnected }

    public sealed class RobotView { public int Id; public string Label, Company, Status; public Vector2 Pos, Dir; public double Age; public Link Link; }   // Dir: last reported heading

    public sealed class SegmentView { public string Seg; public string Freshness; public string Confidence; public bool Blocked; public int Reporters; }

    public static class GridKnowledge
    {
        // [V6 GK_CFG] lostAfter 3 s, fresh < 20 s, outdated < 90 s
        public const double LostAfter = 3, Fresh = 20, Outdated = 90;

        public static List<RobotView> Robots(CityGridCoordinator g, double now) =>
            g.Robots.Values.Select(r => new RobotView
            {
                Id = r.Id, Label = r.Label, Company = r.Company, Pos = r.LastPos, Dir = r.LastDir, Age = now - r.LastT,
                Link = now - r.LastT <= LostAfter ? Link.Connected : Link.Disconnected,
                Status = now - r.LastT <= LostAfter ? r.LastStatus : "Disconnected: last known position, condition unknown"
            }).ToList();

        public static List<SegmentView> Segments(CityGridCoordinator g, double now) =>
            g.Segments.Values.Select(c =>
            {
                double age = now - c.LastT; var rec = c.Reports.Where(q => now - q.T < 30).ToList(); var recent = rec.Select(q => q.RobotId).Distinct().Count();
                bool conflicting = rec.Any(q => q.Blocked) && rec.Any(q => q.Clear);   // [V6 GK] robots disagree: say so, never pick one silently
                return new SegmentView
                {
                    Seg = c.Seg, Blocked = c.Blocked, Reporters = recent,
                    Freshness = age < Fresh ? "recent" : age < Outdated ? "outdated" : "unknown",
                    Confidence = conflicting ? "Conflicting reports from " + recent + " robot" + (recent == 1 ? "" : "s") : recent >= 2 ? "Confirmed by " + recent + " robots" : recent == 1 ? "Reported by one robot" : "No recent report"
                };
            }).ToList();
    }
}
