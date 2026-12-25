using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE YELLOW LINE BESIDE A MEDIAN STRIP, IN ONE CURVE (MEDIANS-144). Until here the line was moved station by station: beside the strip it stood 22 cm off the
    //  curb, past either end it eased back over 8 m, whatever the way it had to go, and on its own edge only: at the next edge of the same street it jumped. The
    //  review of 12-25 took 19 rows out for bends of 7 to 33 degrees and a gap of 1.5 m. Here the line is worked out for the whole half in one go, over the seams of
    //  its edges: along the strip it follows the curb and may come 8 cm nearer to it, never nearer; between two strips it runs straight on; past an end it goes back
    //  over 8 to 24 m, the longer the further it has to go; then the whole is eased. The lane beside it keeps its 3 m.
    //  PSX_CITY_APPEASE=1 on (OFF by default until the row check has passed).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool AppEaseOn = System.Environment.GetEnvironmentVariable("PSX_CITY_APPEASE") == "1";
        /// <summary>edge -> (s, the line's lateral, what it was) a point a metre, where a strip moves it.</summary>
        static readonly Dictionary<int, List<Vector3>> asProf = new Dictionary<int, List<Vector3>>();
        const float AeNearM = 0.08f, AeLaneM = 3.02f, AeJoinM = 16f, AeLongM = 24f, AeRunM = 10f, AePull = 0.03f; const int AePasses = 60;
        /// <summary>Tools: the rows are read anew (another table, another switch).</summary>
        public static void AsForget(CityMap map, Trims trims) { asMap = null; AsSolve(map, trims); }
        static void AsEase(CityMap map)
        {
            asProf.Clear(); if (!AppEaseOn || asSeam.Count == 0) return; var by = new Dictionary<MsChain, List<Vector2>>();
            foreach (var kv in asSeam)
            {
                var c = msOf[kv.Key]; if (c == null) continue; var e = map.edges[kv.Key];
                foreach (var q in kv.Value) if (q.w > 0f) { LineModel.Extents(e, q.s, out _, out float ep); if (!by.TryGetValue(c, out var l)) by[c] = l = new List<Vector2>(); l.Add(new Vector2(msAt[kv.Key] + q.s, ep + q.d + 0.5f * q.gap - 0.5f * Mathf.Max(q.W, q.gap) - AsLineOut)); }
            }
            foreach (var kv in by)
            {
                var c = kv.Key; var k = kv.Value; k.Sort((a, b) => a.x.CompareTo(b.x)); const float Far = AeLongM + AeRunM;
                for (int a = 0; a < k.Count;) { int b = a; while (b + 1 < k.Count && k[b + 1].x - k[b].x < 2f * Far + 2f) b++; AeRun(map, c, k, a, b, Mathf.Max(0, Mathf.FloorToInt(k[a].x - Far)), Mathf.Min(Mathf.FloorToInt(c.len), Mathf.CeilToInt(k[b].x + Far))); a = b + 1; }
            }
        }
        static void AeRun(CityMap map, MsChain c, List<Vector2> k, int a, int b, int i0, int i1)
        {
            int n = i1 - i0 + 1; if (n < 5) return; var was = new float[n]; var low = new float[n]; var U = new float[n]; var y = new float[n]; var ls = new List<LineModel.LineAt>(12); int at = a;
            for (int i = 0; i < n; i++)
            {
                float S = i0 + i; var e = MsEdgeAt(map, c, S, out float s); ls.Clear(); LineModel.LinesAt(e, s, ls); var lay = LineModel.LayoutOf(e); float top = float.MinValue, nx = float.MinValue; foreach (var l in ls) if (AsIsYellow(e, lay, l.k)) top = Mathf.Max(top, l.lat);
                was[i] = top == float.MinValue ? float.NaN : top; foreach (var l in ls) if (l.lat < top - 0.6f) nx = Mathf.Max(nx, l.lat); low[i] = nx == float.MinValue ? float.MinValue : nx + AeLaneM; U[i] = float.NaN;
                while (at < b && k[at + 1].x <= S) at++; if (Mathf.Abs(k[at].x - S) < 1.2f) { U[i] = k[at].y; if (at < b && k[at].x <= S && k[at + 1].x - k[at].x < 2.5f && k[at + 1].x > k[at].x) U[i] = Mathf.Lerp(k[at].y, k[at + 1].y, (S - k[at].x) / (k[at + 1].x - k[at].x)); }
            }
            for (int i = 0; i < n; i++)
            {
                if (float.IsNaN(U[i])) { y[i] = float.NaN; continue; } float sum = 0f; int m = 0; for (int j = Mathf.Max(0, i - 3); j <= Mathf.Min(n - 1, i + 3); j++) if (!float.IsNaN(U[j])) { sum += U[j]; m++; } y[i] = Mathf.Min(sum / m, U[i] + AeNearM);
            }
            var pin = new bool[n];
            for (int i = 0; i < n;)
            {
                if (!float.IsNaN(U[i])) { i++; continue; } int j = i; while (j < n && float.IsNaN(U[j])) j++;   // i..j-1: no strip
                int p = i - 1; if (p >= 0 && j < n && j - p <= AeJoinM) { for (int q = i; q < j; q++) y[q] = Mathf.Lerp(y[p], y[j], (q - p) / (float)(j - p)); i = j; continue; }
                float Off(int q) => q < 0 || q >= n || float.IsNaN(was[q]) ? 0f : y[q] - was[q]; float Len(float o) => Mathf.Clamp(Mathf.Sqrt(140f * Mathf.Abs(o)), 8f, AeLongM); float op = Off(p), oj = Off(j), lp = Len(op), lj = Len(oj);
                for (int q = i; q < j; q++) { float f(float t) { t = Mathf.Clamp01(t); return 1f - t * t * (3f - 2f * t); } float wp = p >= 0 ? f((q - p) / lp) : 0f, wj = j < n ? f((j - q) / lj) : 0f; y[q] = was[q] + (wp + wj > 1f ? (op * wp + oj * wj) / (wp + wj) : op * wp + oj * wj); pin[q] = (p < 0 || q - p > lp + AeRunM) && (j >= n || j - q > lj + AeRunM); }
                i = j;
            }
            var z = new float[n];
            for (int pass = 0; pass < AePasses; pass++)
            {
                for (int i = 0; i < n; i++)
                {
                    z[i] = y[i]; if (pin[i] || float.IsNaN(y[i]) || i == 0 || i == n - 1 || float.IsNaN(y[i - 1]) || float.IsNaN(y[i + 1])) continue; float v = 0.25f * y[i - 1] + 0.5f * y[i] + 0.25f * y[i + 1]; bool on = !float.IsNaN(U[i]); if (!on && !float.IsNaN(was[i])) v += AePull * (was[i] - v);
                    if (on) { v = Mathf.Max(v, Mathf.Min(U[i], low[i])); v = Mathf.Min(v, U[i] + AeNearM); } z[i] = v;
                }
                var t = y; y = z; z = t;
            }
            // the corner at a nose, where the line is held hardest, is rounded; what then comes too near the curb is taken off over a longer stretch
            float Mean(float[] v, int i, int r) { float sum = 0f, ws = 0f; for (int j = Mathf.Max(0, i - r); j <= Mathf.Min(n - 1, i + r); j++) { if (float.IsNaN(v[j])) continue; float w = r + 1 - Mathf.Abs(j - i); sum += w * v[j]; ws += w; } return ws > 0f ? sum / ws : float.NaN; }
            var free = new float[n]; for (int i = 0, d = 99; i < n; i++) { d = pin[i] ? 0 : d + 1; free[i] = d; } for (int i = n - 1, d = 99; i >= 0; i--) { d = pin[i] ? 0 : d + 1; free[i] = Mathf.Clamp01(Mathf.Min(free[i], d) / 6f); }
            for (int i = 0; i < n; i++) z[i] = float.IsNaN(y[i]) ? y[i] : Mathf.Lerp(y[i], Mean(y, i, 6), free[i]);
            var over = new float[n]; var wide = new float[n]; for (int i = 0; i < n; i++) over[i] = float.IsNaN(U[i]) || float.IsNaN(z[i]) ? 0f : Mathf.Max(0f, z[i] - U[i] - AeNearM);
            for (int i = 0; i < n; i++) { float m = 0f; for (int j = Mathf.Max(0, i - 5); j <= Mathf.Min(n - 1, i + 5); j++) m = Mathf.Max(m, over[j]); wide[i] = m; }
            for (int i = 0; i < n; i++) y[i] = z[i] - Mean(wide, i, 5) * free[i];
            for (int i = 0; i < n; i++)
            {
                if (float.IsNaN(y[i]) || pin[i]) continue; float S = i0 + i; for (int q = 0; q < c.e.Length; q++)
                {
                    // (a point on either edge where two meet, or no line between the last whole metre and the node)
                    float s = S - c.s0[q], L = map.edges[c.e[q]].length; if (s < -1f || s > L + 1f) continue; if (!asProf.TryGetValue(c.e[q], out var l)) asProf[c.e[q]] = l = new List<Vector3>(); l.Add(new Vector3(s, y[i], float.IsNaN(was[i]) ? y[i] : was[i]));
                }
            }
        }
        /// <summary>The line's place at a station (false: no strip moves it there).</summary>
        static bool AeAt(int e, float s, out float lat, out float by)
        {
            lat = by = 0f; if (!asProf.TryGetValue(e, out var l) || l.Count == 0 || s < l[0].x - 0.01f || s > l[l.Count - 1].x + 0.01f) return false; int lo = 0, hi = l.Count - 1; while (lo < hi) { int m = (lo + hi + 1) >> 1; if (l[m].x <= s) lo = m; else hi = m - 1; }
            if (lo + 1 >= l.Count) { lat = l[lo].y; by = l[lo].y - l[lo].z; return true; } if (l[lo + 1].x - l[lo].x > 1.6f) return false; float t = Mathf.Clamp01((s - l[lo].x) / (l[lo + 1].x - l[lo].x)); lat = Mathf.Lerp(l[lo].y, l[lo + 1].y, t); by = Mathf.Lerp(l[lo].y - l[lo].z, l[lo + 1].y - l[lo + 1].z, t); return true;
        }
        /// <summary>A span longer than this is drawn in pieces where the line beside a strip bends in it. Only the paint and the pavement between the same two cross-sections
        /// are cut: a new cross-section would have shaped the verge and the bank anew (free steps in the grass 30 m beside Wilkinson and at Eastway, 12-25).</summary>
        const float AeSpanM = 2.6f;
        static bool AeCuts(CityMap.Edge e, float a, float b) => AppEaseOn && !asBusy && e.oneway && Mathf.Abs(b - a) > AeSpanM && AeMoves(e.index, Mathf.Min(a, b), Mathf.Max(a, b));
        static int AeRibbon(Bucket bk, TileMeshes tm, CityMap.Edge e, in Section A, in Section B, float v0, float v1)
        {
            int n = Mathf.CeilToInt(Mathf.Abs(B.s - A.s) / 2f), q = 0; var a = A; for (int i = 1; i <= n; i++) { float t = i / (float)n; var b = i == n ? B : AeBetween(A, B, t); q += Mathf.Max(1, EmitRibbon(bk, tm, e, a, b, Mathf.Lerp(v0, v1, (i - 1f) / n), Mathf.Lerp(v0, v1, t))); a = b; } return q;
        }
        static Section AeBetween(in Section A, in Section B, float t)
        {
            var c = t < 0.5f ? A : B; c.s = Mathf.Lerp(A.s, B.s, t); c.L = Vector3.Lerp(A.L, B.L, t); c.R = Vector3.Lerp(A.R, B.R, t); c.P = Vector2.Lerp(A.P, B.P, t); c.right = Vector2.Lerp(A.right, B.right, t).normalized; c.hw = Mathf.Lerp(A.hw, B.hw, t); c.centre = Mathf.Lerp(A.centre, B.centre, t); c.uL = Mathf.Lerp(A.uL, B.uL, t); c.uR = Mathf.Lerp(A.uR, B.uR, t); return c;
        }
        static bool AeMoves(int e, float a, float b)
        {
            if (!asProf.TryGetValue(e, out var l)) return false; foreach (var q in l) if (q.x > a - 1f && q.x < b + 1f && Mathf.Abs(q.y - q.z) > 0.02f) return true; return false;
        }
    }
}
