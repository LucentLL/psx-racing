using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROUND B OF THE CITY ROADS 12-08 (the owner, playing PC108's Uptown Loop at night: "wavy lines on
    /// merging highways with a random 1ft chunk of median missing"): barriers, walls and rails are
    /// CONTINUOUS and stand where they should. One switch, PSX_CITY_BARFIX (<see cref="BarFixOn"/>; LAB row
    /// `barfix`, built in: a city bake). The check is Editor/CitySanity.Barriers.cs (M1-M5, as built from
    /// the drawn barrier mesh); this file holds what the check asks of the builder (the probes below read
    /// the ribbons AS DRAWN: <see cref="OutlineOf"/>) and the fix's own rules.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>PSX_CITY_BARFIX: =0 the barriers as before (the OLD of every A/B), =1 the fix.
        /// Not readonly: the sanity check and the shots may build both in one run.</summary>
        public static bool BarFixOn = BarFixEnv();
        /// <summary>The default when PSX_CITY_BARFIX is not set. ON since the round's follow-up (12-08 22:40): the
        /// frames of 14 places and the line gate on 255 tiles (the Uptown Loop and the 60 tiles the fix changes
        /// most) showed no class rising and no sheet worse - but for the W-beam part, below.</summary>
        public const bool BarFixDefault = true;
        static bool BarFixEnv()
        {
            string v = System.Environment.GetEnvironmentVariable("PSX_CITY_BARFIX");
            return string.IsNullOrEmpty(v) ? BarFixDefault : v != "0";
        }
        /// <summary>PSX_CITY_BARFIX_BEAMS: the W-beam part of the fix alone (<see cref="BarWeldBeams"/>), under
        /// PSX_CITY_BARFIX. DEFAULT OFF: in the frame of its place (I-277 at x -1521 z 5315) the two rails it joins
        /// are both turned-down terminals, so the welded rail dives to the ground and comes up again (a V) - worse
        /// than the opening it closes. It needs the two terminals raised to the rail's height first.</summary>
        public static bool BarBeamsOn = BarBeamsEnv();
        public const bool BarBeamsDefault = false;
        static bool BarBeamsEnv()
        {
            string v = System.Environment.GetEnvironmentVariable("PSX_CITY_BARFIX_BEAMS");
            return string.IsNullOrEmpty(v) ? BarBeamsDefault : v != "0";
        }

        // ------------------------------------------------------------------
        //  THE CHECK'S PROBES (read-only; the ribbons and fans as drawn)
        // ------------------------------------------------------------------

        /// <summary>One drawn pavement over or under a plan point.</summary>
        public struct BarPave
        {
            /// <summary>The edge whose ribbon it is; -1 - n: the fan of node n.</summary>
            public int who;
            /// <summary>Its surface height there.</summary>
            public float y;
            /// <summary>The point's plan distance from the ribbon's two drawn edges at that span (L: right of
            /// travel, R: left of travel), and the paved shoulder inside each (a fan: zeros).</summary>
            public float dL, dR, shL, shR;
            /// <summary>The span is on structure (a deck).</summary>
            public bool deck;
            public bool oneway, link;
            /// <summary>The ribbon's direction there (unit, plan; zero in a fan).</summary>
            public Vector2 along;
            /// <summary>Inside the travelled lanes: further from each drawn edge than its paved shoulder
            /// and <paramref name="margin"/> more.</summary>
            public bool InLanes(float margin) => who >= 0 && dL > shL + margin && dR > shR + margin;
        }

        static readonly HashSet<int> barSegs = new HashSet<int>();
        static readonly HashSet<int> barEdgesSeen = new HashSet<int>();
        static readonly HashSet<int> barFansSeen = new HashSet<int>();

        static float BarSegDist(Vector2 q, Vector3 a, Vector3 b)
        {
            var a2 = new Vector2(a.x, a.z); var d = new Vector2(b.x - a.x, b.z - a.z);
            float L2 = d.sqrMagnitude;
            float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q - a2, d) / L2) : 0f;
            return Vector2.Distance(q, a2 + d * t);
        }

        /// <summary>
        /// Every drawn pavement over or under the world plan point <paramref name="q"/>: each road's ribbon
        /// as the tiles draw it (its cross-sections: squeeze, clip, taper and mitre applied) and each junction
        /// fan. For the barriers check (a piece across a lane, a post through a deck). Call it after a tile
        /// build near the point: the sections are that build's.
        /// </summary>
        public static void BarPaveLevels(CityMap map, Trims trims, Vector2 q, List<BarPave> into)
        {
            into.Clear();
            barSegs.Clear(); barEdgesSeen.Clear(); barFansSeen.Clear();
            float r = 1.5f + CityElevation.MaxCorridorHalf;
            map.EdgeSegsInRect(q - Vector2.one * r, q + Vector2.one * r, barSegs);
            foreach (int packed in barSegs)
            {
                int ei = packed >> 12;
                if (!barEdgesSeen.Add(ei)) continue;
                var o = map.edges[ei];
                if (o.tunnel) continue;
                var ol = OutlineOf(map, trims, ei);
                if (ol.L != null && q.x >= ol.minX && q.x <= ol.maxX && q.y >= ol.minZ && q.y <= ol.maxZ)
                    for (int i = 1; i < ol.L.Length; i++)
                    {
                        if (ol.BlockMisses(i, q.x, q.y, q.x, q.y)) { i += Outline.Block - 1; continue; }
                        float yl;
                        if (TriInterval(ol.L[i - 1], ol.L[i], ol.R[i], q, Vector2.right, 0f, out _, out _)) yl = TriHeight(ol.L[i - 1], ol.L[i], ol.R[i], q);
                        else if (TriInterval(ol.L[i - 1], ol.R[i], ol.R[i - 1], q, Vector2.right, 0f, out _, out _)) yl = TriHeight(ol.L[i - 1], ol.R[i], ol.R[i - 1], q);
                        else continue;
                        Vector3 m0 = (ol.L[i - 1] + ol.R[i - 1]) * 0.5f, m1 = (ol.L[i] + ol.R[i]) * 0.5f;
                        var d = new Vector2(m1.x - m0.x, m1.z - m0.z);
                        into.Add(new BarPave
                        {
                            who = ei, y = yl, deck = ol.deck[i], oneway = o.oneway, link = o.link,
                            dL = BarSegDist(q, ol.L[i - 1], ol.L[i]), dR = BarSegDist(q, ol.R[i - 1], ol.R[i]),
                            // the paved shoulders inside the ribbon: L is the right of travel, R the left (a two-way road: its right both ways)
                            shL = o.shr, shR = o.oneway ? o.shl : o.shr,
                            along = d.sqrMagnitude > 1e-8f ? d.normalized : Vector2.zero,
                        });
                        break;
                    }
                for (int end = 0; end < 2; end++)
                {
                    int n = end == 0 ? o.a : o.b;
                    if (!trims.patch[n]) continue;
                    n = FanKey(trims, n);
                    if (!barFansSeen.Add(n)) continue;
                    var fan = FanPolyOf(map, trims, n);
                    if (fan.tris == null || fan.tris.Length < 3 || (q - fan.centre).sqrMagnitude > fan.reach * fan.reach) continue;
                    if (OnFan(fan, q, out float yf)) into.Add(new BarPave { who = -1 - n, y = yf, deck = FanOnStructure(map, trims, n) });
                }
            }
        }

        // ------------------------------------------------------------------
        //  THE WELD: one line of barrier is one piece of concrete
        //
        //  A barrier line is asked for by many rules (a carriageway's own median Jersey, a union median's, a
        //  deck's parapet, an approach rail, a cut wall, a node seam), each from its own road's cross-sections,
        //  and where two of them meet - at a node, at a deck's end, where one rule hands over to the next - the
        //  two ends were drawn each where its own rule put it: a hand's width apart, a step aside, a step in
        //  height, a slot one could see through (the owner's "1ft chunk of median missing"). Every earlier round
        //  moved one rule's end. This pass looks at what was BUILT, whatever asked for it: after every piece of the
        //  tile is in the barrier bucket it reads the pieces back from the bucket (each piece's top quad, its two
        //  faces), finds every pair of free ends that face each other (the check's own reading of "a line that
        //  continues": CitySanity.Barriers M1 / M2), and
        //    - WELDS a pair that nearly meets: both ends take ONE cross-section (place, width and height), and the
        //      move is run out along the pieces behind it, so the line bends where it stepped;
        //    - BRIDGES a pair that stands apart in line (0.25 m to 2.5 m) with a piece from one end's cross-section
        //      to the other's, unless drawn pavement lies between them (a real opening); a wider opening is left:
        //      it may be a way through that is no ribbon (a drive, a path);
        //    - RAISES an end that was turned down toward the other (two turned-down ends of a gap are a dip).
        //  A parapet (a rail) never moves outward (off what carries it). Only pieces of ONE tile are joined: a
        //  joint whose two pieces belong to two tiles is left as it was (the check counts those apart).
        // ------------------------------------------------------------------

        /// <summary>The last tile build: joints welded, bridged, ends raised, and joints left (by why).</summary>
        public static int barWelds, barBridges, barRaised, barLeftOffset, barLeftPave, barLeftShort;
        /// <summary>Since the counters were last cleared (an audit's totals).</summary>
        public static int BarWeldsAll, BarBridgesAll, BarRaisedAll, BarLeftAll;

        const float BfJoinCos = 0.766f, BfAheadMinM = -0.6f, BfAheadMaxM = 5f, BfSideMaxM = 4.5f, BfTopDyM = 2f;
        /// <summary>A pair further apart than this along the line (and in line) is bridged; a pair with a step aside is
        /// welded up to BfWeldAheadM apart.</summary>
        const float BfBridgeMinM = 0.25f, BfWeldAheadM = 1.2f, BfBridgeMaxM = 2.5f;
        /// <summary>The widest step aside a weld takes up, and the steepest a bridge may run across the line.</summary>
        const float BfWeldSideM = 0.9f, BfBridgeSlope = 0.5f;
        /// <summary>The length a sideways move is run out over, per metre of move; the steepest it may end up.</summary>
        const float BfRunOut = 8f, BfMaxSlope = 0.5f, BfLastSlope = 1.2f;

        struct BfPiece
        {
            public Vector3 I0, I1, O0, O1;
            public long kI0, kI1, kO0, kO1, kFI0, kFI1, kFO0, kFO1;
            public float fi0, fi1, fo0, fo1, len, v0, v1;
            public Vector3 I(int e) => e == 0 ? I0 : I1;
            public Vector3 O(int e) => e == 0 ? O0 : O1;
            public long KI(int e) => e == 0 ? kI0 : kI1;
            public long KO(int e) => e == 0 ? kO0 : kO1;
            public long KFI(int e) => e == 0 ? kFI0 : kFI1;
            public long KFO(int e) => e == 0 ? kFO0 : kFO1;
            public float FI(int e) => e == 0 ? fi0 : fi1;
            public float FO(int e) => e == 0 ? fo0 : fo1;
            public float V(int e) => e == 0 ? v0 : v1;
            public Vector3 C(int e) => e == 0 ? (I0 + O0) * 0.5f : (I1 + O1) * 0.5f;
            public float W(int e) => Vector2.Distance(new Vector2(I(e).x, I(e).z), new Vector2(O(e).x, O(e).z));
            /// <summary>Its height at an end: the traffic face's (the outer face's where it has none).</summary>
            public float H(int e) => !float.IsNaN(FI(e)) ? I(e).y - FI(e) : !float.IsNaN(FO(e)) ? O(e).y - FO(e) : 0.8f;
            /// <summary>A rail (a parapet): as wide as one, and its outer face hanging lower than its traffic face (a deck's
            /// depth, or buried under a verge). A union median's Jersey can be as wide: its two feet stand at one level,
            /// and it has traffic on both sides (no side of it is "outward").</summary>
            public bool RailLike
            {
                get
                {
                    if (Mathf.Abs(0.5f * (W(0) + W(1)) - (RailW + RailOverhangM)) >= 0.04f) return false;
                    if (float.IsNaN(fi0) || float.IsNaN(fo0) || float.IsNaN(fi1) || float.IsNaN(fo1)) return true;
                    return fi0 - fo0 > 0.15f || fi1 - fo1 > 0.15f;
                }
            }
        }
        struct BfFace { public long kHi; public int lo0, lo1; }

        static readonly List<BfPiece> bfP = new List<BfPiece>(512);
        static readonly List<int> bfTops = new List<int>(512);
        static readonly Dictionary<(long, long), BfFace> bfFaces = new Dictionary<(long, long), BfFace>();
        /// <summary>A cross-section (its two top corners) and the piece ends that stand on it: count, the first two (piece * 2 + end).</summary>
        static readonly Dictionary<(long, long), (int n, int a, int b)> bfXs = new Dictionary<(long, long), (int, int, int)>();
        static readonly Dictionary<long, List<int>> bfEnds = new Dictionary<long, List<int>>();
        static readonly Stack<List<int>> bfPool = new Stack<List<int>>();
        static readonly Dictionary<long, Vector3> bfMove = new Dictionary<long, Vector3>();
        static readonly List<(int code, float d)> bfChain = new List<(int, float)>(16);
        static int[] bfBest = new int[0];
        static float[] bfScore = new float[0];

        static long BfKey(Vector3 v) =>
            ((long)((Mathf.RoundToInt(v.x * 1000f) + (1 << 20)) & 0x1FFFFF) << 42) | ((long)((Mathf.RoundToInt(v.y * 1000f) + (1 << 20)) & 0x1FFFFF) << 21) | (long)((Mathf.RoundToInt(v.z * 1000f) + (1 << 20)) & 0x1FFFFF);
        static (long, long) BfPair(long a, long b) => a <= b ? (a, b) : (b, a);
        static bool BfSameXZ(Vector3 a, Vector3 b) => Mathf.Abs(a.x - b.x) < 0.002f && Mathf.Abs(a.z - b.z) < 0.002f;
        static Vector2 BfXZ(Vector3 v) => new Vector2(v.x, v.z);
        static float BfCross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        static void BfAdd(long key, Vector3 delta)
        {
            if (key == 0 || delta.sqrMagnitude < 1e-10f) return;
            bfMove[key] = bfMove.TryGetValue(key, out var was) ? was + delta : delta;
        }

        /// <summary>The barrier bucket's pieces, read back: every top quad (texture u 0.45 on its traffic side, 0.5 on
        /// its outer side: every writer maps its top so) with the two faces hanging from its long edges.</summary>
        static void BfParse()
        {
            var bk = barrierBucket; var V = bk.v; var U = bk.uv; var T = bk.t;
            bfP.Clear(); bfTops.Clear(); bfFaces.Clear();
            int nT = T.Count;
            for (int t = 0; t + 5 < nT;)
            {
                int i = T[t];
                if (!(T[t + 1] == i + 2 && T[t + 2] == i + 1 && T[t + 3] == i && T[t + 4] == i + 3 && T[t + 5] == i + 2)) { t += 3; continue; }
                t += 6;
                Vector3 a = V[i], b = V[i + 1], c = V[i + 2], d = V[i + 3];
                var n = Vector3.Cross(c - a, b - a);
                float nm = n.magnitude;
                if (nm < 1e-7f) continue;
                float ny = n.y / nm;
                if (ny >= 0.7f) { bfTops.Add(i); continue; }
                if (Mathf.Abs(ny) > 0.35f) continue;
                int lo0, hi0, lo1, hi1;
                if (BfSameXZ(a, b) && BfSameXZ(c, d)) { lo0 = a.y <= b.y ? i : i + 1; hi0 = a.y <= b.y ? i + 1 : i; lo1 = c.y <= d.y ? i + 2 : i + 3; hi1 = c.y <= d.y ? i + 3 : i + 2; }
                else if (BfSameXZ(a, d) && BfSameXZ(b, c)) { lo0 = a.y <= d.y ? i : i + 3; hi0 = a.y <= d.y ? i + 3 : i; lo1 = b.y <= c.y ? i + 1 : i + 2; hi1 = b.y <= c.y ? i + 2 : i + 1; }
                else continue;
                long k0 = BfKey(V[hi0]), k1 = BfKey(V[hi1]);
                var key = BfPair(k0, k1);
                // (the deeper face where two hang from one edge)
                if (bfFaces.TryGetValue(key, out var was) && Mathf.Min(V[was.lo0].y, V[was.lo1].y) <= Mathf.Min(V[lo0].y, V[lo1].y)) continue;
                bfFaces[key] = new BfFace { kHi = k0, lo0 = lo0, lo1 = lo1 };
            }
            foreach (int i in bfTops)
            {
                int inner = 0, outer = 0;
                for (int k = 0; k < 4; k++)
                {
                    float u = U[i + k].x;
                    if (Mathf.Abs(u - 0.45f) < 0.002f) inner |= 1 << k;
                    else if (Mathf.Abs(u - 0.5f) < 0.002f) outer |= 1 << k;
                }
                int k0 = -1;
                for (int k = 0; k < 4; k++)
                    if ((inner & (1 << k)) != 0 && (inner & (1 << ((k + 1) & 3))) != 0 && (outer & (1 << ((k + 2) & 3))) != 0 && (outer & (1 << ((k + 3) & 3))) != 0) { k0 = k; break; }
                if (k0 < 0) continue;
                int vI0 = i + k0, vI1 = i + ((k0 + 1) & 3), vO1 = i + ((k0 + 2) & 3), vO0 = i + ((k0 + 3) & 3);
                var p = new BfPiece { I0 = V[vI0], I1 = V[vI1], O0 = V[vO0], O1 = V[vO1], fi0 = float.NaN, fi1 = float.NaN, fo0 = float.NaN, fo1 = float.NaN, v0 = U[vI0].y, v1 = U[vI1].y };
                p.kI0 = BfKey(p.I0); p.kI1 = BfKey(p.I1); p.kO0 = BfKey(p.O0); p.kO1 = BfKey(p.O1);
                if (bfFaces.TryGetValue(BfPair(p.kI0, p.kI1), out var fi))
                {
                    int a0 = fi.kHi == p.kI0 ? fi.lo0 : fi.lo1, a1 = fi.kHi == p.kI0 ? fi.lo1 : fi.lo0;
                    p.fi0 = V[a0].y; p.fi1 = V[a1].y; p.kFI0 = BfKey(V[a0]); p.kFI1 = BfKey(V[a1]);
                }
                if (bfFaces.TryGetValue(BfPair(p.kO0, p.kO1), out var fo))
                {
                    int a0 = fo.kHi == p.kO0 ? fo.lo0 : fo.lo1, a1 = fo.kHi == p.kO0 ? fo.lo1 : fo.lo0;
                    p.fo0 = V[a0].y; p.fo1 = V[a1].y; p.kFO0 = BfKey(V[a0]); p.kFO1 = BfKey(V[a1]);
                }
                p.len = Vector2.Distance(BfXZ(p.C(0)), BfXZ(p.C(1)));
                bfP.Add(p);
            }
        }

        /// <summary>From a piece end back along its line through the cross-sections two pieces of this tile share
        /// (those may move), into <see cref="bfChain"/>: the end itself at 0, then each shared cross-section (the
        /// near piece's far end) at its distance. Returns the distance to the first cross-section that may NOT move
        /// (a free end - it may be tied to the next tile's piece - or one three pieces stand on).</summary>
        static float BfBack(int code, float reach)
        {
            bfChain.Clear();
            bfChain.Add((code, 0f));
            float d = 0f; int cur = code;
            for (int guard = 0; guard < 64; guard++)
            {
                var p = bfP[cur >> 1]; int far = 1 - (cur & 1);
                d += p.len;
                if (!bfXs.TryGetValue(BfPair(p.KI(far), p.KO(far)), out var x) || x.n != 2) return d;
                bfChain.Add(((cur >> 1) * 2 + far, d));
                if (d >= reach) return float.MaxValue;
                cur = x.a == (cur >> 1) * 2 + far ? x.b : x.a;
            }
            return d;
        }

        /// <summary>Does any part of a centre line (tile space; y: the level it stands on) stand on drawn pavement (the gate's own test)?</summary>
        static bool BfOnPave(Vector3 a, Vector3 b, float half)
        {
            if (conMap == null) return false;
            var a2 = new Vector2(a.x + conOrigin.x, a.z + conOrigin.z); var b2 = new Vector2(b.x + conOrigin.x, b.z + conOrigin.z);
            float len = Vector2.Distance(a2, b2);
            var dir = len > 1e-4f ? (b2 - a2) / len : Vector2.right;
            var perp = new Vector2(dir.y, -dir.x);
            conPlateNow = false;
            ConGather(a2, b2);
            int n = Mathf.Max(2, Mathf.CeilToInt(len / 0.5f) + 1);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / (n - 1);
                if (ConOnPavement(Vector2.Lerp(a2, b2, t), dir, perp, Mathf.Lerp(a.y, b.y, t) + conOrigin.y, half)) return true;
            }
            return false;
        }

        /// <summary>The weld, on the barrier bucket as it stands (ConcreteRunRulesNow: every piece is in, the run rules done).</summary>
        static void BarWeld()
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            BarWeldCore();
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            BarWeldMsAll += ms; BarWeldTiles++;
            if (ms > BarWeldMsMax) BarWeldMsMax = ms;
        }
        /// <summary>The weld's own cost since the counters were cleared: milliseconds in all, the slowest tile's, the tiles.</summary>
        public static double BarWeldMsAll, BarWeldMsMax;
        public static int BarWeldTiles;

        static void BarWeldCore()
        {
            barWelds = barBridges = barRaised = barLeftOffset = barLeftPave = barLeftShort = 0;
            var bk = barrierBucket;
            if (bk.v.Count == 0) return;
            BfParse();
            int n = bfP.Count;
            if (n < 2) return;
            // ---- the cross-sections, and the free ends on a grid
            bfXs.Clear();
            foreach (var l in bfEnds.Values) { l.Clear(); bfPool.Push(l); }
            bfEnds.Clear(); bfMove.Clear();
            for (int i = 0; i < n; i++)
                for (int e = 0; e < 2; e++)
                {
                    var key = BfPair(bfP[i].KI(e), bfP[i].KO(e));
                    bfXs[key] = bfXs.TryGetValue(key, out var x) ? (x.n + 1, x.a, x.n == 1 ? i * 2 + e : x.b) : (1, i * 2 + e, -1);
                }
            const float Cell = 3f;
            for (int i = 0; i < n; i++)
            {
                if (bfP[i].len < 0.02f) continue;
                for (int e = 0; e < 2; e++)
                {
                    if (bfXs[BfPair(bfP[i].KI(e), bfP[i].KO(e))].n != 1) continue;
                    var c = bfP[i].C(e);
                    long k = ((long)Mathf.FloorToInt(c.x / Cell) << 32) ^ (uint)Mathf.FloorToInt(c.z / Cell);
                    if (!bfEnds.TryGetValue(k, out var l)) bfEnds[k] = l = bfPool.Count > 0 ? bfPool.Pop() : new List<int>(4);
                    l.Add(i * 2 + e);
                }
            }
            if (bfBest.Length < n * 2) { bfBest = new int[n * 4]; bfScore = new float[n * 4]; }
            for (int i = 0; i < n * 2; i++) { bfBest[i] = -1; bfScore[i] = float.MaxValue; }
            int reach = Mathf.CeilToInt((BfAheadMaxM + 1.5f) / Cell);
            foreach (var kv in bfEnds)
                foreach (int a in kv.Value)
                {
                    var p = bfP[a >> 1]; int pe = a & 1;
                    Vector2 c = BfXZ(p.C(pe)), u = (c - BfXZ(p.C(1 - pe))) / p.len;
                    int cx = Mathf.FloorToInt(c.x / Cell), cz = Mathf.FloorToInt(c.y / Cell);
                    for (int x = cx - reach; x <= cx + reach; x++)
                        for (int z = cz - reach; z <= cz + reach; z++)
                        {
                            if (!bfEnds.TryGetValue(((long)x << 32) ^ (uint)z, out var l)) continue;
                            foreach (int b in l)
                            {
                                if ((b >> 1) == (a >> 1)) continue;
                                var q = bfP[b >> 1]; int qe = b & 1;
                                Vector2 cq = BfXZ(q.C(qe)), v = (BfXZ(q.C(1 - qe)) - cq) / q.len;
                                if (Vector2.Dot(u, v) < BfJoinCos) continue;
                                var d = cq - c;
                                float f = Vector2.Dot(d, u), s = Mathf.Abs(BfCross(u, d));
                                if (f < BfAheadMinM || f > BfAheadMaxM + 0.6f || s > BfSideMaxM) continue;
                                float dy = Mathf.Abs(Mathf.Max(q.I(qe).y, q.O(qe).y) - Mathf.Max(p.I(pe).y, p.O(pe).y));
                                if (dy > BfTopDyM) continue;
                                float score = d.magnitude + 2f * dy;
                                if (score < bfScore[a] || (score == bfScore[a] && b < bfBest[a])) { bfScore[a] = score; bfBest[a] = b; }
                            }
                        }
                }
            // ---- every mutual pair, in the bucket's order
            int v0 = bk.v.Count;
            for (int a = 0; a < n * 2; a++)
            {
                int b = bfBest[a];
                if (b < 0 || b < a || bfBest[b] != a) continue;
                BfJoin(a, b);
            }
            conCovered += bk.v.Count - v0;
            // ---- the moves, in one pass over the bucket
            if (bfMove.Count > 0)
            {
                var V = bk.v;
                for (int i = 0; i < v0; i++)
                    if (bfMove.TryGetValue(BfKey(V[i]), out var dlt)) V[i] += dlt;
            }
            BarWeldsAll += barWelds; BarBridgesAll += barBridges; BarRaisedAll += barRaised; BarLeftAll += barLeftOffset + barLeftPave + barLeftShort;
        }

        /// <summary>The highest the line stands within 12 m back from an end (its full height), and the raise that
        /// brings a turned-down end back to it: every cross-section from the end back that stands lower is lifted
        /// (queued in <see cref="bfMove"/>). Returns the end's lift.</summary>
        static float BfRaise(int code, bool apply)
        {
            BfBack(code, 12f);
            float full = 0f;
            foreach (var (c, d) in bfChain) full = Mathf.Max(full, bfP[c >> 1].H(c & 1));
            {
                // (the piece's own far end counts even where nothing is tied to it)
                var p0 = bfP[code >> 1];
                full = Mathf.Max(full, p0.H(1 - (code & 1)));
            }
            var pe = bfP[code >> 1];
            float lift = full - pe.H(code & 1);
            if (lift < 0.05f) return 0f;
            if (apply)
                foreach (var (c, d) in bfChain)
                {
                    var p = bfP[c >> 1]; int e = c & 1;
                    float dl = full - p.H(e);
                    if (dl < 0.02f) break;
                    BfAdd(p.KI(e), Vector3.up * dl); BfAdd(p.KO(e), Vector3.up * dl);
                }
            return lift;
        }

        /// <summary>The level a piece stands on at an end, from its two feet (NaN: no face there) and its top.</summary>
        static float BfStand(float footL, float footR, float top, bool rail)
        {
            float f = float.IsNaN(footL) ? footR : float.IsNaN(footR) ? footL : Mathf.Max(footL, footR);
            return float.IsNaN(f) ? top - BarrierH : rail ? f : f + KerbFaceM;
        }

        /// <summary>One pair of facing ends: weld, bridge or leave.</summary>
        static void BfJoin(int a, int b)
        {
            var P = bfP[a >> 1]; var Q = bfP[b >> 1]; int pe = a & 1, qe = b & 1;
            Vector2 cP = BfXZ(P.C(pe)), cQ = BfXZ(Q.C(qe));
            var u = (cP - BfXZ(P.C(1 - pe))) / P.len;
            var d = cQ - cP;
            float fwd = Vector2.Dot(d, u);
            // each one's two faces by the side of the heading they stand on (L: left of u)
            bool pIL = BfCross(u, BfXZ(P.I(pe)) - cP) > 0f, qIL = BfCross(u, BfXZ(Q.I(qe)) - cQ) > 0f;
            Vector3 pL = pIL ? P.I(pe) : P.O(pe), pR = pIL ? P.O(pe) : P.I(pe), qL = qIL ? Q.I(qe) : Q.O(qe), qR = qIL ? Q.O(qe) : Q.I(qe);
            float pLf = pIL ? P.FI(pe) : P.FO(pe), pRf = pIL ? P.FO(pe) : P.FI(pe), qLf = qIL ? Q.FI(qe) : Q.FO(qe), qRf = qIL ? Q.FO(qe) : Q.FI(qe);
            long kpL = pIL ? P.KI(pe) : P.KO(pe), kpR = pIL ? P.KO(pe) : P.KI(pe), kqL = qIL ? Q.KI(qe) : Q.KO(qe), kqR = qIL ? Q.KO(qe) : Q.KI(qe);
            long kpLf = pIL ? P.KFI(pe) : P.KFO(pe), kpRf = pIL ? P.KFO(pe) : P.KFI(pe), kqLf = qIL ? Q.KFI(qe) : Q.KFO(qe), kqRf = qIL ? Q.KFO(qe) : Q.KFI(qe);
            float side = Mathf.Max(Mathf.Abs(BfCross(u, BfXZ(qL) - BfXZ(pL))), Mathf.Abs(BfCross(u, BfXZ(qR) - BfXZ(pR))));
            // a turned-down end is raised back to its line's height (as if: decided below)
            float liftP = BfRaise(a, false), liftQ = BfRaise(b, false);
            float rise = Mathf.Max(Mathf.Abs(qL.y + liftQ - pL.y - liftP), Mathf.Abs(qR.y + liftQ - pR.y - liftP));
            // A LINE THAT CARRIES ON DOES NOT STEP IN HEIGHT. Where one end still stands half a metre or more under the
            // other - a sloped terminal that starts at knee height against a parapet's end, a low stub before a wall -
            // the low end is welded UP to the other's cross-section: the low piece is then the ramp (a sloped end, as
            // a parapet's is built), and no square face stands at the joint. Only that end moves.
            int stays = -1;   // 0: P's cross-section stays (Q's end comes up to it), 1: Q's
            if (rise > 0.5f) stays = pL.y + liftP + pR.y >= qL.y + liftQ + qR.y ? 0 : 1;
            // a pair that stands apart along the line with little or no step aside is BRIDGED (a new piece with its own
            // run of texture: nothing is stretched); a pair that nearly meets, or stands a step aside, is WELDED (a
            // bridge across a step would stand square to the line)
            bool weld = stays >= 0 || !(fwd > BfBridgeMinM && side <= Mathf.Max(0.08f, BfBridgeSlope * fwd));
            if (weld && (fwd > BfWeldAheadM || side > BfWeldSideM)) { barLeftOffset++; return; }
            // (an opening wider than this may be a way through that is no ribbon - a drive, a path: it is left)
            if (!weld && fwd > BfBridgeMaxM) { barLeftOffset++; return; }
            var up = Vector3.up;
            if (!weld)
            {
                // ---- BRIDGE: a piece from P's cross-section to Q's, each as it stands (raised)
                Vector3 a0 = P.C(pe) + up * liftP, b0 = Q.C(qe) + up * liftQ;
                // the level each stands on: its higher foot (a rail's outer face hangs a deck's depth lower), a kerb face up for a Jersey
                float stand = BfStand(pLf, pRf, pL.y, P.RailLike), standQ = BfStand(qLf, qRf, qL.y, Q.RailLike);
                if (BfOnPave(new Vector3(a0.x, stand, a0.z), new Vector3(b0.x, standQ, b0.z), 0.25f)) { barLeftPave++; return; }
                if (liftP > 0f) { BfRaise(a, true); barRaised++; }
                if (liftQ > 0f) { BfRaise(b, true); barRaised++; }
                Vector3 tpL = pL + up * liftP, tpR = pR + up * liftP, tqL = qL + up * liftQ, tqR = qR + up * liftQ;
                float fpL = float.IsNaN(pLf) ? pL.y - 0.9f : pLf, fpR = float.IsNaN(pRf) ? pR.y - 0.9f : pRf, fqL = float.IsNaN(qLf) ? qL.y - 0.9f : qLf, fqR = float.IsNaN(qRf) ? qR.y - 0.9f : qRf;
                Vector3 bpL = new Vector3(pL.x, fpL, pL.z), bpR = new Vector3(pR.x, fpR, pR.z), bqL = new Vector3(qL.x, fqL, qL.z), bqR = new Vector3(qR.x, fqR, qR.z);
                float va = P.V(pe), vb = va + Vector2.Distance(cP, cQ) / RoadVTile;
                var left = new Vector3(-u.y, 0f, u.x);
                // the traffic side keeps P's (u 0.45): the check and the next weld read the top as any writer's
                float uL = pIL ? 0.45f : 0.5f, uR = pIL ? 0.5f : 0.45f;
                var bkt = barrierBucket;
                bkt.Face(bpL, tpL, tqL, bqL, left, new Vector2(va, 0.3f), new Vector2(va, 0.45f), new Vector2(vb, 0.45f), new Vector2(vb, 0.3f));
                bkt.Face(bpR, tpR, tqR, bqR, -left, new Vector2(va, 0.3f), new Vector2(va, 0.45f), new Vector2(vb, 0.45f), new Vector2(vb, 0.3f));
                bkt.Up(tpL, tqL, tqR, tpR, new Vector2(uL, va), new Vector2(uL, vb), new Vector2(uR, vb), new Vector2(uR, va));
                bkt.Face(bpL, bpR, bqR, bqL, Vector3.down, new Vector2(0.45f, va), new Vector2(0.5f, va), new Vector2(0.5f, vb), new Vector2(0.45f, vb));
                barBridges++;
                if (concreteLog != null)
                    concreteLog.Add(new ConcretePiece
                    {
                        kind = P.RailLike ? ConKind.Rail : ConKind.Jersey, rule = "barfix-bridge", edge = -1, node = -1, tx = conTx, tz = conTz,
                        a = new Vector3(a0.x, stand, a0.z) + conOrigin, b = new Vector3(b0.x, standQ, b0.z) + conOrigin, half = 0.25f * (P.W(pe) + Q.W(qe)),
                        hA = pL.y + liftP - stand, hB = qL.y + liftQ - standQ, stage = 2,
                    });
                return;
            }
            // ---- WELD: one cross-section for both. Three choices - half way, P's, Q's - the first that holds:
            // no parapet moved outward, no piece shortened to nothing, nothing moved onto pavement, the move run
            // out no steeper than 1:2 (then, where none holds - a short piece with nothing behind it to run out over -
            // the three again at up to 1.2:1: a short kinked piece stands for a square step and a slot)
            for (int choice = 0; choice < 6; choice++)
            {
                float maxSlope = choice < 3 ? BfMaxSlope : BfLastSlope;
                float wP = choice % 3 == 0 ? 0.5f : choice % 3 == 1 ? 0f : 1f;   // P's share of the move
                if (stays >= 0 && wP != (stays == 0 ? 0f : 1f)) continue;
                Vector3 xL = Vector3.Lerp(pL + up * liftP, qL + up * liftQ, wP), xR = Vector3.Lerp(pR + up * liftP, qR + up * liftQ, wP);
                float xLf = float.IsNaN(pLf) ? qLf : float.IsNaN(qLf) ? pLf : Mathf.Lerp(pLf, qLf, wP), xRf = float.IsNaN(pRf) ? qRf : float.IsNaN(qRf) ? pRf : Mathf.Lerp(pRf, qRf, wP);
                bool ok = true;
                float outP = 0f, outQ = 0f;
                for (int who = 0; who < 2 && ok; who++)
                {
                    var M = who == 0 ? P : Q; int me = who == 0 ? pe : qe;
                    float share = who == 0 ? wP : 1f - wP;
                    if (share <= 0f) continue;
                    Vector3 oldC = M.C(me), newC = (xL + xR) * 0.5f;
                    var S = BfXZ(newC) - BfXZ(oldC);
                    // a parapet stays on what carries it
                    var outw = BfXZ(M.O(me)) - BfXZ(M.I(me));
                    float moveOut = outw.sqrMagnitude > 1e-6f ? Vector2.Dot(S, outw.normalized) : 0f;
                    if (M.RailLike && moveOut > 0.05f) { ok = false; break; }
                    // the piece keeps its length
                    var mdir = (BfXZ(oldC) - BfXZ(M.C(1 - me))) / M.len;
                    float newLen = Vector2.Dot(BfXZ(newC) - BfXZ(M.C(1 - me)), mdir);
                    if (newLen < Mathf.Max(0.3f, 0.5f * M.len)) { ok = false; break; }
                    // run out along the line behind it
                    float sLat = Mathf.Abs(BfCross(mdir, S));
                    float room = BfBack(who == 0 ? a : b, BfRunOut * sLat + 0.5f);
                    float D = Mathf.Min(BfRunOut * sLat, room);
                    if (sLat > 0.02f && sLat > maxSlope * Mathf.Max(D, 0.01f)) { ok = false; break; }
                    if (who == 0) outP = D; else outQ = D;
                }
                if (!ok) continue;
                {
                    // not onto pavement (where neither end stood on it before)
                    Vector3 nc = (xL + xR) * 0.5f;
                    float stand = BfStand(xLf, xRf, nc.y, P.RailLike && Q.RailLike);
                    var along = new Vector3(u.x, 0f, u.y) * 0.3f;
                    var ncS = new Vector3(nc.x, stand, nc.z);
                    Vector3 pc = P.C(pe), qc = Q.C(qe);
                    if (BfOnPave(ncS - along, ncS + along, 0.25f)
                        && !BfOnPave(new Vector3(pc.x, stand, pc.z) - along, new Vector3(pc.x, stand, pc.z) + along, 0.25f)
                        && !BfOnPave(new Vector3(qc.x, stand, qc.z) - along, new Vector3(qc.x, stand, qc.z) + along, 0.25f)) continue;
                }
                // it holds: queue the moves
                if (liftP > 0f) { BfRaise(a, true); barRaised++; }
                if (liftQ > 0f) { BfRaise(b, true); barRaised++; }
                for (int who = 0; who < 2; who++)
                {
                    var M = who == 0 ? P : Q; int me = who == 0 ? pe : qe;
                    float lift = who == 0 ? liftP : liftQ;
                    Vector3 mL = who == 0 ? pL : qL, mR = who == 0 ? pR : qR;
                    float mLf = who == 0 ? pLf : qLf, mRf = who == 0 ? pRf : qRf;
                    long kL = who == 0 ? kpL : kqL, kR = who == 0 ? kpR : kqR, kLf = who == 0 ? kpLf : kqLf, kRf = who == 0 ? kpRf : kqRf;
                    // the end itself onto the common cross-section (its raise is queued already)
                    BfAdd(kL, xL - (mL + up * lift)); BfAdd(kR, xR - (mR + up * lift));
                    if (kLf != 0 && !float.IsNaN(xLf)) BfAdd(kLf, new Vector3(xL.x - mL.x, xLf - mLf, xL.z - mL.z));
                    if (kRf != 0 && !float.IsNaN(xRf)) BfAdd(kRf, new Vector3(xR.x - mR.x, xRf - mRf, xR.z - mR.z));
                    // the cross-sections behind it, sideways only, running out to nothing
                    Vector3 oldC = M.C(me), newC = (xL + xR) * 0.5f, farC = M.C(1 - me);
                    var S = new Vector3(newC.x - oldC.x, 0f, newC.z - oldC.z);
                    // (across the line only: nothing behind the end moves along it)
                    var md = new Vector3(oldC.x - farC.x, 0f, oldC.z - farC.z) / M.len;
                    S -= md * Vector3.Dot(S, md);
                    float D = who == 0 ? outP : outQ;
                    if (D <= 0.05f || S.sqrMagnitude < 4e-4f) continue;
                    BfBack(who == 0 ? a : b, D + 0.5f);
                    for (int k = 1; k < bfChain.Count; k++)
                    {
                        var (c, dd) = bfChain[k];
                        if (dd >= D) break;
                        var s = S * (1f - dd / D);
                        var cp = bfP[c >> 1]; int ce = c & 1;
                        BfAdd(cp.KI(ce), s); BfAdd(cp.KO(ce), s); BfAdd(cp.KFI(ce), s); BfAdd(cp.KFO(ce), s);
                    }
                }
                barWelds++;
                return;
            }
            barLeftShort++;
        }

        // ------------------------------------------------------------------
        //  THE W-BEAMS: one line of steel
        //
        //  A W-beam run is laid span by span along one road's edge; where a run on one road piece hands over to
        //  the next road piece's, or to a lead-in, the two beams' ends stood a hand's width aside or a metre or two
        //  apart (the same joints as the concrete's, in steel). The beams are drawn from TileMeshes.wbeams when
        //  the tile is finished: before that, every pair of free beam ends that face each other (up to 3 m apart
        //  along the line, 0.75 m aside, at one height) is brought to ONE point half way; their posts and their
        //  collider follow. One tile's beams only.
        // ------------------------------------------------------------------

        /// <summary>The last tile build's W-beam joints welded (and since the counters were cleared).</summary>
        public static int barBeamWelds, BarBeamWeldsAll;
        static int[] bfwBest = new int[0];
        static float[] bfwScore = new float[0];
        static readonly List<(Vector3 from, Vector3 delta, Vector3 far)> bfwMoves = new List<(Vector3, Vector3, Vector3)>(16);

        /// <summary>The W-beam weld (the tile's beams are all in <see cref="TileMeshes.wbeams"/>, not yet drawn).</summary>
        static void BarWeldBeams(TileMeshes tm)
        {
            barBeamWelds = 0;
            var W = tm.wbeams;
            int n = W.Count;
            if (n < 2) return;
            if (bfwBest.Length < n * 2) { bfwBest = new int[n * 4]; bfwScore = new float[n * 4]; }
            Vector3 End(int code) { var w = W[code >> 1]; return (code & 1) == 0 ? new Vector3(w.a.x, w.topA, w.a.z) : new Vector3(w.b.x, w.topB, w.b.z); }
            for (int a = 0; a < n * 2; a++)
            {
                bfwBest[a] = -1; bfwScore[a] = float.MaxValue;
                var p = End(a); var pf = End(a ^ 1);
                var u = new Vector2(p.x - pf.x, p.z - pf.z);
                float pl = u.magnitude;
                if (pl < 0.05f) continue;
                u /= pl;
                bool tied = false;
                for (int b = 0; b < n * 2 && !tied; b++)
                {
                    if ((b >> 1) == (a >> 1)) continue;
                    var q = End(b);
                    float dx = q.x - p.x, dz = q.z - p.z;
                    if (dx * dx + dz * dz > 16f) continue;
                    if (dx * dx + dz * dz < 4e-4f && Mathf.Abs(q.y - p.y) < 0.05f) { tied = true; break; }
                    var qf = End(b ^ 1);
                    var v = new Vector2(qf.x - q.x, qf.z - q.z);
                    float ql = v.magnitude;
                    if (ql < 0.05f) continue;
                    v /= ql;
                    if (Vector2.Dot(u, v) < BfJoinCos) continue;
                    float f = dx * u.x + dz * u.y, s = Mathf.Abs(u.x * dz - u.y * dx);
                    if (f < -0.4f || f > 3f || s > 0.75f || Mathf.Abs(q.y - p.y) > 0.35f) continue;
                    float score = Mathf.Sqrt(dx * dx + dz * dz) + 2f * Mathf.Abs(q.y - p.y);
                    if (score < bfwScore[a] || (score == bfwScore[a] && b < bfwBest[a])) { bfwScore[a] = score; bfwBest[a] = b; }
                }
                if (tied) bfwBest[a] = -2;
            }
            bfwMoves.Clear();
            for (int a = 0; a < n * 2; a++)
            {
                int b = bfwBest[a];
                if (b < 0 || b < a || bfwBest[b] != a) continue;
                var P = W[a >> 1]; var Q = W[b >> 1];
                bool pa = (a & 1) == 0, qa = (b & 1) == 0;
                Vector3 pe = pa ? P.a : P.b, qe = qa ? Q.a : Q.b;
                var mid = 0.5f * (pe + qe);
                float top = 0.5f * ((pa ? P.topA : P.topB) + (qa ? Q.topA : Q.topB)), bot = 0.5f * ((pa ? P.botA : P.botB) + (qa ? Q.botA : Q.botB));
                var outw = ((pa ? P.outA : P.outB) + (qa ? Q.outA : Q.outB));
                if (outw.sqrMagnitude < 1e-6f) continue;
                outw.Normalize();
                bfwMoves.Add((new Vector3(pe.x, pa ? P.topA : P.topB, pe.z), new Vector3(mid.x - pe.x, top - (pa ? P.topA : P.topB), mid.z - pe.z), pa ? P.b : P.a));
                bfwMoves.Add((new Vector3(qe.x, qa ? Q.topA : Q.topB, qe.z), new Vector3(mid.x - qe.x, top - (qa ? Q.topA : Q.topB), mid.z - qe.z), qa ? Q.b : Q.a));
                if (pa) { P.a = mid; P.topA = top; P.botA = bot; P.outA = outw; P.endA = false; } else { P.b = mid; P.topB = top; P.botB = bot; P.outB = outw; P.endB = false; }
                if (qa) { Q.a = mid; Q.topA = top; Q.botA = bot; Q.outA = outw; Q.endA = false; } else { Q.b = mid; Q.topB = top; Q.botB = bot; Q.outB = outw; Q.endB = false; }
                W[a >> 1] = P; W[b >> 1] = Q;
                barBeamWelds++;
            }
            if (bfwMoves.Count == 0) return;
            BarBeamWeldsAll += barBeamWelds;
            // the collider (the drawn beam's own box, a hand deep behind its face) and the posts follow: what stands
            // at a moved end moves with it, a post along the piece by its share
            var gv = guardBucket.v;
            for (int i = 0; i < gv.Count; i++)
            {
                var v = gv[i];
                int best = -1; float bd = 0.2f * 0.2f;
                for (int k = 0; k < bfwMoves.Count; k++)
                {
                    var m = bfwMoves[k];
                    float dx = v.x - m.from.x, dz = v.z - m.from.z;
                    if (v.y > m.from.y + 0.1f || v.y < m.from.y - 0.6f) continue;
                    float d2 = dx * dx + dz * dz;
                    if (d2 < bd) { bd = d2; best = k; }
                }
                if (best >= 0) gv[i] = v + bfwMoves[best].delta;
            }
            var posts = tm.wbeamPosts;
            for (int i = 0; i < posts.Count; i++)
            {
                var p = posts[i];
                foreach (var m in bfwMoves)
                {
                    // along the moved piece (from its far end, which stays, to the end that moved), within a hand of its line
                    var ab = new Vector2(m.from.x - m.far.x, m.from.z - m.far.z);
                    float L2 = ab.sqrMagnitude;
                    if (L2 < 1e-4f) continue;
                    var ap = new Vector2(p.at.x - m.far.x, p.at.z - m.far.z);
                    float t = Vector2.Dot(ap, ab) / L2;
                    if (t < 0.02f || t > 1.02f) continue;
                    float off = Mathf.Abs(ab.x * ap.y - ab.y * ap.x) / Mathf.Sqrt(L2);
                    if (off > 0.3f) continue;
                    p.at += new Vector3(m.delta.x, 0f, m.delta.z) * Mathf.Clamp01(t);
                    posts[i] = p;
                    break;
                }
            }
        }

        // ------------------------------------------------------------------
        //  THE NOSE: one wedge of concrete
        //
        //  A gore's nose on structure (and a warranted one on the ground) was a block across the nose with a V
        //  of two sloped RAILS in front of it, each a 0.6 m solid of its own laid from one apex point: the two
        //  crossed each other for their first metres, stood open between them (a dark wedge down to the deck),
        //  and each ended a rail's width off the parapet it met (the sweep's u00650: "the freeway's concrete side
        //  wall and the ramp's wall cross through each other in a zig-zag, leaving a dark wedge-shaped gap").
        //  The V is ONE solid: two faces, each in the plane of the traffic face of the parapet it runs into,
        //  rising from kerb height at the apex to the parapet's height at the block; a low front; one top.
        // ------------------------------------------------------------------

        /// <summary>The last tile build's noses drawn as one wedge (and since the counters were cleared).</summary>
        public static int barWedges, BarWedgesAll;

        /// <summary>The nose's V as one wedge (tile space; <paramref name="acrossOI"/>: from the nose's inner corner to
        /// its outer one). False where a face of it would stand in a lane (the legs' own test): the caller lays the
        /// legs as before.</summary>
        static bool BarNoseWedge(CityMap map, Trims trims, Vector3 o3, Vector3 apex, Vector3 vOut, Vector3 vIn, Vector2 acrossOI,
                                 float noseLen, float v0, bool elev, int edge, int side)
        {
            var bk = barrierBucket;
            // (RAISED 12-21) one height, and a crash cushion on the first metres of the V where it has the length
            var r2Tip = apex; bool r2Nose = R2('N'), r2Cush = r2Nose && noseLen >= R2CushionMinM + 1.5f && R2Facing(new Vector2(apex.x + o3.x, apex.z + o3.z), apex.y, new Vector2(apex.x - 0.5f * (vOut.x + vIn.x), apex.z - 0.5f * (vOut.z + vIn.z)));
            if (r2Cush)
            {
                float cl = Mathf.Min(R2CushionM, noseLen - 1.5f);
                apex = Vector3.Lerp(apex, 0.5f * (vOut + vIn), cl / noseLen);
            }
            // each face's line runs from the apex to a corner of the nose; the face stands a rail's width toward the
            // lanes its corner sits beside (where a parapet's traffic face stands off its own line)
            Vector3 a0 = default, b0 = default, a1 = default, b1 = default;
            for (int leg = 0; leg < 2; leg++)
            {
                var end = leg == 0 ? vOut : vIn;
                var dl = new Vector2(end.x - apex.x, end.z - apex.z);
                if (dl.sqrMagnitude < 0.25f) return false;
                var perp = new Vector2(-dl.y, dl.x).normalized;
                if (Vector2.Dot(perp, leg == 0 ? acrossOI : -acrossOI) < 0f) perp = -perp;
                // out of every lane, whole (RailRunsOffLanes: the legs' test, on the line a rail there would stand on)
                RailRunsOffLanes(map, trims, apex + o3, end + o3, -1);
                if (railRuns.Count != 1 || railRuns[0].t0 > 1e-4f || railRuns[0].t1 < 1f - 1e-4f) return false;
                var off = new Vector3(perp.x, 0f, perp.y) * RailW;
                if (leg == 0) { a0 = apex + off; b0 = end + off; } else { a1 = apex + off; b1 = end + off; }
            }
            int conV = bk.v.Count;
            Vector3 lowA = Vector3.up * (r2Nose ? RailH : TaperFootM), lowB = Vector3.up * RailH, foot = Vector3.down * KerbFaceM;
            if (r2Cush) { R2NoseCushions++; R2Cushion(apex, r2Tip); }
            float va = v0 - noseLen / RoadVTile, vb = v0;
            var mid = 0.5f * (b0 + b1);
            // the two faces, each facing away from the wedge's middle
            for (int leg = 0; leg < 2; leg++)
            {
                Vector3 a = leg == 0 ? a0 : a1, b = leg == 0 ? b0 : b1;
                var facing = 0.5f * (a + b) - 0.5f * (0.5f * (a0 + a1) + mid);
                facing.y = 0f;
                bk.Face(a + foot, a + lowA, b + lowB, b + foot, facing,
                        new Vector2(va, 0.3f), new Vector2(va, 0.45f), new Vector2(vb, 0.45f), new Vector2(vb, 0.3f));
            }
            // its low front, toward the traffic that comes up the gore
            var front = 0.5f * (a0 + a1) - mid; front.y = 0f;
            bk.Face(a0 + foot, a0 + lowA, a1 + lowA, a1 + foot, front,
                    new Vector2(va, 0.3f), new Vector2(va, 0.45f), new Vector2(va + 0.05f, 0.45f), new Vector2(va + 0.05f, 0.3f));
            // its back, closed (the block and the two tails stand against it; where one of them is not laid nothing else would close it)
            float wBack = Vector3.Distance(b0, b1);
            bk.Face(b0 + foot, b0 + lowB, b1 + lowB, b1 + foot, -front,
                    new Vector2(vb, 0.3f), new Vector2(vb, 0.45f), new Vector2(vb + wBack / RoadVTile, 0.45f), new Vector2(vb + wBack / RoadVTile, 0.3f));
            // its top, in strips a face's height wide, each mapped as a face is (nothing stretched; and mapped off the
            // pieces' 0.45 / 0.5, so it is no line piece to the check or the weld)
            int strips = Mathf.Clamp(Mathf.CeilToInt(wBack / 1.05f), 1, 6);
            for (int k = 0; k < strips; k++)
            {
                float f0 = (float)k / strips, f1 = (float)(k + 1) / strips;
                bk.Up(Vector3.Lerp(a0, a1, f0) + lowA, Vector3.Lerp(b0, b1, f0) + lowB, Vector3.Lerp(b0, b1, f1) + lowB, Vector3.Lerp(a0, a1, f1) + lowA,
                      new Vector2(va, 0.3f), new Vector2(vb, 0.3f), new Vector2(vb, 0.45f), new Vector2(va, 0.45f));
            }
            // (its vertices are a gated writer's: the gate's record holds no line piece for it)
            ConCover(conV);
            barWedges++; BarWedgesAll++;
            return true;
        }
    }
}
