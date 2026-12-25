using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE OUTER EDGE OF A SPLIT AS ONE TAPER (LANES 143, 12-24; Bellhaven Boulevard n14074, Monroe Road n10122, Rocky River Road n2722). Where a two-way road opens into two one-way halves, each
    /// half leaves the shared point at an angle, and its outer pavement edge broke there: a sharp corner in curb, gutter, walk and edge line. A real road widens over a taper. The edge now leaves
    /// the road's own edge some way before the split and runs on ONE cubic to where the half goes its own way. Pavement is only added, never taken away, and the lanes, the yellow lines and the
    /// median stay where they were. PSX_CITY_SPLITTAPER.
    /// </summary>
    public static partial class LineModel
    {
        public static bool SplitTaperOn = Part143("PSX_CITY_SPLITTAPER", false);
        /// <summary>The audit's list (node, x, z, half, corner before, after, metres before the node, past it, widest, street); null: not kept.</summary>
        public static List<string> StTell;
        /// <summary>
        /// The splits that get it (12-25; node numbers of graph b2aa3453). All 799 with such a corner were counted before and after with the seat census. Out are the 377 inside a survey patch (the
        /// patch draws the county's own outline there, and the taper only put a kink beside it: West Boulevard, n12621) those where the count found something new, and 8 that looked worse in the pictures (all 148 that widen the road by more than 3.5 m were looked at) or beside the photo (Sunset Road, n10329). A list of names and no
        /// test of the patch plan: this runs before the plan is read, and a player has no plan.
        /// </summary>
        static readonly HashSet<int> stGo = new HashSet<int>
        {
            20, 36, 37, 54, 114, 124, 214, 769, 889, 1114, 1122, 1186, 1190, 1375, 1456, 1493, 1556, 1563, 1643, 1682, 1718, 1755, 1789, 1806,
            1893, 2100, 2225, 2614, 2642, 2722, 2856, 2972, 3035, 3066, 3075, 3143, 3167, 3262, 3265, 3325, 3358, 3398, 3399, 3851, 3870, 3963, 4044, 4198,
            4200, 4203, 4210, 4230, 4251, 4323, 4328, 4368, 4402, 4481, 4520, 4616, 4636, 4641, 4733, 4804, 4882, 4901, 4905, 4906, 4907, 4908, 5045, 5069,
            5100, 5134, 5136, 5195, 5257, 5338, 5463, 5478, 5514, 5579, 5582, 5593, 5600, 5624, 5625, 5632, 5665, 5678, 5703, 5704, 5731, 5815, 5860, 5869,
            5897, 5902, 5963, 6056, 6059, 6062, 6087, 6090, 6099, 6115, 6123, 6144, 6146, 6235, 6246, 6295, 6357, 6371, 6389, 6400, 6516, 6528, 6624, 6646,
            6655, 6660, 6663, 6664, 6772, 6984, 7080, 7090, 7108, 7149, 7167, 7174, 7293, 7294, 7300, 7315, 7329, 7360, 7372, 7377, 7382, 7391, 7412, 7418,
            7426, 7443, 7445, 7493, 7505, 7525, 7570, 7572, 7578, 7605, 7631, 7869, 7879, 7969, 7989, 8087, 8177, 8282, 8330, 8440, 8502, 8519, 8520, 8537,
            8655, 8656, 8777, 8804, 8875, 8877, 8889, 8901, 8928, 8941, 8964, 8972, 8983, 9033, 9079, 9082, 9087, 9096, 9107, 9143, 9157, 9158, 9186, 9254,
            9429, 9515, 9517, 9639, 9704, 9730, 9731, 9907, 9959, 9968, 10025, 10137, 10159, 10232, 10276, 10321, 10330, 10361, 10379, 10478, 10487, 10508, 10511, 10512,
            10514, 10529, 10531, 10534, 10662, 10704, 10712, 10715, 10743, 10749, 10789, 10837, 10849, 10857, 10870, 10875, 10893, 10922, 11268, 11272, 11273, 11288, 11406, 11423,
            11424, 11428, 11480, 11506, 11559, 11586, 11596, 11637, 12017, 12025, 12030, 12090, 12091, 12171, 12215, 12306, 12354, 12593, 12599, 12619, 12632, 12735, 12845, 12846,
            12855, 12856, 12883, 12899, 12929, 13042, 13044, 13047, 13048, 13078, 13091, 13142, 13149, 13150, 13153, 13171, 13194, 13195, 13198, 13200, 13225, 13238, 13239, 13373,
            13381, 13405, 13417, 13418, 13426, 13427, 13437, 13438, 13470, 13512, 13562, 13583, 13585, 13664, 13684, 13687, 13748, 13832, 13912, 13981, 14006, 14035, 14074, 14129,
            14134, 14167, 14206, 14219, 14241, 14285, 14483, 14880, 14917, 15029, 15094, 15256, 15430, 15616, 15660, 15746, 15940, 16262, 16263, 16265, 16274, 16290, 16386, 16452,
            16472, 16617, 16685, 17058, 17132, 17136, 17138, 17203, 17214, 17342, 17344, 18787, 19085, 19205, 19331, 19518, 19549, 19614, 19943, 19945, 19953, 20015, 20222
        };
        /// <summary>PSX_CITY_SPLITTAPERALL=1: at every split with such a corner.</summary>
        public static bool SplitTaperAll = System.Environment.GetEnvironmentVariable("PSX_CITY_SPLITTAPERALL") == "1";
        public const float StCorner = 8f;   // a corner over this many degrees is cured
        const float StReach = 62f, StFar = 11f;
        public static float SplitTaperMs;
        sealed class StW { public float[] p, m; }
        static Dictionary<int, StW> stW;

        struct StAt { public CityMap.Edge e; public float s, side, ext; public Vector2 c, o; public Vector2 Q => c + o * ext; }

        static float StLerp(CityMap.Edge e, float[] a, float s)
        {
            if (a == null) return 0f; float x = Mathf.Clamp(s / e.length, 0f, 1f) * (a.Length - 1); int i = Mathf.Min((int)x, a.Length - 2); return a[i] + (a[i + 1] - a[i]) * (x - i);
        }
        /// <summary>How far a split's taper moves the pavement edge and its edge line out on a side (+1 plus, -1 minus) at s.</summary>
        public static float SplitTaperAt(CityMap.Edge e, float s, int side) => stW != null && stW.TryGetValue(e.index, out var w) ? StLerp(e, side > 0 ? w.p : w.m, s) : 0f;
        static void StSamples(CityMap.Edge e, float sMin, float sMax, List<float> into)
        {
            if (!stW.TryGetValue(e.index, out var w)) return; int n = Mathf.CeilToInt(e.length / 3f);
            for (int i = 0; i <= n; i++) { float s = e.length * i / n; if (s <= sMin + 0.3f || s >= sMax - 0.3f) continue; float a = Mathf.Max(0f, s - 3f), b = Mathf.Min(e.length, s + 3f); if (StLerp(e, w.p, a) + StLerp(e, w.p, b) + StLerp(e, w.m, a) + StLerp(e, w.m, b) > 1e-3f) into.Add(s); }
        }

        /// <summary>The outer edge from a node along a road, a station a metre, over plain joints; it ends short of the next junction.</summary>
        static List<StAt> StWalk(CityMap map, CityMap.Edge e, int n, Vector2 o)
        {
            var r = new List<StAt>(64); float left = StReach; int near = n;
            for (int guard = 0; guard < 12; guard++)
            {
                int m = Mathf.Max(1, Mathf.CeilToInt(e.length)); float ds = e.length / m; bool atA = e.a == near;
                for (int i = r.Count == 0 ? 0 : 1; i <= m && left > 0f; i++)
                {
                    float s = atA ? i * ds : e.length - i * ds; var ln = YaNormal(e, s); float side = Vector2.Dot(ln, o) >= 0f ? 1f : -1f; Extents(e, s, out float eM, out float eP);
                    o = ln * side; r.Add(new StAt { e = e, s = s, side = side, c = e.PointAt(s), o = o, ext = side > 0f ? eP : eM }); left -= ds;
                }
                if (left <= 0f) return r;
                int far = atA ? e.b : e.a; var es = map.nodeEdges[far]; CityMap.Edge next = null; if (es != null && es.Count == 2) { var x = map.edges[es[0] == e.index ? es[1] : es[0]]; if (x != e && x.a != x.b && x.oneway == e.oneway && !x.roundabout) next = x; }
                if (next == null) { if (es != null && es.Count > 1) { int cut = Mathf.Min(r.Count, Mathf.CeilToInt(StFar)); r.RemoveRange(r.Count - cut, cut); } return r; }
                e = next; near = far;
            }
            return r;
        }

        static bool StCross(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out Vector2 x)
        {
            Vector2 u = b - a, v = d - c, w = c - a; float k = u.x * v.y - u.y * v.x; x = a; if (Mathf.Abs(k) < 1e-6f) return false; float t = (w.x * v.y - w.y * v.x) / k, q = (w.x * u.y - w.y * u.x) / k; x = a + u * t; return t >= 0f && t <= 1f && q >= 0f && q <= 1f;
        }
        /// <summary>The edge a driver sees: the road's up to where it meets the half's, then the half's; at: the place of the meeting.</summary>
        static List<Vector2> StSeen(List<Vector2> t, List<Vector2> x, out int at)
        {
            int bi = 0, bj = 0; Vector2 hit = default; bool any = false;
            for (int sum = 0; sum < 40 && !any; sum++) for (int i = 0; i <= sum && !any; i++) { int j = sum - i; if (i + 1 >= t.Count || j + 1 >= x.Count) continue; if (StCross(t[i], t[i + 1], x[j], x[j + 1], out hit)) { any = true; bi = i + 1; bj = j + 1; } }
            var r = new List<Vector2>(t.Count + x.Count); for (int i = t.Count - 1; i >= bi; i--) r.Add(t[i]); if (any) r.Add(hit); at = r.Count; for (int j = bj; j < x.Count; j++) r.Add(x[j]); return r;
        }
        /// <summary>The sharpest corner within reach metres of the place: the turn from the 4 m before a point to the 4 m after it.</summary>
        static float StTurn(List<Vector2> p, int at, float reach)
        {
            // even metres first: where the edges cross, the stations are not a metre apart
            var q = new List<Vector2>(p.Count + 8); float acc = 0f, mark = 0f, run = 0f; for (int i = 0; i < p.Count; i++) { if (i == at) mark = run; if (i + 1 < p.Count) run += (p[i + 1] - p[i]).magnitude; }
            run = 0f; for (int i = 0; i + 1 < p.Count; i++) { float d = (p[i + 1] - p[i]).magnitude; while (acc <= run + d && d > 1e-5f) { q.Add(Vector2.Lerp(p[i], p[i + 1], (acc - run) / d)); acc += 1f; } run += d; }
            float w = 0f; for (int i = 4; i + 4 < q.Count; i++) if (Mathf.Abs(i - mark) <= reach) w = Mathf.Max(w, Mathf.Abs(Vector2.SignedAngle(q[i] - q[i - 4], q[i + 4] - q[i]))); return w;
        }

        internal static void BuildSplitTapers(CityMap map)
        {
            stW = null; if (!SplitTaperOn && StTell == null) return; var clock = System.Diagnostics.Stopwatch.StartNew(); var W = new Dictionary<int, StW>(); var inv = System.Globalization.CultureInfo.InvariantCulture;
            Vector2 Out(CityMap.Edge e, int n) => e.a == n ? e.TangentAt(0f) : -e.TangentAt(e.length);
            for (int n = 0; n < map.nodes.Length; n++)
            {
                var es = map.nodeEdges[n]; if (es == null || es.Count != 3) continue; CityMap.Edge T = null; var h = new CityMap.Edge[2]; int nh = 0; bool ok = true;
                foreach (int i in es) { var e = map.edges[i]; if (e.a == e.b || e.link || e.roundabout || e.bridge && e.length < 1f) ok = false; else if (!e.oneway) { if (T != null) ok = false; T = e; } else if (nh < 2) h[nh++] = e; else ok = false; }
                if (StTell == null && !SplitTaperAll && !stGo.Contains(n)) continue; if (beNodes.Contains(n)) continue;   // (CROSSING 144: LineModel.BranchEnd draws the edge there)
                if (!ok || T == null || nh != 2 || (h[0].a == n) == (h[1].a == n) || (h[0].name != T.name && h[1].name != T.name)) continue;
                var c = -Out(T, n); if (Vector2.Dot(c, Out(h[0], n)) < 0.5f || Vector2.Dot(c, Out(h[1], n)) < 0.5f) continue;
                for (int q = 0; q < 2; q++)
                {
                    var x = h[q]; var o = x.a == n ? new Vector2(c.y, -c.x) : new Vector2(-c.y, c.x);   // traffic keeps right: the half that leaves lies on the right
                    var t0 = StWalk(map, T, n, o); var x0 = StWalk(map, x, n, o); if (t0.Count < 10 || x0.Count < 10) continue;
                    var tq = new List<Vector2>(t0.Count); foreach (var a in t0) tq.Add(a.Q); var xq = new List<Vector2>(x0.Count); foreach (var a in x0) xq.Add(a.Q);
                    float was = StTurn(StSeen(tq, xq, out int at), at, 12f), now = was; float best = float.MaxValue, bB = 0f, bF = 0f, most = 0f; float[] wt = null, wx = null;
                    if (was >= StCorner && (SplitTaperAll || stGo.Contains(n)))
                        foreach (int b in new[] { 8, 12, 18, 25, 32, 40, 50 }) foreach (int f in new[] { 4, 8, 12, 18, 25, 32, 40 })
                        {
                            if (b + 5 >= t0.Count || f + 5 >= x0.Count) continue; Vector2 p0 = tq[b], p1 = xq[f], d0 = (tq[b] - tq[b + 4]).normalized, d1 = (xq[f + 4] - xq[f]).normalized; float D = (p1 - p0).magnitude; int m = Mathf.Max(6, Mathf.CeilToInt(D));
                            int cn = m + 1; var cu = new Vector2[cn]; for (int i = 0; i <= m; i++) { float v = i / (float)m, v2 = v * v, v3 = v2 * v; cu[i] = (2f * v3 - 3f * v2 + 1f) * p0 + (v3 - 2f * v2 + v) * D * d0 + (3f * v2 - 2f * v3) * p1 + (v3 - v2) * D * d1; }
                            float cut = 0f, wide = 0f, area = 0f; var a0 = new float[t0.Count]; var a1 = new float[x0.Count];
                            // (the boxes 10 cm wide apart cannot cross; a curve that cuts in or lies too far out is thrown away below, so nothing more of it is worked out: the result is the same, a city load has no second for it)
                            bool Fill(List<StAt> st, float[] a, int upTo)
                            {
                                for (int i = 0; i < upTo; i++)
                                {
                                    float v = float.NaN; Vector2 c0 = st[i].c, c1 = c0 + st[i].o * (st[i].ext + 9f); float bx0 = Mathf.Min(c0.x, c1.x) - 0.1f, bx1 = Mathf.Max(c0.x, c1.x) + 0.1f, by0 = Mathf.Min(c0.y, c1.y) - 0.1f, by1 = Mathf.Max(c0.y, c1.y) + 0.1f;
                                    for (int k = 0; k + 1 < cn; k++) { Vector2 g = cu[k], h1 = cu[k + 1]; if (g.x < bx0 && h1.x < bx0 || g.x > bx1 && h1.x > bx1 || g.y < by0 && h1.y < by0 || g.y > by1 && h1.y > by1) continue; if (StCross(g, h1, c0, c1, out var hit)) { v = Vector2.Dot(hit - c0, st[i].o) - st[i].ext; break; } }
                                    if (float.IsNaN(v)) v = 0f; cut = Mathf.Max(cut, -v); a[i] = Mathf.Max(0f, v); wide = Mathf.Max(wide, a[i]); area += a[i]; if (cut > 0.35f || wide > 5.5f) return false;
                                }
                                return true;
                            }
                            if (!Fill(t0, a0, b) || !Fill(x0, a1, f)) continue;
                            var tn = new List<Vector2>(t0.Count); for (int i = 0; i < t0.Count; i++) tn.Add(t0[i].Q + t0[i].o * a0[i]); var xn = new List<Vector2>(x0.Count); for (int i = 0; i < x0.Count; i++) xn.Add(x0[i].Q + x0[i].o * a1[i]);
                            float turn = StTurn(StSeen(tn, xn, out int at1), at1, Mathf.Max(12f, Mathf.Max(b, f) + 3f)); if (turn > was - 3f) continue;
                            float cost = 40f * Mathf.Max(0f, turn - 5f) + area; if (cost < best) { best = cost; now = turn; bB = b; bF = f; most = wide; wt = a0; wx = a1; }
                        }
                    if (wt != null) { StPut(W, t0, wt); StPut(W, x0, wx); }
                    StTell?.Add(string.Format(inv, "{0}\t{1:0.0}\t{2:0.0}\te{3}\t{4:0.0}\t{5:0.0}\t{6:0}\t{7:0}\t{8:0.00}\t{9}", n, map.nodes[n].x, map.nodes[n].y, x.index, was, now, bB, bF, most, T.name));
                }
            }
            if (SplitTaperOn && W.Count > 0) stW = W; SplitTaperMs = (float)clock.Elapsed.TotalMilliseconds; Debug.Log("[City] LANES 143: the tapers at the splits, " + W.Count + " roads, " + SplitTaperMs.ToString("0", inv) + " ms");
        }
        static void StPut(Dictionary<int, StW> W, List<StAt> st, float[] a)
        {
            for (int i = 0; i < st.Count; i++)
            {
                if (a[i] <= 0f) continue; var e = st[i].e; if (!W.TryGetValue(e.index, out var w)) W[e.index] = w = new StW(); int m = Mathf.Max(1, Mathf.CeilToInt(e.length)); ref float[] arr = ref (st[i].side > 0f ? ref w.p : ref w.m); arr ??= new float[m + 1];
                int k = Mathf.Clamp(Mathf.RoundToInt(st[i].s / e.length * m), 0, m); arr[k] = Mathf.Max(arr[k], a[i]);
                // a joint of two pieces is a station of both
                if (i + 1 < st.Count && st[i + 1].e != e) { var e2 = st[i + 1].e; if (!W.TryGetValue(e2.index, out var w2)) W[e2.index] = w2 = new StW(); int m2 = Mathf.Max(1, Mathf.CeilToInt(e2.length)); ref float[] b = ref (st[i + 1].side > 0f ? ref w2.p : ref w2.m); b ??= new float[m2 + 1]; int k2 = st[i + 1].s < 0.5f * e2.length ? 0 : m2; b[k2] = Mathf.Max(b[k2], a[i]); }
            }
        }
    }
}
