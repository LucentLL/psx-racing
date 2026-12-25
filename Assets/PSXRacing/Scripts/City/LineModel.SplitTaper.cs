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
        public const float StCorner = 8f;   // a corner over this many degrees is cured
        const float StReach = 62f, StFar = 11f;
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

        static void BuildSplitTapers(CityMap map)
        {
            stW = null; if (!SplitTaperOn && StTell == null) return; var W = new Dictionary<int, StW>(); var inv = System.Globalization.CultureInfo.InvariantCulture;
            Vector2 Out(CityMap.Edge e, int n) => e.a == n ? e.TangentAt(0f) : -e.TangentAt(e.length);
            for (int n = 0; n < map.nodes.Length; n++)
            {
                var es = map.nodeEdges[n]; if (es == null || es.Count != 3) continue; CityMap.Edge T = null; var h = new CityMap.Edge[2]; int nh = 0; bool ok = true;
                foreach (int i in es) { var e = map.edges[i]; if (e.a == e.b || e.link || e.roundabout || e.bridge && e.length < 1f) ok = false; else if (!e.oneway) { if (T != null) ok = false; T = e; } else if (nh < 2) h[nh++] = e; else ok = false; }
                if (!ok || T == null || nh != 2 || (h[0].a == n) == (h[1].a == n) || (h[0].name != T.name && h[1].name != T.name)) continue;
                var c = -Out(T, n); if (Vector2.Dot(c, Out(h[0], n)) < 0.5f || Vector2.Dot(c, Out(h[1], n)) < 0.5f) continue;
                for (int q = 0; q < 2; q++)
                {
                    var x = h[q]; var o = x.a == n ? new Vector2(c.y, -c.x) : new Vector2(-c.y, c.x);   // traffic keeps right: the half that leaves lies on the right
                    var t0 = StWalk(map, T, n, o); var x0 = StWalk(map, x, n, o); if (t0.Count < 10 || x0.Count < 10) continue;
                    var tq = new List<Vector2>(t0.Count); foreach (var a in t0) tq.Add(a.Q); var xq = new List<Vector2>(x0.Count); foreach (var a in x0) xq.Add(a.Q);
                    float was = StTurn(StSeen(tq, xq, out int at), at, 12f), now = was; float best = float.MaxValue, bB = 0f, bF = 0f, most = 0f; float[] wt = null, wx = null;
                    if (was >= StCorner)
                        foreach (int b in new[] { 8, 12, 18, 25, 32, 40, 50 }) foreach (int f in new[] { 4, 8, 12, 18, 25, 32, 40 })
                        {
                            if (b + 5 >= t0.Count || f + 5 >= x0.Count) continue; Vector2 p0 = tq[b], p1 = xq[f], d0 = (tq[b] - tq[b + 4]).normalized, d1 = (xq[f + 4] - xq[f]).normalized; float D = (p1 - p0).magnitude; int m = Mathf.Max(6, Mathf.CeilToInt(D));
                            var cu = new List<Vector2>(m + 1); for (int i = 0; i <= m; i++) { float v = i / (float)m, v2 = v * v, v3 = v2 * v; cu.Add((2f * v3 - 3f * v2 + 1f) * p0 + (v3 - 2f * v2 + v) * D * d0 + (3f * v2 - 2f * v3) * p1 + (v3 - v2) * D * d1); }
                            float cut = 0f, wide = 0f, area = 0f; var a0 = new float[t0.Count]; var a1 = new float[x0.Count];
                            void Fill(List<StAt> st, float[] a, int upTo) { for (int i = 0; i < upTo; i++) { float v = float.NaN; for (int k = 0; k + 1 < cu.Count; k++) if (StCross(cu[k], cu[k + 1], st[i].c, st[i].c + st[i].o * (st[i].ext + 9f), out var hit)) { v = Vector2.Dot(hit - st[i].c, st[i].o) - st[i].ext; break; } if (float.IsNaN(v)) v = 0f; cut = Mathf.Max(cut, -v); a[i] = Mathf.Max(0f, v); wide = Mathf.Max(wide, a[i]); area += a[i]; } }
                            Fill(t0, a0, b); Fill(x0, a1, f); if (cut > 0.35f || wide > 5.5f) continue;
                            var tn = new List<Vector2>(t0.Count); for (int i = 0; i < t0.Count; i++) tn.Add(t0[i].Q + t0[i].o * a0[i]); var xn = new List<Vector2>(x0.Count); for (int i = 0; i < x0.Count; i++) xn.Add(x0[i].Q + x0[i].o * a1[i]);
                            float turn = StTurn(StSeen(tn, xn, out int at1), at1, Mathf.Max(12f, Mathf.Max(b, f) + 3f)); if (turn > was - 3f) continue;
                            float cost = 40f * Mathf.Max(0f, turn - 5f) + area; if (cost < best) { best = cost; now = turn; bB = b; bF = f; most = wide; wt = a0; wx = a1; }
                        }
                    if (wt != null) { StPut(W, t0, wt); StPut(W, x0, wx); }
                    StTell?.Add(string.Format(inv, "{0}\t{1:0.0}\t{2:0.0}\te{3}\t{4:0.0}\t{5:0.0}\t{6:0}\t{7:0}\t{8:0.00}\t{9}", n, map.nodes[n].x, map.nodes[n].y, x.index, was, now, bB, bF, most, T.name));
                }
            }
            if (SplitTaperOn && W.Count > 0) stW = W;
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
