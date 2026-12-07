// City map model (engine-neutral). Units: metres. Simulation axes: X = east, Y = north
// (the source JSON uses y = south; the loader flips it once). OSM ids are kept on every record.
using System;
using System.Collections.Generic;
using System.Numerics;

namespace STP.Core.Map
{
    /// <summary>Where a value comes from: mapped in OpenStreetMap, a documented simulation assumption, or derived from mapped geometry (e.g. building footprints).</summary>
    public enum Provenance { Mapped, Assumed, Derived }

    public sealed class MapNode
    {
        public long Id;                 // OSM node id
        public Vector2 P;               // metres, X east / Y north
        public double Lat, Lon;
        public bool InBounds;
        public bool Signal;             // highway=traffic_signals in OSM (Mapped)
        public bool Crossing;           // a mapped crossing node
        public readonly List<MapSegment> Segments = new List<MapSegment>();
    }

    public sealed class MapSegment
    {
        public string Id;               // "w<wayId>_<n>"
        public long OsmWay;
        public long A, B;               // end node ids
        public string Name, NameEn, Highway, Service, SidewalkKind;
        public double Length;           // metres (from the converter)
        public bool Oneway, Narrow;
        public bool CarFwd, CarBwd, Foot, Robot, BikeFwd, BikeBwd;
        public string Cycleway;         // OSM cycleway=* tag (summary; full detail in Tags)
        public List<BikeLane> BikeLanes = new List<BikeLane>();   // bicycle lanes inside this carriageway (BikeLanes.cs: Mapped or inferred)
        public List<Vector2> Points = new List<Vector2>();   // a → b
        public List<long> OsmNodes = new List<long>();
        public Dictionary<string, string> Tags = new Dictionary<string, string>();
        /// <summary>[UNITY CHANGE] A copy with its own lists (MapSquare: a street cut by the map edge keeps all its attributes).</summary>
        public MapSegment Copy()
        {
            var c = (MapSegment)MemberwiseClone();
            c.BikeLanes = new List<BikeLane>(); c.Points = new List<Vector2>(Points); c.OsmNodes = new List<long>(OsmNodes); c.Tags = new Dictionary<string, string>(Tags);
            return c;
        }

