using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE CURBS RUN STRAIGHT PAST A NARROW MEDIAN (LANES 144, 12-25; South Boulevard n9526 and n9531, West Tyvola's bridge n10743). Where a two-way road opens into two one-way halves and the real
    /// pavement keeps its width there, the median is taken out of the lanes, not out of the curbs. The street map draws the halves far apart (a gap of 6 m in the middle, the photographs show 1 to 2 m),
    /// and both curbs swung out by metres. Here each half is moved until its outer edge runs along the surveyed curb, in one line with the undivided road's; what the median then lacks comes out of the lanes' width (never under
    /// 10 ft a lane), and only the rest lets the curbs open, slowly. Toward the next junction the half goes back to its own place (1 in 12), past the hold at 1 in 20; at an island with such a split at both
    /// ends the straight edge runs from one to the other. PSX_CITY_KEEPCURB.
    /// </summary>
    public static partial class LineModel
    {
        public static bool KeepCurbOn = Part143("PSX_CITY_KEEPCURB", true);
        /// <summary>The audit's list, a file name in PSX_KC_TELL; the tool's own node list in PSX_KC_NODES (numbers with commas) in place of the one below.</summary>
        static readonly string KcTellTo = System.Environment.GetEnvironmentVariable("PSX_KC_TELL");
        const float KcReach = 160f, KcHold = 100f, KcFree = 12f, KcEnd = 12f, KcBack = 20f, KcGap = 0.95f, KcOpen = 15f, KcLaneM = 3.05f, KcSwing = 8f, KcGutters = 0.74f, KcOff = 1f, KcWider = 1f; const int KcRound = 6;
        public static int KcHalves; public static float KcMs;

        /// <summary>The surveyed curb on one side past a split (from the lane plan's file, KCRB): on the undivided road at the split, and along each piece of the half.</summary>
        internal sealed class KcCurb { public float atNode; public readonly Dictionary<int, float[]> of = new Dictionary<int, float[]>(4); }
        internal static readonly Dictionary<long, KcCurb> KcCurbs = new Dictionary<long, KcCurb>(); static int KcNoCurb;
        sealed class KcSqz { public float[] a; public int side; }   // side: the inner side in the piece's own frame
        static Dictionary<int, KcSqz> kcSq;
        static float KcSqueezeAt(CityMap.Edge e, float s, out int side) { side = 0; if (kcSq == null || !kcSq.TryGetValue(e.index, out var q)) return 0f; side = q.side; return StLerp(e, q.a, s); }

        /// <summary>The pavement a half gives to the median, off its inner edge.</summary>
        static void KcExt(CityMap.Edge e, float s, ref float eMinus, ref float ePlus) { float q = KcSqueezeAt(e, s, out int side); if (q != 0f) { if (side > 0) ePlus -= q; else eMinus -= q; } }
        /// <summary>... and its lines closer together, about the outer edge.</summary>
        static void KcLines(CityMap.Edge e, float s, List<LineAt> into, List<LineAt> hid)
        {
            float q = KcSqueezeAt(e, s, out int side); if (Mathf.Abs(q) < 1e-3f) return; Extents(e, s, out float eM, out float eP); float w = eP + eM, f = w / (w + q), o = side > 0 ? -eM : eP;
            void Do(List<LineAt> l) { if (l != null) for (int i = 0; i < l.Count; i++) { var x = l[i]; x.lat = o + (x.lat - o) * f; l[i] = x; } }
            Do(into); Do(hid);
        }
        /// <summary>What KEEPCURB and TIGHTLANES take off the pavement on each side here (0 with both off): the arrows ask for a lane's full width before that.</summary>
        internal static void SqueezeAt(CityMap.Edge e, float s, out float minus, out float plus)
        {
            minus = plus = 0f; if (kcSq != null) { float q = KcSqueezeAt(e, s, out int side); if (side > 0) plus += q; else minus += q; } if (tlSq != null && tlSq.TryGetValue(e.index, out var t)) { plus += StLerp(e, t.p, s); minus += StLerp(e, t.m, s); }
        }
        /// <summary>Where a place across the road lies once the lanes have been drawn closer together, as the lines' (KcLines, TlLines).</summary>
        internal static float SqueezeLat(CityMap.Edge e, float s, float lat)
        {
            if (plCount.Count > 0 && PlMap(e, s, ref lat)) return lat;   // (LANES 145) LineModel.ProfileLanes.cs
            if (kcSq == null && tlSq == null) return lat; if (tlSq != null && tlSq.TryGetValue(e.index, out var lr) && lr.g != null) return LrLat(e, lr, s, lat); SqueezeAt(e, s, out float a, out float b); if (Mathf.Abs(a) + Mathf.Abs(b) < 1e-3f) return lat; Extents(e, s, out float eM, out float eP); float w = eM + eP; return -eM + (lat + eM + a) * w / Mathf.Max(1f, w + a + b);
        }
        static void KcSamples(CityMap.Edge e, float sMin, float sMax, List<float> into)
        {
            if (!kcSq.TryGetValue(e.index, out var q)) return; int n = Mathf.CeilToInt(e.length / 4f);
            for (int i = 0; i <= n; i++) { float s = e.length * i / n; if (s > sMin + 0.3f && s < sMax - 0.3f && Mathf.Abs(StLerp(e, q.a, Mathf.Max(0f, s - 4f)) - StLerp(e, q.a, Mathf.Min(e.length, s + 4f))) > 0.01f) into.Add(s); }
        }

        struct KcAt { public CityMap.Edge e; public float s, side, outer, inner; public Vector2 c; }
        sealed class KcHalf { public List<KcAt> st; public int far, lanes; public bool island; public float[] p, d; public float outT; public KcCurb curb; public Vector2 o; public int len; public CityMap.Edge first; }

        /// <summary>The lanes painted at a point of a half (its lines less one), a lane that is still opening counted as one.</summary>
        static int KcLanes(KcAt x) { LinesAt(x.e, x.s, kcTmp); int n = 0; float last = float.NaN; kcTmp.Sort((p, q) => p.lat.CompareTo(q.lat)); foreach (var l in kcTmp) { if (!float.IsNaN(last) && l.lat - last > 0.6f) n++; last = l.lat; } return Mathf.Max(1, n); }
        static readonly List<LineAt> kcTmp = new List<LineAt>(12);
        /// <summary>What a half can give to the median at each metre: every lane that is a lane by now (8 ft and more) keeps 10 ft, and so do the places KcRound metres on both sides (the values are smoothed after).</summary>
        static float[] KcCan(List<KcAt> st, int m)
        {
            var c = new float[m + 1]; var r = new float[m + 1];
            for (int i = 0; i <= m; i++)
            {
                var x = st[i]; float w = x.inner + x.outer; int n = KcLanes(x); float least = 99f; for (int k = 1; k < kcTmp.Count; k++) { float g = kcTmp[k].lat - kcTmp[k - 1].lat; if (g > 2.5f) least = Mathf.Min(least, g); }
                c[i] = Mathf.Max(0f, w - KcGutters - KcLaneM * n); if (least < 90f) c[i] = Mathf.Min(c[i], Mathf.Max(0f, w * (1f - KcLaneM / least)));
            }
            for (int i = 0; i <= m; i++) { float v = c[i]; for (int k = Mathf.Max(0, i - KcRound); k <= Mathf.Min(m, i + KcRound); k++) v = Mathf.Min(v, c[k]); r[i] = v; }
            return r;
        }

        /// <summary>A half from the split on, a station a metre, over plain joints up to the next junction.</summary>
        static List<KcAt> KcWalk(CityMap map, CityMap.Edge e, int n, Vector2 o, float reach, out int far)
        {
            var r = new List<KcAt>(170); int near = n; far = n; float left = reach;
            for (int guard = 0; guard < 16; guard++)
            {
                int m = Mathf.Max(1, Mathf.CeilToInt(e.length)); float ds = e.length / m; bool atA = e.a == near;
                for (int i = r.Count == 0 ? 0 : 1; i <= m && left > 0f; i++)
                {
                    float s = atA ? i * ds : e.length - i * ds; var ln = YaNormal(e, s); float side = Vector2.Dot(ln, o) >= 0f ? 1f : -1f; Extents(e, s, out float eM, out float eP); o = ln * side;
                    r.Add(new KcAt { e = e, s = s, side = side, c = e.PointAt(s), outer = side > 0f ? eP : eM, inner = side > 0f ? eM : eP }); left -= ds;
                }
                far = atA ? e.b : e.a; if (left <= 0f) { far = -1; return r; }
                var es = map.nodeEdges[far]; if (es == null || es.Count < 2 || es.Count > 3) return r; CityMap.Edge x = null; bool bay = es.Count == 2;
                foreach (int ei in es)
                {
                    var y = map.edges[ei]; if (y == e) continue; if (y.a == y.b || y.roundabout) return r;
                    if (es.Count == 3 && y.link) { var q = y.PointAt(y.a == far ? Mathf.Min(8f, y.length) : Mathf.Max(0f, y.length - 8f)) - map.nodes[far]; if (Vector2.Dot(q, o) > 0f) return r; bay = true; continue; }   // a turn bay in the median: the outer curb does not know of it
                    if (x != null) return r; x = y;
                }
                if (x == null || !bay || x.oneway != e.oneway || (x.a == far) != atA) return r;
                e = x; near = far;
            }
            far = -1; return r;
        }
        /// <summary>The outer edge where the street map and the surveyed lane plan have it, without any split's sideways move.</summary>
        static float KcOwn(KcAt x) { var ez = x.e.lmEase; float sh = 0f; if (ez != null) foreach (var z in ez) if (z.shift && z.tag > CityMeshes.SlTag) sh += Reduction(x.e, z, x.s); return x.outer - x.side * sh; }
        static float KcNear(List<Vector2> q, Vector2 p, ref int j)
        {
            float best = float.MaxValue; int at = j; for (int k = Mathf.Max(0, j - 8), hi = Mathf.Min(q.Count - 2, j + 14); k <= hi; k++) { var a = q[k]; var ab = q[k + 1] - a; float u = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)), d = (a + ab * u - p).sqrMagnitude; if (d < best) { best = d; at = k; } }
            j = at; return Mathf.Sqrt(best);
        }
        static float[] KcSmooth(float[] v)
        {
            int m = v.Length - 1; var r = new float[m + 1]; for (int i = 0; i <= m; i++) { int w = Mathf.Min(KcRound, Mathf.Min(i, m - i)); float sum = 0f; for (int k = i - w; k <= i + w; k++) sum += v[k]; r[i] = sum / (2 * w + 1); }
            return r;
        }

        internal static void BuildKeepCurbs(CityMap map)
        {
            kcSq = null; KcHalves = KcNoCurb = 0; if (!KeepCurbOn) return; var clock = System.Diagnostics.Stopwatch.StartNew(); var inv = System.Globalization.CultureInfo.InvariantCulture; var tell = string.IsNullOrEmpty(KcTellTo) ? null : new List<string>();
            var go = kcGo; { string t = System.Environment.GetEnvironmentVariable("PSX_KC_NODES"); if (!string.IsNullOrEmpty(t)) { go = new HashSet<int>(); foreach (var x in t.Split(',')) if (int.TryParse(x, out int v)) go.Add(v); } else if (map.listHash != 0xb2aa3453u) return; }
            var at = new Dictionary<int, KcHalf[]>(); Vector2 Out(CityMap.Edge e, int n) => e.a == n ? e.TangentAt(0f) : -e.TangentAt(e.length);
            foreach (int n in go)
            {
                if (n < 0 || n >= map.nodes.Length) continue; var es = map.nodeEdges[n]; if (es == null || es.Count != 3 || AllRuled(es)) continue; CityMap.Edge T = null; var h = new CityMap.Edge[2]; int nh = 0; bool ok = true;
                foreach (int i in es) { var e = map.edges[i]; if (e.a == e.b || e.link || e.roundabout) ok = false; else if (!e.oneway) { if (T != null) ok = false; T = e; } else if (nh < 2) h[nh++] = e; else ok = false; }
                if (!ok || T == null || nh != 2 || (h[0].a == n) == (h[1].a == n)) continue; var c = -Out(T, n); if (Vector2.Dot(c, Out(h[0], n)) < 0.5f || Vector2.Dot(c, Out(h[1], n)) < 0.5f) continue;
                var two = new KcHalf[2];
                for (int q = 0; q < 2; q++)
                {
                    var o = h[q].a == n ? new Vector2(c.y, -c.x) : new Vector2(-c.y, c.x);   // traffic keeps right: the half that leaves lies on the right
                    var k = two[q] = new KcHalf { first = h[q], lanes = Mathf.Max(1, LayoutOf(h[q]).m.Length - 1) }; k.st = KcWalk(map, h[q], n, o, KcReach, out k.far);
                    { float d = Mathf.Min(1.5f, T.length * 0.5f), sT = T.a == n ? d : T.length - d; Extents(T, sT, out float eM, out float eP); k.outT = Vector2.Dot(YaNormal(T, sT), o) >= 0f ? eP : eM; } k.o = o; if (!KcCurbs.TryGetValue(((long)n << 32) | (uint)h[q].index, out k.curb)) ok = false;
                }
                if (ok) at[n] = two; else KcNoCurb++;
            }
            // the moves: how far each half's outer edge stands outside the undivided road's, run on
            var move = new Dictionary<int, float[]>(); var sqz = new Dictionary<int, KcSqz>();
            void Put(Dictionary<int, float[]> D, KcAt x, float v) { if (!D.TryGetValue(x.e.index, out var a)) D[x.e.index] = a = new float[Mathf.Max(1, Mathf.CeilToInt(x.e.length)) + 1]; a[Mathf.Clamp(Mathf.RoundToInt(x.s / x.e.length * (a.Length - 1)), 0, a.Length - 1)] += v; }
            // (a walk over a joint has the shared point once, on the piece it comes from: the next piece begins with the same value)
            void PutAll(Dictionary<int, float[]> D, List<KcAt> st, float[] v, int upTo) { for (int i = 0; i <= upTo; i++) { if (i > 0 && st[i].e != st[i - 1].e) { var x = st[i]; x.s = x.s < x.e.length * 0.5f ? 0f : x.e.length; Put(D, x, v[i - 1]); } Put(D, st[i], v[i]); } }
            float Get(KcAt x) => move.TryGetValue(x.e.index, out var a) ? a[Mathf.Clamp(Mathf.RoundToInt(x.s / x.e.length * (a.Length - 1)), 0, a.Length - 1)] : 0f;
            foreach (var kv in at)
            {
                for (int q = 0; q < 2; q++)
                {
                    var k = kv.Value[q]; var o = kv.Value[1 - q]; var line = new List<Vector2>(o.st.Count + 30); foreach (var x in o.st) line.Add(x.c); { int z = line.Count - 1; var t = (line[z] - line[Mathf.Max(0, z - 3)]).normalized; for (int i = 1; i <= 30; i++) line.Add(o.st[z].c + t * i); }
                    int m = k.st.Count - 1; if (o.far >= 0 && m > o.st.Count + 14) m = o.st.Count + 14; var last = k.st[k.st.Count - 1].e;
                    k.island = k.far >= 0 && at.TryGetValue(k.far, out var fk) && (fk[0].first == last || fk[1].first == last) && m == k.st.Count - 1; k.len = m; k.d = new float[m + 1]; var v = new float[m + 1]; int j = 0, hold = Mathf.RoundToInt(KcHold);
                    // the surveyed curb, run past the split in one line. The half's edge keeps the undivided road's distance from it (at most KcOff) wherever that lies between its place in the lane plan and the
                    // place it has now, and else takes the nearer of the two; what then differs goes over little by little
                    var q0 = new float[m + 1]; var off = new float[m + 1]; float dT = k.outT - k.curb.atNode, was = dT, aimAt = Mathf.Clamp(dT, -KcOff, KcOff);
                    for (int i = 0; i <= m; i++) { var x = k.st[i]; q0[i] = k.curb.of.TryGetValue(x.e.index, out var cv) ? cv[Mathf.Clamp(Mathf.RoundToInt(x.s / x.e.length * (cv.Length - 1)), 0, cv.Length - 1)] : float.NaN; if (!float.IsNaN(q0[i])) { float own = KcOwn(x) - q0[i], now = x.outer - q0[i]; was = Mathf.Clamp(aimAt, Mathf.Min(own, now), Mathf.Max(own, now)); } off[i] = was; }
                    off = KcSmooth(off); float over = Mathf.Clamp(35f * Mathf.Abs(off[Mathf.Min(60, m)] - dT), 40f, 110f);
                    for (int i = 0; i <= m; i++) { k.d[i] = KcNear(line, k.st[i].c, ref j); var x = k.st[i];
                        v[i] = x.outer - (float.IsNaN(q0[i]) ? KcOwn(x) : q0[i] + Mathf.Lerp(dT, off[i], Smooth(Mathf.Clamp01(i / over)))); if (x.e.bridge) hold = Mathf.Max(hold, i + 5); }
                    if (k.island) for (int i = 0; i <= m; i++) v[i] *= 1f - Smooth(i / (float)Mathf.Max(1, m));
                    else for (int i = 0; i <= m; i++) { float lim = Mathf.Max(0f, (m - KcFree - i) / KcEnd); if (k.far < 0) lim = 99f; if (i > hold) lim = Mathf.Min(lim, Mathf.Max(0f, Mathf.Abs(v[Mathf.Min(hold, m)]) - (i - hold) / KcBack)); v[i] = Mathf.Clamp(v[i], -lim, lim); }
                    k.p = KcSmooth(v); PutAll(move, k.st, k.p, m);   // (inward +)
                }
            }
            // the median between them: out of the lanes first, out of the curbs only what is left
            var back = new Dictionary<int, float[]>();
            foreach (var kv in at)
            {
                var A = kv.Value[0]; var B = kv.Value[1]; int m = Mathf.Min(A.len, B.len); if (A.island && B.island) m = Mathf.Min(m, Mathf.Max(A.len, B.len) / 2 + 1); var sA = new float[m + 1]; var sB = new float[m + 1]; var oA = new float[m + 1]; var oB = new float[m + 1]; var canA = KcCan(A.st, m); var canB = KcCan(B.st, m); float g0 = 0f, least = 99f, rest = 0f, cut = 0f; bool seen = kcGapOf.TryGetValue(kv.Key, out float aim); if (!seen) aim = KcGap;
                for (int i = 0; i <= m; i++)
                {
                    float gap = 0.5f * (A.d[i] + B.d[i]) - A.st[i].inner - B.st[i].inner - Get(A.st[i]) - Get(B.st[i]); if (i == 0) g0 = Mathf.Max(gap, -0.72f);
                    float want = Mathf.Min(aim, g0 + i / KcOpen), lack = Mathf.Max(0f, want - gap); least = Mathf.Min(least, i > 30 ? gap : 99f);
                    if (seen && gap > aim) { float give = Mathf.Min((gap - aim) * 0.5f, i / KcOpen); sA[i] = -Mathf.Min(give, KcWider * KcLanes(A.st[i])); sB[i] = -Mathf.Min(give, KcWider * KcLanes(B.st[i])); continue; }   // (measured in the photograph, and ours is wider: the lanes take it)
                    if (lack <= 0f) continue;
                    int nA = KcLanes(A.st[i]), nB = KcLanes(B.st[i]); float cA = canA[i], cB = canB[i];
                    float a = Mathf.Min(cA, lack * 0.5f), b = Mathf.Min(cB, lack - a); a = Mathf.Min(cA, lack - b); sA[i] = a; sB[i] = b; float r = Mathf.Min((lack - a - b) * 0.5f, i / KcSwing); oA[i] = oB[i] = r; rest = Mathf.Max(rest, r); cut = Mathf.Max(cut, Mathf.Max(a / nA, b / nB));
                }
                // (past the shorter half's end, and where the moves end, the lanes get their width back over the last stretch)
                if (!(A.island && B.island)) for (int i = 0; i <= m; i++) { float f = Mathf.Clamp01((m - i) / 25f); sA[i] *= f; sB[i] *= f; oA[i] *= f; oB[i] *= f; }
                sA = KcSmooth(sA); sB = KcSmooth(sB); oA = KcSmooth(oA); oB = KcSmooth(oB);
                for (int q = 0; q < 2; q++)
                {
                    var k = kv.Value[q]; var s = q == 0 ? sA : sB; var o = q == 0 ? oA : oB; PutAll(back, k.st, o, m);
                    for (int i = 0; i <= m; i++)
                    {
                        if (Mathf.Abs(s[i]) < 1e-3f) continue; var x = k.st[i]; if (!sqz.TryGetValue(x.e.index, out var z)) sqz[x.e.index] = z = new KcSqz { a = new float[Mathf.Max(1, Mathf.CeilToInt(x.e.length)) + 1], side = x.side > 0f ? -1 : 1 };
                        int c = Mathf.Clamp(Mathf.RoundToInt(x.s / x.e.length * (z.a.Length - 1)), 0, z.a.Length - 1); float Most(float a, float b) => a > 0f || b > 0f ? Mathf.Max(a, b) : Mathf.Min(a, b); z.a[c] = Most(z.a[c], s[i]); if (i > 0 && k.st[i - 1].e != x.e) { int c0 = x.s < x.e.length * 0.5f ? 0 : z.a.Length - 1; z.a[c0] = Most(z.a[c0], s[i - 1]); }
                    }
                    KcHalves++; tell?.Add(string.Format(inv, "{0}\te{1}\t{2}\t{3:0.00}\t{4:0.00}\t{5:0.00}\t{6:0.00}\t{7}\t{8}\t{9:0.00}\t{10}", kv.Key, k.first.index, k.len, k.outT, k.p[Mathf.Min(25, k.len)], cut, rest, k.island ? "island" : "-", k.lanes, k.p[Mathf.Min(60, k.len)], k.first.name));
                }
            }
            foreach (var kv in at) foreach (var k in kv.Value) foreach (var x in k.st) if (move.TryGetValue(x.e.index, out var a))
            {
                move.Remove(x.e.index); back.TryGetValue(x.e.index, out var b); float any = 0f; for (int i = 0; i < a.Length; i++) { a[i] = -x.side * (a[i] - (b != null ? b[i] : 0f)); any = Mathf.Max(any, Mathf.Abs(a[i])); }
                if (any > 0.02f) KcAdd(x.e, new Ease { shift = true, fromA = true, dw = 1f, len = x.e.length + 1f, d0 = 0f, prof = a, profD0 = 0f, profDs = x.e.length / (a.Length - 1), tag = -(5000000L + x.e.index) });
            }
            if (sqz.Count > 0) kcSq = sqz; if (tell != null) System.IO.File.WriteAllLines(KcTellTo, tell);
            KcMs = (float)clock.Elapsed.TotalMilliseconds; if (KcHalves > 0) Debug.Log("[City] LANES 144: " + KcHalves + " halves with straight curbs past a narrow median, " + sqz.Count + " pieces with narrower lanes, " + KcNoCurb + " splits left alone (no surveyed curb), " + KcMs.ToString("0", inv) + " ms");
        }
        static void KcAdd(CityMap.Edge e, Ease z) { var ez = e.lmEase; var n = new Ease[(ez?.Length ?? 0) + 1]; if (ez != null) System.Array.Copy(ez, n, ez.Length); n[n.Length - 1] = z; e.lmEase = n; }

        /// <summary>The gap between the two pavements where the photograph was measured, in metres: West Tyvola Road's bridge (a raised median of 3 m on both decks), South Clarkson Street's (0.8 m), and the
        /// two bridges with nothing but paint between the ways (East Morehead Street, North Davidson Street).</summary>
        static readonly Dictionary<int, float> kcGapOf = new Dictionary<int, float> { { 10743, 3f }, { 4897, 0.8f }, { 7067, 0.3f }, { 13306, 0.3f } };
        /// <summary>The splits where the county's pavement keeps its width (within 3 ft over the 60 m on both sides), or where the overhead photograph shows it. A list of names and no survey data.
        /// Left out because the curbs came out no better there: 7396, 8801, 10361, 12304, 13254, 14592, 17058.</summary>
        static readonly HashSet<int> kcGo = new HashSet<int>
        {
            750, 850, 893, 953, 1037, 1392, 1556, 1682, 1728, 2372, 2444, 2972, 3167, 3168, 3229, 3361, 3619, 3798, 3958, 3962, 3967, 4001, 4325, 4382,
            4477, 4520, 4572, 4804, 4805, 4855, 4858, 4875, 4897, 5001, 5040, 5045, 5065, 5079, 5159, 5463, 5731, 5984, 6045, 6047, 6146, 6320, 6380, 6389,
            6729, 6784, 6877, 6960, 7018, 7067, 7089, 7090, 7166, 7250, 7293, 7294, 7323, 7371, 7408, 7963, 8058, 8087, 8282, 8330, 8624, 8656, 8762,
            8802, 8804, 8871, 8874, 8877, 8901, 9051, 9079, 9140, 9414, 9517, 9526, 9531, 9667, 9669, 9671, 9676, 9992, 10025, 10031, 10159, 10230, 10231,
            10232, 10233, 10234, 10327, 10341, 10373, 10379, 10387, 10418, 10478, 10487, 10508, 10534, 10623, 10743, 10786, 10837, 10870, 10887, 10922, 10973, 11034, 11268,
            11314, 11406, 11420, 11458, 11480, 11504, 11599, 11682, 11693, 11807, 11919, 11932, 12438, 12525, 12593, 12622, 12735, 12854, 12855, 12856, 13023, 13024, 13100,
            13101, 13152, 13239, 13306, 13373, 13490, 13570, 13583, 13589, 13602, 13893, 13894, 14022, 14023, 14034, 14035, 14039, 14063, 14077, 14164, 14203, 14478, 
            15256, 15374, 15616, 16028, 16265, 16386, 16472, 16499, 16500, 17203, 17237, 17304, 17325, 17341, 17342, 19945, 20222
        };
    }
}
