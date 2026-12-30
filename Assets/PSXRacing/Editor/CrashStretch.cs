using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE RULER of the stretch check (CrashBench.Stretch): how much longer a lamp or the metal one can see got, and how long the longest STRIP of
    /// such metal is, as the eye meets it on the bent car (coordinator, 12-28: "no strip longer than about 2 in stretched over 1.5 times").
    /// Nothing of the editor in here: the bench outside the engine measures with the same file.
    /// </summary>
    internal static class CrashStretch
    {
        /// <summary>What fails: a lamp's triangle longer than this; metal over this in a strip longer than two inches (m).</summary>
        public const float LampMost = 1.03f, MetalMost = 1.5f, StripMost = 0.051f;
        /// <summary>...finer than this nobody sees (m, on the bent car).</summary>
        const float Hair = 0.004f;
        /// <summary>Not looked at: the pan, a wheel well, the bowl under a pop-up lamp's lid, our own dark walls.</summary>
        public const byte Skip = 9;

        public sealed class Found { public float lamp = 1f, metal = 1f, lampCm2, metalCm2, strip; public string lampAt = "", metalAt = "", stripAt = ""; public Vector3 stripMid; }

        /// <summary>The largest stretch of a triangle, whole against bent.</summary>
        public static float Longer(Vector3 a, Vector3 b, Vector3 c, Vector3 A, Vector3 B, Vector3 C)
        {
            Vector3 u = b - a, v = c - a; float l = u.magnitude; if (l < 1e-6f) return 1f;
            Vector3 e = u / l; float vx = Vector3.Dot(v, e), vy = (v - e * vx).magnitude; if (vy < 1e-6f) return 1f;
            Vector3 fx = (B - A) / l, fy = (C - A - fx * vx) / vy; float p = Vector3.Dot(fx, fx), q = Vector3.Dot(fy, fy), r = Vector3.Dot(fx, fy);
            return Mathf.Sqrt((p + q) * 0.5f + Mathf.Sqrt((p - q) * (p - q) * 0.25f + r * r));
        }

        /// <summary>Which triangles one can see from outside with the places where <paramref name="P"/> has them: depth maps from sixteen sides, one from above, none from below.</summary>
        public static bool[] Seen(CrashSource s, Vector3[] P)
        {
            const int N = 420; const float G = 0.013f; var T = s.tris; var W = s.weld;
            var seen = new bool[T.Length / 3]; var z = new float[N * N]; var id = new int[N * N]; Vector3 c0 = s.bounds.center;
            for (int k = 0; k < 17; k++)
            {
                float el = (k == 16 ? 89f : k < 8 ? 3f : 35f) * Mathf.Deg2Rad, az = (k * 45f + (k < 8 ? 0f : 22.5f)) * Mathf.Deg2Rad;
                Vector3 d = new Vector3(Mathf.Cos(el) * Mathf.Sin(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Cos(az)), u = Vector3.Cross(Vector3.up, d).normalized, v = Vector3.Cross(d, u);
                for (int i = 0; i < z.Length; i++) { z[i] = float.MinValue; id[i] = -1; }
                for (int i = 0; i + 2 < T.Length; i += 3)
                {
                    Vector3 A = P[W[T[i]]] - c0, B = P[W[T[i + 1]]] - c0, C = P[W[T[i + 2]]] - c0;
                    float ax = Vector3.Dot(A, u) / G + N / 2, ay = Vector3.Dot(A, v) / G + N / 2, bx = Vector3.Dot(B, u) / G + N / 2, by = Vector3.Dot(B, v) / G + N / 2, cx = Vector3.Dot(C, u) / G + N / 2, cy = Vector3.Dot(C, v) / G + N / 2;
                    float ar = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay); if (Mathf.Abs(ar) < 1e-6f) continue;
                    float zA = Vector3.Dot(A, d), zB = Vector3.Dot(B, d), zC = Vector3.Dot(C, d);
                    int x0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(ax, Mathf.Min(bx, cx)) - 0.5f)), x1 = Mathf.Min(N - 1, Mathf.FloorToInt(Mathf.Max(ax, Mathf.Max(bx, cx)) - 0.5f));
                    int y0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(ay, Mathf.Min(by, cy)) - 0.5f)), y1 = Mathf.Min(N - 1, Mathf.FloorToInt(Mathf.Max(ay, Mathf.Max(by, cy)) - 0.5f));
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float px = x + 0.5f - ax, py = y + 0.5f - ay, w1 = (px * (cy - ay) - (cx - ax) * py) / ar, w2 = ((bx - ax) * py - px * (by - ay)) / ar;
                            if (w1 < 0f || w2 < 0f || w1 + w2 > 1f) continue;
                            float q = zA + (zB - zA) * w1 + (zC - zA) * w2; int o = y * N + x; if (q > z[o]) { z[o] = q; id[o] = i; }
                        }
                }
                foreach (int i in id) if (i >= 0) seen[i / 3] = true;
            }
            return seen;
        }

        /// <summary>What each triangle is: metal, a stiff piece, neither, or not looked at.</summary>
        public static byte[] Kinds(CrashSource s)
        {
            var sheet = s.sheet; var T = s.tris; var W = s.weld; var R = s.wpos; var kind = new byte[T.Length / 3]; float floor = s.bounds.min.y + 0.10f * s.bounds.size.y;
            for (int i = 0; i < kind.Length; i++)
            {
                int a = T[3 * i], b = T[3 * i + 1], d = T[3 * i + 2]; Vector3 f = Vector3.Cross(R[W[b]] - R[W[a]], R[W[d]] - R[W[a]]);
                Vector2 mid = (s.uv[a] + s.uv[b] + s.uv[d]) / 3f; kind[i] = sheet == null ? CrashHard.Metal : sheet.At(mid);
                // (a lamp is what lights up, by the sheet's own light mask; a plate or a badge what the code took for one piece. The rest
                // of that kind is liner, wheel well and pan: sheet)
                int u = s.taut.unitOf[W[a]]; if (kind[i] == CrashHard.Piece && !sheet.Lit(mid) && (u < 0 || s.taut.unitOf[W[b]] != u || s.taut.unitOf[W[d]] != u)) kind[i] = CrashHard.Metal;
                bool well = s.well != null && (s.well[W[a]] || s.well[W[b]] || s.well[W[d]]);
                if (well || s.dark[a] != 0 || kind[i] == CrashHard.Piece && (f.y < -0.7f * f.magnitude || R[W[a]].y < floor)) kind[i] = Skip;
            }
            return kind;
        }

        static string At(Vector3 q) => $"at {q.x:0.00} {q.y:0.00} {q.z:0.00}";

        /// <summary>One bent shape measured. <paramref name="sofar"/>: only a strip longer than this is looked at again on the bent car (what the bending hid does not count).</summary>
        public static Found Of(CrashSource s, CrashWork w, bool[] seen, byte[] kind, float sofar = 0f)
        {
            var o = new Found(); var T = s.tris; var W = s.weld; var R = Steel(s, w); var over = new List<int>();
            for (int i = 0; i < kind.Length; i++)
            {
                if (!seen[i] || kind[i] == Skip) continue;
                int a = W[T[3 * i]], b = W[T[3 * i + 1]], d = W[T[3 * i + 2]]; Vector3 ma = s.wpos[a] + w.Move(a) - R[a], mb = s.wpos[b] + w.Move(b) - R[b], md = s.wpos[d] + w.Move(d) - R[d];
                if (ma == mb && mb == md) continue;
                Vector3 A = R[a] + ma, B = R[b] + mb, D = R[d] + md; float l = Longer(R[a], R[b], R[d], A, B, D);
                if (kind[i] == CrashHard.Piece)
                {
                    if (l > LampMost) o.lampCm2 += 0.5e4f * Vector3.Cross(R[b] - R[a], R[d] - R[a]).magnitude;
                    if (l > o.lamp) { o.lamp = l; o.lampAt = $"{At((R[a] + R[b] + R[d]) / 3f)}, pieces {s.taut.unitOf[a]} {s.taut.unitOf[b]} {s.taut.unitOf[d]}, stiff {s.stiff[s.wcomp[a]]}"; }
                    continue;
                }
                if (kind[i] != CrashHard.Metal || l <= MetalMost) continue;
                float ar = Vector3.Cross(B - A, D - A).magnitude, side = Mathf.Max((B - A).magnitude, Mathf.Max((D - B).magnitude, (A - D).magnitude));
                if (ar < Hair * side) continue;
                over.Add(i); o.metalCm2 += 0.5e4f * Vector3.Cross(R[b] - R[a], R[d] - R[a]).magnitude;
                if (l > o.metal) { o.metal = l; o.metalAt = At((R[a] + R[b] + R[d]) / 3f); }
            }
            if (Longest(s, w, over, null, o) > Mathf.Max(StripMost, sofar))
            {
                var P = new Vector3[R.Length]; for (int i = 0; i < P.Length; i++) P[i] = s.wpos[i] + w.Move(i);
                Longest(s, w, over, Seen(s, P), o);
            }
            return o;
        }

        /// <summary>Which place of the steel each corner stands for: where it was made, or where along its sheet it was put onto a fold (the picture goes with it).</summary>
        static Vector3[] Steel(CrashSource s, CrashWork w)
        {
            if (w.slid.Length != s.wpos.Length) return s.wpos;
            var R = (Vector3[])s.wpos.Clone(); for (int i = 0; i < R.Length; i++) R[i] += w.slid[i];
            return R;
        }

        static float Longest(CrashSource s, CrashWork w, List<int> over, bool[] seen, Found o)
        {
            var T = s.tris; var W = s.weld; var R = s.wpos; var root = new Dictionary<int, int>();
            int Root(int i) { while (root.TryGetValue(i, out int p) && p != i) i = p; return i; }
            foreach (int i in over)
            {
                if (seen != null && !seen[i]) continue;
                int a = Root(W[T[3 * i]]);
                for (int k = 0; k < 3; k++) { int q = Root(W[T[3 * i + k]]); root[q] = a; }
            }
            var lo = new Dictionary<int, Vector3>(); var hi = new Dictionary<int, Vector3>(); o.strip = 0f; o.stripAt = "";
            foreach (int i in new List<int>(root.Keys))
            {
                int r = Root(i); Vector3 p = R[i] + w.Move(i);
                lo[r] = lo.TryGetValue(r, out var l) ? Vector3.Min(l, p) : p; hi[r] = hi.TryGetValue(r, out var h) ? Vector3.Max(h, p) : p;
            }
            foreach (var e in lo) { float d = (hi[e.Key] - e.Value).magnitude; if (d > o.strip) { o.strip = d; o.stripAt = At(R[e.Key]); o.stripMid = (hi[e.Key] + e.Value) * 0.5f; } }
            return o.strip;
        }
    }
}