        // Physical dimensions (see SimConfig): carriageway width, sidewalk width each side, shared-space width.
        public bool Shared;             // no separate sidewalk: people / robots share the way (service, living_street, footway, path, pedestrian, steps)
        public double CarriagewayW, SidewalkW, SharedW;
        public double SharedOffset;     // shared ways: lateral shift (+ = left of a→b) that keeps the walkway band between the mapped buildings [Derived]
        public Provenance CarriagewaySource, SidewalkSource;
        // Building clearance [Derived]: distance from the centreline to the nearest mapped building footprint on each side
        // (+1 = left of a→b, −1 = right). Sidewalks are clipped at buildings: a side narrower than a person / robot is not used.
        public double ClearLeft = double.PositiveInfinity, ClearRight = double.PositiveInfinity;
        /// <summary>[UNITY CHANGE] Sideways shift of the carriageway from the mapped centreline (+ = left of a→b), so that where the
        /// buildings stand closer on one side the road moves towards the other and both sidewalks keep their width
        /// (BuildingClearance.Fit). The centreline always stays inside the carriageway (junction nodes are on it).</summary>
        public double CarOffset;
        public int FitLevel;
        public int NoWalkSide;          // [UNITY CHANGE] ±1: that kerb meets the buildings (no sidewalk, nobody walks there); 0 = both sides walkable            // which BuildingClearance.Fit rule applied (1 = everything fits … 7 = nothing fits)
        /// <summary>Distance from the centreline to the kerb on that side (+1 left, −1 right).</summary>
        public double Kerb(int side) => CarriagewayW / 2 + side * CarOffset;
        public double SideW(int side) => Shared ? SharedW : Math.Max(0, Math.Min(Kerb(side) + SidewalkW, (side > 0 ? ClearLeft : ClearRight) - 0.2) - Kerb(side));
        /// <summary>Distance from the centreline to the middle of the walkway on that side (0 for shared ways).</summary>
        public double SideOffset(int side) => Shared ? 0 : Kerb(side) + SideW(side) / 2;
        /// <summary>Distance from p to the carriageway's own centre line (the centreline shifted by CarOffset); beyond the ends of
        /// the segment it grows with the distance past the end. Less than CarriagewayW / 2 = on the carriageway.</summary>
        public float CarLateral(System.Numerics.Vector2 p)
        {
            float dist, t = Nav.Polyline.Project(Points, p, out dist); System.Numerics.Vector2 d; var c = Nav.Polyline.At(Points, t, out d);
            var v = p - c; float along = System.Numerics.Vector2.Dot(v, d), lat = System.Numerics.Vector2.Dot(v, Nav.Polyline.Left(d)) - (float)CarOffset;
            return (float)Math.Sqrt(along * along + lat * lat);
        }
        /// <summary>The carriageway's centre line (the mapped centreline shifted by CarOffset).</summary>
        public List<System.Numerics.Vector2> CarLine => Math.Abs(CarOffset) < 1e-6 ? Points : Nav.Polyline.Offset(Points, (float)CarOffset);
        public double SidewalkOffset => Math.Max(SideOffset(+1), SideOffset(-1));
        /// <summary>[ASSUMPTION] Where buildings leave less than minW of sidewalk on a street people may use, people walk in a minW-wide band
        /// along the building line, partly on the carriageway edge (narrow-lane behaviour). Robots never use such a side.</summary>
        public void PersonSide(int side, double minW, out double offset, out double width)
        {
            width = SideW(side); offset = SideOffset(side);
            if (Shared || width >= minW) return;
            double outer = Math.Max(minW, (side > 0 ? ClearLeft : ClearRight) - 0.2);
            width = minW; offset = outer - minW / 2;
        }
        /// <summary>Widest usable walkway (one sidewalk, or the whole shared way).</summary>
        public double WalkwayW => Shared ? SharedW : Math.Max(SideW(+1), SideW(-1));
        public bool IsRoad => CarFwd || CarBwd;
        /// <summary>The part of the carriageway left for cars once bike lanes (and track buffers) are taken out: [lo, hi] from the centreline (+ = left).</summary>
        public void CarBand(out float lo, out float hi)
        {
            float hw = (float)CarriagewayW / 2; lo = -hw + (float)CarOffset; hi = hw + (float)CarOffset;
            foreach (var bl in BikeLanes) { float inner = bl.Offset - bl.Side * (bl.Width / 2 + bl.Buffer); if (bl.Side > 0) hi = Math.Min(hi, inner); else lo = Math.Max(lo, inner); }
        }
        public long Other(long n) => n == A ? B : A;
    }

