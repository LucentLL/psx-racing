using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE THIRD ROAD OF A SPLIT ENDS ON THE SAME LINE AS THE FIRST TWO (CROSSING 144, 12-25; South Boulevard n12883 and US 74 n3583, both from PHYSICS' cars that flew there). Where one road
    /// becomes two and no junction is drawn, the road and one of the two run on through a common end line. The third was cut square to its own first metre and at its own width, which gave two steps:
    ///   ITS ANGLE   its outer corner lay up to 7 m over the road's pavement (a split of 30 to 40 degrees), and on a grade that corner is not at the road's height: an upright edge of 11 cm across the
    ///               lanes of South Boulevard. (The older cure, R11MitrePoke, pushed that corner down only where the road's FIRST piece lay under it; here that piece is 2 m long.) The third road's
    ///               end now lies on the road's own end line, and its cross sections turn back to square over the next metres.
    ///   ITS WIDTH   two lanes more began square across the way (US 74: 6.9 m of pavement with an upright front, 9.5 in over the grass). The narrower side now widens over a taper on the way to the
    ///               meeting: 25 to 1 on a freeway or expressway, 12 to 1 on a street, as long as there is room.
    /// PSX_CITY_BRANCHEND=0: as before.
    /// </summary>
    public static partial class LineModel
    {
        public static bool BranchEndOn = System.Environment.GetEnvironmentVariable("PSX_CITY_BRANCHEND") != "0";
        /// <summary>The audit's list (kind, node, x, z, third road, the road, angle or width, metres, height step it had, name); null: not kept.</summary>
        public static List<string> BeTell = System.Environment.GetEnvironmentVariable("PSX_BE_TELL") == "1" ? new List<string>() : null;
        public static int BePlanned, BeTurned, BeWidened, BeFlared, BeNoRoom, BeShort, BeKept;
        /// <summary>SPLITS WHOSE HALVES CARRY ANOTHER NAME (CROSSING 144, 12-25; NC 51 n8626: "Pineville-Matthews Road" becomes two one-way halves called "NC 51"). The exporter's list of splits asks for one
        /// name on all three roads, so 20 splits were no splits for the line model: the one-way half that runs on was taken for the whole road, and the two-way road lost its other half (35 ft of pavement began
        /// square in the grass, and the creek bridge was two lanes wide in place of four). The same rule as tools/city/lib/splits.mjs without the name: three arms, one two-way road, one half leaving, one
        /// arriving, both pointing away from it, no ramp. PSX_CITY_SPLITNAME=0: only the list.</summary>
        /// <summary>The three roads of a split have one asphalt (CityMeshes.LfJointAges). PSX_CITY_SPLITAGE=0: each name its own.</summary>
        public static bool SplitAgeOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SPLITAGE") != "0";
        public static int SplitAges;
        internal static bool BeDone(int n) => beNodes.Contains(n);
        public static bool SplitNameOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SPLITNAME") != "0";
        public static int SplitNamed;
        public static void AddNamedSplits(CityMap map)
        {
            SplitNamed = 0; if (!SplitNameOn || map.splt == null) return;
            var arms = new List<CityMap.Edge>[map.nodes.Length]; foreach (var e in map.edges) if (e.a != e.b) { (arms[e.a] ??= new List<CityMap.Edge>(4)).Add(e); (arms[e.b] ??= new List<CityMap.Edge>(4)).Add(e); }
            var have = new HashSet<int>(); foreach (var sp in map.splt) have.Add(sp.node); var more = new List<Split>();
            Vector2 Out(CityMap.Edge e, int n) => (e.a == n ? e.TangentAt(0f) : -e.TangentAt(e.length)).normalized;
            for (int n = 0; n < arms.Length; n++)
            {
                var l = arms[n]; if (l == null || l.Count != 3 || have.Contains(n)) continue; CityMap.Edge U = null, A = null, B = null; bool ok = true;
                foreach (var e in l) if (e.link) ok = false; else if (!e.oneway) { if (U != null) ok = false; U = e; } else if (e.a == n) { if (A != null) ok = false; A = e; } else { if (B != null) ok = false; B = e; }
                if (!ok || U == null || A == null || B == null) continue; var du = Out(U, n); if (Vector2.Dot(du, Out(A, n)) > -0.5f || Vector2.Dot(du, Out(B, n)) > -0.5f) continue;
                float wA = U.width * A.width / (A.width + B.width), wB = U.width - wA, mph = SpeedMph(U);
                more.Add(new Split { node = n, u = U.index, a = A.index, b = B.index, offA = -U.width / 2f + wA / 2f, offB = U.width / 2f - wB / 2f, rate = Mathf.Max(10f, mph <= 40f ? mph * mph / 60f : mph) }); SplitNamed++;
            }
            if (more.Count == 0) return; var all = new List<Split>(map.splt); all.AddRange(more); map.splt = all.ToArray(); Debug.Log($"[City] CROSSING 144, splits whose halves carry another name: {SplitNamed} added to {have.Count}");
        }
        sealed class BeEnd { public float turn, len, d0; public float[] p, m; }   // p, m: how much further out (m) along the turned section the edge lies on each side, node first; d0: this piece begins so far from the node (the bend runs on over plain joints)
        static readonly HashSet<int> beNodes = new HashSet<int>();   // the splits done here (LineModel.SplitTaper leaves them alone)
        static Dictionary<int, BeEnd[]> beOf;   // road -> what its a end and its b end are turned by

        /// <summary>The road's own way round s, from a metre before to a metre after it.</summary>
        static Vector2 BeOwn(CityMap.Edge e, float s)
        {
            // over a plain joint the next piece's metre counts, so that both pieces have one section there
            Vector2 At(float x) { if (beMap != null && (x < 0f || x > e.length)) { int n = x < 0f ? e.a : e.b; var es = beMap.nodeEdges[n]; if (es != null && es.Count == 2) { var o = beMap.edges[es[0] == e.index ? es[1] : es[0]]; if (o != e && o.a != o.b && o.oneway == e.oneway) { float d = x < 0f ? -x : x - e.length; return o.PointAt(o.a == n ? Mathf.Min(d, o.length) : Mathf.Max(0f, o.length - d)); } } } return e.PointAt(Mathf.Clamp(x, 0f, e.length)); }
            var d2 = At(s + 1f) - At(s - 1f); if (d2.sqrMagnitude < 1e-6f) d2 = e.TangentAt(s); d2.Normalize(); return new Vector2(-d2.y, d2.x);
        }
        static CityMap beMap;
        /// <summary>The place d metres from node n along e, on over plain joints; flip: that piece runs the other way than e does.</summary>
        static CityMap.Edge BeAt(CityMap.Edge e, int n, float d, out float s, out bool flip)
        {
            bool first = e.a == n; int near = n;
            for (int guard = 0; guard < 12 && d > e.length; guard++) { int far = e.a == near ? e.b : e.a; var es = beMap.nodeEdges[far]; if (es == null || es.Count != 2) break; var x = beMap.edges[es[0] == e.index ? es[1] : es[0]]; if (x == e || x.a == x.b || x.oneway != e.oneway || x.roundabout) break; d -= e.length; e = x; near = far; }
            d = Mathf.Min(d, e.length); s = e.a == near ? d : e.length - d; flip = (e.a == near) != first; return e;
        }
        static float BeLong(CityMap.Edge e, int n, float most)
        {
            float d = 0f; int near = n; for (int guard = 0; guard < 12 && d < most; guard++) { d += e.length; int far = e.a == near ? e.b : e.a; var es = beMap.nodeEdges[far]; if (es == null || es.Count != 2) break; var x = beMap.edges[es[0] == e.index ? es[1] : es[0]]; if (x == e || x.a == x.b || x.oneway != e.oneway || x.roundabout) break; e = x; near = far; }
            return Mathf.Min(d, most);
        }
        static Vector2 BeRot(Vector2 v, float a) { float c = Mathf.Cos(a), q = Mathf.Sin(a); return new Vector2(v.x * c - v.y * q, v.x * q + v.y * c); }
        /// <summary>Is the cross section of e at s turned towards a split's end line?</summary>
        public static bool BranchEndNormal(CityMap.Edge e, float s, out Vector2 left)
        {
            left = default; if (beOf == null || !beOf.TryGetValue(e.index, out var b)) return false;
            for (int k = 0; k < 2; k++)
            {
                var x = b[k]; if (x == null) continue; float d = x.d0 + (k == 0 ? s : e.length - s); if (d >= x.len) continue;
                left = BeRot(BeOwn(e, s), x.turn * (1f - Mathf.Max(0f, d) / x.len)); return true;
            }
            return false;
        }
        /// <summary>How much further out along its turned section the outer edge lies, so that the edge itself stays where it was.</summary>
        static float BeExtra(CityMap.Edge e, float s, int side)
        {
            if (beOf == null || !beOf.TryGetValue(e.index, out var b)) return 0f;
            for (int k = 0; k < 2; k++) { var x = b[k]; if (x == null) continue; var a = side > 0 ? x.p : x.m; if (a == null) continue; float d = x.d0 + (k == 0 ? s : e.length - s); if (d < x.len) { float u = Mathf.Max(0f, d) / x.len * (a.Length - 1); int i = Mathf.Min((int)u, a.Length - 2); return a[i] + (a[i + 1] - a[i]) * (u - i); } }
            return 0f;
        }
        static void BePut(CityMap.Edge e, int n, float turn, float len, float[] p, float[] m)
        {
            beOf ??= new Dictionary<int, BeEnd[]>(); float d0 = 0f; int near = n; bool first = e.a == n;
            for (int guard = 0; guard < 12 && d0 < len - 0.05f; guard++)
            {
                if (!beOf.TryGetValue(e.index, out var b)) beOf[e.index] = b = new BeEnd[2]; bool same = (e.a == near) == first; b[e.a == near ? 0 : 1] = new BeEnd { turn = turn, len = len, d0 = d0, p = same ? p : m, m = same ? m : p };
                d0 += e.length; int far = e.a == near ? e.b : e.a; var es = beMap.nodeEdges[far]; if (es == null || es.Count != 2) return; var x = beMap.edges[es[0] == e.index ? es[1] : es[0]]; if (x == e || x.a == x.b || x.oneway != e.oneway || x.roundabout) return; e = x; near = far;
            }
        }
        /// <summary>What a turned section needs more on a side of width w on a straight road (w over the cosine).</summary>
        static float[] BeStraight(float w, float turn, float len) { int m = Mathf.Max(5, Mathf.CeilToInt(len / 0.5f) + 1); var a = new float[m]; for (int i = 0; i < m; i++) a[i] = w * (1f / Mathf.Cos(turn * (1f - i / (m - 1f))) - 1f); return a; }

        /// <summary>The outer edge of e from node n on, about a station a metre, over plain joints; o: roughly which way out. square: as it was before the end was turned.</summary>
        static List<StAt> BeWalk(CityMap map, CityMap.Edge e, int n, Vector2 o, float reach, bool square)
        {
            var r = new List<StAt>(64); int near = n; float d0 = 0f;
            for (int guard = 0; guard < 12; guard++)
            {
                int m = Mathf.Max(1, Mathf.CeilToInt(e.length));
                for (int i = r.Count == 0 ? 0 : 1; i <= m; i++)
                {
                    float d = e.length * i / m, s = e.a == near ? d : e.length - d; if (d0 + d > reach) return r; var l = square ? BeOwn(e, s) : SectionLeft(e, s); int side = Vector2.Dot(l, o) >= 0f ? 1 : -1; Extents(e, s, out float eM, out float eP);
                    o = l * side; r.Add(new StAt { e = e, s = s, side = side, c = e.PointAt(s), o = o, ext = (side > 0 ? eP : eM) - (square ? BeExtra(e, s, side) : 0f) });
                }
                d0 += e.length; int far = e.a == near ? e.b : e.a; var es = map.nodeEdges[far]; if (es == null || es.Count != 2) return r; var x = map.edges[es[0] == e.index ? es[1] : es[0]]; if (x == e || x.a == x.b || x.oneway != e.oneway || x.roundabout) return r; e = x; near = far;
            }
            return r;
        }
        /// <summary>Where the ray from c along o meets the line q, nearest to the distance want; at: how far along the line (points).</summary>
        static bool BeRay(List<Vector2> q, Vector2 c, Vector2 o, float want, out float t, out float at)
        {
            t = at = 0f; float best = float.MaxValue;
            for (int i = 0; i + 1 < q.Count; i++)
            {
                Vector2 v = q[i + 1] - q[i], w = q[i] - c; float k = o.x * v.y - o.y * v.x; if (Mathf.Abs(k) < 1e-6f) continue; float a = (w.x * v.y - w.y * v.x) / k, u = (w.x * o.y - w.y * o.x) / k;
                if (u < -1e-4f || u > 1.0001f || a < 0.2f) continue; float x = Mathf.Abs(a - want); if (x < best) { best = x; t = a; at = i + u; }
            }
            return best < 6f;
        }
        static List<Vector2> BeLine(List<StAt> w, float back) { var q = new List<Vector2>(w.Count + 1); if (back > 0f && w.Count > 1) { var d = (w[1].Q - w[0].Q).normalized; q.Add(w[0].Q - d * back); } foreach (var x in w) q.Add(x.Q); return q; }
        /// <summary>The height of a road d metres from node n, on over plain joints (South Boulevard's first piece is 2 m long).</summary>
        static float BeYAt(CityMap map, CityMap.Edge e, int n, float d)
        {
            for (int guard = 0; guard < 6 && d > e.length; guard++) { int far = e.a == n ? e.b : e.a; var es = map.nodeEdges[far]; if (es == null || es.Count != 2) break; var x = map.edges[es[0] == e.index ? es[1] : es[0]]; if (x == e || x.a == x.b) break; d -= e.length; e = x; n = far; }
            d = Mathf.Min(d, e.length); return e.YAt(e.a == n ? d : e.length - d);
        }
        static void BeSamples(CityMap.Edge e, float sMin, float sMax, List<float> into)
        {
            if (!beOf.TryGetValue(e.index, out var b)) return;
            for (int k = 0; k < 2; k++) if (b[k] != null) { float ln = Mathf.Min(b[k].len - b[k].d0, e.length); int m = Mathf.Max(2, Mathf.CeilToInt(ln / 1.25f)); for (int i = 1; i <= m; i++) { float d = ln * i / m, s = k == 0 ? d : e.length - d; if (s > sMin + 0.5f && s < sMax - 0.5f) into.Add(s); } }
        }
        public static bool KeepIsleOn = System.Environment.GetEnvironmentVariable("PSX_CITY_KEEPISLE") != "0"; internal static int BeIsle;
        internal static void BranchEndsClear() { BeIsle = 0; BePlanned = 0; beOf = null; beNodes.Clear(); BeTurned = BeWidened = BeFlared = BeNoRoom = BeShort = BeKept = 0; BeTell?.Clear(); }

        /// <summary>One split (CityMeshes.BranchEnds finds them): K, the third road, at node n; endLine: the left normal of the end line the other two share (any sign). Part 1: the angle; part 2, after every other taper: the width.</summary>
        internal static void BranchEnd(CityMap map, int n, CityMap.Edge K, CityMap.Edge H, CityMap.Edge U, Vector2 endLine, int part, System.Func<Vector2, HashSet<int>, bool> free)
        {
            beMap = map; bool kA = K.a == n; float sK = kA ? 0f : K.length, sU = U.a == n ? 0f : U.length, sH = H.a == n ? 0f : H.length; Vector2 at = map.nodes[n];
            if (refugeEdge.ContainsKey(K.index) || splitFrameEdge.ContainsKey(K.index)) return;   // (its island's axis cuts it already)
            Vector2 Out(CityMap.Edge e) => e.a == n ? e.TangentAt(0f) : -e.TangentAt(e.length); Vector2 Far(CityMap.Edge e, float d) => e.PointAt(e.a == n ? Mathf.Min(d, e.length) : Mathf.Max(0f, e.length - d));
            var oK = Out(K); if (Vector2.Dot(oK, -Out(U)) < 0.5f) return;
            // the side of K away from H, on the ground and in K's and U's own frames
            var dK = Far(K, 25f) - Far(H, 25f); var perp = new Vector2(-oK.y, oK.x); if (Vector2.Dot(perp, dK) < 0f) perp = -perp;
            var own = BeOwn(K, sK); float side = Vector2.Dot(own, perp) >= 0f ? 1f : -1f; var line = endLine.normalized; if (Vector2.Dot(line, own) < 0f) line = -line;
            float turn = Vector2.SignedAngle(own, line) * Mathf.Deg2Rad; Extents(K, sK, out float kM, out float kP); float wK = (side > 0f ? kP : kM) - BeExtra(K, sK, side > 0f ? 1 : -1); var inv = System.Globalization.CultureInfo.InvariantCulture;
            // its outer corner is hidden under H (a ramp that leaves at a small angle): nothing to see there
            { var c = at + own * side * wK; var ho = BeOwn(H, sH); var hn = Vector2.Dot(ho, perp) < 0f ? -ho : ho; Extents(H, sH, out float hM, out float hP); float hw = Vector2.Dot(hn, ho) > 0f ? hP : hM; if (Vector2.Dot(c - at, hn) < hw + 0.25f) return; }
            if (part == 1)
            {
                float lap = wK * Mathf.Sin(Mathf.Abs(turn)); if (lap <= 0.15f || Mathf.Abs(turn) >= 1.05f) return;
                float need = wK * Mathf.Abs(turn), most = 0.9f * BeLong(K, n, 60f), len = Mathf.Min(Mathf.Max(3f, 2.2f * need), most); var sq = BeLine(BeWalk(map, K, n, own * side, most + 20f, true), 25f); float[] hold = null;
                // the sections turn back to square as fast as they can without crossing each other, each as long as it takes to end on the edge the road had
                foreach (float by in new[] { 1.7f, 2.2f, 3f, 4f })
                {
                    float bend = Mathf.Min(Mathf.Max(3f, by * need / Mathf.Max(0.3f, Mathf.Cos(turn))), most); int m = Mathf.Max(5, Mathf.CeilToInt(bend / 0.5f) + 1); var x = new float[m]; float was = -1f; bool fits = true;
                    for (int i = 0; i < m && fits; i++) { float d = bend * i / (m - 1f); var e = BeAt(K, n, d, out float s, out bool flip); float sd = flip ? -side : side; Extents(e, s, out float eM, out float eP); float ext = sd > 0f ? eP : eM; fits = BeRay(sq, e.PointAt(s), BeRot(BeOwn(e, s), turn * (1f - d / bend)) * sd, ext / Mathf.Max(0.3f, Mathf.Cos(turn * (1f - d / bend))), out float r, out float q) && q > was; was = q; x[i] = r - ext; }
                    if (fits) { hold = x; len = bend; break; } if (bend >= most) break;
                }
                // the height the corner had over the road: K's own height there less the road's where the corner lay
                float dU = Mathf.Max(0f, Vector2.Dot(own * side * wK, Out(U))), high = K.YAt(sK) - BeYAt(map, U, n, dU); bool ok = len >= 1.25f * need; if (ok) { BePut(K, n, turn, len, side > 0f ? hold : null, side > 0f ? null : hold); BeTurned++; beNodes.Add(n); } else { BeShort++; return; }
                BeTell?.Add(string.Format(inv, "{9}\t{0}\t{1:0.0}\t{2:0.0}\te{3}\te{4}\t{5:0.0}\t{6:0.0}\t{7:0.000}\t{8}", n, at.x, at.y, K.index, U.index, turn * Mathf.Rad2Deg, lap, high, K.name, hold != null ? "turned" : "turned, edge not held"));
                // the other two are cut on that line too: their next sections come back to square as gently (a section a metre on, already square, lay behind the line at its outer end)
                foreach (var e in new[] { U, H })
                {
                    if (refugeEdge.ContainsKey(e.index) || splitFrameEdge.ContainsKey(e.index)) continue; float s0 = e.a == n ? 0f : e.length; var o0 = BeOwn(e, s0); var l0 = Vector2.Dot(line, o0) < 0f ? -line : line; float tn = Vector2.SignedAngle(o0, l0) * Mathf.Deg2Rad; if (Mathf.Abs(tn) < 0.06f || Mathf.Abs(tn) > 0.8f) continue;
                    Extents(e, s0, out float eM0, out float eP0); float nd = Mathf.Max(eM0, eP0) * Mathf.Abs(tn), ln = Mathf.Min(Mathf.Max(2f, 2.2f * nd), 0.9f * BeLong(e, n, 30f)); if (ln < 1.25f * nd) continue;
                    // the road on both sides; the half that runs through only on the side away from the third road
                    bool toP = Vector2.Dot(o0, line * side) > 0f; BePut(e, n, tn, ln, e == U || !toP ? BeStraight(eP0, tn, ln) : null, e == U || toP ? BeStraight(eM0, tn, ln) : null);
                }
                return;
            }
            // ---- the width ----
            var uw = BeWalk(map, U, n, line * side, 60f, false); var kw = BeWalk(map, K, n, line * side, 60f, false); if (uw.Count < 2 || kw.Count < 2) return; float wU = uw[0].ext, gap = kw[0].ext - wU;
            if (gap > 0.1f && Mathf.Abs(turn) > 0.14f && beNodes.Contains(n) && BeFlare(map, uw, kw, BeLine(BeWalk(map, K, n, own * side, 60f, true), 25f), free, out float corner, out float left, out float most2, out float back, out float on)) { BeFlared++; BeTell?.Add(string.Format(inv, "flared\t{0}\t{1:0.0}\t{2:0.0}\te{3}\te{4}\t{5:0.00}\t{6:0.0}\t{7:0.0}\t{8}\t{9:0} to {10:0} degrees", n, at.x, at.y, K.index, U.index, most2, back, on, K.name, corner, left)); return; }
            if (KeepCurbOn && KcCurbs.ContainsKey(((long)n << 32) | (uint)K.index)) { BeKept++; return; }   // (LANES 144) there the outer curb follows the county's own edge
            if (Mathf.Abs(gap) < 0.25f || Mathf.Abs(gap) > 11f) return;
            var N = gap > 0f ? U : K; float w = Mathf.Abs(gap), rate = N.cls >= 4 ? 25f : 12f, want = Mathf.Clamp(w * rate, 6f, 180f);
            // out along the narrower road, a station every 2 m, over plain joints: how far is there room for the widening?
            var st = new List<(CityMap.Edge e, float s, float side, float d)>(96); { var e = N; int near = n; Vector2 o = line * side; float d0 = 0f; for (int guard = 0; guard < 10 && d0 < want; guard++) { int m = Mathf.Max(1, Mathf.CeilToInt(e.length / 2f)); for (int i = 0; i <= m; i++) { float d = e.length * i / m, s = e.a == near ? d : e.length - d; var l = SectionLeft(e, s); float sg = Vector2.Dot(l, o) >= 0f ? 1f : -1f; o = l * sg; st.Add((e, s, sg, d0 + d)); } d0 += e.length; int far = e.a == near ? e.b : e.a; var es = map.nodeEdges[far]; if (es == null || es.Count != 2) break; var x = map.edges[es[0] == e.index ? es[1] : es[0]]; if (x == e || x.a == x.b || x.oneway != e.oneway || x.roundabout) break; e = x; near = far; } }
            var mine = new HashSet<int>(); foreach (var q in st) mine.Add(q.e.index);
            float room = st[st.Count - 1].d, L = Mathf.Min(want, room);
            for (int pass = 0; pass < 2; pass++)
                foreach (var q in st)
                {
                    if (q.d >= L) break; if (q.e.tunnel) { L = q.d; break; }
                    float x = w * (1f - q.d / L); if (x < 0.2f) break; Extents(q.e, q.s, out float eM, out float eP); var o = SectionLeft(q.e, q.s) * q.side; float ext = q.side > 0f ? eP : eM;
                    if (!free(q.e.PointAt(q.s) + o * (ext + x + 0.4f), mine) || !free(q.e.PointAt(q.s) + o * (ext + 0.5f * x), mine)) { L = q.d; break; }
                }
            // (12-25) an island of the split itself: where the widening would take over a quarter of the land up to the next road, that land is a surveyed island, not room. At Sam Wilson Road (n17414) half of it was
            // paved over and the rest, too small for its curb, was a hole with grass in it. PSX_CITY_KEEPISLE=0: as before
            float took = 0f, isle = 0f;
            if (KeepIsleOn) foreach (var q in st)
                {
                    if (q.d >= L) break; float x = w * (1f - q.d / L); if (x < 0.4f) break; Extents(q.e, q.s, out float eM, out float eP); var o = SectionLeft(q.e, q.s) * q.side; var c = q.e.PointAt(q.s) + o * (q.side > 0f ? eP : eM);
                    float land = 0f; for (float y = x + 0.5f; y <= 12f; y += 0.5f) if (!free(c + o * y, mine)) { land = y - 0.3f; break; } if (land > 0f && x / land > took) { took = x / land; isle = land; }
                }
            if (took > 0f) BeTell?.Add(string.Format(inv, "land\t{0}\t{1:0.0}\t{2:0.0}\te{3}\te{4}\t{5:0.00}\t{6:0.00}\t{7:0.0}\t{8}", n, at.x, at.y, K.index, U.index, gap, took, isle, N.name));
            if (took > 0.25f) { BeIsle++; return; }
            if (L < Mathf.Max(4f, 3f * w)) { BeNoRoom++; BeTell?.Add(string.Format(inv, "no room\t{0}\t{1:0.0}\t{2:0.0}\te{3}\te{4}\t{5:0.00}\t{6:0.0}\t{7:0.0}\t{8}", n, at.x, at.y, K.index, U.index, gap, L, want, N.name)); return; }
            stW ??= new Dictionary<int, StW>(); BeWidened++;
            foreach (var g in st)
            {
                if (g.d > L + 2f) break; var e = g.e; if (!stW.TryGetValue(e.index, out var W)) stW[e.index] = W = new StW(); int m = Mathf.Max(1, Mathf.CeilToInt(e.length)); ref float[] arr = ref (g.side > 0f ? ref W.p : ref W.m); arr ??= new float[m + 1];
                int k = Mathf.Clamp(Mathf.RoundToInt(g.s / e.length * m), 0, m); float v = g.d >= L ? 0f : BeEase(w, g.d / L); arr[k] = Mathf.Max(arr[k], v);
            }
            // the metres between the 2 m stations
            foreach (var g in st) { if (g.d > L + 2f) break; if (!stW.TryGetValue(g.e.index, out var W)) continue; var a = g.side > 0f ? W.p : W.m; if (a == null) continue; for (int i = 1; i + 1 < a.Length; i++) if (a[i] == 0f && a[i - 1] > 0f && a[i + 1] > 0f) a[i] = 0.5f * (a[i - 1] + a[i + 1]); }
            BeTell?.Add(string.Format(inv, "widened\t{0}\t{1:0.0}\t{2:0.0}\te{3}\te{4}\t{5:0.00}\t{6:0.0}\t{7:0.0}\t{8}", n, at.x, at.y, K.index, N.index, gap, L, want, N.name));
        }
        /// <summary>The road's edge and the third road's edge cross before the end line: one corner in the curb, 43 degrees at South Boulevard. One curve instead, from b metres before the crossing to f metres past it; pavement is only added.</summary>
        static bool BeFlare(CityMap map, List<StAt> uw, List<StAt> kw, List<Vector2> sq, System.Func<Vector2, HashSet<int>, bool> free, out float corner, out float left, out float most, out float back, out float on)
        {
            corner = left = most = back = on = 0f; var uq = BeLine(uw, 0f); int ui = -1, ki = -1; Vector2 X = default;
            for (int i = 0; i + 1 < uq.Count && i < 25 && ui < 0; i++) for (int j = 0; j + 1 < sq.Count && j < 30; j++) if (StCross(uq[i], uq[i + 1], sq[j], sq[j + 1], out X)) { ui = i; ki = j; break; }
            if (ui < 0) return false;
            var seen = new List<Vector2>(); for (int i = uq.Count - 1; i > ui; i--) seen.Add(uq[i]); int x = seen.Count; seen.Add(X); for (int j = ki + 1; j < sq.Count; j++) seen.Add(sq[j]);
            var run = new float[seen.Count]; for (int i = 1; i < run.Length; i++) run[i] = run[i - 1] + (seen[i] - seen[i - 1]).magnitude; corner = StTurn(seen, x, 30f); if (corner < 6f) return false;
            Vector2 At(float d, out Vector2 dir) { int i = 0; while (i + 2 < run.Length && run[i + 1] < d) i++; dir = (seen[i + 1] - seen[i]).normalized; return Vector2.Lerp(seen[i], seen[i + 1], Mathf.InverseLerp(run[i], run[i + 1], d)); }
            // which way out is: from the road's middle to its edge
            var outw = uw[Mathf.Min(ui, uw.Count - 1)].o; var mine = new HashSet<int>(); foreach (var q in uw) mine.Add(q.e.index); foreach (var q in kw) mine.Add(q.e.index); List<Vector2> got = null; float best = corner - 1f + 0f;
            // every pair of lengths by its corner first (cheap), then the best that adds pavement only and has room
            var tries = new List<(float cost, float turn, float b, float f)>(36);
            List<Vector2> Curve(float b, float f, out int from, out int to, out float c)
            {
                var A = At(run[x] - b, out var ta); var B = At(run[x] + f, out var tb); c = (B - A).magnitude; var line = new List<Vector2>(seen.Count + 40); int ia = 0; while (run[ia] < run[x] - b) line.Add(seen[ia++]); from = line.Count;
                int m = Mathf.CeilToInt(c); for (int i = 0; i <= m; i++) { float u = i / (float)m, u2 = u * u, u3 = u2 * u; line.Add((2f * u3 - 3f * u2 + 1f) * A + (u3 - 2f * u2 + u) * c * ta + (3f * u2 - 2f * u3) * B + (u3 - u2) * c * tb); }
                to = line.Count - 1; for (int i = 0; i < seen.Count; i++) if (run[i] > run[x] + f) line.Add(seen[i]); return line;
            }
            foreach (float b in new[] { 5f, 8f, 12f, 17f, 23f, 30f })
                foreach (float f in new[] { 4f, 7f, 11f, 16f, 22f, 30f })
                {
                    if (run[x] - b < 6f || run[x] + f > run[run.Length - 1] - 6f) continue; var line = Curve(b, f, out int from, out int to, out _); float turn = StTurn(line, (from + to) / 2, 45f), cost = turn + 0.12f * (b + f); if (cost < best) tries.Add((cost, turn, b, f));
                }
            tries.Sort((p, q) => p.cost.CompareTo(q.cost));
            foreach (var y in tries)
            {
                if (y.cost >= best) break; var line = Curve(y.b, y.f, out int from, out int to, out _); bool ok = true; float wide = 0f; int j0 = 0, j1 = seen.Count - 2; while (j0 < j1 && run[j0 + 1] < run[x] - y.b - 2f) j0++; while (j1 > j0 && run[j1] > run[x] + y.f + 2f) j1--;
                for (int i = from + 1; i < to && ok; i++)
                {
                    // never inside what is there; how far out?
                    var p = line[i]; float near = float.MaxValue, sg = 1f; for (int j = j0; j <= j1; j++) { var v = seen[j + 1] - seen[j]; float h = Mathf.Clamp01(Vector2.Dot(p - seen[j], v) / Mathf.Max(1e-6f, v.sqrMagnitude)); var w = p - seen[j] - v * h; if (w.sqrMagnitude < near) { near = w.sqrMagnitude; var o = new Vector2(-v.y, v.x); if (Vector2.Dot(o, outw) < 0f) o = -o; sg = Mathf.Sign(Vector2.Dot(w, o)); } }
                    near = Mathf.Sqrt(near); if (sg < 0f && near > 0.12f) ok = false; wide = Mathf.Max(wide, sg * near); if (ok && sg > 0f && near > 0.15f) ok = free(p, mine);
                }
                if (ok && y.cost + wide < best) { best = y.cost + wide; got = line; left = y.turn; most = wide; back = y.b; on = y.f; }
            }
            if (got == null) return false; stW ??= new Dictionary<int, StW>();
            void Put(CityMap.Edge e, float s, float side, float v) { int m = Mathf.Max(1, Mathf.CeilToInt(e.length)); if (!stW.TryGetValue(e.index, out var W)) stW[e.index] = W = new StW(); ref float[] arr = ref (side > 0f ? ref W.p : ref W.m); arr ??= new float[m + 1]; int i = Mathf.Clamp(Mathf.RoundToInt(s / e.length * m), 0, m); arr[i] = Mathf.Max(arr[i], v); }
            foreach (var walk in new[] { uw, kw })
            {
                CityMap.Edge was = null; float last = 0f;
                foreach (var g in walk)
                {
                    float v = BeRay(got, g.c, g.o, g.ext, out float r, out _) && r - g.ext >= 0.01f && r - g.ext <= 6f ? r - g.ext : 0f;
                    // (at a joint both pieces have a station: the walk names it on the first one only)
                    if (was != null && g.e != was && last > 0f) Put(g.e, g.s < 0.5f * g.e.length ? 0f : g.e.length, g.side, last); if (v > 0f) Put(g.e, g.s, g.side, v); was = g.e; last = v;
                }
            }
            return true;
        }
        /// <summary>A straight taper with a short round start, as a road's edge is laid out.</summary>
        static float BeEase(float w, float u) { u = Mathf.Clamp01(u); float v = 1f - u; return w * (v < 0.2f ? v * v / 0.4f / 0.9f : (v - 0.1f) / 0.9f); }
    }

    public static partial class CityMeshes
    {
        /// <summary>Every split without a junction whose third road is clipped on to one of the other two (LineModel.BranchEnd.cs).</summary>
        static double BeMs;
        static void BranchEnds(CityMap map, Trims t, int part)
        {
            if (part == 1) { LineModel.BranchEndsClear(); BeMs = 0; } if (!LineModel.BranchEndOn) return; var clock = System.Diagnostics.Stopwatch.StartNew(); var segs = new HashSet<int>();
            for (int n = 0; n < map.nodes.Length; n++)
            {
                if (!t.mitre[n] || t.throughA[n] < 0 || t.throughB[n] < 0 || t.throughA[n] == t.throughB[n]) continue; var es = map.nodeEdges[n]; if (es == null || es.Count != 3) continue;
                // (12-25) where a stored surface lies on the split, the roads end square on ITS mouths (RaRefit), not at the split: a section still turned there left a wedge of 49 sq m without pavement in the lanes of
                // North Tryon Street (n3158). The list of those junctions is made with the plan, so plan first, then the list, then the bake
                if (SpHasSurface(map, n)) { if (part == 1) LineModel.BePlanned++; continue; }
                foreach (int ki in es)
                {
                    if (ki == t.throughA[n] || ki == t.throughB[n]) continue; var K = map.edges[ki]; int hi = K.a == n ? t.branchA[ki] : t.branchB[ki]; if (hi < 0 || hi != t.throughA[n] && hi != t.throughB[n] || K.a == K.b || K.length < 2f || K.roundabout) continue;
                    var H = map.edges[hi]; var U = map.edges[hi == t.throughA[n] ? t.throughB[n] : t.throughA[n]]; if (U == H || U.a == U.b || H.roundabout || U.roundabout || ZoneAt(ki, n) != null) continue;
                    var line = RightAt(map, t, U, U.a == n ? 0f : U.length, out _);
                    // is p clear of every road but the three?
                    bool Free(Vector2 p, HashSet<int> own)
                    {
                        segs.Clear(); map.EdgeSegsInRect(p - Vector2.one * 16f, p + Vector2.one * 16f, segs);
                        foreach (int packed in segs)
                        {
                            int ei = packed >> 12; if (ei == K.index || ei == H.index || ei == U.index || own.Contains(ei)) continue; var e = map.edges[ei];
                            if (e.link) { bool leaves = false; foreach (int oi in own) { var x = map.edges[oi]; leaves |= x.a == e.a || x.a == e.b || x.b == e.a || x.b == e.b; } if (leaves) continue; }   // (a ramp off this very road: the widening closes the grass between them)
                            int si = packed & 0xFFF; if (si + 1 >= e.pts.Length) continue; Vector2 a = e.pts[si], ab = e.pts[si + 1] - a; float u = Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude); if (u < 0f || u > 1f) continue;
                            float s = Mathf.Lerp(e.s[si], e.s[si + 1], u), lat = Vector2.Dot(p - (a + ab * u), new Vector2(-ab.y, ab.x).normalized); LineModel.Extents(e, s, out float m, out float q); if (lat < q + 0.3f && lat > -m - 0.3f) return false;
                        }
                        return true;
                    }
                    LineModel.BranchEnd(map, n, K, H, U, line, part, Free);
                }
            }
            BeMs += clock.Elapsed.TotalMilliseconds; if (part == 2) Debug.Log($"[City] CROSSING 144, the third road of a split: {LineModel.BeTurned} ends turned on to the road's end line ({LineModel.BeShort} too short for it), {LineModel.BeFlared} corners rounded, {LineModel.BeWidened} widenings ({LineModel.BeNoRoom} without room, {LineModel.BeKept} left to the surveyed curb, {LineModel.BeIsle} would have paved an island), {LineModel.BePlanned} splits under a stored surface left as they are, {BeMs:0} ms ({clock.ElapsedMilliseconds} of them for the second half)");
        }
    }
}
