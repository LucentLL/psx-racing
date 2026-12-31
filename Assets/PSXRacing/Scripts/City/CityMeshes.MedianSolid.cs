using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  MEDIANS AS ONE CLOSED SOLID (MEDIANS-1222). The owner's slides 20 and 21 of PC136, North Tryon Street at Atando Avenue: "a great
    //  example of failed medians, chunks of ground missing, dashed white line, grass appearing in road".
    //
    //  THE CAUSE. The strip between two carriageways had no owner. Each carriageway laid its own half of the island by a ray per section
    //  (CurbMedian), each junction laid a grass or concrete sheet round its own fan (NoseSheet), a third pass paved the gap before the stop
    //  bar section by section where its ray happened to land (DotPaveSection), and every side fell back to an open-country verge wherever one
    //  of them gave up. The two halves of one island stopped at different stations (one half's nose beside the other's hole), the sheets
    //  overlapped the asphalt or fell short of it, and at every side street the island broke because the junction's slab stopped the ray.
    //
    //  THE RULE HERE. The strip is read ONCE, as drawn: along the pair, a station every metre, the line across is cut with every ribbon and
    //  every junction slab drawn there; what is left between the two carriageways' pavement is the median. One owner (one carriageway of the
    //  pair) lays all of it:
    //    ISLAND  one solid from opening to opening: a kerb all round, its ends rounded, one top from kerb to kerb (concrete where narrow or
    //            beside a turn lane, a planted bed, or grass), nothing else in it;
    //    OPEN    where a road, a track or a junction's slab lies in the strip, up to the stop bar and the crosswalk, and where the strip is
    //            too narrow for an island (under 1.2 m): the junction's asphalt, from one carriageway's edge to the other's, cut to the
    //            pavement already there and lapped under it.
    //  Everything another builder laid in the strip is cut out first (SpClearBucket's mask), so nothing is left over on the asphalt.
    //  Strips over MsMaxM wide keep the builders they had (CurbMedian's flat grass), as do decks, ramps and the refuge pairs.
    //  PSX_CITY_MEDIANSOLID=1 (baked; OFF: every builder as before, the tiles identical).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool MedianSolidOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MEDIANSOLID") != "0";
        /// <summary>The widest strip taken, the narrowest island, the shortest island, a gap in an island this short is closed.</summary>
        public const float MsMaxM = 24f, MsMinM = 1.2f, MsMinRunM = 5f, MsFillM = 3f;
        /// <summary>A step in the pavement's edge is rounded off at this slope; the sheet laps this far under the pavement, this far down.</summary>
        const float MsSlope = 0.35f, MsLapM = 0.08f, MsDropM = 0.012f;
        /// <summary>An island ends this far from a track's centre line; read this far past the tile; the largest nose radius.</summary>
        const float MsRailM = 3.0f, MsReadM = 80f, MsNoseM = 3f;
        /// <summary>A median this wide keeps its island beside the crosswalk, up to where the crossing road's corner has come in this far.</summary>
        internal const float MsWideM = 8f; const float MsCornerM = 0.4f;
        static bool MsMeets(MsRun R, int j) => R.meet != null && j >= 0 && j < R.n && R.meet[j];
        const byte MsNone = 0, MsIsland = 1, MsOpen = 2, MsShut = 3;

        /// <summary>Tools: a median this wide between these two is a fast road's flat grass, with no kerb.</summary>
        public static bool MedianFlatFor(CityMap map, CityMap.Edge e, CityMap.Edge tw, float w) => FastMedianFlatOn && w >= MedianConcreteMaxW && MedianFast(map, e) && MedianFast(map, tw);
        public static int MsIslands, MsNoses, MsSheetTris, MsSolidTris; public static float MsIslandM, MsOpenM; public static double MsMs;
        /// <summary>Tools: every station read, as text (null: off).</summary>
        public static System.Action<string> MsTrace = MsTraceTo(System.Environment.GetEnvironmentVariable("PSX_MS_TRACE"));

        // ------------------------------------------------------------------ the carriageways as chains
        sealed class MsChain { public bool loop; public int id; public int[] e; public float[] s0; public float len; public List<Vector2> open; public object openFor; }
        static CityMap msMap; static MsChain[] msOf; static float[] msAt;

        /// <summary>A big arterial (class 4) has an island by a rule of its own, TrunkIsland, but <see cref="DividerAt"/> gives that answer only once the dividers' plan
        /// is made, and the approach strips (PC143) ask for the chains before it. Without this the list held none of them and Albemarle Road, Brookshire Boulevard, Billy Graham,
        /// Johnston and University City Boulevard fell back to the old builder: grass in the turning path at a median's end.</summary>
        static bool MsTrunk(CityMap.Edge e) => divEdges == null && DividersOn && TrunkIsland(e) && !e.bridge && !e.tunnel && LineModel.RefugeOf(e.index) == null;
        /// <summary>A carriageway with a median of this pass: CurbMedian's own, and the refuge pairs (a short island between two split nodes).</summary>
        static bool MsClass(CityMap.Edge e) => CurbMedianClass(e) || MsTrunk(e) || (LineModel.RefugeOf(e.index) != null && e.oneway && !e.link && !e.bridge && !e.tunnel && e.cls <= 4 && e.a != e.b && !string.IsNullOrEmpty(e.name));

        /// <summary>A small one-way loop round a green (the end of a court): its island is the loop's own inner outline, no strip between two
        /// carriageways.</summary>
        const float MsLoopMaxM = 220f;
        static float MsTurned(CityMap map, MsChain c)
        {
            float sum = 0f; Vector2 last = default; for (float S = 0f; S <= c.len; S += 2f) { var e = MsEdgeAt(map, c, S, out float s); var t = e.TangentAt(s); if (S > 0f) sum += Mathf.Atan2(Cross2(last, t), Vector2.Dot(last, t)); last = t; } return sum;
        }

        static void MsChains(CityMap map)
        {
            if (msMap == map) return;
            int n = map.edges.Length; msOf = new MsChain[n]; msAt = new float[n]; var next = new int[n]; var prev = new int[n];
            for (int i = 0; i < n; i++) next[i] = prev[i] = -1;
            for (int i = 0; i < n; i++)
            {
                var e = map.edges[i]; if (!MsClass(e)) continue; var o = MedianOnward(map, e, e.b);
                if (o != null && o.index != i && MsClass(o) && prev[o.index] < 0) { next[i] = o.index; prev[o.index] = i; }
            }
            for (int pass = 0; pass < 2; pass++)   // (1) what a ring leaves over
                for (int i = 0; i < n; i++)
                {
                    if (msOf[i] != null || !MsClass(map.edges[i]) || (pass == 0 && prev[i] >= 0)) continue;
                    var c = new MsChain { id = i }; var l = new List<int>(); var s0 = new List<float>(); float s = 0f;
                    for (int k = i; k >= 0 && msOf[k] == null; k = next[k]) { msOf[k] = c; msAt[k] = s; l.Add(k); s0.Add(s); s += map.edges[k].length; }
                    c.e = l.ToArray(); c.s0 = s0.ToArray(); c.len = s; c.loop = s < MsLoopMaxM && map.edges[c.e[0]].a == map.edges[c.e[c.e.Length - 1]].b && MsTurned(map, c) > 3.5f;
                }
            msMap = map;
        }

        static CityMap.Edge MsEdgeAt(CityMap map, MsChain c, float S, out float s)
        {
            int lo = 0, hi = c.e.Length - 1; while (lo < hi) { int m = (lo + hi + 1) >> 1; if (c.s0[m] <= S) lo = m; else hi = m - 1; }
            var e = map.edges[c.e[lo]]; s = Mathf.Clamp(S - c.s0[lo], 0f, e.length); return e;
        }

        /// <summary>Where the chain's island must be open for a junction: its arc ranges (x from, y to). A node where a road leaves on the
        /// median side, or where the carriageway itself ends at a junction: the ribbon's trim there, the crosswalk and the stop bar.</summary>
        static List<Vector2> MsOpens(CityMap map, Trims trims, MsChain c)
        {
            if (c.open != null && ReferenceEquals(c.openFor, trims)) return c.open;
            var l = new List<Vector2>(); int n = c.e.Length;
            for (int k = 0; k <= n; k++)
            {
                var before = k > 0 ? map.edges[c.e[k - 1]] : null; var after = k < n ? map.edges[c.e[k]] : null; int node = after != null ? after.a : before.b; float S = after != null ? c.s0[k] : c.len; var ne = map.nodeEdges[node];
                bool end = before == null || after == null, opens = (before != null && MedianNodeOpens(map, before, node)) || (after != null && MedianNodeOpens(map, after, node));
                if (!opens && !(end && ne != null && ne.Count >= 3))
                {
                    if (end) { var x = before ?? after; if (SplitNode(map, x, node) && !NoseShaped(node)) l.Add(new Vector2(S - (before != null ? CurbMedianSplitSetbackM : 0f), S + (after != null ? CurbMedianSplitSetbackM : 0f))); }
                    continue;
                }
                float b = 0f, a = 0f;
                if (before != null) b = NoseOnSlab(map, trims, before, node, out float nb) ? nb : SpMedianEnd(map, trims, before, false, MsNoseBack(map, trims, before, node));
                if (after != null) a = NoseOnSlab(map, trims, after, node, out float na) ? na : SpMedianEnd(map, trims, after, true, MsNoseBack(map, trims, after, node));
                l.Add(new Vector2(S - b, S + a));
            }
            c.open = l; c.openFor = trims; return l;
        }
        static bool MsInOpen(List<Vector2> l, float S) { foreach (var r in l) if (S > r.x && S < r.y) return true; return false; }

        // ------------------------------------------------------------------ the drawn pavement
        struct MsPiece { public Vector3 a, b, c, d; public int n, own; public float x0, z0, x1, z1; public byte outer; }
        static List<MsPiece> msPieces = new List<MsPiece>(2048); static Dictionary<long, List<int>> msGrid = new Dictionary<long, List<int>>();
        static HashSet<int> msHaveE = new HashSet<int>(), msHaveN = new HashSet<int>(), msCand = new HashSet<int>();

        static void MsAddPiece(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int n, int own)
        {
            var p = new MsPiece { a = a, b = b, c = c, d = d, n = n, own = own, outer = 255 };
            p.x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)); p.x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x)); p.z0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)); p.z1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
            if (n == 4) { p.x0 = Mathf.Min(p.x0, d.x); p.x1 = Mathf.Max(p.x1, d.x); p.z0 = Mathf.Min(p.z0, d.z); p.z1 = Mathf.Max(p.z1, d.z); }
            int id = msPieces.Count; msPieces.Add(p);
            for (int cx = Mathf.FloorToInt(p.x0 / LCell); cx <= Mathf.FloorToInt(p.x1 / LCell); cx++) for (int cz = Mathf.FloorToInt(p.z0 / LCell); cz <= Mathf.FloorToInt(p.z1 / LCell); cz++)
                { long k = LKey(cx, cz); if (!msGrid.TryGetValue(k, out var l)) msGrid[k] = l = new List<int>(16); l.Add(id); }
        }
        static float MsArea(Vector3 a, Vector3 b, Vector3 c) => 0.5f * ((b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z));

        /// <summary>Every ribbon and junction slab drawn within reach of the box, into the grid (each once a tile).</summary>
        static void MsGather(CityMap map, Trims trims, Vector2 lo, Vector2 hi)
        {
            GatherNear(map, lo, hi, 2f); GatherPavement(map, trims);
            for (int q = 0; q < nearEdges.Count; q++)
            {
                int ei = nearEdges[q]; if (!msHaveE.Add(ei)) continue; var ol = OutlineOf(map, trims, ei); if (ol.L == null) continue;
                for (int i = 1; i < ol.L.Length; i++)
                {
                    if (ol.deck[i]) continue; Vector3 a = ol.L[i - 1], b = ol.L[i], c = ol.R[i], d = ol.R[i - 1]; float a1 = MsArea(a, b, c), a2 = MsArea(a, c, d); if (Mathf.Abs(a1) + Mathf.Abs(a2) < 1e-4f) continue;
                    // (a section folded over another on a tight bend: its two triangles)
                    if (a1 > 0f && a2 > 0f) MsAddPiece(a, b, c, d, 4, ei); else if (a1 < 0f && a2 < 0f) MsAddPiece(d, c, b, a, 4, ei);
                    else { if (Mathf.Abs(a1) > 1e-4f) { if (a1 > 0f) MsAddPiece(a, b, c, c, 3, ei); else MsAddPiece(c, b, a, a, 3, ei); } if (Mathf.Abs(a2) > 1e-4f) { if (a2 > 0f) MsAddPiece(a, c, d, d, 3, ei); else MsAddPiece(d, c, a, a, 3, ei); } }
                }
            }
            foreach (int n in nearFans)
            {
                if (MsPatchOn && SpPatchNode(trims, n)) continue; if (!msHaveN.Add(n)) continue; var t = fanPolys[n].tris;
                for (int i = 0; i + 2 < t.Length; i += 3) { float ar = MsArea(t[i], t[i + 1], t[i + 2]); if (Mathf.Abs(ar) < 1e-4f) continue; if (ar > 0f) MsAddPiece(t[i], t[i + 1], t[i + 2], t[i + 2], 3, -1 - n); else MsAddPiece(t[i + 2], t[i + 1], t[i], t[i], 3, -1 - n); }
            }
            if (MsPatchOn && SurveyPatchOn) MsGatherPatches(map, trims);
        }
        static readonly bool MsPatchOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MSPATCH") != "0";
        /// <summary>(ROADSALL) A survey patch by its own triangles. A divided road's end is a mitre without a fan (trims.patch false), so its patch was
        /// not known here: the asphalt round the median's nose was laid over it, up to 14 cm high, and hid its lines (n8656, n8734).</summary>
        static void MsGatherPatches(CityMap map, Trims trims)
        {
            for (int q = 0; q < nearEdges.Count; q++) for (int end = 0; end < 2; end++)
            {
                var e = map.edges[nearEdges[q]]; int n = end == 0 ? e.a : e.b; if (!SpPatchNode(trims, n)) continue; var js = JunctionSurfaces.AtNode(n); int own = js.ownerNode; if (!msHaveN.Add(-2 - own)) continue; var r = js.res; if (r.fillVerts == null) continue;
                Vector3 V(int i) => new Vector3(r.fillVerts[i].x + js.origin.x, r.fillY[i], r.fillVerts[i].y + js.origin.y);
                for (int i = 0; i + 2 < r.tris.Count; i += 3) { Vector3 a = V(r.tris[i]), b = V(r.tris[i + 1]), c = V(r.tris[i + 2]); float ar = MsArea(a, b, c); if (Mathf.Abs(ar) < 1e-4f) continue; if (ar > 0f) MsAddPiece(a, b, c, c, 3, -1 - own); else MsAddPiece(c, b, a, a, 3, -1 - own); }
            }
        }
        static void MsNear(float x0, float z0, float x1, float z1)
        {
            msCand.Clear();
            for (int cx = Mathf.FloorToInt(x0 / LCell); cx <= Mathf.FloorToInt(x1 / LCell); cx++) for (int cz = Mathf.FloorToInt(z0 / LCell); cz <= Mathf.FloorToInt(z1 / LCell); cz++)
                if (msGrid.TryGetValue(LKey(cx, cz), out var l)) foreach (int i in l) { var p = msPieces[i]; if (p.x1 >= x0 && p.x0 <= x1 && p.z1 >= z0 && p.z0 <= z1) msCand.Add(i); }
        }
        static Vector3 MsCorner(in MsPiece p, int i) => i == 0 ? p.a : i == 1 ? p.b : i == 2 ? p.c : p.d;
        static bool MsOn(Vector2 q, float y, int skip)
        {
            MsNear(q.x, q.y, q.x, q.y);
            foreach (int i in msCand)
            {
                if (i == skip) continue; var p = msPieces[i]; if (Mathf.Abs(p.a.y - y) > 1.5f) continue; bool on = true;
                for (int k = 0; k < p.n && on; k++) { var a = MsCorner(p, k); var b = MsCorner(p, (k + 1) % p.n); on = (b.x - a.x) * (q.y - a.z) - (q.x - a.x) * (b.z - a.z) >= -1e-4f; }
                if (on) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ the stations
        struct MsIv { public float d0, y0, d1, y1; public int own; }
        static readonly List<MsIv> msIv = new List<MsIv>(32);
        /// <summary>The line from P along N cut with the drawn pavement at its level: the stretches of it on pavement, sorted.</summary>
        static void MsCut(Vector2 P, Vector2 N, float D, float yP, float yQ)
        {
            // (from 10 m behind either mapped line: a carriageway's pavement can lie wholly to one side of it)
            msIv.Clear(); var A0 = P - N * 10f; var Q = P + N * (D + 10f); MsNear(Mathf.Min(A0.x, Q.x), Mathf.Min(A0.y, Q.y), Mathf.Max(A0.x, Q.x), Mathf.Max(A0.y, Q.y));
            foreach (int id in msCand)
            {
                var p = msPieces[id]; float d0 = float.MaxValue, d1 = float.MinValue, y0 = 0f, y1 = 0f;
                for (int k = 0; k < p.n; k++)
                {
                    var a = MsCorner(p, k); var b = MsCorner(p, (k + 1) % p.n); float ca = N.x * (a.z - P.y) - N.y * (a.x - P.x), cb = N.x * (b.z - P.y) - N.y * (b.x - P.x);
                    if ((ca > 0f) == (cb > 0f) && ca != 0f && cb != 0f) continue; float t = Mathf.Abs(ca - cb) < 1e-9f ? 0f : ca / (ca - cb); float x = Mathf.Lerp(a.x, b.x, t), z = Mathf.Lerp(a.z, b.z, t), y = Mathf.Lerp(a.y, b.y, t), d = (x - P.x) * N.x + (z - P.y) * N.y;
                    if (d < d0) { d0 = d; y0 = y; } if (d > d1) { d1 = d; y1 = y; }
                }
                if (d1 - d0 < 1e-3f) continue; float lvl = Mathf.Lerp(yP, yQ, Mathf.Clamp01(0.5f * (d0 + d1) / D)); if (Mathf.Abs(0.5f * (y0 + y1) - lvl) > 1f) continue;
                msIv.Add(new MsIv { d0 = d0, y0 = y0, d1 = d1, y1 = y1, own = p.own });
            }
            msIv.Sort((a, b) => a.d0 != b.d0 ? a.d0.CompareTo(b.d0) : a.d1.CompareTo(b.d1));
        }

        sealed class MsRun
        {
            public List<Vector3[]> gores; public List<int> goreE;   // (the wedge in front of the node a divided street parts at: MsSplitGore)
            public MsChain c; public int i0, n; public float[] S, s, D, yP, yQ, ra, rb, ya, yb, eA, eB, k, ts; public Vector2[] P, N; public int[] e, tw, fan, own; public byte[] st, top; public bool[] wide, keep, meet, seam; public byte[] joint; public bool sub;   // (meet: here the junction's own corner builders lay the land: MsRead)
             public int inner; public bool[] fill; public List<Vector3[]> wings; public List<int> wingE; public List<SwEnd> swEnds, goreEnd, wingEnd;   // (fill: CityMeshes.SplitWedge.cs; inner: which side is a track's bed, 1 = A, 2 = B)
            public byte[] pk, pd, track; public float[] pa, pb;   // (the median plan's word: CityMeshes.MedianPlan.cs)
            public float[] t0, t1, h0, h1; public bool[] bed; public List<MsCap> caps;   // a track's bed in it: from t0 to t1, the stone's top at either side
            public Vector2 A(int i) => P[i] + N[i] * eA[i]; public Vector2 B(int i) => P[i] + N[i] * eB[i];
            public float Y(int i, float d) => rb[i] - ra[i] > 0.01f ? Mathf.LerpUnclamped(ya[i], yb[i], Mathf.Clamp((d - ra[i]) / (rb[i] - ra[i]), -0.5f, 1.5f)) : ya[i];
            public Vector3 V(int i, float d, float up) { var p = P[i] + N[i] * d; return new Vector3(p.x, Y(i, d) + up, p.y); }
        }
        /// <summary>The end of an island its own carriageway turns round: the pavement's inner edge from the island's last station to the same place on
        /// the way back: the kerb's foot, the way in from it, metres along.</summary>
        sealed class MsCap { public bool closed; public List<Vector3[]> gore; public int e; public int at; public Vector3[] p; public Vector2[] n; public float[] S; public Vector3 mid; public byte top; }
        /// <summary>Round which bends: the longest way about (metres), as many stations.</summary>
        const float MsCapMaxM = 90f;
        static void MsRoundEnds(CityMap map, Trims trims, MsRun R)
        {
            var c = R.c; List<Vector2> own = null;
            for (int i = 1; i < R.n; i++)
            {
                // (the island stands before the bend: the way back is the longer way along)
                if (R.st[i - 1] != MsIsland || R.st[i] != MsNone || R.wide[i] || R.tw[i - 1] < 0 || msOf[R.tw[i - 1]] != c) continue; float S0 = R.S[i - 1], S1 = msAt[R.tw[i - 1]] + R.ts[i - 1]; if (S1 < S0 + 2f || S1 > S0 + MsCapMaxM) continue;
                own ??= MsOpens(map, trims, c); bool open = false; foreach (var r in own) open |= r.x < S1 && r.y > S0; if (open) continue;
                int n = Mathf.Max(4, Mathf.CeilToInt((S1 - S0) / 1.5f)); var cap = new MsCap { at = i - 1, p = new Vector3[n + 1], n = new Vector2[n + 1], S = new float[n + 1], top = R.top[i - 1] }; var mid = Vector3.zero; float yA = 0f, yB = 0f; bool ok = true; var A = R.V(i - 1, R.eA[i - 1], 0f); var B = R.V(i - 1, R.eB[i - 1], 0f);
                for (int k = 0; k <= n && ok; k++)
                {
                    float S = Mathf.Lerp(S0, S1, k / (float)n); var e = MsEdgeAt(map, c, S, out float s); if (e.ElevatedAt(s)) { ok = false; break; } var ea = MsEdgeAt(map, c, Mathf.Max(0f, S - 1.5f), out float sa); var eb = MsEdgeAt(map, c, Mathf.Min(c.len, S + 1.5f), out float sb); var T = (eb.PointAt(sb) - ea.PointAt(sa)).normalized;
                    LineModel.Extents(e, s, out _, out float ep); var N = new Vector2(-T.y, T.x); var q = e.PointAt(s) + N * (ep + MsKeepBack(map, e.index)); float y = e.YAt(s) + MtDy(map, trims, e, s, 1f); if (k == 0) yA = A.y - y; if (k == n) yB = B.y - y; cap.p[k] = new Vector3(q.x, y, q.y); cap.n[k] = N; cap.S[k] = S;
                }
                if (!ok) continue; cap.p[0] = new Vector3(A.x, A.y - yA, A.z); cap.p[n] = new Vector3(B.x, B.y - yB, B.z); for (int k = 0; k <= n; k++) { cap.p[k].y += Mathf.Lerp(yA, yB, k / (float)n) - RoadsideRules.EdgeDropM; mid += cap.p[k] / (n + 1); }
                // every piece of the fan the same way round (the bend is one bend), and no kerb folded on itself
                float sgn = 0f; for (int k = 0; k < n && ok; k++) { float a = MsArea(mid, cap.p[k], cap.p[k + 1]); if (Mathf.Abs(a) < 1e-3f) continue; if (sgn == 0f) sgn = Mathf.Sign(a); else if (Mathf.Sign(a) != sgn) ok = false; if (new Vector2(mid.x - cap.p[k].x, mid.z - cap.p[k].z).magnitude < 0.8f) ok = false; }
                if (!ok) continue; cap.mid = mid; (R.caps ??= new List<MsCap>()).Add(cap);
            }
        }
        const float MsGoreM = 16f, MsBankM = 0.8f;
        /// <summary>
        /// THE WEDGE BEFORE THE FORK IS PAVEMENT. Where a street parts into its two carriageways at a wide angle the island ends short of the node
        /// (its opening), and the last metres have no twin across: a triangle of grass was left between the island's nose and the junction. It is
        /// paved from the last row of the opening to where the two inner edges meet.
        /// </summary>
        static void MsSplitGore(CityMap map, MsRun R, int d)
        {
            if (SplitWedgeOn) { SwGore(map, R, d); return; }   // (PC145) from outer edge to outer edge, behind an island too: CityMeshes.SplitWedge.cs
            for (int i = 0; i < R.n; i++)
            {
                if (R.st[i] != MsOpen || R.tw[i] < 0 || (i + d >= 0 && i + d < R.n && R.st[i + d] != MsNone)) continue; var e = map.edges[R.e[i]]; var w = map.edges[R.tw[i]]; if (e.index == w.index) continue;
                float se = d > 0 ? e.length - R.s[i] : R.s[i]; int node = d > 0 ? e.b : e.a; if (se > MsGoreM || se < 0.5f) continue; bool wA = w.a == node; if (!wA && w.b != node) continue; float sw = wA ? R.ts[i] : w.length - R.ts[i]; if (sw > MsGoreM || sw < 0.5f) continue;
                Vector3 Edge(CityMap.Edge q, float back, bool atA) { float s = Mathf.Clamp(atA ? back : q.length - back, 0f, q.length); var T = q.TangentAt(s); LineModel.Extents(q, s, out _, out float ep); var v = q.PointAt(s) + new Vector2(-T.y, T.x) * (ep - 1.2f); return new Vector3(v.x, q.YAt(s) + MtDy(map, surfTrims, q, s, 1f) - RoadsideRules.EdgeDropM, v.y); }
                const int K = 8; Vector3 a0 = R.V(i, R.ra[i], 0f), b0 = R.V(i, R.rb[i], 0f); a0.y -= RoadsideRules.EdgeDropM; b0.y -= RoadsideRules.EdgeDropM; { var x = new Vector3(R.N[i].x, 0f, R.N[i].y); a0 -= x * 1.2f; b0 += x * 1.2f; } var ab = new Vector2(b0.x - a0.x, b0.z - a0.z);
                for (int k = 1; k <= K; k++)
                {
                    float f = 1f - k / (float)K; Vector3 a1 = Edge(e, se * f, d < 0), b1 = Edge(w, sw * f, wA); var g = new Vector2(b1.x - a1.x, b1.z - a1.z); bool shut = Vector2.Dot(g, ab) <= 0.02f * ab.sqrMagnitude; if (shut)
                    {
                        // (to where the two edges cross)
                        Vector2 u = new Vector2(a1.x - a0.x, a1.z - a0.z), v = new Vector2(b1.x - b0.x, b1.z - b0.z), w0 = new Vector2(b0.x - a0.x, b0.z - a0.z); float den = Cross2(u, v), t = Mathf.Abs(den) > 1e-4f ? Mathf.Clamp(Cross2(w0, v) / den, 0f, 1.5f) : 0.5f; a1 = b1 = a0 + (a1 - a0) * t;
                    }
                    (R.gores ??= new List<Vector3[]>()).Add(new[] { a0, b0, b1, a1 }); (R.goreE ??= new List<int>()).Add(R.e[i]); if (shut) break; a0 = a1; b0 = b1;
                }
                // (and whatever a rounded corner of the junction's outline leaves out before the node itself)
                { var cn = map.nodes[node]; float yn = 0.5f * (a0.y + b0.y); R.gores.Add(new[] { R.V(i, R.ra[i], -RoadsideRules.EdgeDropM), R.V(i, R.rb[i], -RoadsideRules.EdgeDropM), new Vector3(cn.x, yn, cn.y), new Vector3(cn.x, yn, cn.y) }); R.goreE.Add(R.e[i]); }
            }
        }
        static void MsLoop(CityMap map, Trims trims, MsChain c)
        {
            var own = MsOpens(map, trims, c); int n = Mathf.Max(8, Mathf.CeilToInt(c.len / 1.5f)); var p = new Vector3[n + 1]; var N = new Vector2[n + 1]; int a = 0, b = n;
            for (int k = 0; k <= n; k++)
            {
                float S = c.len * k / n; var e = MsEdgeAt(map, c, S, out float s); if (e.ElevatedAt(s)) return; var ea = MsEdgeAt(map, c, Mathf.Max(0f, S - 1.5f), out float sa); var eb = MsEdgeAt(map, c, Mathf.Min(c.len, S + 1.5f), out float sb); var T = (eb.PointAt(sb) - ea.PointAt(sa)).normalized;
                LineModel.Extents(e, s, out _, out float ep); N[k] = new Vector2(-T.y, T.x); var q = e.PointAt(s) + N[k] * ep; p[k] = new Vector3(q.x, e.YAt(s) + MtDy(map, trims, e, s, 1f) - RoadsideRules.EdgeDropM, q.y);
            }
            while (a < b && MsInOpen(own, c.len * a / n)) a++; while (b > a && MsInOpen(own, c.len * b / n)) b--;
            // in from the mouth until the island is wide enough there, and the way across faces out of it
            float Across(int i, int j, out bool faces) { var v = p[i] - p[j]; float w = new Vector2(v.x, v.z).magnitude; faces = Vector2.Dot(N[i], new Vector2(-v.x, -v.z)) > 0f && Vector2.Dot(N[j], new Vector2(v.x, v.z)) > 0f; return w; }
            while (b - a > 6 && !(Across(a, b, out bool f) >= MsMinM && f)) { a++; b--; } if (b - a < 6) return;
            for (int k = a; k <= b; k++) if (MsOpenAt(map, p[k], N[k], c)) return;   // (a road inside the green: not a plain island)
            int m = b - a; var cap = new MsCap { at = -1, p = new Vector3[m + 1], n = new Vector2[m + 1], S = new float[m + 1], top = MedianTopGrass, closed = true }; var mid = Vector3.zero; for (int k = 0; k <= m; k++) { cap.p[k] = p[a + k]; cap.n[k] = N[a + k]; cap.S[k] = c.len * (a + k) / n; mid += cap.p[k] / (m + 1); }
            for (int k = 0; k <= m; k++) if (MsArea(mid, cap.p[k], cap.p[(k + 1) % (m + 1)]) < 1e-3f) return;
            float area = 0f; for (int k = 0; k <= m; k++) area += MsArea(mid, cap.p[k], cap.p[(k + 1) % (m + 1)]); if (area > 1500f) return;   // (a park, not an island)
            // the wedge out to the mouth is pavement
            { Vector2 lo = new Vector2(p[0].x, p[0].z), hi = lo; foreach (var v in p) { lo = Vector2.Min(lo, new Vector2(v.x, v.z)); hi = Vector2.Max(hi, new Vector2(v.x, v.z)); } MsGather(map, trims, lo - Vector2.one * 2f, hi + Vector2.one * 2f); }
            var gore = new List<Vector3[]>(); for (int k = 1; a - k >= 0 || b + k <= n; k++) gore.Add(new[] { p[Mathf.Max(0, a - k)], p[Mathf.Max(0, a - k + 1)], p[Mathf.Min(n, b + k - 1)], p[Mathf.Min(n, b + k)] });
            // (all round: where a street joins the loop its junction's outline runs round a corner and leaves a sliver before the island)
            for (int k = a; k < b; k++) { Vector3 U(int j) => p[j] - new Vector3(N[j].x, 0f, N[j].y) * 1.2f; gore.Add(new[] { U(k), p[k], p[k + 1], U(k + 1) }); }
            // (and the point beyond, where the two ends' edges would meet at the node)
            {
                var P = new Vector2(p[0].x, p[0].z); var Q = new Vector2(p[n].x, p[n].z); var u = new Vector2(-N[0].y, N[0].x); var v = new Vector2(N[n].y, -N[n].x); float den = Cross2(u, v);
                if (Mathf.Abs(den) > 0.1f) { float s = Cross2(Q - P, v) / den, r = Cross2(Q - P, u) / den; if (s > 0f && r > 0f && s < 9f && r < 9f) { var X = P + u * s; gore.Add(new[] { p[0], p[0], p[n], new Vector3(X.x, 0.5f * (p[0].y + p[n].y), X.y) }); } }
                var e0 = map.edges[c.e[0]]; var c0 = e0.PointAt(0f); gore.Add(new[] { p[0] - new Vector3(N[0].x, 0f, N[0].y), p[0], p[n], p[n] - new Vector3(N[n].x, 0f, N[n].y) }); gore.Add(new[] { p[0], p[0], p[n], new Vector3(c0.x, e0.YAt(0f) - RoadsideRules.EdgeDropM, c0.y) });
            }
            if (MsTrace != null) MsTrace(string.Format(System.Globalization.CultureInfo.InvariantCulture, "c{0} loop {1:0.0} m, a {2} b {3} n {4}, p0 {5} pn {6} pa {7} pb {8}, {9} pieces of its mouth, the last to {10}", c.id, c.len, a, b, n, p[0], p[n], p[a], p[b], gore.Count, gore[gore.Count - 1][3]));
            cap.mid = mid; cap.gore = gore; cap.e = c.e[0]; msRuns.Add(new MsRun { c = c, n = 0, k = new[] { 1f }, S = new float[0], st = new byte[0], caps = new List<MsCap> { cap } });
        }
        /// <summary>Does another road's pavement lie just inside a loop's edge?</summary>
        static bool MsOpenAt(CityMap map, Vector3 p, Vector2 N, MsChain c)
        {
            var q = new Vector2(p.x, p.z) + N * 0.6f; msSegs2.Clear(); map.EdgeSegsInRect(q - Vector2.one * 14f, q + Vector2.one * 14f, msSegs2);
            foreach (int pk in msSegs2)
            {
                var o = map.edges[pk >> 12]; int k = pk & 0xFFF; if (msOf[o.index] == c || o.tunnel || k + 1 >= o.pts.Length) continue; Vector2 a = o.pts[k], ab = o.pts[k + 1] - a; float l2 = ab.sqrMagnitude; if (l2 < 1e-6f) continue; float u = Vector2.Dot(q - a, ab) / l2; if (u < 0f || u > 1f) continue; float s = o.s[k] + (o.s[k + 1] - o.s[k]) * u, d = Cross2(ab, q - a) / Mathf.Sqrt(l2);
                LineModel.Extents(o, s, out float em, out float ep); if (d < ep && d > -em && Mathf.Abs(o.YAt(s) - p.y) < 3f) return true;
            }
            return false;
        }
        static bool MsCapped(MsRun R, int b) { if (R.caps == null) return false; foreach (var q in R.caps) if (q.at == b) return true; return false; }
        static void MsLayCap(MsRun R, MsCap q, Vector3 o, Bucket sheet, Vector2 min, Vector2 max)
        {
            int n = q.p.Length - 1; float k0 = q.closed ? 1f : R.k[q.at]; bool kerb = k0 > 0f; var tb = MedianTopBucket(q.top); var p1 = new Vector3[n + 1]; var p2 = new Vector3[n + 1]; float topUp = kerb ? Mathf.Lerp(0f, CurbH + RoadsideRules.EdgeDropM, k0) : 0f; var mid = q.mid; mid.y += topUp;
            // (the ends as the straight island's last row has them: square across it)
            for (int k = 0; k <= n; k++) { var N = q.closed ? MsCapIn(q, k) : k == 0 ? R.N[q.at] : k == n ? -R.N[q.at] : q.n[k]; p1[k] = q.p[k] + new Vector3(N.x * CurbFaceOut, Mathf.Lerp(0f, CurbFaceH + RoadsideRules.EdgeDropM, k0), N.y * CurbFaceOut); p2[k] = q.p[k] + new Vector3(N.x * CurbNoseOut, topUp, N.y * CurbNoseOut); }
            for (int k = 0; k <= n; k++)
            {
                // (the last triangle: the straight across to the island)
                int m = k == n ? 0 : k + 1; Vector3 a = kerb ? p2[k] : q.p[k], b = kerb ? p2[m] : q.p[m]; var g = (a + b + mid) / 3f; if (g.x < min.x || g.x >= max.x || g.z < min.y || g.z >= max.y) continue;
                if (MsArea(a, b, mid) >= 0f) tb.Tri(a - o, b - o, mid - o, MedianTopUV(q.top, a.x, a.z), MedianTopUV(q.top, b.x, b.z), MedianTopUV(q.top, mid.x, mid.z)); else tb.Tri(b - o, a - o, mid - o, MedianTopUV(q.top, b.x, b.z), MedianTopUV(q.top, a.x, a.z), MedianTopUV(q.top, mid.x, mid.z)); if (k == n && !q.closed) continue; MsSolidTris += 11;
                Vector3 sa = q.p[k] - new Vector3(q.n[k].x * 0.10f, 0.025f, q.n[k].y * 0.10f), sb = q.p[m] - new Vector3(q.n[m].x * 0.10f, 0.025f, q.n[m].y * 0.10f); sheet.Up(sa - o, sb - o, q.p[m] - o, q.p[k] - o, new Vector2(sa.x / 12f, sa.z / 12f), new Vector2(sb.x / 12f, sb.z / 12f), new Vector2(q.p[m].x / 12f, q.p[m].z / 12f), new Vector2(q.p[k].x / 12f, q.p[k].z / 12f));
                if (kerb) MsKerb(q.p[k], p1[k], p2[k], q.p[m], p1[m], p2[m], q.S[k] / WalkTexM, k == n ? (q.S[k] + Vector3.Distance(q.p[k], q.p[m])) / WalkTexM : q.S[m] / WalkTexM, o);
            }
        }
        /// <summary>The way in at a closed outline's corner: between its two sides' own.</summary>
        static Vector2 MsCapIn(MsCap q, int k)
        {
            int n = q.p.Length; Vector3 a = q.p[(k + n - 1) % n], b = q.p[k], c = q.p[(k + 1) % n]; Vector2 u = new Vector2(b.x - a.x, b.z - a.z).normalized, v = new Vector2(c.x - b.x, c.z - b.z).normalized, w = new Vector2(-u.y - v.y, u.x + v.x); float l = w.magnitude; if (l < 0.2f) return new Vector2(-v.y, v.x); w /= l; return w / Mathf.Max(0.5f, Vector2.Dot(w, new Vector2(-v.y, v.x)));
        }
        static List<MsRun> msRuns = new List<MsRun>(); static readonly HashSet<int> msSegs = new HashSet<int>(), msSegs2 = new HashSet<int>();
        static Dictionary<int, List<Vector2>> msMine = new Dictionary<int, List<Vector2>>();
        static List<(Vector2 a, Vector2 b)> msTracks = new List<(Vector2, Vector2)>();
        static bool msSolved;

        // the strips this pass lays (island or opening), for the kerb returns: no corner's kerb stands in one
        static List<Vector3[]> msStrips = new List<Vector3[]>(1024); static Dictionary<long, List<int>> msStripGrid = new Dictionary<long, List<int>>();
        static void MsStrip(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int id = msStrips.Count; msStrips.Add(new[] { a, b, c, d }); float x0 = Mathf.Min(Mathf.Min(a.x, b.x), Mathf.Min(c.x, d.x)), x1 = Mathf.Max(Mathf.Max(a.x, b.x), Mathf.Max(c.x, d.x)), z0 = Mathf.Min(Mathf.Min(a.z, b.z), Mathf.Min(c.z, d.z)), z1 = Mathf.Max(Mathf.Max(a.z, b.z), Mathf.Max(c.z, d.z));
            for (int cx = Mathf.FloorToInt(x0 / LCell); cx <= Mathf.FloorToInt(x1 / LCell); cx++) for (int cz = Mathf.FloorToInt(z0 / LCell); cz <= Mathf.FloorToInt(z1 / LCell); cz++) { long k = LKey(cx, cz); if (!msStripGrid.TryGetValue(k, out var l)) msStripGrid[k] = l = new List<int>(16); l.Add(id); }
        }
        /// <summary>Does the median pass lay the ground at this plan point (near this level)?</summary>
        static bool MsStripAt(Vector2 p, float y)
        {
            if (!MedianSolidOn || !msSolved || !msStripGrid.TryGetValue(LKey(Mathf.FloorToInt(p.x / LCell), Mathf.FloorToInt(p.y / LCell)), out var l)) return false;
            foreach (int i in l)
            {
                var q = msStrips[i]; if (Mathf.Abs(0.25f * (q[0].y + q[1].y + q[2].y + q[3].y) - y) > 1.5f) continue; if (InTri2(p, q[0], q[1], q[2]) || InTri2(p, q[0], q[2], q[3])) return true;
            }
            return false;
        }
        /// <summary>(tile coordinates) Does the median or island pass lay the land behind this stretch of kerb? Then its kerb goes and so does its pan.</summary>
        static bool MsKerbless(Vector3 a, Vector3 b, Vector2 oa, Vector2 ob)
        {
            if (!MedianSolidOn || !msSolved) return false; var o = (oa + ob).normalized * 0.35f; return MsStripAt(new Vector2(0.5f * (a.x + b.x) + tileOrigin.x + o.x, 0.5f * (a.z + b.z) + tileOrigin.z + o.y), 0.5f * (a.y + b.y));
        }
        static bool InTri2(Vector2 p, Vector3 a, Vector3 b, Vector3 c)
        {
            float u = (b.x - a.x) * (p.y - a.z) - (b.z - a.z) * (p.x - a.x), v = (c.x - b.x) * (p.y - b.z) - (c.z - b.z) * (p.x - b.x), w = (a.x - c.x) * (p.y - c.z) - (a.z - c.z) * (p.x - c.x); return (u >= 0f && v >= 0f && w >= 0f) || (u <= 0f && v <= 0f && w <= 0f);
        }

        /// <summary>The asphalt of a strip in front of a junction: the junction's as far as either half beside it still wears it, then the road's own.</summary>
        static Surface MsSeamSurf(CityMap map, Trims trims, MsRun R, int i, Surface fan)
        {
            var a = SpSurfaceAt(map, trims, map.edges[R.e[i]], R.e[i] == R.e[i + 1] ? 0.5f * (R.s[i] + R.s[i + 1]) : R.s[i]); if (a == fan || R.tw[i] < 0) return a;
            return SpSurfaceAt(map, trims, map.edges[R.tw[i]], R.tw[i] == R.tw[i + 1] ? 0.5f * (R.ts[i] + R.ts[i + 1]) : R.ts[i]) == fan ? fan : a;
        }

        /// <summary>Does this pass own the strip beside carriageway e at s (the older builders lay nothing in it)?</summary>
        static bool MsOwns(CityMap.Edge e, float s)
        {
            if (!MedianSolidOn || !msSolved || !msMine.TryGetValue(e.index, out var l)) return false;
            foreach (var r in l) if (s >= r.x - 1.01f && s <= r.y + 1.01f) return true; return false;
        }

        /// <summary>Is the strip beside carriageway e at s a wide median this pass has read (a track along it, or the land at the junction's corner): no asphalt is laid in it for a stop bar or a crosswalk.</summary>
        static bool MsLeaves(CityMap.Edge e, float s)
        {
            if (!MedianSolidOn || !msSolved || !msLeft.TryGetValue(e.index, out var l)) return false; foreach (var r in l) if (s >= r.x - 1.01f && s <= r.y + 1.01f) return true; return false;
        }
        static Dictionary<int, List<Vector2>> msLeft = new Dictionary<int, List<Vector2>>();
        /// <summary>(12-26) A wide median's side has the curb alone along the street (PrepareWalks, "inner"): its width at s, else 0. The corner round the median's nose asks here too, or the curb ends at the junction's row
        /// (University City Boulevard at North Tryon: 200 ft round the end of the railroad median without a curb).</summary>
        static float MsInnerW(CityMap map, CityMap.Edge e, int side, float s)
        {
            if (!MouthPlanOn || !MedianSolidOn || side <= 0 || !e.oneway || WalkSide(map, e, side) || !WalkSide(map, e, -1)) return 0f; s = Mathf.Clamp(s, 0f, e.length);
            return MsLeaves(e, s) && PlannedWalkW(map, e, -1, s) >= CurbOnlyMinM ? CurbOnlyW : 0f;
        }

        /// <summary>Reads every median strip of the tile (TileSteps, before the roads are laid).</summary>
        static void MsSolve(CityMap map, Trims trims, Vector2 min, Vector2 max, bool corners = true)
        {
            msRuns.Clear(); msMine.Clear(); msLeft.Clear(); msPieces.Clear(); foreach (var l in msGrid.Values) l.Clear(); msHaveE.Clear(); msHaveN.Clear(); msSolved = false; msStrips.Clear(); foreach (var l in msStripGrid.Values) l.Clear();
            ciNow.Clear(); ipNow.Clear(); if (!MedianSolidOn || !CurbMedianOn) return;
            var clock = System.Diagnostics.Stopwatch.StartNew(); MsChains(map); msSegs.Clear(); var pad = Vector2.one * 24f; map.EdgeSegsInRect(min - pad, max + pad, msSegs); var win = new Dictionary<int, List<Vector2>>();
            foreach (int pk in msSegs)
            {
                var e = map.edges[pk >> 12]; int si = pk & 0xFFF; var c = msOf[e.index]; if (c == null || si + 1 >= e.pts.Length) continue; Vector2 a = e.pts[si], d = e.pts[si + 1] - a; float t0 = 0f, t1 = 1f; bool hit = true;
                for (int ax = 0; ax < 2 && hit; ax++)
                {
                    float p = ax == 0 ? a.x : a.y, v = ax == 0 ? d.x : d.y, lo = (ax == 0 ? min.x : min.y) - 24f, hi = (ax == 0 ? max.x : max.y) + 24f;
                    if (Mathf.Abs(v) < 1e-6f) { hit = p >= lo && p <= hi; continue; } float u0 = (lo - p) / v, u1 = (hi - p) / v; if (u0 > u1) { var x = u0; u0 = u1; u1 = x; } t0 = Mathf.Max(t0, u0); t1 = Mathf.Min(t1, u1); hit = t0 <= t1;
                }
                if (!hit) continue; float S = msAt[e.index] + e.s[si], L = e.s[si + 1] - e.s[si]; if (!win.TryGetValue(c.id, out var wl)) win[c.id] = wl = new List<Vector2>(); wl.Add(new Vector2(S + L * t0 - MsReadM, S + L * t1 + MsReadM));
            }
            if (win.Count == 0) { IpSolve(map, trims, min, max, corners); if (corners) CiSolve(map, trims, min, max); msSolved = true; return; }
            CityRail.TracksNear(min - Vector2.one * 120f, max + Vector2.one * 120f, msTracks); CityRail.TracksNear(min - Vector2.one * 120f, max + Vector2.one * 120f, msRails, true);
            var ids = new List<int>(win.Keys); ids.Sort();
            foreach (int id in ids)
            {
                var c = msOf[id]; if (c.loop) { if (!RoundaboutOn || !RbInside(map.edges[c.e[0]].PointAt(0.5f * map.edges[c.e[0]].length))) MsLoop(map, trims, c); continue; }   // (GROUND 145: a circle read from the photo has its own middle, CityMeshes.Roundabout.cs)
                var wl = win[id]; wl.Sort((a, b) => a.x.CompareTo(b.x)); float lo = wl[0].x, hi = wl[0].y;
                for (int i = 1; i <= wl.Count; i++) { if (i < wl.Count && wl[i].x <= hi + 2f) { hi = Mathf.Max(hi, wl[i].y); continue; } MsRead(map, trims, c, lo, hi); if (i < wl.Count) { lo = wl[i].x; hi = wl[i].y; } }
            }
            foreach (var R in msRuns)
            {
                for (int i = 0; i + 1 < R.n; i++) if (R.st[i] != MsNone && R.st[i + 1] != MsNone && (R.st[i] != MsShut || R.st[i + 1] != MsShut) && !R.sub) MsStrip(R.V(i, R.ra[i] - 0.05f, 0f), R.V(i, R.rb[i] + 0.05f, 0f), R.V(i + 1, R.rb[i + 1] + 0.05f, 0f), R.V(i + 1, R.ra[i + 1] - 0.05f, 0f));
                if (R.gores != null) foreach (var g in R.gores) MsStrip(g[0], g[1], g[2], g[3]); if (R.caps != null) foreach (var q in R.caps) { for (int k = 0; k < q.p.Length; k++) MsStrip(q.mid, q.p[k], q.p[(k + 1) % q.p.Length], q.p[(k + 1) % q.p.Length]); if (q.gore != null) foreach (var g in q.gore) MsStrip(g[0], g[1], g[2], g[3]); }
            }
            IpSolve(map, trims, min, max, corners); if (corners) CiSolve(map, trims, min, max); msSolved = true; MsMs += clock.Elapsed.TotalMilliseconds;   // (the islands turning lanes cut off: CityMeshes.CornerIslands.cs)
        }

        /// <summary>A carriageway may face itself (a street that turns round a green and comes back, a split's teardrop): this far along it at least.</summary>
        const float MsSelfM = 14f;
        static bool MsTwinAt(CityMap map, MsChain c, float S, CityMap.Edge e, Vector2 P, Vector2 T, Vector2 N, out CityMap.Edge tw, out float sTw, out float D)
        {
            tw = null; sTw = 0f; D = 42f; msSegs2.Clear(); var Q = P + N * D; map.EdgeSegsInRect(Vector2.Min(P, Q) - Vector2.one, Vector2.Max(P, Q) + Vector2.one, msSegs2);
            foreach (int pk in msSegs2)
            {
                var o = map.edges[pk >> 12]; var oc = msOf[o.index]; if (oc == null || (o.name != e.name && !DjOneStreet(o, e))) continue; int k = pk & 0xFFF; if (k + 1 >= o.pts.Length) continue; if (oc == c && (c.loop || Mathf.Abs(msAt[o.index] + o.s[k] - S) < MsSelfM)) continue;
                Vector2 a = o.pts[k], d = o.pts[k + 1] - a; float den = N.x * d.y - N.y * d.x; if (Mathf.Abs(den) < 1e-6f) continue; var ap = a - P; float r = (ap.x * d.y - ap.y * d.x) / den, u = (ap.x * N.y - ap.y * N.x) / den;
                if (r < 0.3f || r >= D || u < -1e-3f || u > 1.001f || Vector2.Dot(d.normalized, T) > -0.6f) continue; D = r; tw = o; sTw = o.s[k] + (o.s[k + 1] - o.s[k]) * Mathf.Clamp01(u);
            }
            return tw != null;
        }

        static void MsRead(CityMap map, Trims trims, MsChain c, float lo, float hi)
        {
            int i0 = Mathf.Max(0, Mathf.FloorToInt(lo)), i1 = Mathf.Min(Mathf.CeilToInt(c.len), Mathf.CeilToInt(hi)), n = i1 - i0 + 1; if (n < 3) return;
            var R = new MsRun { c = c, i0 = i0, n = n, S = new float[n], s = new float[n], D = new float[n], yP = new float[n], yQ = new float[n], ra = new float[n], rb = new float[n], ya = new float[n], yb = new float[n], eA = new float[n], eB = new float[n], k = new float[n], ts = new float[n],
                P = new Vector2[n], N = new Vector2[n], e = new int[n], tw = new int[n], fan = new int[n], own = new int[n], st = new byte[n], top = new byte[n], wide = new bool[n], keep = new bool[n] };
            byte[] r2 = null, swWhy = new byte[n]; List<Vector4>[] gp = null; float[] t0 = null, t1 = null; var own = MsOpens(map, trims, c); bool any = false; var why = MsTrace != null ? new string[n] : null;
            for (int i = 0; i < n; i++)
            {
                float S = R.S[i] = Mathf.Min(i0 + i, c.len); var e = MsEdgeAt(map, c, S, out float s); R.e[i] = e.index; R.s[i] = s; R.tw[i] = -1; R.P[i] = e.PointAt(s);
                var ea = MsEdgeAt(map, c, Mathf.Max(0f, S - 3f), out float sa); var eb = MsEdgeAt(map, c, Mathf.Min(c.len, S + 3f), out float sb); var T = (eb.PointAt(sb) - ea.PointAt(sa)).normalized; R.N[i] = new Vector2(-T.y, T.x);
                if (e.ElevatedAt(s) || !MsTwinAt(map, c, S, e, R.P[i], T, R.N[i], out var tw, out float sTw, out float D)) { if (why != null) why[i] = "no twin"; swWhy[i] = 1; continue; }
                var tc = msOf[tw.index]; if (tc.id < c.id || (tc == c && msAt[tw.index] + sTw < S)) { if (why != null) why[i] = "the twin's"; continue; }   // one owner a pair
                if (tw.ElevatedAt(sTw)) { if (why != null) why[i] = "deck"; continue; } if (RingSplitter(map, e, tw) || RoundaboutOn && RbInside(R.P[i] + R.N[i] * (0.5f * D))) { if (why != null) why[i] = "a ring's splitter island"; continue; }   // (CityMeshes.RingSplit.cs)
                R.tw[i] = tw.index; R.ts[i] = sTw; R.D[i] = D; R.yP[i] = e.YAt(s) + MtDy(map, trims, e, s, 1f); R.yQ[i] = tw.YAt(sTw) + MtDy(map, trims, tw, sTw, 1f); if (Mathf.Abs(R.yP[i] - R.yQ[i]) > 5f) { R.tw[i] = -1; continue; }
                var Q = R.P[i] + R.N[i] * D; if ((i & 7) == 0 || i == 0 || R.tw[i - 1] < 0) { var q0 = R.P[i]; var q1 = R.P[i] + T * 8f; var q2 = Q + T * 8f; MsGather(map, trims, Vector2.Min(Vector2.Min(q0, q1), Vector2.Min(Q, q2)) - Vector2.one * 2f, Vector2.Max(Vector2.Max(q0, q1), Vector2.Max(Q, q2)) + Vector2.one * 2f); }
                LineModel.Extents(e, s, out float em, out float ep); LineModel.Extents(tw, sTw, out float tm, out float tp); float cA = 0.5f * (ep - em), cB = D - 0.5f * (tp - tm);
                MsCut(R.P[i], R.N[i], D, R.yP[i], R.yQ[i]);
                // out of the own carriageway's middle until its pavement ends; back from the twin's middle likewise
                float look = AppStripOn && AsSeamAt(e.index, s, out _, out _) ? 2.5f : 0.3f;   // (a patched junction's pavement can begin beside the mapped lane's middle: Colony Road, 1 m)
                int oa = 0, ob = 0; float ra = float.NaN, ya = 0f; foreach (var v in msIv) { if (float.IsNaN(ra)) { if (v.d0 <= cA + look && v.d1 >= cA - look) { ra = v.d1; ya = v.y1; oa = v.own; } } else if (v.d0 <= ra + 0.06f && v.d1 > ra) { ra = v.d1; ya = v.y1; oa = v.own; } }
                if (!float.IsNaN(ra)) for (int again = 0; again < 3; again++) foreach (var v in msIv) if (v.d0 <= ra + 0.06f && v.d1 > ra) { ra = v.d1; ya = v.y1; oa = v.own; }
                float rb = float.NaN, yb = 0f; for (int again = 0; again < 4; again++) for (int q = msIv.Count - 1; q >= 0; q--) { var v = msIv[q]; if (float.IsNaN(rb)) { if (v.d0 <= cB + look && v.d1 >= cB - look) { rb = v.d0; yb = v.y0; ob = v.own; } } else if (v.d1 >= rb - 0.06f && v.d0 < rb) { rb = v.d0; yb = v.y0; ob = v.own; } }
                R.own[i] = oa >= 0 ? oa : ob >= 0 ? ob : e.index; R.fan[i] = oa < 0 ? -1 - oa : ob < 0 ? -1 - ob : -1;   // (which junction's slab the strip borders on here: its asphalt's age)
                // (MEDIANS-1222) pavement that is drawn but not known here (a slab cut to its neighbours, East 10th Street at McDowell): the carriageway's own edge stands for it, or the narrow strip stays bare ground without a kerb
                if (MouthPlanOn && float.IsNaN(ra) != float.IsNaN(rb) && D - tp - ep <= 4f && D - tp - ep > 0.3f)
                {
                    if (float.IsNaN(ra) && rb > ep + 0.3f) { ra = ep; ya = R.yP[i] + 0.08f; oa = e.index; } else if (float.IsNaN(rb) && ra < D - tp - 0.3f) { rb = D - tp; yb = R.yQ[i] + 0.08f; ob = tw.index; }
                }
                if (float.IsNaN(ra) || float.IsNaN(rb)) { if (why != null) { why[i] = $"no pavement under a carriageway: A {cA:0.0} {ra:0.0} B {cB:0.0} {rb:0.0}, y {R.yP[i]:0.0} {R.yQ[i]:0.0};"; foreach (var v in msIv) why[i] += $" {v.d0:0.0}..{v.d1:0.0}({v.own})"; } if (MouthPlanOn && D - tp - ep > 4f) R.wide[i] = true; swWhy[i] = 2; continue; }   // (a bridge's approach: land lies between the halves, the island before it goes over into it without a nose)
                any = true; float g = rb - ra;
                if (g < 0.02f && MouthPlanOn && !MsInOpen(own, S) && !MsInOpen(MsOpens(map, trims, tc), msAt[tw.index] + sTw) && MsOnSlab(map, trims, e, s, D, tp, ep, R.yP[i], R.yQ[i], out float ka, out float kb, out float kya, out float kyb) && !NwLoose(R.P[i] + R.N[i] * (0.5f * (ka + kb))) && !LeOpenAt(map, R, i))
                { R.st[i] = MsIsland; R.ra[i] = ka; R.rb[i] = kb; R.ya[i] = kya; R.yb[i] = kyb; MlNoseM += 1f; if (why != null) why[i] = $"on the slab {kb - ka:0.0}"; continue; }
                bool inOpen = AppStripOn && (MsInOpen(own, S) || MsInOpen(MsOpens(map, trims, tc), msAt[tw.index] + sTw));   // (width under a metre: a strip the photo runs on, without a nose in view: the game's own openings stand)
                float aw = 0f; if (AppStripOn && AsSeamAt(e.index, s, out float ac, out _) && ac > 0f && g < (aw = AsWideAt(e.index, s, ac)) && (ac >= 1f || !inOpen))   // (MEDIANS-143) the island runs on over the seam, to the end the photo gives it: a patched junction's mouth lies at the far end of its corner (37 m from North Tryon at Atando). CityMeshes.ApproachStrip.cs
                {
                    // (the seam by the map: on a survey patch the pavement is one piece from curb to curb)
                    float am = 0.5f * (ep + D - tp) + AsShiftAt(e.index, s), y0 = 0.5f * (R.yP[i] + R.yQ[i]); float At(float d) { float best = 0.6f, y = y0; foreach (var v in msIv) { float off = Mathf.Max(0f, Mathf.Max(v.d0 - d, d - v.d1)); if (off < best) { best = off; y = Mathf.Lerp(v.y0, v.y1, v.d1 - v.d0 > 1e-4f ? Mathf.Clamp01((d - v.d0) / (v.d1 - v.d0)) : 0f); } } return y; }
                    float am0 = At(am - 0.5f * aw), am1 = At(am + 0.5f * aw), lift = Mathf.Max(0f, At(am) - 0.5f * (am0 + am1)); (R.seam ??= new bool[n])[i] = true; R.st[i] = MsIsland; R.ra[i] = am - 0.5f * aw; R.rb[i] = am + 0.5f * aw; R.ya[i] = am0 + lift; R.yb[i] = am1 + lift; if (why != null) why[i] = $"over the seam {aw:0.0}"; continue;
                }
                if (g < 0.02f) { R.st[i] = MsShut; R.ra[i] = R.rb[i] = 0.5f * (ra + rb); R.ya[i] = R.yb[i] = 0.5f * (ya + yb); if (why != null) why[i] = "paved"; continue; }
                R.ra[i] = ra; R.rb[i] = rb; R.ya[i] = ya; R.yb[i] = yb;
                if (AppStripOn && g <= AsPaveM && AsSeamAt(e.index, s, out float nw, out _) && nw <= 0f) { R.st[i] = MsOpen; if (why != null) why[i] = $"gap {g:0.00} paved in the photo"; continue; }
                if (g > MsMaxM) { R.wide[i] = true; if (why != null) why[i] = $"wide {g:0.0}"; continue; }
                if (Mathf.Abs(ya - yb) > 0.3f + 0.25f * Mathf.Min(g, 14f)) { if (why != null) why[i] = $"step {yb - ya:0.00} over {g:0.0}"; continue; }
                bool mid = false; foreach (var v in msIv) if (v.d0 > ra + 0.06f && v.d1 < rb - 0.06f && v.d1 - v.d0 > 0.15f) { mid = true; break; }
                // (a wide median runs on past the crosswalk to the crossing road's own corners; round those lies the land and the kerb of the corner builders, and the island ends on it without a nose)
                float dw = 0f; bool drawn = AppStripOn && AsSeamAt(e.index, s, out dw, out _) && dw > 0f && (dw >= 1f || !inOpen); if (drawn && (dw >= 1f || g < 1.5f)) (R.seam ??= new bool[n])[i] = true;   // (the photo has the island here, inside the junction's opening too)
                bool jn = !drawn && (MsInOpen(own, S) || MsInOpen(MsOpens(map, trims, tc), msAt[tw.index] + sTw)); if (jn && D - tp - ep >= MsWideM && MsRailIn(R.P[i] + R.N[i] * (0.5f * (ra + rb)), 0.5f * g + 3f)) { if (!mid && ra - ep < MsCornerM && D - tp - rb < MsCornerM) jn = false; else { (R.meet ??= new bool[n])[i] = true; if (why != null) why[i] = $"gap {g:0.00} the corner's own land"; continue; } }
                Vector2 qa = R.P[i] + R.N[i] * ra, qb = R.P[i] + R.N[i] * rb; int rail = MsRail(qa, qb, T);
                if (rail == 2)
                {
                    if (why != null) why[i] = "a track along it"; MsTrackSpan(R.P[i], R.N[i], ra, rb, T, out float d0, out float d1); if (d0 > d1) { if (MouthPlanOn) R.wide[i] = true; continue; }   // (the track only comes in here: land, and the island beside it runs into it without a nose)
                    // (a track on its bank or in a cut, before and behind a viaduct: the slopes lie in the median, no trough and no paved strip fits beside them. It is land, with the street's own kerb: PrepareWalks)
                    if (MouthPlanOn) { float top = CityRail.StoneNear(R.P[i] + R.N[i] * (0.5f * (d0 + d1)), 8f); if (!float.IsNaN(top) && Mathf.Abs(top - 0.5f * (ya + yb)) > MsBankM) { R.wide[i] = true; if (why != null) why[i] = $"a track {top - 0.5f * (ya + yb):0.0} over the road"; continue; } }
                    r2 ??= new byte[n]; t0 ??= new float[n]; t1 ??= new float[n]; t0[i] = d0 - MsRailM; t1[i] = d1 + MsRailM; r2[i] = mid || jn ? MsOpen : MsIsland; continue;
                }
                bool open = mid || rail == 1 || jn || LeOpenAt(map, R, i) || (MouthPlanOn && !drawn && (SpInsideSignal(map, trims, e) || SpInsideSignal(map, trims, tw)) && !NwRaised(map, e, s, tw, sTw));   // (no island in the middle of a junction: half a metre of one stood in n3471)
                if (mid && rail == 0 && !jn && MsLanesAlong(map, qa, qb, T, ra, ya, rb, yb, out var gaps)) { (gp ??= new List<Vector4>[n])[i] = gaps; open = false; }
                R.st[i] = open ? MsOpen : MsIsland; if (why != null) why[i] = $"gap {g:0.00}{(mid ? (open ? " a road in it" : $" a lane along it, {gp[i].Count} gaps") : "")}{(rail == 1 ? " a track" : "")}{(MsInOpen(own, S) ? " own junction" : "")}{(MsInOpen(MsOpens(map, trims, tc), msAt[tw.index] + sTw) ? " twin's junction" : "")}";
            }
            // (such a stretch lies between the island and the crossing road; one with no island at either end is part of the crossing)
            if (R.meet != null) for (int i = 0; i < n;) { if (!R.meet[i]) { i++; continue; } int a = i; while (i < n && R.meet[i]) i++; bool Isl(int j) => j < 0 || j >= n || R.st[j] == MsIsland || (r2 != null && r2[j] == MsIsland); if (Isl(a - 1) || Isl(i)) continue; for (int j = a; j < i; j++) { R.meet[j] = false; R.st[j] = MsOpen; } }
            // (a metre or two of a junction's row between two stretches of wide land is land as well: a paved strip lay across the grass there)
            for (int i = 0; i < n;) { if (R.st[i] != MsOpen) { i++; continue; } int a = i; while (i < n && R.st[i] == MsOpen) i++; bool Land(int j) => j >= 0 && j < n && R.st[j] == MsNone && (R.wide[j] || MsMeets(R, j) || (r2 != null && r2[j] != 0)); if (i - a <= 4 && Land(a - 1) && Land(i)) for (int j = a; j < i; j++) { R.st[j] = MsNone; R.wide[j] = true; } }
            if (DeckJointOn) { DjReach(map, trims, R, why); any |= R.joint != null; }   // (MEDIANS-144) on over the last metres to a bridge's joint: CityMeshes.DeckJoint.cs
            LeShut(map, R, why); LeNotch(map, R, r2, why); SwFill(map, trims, R, swWhy, r2, own, why); IpOpen(R, r2, ref gp, why); if (RailPlantOn && r2 != null) RpEnds(R, r2, why);   // (LeShut: CityMeshes.LooseEnds.cs) (PC145) a few stations without an answer between two with one: CityMeshes.SplitWedge.cs
            if (!any && why == null) return; if (gp != null && r2 == null) { MsBeside(map, trims, R, gp); if (why != null) MsSay(R, why); return; }
            if (gp != null) for (int i = 0; i < n; i++) if (gp[i] != null) R.st[i] = MsOpen;
            R.track = r2; MsPlan(map, R, false); MsShape(map, R); MsRoundEnds(map, trims, R); MsSplitGore(map, R, 1); MsSplitGore(map, R, -1);
            for (int i = 0; i < n; i++)
            {
                if (R.st[i] == MsNone) continue; MsNote(R.e[i], R.s[i]); MsNote(R.tw[i], R.ts[i]);
            }
            for (int i = 0; i < n; i++) if (MsMeets(R, i) || R.wide[i] || (r2 != null && r2[i] != 0)) { MsNoteIn(msLeft, R.e[i], R.s[i]); MsNoteIn(msLeft, R.tw[i], R.ts[i]); }
            R.t0 = t0; R.t1 = t1; if (r2 != null) { R.bed = new bool[n]; for (int i = 0; i < n; i++) R.bed[i] = r2[i] != 0; }
            msRuns.Add(R);
            // A MEDIAN WITH TRACK ALONG IT (the light rail in North Tryon Street and beside South Boulevard): an island on either side of the
            // track's bed, each closed like any other; between them the bed's trough (MsTroughs)
            for (int side = 0; side < 2 && r2 != null; side++)
            {
                var Q = new MsRun { seam = R.seam, sub = true, inner = side == 0 ? 2 : 1, c = c, i0 = i0, n = n, S = R.S, s = R.s, D = R.D, yP = R.yP, yQ = R.yQ, P = R.P, N = R.N, e = R.e, tw = R.tw, fan = R.fan, own = R.own, ts = R.ts, ra = (float[])R.ra.Clone(), rb = (float[])R.rb.Clone(), ya = (float[])R.ya.Clone(), yb = (float[])R.yb.Clone(), eA = new float[n], eB = new float[n], k = new float[n], st = new byte[n], top = new byte[n], wide = MouthPlanOn ? (bool[])R.wide.Clone() : new bool[n], keep = new bool[n], meet = R.meet }; bool some = false;
                for (int i = 0; i < n; i++)
                {
                    if (r2[i] == 0) continue; if (RailPlantOn) RpHold(map, R, i, side, t0, t1); float d = side == 0 ? t0[i] : t1[i], y = R.Y(i, d); if (side == 0) { Q.rb[i] = d; Q.yb[i] = y; } else { Q.ra[i] = d; Q.ya[i] = y; }
                    if (Q.rb[i] - Q.ra[i] < 0.3f) continue; Q.st[i] = r2[i]; some = true;
                }
                if (!some) continue; MsShape(map, Q); msRuns.Add(Q);
            }
            if (why != null) MsSay(R, why);
        }
        static void MsSay(MsRun R, string[] why)
        {
            var c = R.c; for (int i = 0; i < R.n; i++) MsTrace(string.Format(System.Globalization.CultureInfo.InvariantCulture, "c{0} S{1:0} e{2} {3:0.0} tw e{4} ({5:0.0},{6:0.0}) {7} ra {8:0.00} rb {9:0.00} eA {10:0.00} eB {11:0.00} k {12:0.0} top {13} : {14}", c.id, R.S[i], R.e[i], R.s[i], R.tw[i], R.P[i].x, R.P[i].y, "-IO="[R.st[i]], R.ra[i], R.rb[i], R.eA[i], R.eB[i], R.k[i], R.top[i], why[i]));
        }
        /// <summary>
        /// A LANE RUNS ALONG IN THE MEDIAN (a turning lane or a ramp between the two carriageways): the land on either side of it, ra to rb less every
        /// strip of pavement in between; false when any of that pavement belongs to a junction or to a road that crosses.
        /// </summary>
        static bool MsLanesAlong(CityMap map, Vector2 qa, Vector2 qb, Vector2 T, float ra, float ya, float rb, float yb, out List<Vector4> gaps)
        {
            gaps = null; foreach (var v in msIv)
            {
                if (v.d1 < ra + 0.06f || v.d0 > rb - 0.06f || v.d1 - v.d0 < 0.05f) continue; if (v.d0 <= ra + 0.06f || v.d1 >= rb - 0.06f) continue; if (v.own < 0) return false;
                var e = map.edges[v.own]; var m = Vector2.Lerp(qa, qb, (0.5f * (v.d0 + v.d1) - ra) / (rb - ra)); float best = float.MaxValue; var dir = Vector2.zero; for (int k = 0; k + 1 < e.pts.Length; k++) { float d = PcSeg(m, e.pts[k], e.pts[k + 1]); if (d < best) { best = d; dir = (e.pts[k + 1] - e.pts[k]).normalized; } } if (Mathf.Abs(Vector2.Dot(dir, T)) < 0.9f) return false;
            }
            gaps = new List<Vector4>(3); float at = ra, y = ya; foreach (var v in msIv) { if (v.d1 <= at + 1e-3f || v.d0 >= rb) continue; if (v.d0 > at + 0.06f) gaps.Add(new Vector4(at, v.d0, y, v.y0)); if (v.d1 > at) { at = v.d1; y = v.y1; } } if (rb > at + 0.06f) gaps.Add(new Vector4(at, rb, y, yb)); return gaps.Count > 0;
        }
        public static List<(int e, int m, Vector2 at)> MsBesideAt;   // (tools: where such lanes were met)
        /// <summary>The islands beside such a lane: every strip of land followed from row to row, each a run of its own.</summary>
        static void MsBeside(CityMap map, Trims trims, MsRun R, List<Vector4>[] gp)
        {
            int n = R.n; if (MsBesideAt != null) { int i0 = -1; for (int i = 0; i <= n; i++) { bool on = i < n && gp[i] != null; if (on && i0 < 0) i0 = i; if (!on && i0 >= 0) { int m = (i0 + i) / 2; MsBesideAt.Add((R.e[m], i - i0, R.P[m] + R.N[m] * 0.5f * (R.ra[m] + R.rb[m]))); i0 = -1; } } }
            for (int i = 0; i < n; i++) if (gp[i] == null && R.st[i] != MsNone) gp[i] = new List<Vector4> { new Vector4(R.ra[i], R.rb[i], R.ya[i], R.yb[i]) }; var run = new List<int>[n]; int runs = 0;
            for (int i = 0; i < n; i++)
            {
                if (gp[i] == null) continue; run[i] = new List<int>(); var taken = new HashSet<int>();
                foreach (var g in gp[i])
                {
                    // the strip it goes on from: the one it lies beside for most of its width
                    int from = -1; float most = 0f; if (i > 0 && gp[i - 1] != null) for (int q = 0; q < gp[i - 1].Count; q++) { var h = gp[i - 1][q]; float over = Mathf.Min(g.y, h.y) - Mathf.Max(g.x, h.x); if (over <= most || taken.Contains(run[i - 1][q])) continue; bool better = false; foreach (var o in gp[i]) if (o != g) { float ov = Mathf.Min(o.y, h.y) - Mathf.Max(o.x, h.x); better |= ov > over; } if (better) continue; most = over; from = run[i - 1][q]; }
                    if (from < 0) from = runs++; taken.Add(from); run[i].Add(from);
                }
            }
            for (int id = 0; id < runs; id++)
            {
                var Q = new MsRun { seam = R.seam, joint = R.joint, c = R.c, i0 = R.i0, n = n, S = R.S, s = R.s, D = R.D, yP = R.yP, yQ = R.yQ, P = R.P, N = R.N, e = R.e, tw = R.tw, fan = R.fan, own = R.own, ts = R.ts, ra = (float[])R.ra.Clone(), rb = (float[])R.rb.Clone(), ya = (float[])R.ya.Clone(), yb = (float[])R.yb.Clone(), eA = new float[n], eB = new float[n], k = new float[n], st = new byte[n], top = new byte[n], wide = R.wide, keep = new bool[n] };
                for (int i = 0; i < n; i++) { int q = run[i] == null ? -1 : run[i].IndexOf(id); if (q < 0) continue; var g = gp[i][q]; Q.st[i] = R.st[i]; Q.ra[i] = g.x; Q.rb[i] = g.y; Q.ya[i] = g.z; Q.yb[i] = g.w; }
                // (where the lane's blunt end parts one strip in two, or two run together: the row before belongs to both, or a metre stays unlaid)
                for (int i = 0; i < n; i++)
                {
                    if (Q.st[i] == MsNone || run[i] == null || run[i].IndexOf(id) < 0) continue; var g = gp[i][run[i].IndexOf(id)];
                    for (int d = -1; d <= 1; d += 2)
                    {
                        int j = i + d; if (j < 0 || j >= n || gp[j] == null || Q.st[j] != MsNone || run[j].IndexOf(id) >= 0) continue; int at = -1; float most = 0.05f; for (int q = 0; q < gp[j].Count; q++) { float ov = Mathf.Min(g.y, gp[j][q].y) - Mathf.Max(g.x, gp[j][q].x); if (ov > most) { most = ov; at = q; } } if (at < 0) continue;
                        var h = gp[j][at]; float Y(float x) => Mathf.Lerp(h.z, h.w, (x - h.x) / Mathf.Max(0.01f, h.y - h.x)); Q.st[j] = MsOpen; Q.ra[j] = Mathf.Max(g.x, h.x); Q.rb[j] = Mathf.Min(g.y, h.y); Q.ya[j] = Y(Q.ra[j]); Q.yb[j] = Y(Q.rb[j]);
                    }
                }
                MsPlan(map, Q, true); MsShape(map, Q); MsRoundEnds(map, trims, Q); MsSplitGore(map, Q, 1); MsSplitGore(map, Q, -1); msRuns.Add(Q);
            }
            for (int i = 0; i < n; i++) if (R.st[i] != MsNone) { MsNote(R.e[i], R.s[i]); MsNote(R.tw[i], R.ts[i]); }
        }
        /// <summary>Tools: every station of every carriageway pair of the city as this pass reads it (each `every` metres; the median plan's tool measures
        /// the survey at these places): chain, S, edge, s, twin, its s, P, N, the twin's distance, the strip's two edges, state (0 none, 1 island, 2 open,
        /// 3 paved over, 4 wider than this pass takes).</summary>
        public static void MsDump(CityMap map, Trims trims, int every, System.Action<int, float, int, float, int, float, Vector2, Vector2, float, float, float, int> row)
        {
            MsChains(map); const float Step = 240f;
            for (int id = 0; id < msOf.Length; id++)
            {
                var c = msOf[id]; if (c == null || c.id != id || c.loop) continue;
                for (float lo = 0f; lo < c.len; lo += Step)
                {
                    msRuns.Clear(); msMine.Clear(); msLeft.Clear(); msPieces.Clear(); foreach (var l in msGrid.Values) l.Clear(); msHaveE.Clear(); msHaveN.Clear(); float hi = Mathf.Min(c.len, lo + Step - 1f); var p = MsEdgeAt(map, c, 0.5f * (lo + hi), out float sm).PointAt(sm);
                    CityRail.TracksNear(p - Vector2.one * 300f, p + Vector2.one * 300f, msTracks); MsRead(map, trims, c, lo, hi); if (msRuns.Count == 0) continue; var R = msRuns[0];
                    for (int i = 0; i < R.n; i++) if ((R.i0 + i) % every == 0 && R.tw[i] >= 0) row(id, R.S[i], R.e[i], R.s[i], R.tw[i], R.ts[i], R.P[i], R.N[i], R.D[i], R.ra[i], R.rb[i], R.wide[i] ? 4 : R.st[i]);
                }
            }
            msRuns.Clear(); msMine.Clear(); msLeft.Clear(); msPieces.Clear(); foreach (var l in msGrid.Values) l.Clear(); msHaveE.Clear(); msHaveN.Clear(); msTracks.Clear();
        }
        static void MsNote(int e, float s) => MsNoteIn(msMine, e, s);
        static void MsNoteIn(Dictionary<int, List<Vector2>> d, int e, float s)
        {
            if (!d.TryGetValue(e, out var l)) d[e] = l = new List<Vector2>();
            for (int i = 0; i < l.Count; i++) if (s >= l[i].x - 2.5f && s <= l[i].y + 2.5f) { l[i] = new Vector2(Mathf.Min(l[i].x, s), Mathf.Max(l[i].y, s)); return; }
            l.Add(new Vector2(s, s));
        }
        static readonly List<(Vector2 a, Vector2 b)> msBandTracks = new List<(Vector2, Vector2)>(); static Vector2 msBandAt = new Vector2(1e9f, 1e9f);
        /// <summary>For the tools: the bed of the tracks running along the land between two carriageways (P + N * d, ra to rb); false: none.</summary>
        public static bool MedianTrackBand(Vector2 P, Vector2 N, float ra, float rb, out float d0, out float d1)
        {
            if ((P - msBandAt).sqrMagnitude > 80f * 80f) { msBandAt = P; msBandTracks.Clear(); CityRail.TracksNear(P - Vector2.one * 160f, P + Vector2.one * 160f, msBandTracks); }
            msTracks.Clear(); msTracks.AddRange(msBandTracks); MsTrackSpan(P, N, ra, rb, new Vector2(-N.y, N.x), out d0, out d1); msTracks.Clear(); d0 -= MsRailM; d1 += MsRailM; return d0 < d1;
        }

        /// <summary>Where the tracks running along the strip cross its line: the first and the last, metres from P along N (d0 over d1: none).</summary>
        static void MsTrackSpan(Vector2 P, Vector2 N, float ra, float rb, Vector2 T, out float d0, out float d1)
        {
            d0 = float.MaxValue; d1 = float.MinValue; foreach (var (p, q) in msTracks)
            {
                var u = q - p; if (Mathf.Abs(Vector2.Dot(u.normalized, T)) <= 0.87f) continue; float den = N.x * u.y - N.y * u.x; if (Mathf.Abs(den) < 1e-6f) continue; var w = p - P; float d = (w.x * u.y - w.y * u.x) / den, t = (w.x * N.y - w.y * N.x) / den;
                if (t < -0.35f || t > 1.35f || d < ra - MsRailM || d > rb + MsRailM) continue; d0 = Mathf.Min(d0, d); d1 = Mathf.Max(d1, d);
            }
        }
        /// <summary>0 no track near the strip's line here, 1 one across it, 2 one along it.</summary>
        /// <summary>Does the light rail (or any track, on the ground or on its viaduct) run within r of p: a median that carries one is the land it stands on, not an island.</summary>
        static bool MsRailIn(Vector2 p, float r) { foreach (var (a, b) in msRails) if (PcSeg(p, a, b) < r) return true; return false; }
        static List<(Vector2 a, Vector2 b)> msRails = new List<(Vector2 a, Vector2 b)>();
        static int MsRail(Vector2 a, Vector2 b, Vector2 T)
        {
            int res = 0; foreach (var (p, q) in msTracks)
            {
                if (Mathf.Max(p.x, q.x) < Mathf.Min(a.x, b.x) - 6f || Mathf.Min(p.x, q.x) > Mathf.Max(a.x, b.x) + 6f || Mathf.Max(p.y, q.y) < Mathf.Min(a.y, b.y) - 6f || Mathf.Min(p.y, q.y) > Mathf.Max(a.y, b.y) + 6f) continue;
                float d = Mathf.Min(Mathf.Min(PcSeg(p, a, b), PcSeg(q, a, b)), Mathf.Min(PcSeg(a, p, q), PcSeg(b, p, q))); var u = q - p; var v = b - a; float den = u.x * v.y - u.y * v.x;
                if (Mathf.Abs(den) > 1e-6f) { var w = a - p; float s = (w.x * v.y - w.y * v.x) / den, t = (w.x * u.y - w.y * u.x) / den; if (s >= 0f && s <= 1f && t >= 0f && t <= 1f) d = 0f; }
                if (d > MsRailM) continue; if (Mathf.Abs(Vector2.Dot(u.normalized, T)) > 0.87f) return 2; res = 1;
            }
            return res;
        }

        /// <summary>Where a lane's drawn line runs along the pavement's very edge (the launch spot at Idlewild Road, CurbMedianSkipEdges) the kerb
        /// stands half a metre back from it.</summary>
        static float MsKeepBack(CityMap map, int e) => e >= 0 && map.listHash == CurbMedianGraph && CurbMedianSkipEdges.Contains(e) ? 0.5f : 0f;

        /// <summary>From the stations to islands: short breaks closed, the edges eased over steps, narrow strips and short islands opened, the
        /// kerb's height and the top's kind.</summary>
        static void MsShape(CityMap map, MsRun R)
        {
            int n = R.n; var st = R.st; bool Has(int i) => R.pk != null && R.pk[i] != MpUnknown;
            float InA(int i) { float v = R.ra[i] + MsKeepBack(map, R.e[i]); return Has(i) ? Mathf.Max(R.pa[i], v) : v; } float InB(int i) { float v = R.rb[i] - MsKeepBack(map, R.tw[i]); return Has(i) ? Mathf.Min(R.pb[i], v) : v; }
            // a break of three metres or less with nothing in it (a set-back's rounding) is no opening; an opening keeps at least that much
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < n; i++) { R.eA[i] = InA(i); R.eB[i] = InB(i); }
                for (int i = 0; i < n; i++)
                {
                    if (st[i] != MsIsland) continue;
                    for (int dj = -1; dj <= 1; dj += 2)
                        for (int j = i + dj; j >= 0 && j < n && Mathf.Abs(j - i) <= 14 && st[j] == MsIsland; j += dj) { float k = MsSlope * Mathf.Abs(j - i); R.eA[i] = Mathf.Max(R.eA[i], InA(j) - k); R.eB[i] = Mathf.Min(R.eB[i], InB(j) + k); }
                }
                for (int i = 0; i < n; i++) if (st[i] == MsIsland && R.eB[i] - R.eA[i] < ((Has(i) && R.pk[i] == MpConcrete) || (R.seam != null && R.seam[i]) || DjNear(R, i) ? MpMinM - 0.01f : MsMinM)) st[i] = MsOpen;
                for (int i = 0; i < n;)
                {
                    if (st[i] != MsIsland) { i++; continue; } int a = i; while (i < n && st[i] == MsIsland) i++; int b = i - 1;
                    if (R.S[b] - R.S[a] < MsMinRunM && a > 0 && b < n - 1) { bool land = st[a - 1] == MsNone && st[b + 1] == MsNone && (R.wide[a - 1] || R.wide[b + 1]); for (int j = a; j <= b; j++) { st[j] = land ? MsNone : MsOpen; if (land) R.wide[j] = true; } }   // (ROADSALL, 12-23: between land and land it is land: no strip of asphalt across the green of Moores Chapel's loop)
                }
            }
            // the kerb's height: none on a fast road's grass, nor where the strip widens past what this pass takes; eased over three metres
            var raw = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (st[i] != MsIsland) { raw[i] = R.wide[i] ? 0f : -1f; continue; } var e = map.edges[R.e[i]]; float w = R.eB[i] - R.eA[i];
                raw[i] = FastMedianFlatOn && !(Has(i) && R.pk[i] == MpConcrete) && w >= MedianConcreteMaxW && MedianFast(map, e) && MedianFast(map, map.edges[R.tw[i]]) ? 0f : 1f;
            }
            for (int i = 0; i < n; i++)
            {
                if (st[i] != MsIsland) continue; float sum = 0f; int c = 0; bool wide = false; for (int j = i - 2; j <= i + 2; j++) if (j >= 0 && j < n && raw[j] >= 0f) { sum += raw[j]; c++; } for (int j = i - 1; j <= i + 1; j++) if (j >= 0 && j < n) wide |= R.wide[j];
                R.k[i] = wide ? 0f : sum / c; if (R.k[i] < 0.01f) R.k[i] = 0f; if (R.k[i] > 0.99f) R.k[i] = 1f;
            }
            // the top: how far to the island's ends along the pair
            for (int i = 0; i < n;)
            {
                if (st[i] != MsIsland) { i++; continue; } int a = i; while (i < n && st[i] == MsIsland) i++; int b = i - 1; float mw = 0f; for (int j = a; j <= b; j++) mw += (R.eB[j] - R.eA[j]) / (b - a + 1); bool openA = a > 0 && !R.wide[a - 1] && !MsMeets(R, a - 1), openB = b < n - 1 && !R.wide[b + 1] && !MsMeets(R, b + 1);
                for (int j = a; j <= b; j++)
                {
                    var e = map.edges[R.e[j]]; var tw = map.edges[R.tw[j]]; float w = R.eB[j] - R.eA[j], da = openA ? R.S[j] - R.S[a] : 1000f, db = openB ? R.S[b] - R.S[j] : 1000f; bool conc = MedianConcreteWays.Contains(e.wayId) || MedianConcreteRoad(e), narrow = w < MsConcreteMaxM; byte t;
                    if (R.sub && RailBedAt(R, j)) t = (byte)(PaveSpotAt(R.V(j, 0.5f * (R.eA[j] + R.eB[j]), 0f)) ? MedianTopConcrete : MedianTopBed);   // (12-30) beside a track at a traced place: plants, concrete only where the photo's list has it (the ends at a crossing)
                    else if (R.sub) t = (byte)(mw < MsConcreteMaxM ? MedianTopConcrete : MedianTopGrass);   // (beside a track: one top from end to end)
                    else if (w < MedianConcreteMaxW) t = MedianTopConcrete;
                    else if (R.k[j] <= 0f || MedianFast(map, e)) t = MedianTopGrass;
                    else if (narrow && (conc || BayAuxAt(e, R.s[j]) || BayAuxAt(tw, R.ts[j]) || Mathf.Min(da, db) < MedianPocketM || Mathf.Min(da, MedianEvalNearM) + Mathf.Min(db, MedianEvalNearM) < 2f * MedianPocketM + MedianBedMinM)) t = MedianTopConcrete;
                    else t = (byte)(w < MedianBedMaxW && !conc && Mathf.Min(da, db) >= MedianPocketM ? MedianTopBed : MedianTopGrass);
                    R.top[j] = t;
                }
                // no patch of one kind shorter than eight metres between two of another
                if (!(R.sub && RailBedAt(R, a))) for (int j = a; j <= b;) { int q = j; while (q <= b && R.top[q] == R.top[j]) q++; if (q - j < 8 && j > a) { for (int m = j; m < q; m++) R.top[m] = R.top[j - 1]; } j = q; }
                if (!(R.sub && RailBedAt(R, a))) for (int j = a; j <= b; j++) { int q = j; while (q <= b && R.top[q] == R.top[a]) q++; if (q <= b && q - a < 8) for (int m = a; m < q; m++) R.top[m] = R.top[q]; break; }
                if (R.pk != null) MsPlanTop(map, R, a, b, openA, openB);
            }
            DjTops(R);
            // the stations the solid is drawn with: every fourth, and every one where an edge, a height or the dress changes
            for (int i = 0; i < n; i++)
            {
                bool k = (R.i0 + i) % 4 == 0 || i == 0 || i == n - 1; if (!k)
                {
                    k = st[i] != st[i - 1] || st[i] != st[i + 1] || R.top[i] != R.top[i + 1] || Mathf.Abs(R.k[i] - R.k[i + 1]) > 1e-3f || Mathf.Abs(R.k[i] - R.k[i - 1]) > 1e-3f;
                    if (!k && st[i] == MsIsland) k = (R.A(i) - 0.5f * (R.A(i - 1) + R.A(i + 1))).magnitude > 0.004f || (R.B(i) - 0.5f * (R.B(i - 1) + R.B(i + 1))).magnitude > 0.004f || Mathf.Abs(R.ya[i] - 0.5f * (R.ya[i - 1] + R.ya[i + 1])) > 0.004f || Mathf.Abs(R.yb[i] - 0.5f * (R.yb[i - 1] + R.yb[i + 1])) > 0.004f;
                }
                R.keep[i] = k;
            }
        }
        /// <summary>(MEDIANS 12-30, PSX_CITY_RAILPLANT=1; off: as before) The strips between a track and the curb beside it are planted. North Tryon Street's had a concrete top from end to end wherever they are under 15 ft wide;
        /// on the photo they are shrubs and grass for 5,000 ft and concrete only in the last 20 to 30 ft before a crossing (those ends stand in charlotte_pavespots.bytes). Only at traced places.</summary>
        public static readonly bool RailPlantOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAILPLANT") == "1";
        /// <summary>(12-30) A track's strip of a few stations with the corner's own land before and behind it: laid by itself it was a dark strip of asphalt across the concrete at the head of the reservation (North Tryon Street at McCullough). It is that land too.</summary>
        static void RpEnds(MsRun R, byte[] r2, string[] why)
        {
            int n = R.n; for (int i = 0; i < n;)
            {
                if (r2[i] == 0) { i++; continue; } int a = i; while (i < n && r2[i] != 0) i++; if (a == 0 || i >= n || R.S[i - 1] - R.S[a] > 5f || R.meet == null || !R.meet[a - 1] || !R.meet[i] || !RailBedAt(R, a)) continue;
                for (int j = a; j < i; j++) { r2[j] = 0; R.st[j] = MsNone; R.meet[j] = true; if (why != null) why[j] = "a track's strip of a few steps, the corner's own land round it"; }
            }
        }
        /// <summary>(12-30, LANES' find) Where the track comes close to the curb, the strip between them got under 4 ft and was opened: the curb stopped for 160 ft with a round stub at either end (North Tryon Street (5778,12706); on the photo it runs
        /// straight through). The strip keeps 4 ft there, out of the 3 m kept free beside the rails, as long as the rails stay 1.5 m off.</summary>
        static void RpHold(CityMap map, MsRun R, int i, int side, float[] t0, float[] t1)
        {
            if (!RailBedAt(R, i)) return; float want = MsMinM + 0.05f + MsKeepBack(map, R.e[i]) + MsKeepBack(map, R.tw[i]), have = side == 0 ? t0[i] - R.ra[i] : R.rb[i] - t1[i], add = want - have;
            if (add <= 0f || add > MsRailM - 1.5f) return; if (side == 0) t0[i] += add; else t1[i] -= add;
        }
        static bool RailBedAt(MsRun R, int i) => RailPlantOn && (PpZoneAt(R.P[i]) || LineModel.LaneYellowRows(R.e[i], 0) != null);   // (12-30, 11:00) the paint plan's zones are the crossings only: between them the strip stayed concrete. A street whose yellow line was read from the photo from end to end counts as well
        /// <summary>Concrete from kerb to kerb up to this width; wider is planted or grass (a concrete plaza is no median).</summary>
        const float MsConcreteMaxM = 4.5f;

        // ------------------------------------------------------------------ laying it
        static readonly List<List<SpV>> msA = new List<List<SpV>>(), msB = new List<List<SpV>>();
        struct MsRow { public Vector3 a, b, a0, b0, a1, b1, a2, b2; public float S, k; public byte top; public int i; public bool nose; }
        static readonly List<MsRow> msRow = new List<MsRow>(256);

        /// <summary>The bed's trough between two kerbs, beside the stone: a little under its top, so the track's builder finds level ground there.</summary>
        const float MsTroughM = 0.15f;
        static bool MsHasBed(MsRun R, int i) => R.bed != null && R.bed[i] && R.h0 != null && !float.IsNaN(R.h0[i]);
        /// <summary>The stones' tops across every median of the tile that has a track along it (their builder comes after this one).</summary>
        static void MsBeds(CityMap map, Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Vector2 min, Vector2 max)
        {
            bool any = false; foreach (var R in msRuns) if (R.bed != null) any = true; if (!any || !CityRail.BedsGather(map, trims, bld, min, max)) return;
            foreach (var R in msRuns)
            {
                if (R.bed == null) continue; R.h0 = new float[R.n]; R.h1 = new float[R.n];
                for (int i = 0; i < R.n; i++)
                {
                    R.h0[i] = R.h1[i] = float.NaN; if (!R.bed[i]) continue; Vector2 A = R.P[i] + R.N[i] * R.t0[i], B = R.P[i] + R.N[i] * R.t1[i]; float w = R.t1[i] - R.t0[i];
                    if (Mathf.Max(A.x, B.x) < min.x - 12f || Mathf.Min(A.x, B.x) > max.x + 12f || Mathf.Max(A.y, B.y) < min.y - 12f || Mathf.Min(A.y, B.y) > max.y + 12f) continue;
                    if (!CityRail.BedAcross(A, R.N[i], w, out float d0, out float a) || !CityRail.BedAcross(B, -R.N[i], w, out float d1, out float b)) continue;
                    float lo = Mathf.Min(R.Y(i, R.t0[i]), R.Y(i, R.t1[i])); if (Mathf.Abs(a - lo) > 1.5f || Mathf.Abs(b - lo) > 1.5f) continue; R.h0[i] = a - MsTroughM; R.h1[i] = b - MsTroughM;
                }
            }
        }
        /// <summary>A track's bed between two kerbs: level ground beside the stone, and the wall under either kerb down to it.</summary>
        static void MsTroughs(MsRun R, Vector3 o, Vector2 min, Vector2 max)
        {
            if (R.h0 == null) return; bool Mine(Vector3 p) => p.x >= min.x && p.x < max.x && p.z >= min.y && p.z < max.y; var floor = MedianTopBucket(MedianTopGrass); var stone = MedianTopBucket(MedianTopConcrete);
            Vector3 F(int i, float d, float y, float along) { var p = R.P[i] + R.N[i] * d + new Vector2(R.N[i].y, -R.N[i].x) * along; return new Vector3(p.x, y, p.y); }
            void Floor(Vector3 a, Vector3 b, Vector3 c, Vector3 d) => floor.Up(a - o, b - o, c - o, d - o, MedianTopUV(MedianTopGrass, a.x, a.z), MedianTopUV(MedianTopGrass, b.x, b.z), MedianTopUV(MedianTopGrass, c.x, c.z), MedianTopUV(MedianTopGrass, d.x, d.z));
            void Wall(Vector3 a, Vector3 b, float ya, float yb, Vector2 to, float u0, float u1)
            {
                Vector3 c = b, d = a; c.y = yb; d.y = ya; c.x += to.x * 0.02f; c.z += to.y * 0.02f; d.x += to.x * 0.02f; d.z += to.y * 0.02f; stone.Up(a - o, b - o, c - o, d - o, MedianTopUV(MedianTopConcrete, u0, a.y), MedianTopUV(MedianTopConcrete, u1, b.y), MedianTopUV(MedianTopConcrete, u1, c.y), MedianTopUV(MedianTopConcrete, u0, d.y));
            }
            for (int i = 0; i + 1 < R.n;)
            {
                if (!MsHasBed(R, i)) { i++; continue; } int j = i + 1; if (!MsHasBed(R, j)) { i++; continue; } if (((R.i0 + j) & 1) != 0 && j + 1 < R.n && MsHasBed(R, j + 1)) j++;
                Vector3 a = F(i, R.t0[i], R.h0[i], 0f), b = F(i, R.t1[i], R.h1[i], 0f), c = F(j, R.t1[j], R.h1[j], 0f), d = F(j, R.t0[j], R.h0[j], 0f);
                if (Mine(0.25f * (a + b + c + d)))
                {
                    Floor(a, b, c, d); Vector3 ea = a, eb = b, ec = c, ed = d; ea.y = R.Y(i, R.t0[i]) - MsDropM; eb.y = R.Y(i, R.t1[i]) - MsDropM; ec.y = R.Y(j, R.t1[j]) - MsDropM; ed.y = R.Y(j, R.t0[j]) - MsDropM;
                    Wall(ea, ed, a.y - 0.05f, d.y - 0.05f, R.N[i], R.S[i], R.S[j]); Wall(eb, ec, b.y - 0.05f, c.y - 0.05f, -R.N[i], R.S[i], R.S[j]); MsTroughM2 += Mathf.Abs(MsArea(a, b, c)) + Mathf.Abs(MsArea(a, c, d));
                    // where the pavement closes over it: on under its edge, and a wall there
                    if (i == 0 || !MsHasBed(R, i - 1)) { Vector3 a1 = F(i, R.t0[i], R.h0[i], -1.2f), b1 = F(i, R.t1[i], R.h1[i], -1.2f); Floor(a1, b1, b, a); if (i > 0 && R.st[i - 1] == MsShut) { a1.y = ea.y - 0.02f; b1.y = eb.y - 0.02f; Wall(a1, b1, a.y - 0.05f, b.y - 0.05f, new Vector2(R.N[i].y, -R.N[i].x), 0f, R.t1[i] - R.t0[i]); } }
                    if (j == R.n - 1 || !MsHasBed(R, j + 1)) { Vector3 c1 = F(j, R.t1[j], R.h1[j], 1.2f), d1 = F(j, R.t0[j], R.h0[j], 1.2f); Floor(d, c, c1, d1); if (j < R.n - 1 && R.st[j + 1] == MsShut) { c1.y = ec.y - 0.02f; d1.y = ed.y - 0.02f; Wall(d1, c1, d.y - 0.05f, c.y - 0.05f, new Vector2(-R.N[j].y, R.N[j].x), 0f, R.t1[j] - R.t0[j]); } }
                }
                i = j;
            }
        }
        /// <summary>Tools: the troughs' floor laid, square metres (twice).</summary>
        public static float MsTroughM2;

        static void MedianSolids(CityMap map, Trims trims, Dictionary<long, List<CityBuildings.B>> bld, TileMeshes tm, Vector2 min, Vector2 max)
        {
            if (!MedianSolidOn || !msSolved) return; if (msRuns.Count == 0 && ciNow.Count == 0 && ipNow.Count == 0) { if (KerbReturnOn) CiSweep(map, trims, tm.origin, min, max); return; }
            var clock = System.Diagnostics.Stopwatch.StartNew(); var o = tm.origin;
            // 1. everything the other builders laid in the strips goes
            spTris.Clear(); foreach (var l in spGrid.Values) l.Clear(); MsBeds(map, trims, bld, min, max);
            foreach (var R in msRuns) if (R.gores != null) foreach (var g in R.gores) { MsMask3(g[0], g[1], g[2]); MsMask3(g[0], g[2], g[3]); }
            foreach (var R in msRuns)
                if (R.caps != null) foreach (var q in R.caps) for (int k = 0; k < q.p.Length; k++) { int m = (k + 1) % q.p.Length; Vector3 Out(int j) { var v = q.p[j]; float w = !q.closed && (j == 0 || j == q.p.Length - 1) ? 0f : 0.05f; v.x -= q.n[j].x * w; v.z -= q.n[j].y * w; return v; } MsMask3(q.mid, Out(k), Out(m)); if (k == 0 && q.gore != null) foreach (var g in q.gore) { MsMask3(g[0], g[1], g[2]); MsMask3(g[0], g[2], g[3]); } }
            foreach (var R in msRuns)
                for (int i = 0; i + 1 < R.n; i++)
                {
                    if (MsHasBed(R, i) && MsHasBed(R, i + 1)) { Vector3 M(int j, float d, float h) { var v = R.V(j, d, 0f); v.y = h - 0.35f; return v; } MsMask(M(i, R.t0[i] - 0.05f, R.h0[i]), M(i, R.t1[i] + 0.05f, R.h1[i]), M(i + 1, R.t1[i + 1] + 0.05f, R.h1[i + 1]), M(i + 1, R.t0[i + 1] - 0.05f, R.h0[i + 1])); continue; }
                    if (R.st[i] == MsNone || R.st[i + 1] == MsNone || (R.st[i] == MsShut && R.st[i + 1] == MsShut)) continue;
                    MsMask(R.V(i, R.ra[i] - 0.05f, 0f), R.V(i, R.rb[i] + 0.05f, 0f), R.V(i + 1, R.rb[i + 1] + 0.05f, 0f), R.V(i + 1, R.ra[i + 1] - 0.05f, 0f));
                }
            AsHoles(map, trims, tm, min, max, true); CiMasks(); IpMasks();
            if (spTris.Count > 0)
            {
                foreach (var s in new[] { Slot.Ground, Slot.Pavement, Slot.Sidewalk, Slot.MedianBed, Slot.WalkPaver }) SpClearBucket(buckets[(int)s], "median " + s);
                SpClearBucket(kerbBucket, "median kerbs"); SpClearBucket(bankBucket, "median banks"); MsClearPlants(o); GmClear();
            }
            // 2. the islands, and the asphalt round them
            IwMark(); foreach (var R in msRuns) { MsLay(map, trims, tm, R, min, max); MsTroughs(R, o, min, max); }
            AsHoles(map, trims, tm, min, max, false);
            if (KerbReturnOn) CiSweep(map, trims, o, min, max); CiLay(map, trims, o, min, max); IpLay(o, min); DjClearDecks(map); MsWeldLay(o); MsTrees(tm, o); IslePaths(map, trims, tm, min, max);   // (12-26) a crosswalk's way through them (CityMeshes.IslePaths.cs)
            MsMs += clock.Elapsed.TotalMilliseconds;
        }

        static void MsMask(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { MsMask3(a, b, c); MsMask3(a, c, d); }
        static void MsMask3(Vector3 A, Vector3 B, Vector3 C)
        {
            float det = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z); if (Mathf.Abs(det) < 1e-5f) return; if (det < 0f) { var x = B; B = C; C = x; det = -det; }
            var T = new SpTri { a = new Vector2(A.x, A.z), b = new Vector2(B.x, B.z), c = new Vector2(C.x, C.z) };
            T.gx = ((B.y - A.y) * (C.z - A.z) - (C.y - A.y) * (B.z - A.z)) / det; T.gz = ((B.x - A.x) * (C.y - A.y) - (C.x - A.x) * (B.y - A.y)) / det; T.y0 = A.y - T.gx * A.x - T.gz * A.z;
            T.x0 = Mathf.Min(A.x, Mathf.Min(B.x, C.x)); T.x1 = Mathf.Max(A.x, Mathf.Max(B.x, C.x)); T.z0 = Mathf.Min(A.z, Mathf.Min(B.z, C.z)); T.z1 = Mathf.Max(A.z, Mathf.Max(B.z, C.z));
            int id = spTris.Count; spTris.Add(T);
            for (int cx = Mathf.FloorToInt(T.x0 / LCell); cx <= Mathf.FloorToInt(T.x1 / LCell); cx++) for (int cz = Mathf.FloorToInt(T.z0 / LCell); cz <= Mathf.FloorToInt(T.z1 / LCell); cz++)
                { long k = LKey(cx, cz); if (!spGrid.TryGetValue(k, out var l)) spGrid[k] = l = new List<int>(16); l.Add(id); }
        }
        /// <summary>Is the plan point in a strip of this pass, near its level?</summary>
        static bool MsIn(float x, float y, float z)
        {
            if (!spGrid.TryGetValue(LKey(Mathf.FloorToInt(x / LCell), Mathf.FloorToInt(z / LCell)), out var l)) return false; var p = new Vector2(x, z);
            foreach (int i in l) { var T = spTris[i]; if (Cross2(T.b - T.a, p - T.a) < 0f || Cross2(T.c - T.b, p - T.b) < 0f || Cross2(T.a - T.c, p - T.c) < 0f) continue; float h = y - (T.y0 + T.gx * x + T.gz * z); if (h > -0.6f && h < 3.5f) return true; }
            return false;
        }
        static void MsClearPlants(Vector3 o)
        {
            int w = 0; for (int i = 0; i + 2 < mpT.Count; i += 3) { var c = (mpV[mpT[i]] + mpV[mpT[i + 1]] + mpV[mpT[i + 2]]) / 3f + o; if (MsIn(c.x, c.y, c.z)) continue; mpT[w++] = mpT[i]; mpT[w++] = mpT[i + 1]; mpT[w++] = mpT[i + 2]; }
            mpT.RemoveRange(w, mpT.Count - w);
        }

        /// <summary>Does the island end in a nose here? Not where it only goes on wider, and not where a grass median without a kerb runs up to a
        /// bridge: the ground goes on there.</summary>
        static bool MsRounded(MsRun R, int i, int d) { int j = i + d; return !MsJoint(R, i) && j >= 0 && j < R.n && !R.wide[j] && !MsMeets(R, j) && !(R.st[j] == MsNone && R.k[i] <= 0f); }

        static void MsLay(CityMap map, Trims trims, TileMeshes tm, MsRun R, Vector2 min, Vector2 max)
        {
            int n = R.n; var o = tm.origin; msIsl.Clear(); msIslAt.Clear(); bool Mine(Vector3 p) => p.x >= min.x && p.x < max.x && p.z >= min.y && p.z < max.y;
            // the islands' rows first: the asphalt is cut to them
            var from = new List<(int a, int b, int r0, int r1)>(); msRow.Clear();
            for (int i = 0; i < n;)
            {
                if (R.st[i] != MsIsland) { i++; continue; } int a = i; while (i < n && R.st[i] == MsIsland) i++; int b = i - 1; if (b == a) continue; int r0 = msRow.Count;
                MsRows(R, a, b, MsRounded(R, a, -1), MsRounded(R, b, +1) && !MsCapped(R, b)); from.Add((a, b, r0, msRow.Count));
            }
            if (R.inner != 0) for (int j = 0; j < msRow.Count; j++) { var p = msRow[j]; if (R.inner == 1) p.a = p.a0; else p.b = p.b0; msRow[j] = p; }   // (no asphalt under a kerb beside a track's bed)
            foreach (var (a, b, r0, r1) in from)
                for (int j = r0; j + 1 < r1; j++) { var p = msRow[j]; var q = msRow[j + 1]; msIslAt.Add((p.S, q.S)); msIsl.Add(new[] { p.a0, p.b0, q.b0, q.a0 }); }
            // the asphalt: every span with an opening, a nose, or an edge eased off the pavement's own
            var sheet = buckets[(int)SlotOf(JunctionProfile, Surface.AsphaltOld)]; int sheetFor = int.MinValue;
            for (int i = 0; i + 1 < n; i++)
            {
                byte s0 = R.st[i], s1 = R.st[i + 1]; if (s0 == MsNone || s1 == MsNone || (s0 == MsShut && s1 == MsShut)) continue;
                var mid = 0.25f * (R.V(i, R.ra[i], 0f) + R.V(i, R.rb[i], 0f) + R.V(i + 1, R.ra[i + 1], 0f) + R.V(i + 1, R.rb[i + 1], 0f)); if (!Mine(mid)) continue;
                bool need = s0 != MsIsland || s1 != MsIsland || R.eA[i] - R.ra[i] > 0.02f || R.rb[i] - R.eB[i] > 0.02f || R.eA[i + 1] - R.ra[i + 1] > 0.02f || R.rb[i + 1] - R.eB[i + 1] > 0.02f || Mathf.Abs(R.ra[i] - R.ra[i + 1]) > 0.1f || Mathf.Abs(R.rb[i] - R.rb[i + 1]) > 0.1f;
                if (!need) foreach (var (a, b, r0, r1) in from) if ((MsRounded(R, a, -1) && i >= a && R.S[i] < R.S[a] + MsNoseM + 0.5f) || (MsRounded(R, b, +1) && i <= b && R.S[i + 1] > R.S[b] - MsNoseM - 0.5f)) { need = true; break; }
                if (!need) continue; MsOpenM += R.S[i + 1] - R.S[i];
                int sf = R.fan[i] >= 0 ? -1 - R.fan[i] : R.fan[i + 1] >= 0 ? -1 - R.fan[i + 1] : R.st[i] == MsOpen ? R.own[i] : R.e[i]; if (sheetFor != sf || sf >= 0 || MouthPlanOn) { sheetFor = sf; var ow = map.edges[R.e[i]]; bool seam = sf < 0 && MouthPlanOn && SpSeamAt(map, trims, ow, out _);   // (the strip changes its asphalt where the road beside it does: under the stop bar)
                    sheet = buckets[(int)SlotOf(JunctionProfile, SgOr(map, trims, map.edges[sf >= 0 ? sf : R.e[i]], mid, seam ? MsSeamSurf(map, trims, R, i, FanSurface(map, trims, -1 - sf)) : sf < 0 ? FanSurface(map, trims, -1 - sf) : (sf != R.e[i] ? OaOf(map, trims, map.edges[sf], new Vector2(mid.x, mid.z)) : SpSurfaceAt(map, trims, map.edges[sf], R.e[i] == R.e[i + 1] ? 0.5f * (R.s[i] + R.s[i + 1]) : R.s[i]))))]; }
                float dA = Mathf.Min(R.ra[i], R.ra[i + 1]) - 0.3f, dB = Mathf.Max(R.rb[i], R.rb[i + 1]) + 0.3f; if (DeckJointOn) { if (DjOnDeck(map, R.e, R.s, i)) dA += 0.3f; if (DjOnDeck(map, R.tw, R.ts, i)) dB -= 0.3f; } if (R.fill != null && (R.fill[i] || R.fill[i + 1])) { dA -= SwOverM; dB += SwOverM; } Vector3 v0 = R.V(i, R.inner == 1 ? R.ra[i] : dA, -MsDrop), v1 = R.V(i, R.inner == 2 ? R.rb[i] : dB, -MsDrop), v2 = R.V(i + 1, R.inner == 2 ? R.rb[i + 1] : dB, -MsDrop), v3 = R.V(i + 1, R.inner == 1 ? R.ra[i + 1] : dA, -MsDrop);
                swNow = SwEndNear(R, i); MsSheet(sheet, o, v0, v1, v2, R.S[i], R.S[i + 1]); MsSheet(sheet, o, v0, v2, v3, R.S[i], R.S[i + 1]); swNow = null;
            }
            DjFloor(R, sheet, o, min, max);
            // the solid
            foreach (var (a, b, r0, r1) in from)
            {
                bool drew = false;
                for (int j = r0; j + 1 < r1; j++) { var p = msRow[j]; var q = msRow[j + 1]; if (!Mine(0.25f * (p.a0 + p.b0 + q.a0 + q.b0))) continue; drew = true; MsSpan(p, q, o, sheet); MsIslandM += Mathf.Abs(q.S - p.S); }
                if (Mine(0.5f * (msRow[r0].a0 + msRow[r0].b0))) { MsIslands++; if (msRow[r0].nose || MsMeets(R, a - 1) || MsJoint(R, a)) MsEnd(msRow[r0], msRow[r0 + 1], o); }
                if ((msRow[r1 - 1].nose || MsMeets(R, b + 1) || MsJoint(R, b)) && Mine(0.5f * (msRow[r1 - 1].a0 + msRow[r1 - 1].b0))) MsEnd(msRow[r1 - 1], msRow[r1 - 2], o);
                if (drew) MsPlants(map, R, a, b, min, max, o);
                if (MedianSignOn) MsgEnds(map, trims, R, a, b, min, max);
            }
            for (int w = 0; w < 2; w++) if ((w == 0 ? R.gores : R.wings) != null) for (int i = 0; i < (w == 0 ? R.gores : R.wings).Count; i++)
            {
                var g = (w == 0 ? R.gores : R.wings)[i]; if (!Mine(0.25f * (g[0] + g[1] + g[2] + g[3]))) continue; var bk = buckets[(int)SlotOf(JunctionProfile, OaOf(map, trims, map.edges[(w == 0 ? R.goreE : R.wingE)[i]], 0.25f * new Vector2(g[0].x + g[1].x + g[2].x + g[3].x, g[0].z + g[1].z + g[2].z + g[3].z)))]; Vector3 dn = Vector3.up * (RoadsideRules.EdgeDropM - MsDrop);
                { var end = w == 0 ? R.goreEnd : R.wingEnd; swNow = end != null && i < end.Count ? end[i] : null; } MsSheet(bk, o, g[0] + dn, g[1] + dn, g[2] + dn, 0f, 0f); MsSheet(bk, o, g[0] + dn, g[2] + dn, g[3] + dn, 0f, 0f); swNow = null;
            }
            if (R.caps != null) foreach (var q in R.caps)
            {
                if (!q.closed) { if (R.st[q.at] == MsIsland) MsLayCap(R, q, o, OneAsphaltOn ? buckets[(int)SlotOf(JunctionProfile, SgOr(map, trims, map.edges[R.e[q.at]], q.mid, SurfaceOf(map.edges[R.e[q.at]], false)))] : sheet, min, max); continue; } sheet = buckets[(int)SlotOf(JunctionProfile, OaOf(map, trims, map.edges[q.e], new Vector2(q.mid.x, q.mid.z)))]; MsLayCap(R, q, o, sheet, min, max);
                foreach (var g in q.gore) if (Mine(0.25f * (g[0] + g[1] + g[2] + g[3]))) { Vector3 dn = Vector3.up * (RoadsideRules.EdgeDropM - MsDrop); MsSheet(sheet, o, g[0] + dn, g[1] + dn, g[2] + dn, 0f, 0f); MsSheet(sheet, o, g[0] + dn, g[2] + dn, g[3] + dn, 0f, 0f); }
            }
        }
        static readonly List<Vector3[]> msIsl = new List<Vector3[]>(); static readonly List<(float a, float b)> msIslAt = new List<(float, float)>();

        /// <summary>One triangle of the asphalt: less the pavement drawn there (lapped under its free edges), less the islands (run on under
        /// their kerbs), laid.</summary>
        static void MsSheet(Bucket bk, Vector3 o, Vector3 a, Vector3 b, Vector3 c, float S0, float S1)
        {
            float ar = MsArea(a, b, c); if (Mathf.Abs(ar) < 1e-4f) return; if (ar < 0f) { var x = b; b = c; c = x; } msA.Clear(); msA.Add(new List<SpV> { new SpV { p = a }, new SpV { p = b }, new SpV { p = c } });
            MsNear(Mathf.Min(a.x, Mathf.Min(b.x, c.x)), Mathf.Min(a.z, Mathf.Min(b.z, c.z)), Mathf.Max(a.x, Mathf.Max(b.x, c.x)), Mathf.Max(a.z, Mathf.Max(b.z, c.z))); var ids = new List<int>(msCand); ids.Sort();
            foreach (int id in ids)
            {
                var p = msPieces[id]; if (Mathf.Abs(p.a.y - a.y) > 1.2f) continue;
                if (p.outer == 255)
                {
                    p.outer = 0;
                    for (int k = 0; k < p.n; k++) { var u = MsCorner(p, k); var v = MsCorner(p, (k + 1) % p.n); var d = new Vector2(v.x - u.x, v.z - u.z); if (d.sqrMagnitude < 1e-8f) continue; d.Normalize(); var m = new Vector2(0.5f * (u.x + v.x) + d.y * 0.05f, 0.5f * (u.z + v.z) - d.x * 0.05f); if (!MsOn(m, u.y, id)) p.outer |= (byte)(1 << k); }
                    msPieces[id] = p;
                }
                MsLess(p.n, k => { var v = MsCorner(p, k); return new Vector2(v.x, v.z); }, k => (p.outer & (1 << k)) != 0 ? MsLapM : 0f); if (msA.Count == 0) return;
            }
            for (int j = 0; j < msIsl.Count; j++) { if (msIslAt[j].b < S0 - 6f || msIslAt[j].a > S1 + 6f) continue; var q = msIsl[j]; if (MsArea(q[0], q[1], q[2]) + MsArea(q[0], q[2], q[3]) < 0f) MsLess(4, k => new Vector2(q[3 - k].x, q[3 - k].z), k => k == 1 ? 0.12f : k == 3 ? 0.12f : 0f); else MsLess(4, k => new Vector2(q[k].x, q[k].z), k => k == 1 || k == 3 ? 0.12f : 0f); if (msA.Count == 0) return; }
            if (ipNow.Count > 0) { IpLess(a, b, c); if (msA.Count == 0) return; }   // (PC145) the islands by their outline: CityMeshes.IslandPlan.cs
            if (OneSheetOn) { MsKeep(bk, ids, a.y); return; }   // (ROADSALL) one surface with the road: CityMeshes.OneSurface.cs
            foreach (var pc in msA)
            {
                if (pc.Count < 3 || SpArea3(pc) < 2e-4f) continue;
                for (int q = 1; q + 1 < pc.Count; q++)
                {
                    Vector3 u = pc[0].p - o, v = pc[q].p - o, w = pc[q + 1].p - o; if (Vector3.Cross(v - u, w - u).sqrMagnitude < 1e-10f) continue;
                    bk.Tri(u, v, w, new Vector2(pc[0].p.x / 12f, pc[0].p.z / 12f), new Vector2(pc[q].p.x / 12f, pc[q].p.z / 12f), new Vector2(pc[q + 1].p.x / 12f, pc[q + 1].p.z / 12f)); MsSheetTris++;
                }
            }
        }
        /// <summary>msA less a convex polygon (anticlockwise), each edge held in by its inset.</summary>
        static void MsLess(int n, System.Func<int, Vector2> at, System.Func<int, float> inset)
        {
            msB.Clear(); bool cut = false;
            foreach (var pc in msA)
            {
                var ins = pc; for (int k = 0; k < n && ins.Count >= 3; k++) ins = SpHalf(ins, at(k), at((k + 1) % n), inset(k), true);
                if (ins.Count < 3 || SpArea3(ins) < 1e-5f) { msB.Add(pc); continue; }
                cut = true; var rest = pc;
                for (int k = 0; k < n && rest.Count >= 3; k++) { var outp = SpHalf(rest, at(k), at((k + 1) % n), inset(k), false); if (outp.Count >= 3 && SpArea3(outp) > 1e-5f) msB.Add(outp); rest = SpHalf(rest, at(k), at((k + 1) % n), inset(k), true); }
            }
            if (!cut) return; msA.Clear(); msA.AddRange(msB);
        }

        /// <summary>A median's end slopes down (PHYSICS, 12-25: a car that met the blunt end of the median on Old Statesville Road flew 35 ft up; the end stood as a steep face
        /// of the full 15 cm across the whole width): over the last SlopeNoseM the island comes down from its full height to a lip of about 2 cm at the tip, on its own
        /// rounded outline. Only a true end of an island; a street's crossing, a joint with a bridge or with other land keeps its height. PSX_CITY_SLOPENOSE: on, 0 = off; OFF: the tiles as before.</summary>
        static readonly bool SlopeNoseOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SLOPENOSE") != "0";
        const float SlopeNoseM = 1.8f, SlopeTipK = 0.25f, SlopeMaxW = 3.05f, SlopeLookM = 10f; static float snA, snB, snT;
        /// <summary>Which ends slope, by the street photos of 2018 and 2019: a narrow island of bare concrete comes down to the pavement (East Woodlawn Road, Stonewall Street at Davidson);
        /// a planted median keeps its full kerb round the end (Stonewall Street at Caldwell). Ten feet wide at the most, concrete over its last 33 ft.</summary>
        static bool SnSlopes(MsRun R, int end, int d)
        {
            for (int i = end; i >= 0 && i < R.n && Mathf.Abs(R.S[i] - R.S[end]) <= SlopeLookM; i += d) { if (R.st[i] != MsIsland) break; if (R.top[i] != MedianTopConcrete || R.eB[i] - R.eA[i] > SlopeMaxW) return false; }
            return true;
        }
        /// <summary>The rows across one island from end to end: at each the kerb's foot, face top and nose on both sides.</summary>
        static void MsRows(MsRun R, int a, int b, bool noseA, bool noseB)
        {
            float L = R.S[b] - R.S[a], wa = R.eB[a] - R.eA[a], wb = R.eB[b] - R.eA[b];
            float ra = noseA ? Mathf.Min(0.5f * wa, MsNoseM) : 0f, rb = noseB ? Mathf.Min(0.5f * wb, MsNoseM) : 0f; float f = ra + rb > 0.9f * L ? 0.9f * L / (ra + rb) : 1f; ra *= f; rb *= f; const int N = 7; snT = Mathf.Min(SlopeNoseM, 0.35f * L); bool slA = noseA && SnSlopes(R, a, 1), slB = noseB && SnSlopes(R, b, -1); snA = slA ? R.S[a] + snT : float.MinValue; snB = slB ? R.S[b] - snT : float.MaxValue;
            if (noseA) for (int k = 0; k < N; k++) msRow.Add(MsAt(R, a, b, R.S[a], +1, ra, 0.5f * Mathf.PI * k / N));
            float s0 = R.S[a] + ra, s1 = R.S[b] - rb;
            if (noseA) msRow.Add(MsAt(R, a, b, s0, 0, 0f, 0f)); else msRow.Add(MsAt(R, a, b, R.S[a], 0, 0f, 0f));
            if (!SlopeNoseOn) { for (int i = a + 1; i < b; i++) if (R.keep[i] && R.S[i] > s0 + 0.3f && R.S[i] < s1 - 0.3f) msRow.Add(MsAt(R, a, b, R.S[i], 0, 0f, 0f)); }
            else
            {
                float last = s0; void Put(float S) { if (S > last + 0.15f && S < s1 - 0.15f) { msRow.Add(MsAt(R, a, b, S, 0, 0f, 0f)); last = S; } } bool pa = !slA, pb = !slB;
                for (int i = a + 1; i < b; i++) { if (!pa && snA <= R.S[i]) { Put(snA); pa = true; } if (!pb && snB <= R.S[i]) { Put(snB); pb = true; } if (R.keep[i] && R.S[i] > s0 + 0.3f && R.S[i] < s1 - 0.3f) Put(R.S[i]); }
                if (!pa) Put(snA); if (!pb) Put(snB);
            }
            msRow.Add(MsAt(R, a, b, s1, 0, 0f, 0f));
            if (noseB) for (int k = N - 1; k >= 0; k--) msRow.Add(MsAt(R, a, b, R.S[b], -1, rb, 0.5f * Mathf.PI * k / N));
        }

        static MsRow MsAt(MsRun R, int a, int b, float S, int nose, float r, float th)
        {
            var row = new MsRow { S = S, nose = nose != 0 && th == 0f }; float c = Mathf.Cos(th), s = Mathf.Sin(th);
            for (int ring = 0; ring < 3; ring++)
            {
                float off = ring == 0 ? 0f : ring == 1 ? CurbFaceOut : CurbNoseOut, S1 = S, ins = off; if (nose != 0) { float q = Mathf.Max(0.02f, r - off); S1 = S + nose * (r - q * c); ins = r - q * s; }
                // between the two stations round S1
                float x = Mathf.Clamp(S1 - (DeckJointOn ? R.i0 : R.S[0]), 0f, R.n - 1); int i = Mathf.Clamp(Mathf.FloorToInt(x), a, Mathf.Max(a, b - 1)); int j = Mathf.Min(i + 1, b); float t = R.S[j] > R.S[i] ? Mathf.Clamp01((S1 - R.S[i]) / (R.S[j] - R.S[i])) : 0f;
                Vector3 A = Vector3.Lerp(R.V(i, R.eA[i], 0f), R.V(j, R.eA[j], 0f), t), B = Vector3.Lerp(R.V(i, R.eB[i], 0f), R.V(j, R.eB[j], 0f), t); float w = Mathf.Max(0.1f, new Vector2(B.x - A.x, B.z - A.z).magnitude), k = Mathf.Lerp(R.k[i], R.k[j], t); if (SlopeNoseOn && snT > 0.05f) k *= Mathf.Clamp(1f - Mathf.Max(snA - S1, S1 - snB) / snT * (1f - SlopeTipK), SlopeTipK, 1f);
                ins = Mathf.Min(ins, 0.49f * w); float up = ring == 0 ? -RoadsideRules.EdgeDropM : Mathf.Lerp(-RoadsideRules.EdgeDropM, ring == 1 ? CurbFaceH : CurbH, k); var pa = Vector3.Lerp(A, B, ins / w); var pb = Vector3.Lerp(B, A, ins / w); pa.y += up; pb.y += up;
                if (ring == 0) { row.a0 = pa; row.b0 = pb; row.k = k; row.i = t < 0.5f ? i : j; row.top = R.top[i]; if (nose == 0) { row.a = Vector3.LerpUnclamped(A, B, -0.10f / w); row.b = Vector3.LerpUnclamped(B, A, -0.10f / w); row.a.y = A.y - 0.05f; row.b.y = B.y - 0.05f; } else { row.a = pa; row.b = pb; row.a.y -= 0.025f; row.b.y -= 0.025f; } }
                else if (ring == 1) { row.a1 = pa; row.b1 = pb; } else { row.a2 = pa; row.b2 = pb; }
            }
            return row;
        }

        static void MsSpan(in MsRow p, in MsRow q, Vector3 o, Bucket sheet)
        {
            bool kerb = p.k > 0f || q.k > 0f; float u0 = p.S / WalkTexM, u1 = q.S / WalkTexM; if (Mathf.Abs(u1 - u0) < 1e-4f) u1 = u0 + Vector3.Distance(p.a0, q.a0) / WalkTexM;
            // under the road's edge, so no slit shows between the drawn edge and the kerb's foot
            void Skirt(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { if (MsArea(a, b, c) == 0f && MsArea(a, c, d) == 0f) return; sheet.Up(a - o, b - o, c - o, d - o, new Vector2(a.x / 12f, a.z / 12f), new Vector2(b.x / 12f, b.z / 12f), new Vector2(c.x / 12f, c.z / 12f), new Vector2(d.x / 12f, d.z / 12f)); }
            Skirt(p.a, p.a0, q.a0, q.a); Skirt(p.b, p.b0, q.b0, q.b);
            if (kerb)
            {
                MsKerb(p.a0, p.a1, p.a2, q.a0, q.a1, q.a2, u0, u1, o); MsKerb(p.b0, p.b1, p.b2, q.b0, q.b1, q.b2, u0, u1, o);
            }
            int top = p.top; var tb = MedianTopBucket(top); Vector3 A = kerb ? p.a2 : p.a0, B = kerb ? p.b2 : p.b0, C = kerb ? q.b2 : q.b0, D = kerb ? q.a2 : q.a0;
            tb.Up(A - o, B - o, C - o, D - o, MedianTopUV(top, A.x, A.z), MedianTopUV(top, B.x, B.z), MedianTopUV(top, C.x, C.z), MedianTopUV(top, D.x, D.z)); MsSolidTris += kerb ? 10 : 2;
            if (groundLog != null) { groundLog.Add((groundTag + " median solid", A, B, C)); groundLog.Add((groundTag + " median solid", A, C, D)); }
        }
        static void MsKerb(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 q0, Vector3 q1, Vector3 q2, float u0, float u1, Vector3 o)
        {
            CurbFaceQuad(WalkBucket, p0 - o, p1 - o, q1 - o, q0 - o, u0, u1); MsDrawnKerb(p0, p2, q0, q2, u0, u1, o);
            WalkBucket.Up(p1 - o, p2 - o, q2 - o, q1 - o, new Vector2(u0, walkBandV[1]), new Vector2(u0, walkBandV[2]), new Vector2(u1, walkBandV[2]), new Vector2(u1, walkBandV[1]));
        }
        /// <summary>The flat middle of a wide island's end: its kerb straight across. (A rounded tip of an island under 2.5 m left 3 to 5 cm of it out, a slit to the grass below: laid with the sloped nose.)</summary>
        static void MsEnd(in MsRow p, in MsRow next, Vector3 o)
        {
            MsNoses++; if (p.k <= 0f) return; float w = Vector3.Distance(p.a0, p.b0); if (w < (SlopeNoseOn ? 0.002f : 0.05f)) return; MsKerb(p.a0, p.a1, p.a2, p.b0, p.b1, p.b2, 0f, w / WalkTexM, o); MsSolidTris += 4;
        }

        /// <summary>The beds' plants (CityMeshes.MedianDress' own recipe: ornamental grass, low shrubs or bare mulch by the block), on both
        /// halves of the island.</summary>
        static void MsPlants(CityMap map, MsRun R, int a, int b, Vector2 min, Vector2 max, Vector3 org)
        {
            if (!MedianPlantsOn) return; float density = CityUnderstory.Density;
            for (int st = Mathf.CeilToInt(R.S[a] / MedianPlantStepM); st * MedianPlantStepM < R.S[b]; st++)
            {
                float S = st * MedianPlantStepM; int i = Mathf.Clamp(Mathf.FloorToInt(S - R.S[0]), a, b - 1); if (R.top[i] != MedianTopBed || R.k[i] < 0.99f) continue; float t = Mathf.Clamp01((S - R.S[i]) / Mathf.Max(0.01f, R.S[i + 1] - R.S[i]));
                bool in0 = true; for (int j = -2; j <= 2; j++) { int q = i + j; in0 &= q >= a && q <= b && R.top[q] == MedianTopBed; } if (!in0) continue;
                Vector3 A = Vector3.Lerp(R.V(i, R.eA[i], CurbH), R.V(i + 1, R.eA[i + 1], CurbH), t), B = Vector3.Lerp(R.V(i, R.eB[i], CurbH), R.V(i + 1, R.eB[i + 1], CurbH), t); float w = 0.5f * new Vector2(B.x - A.x, B.z - A.z).magnitude, inMin = CurbNoseOut + MedianPlantInM; if (w < inMin + 0.1f) continue;
                int block = Mathf.FloorToInt(S / MedianBlockM);
                for (int half = 0; half < 2; half++)
                {
                    int key = half == 0 ? R.e[i] : R.tw[i]; float bt = CityTrees.Hash01(key, block, 700); int kind = bt < 0.55f ? 0 : bt < 0.80f ? 1 : 2; if (kind == 2 || (kind == 1 && (st & 1) != 0)) continue; int rows = kind == 0 && w - inMin > 0.9f ? 2 : 1; Vector3 E = half == 0 ? A : B, F = half == 0 ? B : A; var dir = new Vector2(F.x - E.x, F.z - E.z).normalized;
                    for (int row = 0; row < rows; row++)
                    {
                        int salt = 710 + row * 10; if (CityTrees.Hash01(key, st, salt) >= (kind == 0 ? 0.92f : 0.8f) * density) continue;
                        float lat = Mathf.Lerp(inMin, w, (row + CityTrees.Hash01(key, st, salt + 1)) / rows), along = (CityTrees.Hash01(key, st, salt + 2) - 0.5f) * 0.5f;
                        var foot = new Vector3(E.x + dir.x * lat - dir.y * along, Mathf.Lerp(E.y, F.y, lat / (2f * w)), E.z + dir.y * lat + dir.x * along); if (foot.x < min.x || foot.x >= max.x || foot.z < min.y || foot.z >= max.y) continue;
                        float h2 = CityTrees.Hash01(key, st, salt + 3), h3 = CityTrees.Hash01(key, st, salt + 4); int cell; float scale;
                        if (kind == 0) { cell = h2 < 0.7f ? CityUnderstory.CellSwitchgrass : CityUnderstory.CellFescue; scale = 0.95f + 0.4f * h3; } else { cell = h2 < 0.6f ? CityUnderstory.CellInkberry : CityUnderstory.CellAzalea; scale = 0.5f + 0.2f * h3; }
                        CityUnderstory.Card(mpV, mpN, mpUV, mpT, foot - org, cell, scale, CityTrees.Hash01(key, st, salt + 5) * 180f); MedianPlantCount++;
                    }
                }
            }
        }

        /// <summary>The median's tree rows stand on the solid's own top; one left in an opening goes.</summary>
        static void MsTrees(TileMeshes tm, Vector3 o)
        {
            for (int k = tm.streetTrees.Count - 1; k >= 0; k--)
            {
                var t = tm.streetTrees[k]; if (t.dress != DressMedian) continue; var w = new Vector2(t.foot.x + o.x, t.foot.z + o.z); if (!MsIn(w.x, t.foot.y + o.y, w.y)) continue; bool on = false;
                foreach (var R in msRuns)
                {
                    for (int i = 0; i + 1 < R.n && !on; i++)
                    {
                        if (R.st[i] != MsIsland || R.st[i + 1] != MsIsland || (R.P[i] - w).sqrMagnitude > 1600f) continue; var T = new Vector2(R.N[i].y, -R.N[i].x); float al = Vector2.Dot(w - R.P[i], T); if (al < 0f || al > R.S[i + 1] - R.S[i] + 0.05f) continue; float d = Vector2.Dot(w - R.P[i], R.N[i]);
                        if (d < R.eA[i] + 0.8f || d > R.eB[i] - 0.8f) continue; on = true; t.foot = new Vector3(t.foot.x, R.Y(i, d) + Mathf.Lerp(-RoadsideRules.EdgeDropM, CurbH, R.k[i]) - o.y, t.foot.z); tm.streetTrees[k] = t;
                    }
                    if (on) break;
                }
                if (!on && ipNow.Count > 0 && IpTree(w, o, ref t)) { tm.streetTrees[k] = t; on = true; }
                if (!on) tm.streetTrees.RemoveAt(k);
            }
        }
    }
}
