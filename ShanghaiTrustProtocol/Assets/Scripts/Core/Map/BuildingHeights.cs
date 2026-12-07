// Building heights for the 3D view. OSM gives a height for almost none of the 439 buildings in this extract (building:levels
// on 3, height on 1), so the rest are estimated [ASSUMPTION] from the footprint and the OSM building type, in the pattern of
// the West Nanjing Rd / Jing'an streetscape: small footprints = 2–3 storey lilong / shikumen houses, mid-size = 4–8 storey
// walk-up and mid-rise blocks, large footprints along the main roads = 10–30+ storey towers. A deterministic per-building
// variation (from the OSM id) keeps neighbouring blocks from looking identical. Storey height 3.2 m [ASSUMPTION].
using System;
using STP.Core.Map;

namespace STP.Core.Map
{
    public enum HeightSource { MappedLevels, Estimated }

    public static class BuildingHeights
    {
        public const double Storey = 3.2;

        public static double Area(Building b)
        {
            double a = 0; var f = b.Footprint;
            for (int i = 0, j = f.Count - 1; i < f.Count; j = i++) a += (double)f[j].X * f[i].Y - (double)f[i].X * f[j].Y;
            return Math.Abs(a) / 2;
        }

        /// <summary>Height in metres and whether it is mapped (building:levels) or estimated.</summary>
        public static double Height(Building b, out HeightSource src, out int storeys)
        {
            if (b.HeightM.HasValue) { src = HeightSource.MappedLevels; storeys = b.Levels ?? (int)Math.Round(b.HeightM.Value / Storey); return b.HeightM.Value; }
            if (b.Levels.HasValue && b.Levels.Value > 0) { src = HeightSource.MappedLevels; storeys = b.Levels.Value; return storeys * Storey + 1; }
            src = HeightSource.Estimated;
            double a = Area(b); double u = Jitter(b.Id);   // 0…1, stable per building
            string k = b.Kind ?? "yes";
            int lo, hi;
            if (k == "house" || k == "terrace") { lo = 2; hi = 3; }
            else if (a < 150) { lo = 2; hi = 3; }
            else if (a < 450) { lo = 3; hi = 5; }
            else if (a < 1200) { lo = k == "apartments" ? 6 : 4; hi = k == "apartments" ? 14 : 8; }
            else if (a < 3000) { lo = 8; hi = 20; }
            else { lo = 12; hi = 32; }
            if (k == "part") { lo = Math.Max(2, lo / 2); hi = Math.Max(lo, hi / 2); }   // building:part pieces are usually low podiums / annexes
            storeys = lo + (int)Math.Round(u * (hi - lo));
            return storeys * Storey + 1;   // + 1 m parapet / roof
        }

        static double Jitter(string id)
        {
            unchecked { uint h = 2166136261; foreach (char c in id ?? "") { h ^= c; h *= 16777619; } return (h % 1000) / 999.0; }
        }
    }
}
