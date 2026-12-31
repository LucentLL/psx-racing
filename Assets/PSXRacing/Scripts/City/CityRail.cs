using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// CITY RAIL (2026-12-04; owner: "You could even add railroad tracks ... this is all information
    /// that's easily and readily available for inspection and referencing and comparison"). Charlotte's
    /// mapped railways drawn into the city tiles: track only, no trains, no railroad names.
    ///
    /// WHERE: Resources/charlotte_rail.txt (tools/city/railways.mjs: the OSM railway layer fetched with the
    /// 2026-09-12 road snapshot, each way curved along its length there - Gaussian, ends pinned - so no
    /// line kinks). Nothing is invented: a track lies only on a mapped way.
    ///
    /// WHAT (a way of railway=rail in use; light_rail with <see cref="LightOn"/>):
    ///   * stations every <see cref="StepM"/> along the way; the PROFILE (top of rail) is the shared
    ///     ground smoothed along the line twice (sigma 20 m then 8 m, never more than <see cref="SinkM"/>
    ///     under the ground: a fill over a dip, never a 1 m bump), plus the bed's rise, the tie and the rail;
    ///   * a ballast bed (top <see cref="BedHalf"/> each side of the centre, 1 : 1.5 shoulders down to
    ///     the ground beside), ties every <see cref="TieM"/> (0.495 m, 19.5 in) as flat tops, and two rails
    ///     at standard gauge (1.435 m between the heads' inner faces), each a top and two sides;
    ///     all on the bridges' structure atlas ((12-04 follow-up: the ballast is the flat roofs' grey gravel, Slot.RoofFlat, in world metres) dark plank = ties,
    ///     galvanized = the rail head, rust = the rail's web): ONE submesh, render-only (no collider:
    ///     nothing of it stands in a lane; the ground under it is the ground's collider);
    ///   * WHERE A ROAD IS MET (a grounded road's pavement on the station): at grade when the map has a
    ///     level crossing there or no bridge / tunnel tag, and the road's height and the line's own
    ///     ground agree within <see cref="FaultM"/>: the rails run flush across the pavement at the
    ///     drawn road surface (+<see cref="FlushM"/>, render-only: no step a wheel can meet) and the
    ///     profile eases to the road over <see cref="EaseM"/> each side; otherwise (heights disagree, a
    ///     rail bridge or tunnel way) the dress ends <see cref="FaultEndM"/> short of the pavement each
    ///     side and the place is listed (a height fault for the road geometry round);
    ///   * a road on a deck over the line: the track passes under on the ground; a deck lower than
    ///     <see cref="DeckClearM"/> over it is listed and the dress gaps;
    ///   * the trees standing on a bed are taken out AFTER planting (<see cref="DropTrees"/>, no other tree moves), then the bed joins the mask for the understory (<see cref="MarkOccupancy"/>); at a junction mouth the panels give way to the road's crosswalk and bar, and no stop line or RXR is painted within 6 m of them (<see cref="InMouth"/>); a road up to <see cref="FaultUpM"/> over the line's ground is crossed at grade, the track easing up to it at 2 % at most.
    /// Each tile draws the pieces whose middle stands in it, from the same solve (map data and the
    /// shared ground only), so neighbouring tiles meet.
    /// PSX_CITY_RAIL=1 draws it; OFF by default (the coordinator decides at the merge). A city bake.
    /// </summary>
    public static partial class CityRail
    {
        /// <summary>OFF by default. PSX_CITY_RAIL=1: the track (heavy rail, and light rail unless PSX_CITY_RAIL_LIGHT=0).</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_CITY_RAIL") != "0";
        /// <summary>The light rail drawn too (step 3).</summary>
        public static bool LightOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAIL_LIGHT") != "0";
        /// <summary>(RAIL-1215, the owner 12-15: "railroad tracks floating in the air all over town") THE TRACK ALWAYS STANDS ON
        /// SOMETHING DRAWN. ON by default; PSX_CITY_RAILFIX=0 = the track exactly as PC125 drew it. A city bake (the env is in
        /// the bake signature by its PSX_CITY_ prefix, as PSX_CITY_RAIL is).</summary>
        public static bool FixOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAILFIX") != "0";

        /// <summary>(RAIL-1215 round 3, the owner 12-15: "This is not how railroad tracks are built. They don't dramatically move up and
        /// down to meet a surface.") THE TRACK KEEPS ITS GRADE AND THE GROUND COMES TO IT. Tools only: PSX_RAIL_ROUND2=1 draws round 2's
        /// track (lifted onto the drawn ground, gravel slopes) for a round 2 | NEW picture. Not a player switch, not a LAB row.</summary>
        public static bool Round2Look { get => !GradeOn; set => GradeOn = !value; }
        /// <summary>(RAIL-1215 round 4) THE SWITCH of round 3's level line and earthwork: PSX_CITY_RAILGRADE (LAB row railgrade), in the bake
        /// signature by its PSX_CITY_ prefix. OFF = round 2's look exactly (the track lifted onto the drawn ground). Unset = the
        /// default below. PSX_CITY_RAILFIX=0 stays exactly PC125 whatever this says.</summary>
        public const bool GradeDefault = true;   // (RAIL-1217) ON: the network solve (CityRail.Net.cs)
        public static bool GradeOn = GradeEnv();
        static bool GradeEnv()
        {
            string v = System.Environment.GetEnvironmentVariable("PSX_CITY_RAILGRADE");
            return string.IsNullOrEmpty(v) ? GradeDefault : v != "0";
        }
        public static bool Round3 => FixOn && GradeOn;
        /// <summary>Tools (the hole detector's experiment): the face at a cut's end, the earth itself.</summary>
        public static bool EndFaceOn = true, EarthOn = true;
        /// <summary>Round 3's profile: the two smoothing lengths of the line's ground; the steepest grade and the greatest change of grade
        /// between two 3 m stations a crossing's vertical curve is laid out to (heavy rail 2 %, 0.2 % a station = a 1,500 m vertical
        /// curve; light rail 4 %, 0.5 % = 600 m); a light rail's top of rail over its street in a median.</summary>
        public const float Smooth1M = 30f, Smooth2M = 15f, GradeHeavy = 0.02f, GradeLight = 0.04f, CurveHeavy = 0.002f, CurveLight = 0.005f, MedianRailM = 0.05f;
        /// <summary>Round 3's earthwork: the formation's half width (the ballast shoulder's foot and a 0.3 m bench), earth slopes 1 : EarthRun,
        /// the deepest cut the ground is opened for.</summary>
        public const float FormHalf = BedHalf + BedRise * SlopeRun + 0.3f, EarthRun = 1.5f, CutMaxM = 4f, CutDeepM = 12f;
        /// <summary>The share of the grade's limit the line's own profile may use (a crossing's curve adds to it); how many stations past a
        /// way's end its ground is read along the ways that continue it; how far a road may stand over or under the line's ground and
        /// still be crossed at grade (the track comes to it over a longer curve).</summary>
        public const float BaseGradeShare = 0.5f, FaultR3M = 1.5f;
        public const int BaseReachN = 100;
        public struct Band { public Vector2 a, b, c, d; public float y; public bool yard; }   // yard: no road of the map near: a slab inside it is a yard's or a lot's
        /// <summary>The tile hook's (round 3): cut the tile's ground, walks, medians, kerbs and banks out of these plan quads wherever they
        /// stand over the quad's level; lay one quad of earth (world corners) into the tile's ground.</summary>
        public static System.Action<List<Band>> CutGround;
        public static System.Action<Vector3, Vector3, Vector3, Vector3> EarthQuad;
        /// <summary>The tile hook's (round 4): is p inside the roads' plan (the map's roads, their width and 0.3 m: the same answer in every
        /// tile); a plan polygon's parts outside it. Inside the roads' plan the track is rails alone: no bed, no tie, no earth, no cut.</summary>
        /// <summary>The tile hook's (RAIL-1217): the highest drawn GROUND under the ceiling (no driving surface: a bridge's deck over a cut is not it).</summary>
        public static System.Func<Vector2, float, float> GroundTopY;
        /// <summary>The tile hook's (RAIL-1217): one quad of a rail bridge's floor into the tile's ground (its collider), over whatever road.</summary>
        public static System.Action<Vector3, Vector3, Vector3, Vector3> DeckFloor;
        /// <summary>(GROUND 12-30; Ken Hoffman Drive and McCullough Drive at North Tryon) A TRACK IN A STREET CROSSING lies in concrete panels from curb to curb, both tracks, as in the photo; the crossing is the surveyed
        /// pavement, not the map's street width. PSX_CITY_RAILCROSS=1 (off: panels only where the map's street lies outside every junction mouth).</summary>
        public static readonly bool CrossOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAILCROSS") == "1";
        public static System.Func<Vector2, bool> InRoadK;
        public static System.Func<List<Vector3>, List<List<Vector3>>> OutOfRoad;
        static bool InK(Vector2 p) => InRoadK != null && InRoadK(p);

        /// <summary>Tools (RAIL-1215, the "air" census): while not null, every drawn part's underside is listed here as the
        /// tile is built. part: <see cref="PToe"/> a shoulder's toe, <see cref="PEdge"/> the bed top's edge, <see cref="PRail"/>
        /// a bare rail's underside (no bed under it), <see cref="PPanel"/> a crossing panel's outer edge, <see cref="PHead"/> a
        /// flush rail head, <see cref="PKerb"/> a median kerb's foot, <see cref="PEnd"/> the bed's open end (its top there).</summary>
        public struct AirSample { public byte part; public sbyte side; public Vector2 p; public float y; public Way w; public int i; }
        public static List<AirSample> AirProbe;
        public const byte PToe = 0, PEdge = 1, PRail = 2, PPanel = 3, PHead = 4, PKerb = 5, PEnd = 6, PSeat = 7;   // PSeat: the bed's top at the centre and just outside each rail
        static void Air(byte part, int side, Vector2 p, float y, Way w, int i)
        {
            if (AirProbe != null) AirProbe.Add(new AirSample { part = part, side = (sbyte)side, p = p, y = y, w = w, i = i });
        }
        /// <summary>Tools: forget every solve (after a switch changed).</summary>
        public static void Unsolve() { Load(); Crossings.Clear(); NetRestore(); }

        /// <summary>Submesh 0 the ballast (CityWorld.RailBallastMat: the structure atlas tinted to ballast grey), 1 the structure atlas, 2 the crossings' signs (CityWorld.RailSignMat).</summary>
        public static readonly CityMeshes.Slot[] Slots = { CityMeshes.Slot.RoofFlat, CityMeshes.Slot.Structure, CityMeshes.Slot.Structure };

        public const byte KRail = 0, KLight = 1, KTram = 2, KDisused = 3, KAbandoned = 4, KOther = 5;
        public const float StepM = 3f;
        public const float Gauge = 1.435f, HeadW = 0.072f, RailH = 0.17f, TieH = 0.03f;
        public const float TieL = 2.59f, TieW = 0.23f, TieM = 0.495f;
        public const float BedHalf = 1.65f, BedRise = 0.35f, SlopeRun = 1.5f, SinkM = 0.15f;
        /// <summary>Top of rail over the bed's centre-line top.</summary>
        public const float TorOverBed = TieH + RailH;
        /// <summary>Crossings: the rails' tops over the drawn road; the ease each side; no dress within
        /// <see cref="ClearM"/> of a road's pavement except across a crossing; a fault's dress ends this
        /// far short; heights must agree within <see cref="FaultM"/>; a deck lower than this over the line is listed.</summary>
        public const float FlushM = 0.012f, EaseM = 30f, ClearM = 1.5f, FaultEndM = 10f, FaultM = 0.3f, DeckClearM = 5.0f;
        /// <summary>(12-04 follow-up, the coordinator's ruling) a road standing up to FaultUpM over the line's ground is drawn
        /// at grade: the TRACK rises to the road over its ease (the road does not move), never steeper than MaxGrade.</summary>
        public const float FaultUpM = 0.7f, MaxGrade = 0.02f;
        /// <summary>Two crossings this close along the line are one (the median between them crossed too); the
        /// dress may stand within <see cref="ClearM"/> + <see cref="BedHalf"/> of a pavement this far from a crossing.</summary>
        public const float MedianJoinM = 30f, ApproachM = 15f;
        /// <summary>A rail bridge: the girders' depth under the bed, the least clearance over a road (14 ft), the
        /// approach's steepest ease onto a bridge (2 %), the deck's half width.</summary>
        public const float GirderD = 1.5f, MinClearM = 4.3f, BridgeGrade = 0.02f, DeckHalf = 2.2f, PierM = 24f;
        /// <summary>Light rail in a median: a road's pavement this far either side; the kerb's height and width.</summary>
        public const float MedianReachM = 14f, KerbH = 0.18f, KerbW = 0.3f;
        /// <summary>The verge: the drawn ground stands up to VergeRise over the road at its edge, easing to the lattice by VergeM out.</summary>
        public const float VergeM = 12f, VergeRise = 0.25f;

        // ---- the data ----------------------------------------------------------------------------------
        public class Way
        {
            public long id;
            public byte kind;
            public string service;
            public bool bridge, tunnel;
            public int layer;
            public Vector2[] pts;
            public float[] s;
            public float length;
            public Vector2 min, max;
            // solved
            public bool solved;
            public int n;               // stations 0..n
            public Vector2[] p, nrm;
            public float[] g;           // shared ground under the centre
            public float[] gl, gr;      // ground beside the bed (left, right)
            public float[] tor;         // top of rail
            public float[] roadY;       // the road's centre-line height where on pavement (NaN elsewhere)
            public byte[] st;           // station state
            public readonly List<Crossing> xings = new List<Crossing>();
            public bool isBridge, bridgeFault;
            public bool[] median;       // light rail: a road on both sides (the kerbed median bed)
            public bool[] mouth;        // a crossing station inside a junction's crosswalk / stop-bar band: no panels
            public sbyte open0, openN;  // (RAIL-1215) the way's end stands alone (1) or another drawn way runs on from it (2); 0 not asked yet
            public float[] past;        // tools: how far past the nearest grounded pavement each station stands
            // (RAIL-1217, CityRail.Net.cs)
            public Vector2[] raw;       // the line as the map has it (a streetcar's is laid anew in its lane)
            public bool mapTunnel, extra;   // extra: a removed way or a closed gap that links drawn track
            public int[] laneE; public float[] laneS;   // a streetcar: the road its lane belongs to, every 2 m or so
            public bool[] thru;         // a narrow island inside a crossing: the crossing's panels run on through it
            public bool[] wallL, wallR; // (MEDIANS-1222, CityRail.Walls.cs) per piece: a retaining wall on that side; null: not asked yet
            public int nb;              // its first station's number in the network's solve
            public bool Drawn => kind == KRail || ((kind == KLight || kind == KTram) && LightOn) || extra;
        }
        public const byte StDress = 0, StCross = 1, StNone = 2, StEmbed = 3;

        public struct Node { public long id; public bool level; public Vector2 p; }
        public struct Platform { public long id; public string kind; public Vector2 p; }

        /// <summary>A place where a drawn line meets a grounded road's pavement, or passes under a deck.</summary>
        public class Crossing
        {
            public Way way;
            public int i0, i1;          // stations on the pavement
            public Vector2 at;
            public int edge;
            public string road;
            public int cls;
            public bool mapped;         // a level_crossing node within 15 m
            public bool mouth;          // panels cut at a junction mouth
            public int stopsDropped, rxrDropped;   // (tools) approaches whose stop line / RXR fell in a junction mouth
            public string kind;         // AT-GRADE, RAIL-BRIDGE, RAIL-TUNNEL, HEIGHT-FAULT, ROAD-OVER, LOW-DECK
            public float roadY, lineY;
            public string why;
        }

        static Way[] ways;
        static Node[] nodes;
        static Platform[] platforms;
        public static Way[] Ways { get { Load(); return ways; } }
        public static Node[] Nodes { get { Load(); return nodes; } }
        public static Platform[] Platforms { get { Load(); return platforms; } }
        public static readonly List<Crossing> Crossings = new List<Crossing>();

        static byte KindOf(string r)
        {
            switch (r)
            {
                case "rail": return KRail;
                case "light_rail": return KLight;
                case "tram": return KTram;
                case "disused": return KDisused;
                case "abandoned": return KAbandoned;
                default: return KOther;
            }
        }

        static void Load()
        {
            if (ways != null) return;
            var list = new List<Way>();
            var nl = new List<Node>();
            var pl = new List<Platform>();
            var ta = Resources.Load<TextAsset>("charlotte_rail");
            if (ta != null)
            {
                var inv = CultureInfo.InvariantCulture;
                foreach (var raw in ta.text.Split('\n'))
                {
                    var line = raw.Trim();
                    if (line.Length < 3 || line[0] == '#') continue;
                    var c = line.Split(' ');
                    if (c[0] == "L" && c.Length >= 4)
                    {
                        var xz = c[3].Split(',');
                        nl.Add(new Node { id = long.Parse(c[1], inv), level = c[2] == "level_crossing", p = new Vector2(float.Parse(xz[0], inv), float.Parse(xz[1], inv)) });
                        continue;
                    }
                    if (c[0] == "P" && c.Length >= 4)
                    {
                        var xz = c[3].Split(',');
                        pl.Add(new Platform { id = long.Parse(c[1], inv), kind = c[2], p = new Vector2(float.Parse(xz[0], inv), float.Parse(xz[1], inv)) });
                        continue;
                    }
                    if (c[0] != "R" || c.Length < 10) continue;
                    var w = new Way
                    {
                        id = long.Parse(c[1], inv), kind = KindOf(c[2]), service = c[3],
                        bridge = c[4] == "1", tunnel = c[5] == "1", mapTunnel = c[5] == "1", layer = int.Parse(c[6], inv),
                    };
                    var pts = new List<Vector2>();
                    for (int i = 8; i < c.Length; i++)
                    {
                        var xz = c[i].Split(',');
                        if (xz.Length != 2) continue;
                        var q = new Vector2(float.Parse(xz[0], inv), float.Parse(xz[1], inv));
                        if (pts.Count > 0 && (pts[pts.Count - 1] - q).sqrMagnitude < 0.0004f) continue;
                        pts.Add(q);
                    }
                    if (pts.Count < 2) continue;
                    w.pts = w.raw = pts.ToArray();
                    w.s = new float[w.pts.Length];
                    w.min = w.max = w.pts[0];
                    for (int i = 1; i < w.pts.Length; i++)
                    {
                        w.s[i] = w.s[i - 1] + Vector2.Distance(w.pts[i - 1], w.pts[i]);
                        w.min = Vector2.Min(w.min, w.pts[i]); w.max = Vector2.Max(w.max, w.pts[i]);
                    }
                    w.length = w.s[w.s.Length - 1];
                    if (w.length < 1f) continue;
                    list.Add(w);
                }
            }
            ways = list.ToArray();
            nodes = nl.ToArray();
            platforms = pl.ToArray();
        }

        /// <summary>The map's own lines, drawn and not in a tunnel (CityHouses.Keep.cs: the ground beside them is kept).</summary>
        public static IEnumerable<Vector2[]> KeepLines() { Load(); foreach (var w in ways) if (w.Drawn && !w.mapTunnel && w.raw != null) yield return w.raw; }

        /// <summary>(JUNCTION-1217, the owner's slides 20 - 26: houses standing on the line) Does a track of the map (heavy or light rail, not
        /// a streetcar, not a tunnel) run within r of p? The houses the game invents ask it and stand elsewhere (CityHouses.OnRealSite).
        /// The map's own lines, read once into 64 m cells: no road, no ground, no solve. PSX_CITY_RAILHOUSES=0: as PC129.</summary>
        public static bool NearLine(Vector2 p, float r)
        {
            if (!On || !HousesClearOn) return false;
            Load();
            if (lineOf != ways)
            {
                lineCells.Clear(); lineOf = ways;
                for (int wi = 0; wi < ways.Length; wi++)
                {
                    var w = ways[wi];
                    if (!w.Drawn || w.mapTunnel || w.kind == KTram || w.raw == null) continue;
                    for (int i = 0; i + 1 < w.raw.Length; i++)
                    {
                        Vector2 lo = Vector2.Min(w.raw[i], w.raw[i + 1]), hi = Vector2.Max(w.raw[i], w.raw[i + 1]);
                        for (int z = Mathf.FloorToInt(lo.y / 64f); z <= Mathf.FloorToInt(hi.y / 64f); z++)
                            for (int x = Mathf.FloorToInt(lo.x / 64f); x <= Mathf.FloorToInt(hi.x / 64f); x++)
                            {
                                long k = ((long)x << 32) ^ (uint)z;
                                if (!lineCells.TryGetValue(k, out var l)) lineCells[k] = l = new List<(int, int)>(4);
                                l.Add((wi, i));
                            }
                    }
                }
            }
            for (int z = Mathf.FloorToInt((p.y - r) / 64f); z <= Mathf.FloorToInt((p.y + r) / 64f); z++)
                for (int x = Mathf.FloorToInt((p.x - r) / 64f); x <= Mathf.FloorToInt((p.x + r) / 64f); x++)
                {
                    if (!lineCells.TryGetValue(((long)x << 32) ^ (uint)z, out var l)) continue;
                    foreach (var (wi, i) in l)
                    {
                        Vector2 a = ways[wi].raw[i], d = ways[wi].raw[i + 1] - a; float L2 = d.sqrMagnitude;
                        if ((a + d * (L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f) - p).sqrMagnitude < r * r) return true;
                    }
                }
            return false;
        }
        public static readonly bool HousesClearOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAILHOUSES") != "0";
        static Way[] lineOf; static readonly Dictionary<long, List<(int, int)>> lineCells = new Dictionary<long, List<(int, int)>>();

        public static void Reset() { ways = null; baseWays = 0; netSolved = false; nodes = null; platforms = null; Crossings.Clear(); allGrid = null; }

        static Vector2 PointAt(Way w, float s, out Vector2 dir)
        {
            int i = 0;
            while (i + 2 < w.s.Length && w.s[i + 1] < s) i++;
            float L = w.s[i + 1] - w.s[i];
            dir = L > 1e-6f ? (w.pts[i + 1] - w.pts[i]) / L : Vector2.right;
            return Vector2.LerpUnclamped(w.pts[i], w.pts[i + 1], L > 1e-6f ? Mathf.Clamp01((s - w.s[i]) / L) : 0f);
        }

        // ---- roads near a point --------------------------------------------------------------------------
        static readonly HashSet<int> segs = new HashSet<int>();

        /// <summary>The grounded road whose pavement p stands farthest inside (past &lt; 0), or the nearest:
        /// its index, how far past its pavement edge, its surface height there; and the lowest deck
        /// (bridge / elevated) whose pavement covers p within 1 m (deckY: its surface; NaN none).</summary>
        static void Roads(CityMap map, Vector2 p, out int edge, out float past, out float roadY, out float deckY, out int deckEdge) => Roads(map, p, out edge, out past, out roadY, out deckY, out deckEdge, out _);
        static void Roads(CityMap map, Vector2 p, out int edge, out float past, out float roadY, out float deckY, out int deckEdge, out float edgeS)
        {
            edge = -1; past = float.MaxValue; roadY = float.NaN; deckY = float.NaN; deckEdge = -1; edgeS = 0f;
            const float R = 30f;
            segs.Clear();
            map.EdgeSegsInRect(p - Vector2.one * R, p + Vector2.one * R, segs);
            foreach (int packed in segs)
            {
                int ei = packed >> 12, si = packed & 0xFFF;
                var e = map.edges[ei];
                if (si + 1 >= e.pts.Length || e.tunnel) continue;
                Vector2 a = e.pts[si], d = e.pts[si + 1] - a;
                float L2 = d.sqrMagnitude;
                float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
                float s = e.s[si] + (e.s[si + 1] - e.s[si]) * t;
                float half = e.PaveHalf;
                if (GateClearOn)
                {
                    // (MEDIANS-1222) the pavement as it is drawn: the line model lays lanes to one side of the mapped line, and a crossing's
                    // panels lay beside the road by that much (North Tryon Street, the owner's slide 21)
                    LineModel.Extents(e, s, out float xM, out float xP); var q = p - (a + d * t); half = d.x * q.y - d.y * q.x >= 0f ? xP : xM;
                }
                float ps = Vector2.Distance(p, a + d * t) - half;
                bool deck = e.bridge || e.ElevatedAt(s);
                if (deck)
                {
                    if (ps < 1f) { float y = e.YAt(s); if (float.IsNaN(deckY) || y < deckY) { deckY = y; deckEdge = ei; } }
                    continue;
                }
                if (ps < past) { past = ps; edge = ei; roadY = e.YAt(s); edgeS = s; }
            }
        }

        static float[] Gauss(float[] a, float sigmaM)
        {
            int n = a.Length;
            var o = new float[n];
            float sig = sigmaM / StepM;
            int R = Mathf.CeilToInt(sig * 2.5f);
            var w = new float[2 * R + 1];
            for (int k = -R; k <= R; k++) w[k + R] = Mathf.Exp(-0.5f * (k / sig) * (k / sig));
            for (int i = 0; i < n; i++)
            {
                float sx = 0f, sw = 0f;
                for (int k = -R; k <= R; k++)
                {
                    int j = Mathf.Clamp(i + k, 0, n - 1);   // the ends hold their own height
                    sx += a[j] * w[k + R]; sw += w[k + R];
                }
                o[i] = sx / sw;
            }
            return o;
        }

        // ---- the solve (the map and the shared ground only: the same in every tile) ---------------------
        static CityMap gcMap;
        /// <summary>(MEDIANS-1222) How far past the nearest grounded road's drawn pavement a point stands (inside: under 0).</summary>
        static float DrawnPast(Vector2 q) { Roads(gcMap, q, out _, out float past, out _, out _, out _); return past; }
        public static void Solve(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Way w)
        {
            gcMap = map;
            if (Round3) { NetSolve(map, trims, bld); return; }   // (RAIL-1217) every way at once
            if (w.solved) { if (map != null) { rMap = map; rTrims = trims; rBld = bld; } return; }
            SolveCore(map, trims, bld, w);
        }
        static void SolveCore(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Way w)
        {
            if (map != null) { rMap = map; rTrims = trims; rBld = bld; }
            if (w.solved) return;
            w.solved = true;
            w.xings.Clear();
            int n = Mathf.Max(1, Mathf.CeilToInt(w.length / StepM));
            w.n = n;
            w.p = new Vector2[n + 1]; w.nrm = new Vector2[n + 1];
            w.g = new float[n + 1]; w.gl = new float[n + 1]; w.gr = new float[n + 1];
            w.tor = new float[n + 1]; w.roadY = new float[n + 1]; w.st = new byte[n + 1]; w.mouth = new bool[n + 1];
            var dirs = new Vector2[n + 1];
            for (int i = 0; i <= n; i++) { w.p[i] = PointAt(w, w.length * i / n, out dirs[i]); }
            for (int i = 0; i <= n; i++)
            {
                Vector2 d = i == 0 ? w.p[1] - w.p[0] : i == n ? w.p[n] - w.p[n - 1] : w.p[i + 1] - w.p[i - 1];
                d = d.sqrMagnitude > 1e-8f ? d.normalized : dirs[i];
                w.nrm[i] = new Vector2(-d.y, d.x);
            }
            if (!w.Drawn || w.tunnel)
            {
                for (int i = 0; i <= n; i++) { w.st[i] = StNone; w.roadY[i] = float.NaN; }
                return;
            }
            // the ground and the roads at each station
            var past = new float[n + 1];
            w.past = past;
            var edge = new int[n + 1];
            var deckY = new float[n + 1];
            var deckE = new int[n + 1];
            var edgeS = new float[n + 1];
            var gLat = new float[n + 1];
            for (int i = 0; i <= n; i++)
            {
                var p = w.p[i];
                w.g[i] = gLat[i] = CityMeshes.SharedGroundAt(map, trims, bld, p.x, p.y);
                float side = BedHalf + 1.2f;
                var a = p + w.nrm[i] * side; var b = p - w.nrm[i] * side;
                w.gl[i] = CityMeshes.SharedGroundAt(map, trims, bld, a.x, a.y);
                w.gr[i] = CityMeshes.SharedGroundAt(map, trims, bld, b.x, b.y);
                Roads(map, p, out edge[i], out past[i], out w.roadY[i], out deckY[i], out deckE[i], out edgeS[i]);
                // THE VERGE: near a road the drawn ground is the verge (kerb high at the pavement, easing out to the
                // lattice), not the lattice: the line's ground there is at least that, or the bed lies under it
                if (past[i] >= 0f && past[i] < VergeM && !float.IsNaN(w.roadY[i]))
                {
                    float v = w.roadY[i] + VergeRise * (1f - past[i] / VergeM);
                    w.g[i] = Mathf.Max(w.g[i], v); w.gl[i] = Mathf.Max(w.gl[i], v); w.gr[i] = Mathf.Max(w.gr[i], v);
                }
                if (past[i] >= 0f) w.roadY[i] = float.NaN;
            }
            if (w.bridge) { SolveBridge(map, trims, bld, w, past, edge); return; }
            if (w.kind == KTram)
            {
                // THE STREETCAR in mixed traffic: on a road's pavement the rails lie flush in the lane (heads and
                // flangeways, nothing else); off it, the ordinary bed on the smoothed ground
                var gs = Gauss(gLat, 8f);
                for (int i = 0; i <= n; i++)
                {
                    bool onRoad = past[i] < 0.3f && !float.IsNaN(w.roadY[i]);
                    w.st[i] = onRoad ? StEmbed : StDress;
                    w.tor[i] = onRoad ? w.roadY[i] + FlushM : Mathf.Max(gs[i], gLat[i] - SinkM) + BedRise + TorOverBed;
                }
                return;
            }
            // the line's own ground: the pavement's stations interpolated from those past the road (the road's
            // height does not bend the line), then smoothed twice, never more than SinkM under the ground
            var gl0 = (float[])gLat.Clone();
            {
                int i = 0;
                while (i <= n)
                {
                    if (past[i] >= ClearM) { i++; continue; }
                    int j = i; while (j + 1 <= n && past[j + 1] < ClearM) j++;
                    int a = i - 1, b = j + 1;
                    for (int k = i; k <= j; k++)
                    {
                        float ya = a >= 0 ? gLat[a] : (b <= n ? gLat[b] : gLat[k]);
                        float yb = b <= n ? gLat[b] : ya;
                        float t = (b - a) > 0 ? (k - a) / (float)(b - a) : 0f;
                        gl0[k] = Mathf.Lerp(ya, yb, t);
                    }
                    i = j + 1;
                }
            }
            var sm = Gauss(gl0, 20f);
            for (int i = 0; i <= n; i++) sm[i] = Mathf.Max(sm[i], gl0[i] - SinkM);
            sm = Gauss(sm, 8f);
            for (int i = 0; i <= n; i++) sm[i] = Mathf.Max(sm[i], gl0[i] - SinkM);
            for (int i = 0; i <= n; i++) w.tor[i] = sm[i] + BedRise + TorOverBed;

            // the road crossings
            for (int i = 0; i <= n; i++) w.st[i] = StDress;
            var pin = new List<(int i0, int i1, float y)>();
            {
                int i = 0;
                while (i <= n)
                {
                    if (past[i] >= 0f) { i++; continue; }
                    int j = i; while (j + 1 <= n && past[j + 1] < 0f) j++;
                    var c = new Crossing { way = w, i0 = i, i1 = j, at = w.p[(i + j) / 2], edge = edge[(i + j) / 2] };
                    var e = c.edge >= 0 ? map.edges[c.edge] : null;
                    c.road = e != null ? (string.IsNullOrEmpty(e.name) ? (e.link ? "(ramp)" : "(unnamed)") : e.name) : "?";
                    c.cls = e != null ? e.cls : -1;
                    float ry = float.NegativeInfinity;
                    for (int k = i; k <= j; k++) if (!float.IsNaN(w.roadY[k])) ry = Mathf.Max(ry, w.roadY[k]);
                    c.roadY = ry;
                    c.lineY = sm[(i + j) / 2];
                    foreach (var nd in Nodes) if (nd.level && (nd.p - c.at).sqrMagnitude < 15f * 15f) { c.mapped = true; break; }
                    if (w.bridge || w.layer > 0) { c.kind = "RAIL-BRIDGE"; c.why = "the way is a bridge over the road (not drawn this round)"; }
                    else if (ry - c.lineY > FaultUpM || ry - c.lineY < -FaultM) { c.kind = "HEIGHT-FAULT"; c.why = string.Format(CultureInfo.InvariantCulture, "road {0:0.00} m vs the line's ground {1:0.00} m ({2:+0.00;-0.00} m)", ry, c.lineY, ry - c.lineY); }
                    else c.kind = "AT-GRADE";
                    Crossings.Add(c);
                    w.xings.Add(c);
                    if (c.kind == "AT-GRADE")
                    {
                        // the pavement and the kerb band: rails only, flush; the profile pinned to the road
                        int a = i, b = j;
                        while (a - 1 >= 0 && past[a - 1] < ClearM) a--;
                        while (b + 1 <= n && past[b + 1] < ClearM) b++;
                        for (int k = a; k <= b; k++)
                        {
                            w.st[k] = StCross;
                            // A JUNCTION MOUTH: inside a junction's crosswalk and stop-bar band the panels give way to the road's paint
                            if (edge[k] >= 0 && InMouth(map, trims, edge[k], edgeS[k], 0f)) { w.mouth[k] = true; c.mouth = true; }
                        }
                        pin.Add((a, b, ry + FlushM));
                    }
                    else
                    {
                        int a = i, b = j;
                        float back = ClearM + FaultEndM;
                        while (a - 1 >= 0 && past[a - 1] < back) a--;
                        while (b + 1 <= n && past[b + 1] < back) b++;
                        a = Mathf.Max(0, a - Mathf.CeilToInt(FaultEndM / StepM));
                        b = Mathf.Min(n, b + Mathf.CeilToInt(FaultEndM / StepM));
                        for (int k = a; k <= b; k++) w.st[k] = StNone;
                    }
                    i = j + 1;
                }
            }
            // a deck over the line: passes under when high enough, else listed and gapped
            {
                int i = 0;
                while (i <= n)
                {
                    if (float.IsNaN(deckY[i])) { i++; continue; }
                    int j = i; while (j + 1 <= n && !float.IsNaN(deckY[j + 1])) j++;
                    int mid = (i + j) / 2;
                    float clear = deckY[mid] - w.tor[mid];
                    var e = deckE[mid] >= 0 ? map.edges[deckE[mid]] : null;
                    var c = new Crossing { way = w, i0 = i, i1 = j, at = w.p[mid], edge = deckE[mid], roadY = deckY[mid], lineY = w.tor[mid],
                        road = e != null ? (string.IsNullOrEmpty(e.name) ? (e.link ? "(ramp)" : "(unnamed)") : e.name) : "?", cls = e != null ? e.cls : -1 };
                    if (clear >= DeckClearM) c.kind = "ROAD-OVER";
                    else
                    {
                        c.kind = "LOW-DECK";
                        c.why = string.Format(CultureInfo.InvariantCulture, "deck {0:0.0} m over the top of rail (wants {1:0.0})", clear, DeckClearM);
                        int a = Mathf.Max(0, i - Mathf.CeilToInt(FaultEndM / StepM)), b = Mathf.Min(n, j + Mathf.CeilToInt(FaultEndM / StepM));
                        for (int k = a; k <= b; k++) w.st[k] = StNone;
                    }
                    Crossings.Add(c);
                    i = j + 1;
                }
            }
            // two crossings close together (a divided road's two carriageways): the median between is crossing too
            pin.Sort((x, y) => x.i0.CompareTo(y.i0));
            for (int q = 0; q + 1 < pin.Count; q++)
            {
                var A = pin[q]; var B = pin[q + 1];
                if (B.i0 - A.i1 > 0 && (B.i0 - A.i1) * StepM <= MedianJoinM)
                {
                    bool clean = true;
                    for (int k = A.i1 + 1; k < B.i0; k++) if (w.st[k] == StNone) clean = false;
                    if (!clean) continue;
                    for (int k = A.i1 + 1; k < B.i0; k++) w.st[k] = StCross;
                    pin[q] = (A.i0, B.i1, Mathf.Max(A.y, B.y)); pin.RemoveAt(q + 1); q--;
                }
            }
            // no dress within ClearM of any other pavement (a road beside the line), but on a crossing's own approach
            int appr = Mathf.CeilToInt(ApproachM / StepM);
            for (int i = 0; i <= n; i++)
            {
                if (w.st[i] != StDress || past[i] >= ClearM + BedHalf) continue;
                bool approach = false;
                foreach (var q in pin) if (i >= q.i0 - appr && i <= q.i1 + appr && past[i] >= ClearM) { approach = true; break; }
                if (!approach) w.st[i] = StNone;
            }
            // the profile eased to each crossing's road
            if (pin.Count > 0)
            {
                var t0 = (float[])w.tor.Clone();
                // each crossing's ease: at least EaseM, long enough that the smoothstep's steepest grade stays under MaxGrade
                var eases = new int[pin.Count];
                for (int q = 0; q < pin.Count; q++)
                {
                    float dy = Mathf.Max(Mathf.Abs(pin[q].y - t0[Mathf.Max(0, pin[q].i0 - 1)]), Mathf.Abs(pin[q].y - t0[Mathf.Min(n, pin[q].i1 + 1)]));
                    eases[q] = Mathf.CeilToInt(Mathf.Max(EaseM, 1.5f * dy / MaxGrade) / StepM);
                }
                for (int i = 0; i <= n; i++)
                {
                    float best = 0f, y = 0f;
                    for (int qi = 0; qi < pin.Count; qi++)
                    {
                        var q = pin[qi]; int ease = eases[qi];
                        float wgt;
                        if (i >= q.i0 && i <= q.i1) wgt = 1f;
                        else
                        {
                            int d = i < q.i0 ? q.i0 - i : i - q.i1;
                            if (d >= ease) continue;
                            float u = 1f - d / (float)ease;
                            wgt = u * u * (3f - 2f * u);
                        }
                        if (wgt > best) { best = wgt; y = q.y; }
                    }
                    if (best > 0f) w.tor[i] = Mathf.Lerp(t0[i], y, best);
                }
            }
            // the bed never under the ground beside a crossing's eased approach (a kerb, a verge above the road)
            {
                int reach = Mathf.CeilToInt(EaseM / StepM);
                for (int i = 0; i <= n; i++)
                {
                    if (w.st[i] != StDress) continue;
                    bool near = false;
                    foreach (var q in pin) if (i >= q.i0 - reach && i <= q.i1 + reach) { near = true; break; }
                    if (near || past[i] < VergeM) w.tor[i] = Mathf.Max(w.tor[i], w.g[i] + 0.12f + TorOverBed);
                }
            }
            // LIGHT RAIL IN A MEDIAN: road pavement within MedianReachM on both sides: a low kerbed bed (EmitBed)
            if (w.kind == KLight)
            {
                w.median = new bool[n + 1];
                for (int i = 0; i <= n; i++)
                {
                    if (w.st[i] != StDress) continue;
                    Roads(map, w.p[i] + w.nrm[i] * MedianReachM, out _, out float pl, out _, out _, out _);
                    Roads(map, w.p[i] - w.nrm[i] * MedianReachM, out _, out float pr, out _, out _, out _);
                    w.median[i] = pl < 0.5f && pr < 0.5f;
                }
            }
            // NO FLICKER where two ways' beds and ties overlap (a switch, a yard ladder): each way's dress a few millimetres
            // apart by its id (0-16 mm), never on a crossing (those lie on the road)
            {
                uint hsh = (uint)(w.id * 2654435761L); hsh ^= hsh >> 15;
                float eps = (hsh % 5u) * 0.004f;
                for (int i = 0; i <= n; i++) if (w.st[i] == StDress) w.tor[i] += eps;
            }
            // an end on a rail bridge: up (or down) onto its deck at no more than BridgeGrade; a bridge not drawn:
            // the dress ends FaultEndM short of it
            for (int end = 0; end < 2; end++)
            {
                int k = end == 0 ? 0 : n;
                var b = BridgeAt(map, trims, bld, w, w.p[k], out int bEnd);
                if (b == null) continue;
                int cut = Mathf.CeilToInt(FaultEndM / StepM);
                if (b.bridgeFault)
                {
                    for (int q = 0; q <= cut && q <= n; q++) w.st[end == 0 ? q : n - q] = StNone;
                    continue;
                }
                float target = b.tor[bEnd], dy = target - w.tor[k];
                int span = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(dy) / BridgeGrade / StepM), 4, n);
                var t1 = (float[])w.tor.Clone();
                for (int q = 0; q <= span && q <= n; q++)
                {
                    int i = end == 0 ? q : n - q;
                    float u = 1f - q / (float)span;
                    w.tor[i] = t1[i] + dy * (u * u * (3f - 2f * u));
                    if (w.st[i] == StNone && past[i] >= ClearM) w.st[i] = StDress;   // onto the embankment, off the road
                }
            }
        }

        // ---- (round 3) ONE SMOOTH RAIL TOP ---------------------------------------------------------------------
        /// <summary>The line's ground at a point of a way: the lattice ground; a light rail in a street median (a road's pavement within
        /// MedianReachM both sides) takes its street's level, the rails MedianRailM over the lower carriageway.</summary>
        static float BaseAt(CityMap map, Way w, Vector2 p, Vector2 nrm, float gNat)
        {
            if (w.kind != KLight) return gNat;
            Roads(map, p + nrm * MedianReachM, out _, out float pl, out float yl, out _, out _);
            if (pl >= 0.5f || float.IsNaN(yl)) return gNat;
            Roads(map, p - nrm * MedianReachM, out _, out float pr, out float yr, out _, out _);
            if (pr >= 0.5f || float.IsNaN(yr)) return gNat;
            return Mathf.Min(yl, yr) + MedianRailM - (BedRise + TorOverBed);
        }

        static object allGrid;
        /// <summary>Tracks this close side by side are one formation: their earthworks meet half way.</summary>
        public const float GroupM = 8f;

        /// <summary>RAIL OVER ROAD: a way tagged bridge. Its deck runs straight between the ground the line stands on
        /// past each end (the embankment the map's heights keep, the highest of three samples 8-20 m out), the
        /// girders <see cref="GirderD"/> under the bed; every grounded road under it must keep
        /// <see cref="MinClearM"/> to the girders' underside, else the bridge is not drawn, listed, and the approaches'
        /// dress ends <see cref="FaultEndM"/> short of it.</summary>
        static void SolveBridge(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Way w, float[] past, int[] edge)
        {
            int n = w.n;
            w.isBridge = true;
            float EndY(Vector2 p, Vector2 outw)
            {
                float y = float.MinValue;
                foreach (float d in new[] { 8f, 14f, 20f })
                {
                    var q = p + outw * d;
                    y = Mathf.Max(y, CityMeshes.SharedGroundAt(map, trims, bld, q.x, q.y));
                }
                return y;
            }
            float yA = EndY(w.p[0], (w.p[0] - w.p[Mathf.Min(1, n)]).normalized), yB = EndY(w.p[n], (w.p[n] - w.p[Mathf.Max(0, n - 1)]).normalized);
            for (int i = 0; i <= n; i++) { w.tor[i] = Mathf.Lerp(yA, yB, i / (float)n) + BedRise + TorOverBed; w.st[i] = StDress; }
            // the roads under it
            bool fault = false;
            int k0 = 0;
            while (k0 <= n)
            {
                if (past[k0] >= 0f) { k0++; continue; }
                int j = k0; while (j + 1 <= n && past[j + 1] < 0f) j++;
                int mid = (k0 + j) / 2;
                var e = edge[mid] >= 0 ? map.edges[edge[mid]] : null;
                float ry = float.NegativeInfinity;
                for (int k = k0; k <= j; k++) if (!float.IsNaN(w.roadY[k])) ry = Mathf.Max(ry, w.roadY[k]);
                float under = w.tor[mid] - TorOverBed - GirderD;
                var c = new Crossing
                {
                    way = w, i0 = k0, i1 = j, at = w.p[mid], edge = edge[mid], roadY = ry, lineY = w.tor[mid],
                    road = e != null ? (string.IsNullOrEmpty(e.name) ? (e.link ? "(ramp)" : "(unnamed)") : e.name) : "?", cls = e != null ? e.cls : -1,
                };
                foreach (var nd in Nodes) if (nd.level && (nd.p - c.at).sqrMagnitude < 15f * 15f) { c.mapped = true; break; }
                float clear = under - ry;
                if (clear >= MinClearM) { c.kind = "RAIL-OVER"; c.why = string.Format(CultureInfo.InvariantCulture, "clearance {0:0.0} m", clear); }
                else { c.kind = "BRIDGE-FAULT"; fault = true; c.why = string.Format(CultureInfo.InvariantCulture, "the map's bridge has {0:0.0} m over the game's road (wants {1:0.0}): no room", clear, MinClearM); }
                Crossings.Add(c); w.xings.Add(c);
                k0 = j + 1;
            }
            w.bridgeFault = fault;
            if (fault) for (int i = 0; i <= n; i++) w.st[i] = StNone;
        }

        /// <summary>A drawn bridge way whose end meets p (within 1.5 m), solved; null if none.</summary>
        static Way BridgeAt(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Way self, Vector2 p, out int end)
        {
            end = 0;
            foreach (var b in ways)
            {
                if (b == self || !b.bridge || !b.Drawn || b.tunnel) continue;
                bool a0 = (b.pts[0] - p).sqrMagnitude < 2.25f, a1 = (b.pts[b.pts.Length - 1] - p).sqrMagnitude < 2.25f;
                if (!a0 && !a1) continue;
                Solve(map, trims, bld, b);
                end = a0 ? 0 : b.n;
                return b;
            }
            return null;
        }

        public static void SolveAll(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld)
        {
            Load();
            foreach (var w in ways) Solve(map, trims, bld, w);
        }

        /// <summary>The city's extent: a way counts only where the road graph is (its stations within the
        /// edges' bounding box). Tools.</summary>
        public static bool InCity(CityMap map, Vector2 p)
        {
            if (cityMin.x > cityMax.x)
            {
                foreach (var e in map.edges) foreach (var q in e.pts) { cityMin = Vector2.Min(cityMin, q); cityMax = Vector2.Max(cityMax, q); }
            }
            return p.x >= cityMin.x && p.y >= cityMin.y && p.x <= cityMax.x && p.y <= cityMax.y;
        }
        static Vector2 cityMin = Vector2.one * 1e9f, cityMax = Vector2.one * -1e9f;

        // ---- statistics --------------------------------------------------------------------------------
        public static int StatTiles, StatTris, StatTies;
        public static float StatMetres;
        public static double StatMs;
        public static readonly List<string> TileLog = new List<string>();

        static long TileKey(Vector2 p) => ((long)Mathf.FloorToInt(p.x / CityMeshes.TileSize) << 32) ^ (uint)Mathf.FloorToInt(p.y / CityMeshes.TileSize);

        // ---- the roadside mask ---------------------------------------------------------------------------
        /// <summary>Keep trees, poles and signs off every drawn bed (its top, its shoulders and a metre).</summary>
        public static void MarkOccupancy(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, RoadsideOccupancy o, int tx, int tz)
        {
            if (!On || map == null) return;
            Load();
            var min = new Vector2(tx * CityMeshes.TileSize, tz * CityMeshes.TileSize) - Vector2.one * 20f;
            var max = min + Vector2.one * (CityMeshes.TileSize + 40f);
            if (FixOn && footprints.TryGetValue(FootKey(tx, tz), out var ftm))
                foreach (var f in ftm.feet) o.MarkCapsule(f.a, f.b, f.r + 1.0f, RoadsideOccupancy.Other);   // (round 2) the slopes as this tile built them
            foreach (var w in ways)
            {
                if (!w.Drawn || w.tunnel || (w.bridge && !Round3)) continue;   // a bridge stands over the ground: nothing below moves
                if (w.max.x < min.x || w.max.y < min.y || w.min.x > max.x || w.min.y > max.y) continue;
                Solve(map, trims, bld, w);
                for (int i = 0; i < w.n; i++)
                {
                    if (w.st[i] == StNone || w.st[i + 1] == StNone || (Round3 && DeckPiece(w, i))) continue;
                    var a = w.p[i]; var b = w.p[i + 1];
                    if (Mathf.Max(a.x, b.x) < min.x || Mathf.Max(a.y, b.y) < min.y || Mathf.Min(a.x, b.x) > max.x || Mathf.Min(a.y, b.y) > max.y) continue;
                    float r = BedPiece(w, i) ? BedHalf + 1.5f + 1.0f : Gauge * 0.5f + 0.5f;
                    if (FixOn && BedPiece(w, i))
                    {
                        // (round 2) the shoulders' reach by the map, so the understory keeps off the slopes too
                        float bedTop = Mathf.Max(w.tor[i], w.tor[i + 1]) - TorOverBed, gLow = Mathf.Min(Mathf.Min(w.gl[i], w.gr[i]), Mathf.Min(w.gl[i + 1], w.gr[i + 1])) - 0.1f;
                        r = Mathf.Max(r, BedHalf + Mathf.Clamp(bedTop - gLow, 0.05f, ShoulderMaxM) * SlopeRun + 1.0f);
                    }
                    o.MarkCapsule(a, b, r, RoadsideOccupancy.Other);
                }
            }
        }

        public static int StatTreesDropped;
        /// <summary>(12-04 last pass) Roadside objects left out because they stood on the track: utility poles, wire spans
        /// that ended at one, gantries / billboards, business pole signs.</summary>
        public static int StatPolesDropped, StatSpansDropped, StatSignsDropped, StatPoleSignsDropped;
        static CityMap rMap; static CityMeshes.Trims rTrims; static Dictionary<long, List<CityBuildings.B>> rBld;
        public static int StatLampsDropped;
        /// <summary>Tools: where utility poles were left out (the first 200).</summary>
        public static readonly List<Vector2> DroppedPoleAt = new List<Vector2>();
        static readonly Dictionary<long, List<Vector2>> ghostLamps = new Dictionary<long, List<Vector2>>();
        static readonly List<Vector2> NoGhosts = new List<Vector2>();
        static long OriginKey(Vector3 o) => ((long)Mathf.RoundToInt(o.x / CityMeshes.TileSize) << 32) ^ (uint)Mathf.RoundToInt(o.z / CityMeshes.TileSize);

        /// <summary>The tile build binds the map (the lamps ask <see cref="OnTrack"/> before the line is drawn) and starts
        /// the tile's list of lamps left out on the track afresh.</summary>
        public static void Bind(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Vector3 tileOrigin)
        {
            if (map != null) { rMap = map; rTrims = trims; rBld = bld; }
            ghostLamps.Remove(OriginKey(tileOrigin));
        }

        /// <summary>A street lamp placed on the track and left out: its foot stays on the trees' mask (no tree moves).</summary>
        public static void GhostLamp(Vector2 foot, Vector3 tileOrigin)
        {
            long k = OriginKey(tileOrigin);
            if (!ghostLamps.TryGetValue(k, out var l)) ghostLamps[k] = l = new List<Vector2>();
            l.Add(foot);
            StatLampsDropped++;
        }

        public static List<Vector2> GhostLampsOf(Vector3 tileOrigin) => ghostLamps.TryGetValue(OriginKey(tileOrigin), out var l) ? l : NoGhosts;

        /// <summary>The roadside objects' rule: within this of a drawn rail's outer edge.</summary>
        public const float ObjectRailClearM = 1.5f;

        /// <summary>(12-04 last pass) A roadside object's foot stands on the track: on a drawn bed (as <see cref="OnBed"/>)
        /// or within <see cref="ObjectRailClearM"/> of a drawn rail (crossings and streetcar rails too). The objects are placed
        /// as if there were no track (the mask does not know it), then the ones this says yes to are left out, so no other
        /// object moves. Uses the map the line was last solved with; false before any.</summary>
        /// <summary>(JUNCTION-1217) A street tree at p would stand on a track's bed or bank and is left out: no grate is laid for it.</summary>
        public static bool NoTreeAt(Vector2 p) => On && HousesClearOn && rMap != null && (OnBed(rMap, rTrims, rBld, p) || OnSlopeMap(rMap, rTrims, rBld, p));

        // ---- (RAIL-1219, the owner's slides 6 and 8 of PC132) ------------------------------------------------------
        /// <summary>PSX_CITY_RAIL19=0: PC132's look (a road bridge's piers placed as if there were no track; a crossing's hardware at every
        /// track of a group, its crossbuck's words mirrored; the road's kerb across the rails). Baked into the tiles: no LAB row.</summary>
        public static bool Fix19 = System.Environment.GetEnvironmentVariable("PSX_CITY_RAIL19") != "0";
        /// <summary>A road bridge's pier keeps out of the track's clearance box: 9 ft (2.75 m) either side of the centre line; a pier cap
        /// reaches over a track only with this much room over the rail (the room the height solve gives a deck's girders).</summary>
        public const float PierBoxM = 2.75f, CapRoomM = 4.1f;
        /// <summary>Tools: pier places the clearance box refused since load.</summary>
        public static int StatPierBox;

        /// <summary>The plan distance from a rectangle (centre c, unit axes ax and ay, half extents hx and hy) to the centre line of the
        /// nearest drawn track whose rail lies under <paramref name="underY"/> (a road deck's pier asks for the tracks below the deck); 99
        /// where none is near. <paramref name="tor"/>: that track's rail height.</summary>
        public static float TrackToRect(Vector2 c, Vector2 ax, Vector2 ay, float hx, float hy, float underY, out float tor)
        {
            tor = float.NaN;
            if (!On || rMap == null) return 99f;
            Load(); if (Round3 && !netSolved) NetSolve(rMap, rTrims, rBld);
            float reach = hx + hy + 12f, best = 99f;
            foreach (var w in ways)
            {
                if (!w.Drawn || w.tunnel) continue;
                if (c.x < w.min.x - reach || c.y < w.min.y - reach || c.x > w.max.x + reach || c.y > w.max.y + reach) continue;
                if (!Round3) Solve(rMap, rTrims, rBld, w);
                if (w.st == null || w.p == null) continue;
                for (int i = 0; i < w.n; i++)
                {
                    if (w.st[i] == StNone || w.st[i + 1] == StNone || Mathf.Min(w.tor[i], w.tor[i + 1]) > underY) continue;
                    if ((w.p[i] - c).sqrMagnitude > (reach + 4f) * (reach + 4f)) continue;
                    float d = SegRect(w.p[i] - c, w.p[i + 1] - c, ax, ay, hx, hy);
                    if (d < best) { best = d; tor = Mathf.Max(w.tor[i], w.tor[i + 1]); }
                }
            }
            return best;
        }

        /// <summary>Plan distance between a segment (relative to a rectangle's centre) and the rectangle; 0 where they meet.</summary>
        static float SegRect(Vector2 a, Vector2 b, Vector2 ax, Vector2 ay, float hx, float hy)
        {
            Vector2 p = new Vector2(Vector2.Dot(a, ax), Vector2.Dot(a, ay)), q = new Vector2(Vector2.Dot(b, ax), Vector2.Dot(b, ay));
            // the segment clipped to the rectangle (Liang-Barsky): any part inside = 0
            float t0 = 0f, t1 = 1f; Vector2 d = q - p; bool hit = true;
            for (int k = 0; k < 4 && hit; k++)
            {
                float pk = k == 0 ? -d.x : k == 1 ? d.x : k == 2 ? -d.y : d.y, qk = k == 0 ? p.x + hx : k == 1 ? hx - p.x : k == 2 ? p.y + hy : hy - p.y;
                if (Mathf.Abs(pk) < 1e-9f) { if (qk < 0f) hit = false; continue; }
                float r = qk / pk;
                if (pk < 0f) { if (r > t1) hit = false; else if (r > t0) t0 = r; } else { if (r < t0) hit = false; else if (r < t1) t1 = r; }
            }
            if (hit) return 0f;
            float PtRect(Vector2 v) { float dx = Mathf.Max(0f, Mathf.Abs(v.x) - hx), dy = Mathf.Max(0f, Mathf.Abs(v.y) - hy); return dx * dx + dy * dy; }
            float best = Mathf.Min(PtRect(p), PtRect(q));
            for (int k = 0; k < 4; k++) best = Mathf.Min(best, SegDist2(new Vector2((k & 1) == 0 ? -hx : hx, (k & 2) == 0 ? -hy : hy), p, q));
            return Mathf.Sqrt(best);
        }

        public static bool OnTrack(Vector2 p)
        {
            if (!On || rMap == null) return false;
            Load();
            if (OnBed(rMap, rTrims, rBld, p)) return true;
            if (Round3 && EarthShift(p) > 2f) return true;   // (RAIL-1217) nor in a high bank; on a small slope or in a cut it stays, its foot taken down to the earth there (CutAt)
            float r = Gauge * 0.5f + HeadW + ObjectRailClearM;
            foreach (var w in ways)
            {
                if (!w.Drawn || w.tunnel) continue;
                if (p.x < w.min.x - 10f || p.y < w.min.y - 10f || p.x > w.max.x + 10f || p.y > w.max.y + 10f) continue;
                Solve(rMap, rTrims, rBld, w);
                for (int i = 0; i < w.n; i++)
                {
                    if (w.st[i] == StNone || w.st[i + 1] == StNone) continue;
                    Vector2 a = w.p[i], d = w.p[i + 1] - a;
                    float L2 = d.sqrMagnitude;
                    float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
                    if ((a + d * t - p).sqrMagnitude < r * r) return true;
                }
            }
            return false;
        }

        /// <summary>(12-04 follow-up) A tree whose foot stands on a drawn bed (its top and shoulders, or under a bridge's
        /// deck): CityTrees takes it out AFTER planting, so no other tree moves.</summary>
        public static bool OnBed(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Vector2 p)
        {
            Load();
            foreach (var w in ways)
            {
                if (!w.Drawn || w.tunnel) continue;
                if (p.x < w.min.x - 10f || p.y < w.min.y - 10f || p.x > w.max.x + 10f || p.y > w.max.y + 10f) continue;
                Solve(map, trims, bld, w);
                for (int i = 0; i < w.n; i++)
                {
                    float r = DeckPiece(w, i) ? DeckHalf + 0.5f : BedHalf + TreeBedPadM;
                    if (!BedPiece(w, i)) continue;
                    Vector2 a = w.p[i], d = w.p[i + 1] - a;
                    float L2 = d.sqrMagnitude;
                    float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
                    if ((a + d * t - p).sqrMagnitude < r * r) return true;
                }
            }
            return false;
        }

        /// <summary>The piece from station i to i+1 carries a bed (the trees' and the roadside objects' rule, the same in
        /// every tile: the map alone). PC125: both stations dressed. (RAIL-1215) with the fix a bed also lies under the
        /// piece between a crossing and the first bed station, and under a crossing band's stations off the pavement
        /// (the kerb band, the median between two carriageways).</summary>
        static bool BedPiece(Way w, int i)
        {
            byte a = w.st[i], b = w.st[i + 1];
            if (a == StNone || b == StNone) return false;
            if (a == StDress && b == StDress) return true;
            if (a == StBridge || b == StBridge) return true;
            if (!FixOn || w.isBridge) return false;
            return a == StDress || b == StDress || (w.past != null && (w.past[i] >= 0.3f || w.past[i + 1] >= 0.3f));
        }

        // ---- (RAIL-1215 round 2) THE BED'S DRAWN FOOTPRINT: no foliage through the slopes ------------------------
        /// <summary>One piece of bed as a tile built it: its centre line a-b and the four toes (left and right at each end),
        /// r the farthest toe from the centre line.</summary>
        public struct Foot { public Vector2 a, b, aL, bL, aR, bR; public float r; }
        public class FootTile { public int tx, tz; public readonly List<Foot> feet = new List<Foot>(256); }
        static readonly Dictionary<long, FootTile> footprints = new Dictionary<long, FootTile>();
        static FootTile footNow;
        static long FootKey(int tx, int tz) => ((long)tx << 32) ^ (uint)tz;
        /// <summary>Tools: every tile whose track was built in this process, with its bed's footprint.</summary>
        public static IEnumerable<FootTile> FootTiles => footprints.Values;
        static void FootAdd(Vector2 a, Vector2 b, Vector2 aL, Vector2 bL, Vector2 aR, Vector2 bR)
        {
            if (footNow == null) return;
            float r = Mathf.Max(Mathf.Max((aL - a).magnitude, (aR - a).magnitude), Mathf.Max((bL - b).magnitude, (bR - b).magnitude));
            footNow.feet.Add(new Foot { a = a, b = b, aL = aL, bL = bL, aR = aR, bR = bR, r = r });
        }
        /// <summary>How far past the footprint a tree's foot is still taken out (its trunk and root flare).</summary>
        public const float TreeSlopePadM = 1.2f;

        static float SegDist2(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 d = b - a; float L2 = d.sqrMagnitude;
            float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
            return (a + d * t - p).sqrMagnitude;
        }
        static bool InFoot(Vector2 p, in Foot f, float pad)
        {
            if (SegDist2(p, f.a, f.b) > (f.r + pad) * (f.r + pad)) return false;
            // the quad aL - bL - bR - aR: inside it, or within pad of its outline
            Vector2 q0 = f.aL, q1 = f.bL, q2 = f.bR, q3 = f.aR;
            float c0 = (q1.x - q0.x) * (p.y - q0.y) - (q1.y - q0.y) * (p.x - q0.x);
            float c1 = (q2.x - q1.x) * (p.y - q1.y) - (q2.y - q1.y) * (p.x - q1.x);
            float c2 = (q3.x - q2.x) * (p.y - q2.y) - (q3.y - q2.y) * (p.x - q2.x);
            float c3 = (q0.x - q3.x) * (p.y - q3.y) - (q0.y - q3.y) * (p.x - q3.x);
            if ((c0 >= 0f && c1 >= 0f && c2 >= 0f && c3 >= 0f) || (c0 <= 0f && c1 <= 0f && c2 <= 0f && c3 <= 0f)) return true;
            float p2 = pad * pad;
            return SegDist2(p, q0, q1) < p2 || SegDist2(p, q1, q2) < p2 || SegDist2(p, q2, q3) < p2 || SegDist2(p, q3, q0) < p2;
        }

        /// <summary>(round 2, the owner's rule: no foliage through solids) A point on the bed's SLOPES: on the footprint of the bed and
        /// its shoulders and end slopes as tile (tx, tz) built them, or, by the map alone, within the reach a shoulder needs to come
        /// down from the bed's top to the line's ground beside it (the only rule for a tile whose track was not built in this
        /// process, and the one that covers a slope reaching in from the next tile). Only with the fix: PC125's shoulders are PC125's.</summary>
        public static bool OnSlope(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Vector2 p, int tx, int tz)
        {
            if (!FixOn) return false;
            if (footprints.TryGetValue(FootKey(tx, tz), out var ft))
                foreach (var f in ft.feet) if (InFoot(p, f, TreeSlopePadM)) return true;
            return OnSlopeMap(map, trims, bld, p);
        }

        /// <summary>The slopes' reach by the map alone (tile-independent).</summary>
        public static bool OnSlopeMap(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Vector2 p)
        {
            if (!FixOn) return false;
            Load();
            foreach (var w in ways)
            {
                if (!w.Drawn || w.tunnel || w.isBridge) continue;
                if (p.x < w.min.x - 22f || p.y < w.min.y - 22f || p.x > w.max.x + 22f || p.y > w.max.y + 22f) continue;
                Solve(map, trims, bld, w);
                if (w.isBridge) continue;
                for (int i = 0; i < w.n; i++)
                {
                    if (!BedPiece(w, i) || (Round3 && DeckPiece(w, i))) continue;
                    Vector2 a = w.p[i], d = w.p[i + 1] - a;
                    float L2 = d.sqrMagnitude;
                    float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
                    var q = a + d * t;
                    float d2 = (q - p).sqrMagnitude;
                    if (d2 > 20f * 20f) continue;
                    bool left = Vector2.Dot(p - q, w.nrm[i]) > 0f;
                    float bed = Mathf.Lerp(w.tor[i], w.tor[i + 1], t) - TorOverBed;
                    float g = Mathf.Lerp(left ? w.gl[i] : w.gr[i], left ? w.gl[i + 1] : w.gr[i + 1], t) - 0.1f;
                    float r = BedHalf + Mathf.Clamp(bed - g, 0.05f, ShoulderMaxM) * SlopeRun + TreeSlopePadM;
                    if (Round3) r = FormHalf + Mathf.Clamp(Mathf.Abs(bed - BedRise - (g + 0.1f)), 0.05f, ShoulderMaxM) * EarthRun + TreeSlopePadM;   // the earth, cut or fill
                    if (d2 < r * r) return true;
                }
            }
            return false;
        }

        /// <summary>The shoulders' usual reach past the bed's top (0.35-0.5 m of fill at 1 : 1.5) and half a metre.</summary>
        public const float TreeBedPadM = 1.2f;

        public static int DropTrees(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, List<CityTrees.Tree> trees, int tx, int tz)
        {
            if (!On || trees == null || trees.Count == 0) return 0;
            int n0 = trees.Count;
            trees.RemoveAll(t => { var p = new Vector2(t.foot.x, t.foot.z); return OnBed(map, trims, bld, p) || OnSlope(map, trims, bld, p, tx, tz); });
            int dropped = n0 - trees.Count;
            StatTreesDropped += dropped;
            return dropped;
        }

        // ---- the tile's mesh -----------------------------------------------------------------------------
        static readonly List<Vector3> V = new List<Vector3>(8192);
        static readonly List<Vector2> UV = new List<Vector2>(8192);
        static readonly List<Color32> C = new List<Color32>(8192);
        static readonly List<int> Tb = new List<int>(4096), T0 = new List<int>(12288), T1 = new List<int>(1024);
        static List<int> T = T0;
        static Vector3 org;
        static readonly Color32 White = new Color32(255, 255, 255, 255);

        /// <summary>Structure atlas rects (Art/City/Pack/city_structure.png; CityMeshes.Curbs2's bands).</summary>
        static readonly Rect UvBallast = new Rect(0.02f, 0.40f, 0.96f, 0.15f);   // the weathered grey band
        static readonly Rect UvTie = new Rect(0.77f, 0.015f, 0.21f, 0.09f);      // dark planks
        static readonly Rect UvHead = new Rect(0.52f, 0.02f, 0.21f, 0.08f);      // galvanized: the worn head
        static readonly Rect UvWeb = new Rect(0.20f, 0.77f, 0.06f, 0.08f);       // rust: the web and foot
        static readonly Rect UvPanel = new Rect(0.00f, 0.90f, 1.00f, 0.075f);    // light concrete: a crossing's panels
        /// <summary>(12-04 follow-up) a rail head in a lane: the dark iron band (the galvanized read 2.4x the asphalt at noon).</summary>
        static readonly Rect UvHeadLane = new Rect(0.28f, 0.02f, 0.18f, 0.08f);
        public const float FlangeW = 0.065f;
        /// <summary>(12-05, the coordinator's look at PC98's rail bridge over I-485) A rail bridge's piers and abutments drew one
        /// whole atlas strip squeezed onto each face, and its girders and soffit one half-metre rust patch pulled over a whole
        /// piece of span: streaks and blown-up texels under every bridge ("textures should never be noticeably stretched").
        /// They are mapped now as the road bridges map theirs (CityMeshes.Bridges): u in world metres, <see cref="StructRepM"/>
        /// a repeat, v across the atlas band made for that part (x = the band's foot, y = its top).</summary>
        const float StructRepM = 8f;
        static readonly Vector2 BandSteel = new Vector2(0.754f, 0.871f), BandColumn = new Vector2(0.504f, 0.746f), BandWall = new Vector2(0.129f, 0.246f);
        static float AlongU(Way w, int i) => w.length * i / w.n / StructRepM;

        static Vector3 P(Vector2 plan, float y) => new Vector3(plan.x - org.x, y, plan.y - org.z);
        static Vector2 R(Rect r, float u, float v) => new Vector2(r.x + r.width * u, r.y + r.height * v);

        static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            if (Vector3.Dot(Vector3.Cross(c - a, b - a), facing) < 0f) { var t = b; b = d; d = t; var tu = ub; ub = ud; ud = tu; }
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c); V.Add(d);
            UV.Add(ua); UV.Add(ub); UV.Add(uc); UV.Add(ud);
            C.Add(White); C.Add(White); C.Add(White); C.Add(White);
            T.Add(i); T.Add(i + 2); T.Add(i + 1);
            T.Add(i); T.Add(i + 3); T.Add(i + 2);
        }

        /// <summary>The drawn road's surface height at a plan point (CityMeshes' road buckets of this tile): the surface
        /// NEAREST the height asked for, within <see cref="FlushReachM"/> of it, or NaN. (12-05, the owner's "railroad tracks
        /// going up into the air" on West Trade Street: this was the HIGHEST surface over the point, so under a road bridge
        /// the streetcar's rails and a crossing's panels were laid on the deck overhead.)</summary>
        public static System.Func<Vector2, float, float> RoadSurfaceY;
        /// <summary>How far the drawn surface may stand from the road's centre-line height (crossfall, a junction slab's
        /// warp) and still be the road the rails lie in; a deck overhead clears by <see cref="MinClearM"/> or more.</summary>
        public const float FlushReachM = 1.5f;
        /// <summary>Tools only: PSX_CITY_RAIL_FLUSHHIGH=1 = the fault as it shipped in PC99 (the highest surface), for a
        /// before | after picture. Not a LAB row: nobody wants rails on a bridge overhead.</summary>
        public static bool FlushHighest = System.Environment.GetEnvironmentVariable("PSX_CITY_RAIL_FLUSHHIGH") == "1";

        /// <summary>The tile's track (null: none, or the switch off). Times itself into the statistics.</summary>
        public static Mesh BuildTile(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, CityMeshes.TileMeshes tm, Vector2 min, Vector2 max)
        {
            if (!On || map == null) return null;
            Load();
            if (ways.Length == 0) return null;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            org = tm.origin; tileTm = tm;
            tMin = min; tMax = max; fxWay = null; fxCache.Clear();
            {
                int ftx = Mathf.FloorToInt((min.x + 1f) / CityMeshes.TileSize), ftz = Mathf.FloorToInt((min.y + 1f) / CityMeshes.TileSize);
                footNow = new FootTile { tx = ftx, tz = ftz };
                footprints[FootKey(ftx, ftz)] = footNow;
            }
            V.Clear(); UV.Clear(); C.Clear(); Tb.Clear(); T0.Clear(); T1.Clear(); T = T0;
            plans.Clear(); exts.Clear(); bands.Clear(); thruBands.Clear();
            if (Round3 && DrawnTopY != null) BuildTrackGrid(map, trims, bld, min, max);
            float metres = 0f; int ties = 0;
            foreach (var w in ways)
            {
                if (!w.Drawn || w.tunnel) continue;
                bool grown = (GrownLo != min || GrownHi != max) && w.max.x > GrownLo.x - 8f && w.max.y > GrownLo.y - 8f && w.min.x < GrownHi.x + 8f && w.min.y < GrownHi.y + 8f;
                if (!grown && (w.max.x < min.x - 8f || w.max.y < min.y - 8f || w.min.x > max.x + 8f || w.min.y > max.y + 8f)) continue;
                Solve(map, trims, bld, w);
                for (int i = 0; i < w.n; i++)
                {
                    var mid = (w.p[i] + w.p[i + 1]) * 0.5f;
                    if (mid.x < min.x || mid.x >= max.x || mid.y < min.y || mid.y >= max.y)
                    {
                        // (round 3) a piece the next tile lays, within reach of this tile: this tile's ground is cut for it too
                        const float reach = 14f;
                        // (GROUND 12-31) ... and where a road this tile draws whole, far past its square, is crossed: its curb, walk and lawn are cut for the track here, nobody else has them
                        bool far = grown && mid.x > GrownLo.x - reach && mid.x < GrownHi.x + reach && mid.y > GrownLo.y - reach && mid.y < GrownHi.y + reach && (InK(w.p[i]) || InK(w.p[i + 1]) || InK(w.p[Mathf.Max(0, i - 2)]) || InK(w.p[Mathf.Min(w.n, i + 3)]));
                        if (Round3 && !DeckPiece(w, i) && DrawnTopY != null && w.st[i] != StNone && w.st[i + 1] != StNone && (far || mid.x > min.x - reach && mid.x < max.x + reach && mid.y > min.y - reach && mid.y < max.y + reach))
                        {
                            if (fxWay != w) { fxWay = w; fxCache.Clear(); }
                            planBandOnly = true;
                            try { PlanPiece(w, i); } finally { planBandOnly = false; }
                        }
                        continue;
                    }
                    byte sa = w.st[i], sb = w.st[i + 1];
                    if (sa == StNone || sb == StNone) continue;
                    if (FixOn && !DeckPiece(w, i) && DrawnSurfaceY != null && DrawnTopY != null)
                    {
                        // (RAIL-1215) THE TRACK STANDS ON WHAT IS DRAWN: flush where the drawn road is under it, a bed everywhere else
                        if (fxWay != w) { fxWay = w; fxCache.Clear(); }
                        if (Round3) { PlanPiece(w, i); metres += Vector2.Distance(w.p[i], w.p[i + 1]); continue; }
                        ties += FxPiece(w, i);
                        metres += Vector2.Distance(w.p[i], w.p[i + 1]);
                        continue;
                    }
                    bool deck = DeckPiece(w, i), dress = deck || (sa == StDress && sb == StDress);
                    if (sa == StEmbed || sb == StEmbed) { if (sa == StEmbed && sb == StEmbed) EmitEmbedded(w, i); else EmitRails(w, i, false); metres += Vector2.Distance(w.p[i], w.p[i + 1]); continue; }
                    if (sa == StCross && sb == StCross) { if (w.mouth[i] || w.mouth[i + 1]) EmitEmbedded(w, i); else EmitCrossing(w, i); }
                    else EmitRails(w, i, dress);
                    metres += Vector2.Distance(w.p[i], w.p[i + 1]);
                    if (dress && deck) { EmitBridge(map, trims, bld, w, i); ties += EmitTies(w, i); }
                    else if (dress) { EmitBed(w, i); ties += EmitTies(w, i); }
                    if (dress && !deck && AirProbe != null)
                    {
                        // the bed's open ends: where the piece before / after is not dressed
                        if (i == 0 || w.st[i - 1] != StDress) Air(PEnd, 0, w.p[i], Bed(w, i), w, i);
                        if (i + 2 > w.n || w.st[i + 2] != StDress) Air(PEnd, 1, w.p[i + 1], Bed(w, i + 1), w, i + 1);
                    }
                }
                if (FurnitureOn)
                {
                    T = T1;
                    foreach (var c in w.xings)
                        if (c.kind == "AT-GRADE" && c.edge >= 0 && w.st[(c.i0 + c.i1) / 2] == StCross) EmitFurniture(map, trims, bld, w, c, min, max);
                    T = T0;
                }
            }
            if (plans.Count > 0)
            {
                // (round 3) the ground gives way to the track, then the track and its earthwork are laid
                if (bands.Count > 0 && CutGround != null) { GuardYardBands(); CutGround(bands); }
                if (thruBands.Count > 0 && CutThrough != null) CutThrough(thruBands);
                foreach (var pl in plans) ties += EmitPlan(pl);
                plans.Clear();
            }
            Mesh m = null;
            if (V.Count > 0)
            {
                m = new Mesh { name = "rail" };
                if (V.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(V);
                m.SetUVs(0, UV);
                m.SetColors(C);
                m.subMeshCount = 3;
                m.SetTriangles(Tb, 0);
                m.SetTriangles(T0, 1);
                m.SetTriangles(T1, 2);
                m.RecalculateNormals();
                m.RecalculateBounds();
                int tris = (Tb.Count + T0.Count + T1.Count) / 3;
                StatTiles++; StatMetres += metres; StatTris += tris; StatTies += ties;
                double ms = clock.Elapsed.TotalMilliseconds;
                StatMs += ms;
                TileLog.Add(string.Format(CultureInfo.InvariantCulture, "tile {0} {1}: {2:0} m of track, {3} ties, {4} tris, {5} verts, {6:0.00} ms",
                    Mathf.FloorToInt(min.x / CityMeshes.TileSize), Mathf.FloorToInt(min.y / CityMeshes.TileSize), metres, ties, tris, V.Count, ms));
            }
            return m;
        }

        /// <summary>The bed top's height at station i (the top of rail less the rail and the tie).</summary>
        static float Bed(Way w, int i) => w.tor[i] - TorOverBed;

        static void EmitBed(Way w, int i)
        {
            int j = i + 1;
            Vector2 a = w.p[i], b = w.p[j];
            Vector2 na = w.nrm[i], nb = w.nrm[j];
            float ya = Bed(w, i), yb = Bed(w, j);
            T = Tb;
            try { EmitBedTop(w, i, j, a, b, na, nb, ya, yb); } finally { T = T0; }
        }

        static void EmitBedTop(Way w, int i, int j, Vector2 a, Vector2 b, Vector2 na, Vector2 nb, float ya, float yb)
        {
            if (AirProbe != null)
                for (int k = -1; k <= 1; k++) { Air(PSeat, k, a + na * (k * RailSeatM), ya, w, i); Air(PSeat, k, b + nb * (k * RailSeatM), yb, w, j); }
            // mirrored along (no seam where two pieces meet), across: the top, then the shoulders
            float u0 = (i & 1) == 0 ? 0f : 1f, u1 = 1f - u0;
            var aL = a + na * BedHalf; var aR = a - na * BedHalf;
            var bL = b + nb * BedHalf; var bR = b - nb * BedHalf;
            Quad(P(aL, ya), P(bL, yb), P(bR, yb), P(aR, ya), Vector3.up,
                 BU(w, i, BedHalf), BU(w, j, BedHalf), BU(w, j, -BedHalf), BU(w, i, -BedHalf));
            if (w.median != null && w.median[i] && w.median[j])
            {
                // a median bed: a concrete kerb each side (its top KerbH over the bed's edge), its face straight down to the ground
                T = T0;
                for (int side = 0; side < 2; side++)
                {
                    float sg = side == 0 ? 1f : -1f;
                    Vector2 ai = a + na * sg * BedHalf, bi = b + nb * sg * BedHalf, ao = a + na * sg * (BedHalf + KerbW), bo = b + nb * sg * (BedHalf + KerbW);
                    var outw = new Vector3(na.x * sg, 0f, na.y * sg);
                    float ga = (side == 0 ? w.gl[i] : w.gr[i]) - 0.1f, gb = (side == 0 ? w.gl[j] : w.gr[j]) - 0.1f;
                    Quad(P(ai, ya), P(bi, yb), P(bi, yb + KerbH), P(ai, ya + KerbH), -outw, R(UvPanel, u0, 0f), R(UvPanel, u1, 0f), R(UvPanel, u1, 1f), R(UvPanel, u0, 1f));
                    Quad(P(ai, ya + KerbH), P(bi, yb + KerbH), P(bo, yb + KerbH), P(ao, ya + KerbH), Vector3.up, R(UvPanel, u0, 0f), R(UvPanel, u1, 0f), R(UvPanel, u1, 1f), R(UvPanel, u0, 1f));
                    Quad(P(ao, ya + KerbH), P(bo, yb + KerbH), P(bo, Mathf.Min(gb, yb)), P(ao, Mathf.Min(ga, ya)), outw, R(UvPanel, u0, 0f), R(UvPanel, u1, 0f), R(UvPanel, u1, 1f), R(UvPanel, u0, 1f));
                    Air(PKerb, side, ao, Mathf.Min(ga, ya), w, i); Air(PKerb, side, bo, Mathf.Min(gb, yb), w, j);
                    Air(PEdge, side, ai, ya, w, i); Air(PEdge, side, bi, yb, w, j);
                }
                return;
            }
            // the shoulders: 1 : SlopeRun down to the ground beside (and 0.1 m into it)
            Vector2 footL0 = a, footL1 = b;
            for (int side = 0; side < 2; side++)
            {
                float sgn = side == 0 ? 1f : -1f;
                float ga = (side == 0 ? w.gl[i] : w.gr[i]) - 0.1f, gb = (side == 0 ? w.gl[j] : w.gr[j]) - 0.1f;
                float ha = Mathf.Clamp(ya - ga, 0.05f, 4f), hb = Mathf.Clamp(yb - gb, 0.05f, 4f);
                var aE = a + na * sgn * BedHalf; var bE = b + nb * sgn * BedHalf;
                // the toe never reaches a road's pavement (a high fill beside a road steepens instead)
                float ra = BedHalf + ha * SlopeRun, rb = BedHalf + hb * SlopeRun;
                if (w.past != null) { ra = Mathf.Min(ra, Mathf.Max(BedHalf + 0.1f, w.past[i] - 0.2f)); rb = Mathf.Min(rb, Mathf.Max(BedHalf + 0.1f, w.past[j] - 0.2f)); }
                var aF = a + na * sgn * ra; var bF = b + nb * sgn * rb;
                var face = new Vector3(na.x * sgn, 1f, na.y * sgn);
                Quad(P(aE, ya), P(bE, yb), P(bF, yb - hb), P(aF, ya - ha), face,
                     BU(w, i, BedHalf), BU(w, j, BedHalf), BU(w, j, rb + hb * 0.5f), BU(w, i, ra + ha * 0.5f));
                Air(PToe, side, aF, ya - ha, w, i); Air(PToe, side, bF, yb - hb, w, j);
                if (side == 0) { footL0 = aF; footL1 = bF; } else FootAdd(a, b, footL0, footL1, aF, bF);
                Air(PEdge, side, aE, ya, w, i); Air(PEdge, side, bE, yb, w, j);
            }
        }

        /// <summary>A rail bridge's piece: the ballast deck between low concrete curbs, the plain steel girders' fascias
        /// down <see cref="GirderD"/>, the soffit; a concrete abutment wall down to the ground at each end.</summary>
        static void EmitBridge(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Way w, int i)
        {
            int j = i + 1;
            Vector2 a = w.p[i], b = w.p[j], na = w.nrm[i], nb = w.nrm[j];
            float ya = Bed(w, i), yb = Bed(w, j);
            float u0 = (i & 1) == 0 ? 0f : 1f, u1 = 1f - u0;
            float inner = DeckHalf - 0.25f, curbH = 0.35f, gd = Round3 ? FloorD : GirderD, fasc = 0.3f;
            if (Round3) { curbH = 0.9f; fasc = -curbH; }   // (RAIL-1217) a through girder: its two plate girders stand beside the track, the floor is thin
            // (RAIL-1217) a floor a wheel finds: the bank beside it can be driven on, the deck must carry too
            if (Round3 && DeckFloor != null) DeckFloor(W3(a + na * inner, ya - 0.02f), W3(b + nb * inner, yb - 0.02f), W3(b - nb * inner, yb - 0.02f), W3(a - na * inner, ya - 0.02f));
            // the ballast deck
            T = Tb;
            Quad(P(a + na * inner, ya), P(b + nb * inner, yb), P(b - nb * inner, yb), P(a - na * inner, ya), Vector3.up,
                 BU(w, i, inner), BU(w, j, inner), BU(w, j, -inner), BU(w, i, -inner));
            T = T0;
            for (int side = 0; side < 2; side++)
            {
                float sg = side == 0 ? 1f : -1f;
                Vector2 ai = a + na * sg * inner, bi = b + nb * sg * inner, ao = a + na * sg * DeckHalf, bo = b + nb * sg * DeckHalf;
                var inw = new Vector3(-na.x * sg, 0f, -na.y * sg);
                // the curb: inner face, top, outer fascia (concrete) then the girder's fascia (steel) and the soffit
                if (Round3)
                {
                    float vt = BandSteel.y - 0.2f * (BandSteel.y - BandSteel.x);
                    Quad(P(ai, ya), P(bi, yb), P(bi, yb + curbH), P(ai, ya + curbH), inw, new Vector2(AlongU(w, i), BandSteel.x), new Vector2(AlongU(w, j), BandSteel.x), new Vector2(AlongU(w, j), vt), new Vector2(AlongU(w, i), vt));
                    Quad(P(ai, ya + curbH), P(bi, yb + curbH), P(bo, yb + curbH), P(ao, ya + curbH), Vector3.up, new Vector2(AlongU(w, i), vt), new Vector2(AlongU(w, j), vt), new Vector2(AlongU(w, j), BandSteel.y), new Vector2(AlongU(w, i), BandSteel.y));
                }
                else
                {
                Quad(P(ai, ya), P(bi, yb), P(bi, yb + curbH), P(ai, ya + curbH), inw, R(UvPanel, u0, 0f), R(UvPanel, u1, 0f), R(UvPanel, u1, 1f), R(UvPanel, u0, 1f));
                Quad(P(ai, ya + curbH), P(bi, yb + curbH), P(bo, yb + curbH), P(ao, ya + curbH), Vector3.up, R(UvPanel, u0, 0f), R(UvPanel, u1, 0f), R(UvPanel, u1, 1f), R(UvPanel, u0, 1f));
                Quad(P(ao, ya + curbH), P(bo, yb + curbH), P(bo, yb - 0.3f), P(ao, ya - 0.3f), -inw, R(UvPanel, u0, 0f), R(UvPanel, u1, 0f), R(UvPanel, u1, 1f), R(UvPanel, u0, 1f));
                }
                Quad(P(ao, ya - fasc), P(bo, yb - fasc), P(bo, yb - gd), P(ao, ya - gd), -inw,
                     new Vector2(AlongU(w, i), BandSteel.y), new Vector2(AlongU(w, j), BandSteel.y), new Vector2(AlongU(w, j), BandSteel.x), new Vector2(AlongU(w, i), BandSteel.x));
            }
            // the soffit: four plates across, each the steel band's own height wide, every other one mirrored (one v at each seam)
            for (int k = 0; k < 4; k++)
            {
                float x0 = DeckHalf - k * DeckHalf * 0.5f, x1 = x0 - DeckHalf * 0.5f;
                float v0 = (k & 1) == 0 ? BandSteel.x : BandSteel.y, v1 = (k & 1) == 0 ? BandSteel.y : BandSteel.x;
                Quad(P(a + na * x0, ya - gd), P(b + nb * x0, yb - gd), P(b + nb * x1, yb - gd), P(a + na * x1, ya - gd), Vector3.down,
                     new Vector2(AlongU(w, i), v0), new Vector2(AlongU(w, j), v0), new Vector2(AlongU(w, j), v1), new Vector2(AlongU(w, i), v1));
            }
            // the piers: a concrete wall pier every PierM along the span where it stands off any road's pavement
            {
                float s0 = w.length * i / w.n, s1 = w.length * j / w.n;
                int k0 = Mathf.CeilToInt(s0 / PierM), k1 = Mathf.CeilToInt(s1 / PierM) - 1;
                for (int k = k0; k <= k1; k++)
                {
                    float sk = k * PierM;
                    if (sk < PierM * 0.5f || sk > w.length - PierM * 0.5f) continue;
                    float t = (sk - s0) / Mathf.Max(1e-4f, s1 - s0);
                    var p = Vector2.Lerp(a, b, t); var n = Vector2.Lerp(na, nb, t).normalized;
                    int near = t < 0.5f ? i : j;
                    if (w.past == null || w.past[near] < 1.5f) continue;   // never in a lane or on a shoulder
                    if (CityMeshes.OlPaved(p) || CityMeshes.OlPaved(p + n * DeckHalf) || CityMeshes.OlPaved(p - n * DeckHalf)) continue;   // (MEDIANS 145) nor inside a surveyed crossing: between its streets' lanes the middle of University City Boulevard x North Tryon counted as free ground
                    float top = Mathf.Lerp(ya, yb, t) - gd;
                    float g = CityMeshes.SharedGroundAt(map, trims, bld, p.x, p.y);
                    if (top - g < 1f) continue;
                    var c = new Vector3(p.x - org.x, (top + g - 0.5f) * 0.5f, p.y - org.z);
                    var u = new Vector3(n.y, 0f, -n.x);
                    PierBox(c, new Vector3(n.x, 0f, n.y) * (DeckHalf - 0.3f), Vector3.up * ((top - g + 0.5f) * 0.5f), u * 0.45f);
                }
            }
            // the abutments
            for (int e = 0; e < 2; e++)
            {
                int k = e == 0 ? i : j;
                if (Round3)
                {
                    if (e == 0 ? (i > 0 ? w.st[i - 1] == StBridge : BridgeRunsOn(w, 0)) : (j < w.n ? w.st[j + 1] == StBridge : BridgeRunsOn(w, 1))) continue;
                }
                else if ((e == 0 && i != 0) || (e == 1 && j != w.n)) continue;
                var p = w.p[k]; var n = w.nrm[k];
                float top = Bed(w, k) - gd;
                float g = Mathf.Min(w.g[k], Mathf.Min(w.gl[k], w.gr[k]));
                if (top - g < 0.3f) continue;
                var dir = new Vector2(n.y, -n.x) * (e == 0 ? 1f : -1f);   // into the span
                var face = new Vector3(dir.x, 0f, dir.y);
                Vector2 l = p + n * (DeckHalf + 0.4f), r = p - n * (DeckHalf + 0.4f);
                float uw = (l - r).magnitude / StructRepM, ur = 1.0f / StructRepM;
                Quad(P(l, g - 0.5f), P(r, g - 0.5f), P(r, top), P(l, top), face,
                     new Vector2(0f, BandWall.x), new Vector2(uw, BandWall.x), new Vector2(uw, BandWall.y), new Vector2(0f, BandWall.y));
                Vector2 lb = l - dir * 1.0f, rb = r - dir * 1.0f;
                Quad(P(l, g - 0.5f), P(lb, g - 0.5f), P(lb, top), P(l, top), new Vector3(n.x, 0f, n.y),
                     new Vector2(0f, BandWall.x), new Vector2(ur, BandWall.x), new Vector2(ur, BandWall.y), new Vector2(0f, BandWall.y));
                Quad(P(r, g - 0.5f), P(rb, g - 0.5f), P(rb, top), P(r, top), new Vector3(-n.x, 0f, -n.y),
                     new Vector2(0f, BandWall.x), new Vector2(ur, BandWall.x), new Vector2(ur, BandWall.y), new Vector2(0f, BandWall.y));
            }
        }

        static void PierBox(Vector3 c, Vector3 ax, Vector3 ay, Vector3 az)
        {
            foreach (var nrm in new[] { ax, -ax, az, -az })
            {
                var side = (nrm == ax || nrm == -ax) ? az : ax;
                var o = c + nrm;
                float uw = 2f * side.magnitude / StructRepM;
                Quad(o - side - ay, o + side - ay, o + side + ay, o - side + ay, nrm,
                     new Vector2(0f, BandColumn.x), new Vector2(uw, BandColumn.x), new Vector2(uw, BandColumn.y), new Vector2(0f, BandColumn.y));
            }
        }

        /// <summary>(12-04 follow-up) THE BALLAST on the city's flat-roof gravel (Slot.RoofFlat, Art/City/city_roof_flat.png, a
        /// seamless grey stone speckle): mapped in world metres, BallastRepM a repeat, u along the way, v across.</summary>
        public const float BallastRepM = 1.0f;
        static Vector2 BU(Way w, int i, float across) => new Vector2(w.length * i / w.n / BallastRepM, across / BallastRepM);

        static int EmitTies(Way w, int i)
        {
            float s0 = w.length * i / w.n, s1 = w.length * (i + 1) / w.n;
            int k0 = Mathf.CeilToInt(s0 / TieM), k1 = Mathf.CeilToInt(s1 / TieM) - 1;
            int c = 0;
            for (int k = k0; k <= k1; k++)
            {
                float t = (k * TieM - s0) / Mathf.Max(1e-4f, s1 - s0);
                var p = Vector2.Lerp(w.p[i], w.p[i + 1], t);
                var n = Vector2.Lerp(w.nrm[i], w.nrm[i + 1], t).normalized;
                var u = new Vector2(n.y, -n.x);   // along
                float y = Mathf.Lerp(Bed(w, i), Bed(w, i + 1), t) + TieH;
                var a = p + n * (TieL * 0.5f) - u * (TieW * 0.5f);
                var b = p + n * (TieL * 0.5f) + u * (TieW * 0.5f);
                var cc = p - n * (TieL * 0.5f) + u * (TieW * 0.5f);
                var d = p - n * (TieL * 0.5f) - u * (TieW * 0.5f);
                // each tie its own piece of the planks (no two neighbours alike)
                float v0 = ((k * 7) % 5) * 0.2f;
                Quad(P(a, y), P(b, y), P(cc, y), P(d, y), Vector3.up,
                     R(UvTie, 0f, v0), R(UvTie, 0f, v0 + 0.2f), R(UvTie, 1f, v0 + 0.2f), R(UvTie, 1f, v0));
                c++;
            }
            return c;
        }

        /// <summary>The two rails from station i to i+1: the head's top and the two sides down to the tie (on a
        /// crossing the head alone, flush with the drawn road).</summary>
        static void EmitRails(Way w, int i, bool dress)
        {
            int j = i + 1;
            for (int side = 0; side < 2; side++)
            {
                float sgn = side == 0 ? 1f : -1f;
                float cIn = Gauge * 0.5f, cOut = Gauge * 0.5f + HeadW;
                Vector2 ai = w.p[i] + w.nrm[i] * sgn * cIn, ao = w.p[i] + w.nrm[i] * sgn * cOut;
                Vector2 bi = w.p[j] + w.nrm[j] * sgn * cIn, bo = w.p[j] + w.nrm[j] * sgn * cOut;
                float ya = w.tor[i], yb = w.tor[j];
                float yai = ya, yao = ya, ybi = yb, ybo = yb;
                if (w.st[i] == StCross && RoadSurfaceY != null) { yai = Flush(ai, ya); yao = Flush(ao, ya); }
                if (w.st[j] == StCross && RoadSurfaceY != null) { ybi = Flush(bi, yb); ybo = Flush(bo, yb); }
                Quad(P(ai, yai), P(bi, ybi), P(bo, ybo), P(ao, yao), Vector3.up,
                     R(UvHead, 0f, 0f), R(UvHead, 1f, 0f), R(UvHead, 1f, 1f), R(UvHead, 0f, 1f));
                float drop = dress ? RailH : 0.04f;
                if (!dress) { Air(PRail, side, ao, yao - drop, w, i); Air(PRail, side, bo, ybo - drop, w, j); }
                var nIn = new Vector3(-w.nrm[i].x * sgn, 0f, -w.nrm[i].y * sgn);
                Quad(P(ai, yai), P(bi, ybi), P(bi, ybi - drop), P(ai, yai - drop), nIn,
                     R(UvHeadLane, 0f, 0f), R(UvHeadLane, 1f, 0f), R(UvHeadLane, 1f, 1f), R(UvHeadLane, 0f, 1f));
                Quad(P(ao, yao), P(bo, ybo), P(bo, ybo - drop), P(ao, yao - drop), -nIn,
                     R(UvHeadLane, 0f, 0f), R(UvHeadLane, 1f, 0f), R(UvHeadLane, 1f, 1f), R(UvHeadLane, 0f, 1f));
            }
        }

        /// <summary>A level crossing's piece from station i to i+1, all flush on the drawn road: concrete crossing
        /// panels (outside the rails and between them), the two rail heads and their dark flangeways.</summary>
        static void EmitCrossing(Way w, int i)
        {
            int j = i + 1;
            float g = Gauge * 0.5f, fw = FlangeW, h = HeadW, L = TieL * 0.5f;
            // across, left (+) to right (-): panel | head | flangeway | panel | flangeway | head | panel
            float[] cut = { L, g + h, g, g - fw, -(g - fw), -g, -(g + h), -L };
            Rect[] uv = { UvPanel, UvHead, UvTie, UvPanel, UvTie, UvHead, UvPanel };
            float u0 = (i & 1) == 0 ? 0f : 1f, u1 = 1f - u0;
            for (int k = 0; k < uv.Length; k++)
            {
                Vector2 a0 = w.p[i] + w.nrm[i] * cut[k], a1 = w.p[i] + w.nrm[i] * cut[k + 1];
                Vector2 b0 = w.p[j] + w.nrm[j] * cut[k], b1 = w.p[j] + w.nrm[j] * cut[k + 1];
                float ya0 = Flush(a0, w.tor[i]), ya1 = Flush(a1, w.tor[i]), yb0 = Flush(b0, w.tor[j]), yb1 = Flush(b1, w.tor[j]);
                if (k == 0) { Air(PPanel, 0, a0, ya0 - FlushM, w, i); Air(PPanel, 0, b0, yb0 - FlushM, w, j); }
                else if (k == uv.Length - 1) { Air(PPanel, 1, a1, ya1 - FlushM, w, i); Air(PPanel, 1, b1, yb1 - FlushM, w, j); }
                else if (k == 1 || k == 5) { Air(PHead, k == 1 ? 0 : 1, a0, ya0 - FlushM, w, i); Air(PHead, k == 1 ? 0 : 1, b0, yb0 - FlushM, w, j); }
                float v0 = 0f, v1 = uv[k].Equals(UvPanel) ? Mathf.Clamp01((cut[k] - cut[k + 1]) / 2.6f) : 1f;
                Quad(P(a0, ya0), P(b0, yb0), P(b1, yb1), P(a1, ya1), Vector3.up,
                     R(uv[k], u0, v0), R(uv[k], u1, v0), R(uv[k], u1, v1), R(uv[k], u0, v1));
            }
        }

        // ---- (RAIL-1215) THE TRACK STANDS ON WHAT IS DRAWN ---------------------------------------------------
        // The owner, 12-15, PC125: "railroad tracks floating in the air all over town". What floated: (1) the piece between a
        // crossing's flush band and the first bed station was two bare rails ramping up to the bed's height with nothing under
        // them; (2) the flush band (panels, heads) ran at the road's height over the kerb band and the median, whatever the
        // ground did there; (3) a shoulder's toe and a median kerb's foot went down to the lattice ground taken 2.85 m beside
        // the centre, not to the ground drawn under the toe (a verge, a slope, a fill); (4) where the dress ends the bed stood
        // open. With PSX_CITY_RAILFIX (default on) every piece is drawn from the tile's DRAWN surfaces (the hook's
        // DrawnSurfaceY and RoadSurfaceY): flush exactly where the drawn road is under the track, split at the pavement's edge;
        // everywhere else ties on a bed whose top stands over the drawn ground at the rails (lifted when the ground is higher
        // than the line's smoothed profile), whose shoulders and kerb feet end IN the drawn ground under them, never on a lane,
        // and whose ends slope down to the ground. Nothing is taken out. The road moves: the track follows (all read at build).
        /// <summary>The tile hook's drawn ground: the highest drawn surface of this tile over a plan point that is not above the
        /// ceiling given (NaN: none here).</summary>
        public static System.Func<Vector2, float, float> DrawnSurfaceY;
        /// <summary>The bed's top over the drawn ground at the rails; how far over the line's profile the ground may stand and
        /// still lift the track (higher: a wall, a deck, a fill across the line - left, listed by the census); a shoulder's
        /// greatest height; where the ground is read beside the centre for the lift.</summary>
        public const float SeatM = 0.08f, LiftCeilM = 1.0f, ShoulderMaxM = 12f, RailSeatM = 0.9f;
        static Vector2 tMin, tMax;
        static Way fxWay;
        struct Fx { public bool pav, pavC; public float lift; }   // pav: the lane under the whole panel width (round 3) / under the centre; pavC: under the centre
        static readonly Dictionary<int, Fx> fxCache = new Dictionary<int, Fx>(512);
        struct Stn { public Vector2 p, n; public float tor, s, u, gl, gr, past; public bool pav, median; public int i; }
        static readonly float[] CutPanels = { TieL * 0.5f, Gauge * 0.5f + HeadW, Gauge * 0.5f, Gauge * 0.5f - FlangeW, -(Gauge * 0.5f - FlangeW), -Gauge * 0.5f, -(Gauge * 0.5f + HeadW), -TieL * 0.5f };
        static readonly float[] CutHeads = { Gauge * 0.5f + HeadW, Gauge * 0.5f, Gauge * 0.5f - FlangeW, -(Gauge * 0.5f - FlangeW), -Gauge * 0.5f, -(Gauge * 0.5f + HeadW) };

        static bool InTileP(Vector2 p) => p.x >= tMin.x && p.x < tMax.x && p.y >= tMin.y && p.y < tMax.y;
        /// <summary>The track lies IN pavement at p: the top drawn surface there (about the height `near`) is a driving surface or
        /// a walk. Ground drawn more than PavedTolM over the pavement (a verge, a raised median, a fill over a road
        /// below) is what the track stands ON instead.</summary>
        /// <summary>The top drawn surface at p (about the height `near`) is a driving surface (a lane, a paved median, a yard's slab).</summary>
        static bool Paved(Vector2 p, float near, out float pavedY)
        {
            float top = DrawnTopY(p, near + 0.6f, out pavedY);
            return !float.IsNaN(pavedY) && pavedY >= top - PavedTolM && pavedY > near - FlushReachM;
        }
        static bool OnRoad(Vector2 p, float near)
        {
            float top = DrawnTopY(p, near + 0.6f, out float pv);
            if (float.IsNaN(pv) || pv < top - PavedTolM || pv <= near - FlushReachM) return false;
            // (round 2) a paved YARD or lot is drawn in a driving surface's slot too (the junction slab's): 33,000 stations of yard
            // track stand on one. A LANE is pavement the MAP has a road at (its width and LaneMapM for a junction's corner, a bay)
            if (rMap == null) return true;
            Roads(rMap, p, out _, out float past, out _, out _, out _);
            return past < LaneMapM;
        }
        public const float LaneMapM = 6f;
        /// <summary>(round 3) The whole width of a crossing's panels lies on the lane here.</summary>
        static bool AllLane(Vector2 p, Vector2 n, float near) => OnRoad(p, near) && OnRoad(p + n * (TieL * 0.5f), near) && OnRoad(p - n * (TieL * 0.5f), near);
        /// <summary>(round 2) A lane under the track here: under its centre or under either rail's seat (a skew crossing's pavement edge
        /// leaves one rail before the other; the flush part runs until both are clear, so no bed lies on the lane's corner).</summary>
        static bool LaneUnder(Vector2 p, Vector2 n, float near) => OnRoad(p, near) || OnRoad(p + n * RailSeatM, near) || OnRoad(p - n * RailSeatM, near);
        /// <summary>(round 2) THE BED NEVER COVERS A LANE: a bed corner that falls over a lane (a skew crossing's corner) dives under it.</summary>
        static float LaneCap(Vector2 c, float y, ref bool capped)
        {
            if (!OnRoad(c, y)) return y;
            DrawnTopY(c, y + 0.6f, out float pv);
            if (float.IsNaN(pv) || pv - 0.03f >= y) return y;
            capped = true;
            return pv - 0.03f;
        }
        public delegate float DrawnTopFn(Vector2 p, float ceiling, out float pavedY);
        /// <summary>The tile hook's: the highest drawn surface under the ceiling, and the highest PAVED one (road, walk).</summary>
        public static DrawnTopFn DrawnTopY;
        public const float PavedTolM = 0.10f;
        static float WayEps(Way w) { uint h = (uint)(w.id * 2654435761L); h ^= h >> 15; return (h % 5u) * 0.004f; }
        static Vector2 BUs(float s, float across) => new Vector2(s / BallastRepM, across / BallastRepM);

        /// <summary>Station i as this tile has drawn the world: on the drawn road (flush), or off it and how far the bed must
        /// rise to stand on the drawn ground at the rails. Outside the tile the map's pavement decides and the lift is the
        /// piece's other end's (NaN here).</summary>
        static Fx FxAt(Way w, int i)
        {
            if (fxCache.TryGetValue(i, out var f)) return f;
            var p = w.p[i]; byte st = w.st[i];
            bool mapPav = st == StEmbed || (st == StCross && (w.past == null || w.past[i] < 0f));
            if (Round3)
            {
                // (round 3) nothing lifts the track. Flush where the whole width of a crossing's panels lies on the lane; a station at a
                // tile's edge by the map, the same in both tiles
                f.lift = 0f;
                // (round 4) IN THE ROADS' PLAN (the map's: the same in every tile) the track is rails alone, flush; outside it, the bed
                f.pav = f.pavC = st == StEmbed || (st != StBridge && (InK(p) || (st == StCross && w.thru != null && w.thru[i]) || (GateClearOn && st == StCross && w.past != null && w.past[i] < 0f)));   // (MEDIANS-1222) ... and where the crossing's road is DRAWN (its lanes laid to one side of the mapped line)
                if (st != StBridge && !NearTileLine(p, out _, out _) && InTileP(p))
                {
                    // IN PAVEMENT OUTSIDE A CROSSING (a light rail in a paved median, a spur across a paved apron): pavement drawn over the
                    // bed's top, the rails within half a metre of it: the rails lie in it (heads and flangeways), there is no bed to show
                    if (!f.pav && st != StCross)
                    {
                        float bedTop = w.tor[i] - TorOverBed;
                        bool all = true;
                        for (int k = -1; k <= 1 && all; k++) all = Paved(p + w.nrm[i] * (k * RailSeatM), bedTop + 0.3f, out float py) && py > bedTop + 0.05f && py < w.tor[i] + 0.5f;
                        if (all) f.pav = f.pavC = true;
                    }
                }
                fxCache[i] = f;
                return f;
            }
            if (NearTileLine(p, out var foot, out var alongLine))
            {
                // (round 2) A STATION AT A TILE'S EDGE is drawn by two tiles, each its own piece, and a tile cannot read what its
                // neighbour draws (nor is the drawn ground cut at the tiles' line: a verge or a yard slab one tile draws runs on into
                // the next; reading it ON the line from both sides still left 31 stations apart). So both tiles give it what the MAP
                // gives: in pavement or not, and the line's own ground (the lattice and the roads' verge) for its lift. The lift a
                // tile reads off its drawn ground fades to this over the last piece before the edge.
                f.pav = mapPav;
                f.lift = f.pav ? 0f : Mathf.Max(0f, w.g[i] + SeatM + WayEps(w) - (w.tor[i] - TorOverBed));
            }
            else if (!InTileP(p))
            {
                f.pav = mapPav;
                f.lift = f.pav ? 0f : float.NaN;
            }
            else
            {
                // flush only where the MAP has the track in pavement (a crossing's band, a streetcar's lane) AND, for a crossing, the
                // drawn pavement is really under it; a dressed station keeps its bed whatever is drawn below it (PC125's rule)
                f.pav = st == StEmbed || (st == StCross && LaneUnder(p, w.nrm[i], w.tor[i] - FlushM));
                f.lift = 0f;
                if (!f.pav)
                {
                    float bed = w.tor[i] - TorOverBed, gm = float.NaN;
                    for (int k = -1; k <= 1; k++)
                    {
                        float g = DrawnSurfaceY(p + w.nrm[i] * (k * RailSeatM), bed + LiftCeilM);
                        if (!float.IsNaN(g) && (float.IsNaN(gm) || g > gm)) gm = g;
                    }
                    // (round 2) THE BED IS NEVER LIFTED ONTO A LANE: with a lane under the rails here the bed keeps PC125's height
                    f.lift = LaneUnder(p, w.nrm[i], bed) ? 0f : float.IsNaN(gm) ? float.NaN : Mathf.Max(0f, gm + SeatM + WayEps(w) - bed);
                }
            }
            fxCache[i] = f;
            return f;
        }

        /// <summary>(round 2) Within this of a tile grid line a station counts as a tile-edge station (half a station step and a little).</summary>
        public const float EdgeM = 1.6f, EdgeSeatM = 0.05f;
        /// <summary>The hook reads the drawn ground this far past its tile's edge AT the edge (CityMeshes.Rail.cs).</summary>
        public const float EdgeReadM = 24f;
        static bool NearTileLine(Vector2 p, out Vector2 foot, out Vector2 along)
        {
            float T = CityMeshes.TileSize;
            float fx = p.x - Mathf.Round(p.x / T) * T, fz = p.y - Mathf.Round(p.y / T) * T;
            foot = p; along = Vector2.up;
            if (Mathf.Abs(fx) > EdgeM && Mathf.Abs(fz) > EdgeM) return false;
            if (Mathf.Abs(fx) <= Mathf.Abs(fz)) { foot = new Vector2(p.x - fx, p.y); along = Vector2.up; }
            else { foot = new Vector2(p.x, p.y - fz); along = Vector2.right; }
            return true;
        }

        static Stn StnAt(Way w, int i, Fx f, float lift)
        {
            var s = new Stn { p = w.p[i], n = w.nrm[i], tor = w.tor[i] + lift, s = w.length * i / w.n, u = (i & 1) == 0 ? 0f : 1f,
                gl = w.gl[i], gr = w.gr[i], past = w.past != null ? w.past[i] : float.MaxValue, pav = f.pav, median = w.median != null && w.median[i], i = i };
            if (s.pav) s.tor = FlushD(s.p, w.tor[i]);
            return s;
        }

        /// <summary>Flush on the drawn road; a vertex past its edge (a skew crossing's corner) lies on whatever is drawn there.</summary>
        static float FlushD(Vector2 p, float fallback)
        {
            if (Round3 && !InTileP(p))
            {
                // (RAIL-1217) a corner past the tile's edge: the road runs on at its slope there (the edge's own height put the rail
                // under the next tile's asphalt on a grade: a piece of rail missing at the tiles' line)
                var q = new Vector2(Mathf.Clamp(p.x, tMin.x + 0.03f, tMax.x - 0.03f), Mathf.Clamp(p.y, tMin.y + 0.03f, tMax.y - 0.03f)); var v = q - p;
                if (v.sqrMagnitude < 16f) { float yq = FlushIn(q, fallback), ym = FlushIn(q + v, fallback); return yq + Mathf.Clamp(yq - ym, -0.4f, 0.4f); }
            }
            return FlushIn(p, fallback);
        }
        static float FlushIn(Vector2 p, float fallback)
        {
            float top = DrawnTopY(p, fallback + 0.6f, out float pv);
            if (!float.IsNaN(pv) && pv >= top - PavedTolM && pv > fallback - FlushReachM) return pv + FlushM;   // in the pavement (a walk too)
            if (Round3 && flushLie && (float.IsNaN(top) || top < fallback + 0.02f)) return fallback;   // (RAIL-1217) the street here is the next tile's to draw: the line's own height (FlushLine), never the ground under it
            if (Round3 && !flushLie) return fallback;   // (round 3) past the pavement's edge a flush part keeps the road's level: it does not climb onto a verge or drop into the cut
            return !float.IsNaN(top) && top > fallback - 1.0f ? top + FlushM : fallback;                       // past its edge: on what is drawn there
        }

        /// <summary>The piece from station i to i+1 with the fix. Returns its ties.</summary>
        static int FxPiece(Way w, int i)
        {
            int j = i + 1;
            var fa = FxAt(w, i); var fb = FxAt(w, j);
            float la = float.IsNaN(fa.lift) ? (float.IsNaN(fb.lift) ? 0f : fb.lift) : fa.lift;
            float lb = float.IsNaN(fb.lift) ? la : fb.lift;
            var A = StnAt(w, i, fa, la); var B = StnAt(w, j, fb, lb);
            bool panels = w.kind != KTram && w.st[i] == StCross && w.st[j] == StCross && !w.mouth[i] && !w.mouth[j];
            if (A.pav && B.pav) { FxFlush(w, A, B, panels); return 0; }
            var dir = (B.p - A.p).normalized;
            int ties;
            if (!A.pav && !B.pav) ties = FxDressed(w, A, B);
            else
            {
                // THE PAVEMENT'S EDGE falls inside the piece: flush up to it, the bed from it on
                float lo = 0f, hi = 1f;
                for (int k = 0; k < 6; k++)
                {
                    float t = (lo + hi) * 0.5f;
                    var q = Vector2.Lerp(A.p, B.p, t);
                    bool pv = InTileP(q) ? LaneUnder(q, Vector2.Lerp(A.n, B.n, t).normalized, Mathf.Lerp(w.tor[i], w.tor[j], t) - FlushM) : (t < 0.5f ? A.pav : B.pav);
                    if (pv == A.pav) lo = t; else hi = t;
                }
                float tm = A.pav ? lo : hi;   // the last point of the piece still on the pavement
                var M = new Stn { p = Vector2.Lerp(A.p, B.p, tm), n = Vector2.Lerp(A.n, B.n, tm).normalized, s = Mathf.Lerp(A.s, B.s, tm), u = Mathf.Lerp(A.u, B.u, tm),
                    gl = Mathf.Lerp(A.gl, B.gl, tm), gr = Mathf.Lerp(A.gr, B.gr, tm), past = Mathf.Min(A.past, B.past), pav = true, median = A.median && B.median, i = tm < 0.5f ? i : j };
                M.tor = FlushD(M.p, Mathf.Lerp(w.tor[i], w.tor[j], tm));
                if (A.pav) { if (tm > 0.02f) FxFlush(w, A, M, panels); ties = FxDressed(w, M, B); }
                else { ties = FxDressed(w, A, M); if (tm < 0.98f) FxFlush(w, M, B, panels); }
            }
            // where the dress ends with nothing drawn after it, the bed slopes down to the ground
            if (!A.pav && (i == 0 ? OpenEnd(w, 0) : w.st[i - 1] == StNone)) FxCap(w, A, -dir);
            if (!B.pav && (j == w.n ? OpenEnd(w, 1) : w.st[j + 1] == StNone)) FxCap(w, B, dir);
            return ties;
        }

        /// <summary>Flush on the drawn road from A to B: a crossing's panels, heads and flangeways, or the heads and flangeways
        /// alone (a junction mouth, a streetcar's lane).</summary>
        static void FxFlush(Way w, Stn A, Stn B, bool panels)
        {
            if (!Round3) { FlushPiece(w, A, B, panels); return; }
            // (RAIL-1217) a metre at a time, each read off the drawn road: over a 3 m chord the asphalt stood over the rail at a
            // slab's edge or a crest (a piece of rail missing). Each tile lays what lies in its own square
            int m = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(A.p, B.p) / 1f)); var P0 = A; P0.tor = FlushLine(w, A.s);
            if (panels && DeckFloor != null && InTileP((A.p + B.p) * 0.5f))
            {
                // an underlay 0.42 m down, 0.7 m past the panels' ends and 0.4 m past their sides: on a skew road the corner between the panels'
                // square end and the stone's slanted edge was open to the sky
                Vector2 al = (B.p - A.p).normalized * 0.7f; float hu = TieL * 0.5f + 0.4f, yu = Mathf.Min(A.tor, B.tor) - 0.42f;
                if (InTileP(A.p - al + A.n * hu) && InTileP(B.p + al + B.n * hu) && InTileP(B.p + al - B.n * hu) && InTileP(A.p - al - A.n * hu))
                    DeckFloor(W3(A.p - al + A.n * hu, yu), W3(B.p + al + B.n * hu, yu), W3(B.p + al - B.n * hu, yu), W3(A.p - al - A.n * hu, yu));
            }
            for (int k = 1; k <= m; k++)
            {
                var P1 = B;
                if (k < m)
                {
                    float t = k / (float)m;
                    P1 = new Stn { p = Vector2.Lerp(A.p, B.p, t), n = Vector2.Lerp(A.n, B.n, t).normalized, s = Mathf.Lerp(A.s, B.s, t), u = Mathf.Lerp(A.u, B.u, t), gl = A.gl, gr = A.gr, past = A.past, pav = true, median = A.median, i = t < 0.5f ? A.i : B.i, tor = Mathf.Lerp(A.tor, B.tor, t) };
                }
                P1.tor = FlushLine(w, P1.s);
                if (InTileP((P0.p + P1.p) * 0.5f)) { FlushPiece(w, P0, P1, panels); if (panels) { PanelKerbs(P0, P1); PanelFloor(P0, P1); } }
                P0 = P1;
            }
        }

        static float LineTor(Way w, float s, out Vector2 p)
        {
            float f = Mathf.Clamp(s / w.length * w.n, 0f, w.n); int i = Mathf.Min(w.n - 1, (int)f); f -= i;
            p = Vector2.Lerp(w.p[i], w.p[i + 1], f); return Mathf.Lerp(w.tor[i], w.tor[i + 1], f);
        }
        static bool FlushOk(Vector2 p, float near, out float y)
        {
            y = 0f; if (!InTileP(p)) return false;
            float top = DrawnTopY(p, near + 0.6f, out float pv);
            if (float.IsNaN(pv) || pv < top - PavedTolM || Mathf.Abs(pv - near) > 0.5f) return false;
            y = pv + FlushM; return true;
        }
        /// <summary>(RAIL-1217) The rail's height in a street at arc position s: the drawn street there. Near a tile's edge a piece of the street
        /// may be the NEXT tile's to draw (a road's piece belongs to the tile its middle stands in) and this tile sees only the ground
        /// under it: the rails lay 5 to 40 cm under that asphalt, the missing piece of the owner's slide 24. There the line's own height
        /// with the nearest drawn street's difference from it.</summary>
        static float FlushLine(Way w, float s)
        {
            float lt = LineTor(w, s, out var p);
            if (FlushOk(p, lt, out float y)) return y;
            for (int k = 1; k <= 14; k++)
                for (int d = -1; d <= 1; d += 2)
                {
                    float s2 = s + d * k; if (s2 < 0f || s2 > w.length) continue;
                    float l2 = LineTor(w, s2, out var q);
                    if (FlushOk(q, l2, out y)) return lt + (y - l2) + 0.004f;
                }
            return lt;
        }

        /// <summary>(RAIL-1217) Where an island, a walk or a verge stands over the crossing beside its panels, a low concrete face closes its cut
        /// edge: the panels run on through it at the rails' level.</summary>
        static void PanelKerbs(Stn A, Stn B)
        {
            const float h = TieL * 0.5f;
            for (int side = 0; side < 2; side++)
            {
                float sg = side == 0 ? 1f : -1f;
                Vector2 a = A.p + A.n * (sg * h), b = B.p + B.n * (sg * h);
                float ya = FlushD(a, A.tor), yb = FlushD(b, B.tor);
                float ta = DrawnTopY(a + A.n * (sg * 0.06f), ya + 0.6f, out _), tb = DrawnTopY(b + B.n * (sg * 0.06f), yb + 0.6f, out _);
                if (float.IsNaN(ta) || ta < ya) ta = ya; if (float.IsNaN(tb) || tb < yb) tb = yb;
                if (ta - ya < 0.03f && tb - yb < 0.03f) continue;
                Quad(P(a, ya - 0.03f), P(b, yb - 0.03f), P(b, tb), P(a, ta), new Vector3(-A.n.x * sg, 0f, -A.n.y * sg), R(UvPanel, A.u, 0f), R(UvPanel, B.u, 0f), R(UvPanel, B.u, 0.15f), R(UvPanel, A.u, 0.15f));
            }
        }

        /// <summary>Tools (RAIL-1217): how the streetcar's rails lie, metre by metre, as the tiles draw their street.</summary>
        public static bool TramProbe; public static float TramLaneM, TramOutM, TramBedM;
        public static readonly List<(Way w, Vector2 p, string why)> TramOut = new List<(Way w, Vector2 p, string why)>();
        public static bool OpenEndT(Way w, int end) => OpenEnd(w, end);
        static void TramSample(Way w, Stn A, Stn B)
        {
            float L = Vector2.Distance(A.p, B.p); Vector2 c = (A.p + B.p) * 0.5f, n = ((A.n + B.n) * 0.5f).normalized; float y = 0.5f * (A.tor + B.tor); string why = null;
            if (!InTileP(c)) return;
            for (int s = -1; s <= 1 && why == null; s += 2)
            {
                var q = c + n * (s * (Gauge * 0.5f + HeadW * 0.5f)); float top = DrawnTopY(q, y + 0.6f, out float pv);
                if (float.IsNaN(pv)) why = "no pavement under a rail"; else if (top > pv + 0.04f) why = "something raised over the lane"; else if (pv + FlushM > y + 0.06f || pv < y - 0.12f) why = "off the road's level";
            }
            if (why == null) TramLaneM += L; else { TramOutM += L; if (TramOut.Count < 4000) TramOut.Add((w, c, why)); }
        }

        /// <summary>(RAIL-1217) What a wheel finds under the panels where no street is drawn (through an island, past the road's edge): a floor
        /// 4 cm under them, so under the asphalt wherever there is asphalt.</summary>
        static void PanelFloor(Stn A, Stn B)
        {
            if (DeckFloor == null) return;
            const float h = TieL * 0.5f, dn = FlushM + 0.04f;
            Vector2 al = A.p + A.n * h, ar = A.p - A.n * h, bl = B.p + B.n * h, br = B.p - B.n * h;
            DeckFloor(W3(al, FlushD(al, A.tor) - dn), W3(bl, FlushD(bl, B.tor) - dn), W3(br, FlushD(br, B.tor) - dn), W3(ar, FlushD(ar, A.tor) - dn));
        }

        static void FlushPiece(Way w, Stn A, Stn B, bool panels)
        {
            if (TramProbe && w.kind == KTram) TramSample(w, A, B);
            float[] cut = panels ? CutPanels : CutHeads;
            for (int k = 0; k + 1 < cut.Length; k++)
            {
                Rect uv;
                bool head;
                if (panels) { head = k == 1 || k == 5; uv = head ? UvHead : (k == 2 || k == 4) ? UvTie : UvPanel; }
                else { if (k == 2) continue; head = k == 0 || k == 4; uv = head ? UvHeadLane : UvTie; }
                Vector2 a0 = A.p + A.n * cut[k], a1 = A.p + A.n * cut[k + 1], b0 = B.p + B.n * cut[k], b1 = B.p + B.n * cut[k + 1];
                float ya0 = FlushD(a0, A.tor), ya1 = FlushD(a1, A.tor), yb0 = FlushD(b0, B.tor), yb1 = FlushD(b1, B.tor);
                if (head)
                {
                    // (round 6) no flat strip for the head: the rail itself runs on through the pavement (RailSection below)
                    if (AirProbe != null) { Air(PHead, k, a0, ya0 - FlushM, w, A.i); Air(PHead, k, b0, yb0 - FlushM, w, B.i); }
                    continue;
                }
                float v1 = panels && k != 2 && k != 4 ? Mathf.Clamp01((cut[k] - cut[k + 1]) / 2.6f) : 1f;
                Quad(P(a0, ya0), P(b0, yb0), P(b1, yb1), P(a1, ya1), Vector3.up, R(uv, A.u, 0f), R(uv, B.u, 0f), R(uv, B.u, v1), R(uv, A.u, v1));
                if (AirProbe != null)
                {
                    if (panels && k == 0) { Air(PPanel, 0, a0, ya0 - FlushM, w, A.i); Air(PPanel, 0, b0, yb0 - FlushM, w, B.i); }
                    else if (panels && k == cut.Length - 2) { Air(PPanel, 1, a1, ya1 - FlushM, w, A.i); Air(PPanel, 1, b1, yb1 - FlushM, w, B.i); }
                }
            }
            RailSection(A, B, true);
        }

        /// <summary>(RAIL-1215 round 6, the owner: "why do the rails become paper thin? they should just maintain size and go through
        /// the roads, islands, etc") THE RAIL IS ONE SECTION from end to end of its way: the head (<see cref="HeadW"/>) and its two
        /// sides down <see cref="RailH"/>, on the rail-top line. The same piece on the stone and through every road, slab, island,
        /// kerb, walk and crossing panel; no flat strip and no other rail geometry anywhere. Where a surface stands at the rail's top
        /// the body is inside it and only the top shows; where the surface is lower more of the same rail shows. `flush`: the piece
        /// lies on the drawn road, its top <see cref="FlushM"/> over the pavement at each edge (the top line the strip had).</summary>
        static void RailSection(Stn A, Stn B, bool flush)
        {
            bool fa = flush || A.pav, fb = flush || B.pav;
            for (int side = 0; side < 2; side++)
            {
                float sg = side == 0 ? 1f : -1f, cIn = Gauge * 0.5f, cOut = Gauge * 0.5f + HeadW;
                Vector2 ai = A.p + A.n * (sg * cIn), ao = A.p + A.n * (sg * cOut), bi = B.p + B.n * (sg * cIn), bo = B.p + B.n * (sg * cOut);
                float yai = fa ? FlushD(ai, A.tor) : A.tor, yao = fa ? FlushD(ao, A.tor) : A.tor, ybi = fb ? FlushD(bi, B.tor) : B.tor, ybo = fb ? FlushD(bo, B.tor) : B.tor;
                if (Round3 && flushLie && fa && fb)
                {
                    // (RAIL-1217) a streetcar's rail in its lane: dark iron with the wheel's bright band down the middle of the head (all bright it read as lane paint, all dark as a tar line)
                    Vector3 pai = P(ai, yai), pbi = P(bi, ybi), pbo = P(bo, ybo), pao = P(ao, yao);
                    for (int k = 0; k < 3; k++)
                    {
                        float f0 = k == 0 ? 0f : k == 1 ? 0.28f : 0.72f, f1 = k == 0 ? 0.28f : k == 1 ? 0.72f : 1f; var hd = k == 1 ? UvHead : UvHeadLane;
                        Quad(Vector3.Lerp(pai, pao, f0), Vector3.Lerp(pbi, pbo, f0), Vector3.Lerp(pbi, pbo, f1), Vector3.Lerp(pai, pao, f1), Vector3.up, R(hd, 0f, 0f), R(hd, 1f, 0f), R(hd, 1f, 1f), R(hd, 0f, 1f));
                    }
                }
                else Quad(P(ai, yai), P(bi, ybi), P(bo, ybo), P(ao, yao), Vector3.up, R(UvHead, 0f, 0f), R(UvHead, 1f, 0f), R(UvHead, 1f, 1f), R(UvHead, 0f, 1f));
                var nIn = new Vector3(-A.n.x * sg, 0f, -A.n.y * sg);
                Quad(P(ai, yai), P(bi, ybi), P(bi, ybi - RailH), P(ai, yai - RailH), nIn, R(UvHeadLane, 0f, 0f), R(UvHeadLane, 1f, 0f), R(UvHeadLane, 1f, 1f), R(UvHeadLane, 0f, 1f));
                Quad(P(ao, yao), P(bo, ybo), P(bo, ybo - RailH), P(ao, yao - RailH), -nIn, R(UvHeadLane, 0f, 0f), R(UvHeadLane, 1f, 0f), R(UvHeadLane, 1f, 1f), R(UvHeadLane, 0f, 1f));
            }
        }

        /// <summary>The bed's half width on one side: <see cref="BedHalf"/>, narrower where a drawn lane lies under its edge.</summary>
        static float HalfW(Stn S, float sg, float y)
        {
            if (S.pav || !OnRoad(S.p + S.n * (sg * BedHalf), y)) return BedHalf;
            return OnRoad(S.p + S.n * (sg * 1.3f), y) ? 0.95f : 1.3f;
        }

        /// <summary>A shoulder's toe: 1 : SlopeRun down from the bed's edge to the ground DRAWN under the toe and 0.1 m into
        /// it; never on a drawn lane (the slope steepens instead). Without a drawn surface there (past the tile's edge) the
        /// line's own ground beside the bed, as before.</summary>
        static void Toe(Stn S, float sg, float hw, float y, out Vector2 foot, out float yFoot)
        {
            float h = Mathf.Clamp(y - ((sg > 0f ? S.gl : S.gr) - 0.1f), 0.05f, ShoulderMaxM), r = hw + h * SlopeRun;
            for (int it = 0; it < 3; it++)
            {
                float g = DrawnSurfaceY(S.p + S.n * (sg * r), y + 0.3f);
                if (float.IsNaN(g)) break;
                h = Mathf.Clamp(y - (g - 0.1f), 0.05f, ShoulderMaxM); r = hw + h * SlopeRun;
            }
            if (S.past < 1e6f) r = Mathf.Min(r, Mathf.Max(hw + 0.1f, S.past - 0.2f));
            for (int it = 0; it < 3 && r > hw + 0.11f && OnRoad(S.p + S.n * (sg * r), y - h); it++) r = hw + 0.1f + (r - hw - 0.1f) * 0.5f;
            foot = S.p + S.n * (sg * r);
            yFoot = y - h;
            float gf = DrawnSurfaceY(foot, y + 0.3f);
            if (!float.IsNaN(gf)) yFoot = Mathf.Min(y - 0.05f, gf - 0.1f);
        }

        /// <summary>Off the pavement from A to B: the bed's top, its shoulders (or a median's kerbs) down into the drawn
        /// ground, the ties and the two rails. An end on the pavement's edge starts at the road's height, under its surface.</summary>
        static int FxDressed(Way w, Stn A, Stn B)
        {
            if (TramProbe && w.kind == KTram) TramBedM += Vector2.Distance(A.p, B.p);
            float ya = A.tor - TorOverBed, yb = B.tor - TorOverBed;
            float aHL = HalfW(A, 1f, ya), aHR = HalfW(A, -1f, ya), bHL = HalfW(B, 1f, yb), bHR = HalfW(B, -1f, yb);
            bool capped = false;
            float yaL = LaneCap(A.p + A.n * aHL, ya, ref capped), ybL = LaneCap(B.p + B.n * bHL, yb, ref capped), ybR = LaneCap(B.p - B.n * bHR, yb, ref capped), yaR = LaneCap(A.p - A.n * aHR, ya, ref capped);
            T = Tb;
            Quad(P(A.p + A.n * aHL, yaL), P(B.p + B.n * bHL, ybL), P(B.p - B.n * bHR, ybR), P(A.p - A.n * aHR, yaR), Vector3.up,
                 BUs(A.s, aHL), BUs(B.s, bHL), BUs(B.s, -bHR), BUs(A.s, -aHR));
            T = T0;
            if (AirProbe != null)
                for (int k = -1; k <= 1; k++) { if (!A.pav) Air(PSeat, k, A.p + A.n * (k * RailSeatM), ya, w, A.i); if (!B.pav) Air(PSeat, k, B.p + B.n * (k * RailSeatM), yb, w, B.i); }
            bool kerbs = A.median && B.median;
            Vector2 ftAL = A.p, ftBL = B.p, ftAR = A.p, ftBR = B.p;
            for (int side = 0; side < 2; side++)
            {
                float sg = side == 0 ? 1f : -1f, ha = side == 0 ? aHL : aHR, hb = side == 0 ? bHL : bHR;
                Vector2 aE = A.p + A.n * (sg * ha), bE = B.p + B.n * (sg * hb);
                if (kerbs)
                {
                    // a median bed: a concrete kerb each side, its outer face down into the ground drawn at its foot
                    Vector2 ao = A.p + A.n * (sg * (ha + KerbW)), bo = B.p + B.n * (sg * (hb + KerbW));
                    var outw = new Vector3(A.n.x * sg, 0f, A.n.y * sg);
                    float ga = DrawnSurfaceY(ao, ya + KerbH + 0.3f), gb = DrawnSurfaceY(bo, yb + KerbH + 0.3f);
                    float fa = Mathf.Min(ya, (float.IsNaN(ga) ? (side == 0 ? A.gl : A.gr) : ga) - 0.1f), fb = Mathf.Min(yb, (float.IsNaN(gb) ? (side == 0 ? B.gl : B.gr) : gb) - 0.1f);
                    Quad(P(aE, ya), P(bE, yb), P(bE, yb + KerbH), P(aE, ya + KerbH), -outw, R(UvPanel, A.u, 0f), R(UvPanel, B.u, 0f), R(UvPanel, B.u, 1f), R(UvPanel, A.u, 1f));
                    Quad(P(aE, ya + KerbH), P(bE, yb + KerbH), P(bo, yb + KerbH), P(ao, ya + KerbH), Vector3.up, R(UvPanel, A.u, 0f), R(UvPanel, B.u, 0f), R(UvPanel, B.u, 1f), R(UvPanel, A.u, 1f));
                    Quad(P(ao, ya + KerbH), P(bo, yb + KerbH), P(bo, fb), P(ao, fa), outw, R(UvPanel, A.u, 0f), R(UvPanel, B.u, 0f), R(UvPanel, B.u, 1f), R(UvPanel, A.u, 1f));
                    if (side == 0) { ftAL = ao; ftBL = bo; } else { ftAR = ao; ftBR = bo; }
                    if (!A.pav) { Air(PKerb, side, ao, fa, w, A.i); Air(PEdge, side, aE, ya, w, A.i); }
                    if (!B.pav) { Air(PKerb, side, bo, fb, w, B.i); Air(PEdge, side, bE, yb, w, B.i); }
                    continue;
                }
                Toe(A, sg, ha, ya, out var aF, out float yaF); Toe(B, sg, hb, yb, out var bF, out float ybF);
                T = Tb;
                Quad(P(aE, side == 0 ? yaL : yaR), P(bE, side == 0 ? ybL : ybR), P(bF, Mathf.Min(ybF, side == 0 ? ybL : ybR)), P(aF, Mathf.Min(yaF, side == 0 ? yaL : yaR)), new Vector3(A.n.x * sg, 1f, A.n.y * sg),
                     BUs(A.s, ha), BUs(B.s, hb), BUs(B.s, hb + Vector2.Distance(bE, bF) + (yb - ybF) * 0.5f), BUs(A.s, ha + Vector2.Distance(aE, aF) + (ya - yaF) * 0.5f));
                T = T0;
                if (side == 0) { ftAL = aF; ftBL = bF; } else { ftAR = aF; ftBR = bF; }
                if (!A.pav) { Air(PToe, side, aF, yaF, w, A.i); Air(PEdge, side, aE, ya, w, A.i); }
                if (!B.pav) { Air(PToe, side, bF, ybF, w, B.i); Air(PEdge, side, bE, yb, w, B.i); }
            }
            FootAdd(A.p, B.p, ftAL, ftBL, ftAR, ftBR);
            // the ties
            int c = 0;
            int k0 = Mathf.CeilToInt(A.s / TieM), k1 = Mathf.CeilToInt(B.s / TieM) - 1;
            for (int k = k0; k <= k1; k++)
            {
                float t = (k * TieM - A.s) / Mathf.Max(1e-4f, B.s - A.s);
                var p = Vector2.Lerp(A.p, B.p, t);
                var n = Vector2.Lerp(A.n, B.n, t).normalized;
                var u = new Vector2(n.y, -n.x);
                float y = Mathf.Lerp(ya, yb, t) + TieH;
                float tl = Mathf.Min(TieL * 0.5f, Mathf.Lerp(aHL, bHL, t) - 0.05f), tr = Mathf.Min(TieL * 0.5f, Mathf.Lerp(aHR, bHR, t) - 0.05f);
                if (capped && (OnRoad(p + n * tl, y) || OnRoad(p - n * tr, y) || OnRoad(p, y))) continue;   // no tie on a lane
                float v0 = ((k * 7) % 5) * 0.2f;
                Quad(P(p + n * tl - u * (TieW * 0.5f), y), P(p + n * tl + u * (TieW * 0.5f), y), P(p - n * tr + u * (TieW * 0.5f), y), P(p - n * tr - u * (TieW * 0.5f), y), Vector3.up,
                     R(UvTie, 0f, v0), R(UvTie, 0f, v0 + 0.2f), R(UvTie, 1f, v0 + 0.2f), R(UvTie, 1f, v0));
                c++;
            }
            // the rails: the one section (RailSection), the same piece that runs on through the pavement
            RailSection(A, B, false);
            return c;
        }

        /// <summary>The bed's end where nothing is drawn after it (a fault's gap, a way that ends): its top slopes down along
        /// the line, 1 : SlopeRun, into the drawn ground, and meets each shoulder in a corner. `along` points away from the bed.</summary>
        static void FxCap(Way w, Stn S, Vector2 along)
        {
            float y = S.tor - TorOverBed;
            float hl = HalfW(S, 1f, y), hr = HalfW(S, -1f, y);
            Vector2 eL = S.p + S.n * hl, eR = S.p - S.n * hr;
            float h = Mathf.Clamp(y - (Mathf.Min(S.gl, S.gr) - 0.1f), 0.05f, ShoulderMaxM), r = h * SlopeRun;
            for (int it = 0; it < 3; it++)
            {
                float g = DrawnSurfaceY(S.p + along * r, y + 0.3f);
                if (float.IsNaN(g)) break;
                h = Mathf.Clamp(y - (g - 0.1f), 0.05f, ShoulderMaxM); r = h * SlopeRun;
            }
            for (int it = 0; it < 3 && r > 0.11f && OnRoad(S.p + along * r, y - h); it++) r = 0.1f + (r - 0.1f) * 0.5f;
            Vector2 fL = eL + along * r, fR = eR + along * r;
            float gl = DrawnSurfaceY(fL, y + 0.3f), gr = DrawnSurfaceY(fR, y + 0.3f);
            float yL = float.IsNaN(gl) ? y - h : Mathf.Min(y - 0.05f, gl - 0.1f), yR = float.IsNaN(gr) ? y - h : Mathf.Min(y - 0.05f, gr - 0.1f);
            T = Tb;
            Quad(P(eL, y), P(eR, y), P(fR, yR), P(fL, yL), new Vector3(along.x, 1f, along.y), BUs(S.s, hl), BUs(S.s, -hr), BUs(S.s + r, -hr), BUs(S.s + r, hl));
            if (!S.median)
            {
                Toe(S, 1f, hl, y, out var tL, out float ytL); Toe(S, -1f, hr, y, out var tR, out float ytR);
                Quad(P(eL, y), P(fL, yL), P(tL, ytL), P(eL, y), new Vector3(along.x + S.n.x, 1f, along.y + S.n.y), BUs(S.s, hl), BUs(S.s + r, hl), BUs(S.s, hl + r), BUs(S.s, hl));
                Quad(P(eR, y), P(fR, yR), P(tR, ytR), P(eR, y), new Vector3(along.x - S.n.x, 1f, along.y - S.n.y), BUs(S.s, -hr), BUs(S.s + r, -hr), BUs(S.s, -hr - r), BUs(S.s, -hr));
            }
            T = T0;
            FootAdd(S.p, S.p + along * r, eL, fL, eR, fR);
            Air(PToe, 2, fL, yL, w, S.i); Air(PToe, 3, fR, yR, w, S.i);
        }

        // ---- (round 3) THE GROUND COMES TO THE TRACK ---------------------------------------------------------
        // The rail top is the solver's one smooth line. Here: the bed is 0.35 m of ballast with short shoulders on a FORMATION at the
        // foot of the ballast; where the drawn ground stands over the formation the tile's ground, walks, medians, kerbs and banks
        // are cut out of the formation's corridor and an earth slope runs back up to the ground (a CUT); where it lies below, earth
        // runs down to it (a FILL). The earth is the tile's own ground (its grass or paving), with its collider.
        struct Plan { public Way w; public Stn A, B; public bool flush, panels, capA, capB, wallA, wallB, earthOnly; public Vector2 dir; public int ext, pc; }
        struct Ext { public float rL, yL, rR, yR, fL, fR, lvL, lvR; public bool hardL, hardR, nbL, nbR; public byte kL, kR; }   // lv: the floor's level; k: 0 the ground is left alone, 1 a fill, 2 a cut to the stone's top;   // f: how far out the formation's floor runs on that side
        static readonly List<Plan> plans = new List<Plan>(512);
        static readonly List<Ext> exts = new List<Ext>(1024);
        static readonly List<Band> bands = new List<Band>(512);
        /// <summary>(RAIL-1217) The panels' own plan through a crossing: whatever stands over the rails there (a kerb, an island's nose, a
        /// walk) is cut out of it, the road's edge strip too (the tile hook's CutThrough).</summary>
        static readonly List<Band> thruBands = new List<Band>(128);
        public static System.Action<List<Band>> CutThrough;
        static bool Raised(Stn A, Stn B)
        {
            for (int k = 0; k <= 4; k++)
            {
                float t = k * 0.25f; Vector2 c = Vector2.Lerp(A.p, B.p, t), n = Vector2.Lerp(A.n, B.n, t); float y = Mathf.Lerp(A.tor, B.tor, t);
                for (int q = -2; q <= 2; q++)
                {
                    float top = DrawnTopY(c + n * (q * 0.6f), y + 0.6f, out float pv);
                    if (q == 0 && InTileP(c) && (float.IsNaN(pv) || pv < y - 0.15f) && !NearTileLine(c, out _, out _)) return true;   // no street under the rails: the panels are the crossing
                    if (!float.IsNaN(top) && top > y + 0.03f && (float.IsNaN(pv) || pv < top - 0.02f)) return true;
                }
            }
            return false;
        }
        static void PlanFlush(Way w, Stn A, Stn B, bool panels)
        {
            if (w.kind != KTram && w.st[A.i] == StCross && w.st[B.i] == StCross)
            {
                bool raised = Raised(A, B);
                if (raised) panels = true;
                if (raised || panels) { const float h = TieL * 0.5f; thruBands.Add(new Band { a = A.p + A.n * h, b = B.p + B.n * h, c = B.p - B.n * h, d = A.p - A.n * h, y = Mathf.Min(A.tor, B.tor) - FlushM + 0.02f }); }
            }
            plans.Add(new Plan { w = w, A = A, B = B, flush = true, panels = panels });
        }
        /// <summary>A streetcar's rails lie on whatever its street is drawn as (a deck, a slab the map has no road at): as round 2.</summary>
        static bool flushLie;
        /// <summary>Planning a piece the NEXT tile lays (its middle stands outside this tile) whose corridor reaches in: its band alone.</summary>
        static bool planBandOnly;
        /// <summary>(GROUND 12-31) The tile's square grown by the roads it draws whole (CityMeshes.OlGrown).</summary>
        public static Vector2 GrownLo, GrownHi;
        const float ShoulderRun = BedRise * SlopeRun;

        /// <summary>One side of the formation at a station: how far out the earth runs and its height there. hard: pavement (a walk, a
        /// yard's slab, a lane) lies at the formation's edge: no earth on it, the ballast's shoulder stands on it.</summary>
        static bool sideMet;   // the side just worked out ends half way to the track beside it (its earth meets the other's there)
        static void EarthSide(Way self, Vector2 p, Vector2 d, float F, out float r, out float y, out bool hard, out float f, out float lv, out byte kind)
        {
            sideMet = false;
            EarthSide0(p, d, F, out r, out y, out hard, out f, out lv, out kind);
            if (kind == 0) return;
            // another track beside this one: within the group's reach the two sides meet half way; farther off each keeps its own slope,
            // cut off short of the other's formation
            float nd = NeighbourTrack(self, p, d, r + FormHalf + 1f, out float tor2);
            if (nd < float.MaxValue)
            {
                float lim = nd < GroupM + 0.5f ? Mathf.Max(1f, nd * 0.5f) : nd - FormHalf;
                sideMet = lim < r;
                if (lim < r && kind == 1 && nd < GroupM + 0.5f)
                {
                    // (RAIL-1217) two banks meet half way at ONE height, whatever the two tracks' levels; beside a track that is on no bank this
                    // one comes down to the ground there (a toe stood up to 1.8 m over it)
                    float F2 = tor2 - TorOverBed - BedRise, gm = DrawnSurfaceY(p + d * lim, F + 0.3f);
                    y = !float.IsNaN(gm) && F2 <= gm + 0.05f ? Mathf.Min(F, gm) : 0.5f * (F + F2);
                    f = Mathf.Min(Mathf.Min(f, lim), Mathf.Max(BedHalf + 0.1f, lim - Mathf.Abs(F - y) * EarthRun));
                    r = lim;
                }
                else if (lim < r)
                {
                    f = Mathf.Min(f, lim);
                    float room = Mathf.Max(0f, lim - f) / EarthRun;
                    y = Mathf.Clamp(y, lv - room, lv + room);
                    r = lim;
                }
            }
        }

        const float TrackCell = 8f, NeighbourReachM = 12f;
        /// <summary>OFF (12-15 10:25): cutting a yard's or a lot's paved slab (a driving-surface slot) down to a formation standing under it
        /// opened trenches through paved yards and, where a road's own slab lay within the slope's reach, a hole in that road (seen at
        /// -107, 6643). No driving surface is cut: where the line runs under a slab the bed is under it (the census lists those). The
        /// slab should be graded to the track by the code that draws it (open, see HANDOFF RAIL-1215 round 3).</summary>
        public const bool YardCutOn = false;
        static readonly Dictionary<long, List<(Way w, int i)>> trackGrid = new Dictionary<long, List<(Way w, int i)>>();
        static long TrackKey(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;
        /// <summary>Every drawn piece of track within 40 m of the tile, by 8 m cell (the tile being built).</summary>
        static void BuildTrackGrid(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Vector2 min, Vector2 max)
        {
            foreach (var l in trackGrid.Values) l.Clear();
            const float m = 40f;
            foreach (var w in ways)
            {
                if (!w.Drawn || w.tunnel) continue;
                if (w.max.x < min.x - m || w.max.y < min.y - m || w.min.x > max.x + m || w.min.y > max.y + m) continue;
                Solve(map, trims, bld, w);
                for (int i = 0; i < w.n; i++)
                {
                    if (w.st[i] == StNone || w.st[i + 1] == StNone || DeckPiece(w, i)) continue;
                    Vector2 a = w.p[i], b = w.p[i + 1];
                    if (Mathf.Max(a.x, b.x) < min.x - m || Mathf.Max(a.y, b.y) < min.y - m || Mathf.Min(a.x, b.x) > max.x + m || Mathf.Min(a.y, b.y) > max.y + m) continue;
                    for (int cx = Mathf.FloorToInt(Mathf.Min(a.x, b.x) / TrackCell); cx <= Mathf.FloorToInt(Mathf.Max(a.x, b.x) / TrackCell); cx++)
                        for (int cz = Mathf.FloorToInt(Mathf.Min(a.y, b.y) / TrackCell); cz <= Mathf.FloorToInt(Mathf.Max(a.y, b.y) / TrackCell); cz++)
                        {
                            long k = TrackKey(cx, cz);
                            if (!trackGrid.TryGetValue(k, out var l)) trackGrid[k] = l = new List<(Way w, int i)>(8);
                            l.Add((w, i));
                        }
                }
            }
        }

        /// <summary>How far from p along d (a unit vector across the track) the nearest OTHER way's centre line lies, within reach.</summary>
        static float NeighbourTrack(Way self, Vector2 p, Vector2 d, float reach, out float tor)
        {
            float best = float.MaxValue; tor = 0f;
            long lastKey = long.MinValue;
            for (float t = 0f; t <= reach + TrackCell * 0.5f; t += TrackCell * 0.5f)
            {
                var q = p + d * Mathf.Min(t, reach);
                long k = TrackKey(Mathf.FloorToInt(q.x / TrackCell), Mathf.FloorToInt(q.y / TrackCell));
                if (k == lastKey || !trackGrid.TryGetValue(k, out var l)) { lastKey = k; continue; }
                lastKey = k;
                foreach (var (w, i) in l)
                {
                    if (w == self) continue;
                    Vector2 a = w.p[i], e = w.p[i + 1] - a;
                    float den = d.x * e.y - d.y * e.x;
                    if (Mathf.Abs(den) < 1e-6f) continue;
                    Vector2 ap = a - p;
                    float tt = (ap.x * e.y - ap.y * e.x) / den, u = (ap.x * d.y - ap.y * d.x) / den;
                    float past = WallsOn ? Mathf.Max(0.02f, 0.6f / Mathf.Max(0.1f, e.magnitude)) : 0.02f;   // (MEDIANS-1222) at a bridge the bed beside this one ends a hand's breadth earlier: without a little reach past its end this side was laid as a bank through it (N Tryon, 4918, 11055)
                    if (u < -past || u > 1f + past || tt < 0.3f || tt > reach) continue;
                    if (tt < best) { best = tt; tor = Mathf.Lerp(w.tor[i], w.tor[i + 1], Mathf.Clamp01(u)); }
                }
            }
            return best;
        }

        /// <summary>(MEDIANS-1222) The track beds near a tile, for a median laid round them before the track itself: gather them, then ask what the
        /// first bed across a line is (p along the unit vector d): its distance and its stone's top.</summary>
        public static bool BedsGather(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Vector2 min, Vector2 max) { if (!On || !Round3 || map == null) return false; Load(); if (ways.Length == 0) return false; BuildTrackGrid(map, trims, bld, min, max); return true; }
        public static bool BedAcross(Vector2 p, Vector2 d, float reach, out float at, out float top) { at = NeighbourTrack(null, p, d, reach, out float tor); top = tor - TorOverBed; return at <= reach; }

        /// <summary>(RAIL-1215 round 5, the owner's photos of real crossings) THE EARTHWORK AIMS AT THE STONE'S TOP (rail top - 0.20), not at
        /// the formation's floor (rail top - 0.55): nobody digs a trench beside a track. One side of one station:
        /// kind 2, the ground stands over the stone's top: it is lowered to the stone's top over the bed and its shoulders (the floor,
        ///   3 cm under the stone's top, out to the shoulder's foot) and runs back up to the natural ground on the slope;
        /// kind 0, the ground lies between the stone's top and 0.35 m under it: left alone; the bed stands as its low bank of stone
        ///   (r = the shoulder's foot, y = the ground there);
        /// kind 1, the ground lies lower: a fill, as before (the formation's floor at F, a slope down to the ground).
        /// Pavement at the bed's edge (hard): nothing is laid on it; where it stands over the stone's top, a face up to it.</summary>
        static void EarthSide0(Vector2 p, Vector2 d, float F, out float r, out float y, out bool hard, out float f, out float lv, out byte kind)
        {
            float S = F + BedRise, sh = BedHalf + ShoulderRun;
            r = sh; y = F; hard = false; f = 0f; lv = F; kind = 0;
            // (RAIL-1217) the ground over a deep cut is read without the decks over it, and as high as it stands
            float CutTop(Vector2 q, out float qv)
            {
                float t = DrawnTopY(q, S + 1.2f, out qv), h = GroundTopY != null ? GroundTopY(q, S + CutDeepM) : float.NaN;
                return float.IsNaN(t) || (!float.IsNaN(h) && h > t) ? h : t;
            }
            float g = CutTop(p + d * (sh + 0.15f), out float pv);
            if (float.IsNaN(g)) return;
            y = Mathf.Min(g, S - 0.03f);
            if (!float.IsNaN(pv) && pv >= g - PavedTolM)
            {
                hard = true;
                if (g > S + 0.03f) { kind = 2; f = sh - 0.3f; lv = S - 0.03f; y = g - FlushM; }
                return;
            }
            if (g < F - 0.03f)
            {
                kind = 1; f = FormHalf; lv = F;
                float h = F - g, x = h * EarthRun;
                for (int it = 0; it < 3; it++)
                {
                    float gg = DrawnSurfaceY(p + d * (FormHalf + x), F + 0.3f);
                    if (float.IsNaN(gg)) break;
                    h = Mathf.Clamp(F - gg, 0.03f, ShoulderMaxM); x = h * EarthRun;
                }
                for (int it = 0; it < 4 && x > 0.2f && EarthOnRoad(p + d * (FormHalf + x), F - h); it++) x *= 0.5f;
                r = FormHalf + x; y = F - h;
                float gf = DrawnSurfaceY(p + d * r, F + 0.3f);
                if (!float.IsNaN(gf)) y = Mathf.Min(F - 0.03f, gf);
                return;
            }
            float gc = float.NaN;   // anywhere under the bed on this side
            foreach (float o in new[] { RailSeatM, 1.3f, BedHalf, 2.0f }) { float q = CutTop(p + d * o, out float qv); if (!float.IsNaN(q) && (float.IsNaN(qv) || qv < q - PavedTolM) && (float.IsNaN(gc) || q > gc)) gc = q; }
            if (g > S + 0.03f || (!float.IsNaN(gc) && gc > S + 0.03f))
            {
                kind = 2; f = sh; lv = S - 0.03f;
                float h = Mathf.Max(0.05f, g - S), x = Mathf.Max(0.1f, h * EarthRun);
                for (int it = 0; it < 4; it++)
                {
                    float gg = CutTop(p + d * (sh + x), out _);
                    if (float.IsNaN(gg)) break;
                    h = Mathf.Clamp(gg - S, 0f, CutDeepM); x = Mathf.Max(0.1f, h * EarthRun);
                }
                for (int it = 0; it < 4 && x > 0.2f && EarthOnRoad(p + d * (sh + x), S + h); it++) x *= 0.5f;
                r = sh + x;
                float ge = CutTop(p + d * r, out _);
                y = float.IsNaN(ge) ? S + h : Mathf.Max(lv, ge);
            }
        }

        /// <summary>(RAIL-1217) A slope's foot on a road that stands on the ground there. The map's roads first (the same in every tile: two tiles lay
        /// one slope); a bridge's deck over the slope is not one (it made the slope a wall in one tile and not in the next: a gap).</summary>
        static bool EarthOnRoad(Vector2 q, float near)
        {
            if (InK(q)) return true;
            if (rMap == null || !OnRoad(q, near)) return false;
            Roads(rMap, q, out _, out float past, out _, out float deck, out _);
            return past < 1f && float.IsNaN(deck);
        }

        static int ExtAt(Stn S)
        {
            float F = S.tor - TorOverBed - BedRise;
            Ext e;
            EarthSide(planWay, S.p, S.n, F, out e.rL, out e.yL, out e.hardL, out e.fL, out e.lvL, out e.kL); e.nbL = sideMet;
            EarthSide(planWay, S.p, -S.n, F, out e.rR, out e.yR, out e.hardR, out e.fR, out e.lvR, out e.kR); e.nbR = sideMet;
            if (EarthWatch.z > 0f && (S.p - new Vector2(EarthWatch.x, EarthWatch.y)).sqrMagnitude < EarthWatch.z * EarthWatch.z) { float g0 = DrawnTopY(S.p + S.n * (BedHalf + ShoulderRun + 0.15f), F + BedRise + 1.2f, out float v0), g1 = DrawnTopY(S.p - S.n * (BedHalf + ShoulderRun + 0.15f), F + BedRise + 1.2f, out float v1); Debug.Log(string.Format(CultureInfo.InvariantCulture, "[earth] way {0} st {1} ({2:0.0}, {3:0.0}) n ({4:0.00}, {5:0.00}) F {6:0.00} | L kind {7} ground {8:0.00} paved {9:0.00} f {10:0.0} r {11:0.0} y {12:0.00}{13}{14} | R kind {15} ground {16:0.00} paved {17:0.00} f {18:0.0} r {19:0.0} y {20:0.00}{21}{22}", planWay != null ? planWay.kind : 0, S.i, S.p.x, S.p.y, S.n.x, S.n.y, F, e.kL, g0, v0, e.fL, e.rL, e.yL, e.hardL ? " hard" : "", e.nbL ? " met" : "", e.kR, g1, v1, e.fR, e.rR, e.yR, e.hardR ? " hard" : "", e.nbR ? " met" : "")); }
            exts.Add(e);
            return exts.Count - 1;
        }
        /// <summary>Tools: PSX_RAIL_EARTHWATCH=x,z,r prints what each station within r metres reads beside the track.</summary>
        static readonly Vector3 EarthWatch = ReadWatch();
        public static bool EarthWatched(Vector3 p) => EarthWatch.z > 0f && (new Vector2(p.x, p.z) - new Vector2(EarthWatch.x, EarthWatch.y)).sqrMagnitude < EarthWatch.z * EarthWatch.z;
        static Vector3 ReadWatch()
        {
            var v = (System.Environment.GetEnvironmentVariable("PSX_RAIL_EARTHWATCH") ?? "").Split(','); if (v.Length != 3) return Vector3.zero; var c = CultureInfo.InvariantCulture; return float.TryParse(v[0], NumberStyles.Float, c, out float x) && float.TryParse(v[1], NumberStyles.Float, c, out float z) && float.TryParse(v[2], NumberStyles.Float, c, out float r) ? new Vector3(x, z, r) : Vector3.zero;
        }

        static bool InQuad(Vector2 p, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float c0 = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x), c1 = (c.x - b.x) * (p.y - b.y) - (c.y - b.y) * (p.x - b.x);
            float c2 = (d.x - c.x) * (p.y - c.y) - (d.y - c.y) * (p.x - c.x), c3 = (a.x - d.x) * (p.y - d.y) - (a.y - d.y) * (p.x - d.x);
            return (c0 >= 0f && c1 >= 0f && c2 >= 0f && c3 >= 0f) || (c0 <= 0f && c1 <= 0f && c2 <= 0f && c3 <= 0f);
        }

        /// <summary>A yard's slab is never cut out from under rails that lie flush in it (another way's, a switch's other leg).</summary>
        static void GuardYardBands()
        {
            for (int bi = 0; bi < bands.Count; bi++)
            {
                var b = bands[bi];
                if (!b.yard) continue;
                foreach (var pl in plans)
                {
                    if (!pl.flush) continue;
                    bool hit = false;
                    for (int k = 0; k <= 2 && !hit; k++)
                    {
                        Vector2 c = Vector2.Lerp(pl.A.p, pl.B.p, k * 0.5f), nn = Vector2.Lerp(pl.A.n, pl.B.n, k * 0.5f);
                        for (int s = -1; s <= 1 && !hit; s++) hit = InQuad(c + nn * (s * (TieL * 0.5f + 0.2f)), b.a, b.b, b.c, b.d);
                    }
                    if (hit) { b.yard = false; bands[bi] = b; break; }
                }
            }
        }

        static Way planWay; static int planPc;
        static void PlanDress(Way w, Stn A, Stn B, Vector2 dir, bool capA, bool capB)
        {
            planWay = w;
            int ia = ExtAt(A); ExtAt(B);
            // (round 4) a piece the next tile lays, reaching into this one: its ground is cut here and its EARTH is laid here too (each tile
            // lays the earth of its own square); its ballast, ties and rails are the next tile's
            bool wallA = !A.pav && (w.st[A.i] == StBridge || (A.i == 0 && BridgeRunsOn(w, 0))), wallB = !B.pav && (w.st[B.i] == StBridge || (B.i == w.n && BridgeRunsOn(w, 1)));
            plans.Add(new Plan { w = w, A = A, B = B, flush = false, capA = capA && !wallA, capB = capB && !wallB, wallA = wallA, wallB = wallB, dir = dir, ext = ia, earthOnly = planBandOnly, pc = planPc });
            var ea = exts[ia]; var eb = exts[ia + 1];
            float FA = A.tor - TorOverBed - BedRise, FB = B.tor - TorOverBed - BedRise;
            // the corridor the ground is cut out of: toe to toe (0.1 m inside, so the ground left standing overlaps the slope's end)
            // (at the pavement's edge 0.3 m back onto the road, so the kerb and verge along that edge go too; driving surfaces are never cut)
            Vector2 pa = A.p, pb = B.p;
            float inset = 0.1f;
            // a piece the next tile lays is cut here no wider than its ballast: that tile's own reading of the ground sets its slopes, and its
            // floor always covers this much
            float capW = float.MaxValue;
            // (round 5) only where a side is a cut, and only what stands over the stone's top
            if (ea.kL == 2 || ea.kR == 2 || eb.kL == 2 || eb.kR == 2) bands.Add(new Band { a = pa + A.n * Mathf.Min(ea.rL - inset, capW), b = pb + B.n * Mathf.Min(eb.rL - inset, capW), c = pb - B.n * Mathf.Min(eb.rR - inset, capW), d = pa - A.n * Mathf.Min(ea.rR - inset, capW), y = Mathf.Min(FA, FB) + BedRise - 0.01f, yard = YardCutOn && A.past >= LaneMapM && B.past >= LaneMapM });
            else
            {
                // (RAIL-1217) a hump between two stations: whatever stands over the stone inside the bed's own plan goes
                float h = BedHalf + ShoulderRun - 0.02f;
                bands.Add(new Band { a = pa + A.n * h, b = pb + B.n * h, c = pb - B.n * h, d = pa - A.n * h, y = Mathf.Min(FA, FB) + BedRise - 0.01f });
            }
        }

        /// <summary>The piece from station i to i+1, planned. FLUSH (panels, heads) as far as the track's centre lies on the lane; the BED
        /// and its earthwork from the first point where the lane no longer lies under the whole panel width. On a skew crossing the two
        /// overlap for a metre: the bed lies under the road's level there, so it shows only where the pavement has ended, and the
        /// panels' corner runs on over it at the road's height (as a real crossing's panels run past the pavement's edge).</summary>
        static void PlanPiece(Way w, int i)
        {
            int j = i + 1; planPc = i;
            flushLie = w.kind == KTram;
            var fa = FxAt(w, i); var fb = FxAt(w, j);
            var A = StnAt(w, i, fa, 0f); var B = StnAt(w, j, fb, 0f);
            bool panels = w.kind != KTram && w.st[i] == StCross && w.st[j] == StCross && ((w.thru[i] && w.thru[j]) || (!w.mouth[i] && !w.mouth[j]));
            if (GateClearOn && w.kind != KTram && (fa.pav || fb.pav) && w.st[i] != StNone && w.st[j] != StNone && (w.st[i] == StCross && (w.thru[i] || !w.mouth[i]) || w.st[j] == StCross && (w.thru[j] || !w.mouth[j]))) panels = true;   // (MEDIANS-1222) the panels run out to the pavement's own edge, not to the last 3 m station on it
            if (CrossOn && w.kind != KTram && (fa.pav || fb.pav) && (w.st[i] == StCross || w.st[i] == StDress) && (w.st[j] == StCross || w.st[j] == StDress)) panels = true;
            var dir = (B.p - A.p).normalized;
            bool capA = !fa.pavC && (i == 0 ? OpenEnd(w, 0) : w.st[i - 1] == StNone), capB = !fb.pavC && (j == w.n ? OpenEnd(w, 1) : w.st[j + 1] == StNone);
            Stn Cut(float t)
            {
                var M = new Stn { p = Vector2.Lerp(A.p, B.p, t), n = Vector2.Lerp(A.n, B.n, t).normalized, s = Mathf.Lerp(A.s, B.s, t), u = Mathf.Lerp(A.u, B.u, t),
                    gl = Mathf.Lerp(A.gl, B.gl, t), gr = Mathf.Lerp(A.gr, B.gr, t), past = Mathf.Min(A.past, B.past), pav = true, median = A.median && B.median, i = t < 0.5f ? i : j };
                M.tor = FlushD(M.p, Mathf.Lerp(w.tor[i], w.tor[j], t));
                return M;
            }
            float Edge(bool all, bool atA)
            {
                // the point of the piece where the lane ends under the centre (all: under the whole panel width): the last point still on it
                float lo = 0f, hi = 1f;
                for (int k = 0; k < 6; k++)
                {
                    float t = (lo + hi) * 0.5f;
                    var q = Vector2.Lerp(A.p, B.p, t);
                    float near = Mathf.Lerp(w.tor[i], w.tor[j], t) - FlushM;
                    bool on = InK(q) || (GateClearOn && (w.st[i] == StCross || w.st[j] == StCross) && gcMap != null && DrawnPast(q) < 0f);
                    if (on == atA) lo = t; else hi = t;
                }
                return atA ? lo : hi;
            }
            if (fa.pav && fb.pav) { PlanFlush(w, A, B, panels); return; }
            if (!fa.pav && !fb.pav) { PlanDress(w, A, B, dir, capA, capB); return; }
            // THE PAVEMENT'S EDGE falls inside the piece: panels as far as the lane lies under their whole width, the bed from there (under
            // the road's level where the pavement runs on a little on a skew: it shows only where the pavement has ended)
            if (fa.pav)
            {
                float t = Edge(true, true); var M = Cut(t);
                if (t > 0.02f) PlanFlush(w, A, M, panels);
                PlanDress(w, M, B, dir, false, capB);
                KerbBand(w, M, dir);
            }
            else
            {
                float t = Edge(true, false); var M = Cut(t);
                PlanDress(w, A, M, dir, capA, false);
                if (t < 0.98f) PlanFlush(w, M, B, panels);
                KerbBand(w, M, -dir);
            }
        }

        /// <summary>Tools: the last tile's panel and kerb bands near a point.</summary>
        public static string ThruBandsNear(Vector2 c, float r)
        {
            var sb = new System.Text.StringBuilder(); var inv = CultureInfo.InvariantCulture;
            foreach (var b in thruBands)
                if (((b.a + b.b + b.c + b.d) * 0.25f - c).sqrMagnitude < r * r)
                    sb.Append(string.Format(inv, "  band{0} over {1:0.00}: ({2:0.0}, {3:0.0}) ({4:0.0}, {5:0.0}) ({6:0.0}, {7:0.0}) ({8:0.0}, {9:0.0})\n", b.yard ? " KERB" : "", b.y, b.a.x, b.a.y, b.b.x, b.b.y, b.c.x, b.c.y, b.d.x, b.d.y));
            return sb.ToString();
        }

        /// <summary>(RAIL-1219, slide 8: "curbs go over tracks") How far each way from the pavement's edge the kerb is cut out of the track.</summary>
        public const float KerbBackM = 3f, KerbOutM = 6f;
        /// <summary>Tools: kerb bands planned since load.</summary>
        public static int StatKerbBands;
        /// <summary>THE ROAD'S KERB DOES NOT CROSS THE RAILS. The panels' cut (thruBands) ran between two stations on the pavement only, and the
        /// bed's corridor leaves the kerb bucket alone (it holds the faces that close the road's edge), so the kerb along the road's edge
        /// stood across the track where the pavement ends. Here: a band over the ballast's top from <see cref="KerbBackM"/> inside
        /// the pavement's edge M to <see cref="KerbOutM"/> past it (a kerb on a skew crosses the track on a slant); in it whatever stands
        /// over the road's level (the kerb, a walk's edge, an island's nose) is cut out. Driving surfaces are never touched.</summary>
        static void KerbBand(Way w, Stn M, Vector2 outw)
        {
            if (!Fix19 || w.kind == KTram) return;   // (also for a piece the next tile lays: this tile's kerb is cut for it)
            float h = BedHalf;   // the ballast's top: a kerb that runs beside the track (a median's, 2 m and more from its centre) is left alone
            Vector2 a = M.p - outw * KerbBackM, b = M.p + outw * KerbOutM;
            thruBands.Add(new Band { a = a + M.n * h, b = b + M.n * h, c = b - M.n * h, d = a - M.n * h, y = M.tor - FlushM + 0.02f, yard = true });   // yard: counted as a kerb band (tools)
            StatKerbBands++;
        }

        /// <summary>How far out the formation's floor runs on a side: to the shoulder's foot against pavement, else 0.6 m short of the
        /// side's end (the slope's room), at most the formation's half width.</summary>
        static float FloorHalf(bool hard, float r) => Mathf.Min(hard ? BedHalf + ShoulderRun : FormHalf, r);

        static Vector3 W3(Vector2 plan, float y) => new Vector3(plan.x, y, plan.y);
        static bool tiesNearRoad;

        static void Tri3(Vector3 a, Vector3 b, Vector3 c, Vector3 facing, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            if (Vector3.Dot(Vector3.Cross(c - a, b - a), facing) < 0f) { var t = b; b = c; c = t; var tu = ub; ub = uc; uc = tu; }
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c);
            UV.Add(ua); UV.Add(ub); UV.Add(uc);
            C.Add(White); C.Add(White); C.Add(White);
            T.Add(i); T.Add(i + 2); T.Add(i + 1);
        }

        /// <summary>One quad of the ballast between two stations (lateral offsets o0 and o1, the ballast's own across-coordinates u0 and u1):
        /// whole, or near a road only its parts outside the roads' plan.</summary>
        static void BedQuad(Stn A, Stn B, float o0, float y0A, float y0B, float o1, float y1A, float y1B, Vector3 facing, float u0, float u1, bool nearRoad)
        {
            Vector2 a = A.p + A.n * o0, b = B.p + B.n * o0, c = B.p + B.n * o1, d = A.p + A.n * o1;
            if (!nearRoad || OutOfRoad == null)
            {
                Quad(P(a, y0A), P(b, y0B), P(c, y1B), P(d, y1A), facing, BUs(A.s, u0), BUs(B.s, u0), BUs(B.s, u1), BUs(A.s, u1));
                return;
            }
            var poly = new List<Vector3>(4) { W3(a, y0A), W3(b, y0B), W3(c, y1B), W3(d, y1A) };
            float area = 0f; for (int i = 0; i < 4; i++) { var u = poly[i]; var v = poly[(i + 1) & 3]; area += u.x * v.z - v.x * u.z; }
            if (area < 0f) poly.Reverse();
            Vector2 axis = B.p - A.p; float len2 = Mathf.Max(1e-6f, axis.sqrMagnitude);
            Vector2 UvOf(Vector3 v)
            {
                var q = new Vector2(v.x, v.z);
                float t = Mathf.Clamp01(Vector2.Dot(q - A.p, axis) / len2);
                float lat = Vector2.Dot(q - Vector2.Lerp(A.p, B.p, t), Vector2.Lerp(A.n, B.n, t).normalized);
                float f = Mathf.Abs(o1 - o0) > 1e-4f ? Mathf.Clamp01((lat - o0) / (o1 - o0)) : 0f;
                return BUs(Mathf.Lerp(A.s, B.s, t), Mathf.Lerp(u0, u1, f));
            }
            foreach (var pc in OutOfRoad(poly))
                for (int m = 1; m + 1 < pc.Count; m++)
                    Tri3(P(new Vector2(pc[0].x, pc[0].z), pc[0].y), P(new Vector2(pc[m].x, pc[m].z), pc[m].y), P(new Vector2(pc[m + 1].x, pc[m + 1].z), pc[m + 1].y), facing, UvOf(pc[0]), UvOf(pc[m]), UvOf(pc[m + 1]));
        }


        /// <summary>Lay one planned piece. Returns its ties.</summary>
        static int EmitPlan(Plan pl)
        {
            var w = pl.w; var A = pl.A; var B = pl.B;
            flushLie = w.kind == KTram;
            if (pl.flush)
            {
                FxFlush(w, A, B, pl.panels); return 0;
            }
            var ea = exts[pl.ext]; var eb = exts[pl.ext + 1];
            float ya = A.tor - TorOverBed, yb = B.tor - TorOverBed, FA = ya - BedRise, FB = yb - BedRise;
            float sh = BedHalf + ShoulderRun;
            // (round 4) near the roads' plan the ballast is laid only outside it, and no tie
            bool nearRoad = A.pav || B.pav || InK(A.p) || InK(B.p) || InK(A.p + A.n * FormHalf) || InK(A.p - A.n * FormHalf) || InK(B.p + B.n * FormHalf) || InK(B.p - B.n * FormHalf);
            bool wallL = WallPiece(w, pl.pc, 1f) && !(ea.nbL && eb.nbL), wallR = WallPiece(w, pl.pc, -1f) && !(ea.nbR && eb.nbR); if (wallL || wallR) nearRoad = false;   // (MEDIANS-1222) on a wall the bed stands over whatever road lies in its plan
            if (!pl.earthOnly)
            {
                // the ballast: the bed's top and its two short shoulders down to the formation
                T = Tb;
                BedQuad(A, B, BedHalf, ya, yb, -BedHalf, ya, yb, Vector3.up, BedHalf, -BedHalf, nearRoad);
                for (int side = 0; side < 2; side++)
                {
                    float sg = side == 0 ? 1f : -1f;
                    BedQuad(A, B, sg * BedHalf, ya, yb, sg * sh, FA - 0.02f, FB - 0.02f, new Vector3(A.n.x * sg, 1f, A.n.y * sg), BedHalf, sh + 0.2f, nearRoad);
                }
                T = T0;
            }
            // the earth, side by side (round 5): nothing where the ground is left alone at both ends; else the floor from the centre out
            // (a fill's at the formation, a cut's 3 cm under the stone's top) and the slope to the ground
            if (EarthQuad != null && EarthOn)
            {
                for (int side = 0; side < 2; side++)
                {
                    float sg = side == 0 ? 1f : -1f;
                    byte kA = side == 0 ? ea.kL : ea.kR, kB = side == 0 ? eb.kL : eb.kR;
                    if (side == 0 ? wallL : wallR)
                    {
                        float fw = WallFaceM - 0.05f; EarthQuad(W3(A.p, FA), W3(B.p, FB), W3(B.p + B.n * (sg * fw), FB), W3(A.p + A.n * (sg * fw), FA));
                        if (!pl.earthOnly) LayWall(w, A, B, pl.pc, sg, ea, eb); continue;
                    }
                    if (kA == 0 && kB == 0) continue;
                    bool hA = side == 0 ? ea.hardL : ea.hardR, hB = side == 0 ? eb.hardL : eb.hardR;
                    float rA = side == 0 ? ea.rL : ea.rR, yA = side == 0 ? ea.yL : ea.yR, rB = side == 0 ? eb.rL : eb.rR, yB = side == 0 ? eb.yL : eb.yR;
                    float fA = side == 0 ? ea.fL : ea.fR, fB = side == 0 ? eb.fL : eb.fR, lvA = side == 0 ? ea.lvL : ea.lvR, lvB = side == 0 ? eb.lvL : eb.lvR;
                    float rA0 = rA, yA0 = yA, rB0 = rB, yB0 = yB;
                    // (RAIL-1217) two banks meet half way: each runs 12 cm on under the other, so no hairline is open between them
                    if (kA == 1 && (side == 0 ? ea.nbL : ea.nbR)) { if (fA > rA - 0.01f) fA += 0.12f; rA += 0.12f; }
                    if (kB == 1 && (side == 0 ? eb.nbL : eb.nbR)) { if (fB > rB - 0.01f) fB += 0.12f; rB += 0.12f; }
                    // an end where the ground is left alone: floor and toe close onto the shoulder's foot at the ground's own height
                    if (kA == 0) { fA = rA = sh; lvA = yA; }
                    if (kB == 0) { fB = rB = sh; lvB = yB; }
                    EarthQuad(W3(A.p, lvA), W3(B.p, lvB), W3(B.p + B.n * (sg * fB), lvB), W3(A.p + A.n * (sg * fA), lvA));
                    if (rA <= fA + 0.01f && rB <= fB + 0.01f) continue;
                    // a fill's slope runs on 0.3 m under the ground it meets; a cut's ends at the ground's own height
                    if (kA == 1 && !hA && yA < lvA - 0.001f) { rA += 0.3f; yA -= 0.3f / EarthRun; }
                    if (kB == 1 && !hB && yB < lvB - 0.001f) { rB += 0.3f; yB -= 0.3f / EarthRun; }
                    EarthQuad(W3(A.p + A.n * (sg * fA), lvA), W3(B.p + B.n * (sg * fB), lvB), W3(B.p + B.n * (sg * rB), yB), W3(A.p + A.n * (sg * rA), yA));
                    if ((kA != 2 && kB != 2) || (side == 0 ? ea.nbL || eb.nbL : ea.nbR || eb.nbR)) continue;
                    // (RAIL-1217) the cut's lip where the ground there is not straight between the two stations (an abutment's slope, a wall's
                    // foot): a face from the slope's edge to the ground as it stands, so the sky never shows through
                    if (kA == 0) rA0 = sh; if (kB == 0) rB0 = sh;
                    const int nLip = 3; Vector2 ea0 = A.p + A.n * (sg * rA0), eb0 = B.p + B.n * (sg * rB0), dn = A.n * sg;
                    float LipY(Vector2 q, float y0)
                    {
                        q += dn * 0.12f; if (InK(q)) return y0;
                        float t = DrawnSurfaceY(q, y0 + 1.2f), g = GroundTopY != null ? GroundTopY(q, y0 + CutDeepM) : float.NaN;
                        return float.IsNaN(g) ? (float.IsNaN(t) ? y0 : t) : float.IsNaN(t) ? g : Mathf.Max(t, g);
                    }
                    for (int q = 0; q < nLip; q++)
                    {
                        float t0 = q / (float)nLip, t1 = (q + 1) / (float)nLip, y0 = Mathf.Lerp(yA0, yB0, t0), y1 = Mathf.Lerp(yA0, yB0, t1);
                        Vector2 q0 = Vector2.Lerp(ea0, eb0, t0), q1 = Vector2.Lerp(ea0, eb0, t1);
                        float g0 = LipY(q0, y0), g1 = LipY(q1, y1);
                        if (Mathf.Abs(g0 - y0) < 0.08f && Mathf.Abs(g1 - y1) < 0.08f) continue;
                        float ln = Mathf.Clamp(0.6f * Mathf.Max(Mathf.Abs(g0 - y0), Mathf.Abs(g1 - y1)), 0.1f, 2.5f);   // leaning back under the ground: an upright face smears its texture
                        EarthQuad(W3(q0, y0), W3(q1, y1), W3(q1 + dn * ln, g1), W3(q0 + dn * ln, g0));
                    }
                }
            }
            if (pl.earthOnly) return 0;
            if (wallL || wallR) { ea = WallExt(ea, wallL, wallR); eb = WallExt(eb, wallL, wallR); }
            if (TramProbe && w.kind == KTram) TramBedM += Vector2.Distance(A.p, B.p);
            FootAdd(A.p, B.p, A.p + A.n * ea.rL, B.p + B.n * eb.rL, A.p - A.n * ea.rR, B.p - B.n * eb.rR);
            if (AirProbe != null)
            {
                for (int k = -1; k <= 1; k++) { if (!A.pav) Air(PSeat, k, A.p + A.n * (k * RailSeatM), ya, w, A.i); if (!B.pav) Air(PSeat, k, B.p + B.n * (k * RailSeatM), yb, w, B.i); }
                if (!A.pav) { Air(PToe, 0, A.p + A.n * ea.rL, ea.yL, w, A.i); Air(PToe, 1, A.p - A.n * ea.rR, ea.yR, w, A.i); Air(PEdge, 0, A.p + A.n * sh, FA, w, A.i); Air(PEdge, 1, A.p - A.n * sh, FA, w, A.i); }
                if (!B.pav) { Air(PToe, 0, B.p + B.n * eb.rL, eb.yL, w, B.i); Air(PToe, 1, B.p - B.n * eb.rR, eb.yR, w, B.i); Air(PEdge, 0, B.p + B.n * sh, FB, w, B.i); Air(PEdge, 1, B.p - B.n * sh, FB, w, B.i); }
            }
            tiesNearRoad = nearRoad;
            int c = TiesRails(w, A, B, ya, yb);
            tiesNearRoad = false;
            // where the dress ends with nothing after it: the ballast ends on its formation, the formation runs out to the ground
            if (pl.capA) { EndCap(A, -pl.dir, ea); EndFace(A, -pl.dir, ea, FA); }
            if (pl.capB) { EndCap(B, pl.dir, eb); EndFace(B, pl.dir, eb, FB); }
            if (pl.wallA) EndWall(A, -pl.dir, ea); if (pl.wallB) EndWall(B, pl.dir, eb);
            if (w.kind != KTram)
            {
                if (pl.capA && A.i == 0) BumpingPost(A, pl.dir); if (pl.capB && B.i == w.n) BumpingPost(B, -pl.dir);
            }
            // (round 4: at the roads' plan the hook lays the face between the earth and the road's edge, RailEarthTri)
            return c;
        }

        /// <summary>THE CORRIDOR'S END (a crossing's pavement edge, the end of the dress): where the road or the ground beyond it stands over
        /// the formation, a steep face of earth from the formation up to it closes the cut from toe to toe: nothing shows under the
        /// road's edge.</summary>
        static void EndFace(Stn S, Vector2 outward, Ext e, float F)
        {
            if (EarthQuad == null || DrawnSurfaceY == null || !EndFaceOn) return;
            const float back = 0.3f;
            Vector2 cL = S.p + S.n * e.rL, cR = S.p - S.n * e.rR;
            float Top(Vector2 q)
            {
                float g = DrawnSurfaceY(q + outward * 0.08f, F + CutMaxM);
                return float.IsNaN(g) ? F : Mathf.Max(F, g - FlushM);
            }
            float tL = Top(cL), tC = Top(S.p), tR = Top(cR);
            if (tL < F + 0.04f && tC < F + 0.04f && tR < F + 0.04f) return;
            float bot = Mathf.Min(F, Mathf.Min(e.yL, e.yR)) - 0.04f;
            Vector2 inw = -outward * back;
            EarthQuad(W3(cL + inw, bot), W3(S.p + inw, bot), W3(S.p, tC), W3(cL, tL));
            EarthQuad(W3(S.p + inw, bot), W3(cR + inw, bot), W3(cR, tR), W3(S.p, tC));
        }

        /// <summary>(RAIL-1217) THE EMBANKMENT'S END AT A RAIL BRIDGE: a concrete wall from toe to toe, its top on the earth's own section.</summary>
        static void EndWall(Stn S, Vector2 outward, Ext e)
        {
            float F = S.tor - TorOverBed - BedRise, sh = BedHalf + ShoulderRun;
            float fl = Mathf.Min(Mathf.Max(e.fL, sh), Mathf.Max(e.rL, sh)), fr = Mathf.Min(Mathf.Max(e.fR, sh), Mathf.Max(e.rR, sh));
            float yL = Mathf.Min(F, e.yL), yR = Mathf.Min(F, e.yR), g = DrawnSurfaceY(S.p + outward * 0.4f, F + 0.3f);
            float bot = Mathf.Min(yL, yR); if (!float.IsNaN(g)) bot = Mathf.Min(bot, g); bot -= 0.5f;
            if (F - bot < 0.6f) return;
            var face = new Vector3(outward.x, 0f, outward.y);
            void Part(float o0, float t0, float o1, float t1)
            {
                if (Mathf.Abs(o1 - o0) < 0.02f) return;
                float V(float y) => Mathf.Lerp(BandWall.x, BandWall.y, Mathf.Clamp01((y - bot) / Mathf.Max(3f, F - bot)));
                Quad(P(S.p + S.n * o0, t0), P(S.p + S.n * o1, t1), P(S.p + S.n * o1, bot), P(S.p + S.n * o0, bot), face,
                     new Vector2(o0 / StructRepM, V(t0)), new Vector2(o1 / StructRepM, V(t1)), new Vector2(o1 / StructRepM, BandWall.x), new Vector2(o0 / StructRepM, BandWall.x));
            }
            Part(Mathf.Max(e.rL, fl), yL, fl, F); Part(fl, F, -fr, F); Part(-fr, F, -Mathf.Max(e.rR, fr), yR);
        }

        /// <summary>(RAIL-1217) A TRACK'S END: a steel bumping post (a beam across the rails on two uprights, a raking strut behind each).
        /// `inw` points back along the track.</summary>
        static void BumpingPost(Stn S, Vector2 inw)
        {
            var n = new Vector3(S.n.x, 0f, S.n.y); var f = new Vector3(inw.x, 0f, inw.y); Vector2 at = S.p + inw * 2.2f;
            void Bar(Vector3 c, Vector3 ax, Vector3 ay, Vector3 az)
            {
                foreach (var d in new[] { ax, -ax, ay, -ay, az, -az })
                {
                    bool x = d == ax || d == -ax, y = d == ay || d == -ay; Vector3 u = x ? az : ax, v = y ? az : ay; if (x) { u = az; v = ay; }
                    if (v.sqrMagnitude > u.sqrMagnitude) { var t = u; u = v; v = t; }
                    float uw = 2f * u.magnitude / StructRepM, vw = Mathf.Min(0.08f, 2f * v.magnitude / 1.5f * 0.117f); var o = c + d;
                    Quad(o - u - v, o + u - v, o + u + v, o - u + v, d, new Vector2(0f, BandSteel.x + 0.02f), new Vector2(uw, BandSteel.x + 0.02f), new Vector2(uw, BandSteel.x + 0.02f + vw), new Vector2(0f, BandSteel.x + 0.02f + vw));
                }
            }
            for (int s = -1; s <= 1; s += 2)
            {
                Vector2 q = at + S.n * (s * Gauge * 0.5f);
                Bar(P(q, S.tor + 0.45f), n * 0.07f, Vector3.up * 0.65f, f * 0.07f);
                var top = P(q, S.tor + 0.95f); var foot = P(q - inw * 1.5f, S.tor - 0.1f); var ax = (top - foot) * 0.5f; var up = Vector3.Cross(ax.normalized, n).normalized;
                Bar((top + foot) * 0.5f, n * 0.06f, up * 0.06f, ax);
            }
            Bar(P(at + inw * 0.14f, S.tor + 0.95f), n * 1.15f, Vector3.up * 0.16f, f * 0.1f);
        }

        static void EndCap(Stn S, Vector2 along, Ext e)
        {
            float y = S.tor - TorOverBed, F = y - BedRise;
            Vector2 eL = S.p + S.n * BedHalf, eR = S.p - S.n * BedHalf;
            T = Tb;
            Quad(P(eL, y), P(eR, y), P(eR + along * ShoulderRun, F - 0.02f), P(eL + along * ShoulderRun, F - 0.02f), new Vector3(along.x, 1f, along.y),
                 BUs(S.s, BedHalf), BUs(S.s, -BedHalf), BUs(S.s + ShoulderRun, -BedHalf), BUs(S.s + ShoulderRun, BedHalf));
            T = T0;
            if (EarthQuad == null) return;
            // the formation's bench under the ballast's end, where no lane lies (nothing of the earthwork is ever laid on a lane)
            float fl = Mathf.Min(e.hardL ? BedHalf + ShoulderRun : FormHalf, e.rL), fr = Mathf.Min(e.hardR ? BedHalf + ShoulderRun : FormHalf, e.rR), bench = ShoulderRun + 0.3f;
            Vector2 q0 = S.p + along * bench;
            if (OnRoad(q0, F + 0.5f) || OnRoad(q0 + S.n * fl, F + 0.5f) || OnRoad(q0 - S.n * fr, F + 0.5f) || Paved(q0, F + 0.5f, out _)) return;
            EarthQuad(W3(S.p + S.n * fl, F), W3(S.p - S.n * fr, F), W3(S.p - S.n * fr + along * bench, F), W3(S.p + S.n * fl + along * bench, F));
            // a fill's end: the formation runs out to the ground at 1 : 1.5 (what of it would stand on a lane the lane clip takes off)
            float g0 = DrawnSurfaceY(q0 + along * 0.4f, F + 0.3f);
            if (float.IsNaN(g0) || g0 > F - 0.05f) return;
            float run = Mathf.Min((F - g0) * EarthRun, 6f) + 0.3f;
            Vector2 l = q0 + S.n * fl + along * run, r = q0 - S.n * fr + along * run;
            if (OnRoad(l, g0 + 0.3f) || OnRoad(r, g0 + 0.3f) || OnRoad(q0 + along * run, g0 + 0.3f)) return;
            float yl = DrawnSurfaceY(l, F + 0.3f), yr = DrawnSurfaceY(r, F + 0.3f);
            yl = (float.IsNaN(yl) ? g0 : Mathf.Min(yl, F)) - 0.15f; yr = (float.IsNaN(yr) ? g0 : Mathf.Min(yr, F)) - 0.15f;
            EarthQuad(W3(q0 + S.n * fl, F), W3(q0 - S.n * fr, F), W3(r, yr), W3(l, yl));
            // (MEDIANS-1222) the two corners of a bank's end were open (E 36th Street: one looked through under the buffer stop): beside open ground the
            // corner closes from the end's toe round to the side's toe; beside another track the end runs on under that track's bed
            if (WallsOn) for (int side = 0; side < 2; side++)
                {
                    float sg = side == 0 ? 1f : -1f, fs = side == 0 ? fl : fr, rs = side == 0 ? e.rL : e.rR, ys = side == 0 ? e.yL : e.yR; var toe = side == 0 ? l : r; float yToe = side == 0 ? yl : yr;
                    if (side == 0 ? e.nbL : e.nbR)
                    {
                        Vector2 dn = S.n * (sg * rs);
                        EarthQuad(W3(S.p + S.n * (sg * fs), F), W3(S.p + S.n * (sg * fs) + dn, F), W3(q0 + S.n * (sg * fs) + dn, F), W3(q0 + S.n * (sg * fs), F));
                        EarthQuad(W3(q0 + S.n * (sg * fs), F), W3(q0 + S.n * (sg * fs) + dn, F), W3(toe + dn, yToe), W3(toe, yToe));
                    }
                    else if (!(side == 0 ? e.hardL : e.hardR) && (side == 0 ? e.kL : e.kR) == 1 && ys < F - 0.05f)
                        EarthQuad(W3(S.p + S.n * (sg * fs), F), W3(q0 + S.n * (sg * fs), F), W3(toe, yToe), W3(S.p + S.n * (sg * (rs + 0.3f)), ys - 0.3f / EarthRun));
                }
        }

        /// <summary>The ties and the two rails of a dressed piece (as FxDressed lays them).</summary>
        static int TiesRails(Way w, Stn A, Stn B, float ya, float yb)
        {
            int c = 0;
            int k0 = Mathf.CeilToInt(A.s / TieM), k1 = Mathf.CeilToInt(B.s / TieM) - 1;
            for (int k = k0; k <= k1; k++)
            {
                float t = (k * TieM - A.s) / Mathf.Max(1e-4f, B.s - A.s);
                var p = Vector2.Lerp(A.p, B.p, t);
                var n = Vector2.Lerp(A.n, B.n, t).normalized;
                var u = new Vector2(n.y, -n.x);
                float y = Mathf.Lerp(ya, yb, t) + TieH, tl = TieL * 0.5f;
                if (tiesNearRoad && (InK(p) || InK(p + n * tl) || InK(p - n * tl))) continue;   // no tie in the roads' plan
                float v0 = ((k * 7) % 5) * 0.2f;
                Quad(P(p + n * tl - u * (TieW * 0.5f), y), P(p + n * tl + u * (TieW * 0.5f), y), P(p - n * tl + u * (TieW * 0.5f), y), P(p - n * tl - u * (TieW * 0.5f), y), Vector3.up,
                     R(UvTie, 0f, v0), R(UvTie, 0f, v0 + 0.2f), R(UvTie, 1f, v0 + 0.2f), R(UvTie, 1f, v0));
                c++;
            }
            RailSection(A, B, false);
            return c;
        }

        /// <summary>A way's end where no other drawn way runs on (within 1.5 m of it): the bed gets its end slope there.</summary>
        static bool OpenEnd(Way w, int end)
        {
            sbyte c = end == 0 ? w.open0 : w.openN;
            if (c == 0)
            {
                Vector2 q = end == 0 ? w.pts[0] : w.pts[w.pts.Length - 1];
                c = 1;
                foreach (var o in ways)
                {
                    if (o == w || !o.Drawn || o.tunnel) continue;
                    if (q.x < o.min.x - 2f || q.y < o.min.y - 2f || q.x > o.max.x + 2f || q.y > o.max.y + 2f) continue;
                    for (int k = 0; k + 1 < o.pts.Length && c == 1; k++)
                    {
                        Vector2 a = o.pts[k], d = o.pts[k + 1] - a;
                        float L2 = d.sqrMagnitude;
                        float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q - a, d) / L2) : 0f;
                        if ((a + d * t - q).sqrMagnitude < 2.25f) c = 2;
                    }
                    if (c == 2) break;
                }
                if (end == 0) w.open0 = c; else w.openN = c;
            }
            return c == 1;
        }

        // ---- a level crossing's hardware and paint (MUTCD Part 8, the 1999 kind) ---------------------------
        /// <summary>The crossings' masts, crossbucks, flashers, raised gates, stop lines and RXR markings.
        /// PSX_CITY_RAIL_FURNITURE=0: the rails and panels alone.</summary>
        public static bool FurnitureOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAIL_FURNITURE") != "0";
        /// <summary>The signs atlas (Resources/city_rail_signs.png, tools/city/rail_signs_atlas.py), v up.</summary>
        static Rect SR(int x, int y, int w, int h) => new Rect((x + 2) / 512f, 1f - (y + h - 2) / 256f, (w - 4) / 512f, (h - 4) / 256f);
        static readonly Rect UvBoardRail = SR(0, 0, 512, 64), UvBoardCross = SR(0, 64, 512, 64), UvFlasher = SR(0, 128, 64, 64),
                             UvWhite = SR(128, 128, 64, 64), UvBlack = SR(192, 128, 64, 64), UvGalv = SR(256, 128, 64, 64), UvGate = SR(0, 192, 512, 32);
        /// <summary>From the nearest rail: the stop line 15 ft (4.6 m), the mast 12 ft (3.7 m); the RXR's middle this far
        /// before the stop line; the mast this far past the pavement edge.</summary>
        public const float StopFromRailM = 4.6f, MastFromRailM = 3.7f, RxrBackM = 30f, MastOutM = 1.0f, PaintUpM = 0.014f, MouthClearM = 6f;

        static float RoadOrEdgeY(CityMap.Edge e, Vector2 p, float s)
        {
            float c = e.YAt(Mathf.Clamp(s, 0f, e.length));
            float y = RoadSurfaceY != null ? RoadSurfaceY(p, c) : float.NaN;
            return float.IsNaN(y) ? c : y;
        }

        static bool InTile(Vector2 p, Vector2 min, Vector2 max) => p.x >= min.x && p.x < max.x && p.y >= min.y && p.y < max.y;

        static void EmitFurniture(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Way w, Crossing c, Vector2 min, Vector2 max)
        {
            if (GateClearOn && Fix19) { EmitFurnitureClear(map, trims, bld, w, c, min, max); return; }   // (MEDIANS-1222) CityRail.GateClear.cs
            var e = map.edges[c.edge];
            // where the line crosses the road's centre line, and the angle
            float best = float.MaxValue, sX = 0f;
            for (int i = 0; i + 1 < e.pts.Length; i++)
            {
                Vector2 a = e.pts[i], d = e.pts[i + 1] - a;
                float L2 = d.sqrMagnitude;
                float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(c.at - a, d) / L2) : 0f;
                float dd = (a + d * t - c.at).sqrMagnitude;
                if (dd < best) { best = dd; sX = e.s[i] + (e.s[i + 1] - e.s[i]) * t; }
            }
            var tg = e.TangentAt(sX);
            int mi = (c.i0 + c.i1) / 2;
            var trackDir = new Vector2(w.nrm[mi].y, -w.nrm[mi].x);
            float sin = Mathf.Max(0.35f, Mathf.Abs(tg.x * trackDir.y - tg.y * trackDir.x));
            float half = Gauge * 0.5f + HeadW;
            // (RAIL-1219) on a skew a thing beside the road stands nearer the track or farther from it than the centre line does: how far
            // back along the road a point r to the driver's right must be to stand D from the nearest rail
            float kS = trackDir.x * tg.y - trackDir.y * tg.x >= 0f ? sin : -sin, mS = -(tg.x * trackDir.x + tg.y * trackDir.y);
            float Back(float D, float r) => Fix19 ? (D + half) / sin + r * mS / kS : (D + half) / sin;
            for (int dir = -1; dir <= 1; dir += 2)
            {
                // dir +1: traffic arriving along +tangent (from s < sX); -1: from s > sX
                if (e.oneway && dir < 0) continue;
                // (RAIL-1219, slide 8) tracks under 100 ft apart are ONE crossing: its stop line, marking, mast and gate stand before the
                // approach's first track only (PC132 stood a full set at every track, the second set between the rails)
                if (Fix19 && !FirstTrack(e, c, sX, dir)) continue;
                // the approach lanes: the right half of a two-way road, all of a one-way
                // (LANES-4) to the planned edge on a planned road: the mast stands past the pavement that is drawn
                float eR = e.plan != null ? CityMeshes.PlannedEdge(e, dir > 0 ? -1 : 1, sX) : e.width * 0.5f, eL = e.plan != null ? CityMeshes.PlannedEdge(e, dir > 0 ? 1 : -1, sX) : e.width * 0.5f;
                float l0 = e.oneway ? -eL : 0f, l1 = eR;   // across, + right
                float sStop = sX - dir * (Fix19 ? Mathf.Max(Back(StopFromRail19M, l0 + 0.3f), Back(StopFromRail19M, l1 - 0.3f)) : Back(StopFromRailM, 0f));
                float sMast = sX - dir * Back(MastFromRailM, eR + (Fix19 ? MastOut19M : MastOutM));
                if (sStop < 0f || sStop > e.length) continue;
                var fwd = e.TangentAt(sStop) * dir;                 // the driver's heading
                var right = new Vector2(fwd.y, -fwd.x);
                var cS = e.PointAt(sStop);
                // the stop line (24 in), across the approach lanes
                if (InTile(cS + right * ((l0 + l1) * 0.5f), min, max) && !InMouth(map, trims, c.edge, sStop, MouthClearM))   // the junction's own bar is the stop line
                    Paint(e, sStop, cS, fwd, right, l0 + 0.3f, l1 - 0.3f, -0.3f, 0.3f);
                // the RXR marking, in each approach lane
                float sR = sStop - dir * RxrBackM;
                if (sR > 6f && sR < e.length - 6f && !InMouth(map, trims, c.edge, sR - 4.5f, MouthClearM) && !InMouth(map, trims, c.edge, sR + 4.5f, MouthClearM))
                {
                    var cR = e.PointAt(sR); var fR = e.TangentAt(sR) * dir; var rR = new Vector2(fR.y, -fR.x);
                    int lanes = Mathf.Max(1, e.oneway ? e.lanes : (e.lanes + 1) / 2);
                    float lw = (l1 - l0) / lanes;
                    for (int ln = 0; ln < lanes; ln++)
                    {
                        float lc = l0 + lw * (ln + 0.5f);
                        if (InTile(cR + rR * lc, min, max)) Rxr(e, sR, cR + rR * lc, fR, rR, Mathf.Min(lw - 0.6f, 3.0f));
                    }
                }
                // the mast on the right, past the pavement
                if (sMast < 0f || sMast > e.length) continue;
                if (Fix19) { fwd = e.TangentAt(sMast) * dir; right = new Vector2(fwd.y, -fwd.x); }
                var cM = e.PointAt(sMast) + right * (eR + (Fix19 ? MastOut19M : MastOutM));
                if (!InTile(cM, min, max)) continue;
                float gy = CityMeshes.SharedGroundAt(map, trims, bld, cM.x, cM.y);
                float ry = e.YAt(sMast);
                float armL = Mathf.Clamp(e.oneway ? (e.plan != null ? eL + eR : e.width) - 0.5f : eR - 0.3f, 2.5f, 9f);
                if (Fix19) Mast19(cM, Mathf.Max(gy, ry - 0.3f), fwd, right, armL + MastOut19M - 0.4f); else Mast(cM, Mathf.Max(gy, ry - 0.3f), fwd, right, armL);
            }
        }

        /// <summary>(RAIL-1219) The stop line: 8 ft before the gate, which stands 12 ft from the nearest rail (MUTCD 8B.28, Fig. 8C-1): 20 ft
        /// (6.1 m). The mast's centre: 4 ft 1 in (1.25 m) past the kerb's face or the pavement's edge. Tracks closer than this along the
        /// road are one crossing (100 ft).</summary>
        public const float StopFromRail19M = 6.1f, MastOut19M = 1.25f, OneCrossingM = 30f;
        /// <summary>Tools: approaches that stood their own hardware though another track of the same crossing lay before them (PC132), left
        /// out since load.</summary>
        public static int StatSetsMerged;

        static float ArcOf(CityMap.Edge e, Vector2 at)
        {
            float best = float.MaxValue, sX = 0f;
            for (int i = 0; i + 1 < e.pts.Length; i++)
            {
                Vector2 a = e.pts[i], d = e.pts[i + 1] - a;
                float L2 = d.sqrMagnitude;
                float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(at - a, d) / L2) : 0f;
                float dd = (a + d * t - at).sqrMagnitude;
                if (dd < best) { best = dd; sX = e.s[i] + (e.s[i + 1] - e.s[i]) * t; }
            }
            return sX;
        }

        /// <summary>Tools: the level crossings' tracks in the city, and the sets of hardware (one approach's stop line, marking, mast and
        /// gate) PC132 stood and this round stands. Solved first.</summary>
        public static void HardwareCensus(CityMap map, out int tracks, out int setsOld, out int setsNew)
        {
            tracks = setsOld = setsNew = 0;
            foreach (var c in Crossings)
            {
                if (c.kind != "AT-GRADE" || c.edge < 0 || c.way == null || c.way.st == null || c.way.st[(c.i0 + c.i1) / 2] != StCross || !InCity(map, c.at)) continue;
                var e = map.edges[c.edge]; float sX = ArcOf(e, c.at); tracks++;
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    if (e.oneway && dir < 0) continue;
                    setsOld++; if (FirstTrack(e, c, sX, dir)) setsNew++;
                }
            }
        }

        /// <summary>Is this track the first one traffic arriving in direction <paramref name="dir"/> meets at its crossing: no other level
        /// crossing of the same road within <see cref="OneCrossingM"/> before it? (Two ways that cross at one place: the lower id.)</summary>
        static bool FirstTrack(CityMap.Edge e, Crossing c, float sX, int dir)
        {
            foreach (var o in Crossings)
            {
                if (o == c || o.edge != c.edge || o.kind != "AT-GRADE" || o.way == null || o.way.st == null || o.way.st[(o.i0 + o.i1) / 2] != StCross) continue;
                float back = (sX - ArcOf(e, o.at)) * dir;
                if ((back > 0.5f && back < OneCrossingM) || (Mathf.Abs(back) <= 0.5f && o.way.id < c.way.id)) { StatSetsMerged++; return false; }
            }
            return true;
        }

        /// <summary>A white paint quad on the road: across a..b (right +), along f0..f1 (forward +) from centre c.</summary>
        static void Paint(CityMap.Edge e, float s, Vector2 c, Vector2 fwd, Vector2 right, float a, float b, float f0, float f1)
        {
            Vector2 p0 = c + right * a + fwd * f0, p1 = c + right * b + fwd * f0, p2 = c + right * b + fwd * f1, p3 = c + right * a + fwd * f1;
            Quad(P(p0, RoadOrEdgeY(e, p0, s) + PaintUpM), P(p1, RoadOrEdgeY(e, p1, s) + PaintUpM), P(p2, RoadOrEdgeY(e, p2, s) + PaintUpM), P(p3, RoadOrEdgeY(e, p3, s) + PaintUpM), Vector3.up,
                 R(UvWhite, 0f, 0f), R(UvWhite, 1f, 0f), R(UvWhite, 1f, 1f), R(UvWhite, 0f, 1f));
        }

        /// <summary>A paint quad from four corners (the X's legs).</summary>
        static void PaintQuad(CityMap.Edge e, float s, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
        {
            Quad(P(p0, RoadOrEdgeY(e, p0, s) + PaintUpM), P(p1, RoadOrEdgeY(e, p1, s) + PaintUpM), P(p2, RoadOrEdgeY(e, p2, s) + PaintUpM), P(p3, RoadOrEdgeY(e, p3, s) + PaintUpM), Vector3.up,
                 R(UvWhite, 0f, 0f), R(UvWhite, 1f, 0f), R(UvWhite, 1f, 1f), R(UvWhite, 0f, 1f));
        }

        static readonly string[] GlyphR = { "XXXX.", "X...X", "X...X", "XXXX.", "X.X..", "X..X.", "X...X" };

        /// <summary>The RXR pavement marking (MUTCD Fig. 8B-6, elongated for the driver): an X the lane's width and 6 m long,
        /// lines 0.4 m; an R 1.8 m tall either side of the X's middle; 0.6 m transverse lines at both ends.</summary>
        static void Rxr(CityMap.Edge e, float s, Vector2 c, Vector2 fwd, Vector2 right, float w)
        {
            float hl = 3.0f, hw = w * 0.5f, lw = 0.2f;
            // the X's two legs
            for (int k = -1; k <= 1; k += 2)
            {
                Vector2 a = c - fwd * hl - right * hw * k, b = c + fwd * hl + right * hw * k;
                var u = (b - a).normalized; var n = new Vector2(-u.y, u.x) * lw;
                PaintQuad(e, s, a - n, b - n, b + n, a + n);
            }
            // the transverse lines (just past both ends)
            Paint(e, s, c, fwd, right, -hw, hw, hl + 0.6f, hl + 1.2f);
            Paint(e, s, c, fwd, right, -hw, hw, -hl - 1.2f, -hl - 0.6f);
            // the two R's: rows run toward the crossing (row 0 farthest), columns left to right
            float cellW = Mathf.Min(0.14f, hw * 0.3f / 5f), cellL = 1.8f / 7f;
            for (int side = -1; side <= 1; side += 2)
            {
                var rc = c + right * (side * hw * 0.55f);
                for (int row = 0; row < 7; row++)
                {
                    string r = GlyphR[row];
                    int col = 0;
                    while (col < 5)
                    {
                        if (r[col] != 'X') { col++; continue; }
                        int c0 = col; while (col < 5 && r[col] == 'X') col++;
                        float a = (c0 - 2.5f) * cellW, b = (col - 2.5f) * cellW;
                        float f1 = 0.9f - row * cellL, f0 = f1 - cellL;
                        Paint(e, s, rc, fwd, right, a, b, f0, f1);
                    }
                }
            }
        }

        static void Box3(Vector3 c, Vector3 ax, Vector3 ay, Vector3 az, Rect uv)
        {
            // ax, ay, az: half axes; four sides and the top
            Vector3[] f = { ax, -ax, az, -az };
            foreach (var n in f)
            {
                var side = Vector3.Cross(Vector3.up, n).normalized * (n == ax || n == -ax ? az.magnitude : ax.magnitude);
                Vector3 o = c + n;
                Quad(o - side - ay, o + side - ay, o + side + ay, o - side + ay, n, R(uv, 0f, 0f), R(uv, 1f, 0f), R(uv, 1f, 1f), R(uv, 0f, 1f));
            }
            Quad(c + ay - ax - az, c + ay + ax - az, c + ay + ax + az, c + ay - ax + az, Vector3.up, R(uv, 0f, 0f), R(uv, 1f, 0f), R(uv, 1f, 1f), R(uv, 0f, 1f));
        }

        /// <summary>A flat board facing <paramref name="face"/> with its back (two quads).</summary>
        static void Board(Vector3 c, Vector3 along, Vector3 up, Vector3 face, Rect front, Rect back)
        {
            Quad(c - along - up, c + along - up, c + along + up, c - along + up, face, R(front, 0f, 0f), R(front, 1f, 0f), R(front, 1f, 1f), R(front, 0f, 1f));
            var cb = c - face.normalized * 0.01f;
            Quad(cb - along - up, cb + along - up, cb + along + up, cb - along + up, -face, R(back, 0f, 0f), R(back, 1f, 0f), R(back, 1f, 1f), R(back, 0f, 1f));
        }

        /// <summary>The mast: a galvanized post, the crossbuck at the top, the black crossarm with two flashers facing
        /// the driver, the gate mechanism and its arm raised (straight up beside the post).</summary>
        static void Mast(Vector2 foot, float y0, Vector2 fwd2, Vector2 right2, float armL)
        {
            var b = P(foot, y0);
            var fwd = new Vector3(fwd2.x, 0f, fwd2.y); var right = new Vector3(right2.x, 0f, right2.y);
            var face = -fwd;   // toward the driver
            // the post
            Box3(b + Vector3.up * 2.05f, right * 0.06f, Vector3.up * 2.25f, fwd * 0.06f, UvGalv);
            // the crossbuck (48 x 9 in boards at right angles), RAILROAD falling to the right, CROSSING rising
            var cb = b + Vector3.up * 3.75f - fwd * 0.09f;
            var d1 = (right * 0.7071f - Vector3.up * 0.7071f); var d2 = (right * 0.7071f + Vector3.up * 0.7071f);
            var u1 = Vector3.Cross(face, d1).normalized; var u2 = Vector3.Cross(face, d2).normalized;
            Board(cb, d1 * 0.61f, u1 * 0.115f, face, UvBoardRail, UvGalv);
            Board(cb - fwd * 0.015f, d2 * 0.61f, u2 * 0.115f, face, UvBoardCross, UvGalv);
            // the crossarm and the two flashers (12 in roundels on 20 in backplates)
            var ca = b + Vector3.up * 2.85f - fwd * 0.08f;
            Box3(ca, right * 0.8f, Vector3.up * 0.05f, fwd * 0.05f, UvBlack);
            for (int k = -1; k <= 1; k += 2)
                Board(ca + right * (0.62f * k) - fwd * 0.07f, right * 0.25f, Vector3.up * 0.25f, face, UvFlasher, UvBlack);
            // the gate mechanism on the road side, and its arm raised
            var mech = b + Vector3.up * 1.15f - right * 0.28f;
            Box3(mech, right * 0.18f, Vector3.up * 0.35f, fwd * 0.22f, UvBlack);
            var arm = mech - right * 0.22f + Vector3.up * (0.2f + armL * 0.5f);
            Board(arm, Vector3.up * (armL * 0.5f), right * 0.05f, face, UvGate, UvGate);
        }

        /// <summary>The tile being built (its prop sockets).</summary>
        static CityMeshes.TileMeshes tileTm;

        /// <summary>One blade of a crossbuck, facing <paramref name="face"/>: its reader sees <paramref name="rgt"/> to the right; the legend
        /// runs up to the right (slope +1) or down to the right (-1) with the letters' tops toward the sky.</summary>
        static void Blade(Vector3 c, Vector3 face, Vector3 rgt, float halfL, float halfH, float slope, Rect uv)
        {
            Vector3 read = (rgt + Vector3.up * slope).normalized, top = (Vector3.up - rgt * slope).normalized;
            Quad(c - read * halfL - top * halfH, c + read * halfL - top * halfH, c + read * halfL + top * halfH, c - read * halfL + top * halfH, face,
                 R(uv, 0f, 0f), R(uv, 1f, 0f), R(uv, 1f, 1f), R(uv, 0f, 1f));
        }

        /// <summary>A flasher's round background (an octagon, 24 in across) with its lens, facing <paramref name="face"/>.</summary>
        static void Disc(Vector3 c, Vector3 face, Vector3 rgt, float r)
        {
            const float k = 0.4142f;
            Vector3 X = rgt * r, Y = Vector3.up * r;
            Vector2 U(float x, float y) => R(UvFlasher, 0.5f + 0.5f * x, 0.5f + 0.5f * y);
            Quad(c - X - Y * k, c + X - Y * k, c + X + Y * k, c - X + Y * k, face, U(-1f, -k), U(1f, -k), U(1f, k), U(-1f, k));
            Quad(c - X + Y * k, c + X + Y * k, c + X * k + Y, c - X * k + Y, face, U(-1f, k), U(1f, k), U(k, 1f), U(-k, 1f));
            Quad(c - X * k - Y, c + X * k - Y, c + X - Y * k, c - X - Y * k, face, U(-k, -1f), U(k, -1f), U(1f, -k), U(-1f, -k));
        }

        /// <summary>(RAIL-1219, slide 8: "railroad crossing signs wrong and upside down") The gate assembly of one approach, on the
        /// driver's right: the kit's model where it has one (CityPropKit.RxrGate, its front toward the driver), else drawn here: a 5 in
        /// galvanized mast on its base, the crossbuck at 13 ft READ UPRIGHT FROM BOTH SIDES (PC132 laid each board's legend with its top
        /// toward the ground, so the words stood mirrored), two pairs of 12 in flashers on round backgrounds back to back at 8 ft, the
        /// bell on top, the gate mechanism at 4 ft on the road side and its arm raised.</summary>
        static void Mast19(Vector2 foot, float y0, Vector2 fwd2, Vector2 right2, float armL, float roadside = 1f)
        {
            var b = P(foot, y0);
            if (roadside > 0f && tileTm != null && CityPropKit.Socket(tileTm.props, CityPropKit.RxrGate, b, -fwd2, 0f, White, false)) return;
            var fwd = new Vector3(fwd2.x, 0f, fwd2.y); var right = new Vector3(right2.x, 0f, right2.y);
            var face = -fwd;   // toward the driver
            // the base and the mast
            Box3(b + Vector3.up * 0.25f, right * 0.2f, Vector3.up * 0.25f, fwd * 0.2f, UvGalv);
            Box3(b + Vector3.up * 2.3f, right * 0.065f, Vector3.up * 2.5f, fwd * 0.065f, UvGalv);
            // the bell
            Box3(b + Vector3.up * 4.92f, right * 0.13f, Vector3.up * 0.12f, fwd * 0.13f, UvGalv);
            // the crossbuck (48 x 9 in blades at right angles): RAILROAD falls to the reader's right, CROSSING rises, on both faces
            // (two crossbucks back to back, one each side of the mast)
            var cb = b + Vector3.up * 4.0f;
            Blade(cb + face * 0.085f, face, right, 0.61f, 0.115f, -1f, UvBoardRail);
            Blade(cb + face * 0.1f, face, right, 0.61f, 0.115f, 1f, UvBoardCross);
            Blade(cb - face * 0.085f, -face, -right, 0.61f, 0.115f, -1f, UvBoardRail);
            Blade(cb - face * 0.1f, -face, -right, 0.61f, 0.115f, 1f, UvBoardCross);
            // the crossarm and the flashers, a pair facing each way
            var ca = b + Vector3.up * 2.45f;
            Box3(ca, right * 0.42f, Vector3.up * 0.04f, fwd * 0.04f, UvBlack);
            for (int k = -1; k <= 1; k += 2)
            {
                var lc = ca + right * (0.38f * k);
                Box3(lc, right * 0.13f, Vector3.up * 0.13f, fwd * 0.11f, UvBlack);          // the lamp's housing
                Disc(lc + face * 0.12f, face, right, 0.305f);
                Disc(lc - face * 0.12f, -face, -right, 0.305f);
            }
            // the gate mechanism on the road side, its counterweights behind, and the arm raised (5 degrees off upright, over the road)
            right *= roadside;   // (MEDIANS-1222) -1: the mast stands in the median, the road on the driver's right of it
            var mech = b + Vector3.up * 1.2f - right * 0.3f;
            Box3(mech, right * 0.2f, Vector3.up * 0.3f, fwd * 0.2f, UvGalv);
            Box3(mech + right * 0.75f + Vector3.up * 0.02f, right * 0.42f, Vector3.up * 0.11f, fwd * 0.26f, UvBlack);
            var up5 = (Vector3.up - right * 0.087f).normalized;
            var arm = mech - fwd * 0.24f + up5 * (armL * 0.5f);
            Board(arm, up5 * (armL * 0.5f), Vector3.Cross(up5, face).normalized * 0.05f, face, UvGate, UvGate);
        }

        /// <summary>A streetcar's rails in the lane from station i to i+1: the two heads and their flangeways, flush on the drawn road.</summary>
        static void EmitEmbedded(Way w, int i)
        {
            int j = i + 1;
            float g = Gauge * 0.5f, fw = FlangeW, h = HeadW;
            float[] cut = { g + h, g, g - fw, -(g - fw), -g, -(g + h) };
            Rect[] uv = { UvHeadLane, UvTie, default, UvTie, UvHeadLane };
            float u0 = (i & 1) == 0 ? 0f : 1f, u1 = 1f - u0;
            for (int k = 0; k < uv.Length; k++)
            {
                if (k == 2) continue;   // between the flangeways: the road itself
                Vector2 a0 = w.p[i] + w.nrm[i] * cut[k], a1 = w.p[i] + w.nrm[i] * cut[k + 1];
                Vector2 b0 = w.p[j] + w.nrm[j] * cut[k], b1 = w.p[j] + w.nrm[j] * cut[k + 1];
                float ya0 = Flush(a0, w.tor[i]), ya1 = Flush(a1, w.tor[i]), yb0 = Flush(b0, w.tor[j]), yb1 = Flush(b1, w.tor[j]);
                if (k == 0 || k == 4) { Air(PHead, k == 0 ? 0 : 1, a0, ya0 - FlushM, w, i); Air(PHead, k == 0 ? 0 : 1, b0, yb0 - FlushM, w, j); }
                Quad(P(a0, ya0), P(b0, yb0), P(b1, yb1), P(a1, ya1), Vector3.up,
                     R(uv[k], u0, 0f), R(uv[k], u1, 0f), R(uv[k], u1, 1f), R(uv[k], u0, 1f));
            }
        }

        /// <summary>A JUNCTION MOUTH (12-04 follow-up): arc position s on edge ei lies within a junction's patch, its crosswalk
        /// and stop bar (CitySignals.CrossStopBackM past the trim), or <paramref name="extra"/> beyond them.</summary>
        public static bool InMouth(CityMap map, CityMeshes.Trims trims, int ei, float s, float extra)
        {
            if (trims == null || trims.patch == null || trims.atA == null || ei < 0) return false;
            var e = map.edges[ei];
            float band = CitySignals.CrossStopBackM + extra;
            if (e.a >= 0 && e.a < trims.patch.Length && trims.patch[e.a] && s < trims.atA[ei] + band) return true;
            if (e.b >= 0 && e.b < trims.patch.Length && trims.patch[e.b] && s > e.length - trims.atB[ei] - band) return true;
            return false;
        }

        /// <summary>Tools: the approaches of an at-grade crossing whose stop line / RXR the junction mouth rule left out.</summary>
        public static void MouthCensus(CityMap map, CityMeshes.Trims trims, Crossing c, out int stops, out int rxrs)
        {
            stops = rxrs = 0;
            if (c.edge < 0) return;
            var e = map.edges[c.edge]; var w = c.way;
            float best = float.MaxValue, sX = 0f;
            for (int i = 0; i + 1 < e.pts.Length; i++)
            {
                Vector2 a = e.pts[i], d = e.pts[i + 1] - a;
                float L2 = d.sqrMagnitude;
                float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(c.at - a, d) / L2) : 0f;
                float dd = (a + d * t - c.at).sqrMagnitude;
                if (dd < best) { best = dd; sX = e.s[i] + (e.s[i + 1] - e.s[i]) * t; }
            }
            var tg = e.TangentAt(sX);
            int mi = (c.i0 + c.i1) / 2;
            var trackDir = new Vector2(w.nrm[mi].y, -w.nrm[mi].x);
            float sin = Mathf.Max(0.35f, Mathf.Abs(tg.x * trackDir.y - tg.y * trackDir.x));
            float half = Gauge * 0.5f + HeadW;
            for (int dir = -1; dir <= 1; dir += 2)
            {
                if (e.oneway && dir < 0) continue;
                float sStop = sX - dir * (half + StopFromRailM) / sin;
                if (sStop < 0f || sStop > e.length) continue;
                if (InMouth(map, trims, c.edge, sStop, MouthClearM)) stops++;
                float sR = sStop - dir * RxrBackM;
                if (sR > 6f && sR < e.length - 6f && (InMouth(map, trims, c.edge, sR - 4.5f, MouthClearM) || InMouth(map, trims, c.edge, sR + 4.5f, MouthClearM))) rxrs++;
            }
        }

        static float Flush(Vector2 p, float fallback)
        {
            float y = RoadSurfaceY(p, fallback - FlushM);
            return float.IsNaN(y) ? fallback : y + FlushM;
        }

        // ---- the census (tools) --------------------------------------------------------------------------
        /// <summary>Every way solved: km mapped and drawn by kind, the crossings by kind.</summary>
        public static string Census(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld)
        {
            Load();
            Crossings.Clear();
            foreach (var w in ways) w.solved = false;
            SolveAll(map, trims, bld);
            var inv = CultureInfo.InvariantCulture;
            var mapped = new Dictionary<string, float>();
            var drawn = new Dictionary<string, float>();
            foreach (var w in ways)
            {
                string key = KindName(w.kind) + "/" + w.service + (w.bridge ? "/bridge" : "") + (w.tunnel ? "/tunnel" : "");
                float inCity = 0f, d = 0f;
                for (int i = 0; i < w.n; i++)
                {
                    float L = Vector2.Distance(w.p[i], w.p[i + 1]);
                    if (!InCity(map, (w.p[i] + w.p[i + 1]) * 0.5f)) continue;
                    inCity += L;
                    if (w.st[i] != StNone && w.st[i + 1] != StNone && w.Drawn && !w.tunnel) d += L;
                }
                mapped[key] = (mapped.TryGetValue(key, out var x) ? x : 0f) + inCity;
                drawn[key] = (drawn.TryGetValue(key, out var y) ? y : 0f) + d;
            }
            var sb = new System.Text.StringBuilder();
            sb.Append("RAIL CENSUS (km in the road graph's box: mapped | drawn)\n");
            var keys = new List<string>(mapped.Keys); keys.Sort();
            foreach (var k in keys) sb.Append(string.Format(inv, "  {0,-34} {1,8:0.00} {2,8:0.00}\n", k, mapped[k] / 1000f, drawn[k] / 1000f));
            var byKind = new Dictionary<string, int>();
            foreach (var c in Crossings) byKind[c.kind] = (byKind.TryGetValue(c.kind, out var q) ? q : 0) + 1;
            sb.Append("CROSSINGS by kind:");
            foreach (var kv in byKind) sb.Append(" " + kv.Key + " " + kv.Value);
            sb.Append("\n");
            return sb.ToString();
        }

        public static string KindName(byte k) => k == KRail ? "rail" : k == KLight ? "light_rail" : k == KTram ? "tram" : k == KDisused ? "disused" : k == KAbandoned ? "abandoned" : "other";

        /// <summary>Tools (12-05): every run of stations whose rails lie in a road (a streetcar in its lane, a level
        /// crossing) with a road DECK over them: where the rails were laid on the deck overhead before the 12-05 fix.</summary>
        public static string UnderDecks(CityMap map)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            int runs = 0; float metres = 0f;
            foreach (var w in Ways)
            {
                if (!w.solved || !w.Drawn || w.tunnel || w.p == null) continue;
                int i = 0;
                while (i <= w.n)
                {
                    bool Under(int k)
                    {
                        if (w.st[k] != StEmbed && w.st[k] != StCross) return false;
                        Roads(map, w.p[k], out _, out _, out _, out float dk, out _);
                        return !float.IsNaN(dk) && dk > w.tor[k] + 1f;
                    }
                    if (!Under(i)) { i++; continue; }
                    int j = i; while (j + 1 <= w.n && Under(j + 1)) j++;
                    Roads(map, w.p[(i + j) / 2], out int ei, out _, out _, out float deckY, out int de);
                    var e = ei >= 0 ? map.edges[ei] : null; var d = de >= 0 ? map.edges[de] : null;
                    runs++; metres += (j - i + 1) * StepM;
                    sb.Append(string.Format(inv, "  w{0} {1} st {2}-{3} ({4:0} m) at ({5:0.0}, {6:0.0}) rails {7:0.00}, deck {8:0.00}: '{9}' under '{10}'\n",
                        w.id, KindName(w.kind), i, j, (j - i + 1) * StepM, w.p[(i + j) / 2].x, w.p[(i + j) / 2].y, w.tor[(i + j) / 2], deckY,
                        e != null ? (string.IsNullOrEmpty(e.name) ? "(unnamed)" : e.name) : "?", d != null ? (string.IsNullOrEmpty(d.name) ? (d.link ? "(ramp)" : "(unnamed)") : d.name) : "?"));
                    i = j + 1;
                }
            }
            return string.Format(inv, "RAILS IN A ROAD WITH A DECK OVERHEAD: {0} runs, {1:0} m\n", runs, metres) + sb;
        }

        /// <summary>Tools (12-05, the owner's "railroad tracks going up into the air" on West Trade Street): every solved,
        /// drawn way's stations within r of c, with what the solve saw there: how far past the pavement, the state, the top
        /// of rail, the ground, the road's height, and EVERY road edge near the station (also the ones the solve skips:
        /// tunnel, deck, elevated).</summary>
        public static string DumpNear(CityMap map, Vector2 c, float r)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            sb.Append(string.Format(inv, "STATIONS within {0:0} m of ({1:0.0}, {2:0.0}): way kind i | x z | past | st | tor | ground | roadY | step to the next || roads within 12 m (name cls tunnel bridge elevated layer width y past)\n", r, c.x, c.y));
            var near = new HashSet<int>();
            foreach (var w in Ways)
            {
                if (!w.solved || !w.Drawn || w.tunnel || w.p == null || w.tor == null) continue;
                if (w.max.x < c.x - r || w.max.y < c.y - r || w.min.x > c.x + r || w.min.y > c.y + r) continue;
                for (int i = 0; i <= w.n; i++)
                {
                    if ((w.p[i] - c).sqrMagnitude > r * r) continue;
                    string stName = w.st[i] == StDress ? "dress" : w.st[i] == StCross ? "cross" : w.st[i] == StNone ? "none" : "embed";
                    sb.Append(string.Format(inv, "w{0} {1}{2} {3} | {4:0.0} {5:0.0} | {6} | {7} | {8:0.00} | {9:0.00} | {10} | {11}",
                        w.id, KindName(w.kind), w.bridge ? "/bridge" : "", i, w.p[i].x, w.p[i].y,
                        w.past != null && w.past[i] < 1e6f ? w.past[i].ToString("0.00", inv) : "far", stName, w.tor[i], w.g[i],
                        float.IsNaN(w.roadY[i]) ? "NaN" : w.roadY[i].ToString("0.00", inv),
                        i < w.n ? (w.tor[i + 1] - w.tor[i]).ToString("+0.00;-0.00", inv) : "-"));
                    near.Clear();
                    map.EdgeSegsInRect(w.p[i] - Vector2.one * 12f, w.p[i] + Vector2.one * 12f, near);
                    var seen = new HashSet<int>();
                    foreach (int packed in near)
                    {
                        int ei = packed >> 12, si = packed & 0xFFF;
                        var e = map.edges[ei];
                        if (si + 1 >= e.pts.Length || !seen.Add(ei)) continue;
                        Vector2 a = e.pts[si], d = e.pts[si + 1] - a;
                        float L2 = d.sqrMagnitude;
                        float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(w.p[i] - a, d) / L2) : 0f;
                        float ps = Vector2.Distance(w.p[i], a + d * t) - e.PaveHalf;
                        if (ps > 12f) continue;
                        float s = e.s[si] + (e.s[si + 1] - e.s[si]) * t;
                        sb.Append(string.Format(inv, " || '{0}' cls {1}{2}{3}{4} layer {5} w {6:0.0} y {7:0.00} past {8:0.00}",
                            string.IsNullOrEmpty(e.name) ? (e.link ? "(ramp)" : "(unnamed)") : e.name, e.cls,
                            e.tunnel ? " TUNNEL" : "", e.bridge ? " BRIDGE" : "", e.ElevatedAt(s) ? " ELEVATED" : "", e.layer, e.width, e.YAt(s), ps));
                    }
                    sb.Append("\n");
                }
            }
            return sb.ToString();
        }
    }
}