    public sealed class Building
    {
        public string Id; public string OsmType; public long OsmId;
        public string Name, NameEn, Kind;
        public int? Levels;
        public double? HeightM;   // OSM height tag (metres), when mapped
        public Vector2 Centroid;
        public List<Vector2> Footprint = new List<Vector2>();
        public bool Placeholder;   // [ASSUMPTION] rectangular block standing in for buildings OSM does not map (PlaceholderBuildings)
        Vector2 lo, hi; int bbN = -1;
        /// <summary>Point inside the footprint (bounding-box test first).</summary>
        public bool Contains(Vector2 p)
        {
            if (bbN != Footprint.Count) { lo = new Vector2(float.MaxValue); hi = new Vector2(float.MinValue); foreach (var q in Footprint) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); } bbN = Footprint.Count; }
            return p.X >= lo.X && p.Y >= lo.Y && p.X <= hi.X && p.Y <= hi.Y && Nav.Polyline.PointInPolygon(p, Footprint);
        }
    }

    /// <summary>A mapped land-use / leisure area (OSM landuse=* / leisure=*; the V6 "ctx" fill).</summary>
    public sealed class LandUse { public string Id, Kind, Name; public List<Vector2> Polygon = new List<Vector2>(); }

    public sealed class Business
    {
        public string Id; public string OsmType; public long OsmId;
        public string Category, Type, Name, NameEn, Cuisine;
        public Vector2 P;
        public bool DepotCandidate;     // food / grocery business that can dispatch robots (converter rule)
        public string AccessSegment;    // nearest robot-accessible segment (converter)
        public long AccessNode;
        public Vector2 AccessPoint;
        public string DisplayName => !string.IsNullOrEmpty(NameEn) ? NameEn : !string.IsNullOrEmpty(Name) ? Name : Type;
    }

    public sealed class TurnRestriction { public long Relation; public string Kind; public long FromWay, ViaNode, ToWay; }

    public sealed class MapMeta
    {
        public string Name, Attribution, AttributionUrl, Licence;
        public double OriginLat, OriginLon, MPerDegLat, MPerDegLon;
        public double MinLat, MinLon, MaxLat, MaxLon;
        public double WidthM, HeightM;                                                    // bounds_m from the converter
        public Dictionary<string, int> SourceCounts = new Dictionary<string, int>();      // metadata "counts" (street_segments, buildings, …)
        public Dictionary<string, int> SourceComponents = new Dictionary<string, int>();  // metadata "networks": car / foot / robot component counts
        public List<string> DataGaps = new List<string>();
        public Dictionary<string, string> Assumptions = new Dictionary<string, string>();
    }

    public sealed class CityMap
    {
        public MapMeta Meta = new MapMeta();
        public readonly Dictionary<long, MapNode> Nodes = new Dictionary<long, MapNode>();
        public readonly Dictionary<string, MapSegment> Segments = new Dictionary<string, MapSegment>();
        public readonly List<Building> Buildings = new List<Building>();
        public readonly List<LandUse> LandUse = new List<LandUse>();
        public List<Building> Placeholders = new List<Building>();   // generated blocks (never destinations, never in OSM counts)
        public bool PlaceholdersBuilt; public int PlaceholdersPruned;
        public readonly List<Business> Businesses = new List<Business>();
        public readonly List<TurnRestriction> TurnRestrictions = new List<TurnRestriction>();
        /// <summary>Directed car edges, foot edges and robot edges exactly as exported (segment ids).</summary>
        public readonly HashSet<string> FootEdges = new HashSet<string>(), RobotEdges = new HashSet<string>();
        public readonly List<string> WidthNotes = new List<string>();
        public readonly List<string> SidewalkNotes = new List<string>();   // [UNITY CHANGE] walkways narrower than two people (buildings too close)
        /// <summary>[UNITY CHANGE] Streetlights placed by rule (Nav.StreetLights), built once per map by Simulation.Create.</summary>
        public List<Nav.StreetLight> StreetLights;
        public List<Nav.SignalPole> SignalPoles;
        public List<Nav.Tree> Trees;   // [UNITY CHANGE] greenery by rule (Nav.Greenery), once per map
        public List<Nav.GrassPatch> Grass; public List<Nav.FlowerBed> Flowers;   // [UNITY CHANGE 2026-12-03] grass patches and flower beds (Nav.Greenery.Ground)
        public readonly List<string> LightNotes = new List<string>();   // zebras that could get no light (why)   // roads that could not be widened to two cars (buildings too close)
        /// <summary>[UNITY CHANGE] The playable square (MapSquare): the same for Free Roam and the Protocol Grid. Null = not cropped.</summary>
        public MapSquare.Box Square;
        public Straighten.Report Straightened;   // [UNITY CHANGE 2026-12-03] what Straighten.Apply changed (null = not applied)
        public BikeNetwork Bikes = new BikeNetwork();   // bicycle lanes + junction links (built with the walk networks)
        public readonly List<KeyValuePair<string, bool>> CarEdges = new List<KeyValuePair<string, bool>>();   // (segment, forward a→b)

        public void Link()
        {
            foreach (var n in Nodes.Values) n.Segments.Clear();
            foreach (var s in Segments.Values) { Nodes[s.A].Segments.Add(s); if (s.B != s.A) Nodes[s.B].Segments.Add(s); }
        }
    }
}
