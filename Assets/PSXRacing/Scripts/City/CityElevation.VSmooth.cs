using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE DRAWN PROFILE: vertical curves on every grade break (2026-10-25).
    ///
    /// The owner, from a night race through Charlotte at ~150 mph: "Every bump
    /// in the road is angular instead of rounded/smooth and causes harsh
    /// bottoming out ... Roads need to be smoothed, no harsh angles to adjust
    /// height/elevation, ever."
    ///
    /// The solve's heights live at 10 m stations and every reader joined them
    /// with straight lines, so every station was a grade break: the 4.5% feet
    /// of a crossing's hump and of a raised node's cone, the trench V under a
    /// street bridge, a ramp's 8% climb-out off its seat, the DEM's cell
    /// breaks, two arms meeting at a node. The crest limiter (VerticalCurves)
    /// spreads a crest over stations, but each station is still a corner, and
    /// sags it leaves alone - and a sag is where a car at speed bottoms out.
    ///
    /// Three earlier attempts rounded sags INSIDE the solve (PSX_CITY_VSAG,
    /// raise-only sags, designed trench cuts) and each pumped against the
    /// solve's pins: decks that may only rise, seats that may not move,
    /// clearances. So this is a PRESENTATION pass, after the solve has
    /// settled, that never feeds back into it. The stations stay exactly as
    /// solved (stS/stY, and every audit that reads them); the edge gets a
    /// fine drawn profile (<see cref="CityMap.Edge.vS"/>) that YAt returns, so
    /// the ribbon, its collider, the paint, verges, decks, the land graded to
    /// the road, the props and every path all read one curved surface.
    ///
    /// THE CURVES. Along every chain of edges - through two-arm nodes, and
    /// through each junction's MAJOR through pair (the one the junction
    /// landings keep level across) - each break A at a station or node gets a
    /// symmetric parabolic vertical curve of length L centred on it:
    ///     y += A / (2L) (L/2 - |u - u_k|)^2 inside the window.
    /// The sum of those is C1 everywhere (each one cancels its own corner),
    /// its curvature A/L, so L = R A gives radius R: AASHTO's comfort radius
    /// at the road's design speed for a sag (VerticalMph, SagComfortR), the
    /// crest limiter's own radius for a crest (CrestR). A sag's curve lies
    /// inside its V - it only RAISES - and a crest's lowers, by A L / 8.
    ///
    /// WHAT MAY NOT MOVE, and how far: each window is shortened until the
    /// sum respects every station's bounds -
    ///   - under a deck, the road below may rise only while the clearance
    ///     stays over ClearanceM - 0.1 m (and never where it is already less);
    ///     the deck over it may fall 3 cm at most, never under that floor;
    ///   - on structure, over a water span or a creek pipe: 3 cm of lowering;
    ///   - where a deck or structure holds the curve's own side, the other
    ///     side makes room: a trench's floor is DUG round its break (up to
    ///     0.6 m, eased back over tapers adding at most 1.5% of grade) or a
    ///     crest on a deck LIFTED, only where nothing holds that side;
    ///   - a SEATED station (a ramp, or a street branch, inside its host's
    ///     pavement) follows its host's drawn profile to within 4 cm: the
    ///     host's change is carried onto the branch and eased off past the
    ///     seat (a C1 Hermite), and the branch's own curves stay within 4 cm;
    ///   - otherwise a sag rises at most 1.0 m on a freeway or a ramp, 0.5 m
    ///     on a street (its driveways and buildings stay where they are), and
    ///     a crest falls at most 0.15 m (the land is graded to the drawn
    ///     road, so neither opens a gap);
    ///   - a window never runs past a chain's end (a dead end, a minor arm at
    ///     its junction), so an end keeps its height and grade - except that a
    ///     minor arm takes its junction's change (the major road's height and
    ///     cross-grade at the node) and eases it off the same way as a seat.
    /// What a window could not have (its radius under the need, and why) is
    /// listed for the audit (<see cref="VsCapped"/>).
    ///
    /// THE KNOTS. Between two breakpoints (stations, window ends, ease ends)
    /// the curvature is a constant sum, so each piece is cut into as many
    /// chords as keep the grade change from one to the next under
    /// <see cref="VsKnotTheta"/> (0.45%), and no shorter than 0.6 m (the tile
    /// builder merges sections closer than 0.5 m). CityMeshes samples the
    /// ribbon at every knot (<see cref="CityMap.Edge.ProfileKnots"/>), so the
    /// drawn surface IS this profile. An edge that needed nothing keeps
    /// vS = null and draws exactly as before.
    ///
    /// PSX_CITY_VSMOOTH=0 switches it off (the A/B; <see cref="ApplyVSmooth"/>
    /// switches it in the editor without a re-solve).
    /// </summary>
    public static partial class CityElevation
    {
        public static bool VSmoothOn = System.Environment.GetEnvironmentVariable("PSX_CITY_VSMOOTH") != "0";

        /// <summary>
        /// THE CHAINS ARE DRAWN IN LIVE'S ORDER (Five Points rounds 5-6). The
        /// order was a List.Sort by priority alone - an unstable sort, so chains
        /// of equal priority (most of the city: one class, one width) came out
        /// in a permutation that depends on EVERY chain in the list. A change at
        /// Five Points only (7 edges' stations, one node) re-dealt that
        /// permutation city-wide, and where two equal chains meet at a node the
        /// one drawn second eases from the first: 225 edges 0.5-20 km away
        /// drew a different profile (Editor/ElevDiffProbe; the solve itself
        /// moved only the 7), e.g. a 4.1 -> 11.3 cm road step at (-8143,-5214).
        /// Round 5 broke ties by the lower edge index: local, but a NEW deal of
        /// its own against live (a 10 cm step at Chestnut Lane n7585, Arrowood
        /// n703 10.0 -> 11.8 cm) - where two chains each end on the other's
        /// junction (a cycle) whichever is drawn first wins, and live's
        /// permutation is the one every road outside Five Points was checked on.
        /// Round 6 keeps live's permutation itself: <see cref="VsOrderData"/>
        /// (CityElevation.VsOrderList.cs, baked by Editor/ElevDiffProbe.BakeVsOrder
        /// from live's own sort) ranks each chain by its place in live's sorted
        /// list, keyed by its edges, so every chain live had is drawn in live's
        /// order whatever changes elsewhere. A chain live did not have (a road
        /// whose own data changed, so its chain is another chain) takes the
        /// rank of the live chain whose lowest edge it now holds - the chain it
        /// replaces (chains partition the edges, so only a chain that is gone
        /// can match) - and any other goes after the live chains of its
        /// priority, by its lowest edge. A table
        /// for another export (edge or node counts) is not used: the round-5
        /// rule stands in, and the medians gate fails until it is rebaked.
        /// PSX_CITY_VS_ORDER=0: the old unstable sort; =stable: round 5's rule.
        /// </summary>
        public static readonly string VsOrderMode = (System.Environment.GetEnvironmentVariable("PSX_CITY_VS_ORDER") ?? "").Trim().ToLowerInvariant();
        public static bool VsOrderStable => VsOrderMode != "0";
        /// <summary>PSX_CITY_VS_ORDER_DUMP=path: each pass writes its chains'
        /// keys in the sorted order (one per line: key, priority, first edge) - the bake's input.</summary>
        static readonly string vsOrderDump = System.Environment.GetEnvironmentVariable("PSX_CITY_VS_ORDER_DUMP");
        /// <summary>How the last pass ordered its chains (the census reports it).</summary>
        public static string VsOrderUsed { get; private set; } = "";
        /// <summary>The chains the last pass placed by the table, and those it did not.</summary>
        public static int VsOrderPlaced, VsOrderNew;
        /// <summary>A chain's key: its lowest edge index (high 32 bits) and an
        /// FNV-1a of its links in travel order (edge, direction).</summary>
        public static long VsChainKey(List<int> edges, List<bool> fwd)
        {
            uint h = 2166136261u; int m = int.MaxValue;
            for (int i = 0; i < edges.Count; i++)
            {
                uint v = (uint)(edges[i] * 2 + (fwd[i] ? 1 : 0));
                for (int k = 0; k < 4; k++) { h ^= (v >> (8 * k)) & 0xFF; h *= 16777619u; }
                m = Mathf.Min(m, edges[i]);
            }
            return ((long)m << 32) | h;
        }
        static Dictionary<long, int> vsOrderRank;
        /// <summary>The baked table's lowest edge -> live rank (a replaced chain's place).</summary>
        static Dictionary<int, int> vsOrderRankByEdge;
        /// <summary>The baked table as key -> live rank, or null where it is not this export's.</summary>
        static Dictionary<long, int> VsOrderRank(CityMap map)
        {
            if (map.listEdges != VsOrderEdges || map.listNodes != VsOrderNodes || VsOrderData.Length == 0) return null;
            if (vsOrderRank == null)
            {
                vsOrderRank = new Dictionary<long, int>(VsOrderData.Length);
                vsOrderRankByEdge = new Dictionary<int, int>(VsOrderData.Length);
                for (int i = 0; i < VsOrderData.Length; i++) { vsOrderRank[VsOrderData[i]] = i; vsOrderRankByEdge[(int)(VsOrderData[i] >> 32)] = i; }
            }
            return vsOrderRank;
        }
        /// <summary>The chains the last pass placed in a replaced chain's rank ("e&lt;lowest&gt;-&gt;rank").</summary>
        public static readonly List<string> VsOrderReplaced = new List<string>();
        /// <summary>Is the compiled order table for this export's edge and node
        /// counts (the medians gate checks its hash and the placed count too)?</summary>
        public static bool VsOrderTableFits(CityMap map) => VsOrderRank(map) != null;
        /// <summary>The most rounds a stale chain end is redrawn in: live's 3
        /// (PSX_CITY_VS_ROUNDS). Round 5 tried 12 with a per-chain cap of 4:
        /// 31 -> 2 ends off their node, but it re-dealt 517 drawn edges against
        /// live city-wide, so it is not the default. The 31 ends live leaves
        /// off (Potter Road n8685 58 cm, Chestnut Lane n7585 26 cm) are a live
        /// fault for a city-wide round of its own.</summary>
        public static int VsRedrawRounds = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_CITY_VS_ROUNDS"), out int vr) && vr >= 0 ? vr : 3;
        /// <summary>The most times one chain is redrawn (PSX_CITY_VS_PERCHAIN;
        /// with live's 3 rounds the rounds alone bound it, as in live).</summary>
        public static int VsRedrawPerChain = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_CITY_VS_PERCHAIN"), out int vp) && vp > 0 ? vp : 4;
        /// <summary>What the last presentation pass did, for the load log and the audits.</summary>
        public static string VSmoothReport { get; private set; } = "";
        public static bool VSmoothApplied { get; private set; }
        /// <summary>PSX_VS_DUMP="e1,e2": the chains holding these edges, point
        /// by point, with their eases, shifts and curves (the census writes it).</summary>
        public static readonly System.Text.StringBuilder VsDump = new System.Text.StringBuilder();
        static readonly HashSet<int> vsDumpEdges = ParseDump();
        static HashSet<int> ParseDump()
        {
            var h = new HashSet<int>();
            foreach (var t in (System.Environment.GetEnvironmentVariable("PSX_VS_DUMP") ?? "").Split(','))
                if (int.TryParse(t.Trim().TrimStart('e'), out int v)) h.Add(v);
            return h;
        }
        public static float VSmoothMs { get; private set; }
        /// <summary>Diagnostics (Editor/ElevDiffProbe): every edge end the
        /// census found off its node by more than 1 cm - node, edge, end, the
        /// end's change less the node's, and its chain, the chain's place in
        /// the order and its priority.</summary>
        public static readonly List<(int node, int edge, int end, float off, int chain, int pos, float prio)> VsEndsOff = new List<(int, int, int, float, int, int, float)>();
        /// <summary>The node heights as the solve left them (the pass moves a
        /// node with the curve through it; switching off puts them back).</summary>
        static float[] nodeYSolved;

        /// <summary>A curve that got less than its road needs (L &lt; R A): the
        /// edge and arc position of its centre, the break, its length and the
        /// length it wanted, and what stopped it.</summary>
        public struct VsFillet { public int edge; public float s, A, L, Lwant; public byte cause; }
        public static readonly List<VsFillet> VsCapped = new List<VsFillet>();
        public const byte VsCauseEnds = 1, VsCauseDeck = 2, VsCauseSeat = 3, VsCauseRaise = 4, VsCauseLower = 5, VsCauseStructure = 6, VsCauseMaxL = 7;
        public static string VsCauseName(byte c) =>
            c == VsCauseEnds ? "chain end (junction or dead end)" : c == VsCauseDeck ? "deck clearance" : c == VsCauseSeat ? "seated on its host"
            : c == VsCauseRaise ? "raise cap" : c == VsCauseLower ? "lowering cap" : c == VsCauseStructure ? "on structure / pipe" : c == VsCauseMaxL ? "max length" : "-";

        /// <summary>Breaks smaller than this are left as they are (0.1% of grade).</summary>
        const float VsMinBreak = 0.001f;
        /// <summary>The most two consecutive knots' chords may differ in grade.</summary>
        public const float VsKnotTheta = 0.0045f;
        const float VsKnotMinM = 0.6f;
        /// <summary>The clearance under a deck the curves may not take a road below.</summary>
        const float VsClearFloorM = ClearanceM - 0.1f;
        const float VsRaiseMaxM = 1.0f, VsLowerMaxM = 0.15f, VsLowerStructM = 0.03f, VsSeatTolM = 0.04f;
        /// <summary>A street's sag rises at most this (a freeway or a ramp
        /// VsRaiseMaxM): its kerbs, driveways and the buildings along it do
        /// not follow the road up (the play check's drive-off found a raised
        /// North Tryon Street fill running into a building).</summary>
        const float VsRaiseStreetM = 0.5f;
        const float VsMaxLM = 400f;
        /// <summary>The most a floor is dug (or a crest lifted) to make a curve
        /// room, and the steepest its tapers may add to the grade.</summary>
        const float VsShiftMaxM = 0.6f, VsShiftGrade = 0.015f;
        static readonly float[] VsShiftTries = { 1f, 0.6f, 0.35f, 0.2f, 0.1f, 0.05f };
        /// <summary>A seat run's last station (where the branch climbs out of
        /// its host) may stand this far off the host, the others VsSeatTolM.</summary>
        const float VsSeatEndTolM = 0.10f;
        /// <summary>The shortest ease a seat's or a junction's change is taken off over.</summary>
        const float VsFadeMinM = 40f, VsFadeMaxM = 150f;
        /// <summary>Two arms whose ends stand further apart than this at a node are not one chain.</summary>
        const float VsJoinTolM = 0.02f;

        /// <summary>The editor's A/B switch: off puts back the solve's
        /// profile exactly (no knots, the solved node heights); on runs the
        /// pass again. No re-solve either way.</summary>
        public static void ApplyVSmooth(CityMap map, bool on)
        {
            if (map == null) return;
            if (nodeYSolved != null && nodeYSolved.Length == map.nodes.Length)
                System.Array.Copy(nodeYSolved, map.nodeY, nodeYSolved.Length);
            foreach (var e in map.edges) { e.vS = null; e.vY = null; }
            VSmoothApplied = false;
            if (on) DrawnProfile(map);
            else VSmoothReport = "drawn profile OFF (the stations, straight)";
        }

        // ---- per-solve scratch ------------------------------------------
        struct CPt { public float u, y, hi, lo, rSag, rCrest; public byte hiCause, loCause; public int edge, st; }
        struct Win { public int k; public float u, A, L, Lwant; public byte cause; }
        struct Anchor { public float u, t, m, D; }
        struct Link { public int edge; public bool fwd; }
        /// <summary>Per edge station: the bounds on the drawn change (raise &gt; 0).</summary>
        static float[][] vsHi, vsLo;
        static byte[][] vsHiC, vsLoC;
        /// <summary>Per edge station: the seat's host and arc (-1: not seated).</summary>
        static int[][] vsHost;
        static float[][] vsHostS;
        /// <summary>A node's change and plan gradient of change, once the
        /// chain through it is drawn (its minor arms ease from it).</summary>
        static float[] vsNodeD;
        static Vector2[] vsNodeG;
        static bool[] vsNodeDone;

        /// <summary>THE PASS (see the class comment). Called once at the end of
        /// <see cref="Solve"/>; reads the solve's settled state.</summary>
        static void DrawnProfile(CityMap map)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int E = map.edges.Length, N = map.nodes.Length;
            if (nodeYSolved == null || nodeYSolved.Length != N) nodeYSolved = (float[])map.nodeY.Clone();
            VsCapped.Clear();
            if (!VSmoothOn) { VSmoothReport = "drawn profile OFF (PSX_CITY_VSMOOTH=0)"; return; }

            BuildBounds(map);

            // ---- the chains: through two-arm nodes and each junction's major pair
            var next = new int[E * 2];   // (edge, end) -> partner (edge * 2 + end) or -1; end 0 = a, 1 = b
            for (int i = 0; i < next.Length; i++) next[i] = -1;
            var majorOf = new int[N];    // the node's major pair's first (edge * 2 + end), or -1
            for (int n = 0; n < N; n++) majorOf[n] = -1;
            var arms = new List<(int key, Vector2 d, float y)>(8);
            for (int n = 0; n < N; n++)
            {
                arms.Clear();
                foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei];
                    if (e.a == e.b || e.length < 0.5f || e.stY == null || e.stY.Length < 2) continue;
                    bool atA = e.a == n;
                    arms.Add((ei * 2 + (atA ? 0 : 1), atA ? e.TangentAt(0f) : -e.TangentAt(e.length), atA ? e.stY[0] : e.stY[e.stY.Length - 1]));
                }
                int p = -1, q = -1;
                if (arms.Count == 2)
                {
                    if (Vector2.Dot(arms[0].d, arms[1].d) < 0.3f) { p = 0; q = 1; }
                }
                else if (arms.Count >= 3)
                {
                    float bestKey = float.MinValue;
                    for (int i = 0; i < arms.Count; i++)
                        for (int j = i + 1; j < arms.Count; j++)
                        {
                            if (Vector2.Dot(arms[i].d, arms[j].d) >= -0.7f) continue;
                            var P = map.edges[arms[i].key >> 1]; var Q = map.edges[arms[j].key >> 1];
                            float key = Mathf.Min(P.link ? P.cls - 0.5f : P.cls, Q.link ? Q.cls - 0.5f : Q.cls) * 100f + P.width + Q.width;
                            if (key > bestKey) { bestKey = key; p = i; q = j; }
                        }
                }
                if (p < 0 || Mathf.Abs(arms[p].y - arms[q].y) > VsJoinTolM) continue;
                next[arms[p].key] = arms[q].key;
                next[arms[q].key] = arms[p].key;
                if (arms.Count >= 3) majorOf[n] = arms[p].key;
            }

            var chains = new List<List<Link>>();
            var chainOf = new int[E];
            for (int i = 0; i < E; i++) chainOf[i] = -1;
            for (int start = 0; start < E; start++)
            {
                var e0 = map.edges[start];
                if (chainOf[start] >= 0 || e0.a == e0.b || e0.length < 0.5f || e0.stY == null || e0.stY.Length < 2) continue;
                // walk back from start's a end to the head of its chain
                int headEdge = start; bool headFwd = true;
                var seen = new HashSet<int> { start };
                while (true)
                {
                    int key = headEdge * 2 + (headFwd ? 0 : 1);   // the end we entered the edge by
                    int pk = next[key];
                    if (pk < 0) break;
                    int pe = pk >> 1;
                    if (!seen.Add(pe)) break;                      // a ring: start anywhere
                    headEdge = pe; headFwd = (pk & 1) == 1;       // arrived at pe's b end: it runs forward into us
                }
                var chain = new List<Link>();
                int ce = headEdge; bool cf = headFwd;
                while (true)
                {
                    if (chainOf[ce] >= 0) break;
                    chainOf[ce] = chains.Count;
                    chain.Add(new Link { edge = ce, fwd = cf });
                    int outKey = ce * 2 + (cf ? 1 : 0);
                    int nk = next[outKey];
                    if (nk < 0) break;
                    ce = nk >> 1; cf = (nk & 1) == 0;
                }
                chains.Add(chain);
            }

            // ---- order: a chain after the chains its seats and its ends' junctions read
            int C = chains.Count;
            var prio = new float[C];
            var deps = new List<int>[C];
            for (int c = 0; c < C; c++)
            {
                float best = 0f;
                var dl = new HashSet<int>();
                var ch = chains[c];
                foreach (var l in ch)
                {
                    var e = map.edges[l.edge];
                    best = Mathf.Max(best, (e.link ? e.cls - 0.5f : e.cls) * 100f + e.width);
                    var hs = vsHost[l.edge];
                    if (hs != null) foreach (int h in hs) if (h >= 0 && chainOf[h] >= 0 && chainOf[h] != c) dl.Add(chainOf[h]);
                }
                for (int end = 0; end < 2; end++)
                {
                    var l = end == 0 ? ch[0] : ch[ch.Count - 1];
                    var e = map.edges[l.edge];
                    int node = end == 0 ? (l.fwd ? e.a : e.b) : (l.fwd ? e.b : e.a);
                    int mk = majorOf[node];
                    if (mk >= 0 && chainOf[mk >> 1] >= 0 && chainOf[mk >> 1] != c) dl.Add(chainOf[mk >> 1]);
                }
                prio[c] = best;
                deps[c] = new List<int>(dl);
            }
            var done = new bool[C];
            var order = new List<int>(C);
            {
                var byPrio = new List<int>(C);
                for (int c = 0; c < C; c++) byPrio.Add(c);
                var keyOf = new long[C];
                {
                    var le = new List<int>(64); var lf = new List<bool>(64);
                    for (int c = 0; c < C; c++)
                    {
                        le.Clear(); lf.Clear();
                        foreach (var l in chains[c]) { le.Add(l.edge); lf.Add(l.fwd); }
                        keyOf[c] = VsChainKey(le, lf);
                    }
                }
                VsOrderPlaced = VsOrderNew = 0; VsOrderReplaced.Clear();
                var table = VsOrderMode == "" ? VsOrderRank(map) : null;
                if (table != null)
                {
                    // live's permutation: a chain live had takes live's rank; a
                    // changed chain the rank of the gone chain it replaces
                    var rank = new int[C];
                    for (int c = 0; c < C; c++)
                    {
                        if (table.TryGetValue(keyOf[c], out int rk)) { rank[c] = rk; VsOrderPlaced++; continue; }
                        rank[c] = int.MaxValue; VsOrderNew++;
                        foreach (var l in chains[c])
                            if (vsOrderRankByEdge.TryGetValue(l.edge, out int rr) && rr < rank[c]) rank[c] = rr;
                        if (rank[c] != int.MaxValue) VsOrderReplaced.Add($"e{keyOf[c] >> 32}->{rank[c]}");
                    }
                    byPrio.Sort((x, y) =>
                    {
                        int k = prio[y].CompareTo(prio[x]);
                        if (k != 0) return k;
                        k = rank[x].CompareTo(rank[y]);
                        return k != 0 ? k : (keyOf[x] >> 32).CompareTo(keyOf[y] >> 32);
                    });
                    VsOrderUsed = $"live's order table ({VsOrderPlaced} chains placed as live, {VsOrderNew} not in it, {VsOrderReplaced.Count} of those in the rank of the chain they replace: {string.Join(" ", VsOrderReplaced)})";
                }
                else if (VsOrderStable)
                {
                    byPrio.Sort((x, y) => { int k = prio[y].CompareTo(prio[x]); return k != 0 ? k : (keyOf[x] >> 32).CompareTo(keyOf[y] >> 32); });
                    VsOrderUsed = VsOrderMode == "" ? "ORDER TABLE STALE (not this export's): lowest-edge ties" : "lowest-edge ties (PSX_CITY_VS_ORDER=stable)";
                }
                else { byPrio.Sort((x, y) => prio[y].CompareTo(prio[x])); VsOrderUsed = "the unstable sort (PSX_CITY_VS_ORDER=0)"; }
                if (!string.IsNullOrEmpty(vsOrderDump))
                {
                    var sbo = new System.Text.StringBuilder();
                    sbo.Append("# drawn-profile chain order: ").Append(VsOrderUsed).Append('\n');
                    foreach (int c in byPrio) sbo.Append(keyOf[c]).Append(' ').Append(prio[c].ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(' ').Append(chains[c][0].edge).Append('\n');
                    System.IO.File.WriteAllText(vsOrderDump, sbo.ToString());
                }
                var remaining = byPrio;
                while (remaining.Count > 0)
                {
                    var still = new List<int>(remaining.Count);
                    foreach (int c in remaining)
                    {
                        bool ready = true;
                        foreach (int d in deps[c]) if (!done[d]) { ready = false; break; }
                        if (ready) { done[c] = true; order.Add(c); } else still.Add(c);
                    }
                    if (still.Count == remaining.Count) { int c = still[0]; done[c] = true; order.Add(c); still.RemoveAt(0); }   // a cycle: the highest first
                    remaining = still;
                }
            }

            vsNodeD = new float[N]; vsNodeG = new Vector2[N]; vsNodeDone = new bool[N];
            int anchorsSeat = 0, anchorsNode = 0, shifts = 0;
            var pts = new List<CPt>(4096);
            var ws = new List<Win>(1024);
            var anchors = new List<Anchor>(256);
            var knotU = new List<float>(8192);
            var cut = new List<float>(4096);
            var chainWins = new int[C];
            var chainCapped = new List<VsFillet>[C];
            // per chain: the change it read at its two end nodes (NaN: a node nothing had moved)
            var usedEnd = new float[C * 2];
            long tPts = 0, tCurves = 0, tKnots = 0;
            var sw = new System.Diagnostics.Stopwatch();

            void DrawChain(int c)
            {
                var ch = chains[c];
                sw.Restart();
                // the chain's points: every station, in travel order, a node once
                pts.Clear();
                var edgeU0 = new float[ch.Count];
                float u0 = 0f;
                for (int li = 0; li < ch.Count; li++)
                {
                    var l = ch[li]; var e = map.edges[l.edge];
                    edgeU0[li] = u0;
                    int n = e.stS.Length;
                    float rSag = SagComfortR(VerticalMph(e)), rCrest = CrestR(e);
                    for (int k = 0; k < n; k++)
                    {
                        int i = l.fwd ? k : n - 1 - k;
                        float u = u0 + (l.fwd ? e.stS[i] : e.length - e.stS[i]);
                        var cp = new CPt
                        {
                            u = u, y = e.stY[i], hi = vsHi[l.edge][i], lo = vsLo[l.edge][i], hiCause = vsHiC[l.edge][i], loCause = vsLoC[l.edge][i],
                            rSag = rSag, rCrest = rCrest, edge = l.edge, st = i
                        };
                        if (k == 0 && li > 0)
                        {
                            // the node joint: one point, both arms' bounds and needs
                            var pj = pts[pts.Count - 1];
                            if (cp.hi < pj.hi) { pj.hi = cp.hi; pj.hiCause = cp.hiCause; }
                            if (cp.lo > pj.lo) { pj.lo = cp.lo; pj.loCause = cp.loCause; }
                            pj.rSag = Mathf.Max(pj.rSag, cp.rSag); pj.rCrest = Mathf.Max(pj.rCrest, cp.rCrest);
                            pts[pts.Count - 1] = pj;
                            continue;
                        }
                        if (pts.Count > 0 && u - pts[pts.Count - 1].u < 0.05f) continue;   // a station on a station
                        pts.Add(cp);
                    }
                    u0 += e.length;
                }
                int P = pts.Count;
                if (P < 2) return;
                float uEnd = pts[P - 1].u;

                // ---- the eases: a chain's end holds its node's change (a minor
                // arm takes its junction's, anything else nothing); a seated
                // station follows its host
                anchors.Clear();
                for (int end = 0; end < 2; end++)
                {
                    var l = end == 0 ? ch[0] : ch[ch.Count - 1];
                    var e = map.edges[l.edge];
                    int node = end == 0 ? (l.fwd ? e.a : e.b) : (l.fwd ? e.b : e.a);
                    var cp = pts[end == 0 ? 0 : P - 1];
                    float t = 0f, m = 0f;
                    usedEnd[c * 2 + end] = float.NaN;
                    if (vsNodeDone[node])
                    {
                        // the arm's plan direction along +u at this end
                        Vector2 away = e.a == node ? e.TangentAt(0f) : -e.TangentAt(e.length);
                        t = vsNodeD[node]; m = Vector2.Dot(vsNodeG[node], end == 0 ? away : -away);
                        usedEnd[c * 2 + end] = t;
                        if (Mathf.Abs(t) >= 0.002f || Mathf.Abs(m) >= 0.0002f) anchorsNode++;
                    }
                    anchors.Add(new Anchor { u = cp.u, t = t, m = m, D = FadeLen(t, m, cp.rSag) });
                }
                if (anchors[1].u - anchors[0].u < 0.05f) anchors.RemoveAt(1);
                for (int j = 1; j + 1 < P; j++)
                {
                    var cp = pts[j];
                    var hs = vsHost[cp.edge];
                    if (hs == null || hs[cp.st] < 0) continue;
                    var H = map.edges[hs[cp.st]];
                    float hsAt = vsHostS[cp.edge][cp.st];
                    var e = map.edges[cp.edge];
                    var li = LinkOf(ch, cp.edge);
                    Vector2 dir = e.TangentAt(e.stS[cp.st]) * (li.fwd ? 1f : -1f);
                    float sg = Vector2.Dot(dir, H.TangentAt(hsAt)) >= 0f ? 1f : -1f;
                    float a1 = Mathf.Clamp(hsAt + sg, 0f, H.length), a0 = Mathf.Clamp(hsAt - sg, 0f, H.length);
                    // the host's change along the branch's direction of travel in the
                    // chain (round 4's "seated station ON its host's drawn surface",
                    // PSX_CITY_VSEAT_ABS, was dropped in round 6: census ramp >0.5%
                    // 1,936 -> 2,831)
                    if (H.vS == null) continue;
                    float t = H.YAt(hsAt) - H.StationYAt(hsAt);
                    float m = Mathf.Abs(a1 - a0) > 0.1f ? ((H.YAt(a1) - H.StationYAt(a1)) - (H.YAt(a0) - H.StationYAt(a0))) / ((a1 - a0) * sg) : 0f;
                    if (Mathf.Abs(t) < 0.002f && Mathf.Abs(m) < 0.0002f) continue;
                    anchors.Add(new Anchor { u = cp.u, t = t, m = m, D = FadeLen(t, m, cp.rSag) });
                    anchorsSeat++;
                }
                anchors.Sort((x, y) => x.u.CompareTo(y.u));
                for (int i = anchors.Count - 1; i > 0; i--) if (anchors[i].u - anchors[i - 1].u < 1f) anchors.RemoveAt(i == anchors.Count - 1 && i > 1 ? i - 1 : i);
                bool easing = false;
                foreach (var a in anchors) if (Mathf.Abs(a.t) >= 0.002f || Mathf.Abs(a.m) >= 0.0002f) { easing = true; break; }
                if (!easing) anchors.Clear();
                var fAt = new float[P];
                for (int j = 0; j < P; j++) fAt[j] = EaseAt(anchors, pts[j].u);
                tPts += sw.ElapsedTicks; sw.Restart();

                // ---- THE SHIFT. A sag under a deck may not rise into the
                // clearance, and a crest on a deck or a bridge may not fall:
                // there the curve is made room for the other way - the V's
                // floor is dug (lowered) round the break, or the crest lifted,
                // by what the curve needs, on a plateau the curve's length and
                // eased back over tapers of at most 1% of grade (rounded like
                // every other break below). Never where that side is held too.
                float[] shift = null;
                for (int k = 1; k + 1 < P; k++)
                {
                    var pk = pts[k];
                    float h0 = pk.u - pts[k - 1].u, h1 = pts[k + 1].u - pk.u;
                    if (h0 < 0.05f || h1 < 0.05f) continue;
                    float A = (pts[k + 1].y - pk.y) / h1 - (pk.y - pts[k - 1].y) / h0;
                    bool sag = A > 0f;
                    byte why = sag ? pk.hiCause : pk.loCause;
                    if (Mathf.Abs(A) < 0.01f || !(why == VsCauseDeck || why == VsCauseStructure)) continue;
                    float want = Mathf.Min((sag ? pk.rSag : pk.rCrest) * Mathf.Abs(A), VsMaxLM);
                    float room = sag ? Mathf.Max(0f, pk.hi - fAt[k]) : Mathf.Max(0f, fAt[k] - pk.lo);
                    float need = Mathf.Abs(A) * want / 8f - room;
                    if (need < 0.01f) continue;
                    // the deepest shift (of a few, deepest first) that the stations
                    // over its plateau and tapers allow, and the curve it makes room for
                    float dl = 0f, half = 0f, tau = 0f;
                    for (int tri = 0; tri < VsShiftTries.Length; tri++)
                    {
                        float d0 = Mathf.Min(need, VsShiftMaxM * VsShiftTries[tri]);
                        float hf = 0.5f * Mathf.Min(want, 8f * (room + d0) / Mathf.Abs(A));
                        float tu = Mathf.Max(StationStep, d0 / VsShiftGrade);
                        float reach = hf + tu;
                        if (pk.u - reach < 0f || pk.u + reach > uEnd) continue;   // not past a chain's end
                        bool ok = true;
                        for (int j = k; ok && j >= 0 && pk.u - pts[j].u < reach; j--) ok = ShiftRoom(pts[j], sag) >= d0 * ShiftT(pk.u - pts[j].u, hf, tu) - 1e-4f;
                        for (int j = k + 1; ok && j < P && pts[j].u - pk.u < reach; j++) ok = ShiftRoom(pts[j], sag) >= d0 * ShiftT(pts[j].u - pk.u, hf, tu) - 1e-4f;
                        if (!ok) continue;
                        dl = d0; half = hf; tau = tu;
                        break;
                    }
                    if (dl < 0.01f) continue;
                    shift ??= new float[P];
                    float sgn = sag ? -1f : 1f;
                    for (int j = 0; j < P; j++)
                    {
                        float d = Mathf.Abs(pts[j].u - pk.u);
                        if (d >= half + tau) continue;
                        float v = sgn * dl * ShiftT(d, half, tau);
                        shift[j] = sag ? Mathf.Min(shift[j], v) : Mathf.Max(shift[j], v);
                    }
                    shifts++;
                }
                // the bounds on the curves are what the eases and the shift leave
                var yd = new float[P];
                var hiC = new float[P]; var loC = new float[P];
                for (int j = 0; j < P; j++)
                {
                    float sh = shift != null ? shift[j] : 0f;
                    yd[j] = pts[j].y + sh;
                    bool seat = vsHost[pts[j].edge] != null && vsHost[pts[j].edge][pts[j].st] >= 0;
                    float hi = pts[j].hi, lo = pts[j].lo;
                    if (sh < 0f && pts[j].loCause == VsCauseLower) lo = Mathf.Min(lo, -VsShiftMaxM);
                    hiC[j] = seat ? hi : Mathf.Max(0f, hi - fAt[j] - sh);
                    loC[j] = seat ? lo : Mathf.Min(0f, lo - fAt[j] - sh);
                    if (j == 0 || j == P - 1) { hiC[j] = 0f; loC[j] = 0f; }
                }

                // ---- the curves, sized to the need and shortened to the bounds
                ws.Clear();
                for (int k = 1; k + 1 < P; k++)
                {
                    float h0 = pts[k].u - pts[k - 1].u, h1 = pts[k + 1].u - pts[k].u;
                    if (h0 < 0.05f || h1 < 0.05f) continue;
                    float A = (yd[k + 1] - yd[k]) / h1 - (yd[k] - yd[k - 1]) / h0;
                    if (Mathf.Abs(A) < VsMinBreak) continue;
                    float r = A > 0f ? pts[k].rSag : pts[k].rCrest;
                    float want = Mathf.Min(r * Mathf.Abs(A), VsMaxLM);
                    float L = want; byte cause = want >= VsMaxLM ? VsCauseMaxL : (byte)0;
                    float geo = 2f * Mathf.Min(pts[k].u - pts[0].u, uEnd - pts[k].u);
                    if (geo < L) { L = geo; cause = VsCauseEnds; }
                    ws.Add(new Win { k = k, u = pts[k].u, A = A, L = L, Lwant = r * Mathf.Abs(A), cause = cause });
                }
                var pos = new float[P]; var neg = new float[P];
                var scale = new float[ws.Count];
                if (causeScratch.Length < ws.Count) causeScratch = new byte[ws.Count * 2];
                shrinkMaxL = 0f; foreach (var x in ws) shrinkMaxL = Mathf.Max(shrinkMaxL, x.L);
                for (int it = 0; it < 12; it++)
                {
                    System.Array.Clear(pos, 0, P); System.Array.Clear(neg, 0, P);
                    for (int w = 0; w < ws.Count; w++) Accumulate(pts, ws[w], pos, neg);
                    for (int w = 0; w < ws.Count; w++) scale[w] = 1f;
                    bool any = false;
                    for (int j = 0; j < P; j++)
                    {
                        float sum = pos[j] + neg[j];
                        if (sum > hiC[j] + 5e-4f && pos[j] > 1e-6f)
                        {
                            float f = Mathf.Clamp01((hiC[j] - neg[j]) / pos[j]) * 0.995f;
                            ShrinkCovering(pts, ws, scale, j, true, f, pts[j].hiCause);
                            any = true;
                        }
                        else if (sum < loC[j] - 5e-4f && neg[j] < -1e-6f)
                        {
                            float f = Mathf.Clamp01((loC[j] - pos[j]) / neg[j]) * 0.995f;
                            ShrinkCovering(pts, ws, scale, j, false, f, pts[j].loCause);
                            any = true;
                        }
                    }
                    if (!any) break;
                    for (int w = 0; w < ws.Count; w++)
                        if (scale[w] < 1f) { var x = ws[w]; x.L *= scale[w]; x.cause = causeScratch[w]; ws[w] = x; }
                    if (it == 11)
                        for (int w = 0; w < ws.Count; w++) if (scale[w] < 1f) { var x = ws[w]; x.L = 0f; ws[w] = x; }   // still over: no curve
                }
                var capList = chainCapped[c] ??= new List<VsFillet>();
                capList.Clear();
                for (int w = ws.Count - 1; w >= 0; w--)
                {
                    var x = ws[w];
                    if (x.L < 0.999f * x.Lwant) capList.Add(new VsFillet { edge = pts[x.k].edge, s = StationS(map, pts[x.k]), A = x.A, L = x.L, Lwant = x.Lwant, cause = x.cause == 0 ? VsCauseEnds : x.cause });
                    if (x.L < 2f * VsKnotMinM) ws.RemoveAt(w);
                }
                chainWins[c] = ws.Count;
                tCurves += sw.ElapsedTicks; sw.Restart();
                // windows by start, for the curvature of each piece and CurvesAt
                ws.Sort((x, y) => (x.u - 0.5f * x.L).CompareTo(y.u - 0.5f * y.L));
                wsMaxL = 0f; foreach (var x in ws) wsMaxL = Mathf.Max(wsMaxL, x.L);
                float DigAt(float u)
                {
                    if (shift == null) return 0f;
                    int lo = 0, hi = P - 2;
                    while (lo < hi) { int mid = (lo + hi + 1) >> 1; if (pts[mid].u <= u) lo = mid; else hi = mid - 1; }
                    float du = pts[lo + 1].u - pts[lo].u;
                    float t = du > 1e-6f ? Mathf.Clamp01((u - pts[lo].u) / du) : 0f;
                    return Mathf.Lerp(shift[lo], shift[lo + 1], t);
                }
                if (ws.Count == 0 && anchors.Count == 0 && shift == null)
                {
                    foreach (var l in ch) { var e = map.edges[l.edge]; e.vS = null; e.vY = null; }
                    MarkNodes(map, ch, edgeU0, ws, anchors, null);
                    return;
                }

                // ---- the knots
                cut.Clear();
                for (int j = 0; j < P; j++) cut.Add(pts[j].u);
                foreach (var x in ws) { cut.Add(Mathf.Max(0f, x.u - 0.5f * x.L)); cut.Add(Mathf.Min(uEnd, x.u + 0.5f * x.L)); }
                foreach (var a in anchors) { cut.Add(a.u); cut.Add(Mathf.Max(0f, a.u - a.D)); cut.Add(Mathf.Min(uEnd, a.u + a.D)); }
                cut.Sort();
                knotU.Clear();
                knotU.Add(cut[0]);
                int pi = 0;
                for (int i = 1; i < cut.Count; i++)
                {
                    float a = knotU[knotU.Count - 1], b = cut[i];
                    if (b - a < 0.05f) continue;
                    float mid = 0.5f * (a + b), kap = KappaAt(ws, mid);
                    float fpp = 0f;
                    if (anchors.Count > 0)
                    {
                        float hh = Mathf.Min(0.5f, 0.25f * (b - a));
                        for (int zi = 0; zi < 3; zi++)
                        {
                            float z = zi == 0 ? a + hh : zi == 1 ? mid : b - hh;
                            fpp = Mathf.Max(fpp, Mathf.Abs(EaseAt(anchors, z + hh) - 2f * EaseAt(anchors, z) + EaseAt(anchors, z - hh)) / (hh * hh));
                        }
                    }
                    // the road's class sets how fine: a quarter of a degree of
                    // grade from chord to chord on the fast roads, twice that on
                    // a local street
                    while (pi + 1 < P && pts[pi + 1].u <= mid) pi++;
                    var pe = map.edges[pts[pi].edge];
                    float theta = pe.link || pe.cls >= 2 ? VsKnotTheta : 2f * VsKnotTheta;
                    float len = b - a;
                    int nPieces = Mathf.Clamp(Mathf.CeilToInt((Mathf.Abs(kap) + fpp) * len / theta), 1, Mathf.Max(1, Mathf.FloorToInt(len / VsKnotMinM)));
                    for (int q = 1; q < nPieces; q++) knotU.Add(a + len * q / nPieces);
                    knotU.Add(b);
                }

                // ---- the drawn heights, per edge
                for (int li = 0; li < ch.Count; li++)
                {
                    var l = ch[li]; var e = map.edges[l.edge];
                    float ua = edgeU0[li], ub = ua + e.length;
                    int i0 = LowerBound(knotU, ua - 0.01f), i1 = LowerBound(knotU, ub + 0.01f);
                    var sl = new List<float>(Mathf.Max(2, i1 - i0 + 2));
                    sl.Add(0f);
                    for (int i = i0; i < i1; i++)
                    {
                        float s = l.fwd ? knotU[i] - ua : ub - knotU[i];
                        if (s > 0.05f && s < e.length - 0.05f) sl.Add(s);
                    }
                    sl.Add(e.length);
                    sl.Sort();
                    var vy = new float[sl.Count];
                    float worst = 0f;
                    for (int i = 0; i < sl.Count; i++)
                    {
                        float u = l.fwd ? ua + sl[i] : ub - sl[i];
                        float d = DigAt(u) + EaseAt(anchors, u) + CurvesAt(ws, u);
                        vy[i] = e.StationYAt(sl[i]) + d;
                        worst = Mathf.Max(worst, Mathf.Abs(d));
                    }
                    if (worst < 0.001f) { e.vS = null; e.vY = null; continue; }
                    e.vS = sl.ToArray(); e.vY = vy;
                }
                MarkNodes(map, ch, edgeU0, ws, anchors, shift != null ? (System.Func<float, float>)DigAt : null);
                tKnots += sw.ElapsedTicks;
                if (vsDumpEdges.Count > 0)
                {
                    bool want = false;
                    foreach (var l in ch) if (vsDumpEdges.Contains(l.edge)) want = true;
                    if (want)
                    {
                        var inv = System.Globalization.CultureInfo.InvariantCulture;
                        VsDump.Append("CHAIN ").Append(c).Append(": ");
                        foreach (var l in ch) VsDump.Append('e').Append(l.edge).Append(l.fwd ? "+ " : "- ");
                        VsDump.AppendLine();
                        for (int j = 0; j < P; j++)
                        {
                            var q = pts[j];
                            bool st = vsHost[q.edge] != null && vsHost[q.edge][q.st] >= 0;
                            VsDump.AppendLine(string.Format(inv, "  pt u {0,8:0.00} e{1} st {2} s {3:0.00} y {4:0.000} yd {5:0.000} F {6:+0.000;-0.000} hi {7:0.00}({8}) lo {9:0.00}({10}) hiC {11:0.000} loC {12:0.000}{13}",
                                q.u, q.edge, q.st, map.edges[q.edge].stS[q.st], q.y, yd[j], fAt[j], q.hi, q.hiCause, q.lo, q.loCause, hiC[j], loC[j], st ? $" SEAT on e{vsHost[q.edge][q.st]}@{vsHostS[q.edge][q.st]:0.0}" : ""));
                        }
                        foreach (var a in anchors) VsDump.AppendLine(string.Format(inv, "  anchor u {0:0.00} t {1:+0.000;-0.000} m {2:+0.0000;-0.0000} D {3:0.0}", a.u, a.t, a.m, a.D));
                        foreach (var x in ws) VsDump.AppendLine(string.Format(inv, "  curve u {0:0.00} A {1:+0.00;-0.00}% L {2:0.0} of {3:0.0} cause {4}", x.u, x.A * 100f, x.L, x.Lwant, x.cause));
                        foreach (var l in ch)
                        {
                            if (!vsDumpEdges.Contains(l.edge)) continue;
                            var e = map.edges[l.edge];
                            VsDump.Append("  drawn e").Append(l.edge).Append(':');
                            if (e.vS != null) for (int i = 0; i < e.vS.Length; i++) VsDump.Append(string.Format(inv, " {0:0.0}:{1:0.000}", e.vS[i], e.vY[i] - e.StationYAt(e.vS[i])));
                            VsDump.AppendLine();
                        }
                    }
                }
            }

            foreach (int c in order) DrawChain(c);
            // A chain drawn before the junction it ends at was moved (the order
            // has cycles: two streets each the major road of the other's end)
            // is drawn again with the junction's change, until nothing is stale.
            int redrawn = 0, rounds = 0, frozen = 0;
            var perRound = new System.Text.StringBuilder();
            var timesDrawn = new int[C];
            for (int round = 0; round < VsRedrawRounds; round++)
            {
                var stale = new List<int>();
                foreach (int c in order)
                {
                    // a chain in a loop that pumps (each redraw moves the node
                    // the other end reads) is drawn no more than VsRedrawPerChain times
                    if (timesDrawn[c] >= VsRedrawPerChain) continue;
                    var ch = chains[c];
                    for (int end = 0; end < 2; end++)
                    {
                        var l = end == 0 ? ch[0] : ch[ch.Count - 1];
                        var e = map.edges[l.edge];
                        int node = end == 0 ? (l.fwd ? e.a : e.b) : (l.fwd ? e.b : e.a);
                        float now = vsNodeDone[node] ? vsNodeD[node] : 0f, used = float.IsNaN(usedEnd[c * 2 + end]) ? 0f : usedEnd[c * 2 + end];
                        if (Mathf.Abs(now - used) > 0.003f) { stale.Add(c); break; }
                    }
                }
                if (stale.Count == 0) break;
                rounds++;
                perRound.Append(rounds > 1 ? "/" : "").Append(stale.Count);
                foreach (int c in stale) { DrawChain(c); if (++timesDrawn[c] == VsRedrawPerChain) frozen++; }
                redrawn += stale.Count;
            }
            if (frozen > 0) perRound.Append($"; {frozen} at the per-chain cap");

            // THE STALE ENDS CLOSED (road layers, 2026-11-04). A chain drawn
            // before the junction it ends at was moved, and not redrawn within
            // the rounds above, leaves its end off the node (22 ends on live, all
            // under it). At a mitre the end section is forced to the node's
            // height (CityMeshes.SectionAt), so the whole offset fell into the
            // last knot: East Woodlawn Road at n11268 rose 17 cm over 1.46 m, an
            // 11.8% kink that lifted a wheel 0.20-0.25 s. More rounds move other
            // chains (round 6 kept live's three on purpose), so instead each end
            // still off is eased onto its node on its own edge only - a smoothstep
            // (C1: value and grade) over at least VsEndEaseMinM, 1% of grade per cm
            // of offset, never past the edge's middle - leaving node heights and
            // the chain order as they are. PSX_CITY_VS_ENDEASE=0: as before.
            int endEased = 0; float endEaseMax = 0f;
            if (VsEndEaseOn)
                foreach (var e in map.edges)
                {
                    if (e.a == e.b || e.stY == null || e.stY.Length < 2) continue;
                    for (int end = 0; end < 2; end++)
                    {
                        int node = end == 0 ? e.a : e.b;
                        float s = end == 0 ? 0f : e.length;
                        float mis = (e.YAt(s) - e.StationYAt(s)) - (map.nodeY[node] - nodeYSolved[node]);
                        if (Mathf.Abs(mis) <= 0.003f) continue;
                        float L = Mathf.Min(0.5f * e.length, Mathf.Max(VsEndEaseMinM, Mathf.Abs(mis) * 100f));
                        EaseEndOntoNode(e, end, -mis, L);
                        endEased++; endEaseMax = Mathf.Max(endEaseMax, Mathf.Abs(mis));
                    }
                }
            if (endEased > 0) perRound.Append($"; {endEased} stale ends eased onto their nodes (up to {endEaseMax * 100f:0.0} cm)");

            // (STEPS-1215, PSX_CITY_STEPFIX) THE SEATS CLOSED: see CloseSeats.
            VsSeatRedrawn = 0;
            TouchPlan(map);   // (round 2) plan only; the rule takes it with PSX_CITY_STEPFIX_TOUCH=1
            // (JUNCTION-1217, PSX_CITY_JLEVEL) first the roads that meet are brought to one height, then the links are seated
            if (CityMeshes.StepFixOn) LevelJunctions(map);
            if (CityMeshes.StepFixOn) CloseSeats(map);
            LineModel.HeightTell(map);   // (GROUND 12-29) reading only
            CityMeshes.IpBayHeights(map);   // (PC145, with the island plan) a turn lane through the median lies in the plane between its halves
            foreach (var kv in jlOrig) vsOrigProfile[kv.Key] = kv.Value;   // (the census reads new grade breaks against the profile before both)
            if (VsSeatClosedEdges > 0) perRound.Append($"; {VsSeatClosedEdges} branch edges put back on the host they follow ({VsSeatClosedStations} stations, up to {VsSeatClosedMax * 100f:0.0} cm; {VsSeatHeld} stations held by a deck or structure, {VsSeatRefused} edges with a station over {VsSeatCloseMaxM * 100f:0} cm off left whole) (STEPFIX)");

            // the census of what was drawn
            int edgesDrawn = 0, knots = 0, wins = 0, endMismatch = 0;
            float maxRaise = 0f, maxLower = 0f; string maxRaiseAt = "", maxLowerAt = "";
            VsEndsOff.Clear();
            var posOf = new int[C];
            for (int i = 0; i < order.Count; i++) posOf[order[i]] = i;
            for (int c = 0; c < C; c++) { wins += chainWins[c]; if (chainCapped[c] != null) VsCapped.AddRange(chainCapped[c]); }
            foreach (var e in map.edges)
            {
                if (e.vS != null)
                {
                    edgesDrawn++; knots += e.vS.Length;
                    for (int i = 0; i < e.vS.Length; i++)
                    {
                        float d = e.vY[i] - e.StationYAt(e.vS[i]);
                        if (d > maxRaise) { maxRaise = d; maxRaiseAt = $"e{e.index} s {e.vS[i]:0}"; }
                        if (-d > maxLower) { maxLower = -d; maxLowerAt = $"e{e.index} s {e.vS[i]:0}"; }
                    }
                }
                if (e.a == e.b || e.stY == null || e.stY.Length < 2) continue;
                // each end against its node: the fan's centre and the ribbon's end must agree
                for (int end = 0; end < 2; end++)
                {
                    int node = end == 0 ? e.a : e.b;
                    float s = end == 0 ? 0f : e.length;
                    float dEnd = e.YAt(s) - e.StationYAt(s), dNode = map.nodeY[node] - nodeYSolved[node];
                    if (Mathf.Abs(dEnd - dNode) > 0.01f)
                    {
                        endMismatch++;
                        int ci = chainOf[e.index];
                        VsEndsOff.Add((node, e.index, end, dEnd - dNode, ci, ci >= 0 ? posOf[ci] : -1, ci >= 0 ? prio[ci] : 0f));
                    }
                }
            }
            VSmoothApplied = true;
            VSmoothMs = (float)clock.Elapsed.TotalMilliseconds;
            double tk = System.Diagnostics.Stopwatch.Frequency / 1000.0;
            VSmoothReport = $"drawn profile: {chains.Count} chains, {wins} vertical curves ({VsCapped.Count} short of their road's radius), {shifts} floors dug / crests lifted to make room, {anchorsSeat} seat + {anchorsNode} junction eases, {redrawn} chains redrawn in {rounds} rounds ({perRound}), order: {VsOrderUsed}, {edgesDrawn} edges drawn with {knots} knots, raised up to {maxRaise:0.00} m ({maxRaiseAt}) / lowered up to {maxLower:0.00} m ({maxLowerAt}), {endMismatch} edge ends off their node, {VSmoothMs:0} ms (points {tPts / tk:0}, curves {tCurves / tk:0}, knots {tKnots / tk:0})";
            // (STEPS-1215) the seat census: every station that follows a host, its drawn change against the host's
            VsSeatOff.Clear(); VsSeatStations = 0; VsSeatHard = 0; VsFollowParted = 0;
            foreach (var e in map.edges)
            {
                var hs = vsHost[e.index]; if (hs == null) continue;
                for (int i = 0; i < hs.Length; i++)
                {
                    if (hs[i] < 0) continue;
                    bool fol = vsFollowSet.Contains(((long)e.index << 20) | (uint)i);
                    VsSeatStations++;
                    bool hard = e.SeatedAt(i);
                    float off = SeatOffAt(map, e, i, hs[i], vsHostS[e.index][i], hard);
                    if (hard) VsSeatHard++;
                    if (Mathf.Abs(off) > 0.03f) VsSeatOff.Add((e.index, i, hs[i], vsHostS[e.index][i], off, (hard ? 2 : 0) | SeatWhy(map, e, i, hs[i], vsHostS[e.index][i], off)));
                }
            }
            // the stations past a seat's end (never marked as seats: listed)
            {
                foreach (var (ei, st, h, hsAt, hard) in vsFollow)
                {
                    VsSeatStations++;
                    float off = SeatOffAt(map, map.edges[ei], st, h, hsAt, hard);
                    if (Mathf.Abs(off) > VsFollowMaxM) { VsFollowParted++; continue; }   // parted in height: not one surface
                    if (Mathf.Abs(off) > 0.03f) VsSeatOff.Add((ei, st, h, hsAt, off, (hard ? 3 : 1) | SeatWhy(map, map.edges[ei], st, h, hsAt, off)));
                }
            }
            TouchCensus(map);
            vsHi = vsLo = null; vsHiC = vsLoC = null; vsHost = null; vsHostS = null;
        }

        // ---- (STEPS-1215 round 2) ROAD AGAINST ROAD WITH NO SEAT ------------------------------------------------------
        /// <summary>
        /// (STEPS-1215 round 2; the owner's "earthquake" class where no seat joins the two roads: signal n6837, a block of
        /// road standing 0.5-0.7 m proud of the road beside it.) THE TOUCH PLAN: every station of a drawn ribbon (off its
        /// junctions' fans, off structure, not already following a host) whose pavement touches or overlaps the pavement of
        /// a GREATER road in plan (the plan the seats were found with: within VsTouchGapM between the two edges; the
        /// greater = the higher class, a link half a class under its class, then the wider, then the lower index). Plan
        /// only: what the two roads' heights do there is the census's (<see cref="VsTouchOff"/>) and the rule's.
        /// THE RULE (PSX_CITY_STEPFIX_TOUCH=1, default OFF; under PSX_CITY_STEPFIX): such a station follows the greater road
        /// like a station past a seat's end - put on its drawn surface when it is no more than VsTouchMaxM off it (the tile
        /// build's own limit for one surface, CityMeshes' branch clip: 0.6 m), left when it is further (two levels).
        /// </summary>
        public static readonly bool VsTouchOn = System.Environment.GetEnvironmentVariable("PSX_CITY_STEPFIX_TOUCH") == "1";
        const float VsTouchGapM = 0.05f, VsTouchMaxM = 0.6f, VsTouchSeparatedM = 1.5f;
        static readonly List<(int edge, int st, int host, float hostS, float gap)> vsTouch = new List<(int, int, int, float, float)>(4096);
        /// <summary>(round 2) The touch census of the last pass: every touching station more than 3 cm off the greater road
        /// (edge, station, the greater road, its arc, the offset in m, band: 0 = one surface by the tile build's rule
        /// (3 cm - 0.6 m), 1 = two levels (0.6 - 1.5 m: a wall or a bank between), metres of the follower it stands for);
        /// and the counts: touching stations, those excused because the greater road is on structure there, those more than
        /// 1.5 m apart (a grade separation), those the rule put back.</summary>
        public static readonly List<(int edge, int st, int host, float hostS, float off, int band, float m)> VsTouchOff = new List<(int, int, int, float, float, int, float)>();
        public static int VsTouchStations, VsTouchStructure, VsTouchSeparated;
        static float TouchPrio(CityMap.Edge e) => (e.link ? e.cls - 0.5f : e.cls) * 100f + e.width;

        static void TouchPlan(CityMap map)
        {
            vsTouch.Clear();
            if (solveTrims == null) return;
            var segs = new HashSet<int>(); var seen = new HashSet<int>();
            foreach (var e in map.edges)
            {
                if (e == null || e.pts == null || e.stS == null || e.a == e.b || e.bridge || e.tunnel) continue;
                int n = e.stS.Length;
                float s0 = solveTrims.atA[e.index], s1 = e.length - solveTrims.atB[e.index];
                float pe = TouchPrio(e);
                var hs = vsHost[e.index];
                for (int i = 1; i + 1 < n; i++)
                {
                    float s = e.stS[i];
                    if (s < s0 || s > s1) continue;                                // inside a junction's fan: the fan's
                    if (e.stElev != null && i < e.stElev.Length && e.stElev[i]) continue;
                    if (hs != null && hs[i] >= 0) continue;                        // follows a host already
                    var te = e.TangentAt(s);
                    var p = e.PointAt(s) + new Vector2(-te.y, te.x) * solveTrims.CentreAt(e, s);
                    float hwE = solveTrims.HalfWidthAt(e, s);
                    segs.Clear(); seen.Clear();
                    map.EdgeSegsInRect(p - Vector2.one * (hwE + 14f), p + Vector2.one * (hwE + 14f), segs);
                    int best = -1; float bestGap = VsTouchGapM, bestS = 0f;
                    foreach (int packed in segs)
                    {
                        int oi = packed >> 12;
                        if (oi == e.index || !seen.Add(oi)) continue;
                        var o = map.edges[oi];
                        if (o == null || o.a == o.b || o.stS == null || o.pts == null) continue;
                        float po = TouchPrio(o);
                        if (po < pe || (po == pe && oi > e.index)) continue;       // the lesser road follows
                        ProjectOn(o, p, out float so);
                        if (so <= solveTrims.atA[oi] + 0.01f || so >= o.length - solveTrims.atB[oi] - 0.01f) continue;   // past o's drawn ribbon
                        var to = o.TangentAt(so);
                        var q = o.PointAt(so) + new Vector2(-to.y, to.x) * solveTrims.CentreAt(o, so);
                        float gap = (p - q).magnitude - hwE - solveTrims.HalfWidthAt(o, so);
                        if (gap < bestGap) { bestGap = gap; best = oi; bestS = so; }
                    }
                    if (best >= 0) vsTouch.Add((e.index, i, best, bestS, bestGap));
                }
            }
        }

        static void TouchCensus(CityMap map)
        {
            VsTouchOff.Clear(); VsTouchStations = vsTouch.Count; VsTouchStructure = VsTouchSeparated = 0;
            foreach (var (ei, st, h, hsAt, gap) in vsTouch)
            {
                var e = map.edges[ei]; var H = map.edges[h];
                if (H.bridge || H.tunnel || H.ElevatedAt(hsAt)) { VsTouchStructure++; continue; }
                float off = e.YAt(e.stS[st]) - H.YAt(hsAt);
                float a = Mathf.Abs(off);
                if (a > VsTouchSeparatedM) { VsTouchSeparated++; continue; }
                if (a <= 0.03f) continue;
                float m = 0.5f * (e.stS[Mathf.Min(e.stS.Length - 1, st + 1)] - e.stS[Mathf.Max(0, st - 1)]);
                VsTouchOff.Add((ei, st, h, hsAt, off, a > VsTouchMaxM ? 1 : 0, m));
            }
        }

        /// <summary>(STEPS-1215) A following station's drawn change less its host's drawn change there (m; 0 = the two
        /// surfaces moved together, as the solve seated them).</summary>
        static float SeatOffAt(CityMap map, CityMap.Edge e, int st, int host, float hostS, bool hard)
        {
            var H = map.edges[host];
            // a station the solve SEATED (a ramp inside its host's pavement) is the host's surface itself
            if (hard) return e.YAt(e.stS[st]) - H.YAt(hostS);
            // (JUNCTION-1217) a soft seat the junction levels read as one surface, and one that is the two halves of a road
            if (JunctionLevelOn && jlByHeight.Count + jlFree.Count > 0)
            {
                long jk = ((long)e.index << 20) | (uint)st;
                if (jlFree.Contains(jk)) return 0f;
                if (jlByHeight.Contains(jk)) return e.YAt(e.stS[st]) - H.YAt(hostS);
            }
            float dB = e.YAt(e.stS[st]) - e.stY[st];
            float dH = H.YAt(hostS) - H.StationYAt(hostS);
            return dB - dH;
        }
        /// <summary>
        /// (STEPS-1215, PSX_CITY_STEPFIX) THE SEATS CLOSED. The owner on PC125 (University City Boulevard's slip to North
        /// Tryon Street): "Some intersections look like they were involved in an earthquake" - the slip lay 28-34 cm
        /// UNDER the pavement of the road it leaves, over its first 45 m. The height solve had SEATED the slip on its
        /// host (their stations agree to the millimetre). The drawn profile then moves a host with its vertical curves
        /// and is meant to carry that change onto every seated branch - but a branch chain is drawn ONCE, after its
        /// host's FIRST drawing; the redraw rounds draw a host again when its end junction has moved (here the
        /// boulevard rose 30-42 cm with North Tryon's sag curve) and nothing draws the branch seated on it again. And
        /// the change was eased off from the seat's LAST station, while for some metres more the two pavements still
        /// touch (the paved gore).
        /// Drawing those chains again moves their nodes and re-deals the city (tried: 1,219 chains, ends up to 1.16 m
        /// off their nodes), so, like the stale ends, each branch is put right ON ITS OWN EDGE ONLY: at every station
        /// that follows a host (the solve's seats, a street branch's soft seats, and the stations past a seat's end
        /// that still lie against the host's pavement: <see cref="vsFollow"/>) the branch's drawn change is made the
        /// host's drawn change there; between two following stations the correction runs on a smoothstep; past the
        /// run it is eased to nothing over at least VsEndEaseMinM, 1 % of grade per cm; an end at a junction keeps
        /// its node's height (a two-arm node between two following ends moves with them). Hosts first, twice (a ramp
        /// seated on a ramp). Not touched: a branch within VsSeatRedrawTolM of its host (PC125's profile bit for
        /// bit), a station a deck or a structure holds on that side, a station more than VsSeatCloseMaxM off (not one
        /// surface with its host: listed by the census). No node with three arms or more moves; no other edge moves.
        /// </summary>
        static void CloseSeats(CityMap map)
        {
            VsSeatClosedEdges = VsSeatClosedStations = VsSeatHeld = VsSeatRefused = VsSeatEaseOver = VsSeatThru = VsSeatTapered = VsSeatSpans = VsSeatPartedTaken = VsSeatBetter = 0; VsSeatClosedMax = 0f;
            vsLeft.Clear(); vsOrigProfile.Clear(); VsPlanLog.Clear(); vsPartedFirst.Clear(); vsPartedTaken.Clear();
            VsSeatClosedList.Clear(); vsRefusedEdges.Clear();
            var fol = new Dictionary<int, List<(int st, int host, float hostS, bool hard, bool past)>>();
            void Add(int ei, int st, int h, float hsAt, bool hard, bool past)
            {
                if (!fol.TryGetValue(ei, out var l)) fol[ei] = l = new List<(int, int, float, bool, bool)>(8);
                foreach (var q in l) if (q.st == st) return;
                l.Add((st, h, hsAt, hard, past));
            }
            foreach (var e in map.edges)
            {
                var hs = vsHost[e.index]; if (hs == null) continue;
                for (int i = 0; i < hs.Length; i++) if (hs[i] >= 0) Add(e.index, i, hs[i], vsHostS[e.index][i], e.SeatedAt(i), false);
            }
            foreach (var (ei, st, h, hsAt, hard) in vsFollow) Add(ei, st, h, hsAt, hard, true);
            // (round 2, PSX_CITY_STEPFIX_TOUCH) road against road with no seat: follows the greater road like a station past a seat's end
            var touchSt = new HashSet<long>();
            if (VsTouchOn) foreach (var (ei, st, h, hsAt, gap) in vsTouch) if (!map.edges[h].bridge && !map.edges[h].tunnel && !map.edges[h].ElevatedAt(hsAt)) { Add(ei, st, h, hsAt, true, true); touchSt.Add(((long)ei << 20) | (uint)st); }
            // (round 2) ONE ROAD FOLLOWS, NOT BOTH - TRIED, OFF (VsSeatOneFollows). Where two roads each follow the other at
            // some of their stations (the two halves of a divided road, each the other's soft seat) putting one right moves
            // the other's target: ten such ends stay up to 0.136 m off after three passes. Letting only the LESSER road
            // follow (the touch plan's order) and dropping the greater road's stations toward it measured WORSE on the
            // whole-city seat census (148 stations at 66 branch ends -> 152 at 72; 16 ends of the greater roads left up to
            // 0.217 m off), so it is off. The census names the dropped stations when it is on (SeatWhy bit 64).
            vsMutualDropped.Clear(); VsSeatMutual = 0;
            if (VsSeatOneFollows)
            {
                var hostsOf = new Dictionary<int, HashSet<int>>();
                foreach (var kv in fol) { var hsSet = new HashSet<int>(); foreach (var q in kv.Value) hsSet.Add(q.host); hostsOf[kv.Key] = hsSet; }
                foreach (var kv in fol)
                {
                    int A = kv.Key; float pA = TouchPrio(map.edges[A]);
                    int before = kv.Value.Count;
                    kv.Value.RemoveAll(q =>
                    {
                        int B = q.host;
                        if (!hostsOf.TryGetValue(B, out var hb) || !hb.Contains(A)) return false;   // B does not follow A anywhere
                        float pB = TouchPrio(map.edges[B]);
                        bool aGreater = pA > pB || (pA == pB && A < B);
                        if (aGreater) vsMutualDropped.Add(((long)A << 20) | (uint)q.st);
                        return aGreater;
                    });
                    if (kv.Value.Count < before) VsSeatMutual++;
                }
            }
            var keys = new List<int>(fol.Keys); keys.Sort();
            bool FollowsAtEnd(int ei, int node)
            {
                if (!fol.TryGetValue(ei, out var l)) return false;
                var e = map.edges[ei]; int want = e.a == node ? 0 : e.stS.Length - 1;
                foreach (var q in l) if (q.st == want) return true;
                return false;
            }
            for (int pass = 0; pass < 3; pass++)   // hosts first; a ramp seated on a ramp, and once more (round 2: the census moved by a few stations with the second pass)
            {
                var nodeC = new Dictionary<int, float>();
                foreach (int ei in keys)
                {
                    var e = map.edges[ei];
                    int n = e.stS.Length;
                    if (n < 2 || e.a == e.b) continue;
                    var c = new float[n]; var has = new bool[n];
                    var hostSt = new int[n]; var offSt = new float[n];
                    for (int i = 0; i < n; i++) hostSt[i] = -1;
                    // (round 3) the stations past a seat's end this pass reads as parted: one next to a run may be taken with its end's ease
                    var partHas = new bool[n]; var partOffA = new float[n]; var partHostA = new int[n]; var partHardA = new bool[n];
                    float worst = 0f; int moved = 0;
                    // a station more than VsSeatCloseMaxM off is not one surface with its host (a ramp on its way up to a bridge,
                    // a seat found on the wrong road): the WHOLE edge is left as it is, for the census to list
                    bool refuse = false;
                    foreach (var (st, h, hsAt, hard, past) in fol[ei])
                        if (!past && Mathf.Abs(SeatOffAt(map, e, st, h, hsAt, hard)) > VsSeatCloseMaxM) { refuse = true; break; }
                    if (refuse) { if (pass == 0) VsSeatRefused++; vsRefusedEdges.Add(ei); continue; }
                    foreach (var (st, h, hsAt, hard, past) in fol[ei])
                    {
                        if (e.stElev != null && st < e.stElev.Length && e.stElev[st]) continue;   // on structure: the deck's
                        float off = SeatOffAt(map, e, st, h, hsAt, hard);
                        // past the seat's end and already VsFollowMaxM off: the two roads have parted in height (a ramp on its way up or down)
                        long pk = ((long)ei << 20) | (uint)st;
                        bool partedNow = past && Mathf.Abs(off) > (touchSt.Contains(pk) ? VsTouchMaxM : VsFollowMaxM);
                        if (partedNow && pass == 0) vsPartedFirst.Add(pk);
                        // (round 3, b) ...and a station the FIRST pass read as parted is no control in a later pass either, although its neighbour's
                        // correction has brought it inside the limit (33 of PC125's 38 were taken that way in round 2, 0.54 m of them inside the
                        // 10 m past n6152): it is taken only with an end's ease that fits (below)
                        if (partedNow || (past && VsEndFitOn && vsPartedFirst.Contains(pk) && !vsPartedTaken.Contains(pk))) { partHas[st] = true; partOffA[st] = off; partHostA[st] = h; partHardA[st] = hard; continue; }
                        byte hc = vsHiC[ei][st], lc = vsLoC[ei][st];
                        bool held = off < 0f ? (hc == VsCauseDeck || hc == VsCauseStructure) : (lc == VsCauseDeck || lc == VsCauseStructure);
                        if (held) { if (pass == 0 && Mathf.Abs(off) > VsSeatRedrawTolM) VsSeatHeld++; continue; }
                        c[st] = -off; has[st] = true;
                        if (hard) { hostSt[st] = h; offSt[st] = off; }
                        if (Mathf.Abs(off) > VsSeatRedrawTolM) { worst = Mathf.Max(worst, Mathf.Abs(off)); moved++; }
                    }
                    if (worst <= VsSeatRedrawTolM) continue;
                    // the ends: a junction's node stays; a two-arm node between two following ends moves with them
                    // (round 3) an end not carried is read by the gate's measure further down. A bridge or tunnel edge keeps round 2's ends; so
                    // does any end or span with a station on structure where its plan could reach (the deck keeps its height)
                    bool structured = e.bridge || e.tunnel;
                    float FirstElevAfter(float s0)
                    {
                        if (e.stElev != null) for (int i = 0; i < e.stElev.Length && i < n; i++) if (e.stElev[i] && e.stS[i] >= s0 - 1e-3f) return e.stS[i];
                        return float.MaxValue;
                    }
                    float LastElevBefore(float s0)
                    {
                        if (e.stElev != null) for (int i = Mathf.Min(e.stElev.Length, n) - 1; i >= 0; i--) if (e.stElev[i] && e.stS[i] <= s0 + 1e-3f) return e.stS[i];
                        return float.MinValue;
                    }
                    var endMode = new int[2];   // 0 = held on its node inside the edge (rounds 1 and 2), 1 = carried with the other edge's end, 2 = round 3's plan
                    var endHad = new bool[2]; var endFull = new float[2];
                    var endResid = new float[2];
                    for (int end = 0; end < 2; end++)
                    {
                        int i = end == 0 ? 0 : n - 1, node = end == 0 ? e.a : e.b;
                        bool carry = false;
                        if (has[i] && map.nodeEdges[node].Count == 2)
                        {
                            int other = map.nodeEdges[node][0] == ei ? map.nodeEdges[node][1] : map.nodeEdges[node][0];
                            carry = other != ei && FollowsAtEnd(other, node);
                        }
                        if (carry)
                        {
                            endMode[end] = 1;
                            if (nodeC.TryGetValue(node, out float nc)) c[i] = nc;
                            else { nodeC[node] = c[i]; map.nodeY[node] += c[i]; }
                        }
                        else { endHad[end] = has[i]; endFull[end] = has[i] ? c[i] : 0f; endResid[end] = has[i] ? -c[i] : 0f; c[i] = 0f; has[i] = true; }
                    }
                    var pin = new bool[n];   // (none: a station on structure stays out of the controls, as in round 1)
                    // (round 2) a junction end that is itself off its host: the node keeps its height, and what its end station
                    // lacks is given back along the run over VsSeatEaseMinM or more, not inside the first span (a 30 cm
                    // correction 5 m from a node was a 9 % ramp)
                    for (int end = 0; end < 2; end++)
                    {
                        float r0 = endResid[end];
                        if (!VsSeatNodeSpread || Mathf.Abs(r0) <= 0.005f) continue;
                        float s0 = end == 0 ? 0f : e.length;
                        float Lr = Mathf.Min(0.5f * e.length, Mathf.Max(VsSeatEaseMinM, VsSeatEasePerM * Mathf.Abs(r0)));
                        for (int i = 1; i + 1 < n; i++)
                        {
                            if (!has[i] || pin[i]) continue;
                            float x = Mathf.Abs(e.stS[i] - s0) / Lr;
                            if (x < 1f) c[i] += r0 * (1f - x * x * (3f - 2f * x));
                        }
                    }
                    // the correction along the edge, between its controlled stations
                    var ci = new List<int>(n);
                    for (int i = 0; i < n; i++) if (has[i]) ci.Add(i);
                    int K = ci.Count;
                    bool gap0 = false, gap1 = false;   // (round 3) an end in the plan whose end station is no control: the span beside it is the plan's
                    bool GapSpan(int q) => (q == 0 && gap0) || (q == K - 2 && gap1);
                    // (round 2) ...of ONE host: between two stations seated on two different roads each road's surface would be read
                    // at the other's end of the span, where its projection is clamped to its own end; such a span runs on the
                    // correction's own cubic
                    bool SeatSpan(int q) => q >= 0 && q + 1 < K && !GapSpan(q) && ci[q + 1] == ci[q] + 1 && hostSt[ci[q]] >= 0 && hostSt[ci[q + 1]] == hostSt[ci[q]] && e.stS[ci[q + 1]] - e.stS[ci[q]] >= 1e-3f;
                    bool RunSpan(int q) => q >= 0 && q + 1 < K && !GapSpan(q) && ci[q + 1] == ci[q] + 1;
                    // between two SEATED stations the branch IS its host's drawn surface (a correction run from station to
                    // station on a smoothstep bent the grade at every station: the line gate's grade-break class rose). Each end
                    // keeps what its control left of its own offset.
                    float SeatC(int q, float s)
                    {
                        int ia = ci[q], ib = ci[q + 1];
                        float sa = e.stS[ia], sb = e.stS[ib];
                        s = Mathf.Clamp(s, sa, sb);
                        var P = e.PointAt(s);
                        var Ha = map.edges[hostSt[ia]]; ProjectOn(Ha, P, out float hsa);
                        float ra = c[ia] + offSt[ia], rb = c[ib] + offSt[ib];
                        float xt = Mathf.Clamp01((s - sa) / (sb - sa)); xt = xt * xt * (3f - 2f * xt);
                        // a span that reaches past the host's own end (either of its stations projects onto the end): the host's
                        // surface is not under the branch there - the two stations' corrections, blended, over the whole span
                        ProjectOn(Ha, e.PointAt(sa), out float hA0); ProjectOn(Ha, e.PointAt(sb), out float hB0);
                        if (hA0 <= 0.01f || hA0 >= Ha.length - 0.01f || hB0 <= 0.01f || hB0 >= Ha.length - 0.01f) return Mathf.Lerp(c[ia], c[ib], xt);
                        return Ha.YAt(hsa) + Mathf.Lerp(ra, rb, xt) - e.YAt(s);
                    }
                    // (round 2) THE CORRECTION IS C1: its grade at each control comes from the seated span beside it, else
                    // through its neighbours of the run (not level at every station: that made a stair), else level
                    var mt = new float[K]; var mRaw = new float[K];   // (round 3) mRaw: the same grade, held to 4 % (an end's or a span's own ease takes it whole)
                    var spanMode = new int[K]; var spanL = new float[K]; var spanTaper = new float[K]; var taperSpans = new List<int>(2);   // (round 3) see THE SPANS BETWEEN TWO RUNS
                    void BuildMt()
                    {
                    for (int q = 0; q < K; q++)
                    {
                        mt[q] = 0f;
                        float sq = e.stS[ci[q]];
                        if (SeatSpan(q - 1)) mt[q] = (SeatC(q - 1, sq) - SeatC(q - 1, sq - 0.5f)) / 0.5f;
                        else if (SeatSpan(q)) mt[q] = (SeatC(q, sq + 0.5f) - SeatC(q, sq)) / 0.5f;
                        else if (pin[ci[q]] || ci[q] == 0 || ci[q] == n - 1) mt[q] = 0f;
                        else if (RunSpan(q - 1) && RunSpan(q)) mt[q] = (c[ci[q + 1]] - c[ci[q - 1]]) / Mathf.Max(0.5f, e.stS[ci[q + 1]] - e.stS[ci[q - 1]]);
                        else if (RunSpan(q - 1)) mt[q] = (c[ci[q]] - c[ci[q - 1]]) / Mathf.Max(0.5f, sq - e.stS[ci[q - 1]]);
                        else if (RunSpan(q)) mt[q] = (c[ci[q + 1]] - c[ci[q]]) / Mathf.Max(0.5f, e.stS[ci[q + 1]] - sq);
                        mRaw[q] = Mathf.Clamp(mt[q], -0.04f, 0.04f); mt[q] = Mathf.Clamp(mt[q], -0.02f, 0.02f);
                    }
                    }
                    float Herm(float ca, float m0, float cb, float m1, float L, float x)
                    {
                        x = Mathf.Clamp01(x);
                        float x2 = x * x, x3 = x2 * x;
                        return ca * (2f * x3 - 3f * x2 + 1f) + m0 * L * (x3 - 2f * x2 + x) + cb * (-2f * x3 + 3f * x2) + m1 * L * (x3 - x2);
                    }
                    var easeL = new float[K];
                    // (round 3) how far an ease may carry its control's grade on past the control's own correction (m)
                    float EndOver(float cv) => Mathf.Max(VsEndOvershootM, VsEndOvershootShare * Mathf.Abs(cv));
                    // (round 3) a span the plan has taken: each of its two controls eased to nothing on its own over the span's ease
                    // length (C1 at the control: the grade the correction has there goes on), the two added
                    float SpanTwo(int q, float s)
                    {
                        int ia = ci[q], ib = ci[q + 1];
                        float sa = e.stS[ia], d = e.stS[ib] - sa;
                        if (d < 1e-3f) return c[ib];
                        float L = Mathf.Min(d, spanL[q] > 0f ? spanL[q] : d);
                        float u = Mathf.Clamp(s - sa, 0f, d), v = d - u;
                        float mxA = EndOver(c[ia]) * 6.75f / Mathf.Max(1f, L), mxB = EndOver(c[ib]) * 6.75f / Mathf.Max(1f, L);
                        float va = u >= L ? 0f : Herm(c[ia], Mathf.Clamp(mRaw[q], -mxA, mxA), 0f, 0f, L, u / L);
                        float vb = v >= L ? 0f : Herm(c[ib], Mathf.Clamp(-mRaw[q + 1], -mxB, mxB), 0f, 0f, L, v / L);
                        return va + vb;
                    }
                    // (round 3) between the controls nearest the two ends (the whole edge, but for an end the plan has taken: its span is the plan's)
                    int qLo = 0, qHi = K - 2, iA0 = ci[0], iA1 = ci[K - 1]; float sA0 = e.stS[ci[0]], sA1 = e.stS[ci[K - 1]];
                    float BaseIn(float s)
                    {
                        if (qLo > qHi) return c[iA0];
                        s = Mathf.Clamp(s, sA0, sA1);
                        for (int q = qLo; q <= qHi; q++)
                        {
                            int ia = ci[q], ib = ci[q + 1];
                            float sa = e.stS[ia], sb = e.stS[ib];
                            if (s > sb && q < qHi) continue;
                            if (spanMode[q] == 2) return SpanTwo(q, s);
                            if (SeatSpan(q)) return SeatC(q, s);
                            float ca = c[ia], cb = c[ib], d = sb - sa;
                            if (d < 1e-3f) return cb;
                            float L = RunSpan(q) ? d : Mathf.Min(d, easeL[q]);
                            // the grade a cubic starts or ends with carries it past its ends' values by 4/27 of grade x length:
                            // no more than VsSeatOvershootM of that (a 2 % start over a 600 m span dug a ramp 1.9 m under itself)
                            float mMax = VsSeatOvershootM * 6.75f / Mathf.Max(1f, Mathf.Min(L, d));
                            float m0 = Mathf.Clamp(mt[q], -mMax, mMax), m1 = Mathf.Clamp(mt[q + 1], -mMax, mMax);
                            if (L >= d - 1e-3f) return Herm(ca, m0, cb, m1, d, (s - sa) / d);
                            // an ease shorter than its span lies against the larger change; the rest of the span holds the other end's
                            if (Mathf.Abs(ca) >= Mathf.Abs(cb)) return s >= sa + L ? cb : Herm(ca, m0, cb, 0f, L, (s - sa) / L);
                            return s <= sb - L ? ca : Herm(ca, 0f, cb, m1, L, (s - (sb - L)) / L);
                        }
                        return 0f;
                    }
                    // (round 2) THE EASE'S LENGTH, BY THE LINE GATE'S OWN MEASURE. Round 1 eased a correction off over 12 m or
                    // 1 % of grade per cm: on ramp e13684 that left 1.7 % of grade change inside 10 m against the gate's 0.9 % at
                    // 35 mph (|2 g(10 m) - g(20 m)|, CityAudit.LineGate2 LgGradeBreaks). Each ease now takes the shortest of
                    // VsSeatEaseTryM (never under VsSeatEasePerM a metre of change, never past its span) for which that measure,
                    // read every metre on the corrected profile, is no more than on PC125's profile or half the limit of
                    // the road's speed, whichever is the larger; when none does, the one that comes closest.
                    float mph = e.speedKmh > 0 ? e.speedKmh / 1.609344f : e.link ? 35f : VsGateMph[Mathf.Clamp(e.cls, 0, 5)];
                    float lim = Mathf.Clamp(mph <= 40f ? 1.2f - 0.02f * (mph - 20f) : mph <= 50f ? 0.8f - 0.02f * (mph - 40f) : 0.6f - 0.02f * (mph - 50f), 0.2f, 1.2f) * 0.01f;
                    float LimOf(CityMap.Edge x)
                    {
                        float m2 = x.speedKmh > 0 ? x.speedKmh / 1.609344f : x.link ? 35f : VsGateMph[Mathf.Clamp(x.cls, 0, 5)];
                        return Mathf.Clamp(m2 <= 40f ? 1.2f - 0.02f * (m2 - 20f) : m2 <= 50f ? 0.8f - 0.02f * (m2 - 40f) : 0.6f - 0.02f * (m2 - 50f), 0.2f, 1.2f) * 0.01f;
                    }
                    float BreakOver(float a0, float a1)
                    {
                        // the worst of (the measure on the corrected profile - the larger of PC125's there and half the limit)
                        float worstK = -1f;
                        for (float s = Mathf.Max(20f, a0); s <= Mathf.Min(e.length - 20f, a1); s += 1f)
                        {
                            float y0 = e.YAt(s), yp1 = e.YAt(s + 10f), ym1 = e.YAt(s - 10f), yp2 = e.YAt(s + 20f), ym2 = e.YAt(s - 20f);
                            float kOld = Mathf.Abs(2f * ((yp1 - y0) / 10f - (y0 - ym1) / 10f) - ((yp2 - y0) / 20f - (y0 - ym2) / 20f));
                            y0 += BaseIn(s); yp1 += BaseIn(s + 10f); ym1 += BaseIn(s - 10f); yp2 += BaseIn(s + 20f); ym2 += BaseIn(s - 20f);
                            float kNew = Mathf.Abs(2f * ((yp1 - y0) / 10f - (y0 - ym1) / 10f) - ((yp2 - y0) / 20f - (y0 - ym2) / 20f));
                            worstK = Mathf.Max(worstK, kNew - Mathf.Max(kOld, 0.5f * lim));
                        }
                        return worstK;
                    }
                    int overIn = 0;
                    void BuildEases()
                    {
                    overIn = 0;
                    for (int q = 0; q + 1 < K; q++) easeL[q] = 0f;
                    for (int q = 0; q + 1 < K; q++)
                    {
                        if (RunSpan(q) || GapSpan(q) || spanMode[q] == 2) continue;
                        float sa = e.stS[ci[q]], sb = e.stS[ci[q + 1]], d = sb - sa;
                        float dc = Mathf.Abs(c[ci[q]] - c[ci[q + 1]]);
                        float floorL = Mathf.Max(VsSeatEaseMinM, VsSeatEasePerM * dc);
                        // not over a structure any further than round 1's ease went (12 m, 1 % of grade per cm): the deck
                        // keeps the height its clearances were fitted to
                        bool atA0 = Mathf.Abs(c[ci[q]]) >= Mathf.Abs(c[ci[q + 1]]);
                        float toDeck = float.MaxValue;
                        if (e.stElev != null)
                            for (int i = ci[q] + 1; i < ci[q + 1]; i++)
                                if (i < e.stElev.Length && e.stElev[i]) toDeck = Mathf.Min(toDeck, atA0 ? e.stS[i] - sa : sb - e.stS[i]);
                        if (toDeck < float.MaxValue) d = Mathf.Min(d, Mathf.Max(toDeck, Mathf.Max(VsEndEaseMinM, 100f * dc)));
                        easeL[q] = Mathf.Min(d, floorL);
                        if (dc < 1e-5f && Mathf.Abs(mt[q]) < 1e-5f && Mathf.Abs(mt[q + 1]) < 1e-5f) continue;
                        if (easeL[q] >= d - 1e-3f) continue;   // the span is all it has
                        bool atA = Mathf.Abs(c[ci[q]]) >= Mathf.Abs(c[ci[q + 1]]);
                        float bestL = easeL[q], bestK = float.MaxValue;
                        foreach (float tryL in VsSeatEaseTryM)
                        {
                            float L = Mathf.Min(d, Mathf.Max(tryL, floorL));
                            easeL[q] = L;
                            float kw = atA ? BreakOver(sa - 12f, sa + L + 12f) : BreakOver(sb - L - 12f, sb + 12f);
                            if (kw < bestK - 1e-6f) { bestK = kw; bestL = L; }
                            if (kw <= 0f || L >= d - 1e-3f) break;
                        }
                        easeL[q] = bestL;
                        if (bestK > 0f && bestK < float.MaxValue) overIn++;
                    }
                    }
                    // ============================================================================================
                    // (round 3, PSX_CITY_STEPFIX_ENDS) THE ENDS AND THE SPANS BY THE GATE'S MEASURE. Rounds 1 and 2 held an end that is
                    // not carried on its node: whatever the station beside it was corrected by had to be taken up inside the
                    // span between them. On the I-277 ramp e4616 that was 0.54 m in the 10 m past the two-arm node n6152
                    // (10.9 % where PC125 had 5.4 %: a hump, the line gate's worst new grade break, 8.6 %). Now each end and
                    // each span between two runs is first READ as the line gate reads a grade break: its own measure
                    // |2 g(10 m) - g(20 m)|, every metre along the chain a painted line runs on through the node (ChainNext),
                    // only where the gate can read (20 m or more inside the drawn ribbon: FanDist), on PC125's profile, on
                    // the profile as it stands and with the plan. A stretch whose plan reads no worse than PC125 does within
                    // VsGateNearM, than it reads now, than its host reads there (HostRef) or than VsGateShare of the limit of
                    // the road's speed stays EXACTLY as round 2 drew it. One that does not:
                    //   (a) an END is eased THROUGH a two-arm node into the edge before it: the node moves with the ease and
                    //       the other edge takes its tail (up to VsThruMaxM, never onto a station that follows a host or
                    //       stands on structure), C1 at the control, over the shortest length of VsEndEaseTryM that fits;
                    //   (b) a station between the run and the node that the FIRST pass read as parted (over 0.45 m off) is
                    //       taken with the run only if the end's ease then fits; otherwise it is no control in any pass;
                    //   (c) where no ease fits: a bend that would read over VsHumpK limits (a hump) is traded for part of
                    //       PC125's step - the correction is WEIGHTED from nothing (at the node, or VsTaperGapM past the
                    //       control) to the whole of it over the shortest length of VsSeatTaperTryM that fits (the census
                    //       lists the stations: SeatWhy bit 128); a lesser bend keeps its whole correction on the best ease
                    //       there is. Weighting EVERY end a node stops (item 1c to the letter) is behind
                    //       PSX_CITY_STEPFIX_NODEW, OFF: it reopened 265 branch ends for 15 of the gate's 99 places.
                    // A bridge or tunnel edge keeps round 2's ends, and so does an end or span whose plan could reach a deck.
                    // PSX_CITY_STEPFIX_ENDS=0: every end and span as round 2 drew them.
                    // ============================================================================================
                    var gapL = new float[2]; var taperL = new float[2]; var tailUsed = new float[2]; var tailMax = new float[2];
                    var thruE = new int[] { -1, -1 }; var thruEnd = new int[2];
                    var p0 = new float[2];   // a weighted end: how far past its nearest control the weight is nothing (m; the node, or VsTaperGapM)
                    float Sm(float v) { v = Mathf.Clamp01(v); return v * v * (3f - 2f * v); }
                    // the weight of an end at arc s of this edge (1 = the whole correction)
                    float WAt(int end, float s) => taperL[end] <= 0f ? 1f : Sm((p0[end] + (end == 0 ? s - sA0 : sA1 - s)) / taperL[end]);
                    // the weight of the spans between two runs no ease fits (nothing at the span's middle, the whole of it a weight's length away)
                    float WSpan(float s)
                    {
                        float w = 1f;
                        foreach (int q in taperSpans)
                        {
                            float sa = e.stS[ci[q]], sb = e.stS[ci[q + 1]], pA = Mathf.Min(0.5f * (sb - sa), VsTaperGapM);
                            w *= Sm((s <= sa + pA ? sa + pA - s : s >= sb - pA ? s - (sb - pA) : 0f) / spanTaper[q]);
                        }
                        return w;
                    }
                    // the correction d metres from the control nearest an end, toward and through its node, before the weights
                    float GapVal(int end, float d)
                    {
                        float cA = c[end == 0 ? iA0 : iA1];
                        // the grade the correction has at that control goes on toward the node (a ramp that comes up to its road from below
                        // is further under the road's line the nearer the node: held level there, the grade broke at the control by the
                        // whole of the two roads' difference, 2.1 % on e4616), as far as carries it VsEndOvershootShare of itself on
                        float mq = mRaw[end == 0 ? (gap0 ? 1 : 0) : (gap1 ? K - 2 : K - 1)] * (end == 0 ? -1f : 1f);
                        float over = EndOver(cA);
                        if (taperL[end] > 0f) return cA + Mathf.Sign(mq) * over * (1f - Mathf.Exp(-Mathf.Abs(mq) * Mathf.Max(0f, d) / over));
                        float L = gapL[end];
                        if (L <= 1e-3f || d >= L) return 0f;
                        float mMax = over * 6.75f / Mathf.Max(1f, L);
                        return Herm(cA, Mathf.Clamp(mq, -mMax, mMax), 0f, 0f, L, d / L);
                    }
                    int NL = Mathf.Max(1, Mathf.FloorToInt(e.length)); const int R = VsChainReachM; int NT = NL + 1 + 2 * R;
                    var baseGrid = new float[NL + 1];
                    void Build()
                    {
                        qLo = gap0 ? 1 : 0; qHi = gap1 ? K - 3 : K - 2;
                        iA0 = ci[gap0 ? 1 : 0]; iA1 = ci[gap1 ? K - 2 : K - 1]; sA0 = e.stS[iA0]; sA1 = e.stS[iA1];
                        BuildMt(); BuildEases();
                        for (int t = 0; t <= NL; t++) baseGrid[t] = BaseIn(Mathf.Min(t, e.length));
                    }
                    // what the plan adds at arc s of this edge; at metre t of it (from the grid); dOut metres past an end's node
                    float AddIn(float s)
                    {
                        float v = gap0 && s < sA0 ? GapVal(0, sA0 - s) : gap1 && s > sA1 ? GapVal(1, s - sA1) : BaseIn(s);
                        return v * WAt(0, s) * WAt(1, s) * WSpan(s);
                    }
                    float AddGrid(int t)
                    {
                        float s = Mathf.Min(t, e.length);
                        float v = gap0 && s < sA0 ? GapVal(0, sA0 - s) : gap1 && s > sA1 ? GapVal(1, s - sA1) : baseGrid[t];
                        return v * WAt(0, s) * WAt(1, s) * WSpan(s);
                    }
                    float AddOut(int end, float dOut)
                    {
                        if (thruE[end] < 0 || dOut > tailUsed[end] + 1e-3f) return 0f;
                        float dnO = end == 0 ? sA0 : e.length - sA1;
                        float v = taperL[end] > 0f ? GapVal(end, dnO + dOut) * Sm((tailUsed[end] - dOut) / taperL[end]) : GapVal(end, dnO + dOut);
                        return v * WAt(1 - end, end == 0 ? 0f : e.length) * WSpan(end == 0 ? 0f : e.length);
                    }
                    // the chain through this edge, a sample a metre: index R + t is metre t of the edge, below and above it the
                    // road before its a end and past its b end
                    var yCur = new float[NT]; var yOrg = new float[NT]; var yNew = new float[NT]; var kRef = new float[NT];
                    int evLo = 20, evHi = int.MaxValue;   // (round 3) the chain's readable metres: 20 m inside the drawn ribbon's ends (FanDist)
                    float limChain = lim, lastK = 0f;   // lastK: the measure itself at the metre EndBreak / SpanBreak found worst
                    float KOf(float[] a, int j) => Mathf.Abs(2f * ((a[j + 10] - a[j]) / 10f - (a[j] - a[j - 10]) / 10f) - ((a[j + 20] - a[j]) / 20f - (a[j] - a[j - 20]) / 20f));
                    // the height of the chain through edge x at arc s of it (under 0 and past its length: the road a line runs on into)
                    float ChainY(CityMap.Edge x, float s, bool orig)
                    {
                        var cur = x;
                        for (int hop = 0; hop < 6; hop++)
                        {
                            if (s >= 0f && s <= cur.length) break;
                            int endX = s < 0f ? 0 : 1; float over = s < 0f ? -s : s - cur.length;
                            int nx = ChainNext(map, cur, endX, out int ne);
                            if (nx < 0)
                            {
                                float sE = endX == 0 ? 0f : cur.length, sI = endX == 0 ? Mathf.Min(cur.length, 4f) : Mathf.Max(0f, cur.length - 4f);
                                float yE = orig ? OrigY(cur, sE) : cur.YAt(sE), yI = orig ? OrigY(cur, sI) : cur.YAt(sI);
                                return yE + (yE - yI) / Mathf.Max(0.5f, Mathf.Abs(sE - sI)) * over;
                            }
                            cur = map.edges[nx]; s = ne == 0 ? over : cur.length - over;
                        }
                        s = Mathf.Clamp(s, 0f, cur.length);
                        return orig ? OrigY(cur, s) : cur.YAt(s);
                    }
                    // A STATION THAT FOLLOWS A HOST MAY READ WHAT ITS HOST READS THERE: on its host's surface a branch has its host's own
                    // grade breaks (University City Boulevard has three by the owner's slip), and a break the host had in PC125 at that
                    // place is no new one (the gate counts a row new only with no PC125 row within 25 m). Worked out only for an edge
                    // whose end did not fit without it.
                    bool hostRefDone = false;
                    void HostRef()
                    {
                        foreach (var (st, h, hsAt, hard, past) in fol[ei])
                        {
                            if (!has[st]) continue;
                            var H = map.edges[h]; float kH = 0f; bool two = vsOrigProfile.Count > 0;
                            for (float hs = hsAt - VsHostNearM; hs <= hsAt + VsHostNearM; hs += 2f)
                            {
                                for (int pass2 = 0; pass2 < (two ? 2 : 1); pass2++)
                                {
                                    bool og = pass2 == 1;
                                    float y0 = ChainY(H, hs, og), yp1 = ChainY(H, hs + 10f, og), ym1 = ChainY(H, hs - 10f, og), yp2 = ChainY(H, hs + 20f, og), ym2 = ChainY(H, hs - 20f, og);
                                    kH = Mathf.Max(kH, Mathf.Abs(2f * ((yp1 - y0) / 10f - (y0 - ym1) / 10f) - ((yp2 - y0) / 20f - (y0 - ym2) / 20f)));
                                }
                            }
                            int tLo = Mathf.Max(0, Mathf.FloorToInt(e.stS[Mathf.Max(0, st - 1)]) - VsGateNearM), tHi = Mathf.Min(NL, Mathf.CeilToInt(e.stS[Mathf.Min(n - 1, st + 1)]) + VsGateNearM);
                            for (int t = tLo; t <= tHi; t++) kRef[R + t] = Mathf.Max(kRef[R + t], kH);
                        }
                    }
                    void FillChain()
                    {
                        for (int t = 0; t <= NL; t++) { float s = Mathf.Min(t, e.length); yCur[R + t] = e.YAt(s); yOrg[R + t] = OrigY(e, s); }
                        for (int end = 0; end < 2; end++)
                        {
                            var cur = e; int cend = end; float baseD = 0f; int hops = 0;
                            int nx = ChainNext(map, cur, cend, out int ne);
                            if (nx >= 0) limChain = Mathf.Min(limChain, LimOf(map.edges[nx]));
                            for (int k = 1; k <= R; k++)
                            {
                                float dOut = end == 0 ? k : NL + k - e.length;
                                while (nx >= 0 && dOut - baseD > map.edges[nx].length && hops < 16)
                                {
                                    baseD += map.edges[nx].length; cur = map.edges[nx]; cend = 1 - ne; hops++;
                                    nx = ChainNext(map, cur, cend, out ne);
                                }
                                int j = end == 0 ? R - k : R + NL + k;
                                if (nx >= 0 && dOut - baseD <= map.edges[nx].length)
                                {
                                    var o = map.edges[nx]; float d = dOut - baseD, so = ne == 0 ? d : o.length - d;
                                    yCur[j] = o.YAt(so); yOrg[j] = OrigY(o, so);
                                }
                                else
                                {
                                    // no road goes on: the grade it ended with (the sampler makes no break of its own)
                                    float sEnd = cend == 0 ? 0f : cur.length, sIn = cend == 0 ? Mathf.Min(cur.length, 4f) : Mathf.Max(0f, cur.length - 4f);
                                    float span = Mathf.Max(0.5f, Mathf.Abs(sEnd - sIn)), over = dOut - baseD;
                                    yCur[j] = cur.YAt(sEnd) + (cur.YAt(sEnd) - cur.YAt(sIn)) / span * over;
                                    yOrg[j] = OrigY(cur, sEnd) + (OrigY(cur, sEnd) - OrigY(cur, sIn)) / span * over;
                                }
                            }
                        }
                        {
                            float f0 = FanDist(map, e, 0), f1 = FanDist(map, e, 1);
                            evLo = f0 >= float.MaxValue ? 20 : Mathf.Max(20, Mathf.CeilToInt(R - f0) + 20);
                            evHi = f1 >= float.MaxValue ? NT - 21 : Mathf.Min(NT - 21, Mathf.FloorToInt(R + e.length + f1) - 20);
                        }
                        // what a metre may read: PC125's worst within VsGateNearM, what it reads now, the share of the limit
                        var kO = new float[NT];
                        for (int j = 20; j < NT - 20; j++) kO[j] = KOf(yOrg, j);
                        for (int j = 20; j < NT - 20; j++)
                        {
                            float m = Mathf.Max(VsGateShare * limChain, KOf(yCur, j));
                            for (int q = Mathf.Max(20, j - VsGateNearM); q <= Mathf.Min(NT - 21, j + VsGateNearM); q++) m = Mathf.Max(m, kO[q]);
                            kRef[j] = m;
                        }
                    }
                    // the worst of (the measure with the plan - what the metre may read) where an end's ease lies
                    float EndBreak(int end)
                    {
                        float dFirst = K > 2 ? (end == 0 ? e.stS[ci[1]] : e.length - e.stS[ci[K - 2]]) : e.length;
                        float inside = dFirst + VsGateNearM + Mathf.Max(0f, taperL[end] - p0[end]);
                        int jLo, jHi;
                        if (end == 0) { jLo = R - Mathf.CeilToInt(tailUsed[0]) - 30; jHi = R + Mathf.CeilToInt(inside); }
                        else { jLo = R + NL - Mathf.CeilToInt(inside); jHi = R + NL + Mathf.CeilToInt(tailUsed[1]) + 30; }
                        jLo = Mathf.Max(Mathf.Max(20, evLo), jLo); jHi = Mathf.Min(Mathf.Min(NT - 21, evHi), jHi);
                        if (jLo > jHi) return -1f;
                        for (int j = jLo - 20; j <= jHi + 20; j++)
                        {
                            int t = j - R;
                            float add = t < 0 ? AddOut(0, -t) : t > NL ? AddOut(1, t - e.length) : AddGrid(t);
                            yNew[j] = yCur[j] + add;
                        }
                        float w = -1f;
                        for (int j = jLo; j <= jHi; j++) { float kj = KOf(yNew, j); if (kj - kRef[j] > w) { w = kj - kRef[j]; lastK = kj; } }
                        return w;
                    }
                    // the same where a span between two runs lies
                    float SpanBreak(int q)
                    {
                        float reach = VsGateNearM + Mathf.Max(0f, spanTaper[q] - Mathf.Min(0.5f * (e.stS[ci[q + 1]] - e.stS[ci[q]]), VsTaperGapM));
                        int jLo = Mathf.Max(Mathf.Max(20, evLo), R + Mathf.FloorToInt(e.stS[ci[q]] - reach)), jHi = Mathf.Min(Mathf.Min(NT - 21, evHi), R + Mathf.CeilToInt(e.stS[ci[q + 1]] + reach));
                        if (jLo > jHi) return -1f;
                        for (int j = jLo - 20; j <= jHi + 20; j++)
                        {
                            int t = j - R;
                            float add = t < 0 ? AddOut(0, -t) : t > NL ? AddOut(1, t - e.length) : AddGrid(t);
                            yNew[j] = yCur[j] + add;
                        }
                        float w = -1f;
                        for (int j = jLo; j <= jHi; j++) { float kj = KOf(yNew, j); if (kj - kRef[j] > w) { w = kj - kRef[j]; lastK = kj; } }
                        return w;
                    }
                    void RegridSpan(int q)
                    {
                        for (int t = Mathf.Max(0, Mathf.FloorToInt(e.stS[ci[q]])); t <= Mathf.Min(NL, Mathf.CeilToInt(e.stS[ci[q + 1]])); t++) baseGrid[t] = BaseIn(Mathf.Min(t, e.length));
                    }
                    void Recount()
                    {
                        ci.Clear(); for (int i = 0; i < n; i++) if (has[i]) ci.Add(i);
                        K = ci.Count;
                        mt = new float[K]; mRaw = new float[K]; easeL = new float[K]; spanMode = new int[K]; spanL = new float[K]; spanTaper = new float[K]; taperSpans.Clear();
                    }
                    Build();
                    int taperedEnds = 0, thruEnds = 0, overEnds = 0, planSpans = 0, taperedSpans = 0, partedTaken = 0, betterEnds = 0;
                    if (VsEndFitOn && structured && pass == 0) VsPlanLog.Add((pass, ei, "structure: round 2's ends kept", 0f, 0f, 0f));
                    if (VsEndFitOn && !structured && e.length >= 6f)
                    {
                        FillChain();
                        for (int end = 0; end < 2; end++)
                        {
                            if (endMode[end] != 0) continue;
                            // an end station that follows its host and is ON it already (the node stands on the road: the owner's
                            // slip) has nothing to ease: on its host's surface from the node on, it is as smooth as its host
                            if (endHad[end] && Mathf.Abs(endFull[end]) <= VsSeatRedrawTolM) continue;
                            {
                                float sFirst = K > 2 ? e.stS[ci[end == 0 ? 1 : K - 2]] : (end == 0 ? e.length : 0f);
                                if (end == 0 ? FirstElevAfter(0f) <= sFirst : LastElevBefore(e.length) >= sFirst) continue;   // a deck in the end's own stretch: as round 2
                            }
                            float wLeg = EndBreak(end);
                            if (wLeg <= VsGateEps) continue;   // as rounds 1 and 2 drew it: no worse than PC125 by the gate's measure
                            if (!hostRefDone) { HostRef(); hostRefDone = true; wLeg = EndBreak(end); if (wLeg <= VsGateEps) continue; }
                            float kLeg = lastK;
                            endMode[end] = 2;
                            int iE = end == 0 ? 0 : n - 1, nodeE = end == 0 ? e.a : e.b;
                            if (endHad[end]) c[iE] = endFull[end]; else if (end == 0) gap0 = true; else gap1 = true;
                            // (a) through a two-arm node, into the edge before it
                            if (map.nodeEdges[nodeE].Count == 2)
                            {
                                int oi = map.nodeEdges[nodeE][0] == ei ? map.nodeEdges[nodeE][1] : map.nodeEdges[nodeE][0];
                                var o = map.edges[oi];
                                if (oi != ei && o.a != o.b && !o.bridge && !o.tunnel && o.stS != null && o.stS.Length >= 2)
                                {
                                    int oe = o.a == nodeE ? 0 : 1;
                                    float tm = Mathf.Min(VsThruMaxM, o.length);
                                    if (o.stElev != null) for (int i = 0; i < o.stElev.Length && i < o.stS.Length; i++) if (o.stElev[i]) tm = Mathf.Min(tm, (oe == 0 ? o.stS[i] : o.length - o.stS[i]) - 2f);
                                    if (fol.TryGetValue(oi, out var ol)) foreach (var fq in ol) tm = Mathf.Min(tm, (oe == 0 ? o.stS[fq.st] : o.length - o.stS[fq.st]) - 1f);
                                    if (tm >= 3f) { thruE[end] = oi; thruEnd[end] = oe; tailMax[end] = tm; }
                                }
                            }
                            // (b) the stations between the run and the node this pass read as parted (within VsSeatCloseMaxM: one surface
                            // with the road beside them): taken with the run if the end's ease then fits, and only then
                            var took = new List<int>(2);
                            if (!endHad[end] && K > 2)
                                for (int st = ci[end == 0 ? 1 : K - 2] + (end == 0 ? -1 : 1); st > 0 && st < n - 1; st += end == 0 ? -1 : 1)
                                {
                                    if (!partHas[st] || has[st] || Mathf.Abs(partOffA[st]) > VsSeatCloseMaxM) break;
                                    took.Add(st);
                                }
                            float dn = 0f, cA = 0f, room = 0f, floorE = 0f, bestW = float.MaxValue, bestL = 0f, bestK = 0f;
                            bool fit = false;
                            for (int attempt = took.Count > 0 ? 0 : 1; attempt < 2 && !fit; attempt++)
                            {
                                if (attempt == 0)
                                {
                                    foreach (int st in took) { has[st] = true; c[st] = -partOffA[st]; if (partHardA[st]) { hostSt[st] = partHostA[st]; offSt[st] = partOffA[st]; } }
                                    Recount();
                                }
                                else if (took.Count > 0)
                                {
                                    foreach (int st in took) { has[st] = false; c[st] = 0f; hostSt[st] = -1; offSt[st] = 0f; }
                                    Recount();
                                }
                                Build();
                                dn = end == 0 ? sA0 : e.length - sA1;
                                cA = c[end == 0 ? iA0 : iA1];
                                room = dn + (thruE[end] >= 0 ? tailMax[end] : 0f);
                                floorE = Mathf.Max(VsSeatEaseMinM, VsSeatEasePerM * Mathf.Abs(cA));
                                if (room >= 1f && (thruE[end] >= 0 || !endHad[end]))
                                    foreach (float tryL in VsEndEaseTryM)
                                    {
                                        float Lt = Mathf.Min(room, Mathf.Max(tryL, floorE));
                                        gapL[end] = Lt; taperL[end] = 0f; tailUsed[end] = Mathf.Max(0f, Lt - dn);
                                        float wT = EndBreak(end);
                                        if (wT <= VsGateEps) { fit = true; break; }
                                        if (attempt == 1 && wT < bestW) { bestW = wT; bestL = Lt; bestK = lastK; }
                                        if (Lt >= room - 1e-3f) break;
                                    }
                                if (fit && attempt == 0)
                                {
                                    partedTaken += took.Count; moved += took.Count;
                                    foreach (int st in took) vsPartedTaken.Add(((long)ei << 20) | (uint)st);
                                    foreach (int st in took) worst = Mathf.Max(worst, Mathf.Abs(partOffA[st]));
                                }
                            }
                            if (fit)
                            {
                                if (tailUsed[end] > 0.05f) thruEnds++;
                                VsPlanLog.Add((pass, ei, tailUsed[end] > 0.05f ? "end eased through a two-arm node" : "end eased again, fits", end == 0 ? 0f : e.length, gapL[end], kLeg));
                                continue;
                            }
                            // (c) no ease fits. Where the NODE is what stops it (a junction's node keeps its height, or the edge
                            // before a two-arm node has no room), or the bend would be a hump (over VsHumpK limits), the correction is
                            // weighted in so that the stretch reads as PC125 does: the stations beside it keep part of PC125's step.
                            // Anything else (a run let go in open road, a bend under VsHumpK limits) keeps its whole correction on the
                            // best ease there is: a step the owner reported is not reopened for a bend the gate may not even read.
                            bool nodeBound = VsNodeWeightOn && room <= VsTaperGapM;
                            float kBest = Mathf.Min(bestW < float.MaxValue ? bestK : float.MaxValue, kLeg);
                            if (nodeBound || kBest > VsHumpK * lim)
                            {
                                gapL[end] = 0f; p0[end] = Mathf.Min(room, VsTaperGapM); tailUsed[end] = Mathf.Max(0f, p0[end] - dn);
                                float runFree = end == 0 ? FirstElevAfter(sA0) - sA0 : sA1 - LastElevBefore(sA1);   // the run's length before a deck
                                foreach (float Lw in VsSeatTaperTryM)
                                {
                                    if (Lw <= p0[end] + 1f) continue;
                                    if (Lw - p0[end] > runFree - 5f) break;   // the weight would reach a deck
                                    taperL[end] = Lw;
                                    if (EndBreak(end) <= VsGateEps) { fit = true; break; }
                                }
                                if (fit) { taperedEnds++; VsPlanLog.Add((pass, ei, nodeBound ? "end weighted: the node stops the ease" : "end weighted: a hump", end == 0 ? 0f : e.length, taperL[end], kBest)); continue; }
                                taperL[end] = 0f; p0[end] = 0f; tailUsed[end] = 0f;
                            }
                            overEnds++;
                            if (bestW < wLeg - 1e-5f)
                            {
                                gapL[end] = bestL; taperL[end] = 0f; tailUsed[end] = Mathf.Max(0f, bestL - dn); if (tailUsed[end] > 0.05f) thruEnds++; betterEnds++;
                                VsPlanLog.Add((pass, ei, "end on a better ease, still over PC125 (kept whole)", end == 0 ? 0f : e.length, bestL, bestK));
                            }
                            else
                            {
                                // nothing this end can do reads better than round 2's: as round 2 drew it
                                endMode[end] = 0; gapL[end] = 0f; tailUsed[end] = 0f; thruE[end] = -1;
                                VsPlanLog.Add((pass, ei, "end as round 2: nothing reads better", end == 0 ? 0f : e.length, 0f, kLeg));
                                if (endHad[end]) c[iE] = 0f; else if (end == 0) gap0 = false; else gap1 = false;
                                Build();
                            }
                        }
                        // THE SPANS BETWEEN TWO RUNS (round 3). A link that follows one road, runs free for a few metres and follows
                        // another (e16110: 16 m between a road it stood 0.42 m over and the next) had the whole of both corrections
                        // eased inside those metres: 2 % of grade, 4 %, 0.3 % - the gate's second worst new break, 3.7 %. A span that
                        // reads worse than PC125 by the gate's measure is drawn again: each control eased to nothing on its own, C1,
                        // over the shortest length that fits. Where none fits in the span: if the bend would be a hump (over
                        // VsHumpK limits) both runs are WEIGHTED off toward the span's middle over the shortest length of
                        // VsSeatTaperTryM that fits (their nearest stations keep part of PC125's step: SeatWhy bit 128); a lesser bend
                        // keeps its corrections whole on the best ease there is (the owner's own slip is such a span: 20 m between
                        // the boulevard it now lies level with and North Tryon Street).
                        for (int q = qLo; q <= qHi; q++)
                        {
                            if (RunSpan(q) || GapSpan(q)) continue;
                            float dS = e.stS[ci[q + 1]] - e.stS[ci[q]];
                            float cMax = Mathf.Max(Mathf.Abs(c[ci[q]]), Mathf.Abs(c[ci[q + 1]]));
                            if (dS < 1f || (cMax < 0.004f && Mathf.Abs(mRaw[q]) < 1e-4f && Mathf.Abs(mRaw[q + 1]) < 1e-4f)) continue;
                            if (FirstElevAfter(e.stS[ci[q]]) <= e.stS[ci[q + 1]]) continue;   // a deck inside the span: as round 2 (its ease stops at the deck)
                            float wLegS = SpanBreak(q);
                            if (wLegS <= VsGateEps) continue;
                            if (!hostRefDone) { HostRef(); hostRefDone = true; wLegS = SpanBreak(q); if (wLegS <= VsGateEps) continue; }
                            float kLegS = lastK;
                            spanMode[q] = 2;
                            float floorS = Mathf.Max(VsSeatEaseMinM, VsSeatEasePerM * cMax), bestWS = float.MaxValue, bestLS = 0f, bestKS = 0f;
                            bool fitS = false;
                            foreach (float tryL in VsEndEaseTryM)
                            {
                                float Ls = Mathf.Min(dS, Mathf.Max(tryL, floorS));
                                spanL[q] = Ls; RegridSpan(q);
                                float wT = SpanBreak(q);
                                if (wT <= VsGateEps) { fitS = true; break; }
                                if (wT < bestWS) { bestWS = wT; bestLS = Ls; bestKS = lastK; }
                                if (Ls >= dS - 1e-3f) break;
                            }
                            if (fitS) { planSpans++; VsPlanLog.Add((pass, ei, "span eased again, fits", e.stS[ci[q]], spanL[q], kLegS)); continue; }
                            if (Mathf.Min(bestKS, kLegS) > VsHumpK * lim)
                            {
                                spanL[q] = dS; RegridSpan(q); taperSpans.Add(q);
                                float pS = Mathf.Min(0.5f * dS, VsTaperGapM);
                                float freeS = Mathf.Min(e.stS[ci[q]] - LastElevBefore(e.stS[ci[q]]), FirstElevAfter(e.stS[ci[q + 1]]) - e.stS[ci[q + 1]]);
                                foreach (float Lw in VsSeatTaperTryM)
                                {
                                    if (Lw <= pS + 1f) continue;
                                    if (Lw - pS > freeS - 5f) break;   // the weight would reach a deck
                                    spanTaper[q] = Lw;
                                    if (SpanBreak(q) <= VsGateEps) { fitS = true; break; }
                                }
                                if (fitS) { planSpans++; taperedSpans++; VsPlanLog.Add((pass, ei, "span weighted: a hump", e.stS[ci[q]], spanTaper[q], Mathf.Min(bestKS, kLegS))); continue; }
                                taperSpans.Remove(q); spanTaper[q] = 0f;
                            }
                            overEnds++;
                            if (bestWS < wLegS - 1e-5f) { spanL[q] = bestLS; RegridSpan(q); planSpans++; betterEnds++; VsPlanLog.Add((pass, ei, "span on a better ease, still over PC125 (kept whole)", e.stS[ci[q]], bestLS, bestKS)); }
                            else { spanL[q] = 0f; spanMode[q] = 0; RegridSpan(q); VsPlanLog.Add((pass, ei, "span as round 2: nothing reads better", e.stS[ci[q]], 0f, kLegS)); }
                        }
                    }
                    VsSeatEaseOver += overIn + overEnds; VsSeatTapered += taperedEnds + taperedSpans; VsSeatThru += thruEnds; VsSeatSpans += planSpans; VsSeatPartedTaken += partedTaken; VsSeatBetter += betterEnds;
                    var ks = new List<float>((e.vS != null ? e.vS.Length : n) + 64);
                    ks.AddRange(e.vS ?? e.stS);
                    for (int q = 0; q + 1 < K; q++)
                    {
                        if (GapSpan(q)) continue;
                        float sa = e.stS[ci[q]], sb = e.stS[ci[q + 1]], d = sb - sa;
                        if (spanMode[q] != 2 && !SeatSpan(q) && Mathf.Abs(c[ci[q]] - c[ci[q + 1]]) < 1e-5f && Mathf.Abs(mt[q]) < 1e-5f && Mathf.Abs(mt[q + 1]) < 1e-5f) continue;
                        // a knot a metre where the correction changes: the whole of a run span, the ease of any other
                        float k0 = sa, k1 = sb;
                        if (spanMode[q] != 2 && !RunSpan(q) && easeL[q] < d - 1e-3f) { if (Mathf.Abs(c[ci[q]]) >= Mathf.Abs(c[ci[q + 1]])) k1 = sa + easeL[q]; else k0 = sb - easeL[q]; }
                        int pieces = Mathf.Clamp(Mathf.CeilToInt(k1 - k0), 2, 400);
                        for (int k = 0; k <= pieces; k++) ks.Add(k0 + (k1 - k0) * k / pieces);
                    }
                    // (round 3) a knot a metre through the stretch a span's weight works on
                    foreach (int q in taperSpans)
                    {
                        float sa = e.stS[ci[q]], sb = e.stS[ci[q + 1]], pA = Mathf.Min(0.5f * (sb - sa), VsTaperGapM);
                        for (int side = 0; side < 2; side++)
                        {
                            float k0 = side == 0 ? Mathf.Max(0f, sa + pA - spanTaper[q]) : sb - pA, k1 = side == 0 ? sa + pA : Mathf.Min(e.length, sb - pA + spanTaper[q]);
                            int pc = Mathf.Clamp(Mathf.CeilToInt(k1 - k0), 2, 600);
                            for (int k = 0; k <= pc; k++) ks.Add(k0 + (k1 - k0) * k / pc);
                        }
                    }
                    // (round 3) a knot a metre along an end's ease and through the stretch a weight works on
                    for (int end = 0; end < 2; end++)
                    {
                        if (endMode[end] != 2) continue;
                        float dnK = end == 0 ? sA0 : e.length - sA1;
                        if (taperL[end] > 0f)
                        {
                            float d1 = Mathf.Max(0f, dnK - p0[end]), d2 = Mathf.Min(e.length, dnK + Mathf.Max(0f, taperL[end] - p0[end]));
                            int pc = Mathf.Clamp(Mathf.CeilToInt(d2 - d1), 1, 800);
                            for (int k = 0; k <= pc; k++) { float dk = d1 + (d2 - d1) * k / pc; ks.Add(end == 0 ? dk : e.length - dk); }
                        }
                        else if (dnK > 0.05f)
                        {
                            float inL = Mathf.Min(dnK, gapL[end]);
                            int pc = Mathf.Clamp(Mathf.CeilToInt(inL), 1, 400);
                            for (int k = 0; k <= pc; k++) { float dk = inL * k / pc; ks.Add(end == 0 ? sA0 - dk : sA1 + dk); }
                        }
                    }
                    ks.Sort();
                    var s2 = new List<float>(ks.Count);
                    foreach (float s in ks)
                    {
                        float cl = Mathf.Clamp(s, 0f, e.length);
                        if (s2.Count == 0 || cl - s2[s2.Count - 1] > 0.02f) s2.Add(cl);
                        else if (cl >= e.length - 1e-4f) s2[s2.Count - 1] = cl;
                    }
                    if (s2.Count < 2) continue;
                    s2[0] = 0f; s2[s2.Count - 1] = e.length;
                    var ys = new float[s2.Count];
                    for (int i = 0; i < s2.Count; i++) ys[i] = e.YAt(s2[i]) + AddIn(s2[i]);
                    // (round 3) what the weights leave of each following station (the census: still stepped, as PC125)
                    foreach (var (st, h, hsAt, hard, past) in fol[ei])
                    {
                        if (!has[st]) continue;
                        long lk = ((long)ei << 20) | (uint)st;
                        float wSt = WAt(0, e.stS[st]) * WAt(1, e.stS[st]) * WSpan(e.stS[st]);
                        if (wSt < 0.98f) vsLeft[lk] = wSt; else vsLeft.Remove(lk);
                    }
                    var nodeAdd = new float[2];
                    for (int end = 0; end < 2; end++) nodeAdd[end] = endMode[end] == 2 && thruE[end] >= 0 && tailUsed[end] > 0.05f ? AddIn(end == 0 ? 0f : e.length) : 0f;
                    SaveOrig(e);
                    e.vS = s2.ToArray(); e.vY = ys;
                    // (round 3) a node an ease runs through moves with it, and the edge before it takes the ease's tail
                    for (int end = 0; end < 2; end++)
                    {
                        if (Mathf.Abs(nodeAdd[end]) < 1e-4f) continue;
                        int nodeT = end == 0 ? e.a : e.b; var o = map.edges[thruE[end]]; int oe = thruEnd[end];
                        SaveOrig(o);
                        var ko = new List<float>((o.vS != null ? o.vS.Length : o.stS.Length) + 130);
                        ko.AddRange(o.vS ?? o.stS);
                        int pcT = Mathf.Clamp(Mathf.CeilToInt(tailUsed[end]), 2, 400);
                        for (int k = 0; k <= pcT; k++) { float dk = tailUsed[end] * k / pcT; ko.Add(oe == 0 ? dk : o.length - dk); }
                        ko.Sort();
                        var so2 = new List<float>(ko.Count);
                        foreach (float sk in ko)
                        {
                            float cl = Mathf.Clamp(sk, 0f, o.length);
                            if (so2.Count == 0 || cl - so2[so2.Count - 1] > 0.02f) so2.Add(cl);
                            else if (cl >= o.length - 1e-4f) so2[so2.Count - 1] = cl;
                        }
                        if (so2.Count < 2) continue;
                        so2[0] = 0f; so2[so2.Count - 1] = o.length;
                        var yo = new float[so2.Count];
                        for (int i = 0; i < so2.Count; i++) { float dk = oe == 0 ? so2[i] : o.length - so2[i]; yo[i] = o.YAt(so2[i]) + AddOut(end, dk); }
                        o.vS = so2.ToArray(); o.vY = yo;
                        map.nodeY[nodeT] += nodeAdd[end];
                        if (!VsSeatClosedList.Contains(o.index)) VsSeatClosedList.Add(o.index);
                    }
                    VsSeatClosedEdges++; VsSeatClosedStations += moved; VsSeatClosedMax = Mathf.Max(VsSeatClosedMax, worst);
                    if (!VsSeatClosedList.Contains(ei)) VsSeatClosedList.Add(ei);
                }
            }
        }
        /// <summary>(STEPS-1215) What the last pass put back: branch edges, their stations, the largest offset (m), the
        /// stations left because a deck or a structure holds them, and those over <see cref="VsSeatCloseMaxM"/> off.</summary>
        public static int VsSeatClosedEdges, VsSeatClosedStations, VsSeatHeld, VsSeatRefused;
        /// <summary>(STEPS-1215 round 2) Eases for which no tried length kept the line gate's grade-break measure within
        /// PC125's own or half the limit (their span was too short): the closest was taken.</summary>
        public static int VsSeatEaseOver;
        /// <summary>(round 2) The edges the last pass corrected (the tiles a gate has to read again: tools\\city-steps.ps1 -Mode seats).</summary>
        public static readonly List<int> VsSeatClosedList = new List<int>(2048);
        static readonly HashSet<int> vsRefusedEdges = new HashSet<int>();
        /// <summary>(round 3) The ends by the gate's measure (see CloseSeats). PSX_CITY_STEPFIX_ENDS=0: every end as round 2 drew it.</summary>
        public static readonly bool VsEndFitOn = System.Environment.GetEnvironmentVariable("PSX_CITY_STEPFIX_ENDS") != "0";
        /// <summary>(round 3) An ease's tail past a two-arm node (m, at most); the share of the gate's limit a plan may read where
        /// PC125 reads less; how far along the chain PC125's own break excuses one (m: the gate's places are 25 m); the reach of
        /// the chain read past each end (m); the turn a painted line is followed through at a junction (cosine).</summary>
        const float VsThruMaxM = 120f, VsGateEps = 1e-5f, VsChainTurnCos = 0.82f;
        /// <summary>(round 3) The share of the gate's limit a plan may read where PC125 reads less (PSX_CITY_STEPFIX_SHARE, 0.75).</summary>
        public static readonly float VsGateShare = VsEnvF("PSX_CITY_STEPFIX_SHARE", 0.75f);
        /// <summary>(round 3) Weight EVERY end a node stops the ease of (item 1c to the letter), not only a hump: OFF. Measured
        /// on 12-15: 840 ends weighted, the seat census 148 stations at 66 branch ends -> 488 at 331, and 15 of the 339 ends of
        /// the first pass lie within 40 m of one of the line gate's 99 new places (the bend at a junction's node lies under
        /// the junction's fan, which the ribbon is trimmed back from). PSX_CITY_STEPFIX_NODEW=1: on.</summary>
        public static readonly bool VsNodeWeightOn = System.Environment.GetEnvironmentVariable("PSX_CITY_STEPFIX_NODEW") == "1";
        static float VsEnvF(string name, float dflt)
        {
            string v = System.Environment.GetEnvironmentVariable(name);
            return !string.IsNullOrEmpty(v) && float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float r) ? r : dflt;
        }
        const int VsChainReachM = 180, VsGateNearM = 12;
        /// <summary>(round 3) How far along a host a following station takes the host's own reading from (m).</summary>
        const float VsHostNearM = 26f;
        /// <summary>(round 3) An end's ease may carry its control's grade on by this share of the correction there (and VsSeatOvershootM at least).</summary>
        const float VsEndOvershootShare = 0.6f, VsEndOvershootM = 0.15f;
        /// <summary>(round 3) A weighted run is let go of its road no further than this past its last control (m).</summary>
        const float VsTaperGapM = 60f;
        /// <summary>(round 3) A bend no ease avoids is traded for part of PC125's step only at a node that stops the ease, or when it
        /// would read over this many times the gate's limit of the edge's own speed (a hump; PSX_CITY_STEPFIX_HUMP, 3.3): a lesser bend in open road keeps its whole correction.
        /// Read offline on the gate's formula: a C1 ease of 0.31 m over 20.3 m is 2.29 %, of 0.42 m over 15.7 m 4.56 %; the limit at 35 mph is 0.9 %.</summary>
        public static readonly float VsHumpK = VsEnvF("PSX_CITY_STEPFIX_HUMP", 6f);   // (the owner's slip lets go of the boulevard over 20 m: reads 2.3 %, kept; link e16110 over 16 m: 4.6 %, weighted; the limit at 35 mph is 0.9 %)
        static readonly float[] VsSeatTaperTryM = { 30f, 45f, 60f, 90f, 130f, 180f, 250f, 350f, 500f };
        static readonly float[] VsEndEaseTryM = { 40f, 50f, 60f, 70f, 80f, 90f, 110f, 130f, 160f, 200f, 250f };
        /// <summary>(round 3) Ends eased through a two-arm node; ends whose correction was weighted in from the node (no ease fits).</summary>
        public static int VsSeatThru, VsSeatTapered, VsSeatSpans, VsSeatPartedTaken, VsSeatBetter;
        /// <summary>(round 3) What the ends' and spans' reading decided, for the census tool (pass, edge, what, the arc it is at, two
        /// numbers: a length in m and the measure as a fraction). Only what is not "as round 2, fits".</summary>
        public static readonly List<(int pass, int edge, string what, float s, float a, float b)> VsPlanLog = new List<(int, int, string, float, float, float)>(1024);
        /// <summary>(round 3) The following stations a weight left part of PC125's step on (edge &lt;&lt; 20 | station -> the weight).</summary>
        static readonly Dictionary<long, float> vsLeft = new Dictionary<long, float>();
        /// <summary>(round 3) The stations past a seat's end the FIRST pass read as parted; those of them an end's ease that fits took.</summary>
        static readonly HashSet<long> vsPartedFirst = new HashSet<long>(), vsPartedTaken = new HashSet<long>();
        /// <summary>(round 3) How far past edge <paramref name="e"/>'s end (0 = a, 1 = b) the drawn ribbon runs on before a junction's
        /// fan takes over (a node of three arms or more, a trimmed end) or the road ends: negative = this end is itself trimmed
        /// back by that much. The line gate reads a grade break only 20 m or more inside a continuous pavement edge; a bend
        /// under a fan is the fan's.</summary>
        static float FanDist(CityMap map, CityMap.Edge e, int end)
        {
            var cur = e; int ce = end; float acc = 0f;
            for (int hop = 0; hop < 8 && acc <= VsChainReachM; hop++)
            {
                int nd = ce == 0 ? cur.a : cur.b;
                float tr = solveTrims != null ? (ce == 0 ? solveTrims.atA[cur.index] : solveTrims.atB[cur.index]) : 0f;
                if (map.nodeEdges[nd].Count != 2 || tr > 0.5f) return acc - tr;
                int nx = ChainNext(map, cur, ce, out int ne);
                if (nx < 0) return acc;
                var o = map.edges[nx];
                if (solveTrims != null && (ne == 0 ? solveTrims.atA[nx] : solveTrims.atB[nx]) > 0.5f) return acc;
                acc += o.length; cur = o; ce = 1 - ne;
            }
            return float.MaxValue;
        }
        /// <summary>(round 3) PC125's drawn profile of every edge CloseSeats has changed (its knots, before the first change).</summary>
        static readonly Dictionary<int, (float[] s, float[] y)> vsOrigProfile = new Dictionary<int, (float[] s, float[] y)>();
        /// <summary>(round 3) Where the drawn profile reads over the gate's limit and PC125's did not within 24 m, by the solve's own
        /// reading of the gate's measure along each changed edge's chain (edge, arc, the measure now, PC125's worst near it, the
        /// limit: fractions). A FORECAST of the line gate's new grade-break rows for the census tool (tools\city-steps.ps1 -Mode
        /// seats), worked out on demand: not the gate, and no cost to a city load.</summary>
        public static readonly List<(int edge, float s, float kNew, float kOrg, float lim)> VsNewBreaks = new List<(int, float, float, float, float)>();
        public static int VsChangedEdges => vsOrigProfile.Count;
        static float ChainYOf(CityMap map, CityMap.Edge x, float s, bool orig)
        {
            var cur = x;
            for (int hop = 0; hop < 6; hop++)
            {
                if (s >= 0f && s <= cur.length) break;
                int endX = s < 0f ? 0 : 1; float over = s < 0f ? -s : s - cur.length;
                int nx = ChainNext(map, cur, endX, out int ne);
                if (nx < 0)
                {
                    float sE = endX == 0 ? 0f : cur.length, sI = endX == 0 ? Mathf.Min(cur.length, 4f) : Mathf.Max(0f, cur.length - 4f);
                    float yE = orig ? OrigY(cur, sE) : cur.YAt(sE), yI = orig ? OrigY(cur, sI) : cur.YAt(sI);
                    return yE + (yE - yI) / Mathf.Max(0.5f, Mathf.Abs(sE - sI)) * over;
                }
                cur = map.edges[nx]; s = ne == 0 ? over : cur.length - over;
            }
            s = Mathf.Clamp(s, 0f, cur.length);
            return orig ? OrigY(cur, s) : cur.YAt(s);
        }
        static float GateK(CityMap map, CityMap.Edge x, float s, bool orig)
        {
            float y0 = ChainYOf(map, x, s, orig), yp1 = ChainYOf(map, x, s + 10f, orig), ym1 = ChainYOf(map, x, s - 10f, orig), yp2 = ChainYOf(map, x, s + 20f, orig), ym2 = ChainYOf(map, x, s - 20f, orig);
            return Mathf.Abs(2f * ((yp1 - y0) / 10f - (y0 - ym1) / 10f) - ((yp2 - y0) / 20f - (y0 - ym2) / 20f));
        }
        public static void NewBreakCensus(CityMap map)
        {
            VsNewBreaks.Clear();
            foreach (var kv in vsOrigProfile)
            {
                var e = map.edges[kv.Key];
                float mph = e.speedKmh > 0 ? e.speedKmh / 1.609344f : e.link ? 35f : VsGateMph[Mathf.Clamp(e.cls, 0, 5)];
                float lim = Mathf.Clamp(mph <= 40f ? 1.2f - 0.02f * (mph - 20f) : mph <= 50f ? 0.8f - 0.02f * (mph - 40f) : 0.6f - 0.02f * (mph - 50f), 0.2f, 1.2f) * 0.01f;
                int nl = Mathf.FloorToInt(e.length); float lastS = -100f;
                float f0 = FanDist(map, e, 0), f1 = FanDist(map, e, 1);
                int t0 = f0 >= float.MaxValue ? 0 : Mathf.Max(0, Mathf.CeilToInt(-f0) + 20), t1 = f1 >= float.MaxValue ? nl : Mathf.Min(nl, Mathf.FloorToInt(e.length + f1) - 20);
                for (int t = t0; t <= t1; t++)
                {
                    float kN = GateK(map, e, t, false);
                    if (kN <= lim) continue;
                    float kO = 0f;
                    for (int d = -24; d <= 24 && kO <= lim; d += 2) kO = Mathf.Max(kO, GateK(map, e, t + d, true));
                    if (kO > lim) continue;   // PC125 has its own break there
                    bool peak = true;
                    for (int d = -6; d <= 6 && peak; d++) if (d != 0 && GateK(map, e, t + d, false) > kN) peak = false;
                    if (!peak || t - lastS < 12f) continue;
                    lastS = t; VsNewBreaks.Add((e.index, t, kN, kO, lim));
                }
            }
        }
        static void SaveOrig(CityMap.Edge e)
        {
            if (vsOrigProfile.ContainsKey(e.index)) return;
            var s = e.vS ?? e.stS; var y = e.vY ?? e.stY;
            vsOrigProfile[e.index] = ((float[])s.Clone(), (float[])y.Clone());
        }
        static float OrigY(CityMap.Edge e, float at)
        {
            if (!vsOrigProfile.TryGetValue(e.index, out var p)) return e.YAt(at);
            at = Mathf.Clamp(at, 0f, e.length);
            var S = p.s; var Y = p.y; int lo = 0, hi = S.Length - 2;
            if (hi < 0) return Y.Length > 0 ? Y[0] : 0f;
            while (lo < hi) { int mid = (lo + hi + 1) >> 1; if (S[mid] <= at) lo = mid; else hi = mid - 1; }
            float seg = S[lo + 1] - S[lo]; float tt = seg > 1e-6f ? (at - S[lo]) / seg : 0f;
            return Mathf.LerpUnclamped(Y[lo], Y[lo + 1], Mathf.Clamp01(tt));
        }
        /// <summary>(round 3) The road a painted line runs on past edge <paramref name="e"/>'s end (0 = a, 1 = b): the other edge of a
        /// two-arm node; at a junction the arm that goes most nearly straight on, within VsChainTurnCos; -1 = none.
        /// <paramref name="nextEnd"/> = that edge's end at the node.</summary>
        static int ChainNext(CityMap map, CityMap.Edge e, int end, out int nextEnd)
        {
            nextEnd = 0;
            int node = end == 0 ? e.a : e.b;
            var arms = map.nodeEdges[node];
            Vector2 P = e.PointAt(end == 0 ? 0f : e.length);
            Vector2 dIn = P - e.PointAt(end == 0 ? Mathf.Min(e.length, 6f) : Mathf.Max(0f, e.length - 6f));
            if (dIn.sqrMagnitude < 1e-6f) return -1;
            dIn.Normalize();
            int best = -1; float bestDot = arms.Count == 2 ? -2f : VsChainTurnCos;
            for (int k = 0; k < arms.Count; k++)
            {
                int oi = arms[k]; if (oi == e.index) continue;
                var o = map.edges[oi]; if (o.a == o.b || o.stS == null || o.stS.Length < 2) continue;
                int oe = o.a == node ? 0 : 1;
                Vector2 d = o.PointAt(oe == 0 ? Mathf.Min(o.length, 6f) : Mathf.Max(0f, o.length - 6f)) - P;
                if (d.sqrMagnitude < 1e-6f) continue;
                float dot = Vector2.Dot(dIn, d.normalized);
                if (dot > bestDot) { bestDot = dot; best = oi; nextEnd = oe; }
            }
            return best;
        }
        static readonly HashSet<long> vsMutualDropped = new HashSet<long>();
        /// <summary>(round 2) Roads that follow a road which follows them back, and were left to be the one followed.</summary>
        public static int VsSeatMutual;
        static readonly bool VsSeatOneFollows = false;
        /// <summary>(round 2) Why a station is still off its host, as bits on <see cref="VsSeatOff"/>'s last field (beside 1 = past the
        /// seat's end, 2 = the solve's seat): 4 its edge was left whole (a seat station over 0.6 m off: two levels), 8 on
        /// structure (its own station or the host there), 16 held by a deck / structure bound on the side it would move to, 32 an
        /// end station at a junction (the node keeps its height), 64 the greater of two roads that follow each other (the lesser moves),
        /// 128 (round 3) weighted in from a node no ease fits before: part of PC125's step is left.</summary>
        static int SeatWhy(CityMap map, CityMap.Edge e, int st, int host, float hostS, float off)
        {
            int w = 0;
            if (vsRefusedEdges.Contains(e.index)) w |= 4;
            if ((e.stElev != null && st < e.stElev.Length && e.stElev[st]) || e.bridge || map.edges[host].bridge || map.edges[host].ElevatedAt(hostS)) w |= 8;
            byte hc = vsHiC[e.index][st], lc = vsLoC[e.index][st];
            if (off < 0f ? (hc == VsCauseDeck || hc == VsCauseStructure) : (lc == VsCauseDeck || lc == VsCauseStructure)) w |= 16;
            if (st == 0 || st == e.stS.Length - 1) w |= 32;
            if (vsMutualDropped.Contains(((long)e.index << 20) | (uint)st)) w |= 64;
            if (vsLeft.ContainsKey(((long)e.index << 20) | (uint)st)) w |= 128;
            if (vsPartedFirst.Contains(((long)e.index << 20) | (uint)st) && !vsPartedTaken.Contains(((long)e.index << 20) | (uint)st)) w |= 256;
            return w;
        }
        /// <summary>(round 2) An ease is at least this long (m) and this many metres a metre of change, where its span allows;
        /// the lengths tried, shortest first; the line gate's speed by road class (CityAudit.LineGate ClassMph).</summary>
        const float VsSeatEaseMinM = 40f, VsSeatEasePerM = 150f, VsSeatOvershootM = 0.03f;
        /// <summary>(round 2) Give a junction end's own offset back along the run instead of inside the first span: OFF (it left the
        /// seat stations beside such a node counted off their host: 158 -> 176 stations in the census).</summary>
        const bool VsSeatNodeSpread = false;
        static readonly float[] VsSeatEaseTryM = { 40f, 60f, 90f, 130f, 180f, 250f };
        static readonly float[] VsGateMph = { 25f, 35f, 40f, 45f, 55f, 65f };
        public static float VsSeatClosedMax;
        /// <summary>(STEPS-1215) A following station further off its host's drawn change than this is not one surface with it: left.</summary>
        const float VsSeatCloseMaxM = 0.6f;
        /// <summary>(STEPS-1215) A branch is put back when a station of it stands further than this off its host's drawn change.</summary>
        const float VsSeatRedrawTolM = 0.03f;
        /// <summary>(STEPS-1215) Past a seat's end the branch still follows its host's drawn change while less than this of
        /// verge lies between the two pavements (the paved gore): the change is eased off where they have parted.</summary>
        const float VsFollowGapM = 1.0f, VsFollowReachM = 45f, VsFollowMaxM = 0.45f;
        /// <summary>(STEPS-1215) The stations past a seat's end that still lie against the host's pavement (edge, station, host, host arc).</summary>
        static readonly List<(int edge, int st, int host, float hostS, bool hard)> vsFollow = new List<(int, int, int, float, bool)>(1024);
        static readonly HashSet<long> vsFollowSet = new HashSet<long>();
        /// <summary>(STEPS-1215) The census of the last pass: following stations, those more than 3 cm off their host's drawn
        /// change (edge, station, host, host arc, the offset in m, 1 = a station past the seat's end against the pavement),
        /// the chains drawn again, the stations past a seat's end found against the pavement.</summary>
        public static readonly List<(int edge, int st, int host, float hostS, float off, int follower)> VsSeatOff = new List<(int, int, int, float, float, int)>();
        public static int VsSeatStations, VsSeatRedrawn, VsFollowers, VsSeatHard, VsFollowParted;

        /// <summary>How far a station may be shifted the other way to make a
        /// curve room: down for a dug sag (on open ground, as deep as the
        /// shift allows), up for a lifted crest.</summary>
        static float ShiftRoom(CPt p, bool sag)
        {
            if (sag) return p.loCause == VsCauseLower ? VsShiftMaxM : Mathf.Max(0f, -p.lo);
            return Mathf.Max(0f, p.hi);
        }
        /// <summary>The shift's shape: 1 on the plateau (the curve's half
        /// length), easing to 0 over the taper.</summary>
        static float ShiftT(float d, float half, float tau) => d <= half ? 1f : d >= half + tau ? 1e-6f : 1f - (d - half) / tau;

        static byte[] causeScratch = new byte[0];

        /// <summary>The stale-end ease (see the redraw rounds). PSX_CITY_VS_ENDEASE=0: off.</summary>
        public static bool VsEndEaseOn = System.Environment.GetEnvironmentVariable("PSX_CITY_VS_ENDEASE") != "0";
        const float VsEndEaseMinM = 12f;

        /// <summary>Add <paramref name="delta"/> at edge end <paramref name="end"/>
        /// (0 = a, 1 = b), easing to nothing over <paramref name="L"/> metres on a
        /// smoothstep (C1), into the edge's drawn profile (its stations, if it had
        /// none), with a knot every metre of the ease.</summary>
        static void EaseEndOntoNode(CityMap.Edge e, int end, float delta, float L)
        {
            if (L <= 0.05f) return;
            var ks = new List<float>((e.vS != null ? e.vS.Length : e.stS.Length) + 24);
            ks.AddRange(e.vS ?? e.stS);
            int pieces = Mathf.Clamp(Mathf.CeilToInt(L), 4, 60);
            for (int k = 0; k <= pieces; k++) { float d = L * k / pieces; ks.Add(end == 0 ? d : e.length - d); }
            ks.Sort();
            var s2 = new List<float>(ks.Count);
            foreach (float s in ks)
            {
                float c = Mathf.Clamp(s, 0f, e.length);
                if (s2.Count == 0 || c - s2[s2.Count - 1] > 0.02f) s2.Add(c);
                else if (c >= e.length - 1e-4f) s2[s2.Count - 1] = c;
            }
            if (s2.Count < 2) return;
            s2[0] = 0f; s2[s2.Count - 1] = e.length;
            var ys = new float[s2.Count];
            for (int i = 0; i < s2.Count; i++)
            {
                float s = s2[i], d = end == 0 ? s : e.length - s;
                float y = e.YAt(s);
                if (d < L) { float x = d / L; y += delta * (1f - x * x * (3f - 2f * x)); }
                ys[i] = y;
            }
            e.vS = s2.ToArray(); e.vY = ys;
        }

        static Link LinkOf(List<Link> ch, int edge)
        {
            foreach (var l in ch) if (l.edge == edge) return l;
            return ch[0];
        }

        static float StationS(CityMap map, CPt p) => map.edges[p.edge].stS[p.st];

        static int LowerBound(List<float> a, float v)
        {
            int lo = 0, hi = a.Count;
            while (lo < hi) { int mid = (lo + hi) >> 1; if (a[mid] < v) lo = mid + 1; else hi = mid; }
            return lo;
        }

        /// <summary>How long a change of t (and grade m) is eased off over: at
        /// least <see cref="VsFadeMinM"/>, long enough that the ease's own
        /// curvature stays inside radius r.</summary>
        static float FadeLen(float t, float m, float r) =>
            Mathf.Clamp(Mathf.Max(VsFadeMinM, Mathf.Sqrt(6f * Mathf.Abs(t) * r), 4f * Mathf.Abs(m) * r), VsFadeMinM, VsFadeMaxM);

        /// <summary>The eases at u: a cubic Hermite through the anchors'
        /// values and grades where they are close, each eased to nothing
        /// (value and grade) over its own length where they are not. C1.</summary>
        static float EaseAt(List<Anchor> an, float u)
        {
            int n = an.Count;
            if (n == 0) return 0f;
            int lo = 0, hi = n;
            while (lo < hi) { int mid = (lo + hi) >> 1; if (an[mid].u <= u) lo = mid + 1; else hi = mid; }
            int ip = lo - 1, inx = lo;   // last anchor at or before u, first after
            if (ip >= 0 && inx < n)
            {
                var a = an[ip]; var b = an[inx];
                float gap = b.u - a.u;
                if (gap <= a.D + b.D)
                {
                    float x = (u - a.u) / gap, x2 = x * x, x3 = x2 * x;
                    return a.t * (2f * x3 - 3f * x2 + 1f) + a.m * gap * (x3 - 2f * x2 + x) + b.t * (-2f * x3 + 3f * x2) + b.m * gap * (x3 - x2);
                }
                return Fade(a, u - a.u, 1f) + Fade(b, b.u - u, -1f);
            }
            if (ip >= 0) return Fade(an[ip], u - an[ip].u, 1f);
            return Fade(an[inx], an[inx].u - u, -1f);
        }

        static float Fade(Anchor a, float x, float sg)
        {
            if (x >= a.D || x < 0f) return x < 0f ? a.t : 0f;
            float X = x / a.D, X2 = X * X, X3 = X2 * X;
            return a.t * (1f - 3f * X2 + 2f * X3) + sg * a.m * a.D * (X - 2f * X2 + X3);
        }

        /// <summary>The curvature of the vertical curves at u (the windows
        /// sorted by start, as for CurvesAt).</summary>
        static float KappaAt(List<Win> ws, float u)
        {
            int lo = 0, hi = ws.Count;
            while (lo < hi) { int mid = (lo + hi) >> 1; if (ws[mid].u - 0.5f * ws[mid].L <= u) lo = mid + 1; else hi = mid; }
            float k = 0f;
            for (int w = lo - 1; w >= 0; w--)
            {
                var x = ws[w];
                if (x.u - 0.5f * x.L < u - wsMaxL) break;
                if (Mathf.Abs(u - x.u) < 0.5f * x.L) k += x.A / x.L;
            }
            return k;
        }

        /// <summary>The longest window of the chain being drawn (CurvesAt's reach).</summary>
        static float wsMaxL;
        /// <summary>The sum of the vertical curves at u (the windows sorted by
        /// their start: only those starting within the longest window's
        /// length before u can cover it).</summary>
        static float CurvesAt(List<Win> ws, float u)
        {
            int lo = 0, hi = ws.Count;
            while (lo < hi) { int mid = (lo + hi) >> 1; if (ws[mid].u - 0.5f * ws[mid].L <= u) lo = mid + 1; else hi = mid; }
            float sum = 0f;
            for (int w = lo - 1; w >= 0; w--)
            {
                var x = ws[w];
                float h = 0.5f * x.L;
                if (x.u - h < u - wsMaxL) break;
                float d = Mathf.Abs(u - x.u);
                if (d >= h) continue;
                sum += x.A / (2f * x.L) * (h - d) * (h - d);
            }
            return sum;
        }

        static void Accumulate(List<CPt> pts, Win x, float[] pos, float[] neg)
        {
            if (x.L <= 0f) return;
            float h = 0.5f * x.L;
            for (int dir = -1; dir <= 1; dir += 2)
                for (int j = dir < 0 ? x.k : x.k + 1; j >= 0 && j < pts.Count; j += dir)
                {
                    float d = Mathf.Abs(pts[j].u - x.u);
                    if (d >= h) break;
                    float c = x.A / (2f * x.L) * (h - d) * (h - d);
                    if (c > 0f) pos[j] += c; else neg[j] += c;
                }
        }

        /// <summary>Shorten (to f of their length, at most) the windows of
        /// one sign that cover point j. The windows are in order of their
        /// centres (made station by station), none longer than shrinkMaxL.</summary>
        static void ShrinkCovering(List<CPt> pts, List<Win> ws, float[] scale, int j, bool positive, float f, byte cause)
        {
            float u = pts[j].u;
            int lo = 0, hi = ws.Count;
            float from = u - 0.5f * shrinkMaxL;
            while (lo < hi) { int mid = (lo + hi) >> 1; if (ws[mid].u < from) lo = mid + 1; else hi = mid; }
            for (int w = lo; w < ws.Count; w++)
            {
                var x = ws[w];
                if (x.u > u + 0.5f * shrinkMaxL) break;
                float d = Mathf.Abs(u - x.u);
                if ((x.A > 0f) != positive || x.L <= 0f || d >= 0.5f * x.L) continue;
                // shortened by f its share there is at most f of what it was;
                // shortened to end short of the point, it has none: the longer
                // of the two (a curve beside a deck need only stop before it)
                float fw = Mathf.Max(f, 0.999f * 2f * d / x.L);
                if (fw < scale[w]) { scale[w] = fw; causeScratch[w] = cause; }
            }
        }
        static float shrinkMaxL;

        /// <summary>Each node the chain passes through takes the drawn change
        /// there (both arms' ends and the fan's centre agree); a junction
        /// records it and its plan gradient for its minor arms, which ease
        /// from it. A chain's own ends keep their node as it is (or as the
        /// major chain through it left it).</summary>
        static void MarkNodes(CityMap map, List<Link> ch, float[] edgeU0, List<Win> ws, List<Anchor> anchors, System.Func<float, float> dig)
        {
            float D(float u) => (dig != null ? dig(u) : 0f) + EaseAt(anchors, u) + (ws != null ? CurvesAt(ws, u) : 0f);
            for (int li = 1; li < ch.Count; li++)
            {
                var l = ch[li];
                var e = map.edges[l.edge];
                int node = l.fwd ? e.a : e.b;
                float u = edgeU0[li];
                float d = D(u);
                map.nodeY[node] = nodeYSolved[node] + d;
                float d1 = D(u + 0.5f), d0 = D(u - 0.5f);
                var prev = map.edges[ch[li - 1].edge];
                Vector2 dirIn = ch[li - 1].fwd ? prev.TangentAt(prev.length) : -prev.TangentAt(0f);
                Vector2 dirOut = l.fwd ? e.TangentAt(0f) : -e.TangentAt(e.length);
                Vector2 dir = dirIn + dirOut; dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : dirOut;
                vsNodeD[node] = d; vsNodeG[node] = dir * (d1 - d0); vsNodeDone[node] = true;
            }
        }

        /// <summary>Every station's bounds on the drawn change, and which
        /// stations follow a host (see the class comment).</summary>
        static void BuildBounds(CityMap map)
        {
            int E = map.edges.Length;
            vsHi = new float[E][]; vsLo = new float[E][]; vsHiC = new byte[E][]; vsLoC = new byte[E][];
            vsHost = new int[E][]; vsHostS = new float[E][];
            foreach (var e in map.edges)
            {
                int n = e.stS != null ? e.stS.Length : 0;
                var hi = vsHi[e.index] = new float[n]; var lo = vsLo[e.index] = new float[n];
                var hc = vsHiC[e.index] = new byte[n]; var lc = vsLoC[e.index] = new byte[n];
                for (int i = 0; i < n; i++)
                {
                    hi[i] = e.link || e.cls >= 4 ? VsRaiseMaxM : VsRaiseStreetM; hc[i] = VsCauseRaise;
                    bool st = e.stElev != null && e.stElev[i];
                    lo[i] = st ? -VsLowerStructM : -R11CrestLowerMax; lc[i] = st ? VsCauseStructure : VsCauseLower;
                }
            }
            void LowerCap(CityMap.Edge e, float s0, float s1, float cap, byte cause)
            {
                for (int i = 0; i < e.stS.Length; i++)
                    if (e.stS[i] >= s0 && e.stS[i] <= s1 && vsLo[e.index][i] < -cap) { vsLo[e.index][i] = -cap; vsLoC[e.index][i] = cause; }
            }
            if (map.wspans != null)
                foreach (var w in map.wspans) { var e = map.edges[w.edge]; LowerCap(e, w.s0 - StationStep, w.s1 + StationStep, VsLowerStructM, VsCauseStructure); }
            if (map.creekCulverts != null)
                foreach (var x in map.creekCulverts)
                    if (x.edge >= 0 && x.edge < E) { var e = map.edges[x.edge]; LowerCap(e, x.s - x.halfAlong - StationStep, x.s + x.halfAlong + StationStep, VsLowerStructM, VsCauseStructure); }

            // the crossings: the road below rises only into the clearance's
            // spare; the deck over it falls 3 cm at most, and only out of it
            var on = crossingOn;
            for (int ci = 0; ci < map.crossings.Length; ci++)
            {
                if (on != null && ci < on.Length && !on[ci]) continue;
                var c = map.crossings[ci];
                var over = map.edges[c.over]; var under = map.edges[c.under];
                if (over.stS == null || under.stS == null) continue;
                ProjectOn(over, c.at, out float sO);
                ProjectOn(under, c.at, out float sU);
                float cos = Vector2.Dot(over.TangentAt(sO), under.TangentAt(sU));
                float sin = Mathf.Max(0.4f, Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos)));
                float hwO = over.HalfMax, hwU = under.HalfMax;
                float acrossO = (hwU + 1f) / sin, acrossU = (hwO + 1f) / sin;
                float soffit = float.MaxValue, underTop = float.MinValue;
                for (int k = -2; k <= 2; k++)
                {
                    soffit = Mathf.Min(soffit, over.StationYAt(sO + k * 0.5f * acrossO) - DeckThick);
                    underTop = Mathf.Max(underTop, under.StationYAt(sU + k * 0.5f * acrossU));
                }
                float spare = soffit - underTop - VsClearFloorM;
                float overShare = Mathf.Clamp(0.25f * spare, 0f, VsLowerStructM);
                float footU = (hwO + hwU * Mathf.Abs(cos)) / sin + 1f + StationStep;
                for (int i = 0; i < under.stS.Length; i++)
                {
                    if (Mathf.Abs(under.stS[i] - sU) > footU) continue;
                    float avail = Mathf.Max(0f, soffit - under.stY[i] - VsClearFloorM - overShare);
                    if (avail < vsHi[under.index][i]) { vsHi[under.index][i] = avail; vsHiC[under.index][i] = VsCauseDeck; }
                }
                float footO = (hwU + hwO * Mathf.Abs(cos)) / sin + 1f + StationStep;
                for (int i = 0; i < over.stS.Length; i++)
                {
                    if (Mathf.Abs(over.stS[i] - sO) > footO) continue;
                    float avail = Mathf.Clamp(over.stY[i] - DeckThick - underTop - VsClearFloorM, 0f, overShare);
                    if (-avail > vsLo[over.index][i]) { vsLo[over.index][i] = -avail; vsLoC[over.index][i] = VsCauseDeck; }
                }
            }

            // the seats: a ramp's (stSeat) and a street branch's (soft seats)
            void Seat(int ei, int st, int host, float hostS)
            {
                if (host < 0 || ei < 0 || ei >= E || host == ei) return;
                var e = map.edges[ei];
                if (st < 0 || st >= e.stS.Length) return;
                var H = map.edges[host];
                if ((e.PointAt(e.stS[st]) - H.PointAt(hostS)).sqrMagnitude > 30f * 30f) return;
                if (vsHost[ei] == null) { vsHost[ei] = new int[e.stS.Length]; vsHostS[ei] = new float[e.stS.Length]; for (int i = 0; i < e.stS.Length; i++) vsHost[ei][i] = -1; }
                vsHost[ei][st] = host; vsHostS[ei][st] = hostS;
            }
            // The seat lists were made before UnionAbutments inserted stations,
            // so their station indices (and the host arcs that go with them)
            // can be one station out on an edge that gained one: every seated
            // station finds its host again by projection, from the hosts its
            // edge was seated on.
            var hostsOf = new Dictionary<int, List<int>>();
            void Cand(int ei, int h)
            {
                if (h < 0 || ei < 0 || ei >= E || h == ei) return;
                if (!hostsOf.TryGetValue(ei, out var l)) hostsOf[ei] = l = new List<int>(2);
                if (!l.Contains(h)) l.Add(h);
            }
            int HostByProjection(int ei, int i, out float hostS)
            {
                hostS = 0f;
                if (!hostsOf.TryGetValue(ei, out var l)) return -1;
                var e = map.edges[ei];
                var pnt = e.PointAt(e.stS[i]);
                int best = -1; float bestD = float.MaxValue;
                foreach (int h in l)
                {
                    var H = map.edges[h];
                    ProjectOn(H, pnt, out float hs);
                    float d = (H.PointAt(hs) - pnt).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = h; hostS = hs; }
                }
                return best;
            }
            foreach (var (ei, st, h, hs) in seated) Cand(ei, h);
            foreach (var kv in hostsOf)
            {
                var e = map.edges[kv.Key];
                for (int i = 0; i < e.stS.Length; i++)
                {
                    if (!e.SeatedAt(i)) continue;
                    int h = HostByProjection(kv.Key, i, out float hs);
                    if (h >= 0) Seat(kv.Key, i, h, hs);
                }
            }
            hostsOf.Clear();
            foreach (var (ei, st, h, hs) in streetSeats) Cand(ei, h);
            foreach (var (ei, st, h, hs) in streetSeats)
            {
                if (ei < 0 || ei >= E || st < 0 || st >= map.edges[ei].stS.Length) continue;
                int hh = HostByProjection(ei, st, out float hsp);
                if (hh >= 0) Seat(ei, st, hh, hsp);
            }
            // (STEPS-1215, PSX_CITY_STEPFIX) PAST A SEAT'S END THE BRANCH STILL LIES AGAINST ITS HOST. A seat ends where the
            // host's pavement stops covering the branch's ribbon; for some metres more the two pavements touch (the
            // paved gore between them). The host's drawn change was eased off the branch from the seat's last station
            // (over 40 m and more), so beside a host that a sag curve had lifted 30 cm the branch fell 5-15 cm under
            // the pavement it still touches. The stations past a seat's end follow the host's change too while less
            // than VsFollowGapM of verge lies between the two pavements (the plan the seats were found with), up to
            // VsFollowReachM along the branch: the change is eased off where the roads have parted. With the switch
            // off they are only listed (the census reads the same stations old and new).
            vsFollow.Clear(); vsFollowSet.Clear(); VsFollowers = 0;
            if (solveTrims != null)
            {
                var hostsAll = new Dictionary<int, List<int>>();
                void CandAll(int ei, int h)
                {
                    if (h < 0 || ei < 0 || ei >= E || h == ei) return;
                    if (!hostsAll.TryGetValue(ei, out var l)) hostsAll[ei] = l = new List<int>(2);
                    if (!l.Contains(h)) l.Add(h);
                }
                foreach (var (ei, st, h, hs) in seated) CandAll(ei, h);
                foreach (var (ei, st, h, hs) in streetSeats) CandAll(ei, h);
                foreach (var kv in hostsAll)
                {
                    var e = map.edges[kv.Key];
                    var hsArr = vsHost[kv.Key]; if (hsArr == null) continue;
                    int n = e.stS.Length;
                    var seatWas = new bool[n];
                    for (int i = 0; i < n; i++) seatWas[i] = hsArr[i] >= 0;
                    for (int i = 0; i < n; i++)
                    {
                        if (!seatWas[i]) continue;
                        for (int dir = -1; dir <= 1; dir += 2)
                        {
                            int k = i + dir;
                            if (k < 0 || k >= n || seatWas[k]) continue;   // station i ends a run on this side
                            for (; k > 0 && k < n - 1 && !seatWas[k] && Mathf.Abs(e.stS[k] - e.stS[i]) <= VsFollowReachM; k += dir)
                            {
                                float s = e.stS[k];
                                var te = e.TangentAt(s);
                                var p = e.PointAt(s) + new Vector2(-te.y, te.x) * solveTrims.CentreAt(e, s);
                                int best = -1; float bestGap = float.MaxValue, bestS = 0f;
                                foreach (int h in kv.Value)
                                {
                                    var H = map.edges[h];
                                    ProjectOn(H, p, out float hsAt);
                                    if (hsAt <= 0.01f || hsAt >= H.length - 0.01f) continue;   // past the host's end: not beside it
                                    var th = H.TangentAt(hsAt);
                                    var q = H.PointAt(hsAt) + new Vector2(-th.y, th.x) * solveTrims.CentreAt(H, hsAt);
                                    float gap = (p - q).magnitude - solveTrims.HalfWidthAt(e, s) - solveTrims.HalfWidthAt(H, hsAt);
                                    // (the way lines too: a ribbon the line model draws off its way line - the smaller verge counts)
                                    gap = Mathf.Min(gap, (e.PointAt(s) - H.PointAt(hsAt)).magnitude - solveTrims.HalfWidthAt(e, s) - solveTrims.HalfWidthAt(H, hsAt));
                                    if (gap < bestGap) { bestGap = gap; best = h; bestS = hsAt; }
                                }
                                if (best < 0 || bestGap > VsFollowGapM) break;
                                vsFollow.Add((kv.Key, k, best, bestS, e.SeatedAt(i))); VsFollowers++;
                            }
                        }
                    }
                }
            }
            foreach (var e in map.edges)
            {
                var hs = vsHost[e.index];
                if (hs == null) continue;
                for (int i = 0; i < hs.Length; i++)
                {
                    if (hs[i] < 0) continue;
                    bool runEnd = i > 0 && i + 1 < hs.Length && (hs[i - 1] < 0 || hs[i + 1] < 0);
                    float tol = runEnd ? VsSeatEndTolM : VsSeatTolM;
                    if (tol < vsHi[e.index][i]) { vsHi[e.index][i] = tol; vsHiC[e.index][i] = VsCauseSeat; }
                    if (-tol > vsLo[e.index][i]) { vsLo[e.index][i] = -tol; vsLoC[e.index][i] = VsCauseSeat; }
                }
            }
        }
    }
}
