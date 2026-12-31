using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// NO LINE TURNS A CORNER WHERE A ROAD LAID FROM THE PHOTO MEETS THE LAP'S OWN (12-31, Gillespie Gap at 5,500 m: the photo's road crosses the
    /// race line on a slant there, 2.4 m left of it 40 m before, and the lap's strip went straight on: the yellow line, both white lines and the
    /// edges turned by 6 to 11 degrees on one rung). The lines are read out of the scene as they are drawn - the lap's strip, the laid paint -, and
    /// where one turns by more than <see cref="Kink"/> degrees within 10 ft (over and above the bend it lies in) the middle and both edge lines are
    /// led in ONE curve (the least change of bend, both ends met with their direction and their bend) over at least 200 ft across a joint. What
    /// stands beside them - pavement, edges, gravel, ground, rails - moves with them, running out 28 ft past the edge line.
    /// The meshes are changed where they are stored, no stage is built again; a second run finds nothing left to do. The lanes of rivals and traffic
    /// come back as a list for <see cref="StageMends"/>. The laid pavement also learns where on the lap it lies: PSX/Lit gives it the age and the
    /// wheel tracks of the race road there (before: an unmarked slab beside a worn road, a hard edge of tone at each joint).
    /// </summary>
    internal static class StageLineEase
    {
        const float Step = 0.5f;            // m between two readings of a line
        internal const float Kink = 2f;     // degrees within 10 ft that count as a corner
        const float Joint = 62f, Most = 122f, Inside = 14f;      // the curve across a joint (200 ft) and elsewhere at least, at most (m)
        const float Look = 15f, Shoulder = 1.6f, RunOut = 7f;    // read to 15 m from the race line; past the edge line the ground moves whole for 1.6 m and runs out over 7
        const float EdgeIn = 0.32f;         // the lap's edge line, its middle that far inside the strip's edge

        internal sealed class Lane { public Vector3 at; public Vector4 w; public float own; }

        // ------------------------------------------------------------------ the lap as a frame: metres along (waypoints), metres right
        sealed class Lap
        {
            public readonly TrackPath p; public readonly int n; public readonly bool ends; public readonly float sp, len; readonly Dictionary<long, List<int>> cell = new Dictionary<long, List<int>>(); const float C = 16f;
            public Lap(TrackPath path)
            {
                p = path; n = path.Count; ends = path.HasEnds; sp = path.spacing; len = (ends ? n - 1 : n) * sp;
                for (int i = 0; i < n; i++) { var q = path.GetPoint(i); long k = Key(q.x, q.z); if (!cell.TryGetValue(k, out var l)) cell[k] = l = new List<int>(); l.Add(i); }
            }
            static long Key(float x, float z) => ((long)Mathf.FloorToInt(x / C) << 32) ^ (uint)Mathf.FloorToInt(z / C);
            public float Wrap(float s) => ends ? Mathf.Clamp(s, 0f, len) : Mathf.Repeat(s, len);
            public Vector3 At(float s, out Vector3 fwd, out Vector3 right)
            {
                float u = (ends ? Mathf.Clamp(s, 0f, len) : s) / sp; int i = Mathf.FloorToInt(u); float k = u - i; var t = Vector3.Slerp(p.GetTangent(i), p.GetTangent(i + 1), k); t.y = 0f; fwd = t.normalized; right = Vector3.Cross(Vector3.up, fwd).normalized;
                var c = Vector3.Lerp(p.GetPoint(i), p.GetPoint(i + 1), k); if (ends && s > len) c += fwd * (s - len); else if (ends && s < 0f) c += fwd * s; return c;
            }
            /// <summary>Where on the lap a place lies. far: how far off it is looked for (m).</summary>
            public bool Of(Vector3 q, float far, out float s, out float lat)
            {
                int best = -1; float bd = float.MaxValue; int r = Mathf.CeilToInt((far + 3f) / C), cx = Mathf.FloorToInt(q.x / C), cz = Mathf.FloorToInt(q.z / C); s = lat = 0f;
                for (int a = -r; a <= r; a++) for (int b = -r; b <= r; b++)
                    if (cell.TryGetValue(((long)(cx + a) << 32) ^ (uint)(cz + b), out var l)) foreach (int i in l) { var d = p.GetPoint(i) - q; float dy = Mathf.Max(0f, Mathf.Abs(d.y) - 4f); d.y = 0f; float m = d.sqrMagnitude + 9f * dy * dy; if (m < bd) { bd = m; best = i; } }
                if (best < 0 || bd > (far + 4f) * (far + 4f)) return false;
                s = best * sp;
                for (int k = 0; k < 9; k++) { var c = At(s, out var f, out _); float ds = Vector3.Dot(new Vector3(q.x - c.x, 0f, q.z - c.z), f); s += Mathf.Clamp(ds, -4f, 4f) * 0.8f; if (Mathf.Abs(ds) < 0.002f) break; }
                var e = At(s, out _, out var rt); lat = (q.x - e.x) * rt.x + (q.z - e.z) * rt.z; s = Wrap(s); return Mathf.Abs(lat) <= far;
            }
        }

        // ------------------------------------------------------------------ the three lines, as drawn
        sealed class Lines
        {
            public Lap lap; public int N; public float[] Y, L, R; public bool[] ring;
            public int I(int k) => lap.ends ? Mathf.Clamp(k, 0, N - 1) : ((k % N) + N) % N;
            public float At(float[] a, float s) { float u = s / Step; int i = Mathf.FloorToInt(u); return Mathf.Lerp(a[I(i)], a[I(i + 1)], u - i); }
            public Vector2 X(float[] a, int k) { var c = lap.At(k * Step, out _, out var r); float v = a[I(k)]; return new Vector2(c.x + r.x * v, c.z + r.z * v); }
        }

        static void Seg(Lines o, float[] into, float s0, float a0, float s1, float a1)
        {
            float len = o.lap.len; if (!o.lap.ends) { if (s1 < s0 - len * 0.5f) s1 += len; else if (s0 < s1 - len * 0.5f) s0 += len; }
            if (s1 < s0) { (s0, s1) = (s1, s0); (a0, a1) = (a1, a0); }
            if (s1 - s0 > 12f) return;
            for (int k = Mathf.CeilToInt(s0 / Step - 1e-3f); k * Step <= s1 + 1e-3f; k++) into[o.I(k)] = Mathf.Lerp(a0, a1, Mathf.InverseLerp(s0, s1, k * Step));
        }

        /// <summary>The lap's own strip: its middle and its two edge lines, where it is laid.</summary>
        static Lines Read(TrackPath path, Lap lap, float half, List<(MeshRenderer r, Mesh m)> laid, List<int> joints)
        {
            var o = new Lines { lap = lap, N = Mathf.FloorToInt(lap.len / Step) + (lap.ends ? 1 : 0) }; float[] New() { var a = new float[o.N]; for (int i = 0; i < a.Length; i++) a[i] = float.NaN; return a; }
            o.Y = New(); o.L = New(); o.R = New(); o.ring = new bool[o.N];
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (r.name != "Road") continue; var m = r.GetComponent<MeshFilter>()?.sharedMesh; if (m == null || m.vertexCount % 3 != 0) continue; var V = m.vertices; var tf = r.transform; int rings = V.Length / 3; var gap = new bool[rings];
                foreach (var grp in Enumerable.Range(0, m.subMeshCount)) { var T = m.GetTriangles(grp); for (int t = 0; t + 2 < T.Length; t += 3) { int a = Mathf.Min(T[t], Mathf.Min(T[t + 1], T[t + 2])) / 3, b = Mathf.Max(T[t], Mathf.Max(T[t + 1], T[t + 2])) / 3; if (b == a + 1) gap[a] = true; } }
                float inL = (half - EdgeIn) / half;
                for (int i = 0; i + 1 < rings; i++)
                {
                    if (!gap[i]) continue; Vector3 W(int k) => tf.TransformPoint(V[k]);
                    Vector3 c0 = W(3 * i + 1), c1 = W(3 * i + 4); if (!lap.Of(c0, 4f, out float s0, out float a0) || !lap.Of(c1, 4f, out float s1, out float a1)) continue;
                    Seg(o, o.Y, s0, a0, s1, a1); { float u0 = s0, u1 = s1; if (!lap.ends && u1 < u0 - lap.len * 0.5f) u1 += lap.len; for (int k = Mathf.CeilToInt(u0 / Step - 1e-3f); k * Step <= u1 + 1e-3f; k++) o.ring[o.I(k)] = true; }
                    foreach (int side in new[] { 0, 2 })
                    {
                        Vector3 e0 = Vector3.Lerp(c0, W(3 * i + side), inL), e1 = Vector3.Lerp(c1, W(3 * i + 3 + side), inL);
                        if (lap.Of(e0, 8f, out s0, out a0) && lap.Of(e1, 8f, out s1, out a1)) Seg(o, side == 0 ? o.L : o.R, s0, a0, s1, a1);
                    }
                }
            }
            if (joints.Count == 0) return o;
            // the laid paint: where it crosses each reading's rung
            var yel = new Dictionary<int, List<Vector2>>(); var whi = new Dictionary<int, List<Vector2>>();
            foreach (var (r, m) in laid)
            {
                var mats = r.sharedMaterials; var V = m.vertices; var U = m.uv; var tf = r.transform;
                for (int g = 0; g < m.subMeshCount && g < mats.Length; g++)
                {
                    if (mats[g] == null || !mats[g].name.Contains("SidePaint")) continue; var T = m.GetTriangles(g); var at = new Dictionary<int, Vector3>();
                    Vector3 F(int k) { if (at.TryGetValue(k, out var f)) return f; var q = tf.TransformPoint(V[k]); return at[k] = lap.Of(q, Look, out float s, out float a) ? new Vector3(s, a, 1f) : Vector3.zero; }
                    for (int t = 0; t + 2 < T.Length; t += 3)
                    {
                        Vector3 a = F(T[t]), b = F(T[t + 1]), c = F(T[t + 2]); if (a.z * b.z * c.z == 0f) continue; float lo = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), hi = Mathf.Max(a.x, Mathf.Max(b.x, c.x)); if (hi - lo > 30f) continue;
                        var into = U[T[t]].x > 0.25f ? yel : whi;
                        for (int k = Mathf.CeilToInt(lo / Step); k * Step <= hi; k++)
                        {
                            float s = k * Step, x0 = float.MaxValue, x1 = float.MinValue;
                            void E(Vector3 p, Vector3 q) { if ((p.x - s) * (q.x - s) > 0f || Mathf.Abs(p.x - q.x) < 1e-6f) return; float v = Mathf.Lerp(p.y, q.y, (s - p.x) / (q.x - p.x)); x0 = Mathf.Min(x0, v); x1 = Mathf.Max(x1, v); }
                            E(a, b); E(b, c); E(c, a); if (x0 > x1) continue; if (!into.TryGetValue(o.I(k), out var l)) into[o.I(k)] = l = new List<Vector2>(); l.Add(new Vector2(x0, x1));
                        }
                    }
                }
            }
            foreach (var d in new[] { yel, whi })
                foreach (int k in d.Keys.ToArray())
                {
                    var l = d[k]; l.Sort((a, b) => a.x.CompareTo(b.x)); var u = new List<Vector2>(); foreach (var q in l) if (u.Count > 0 && q.x < u[u.Count - 1].y + 0.02f) u[u.Count - 1] = new Vector2(u[u.Count - 1].x, Mathf.Max(u[u.Count - 1].y, q.y)); else u.Add(q); d[k] = u;
                }
            // from each joint into the laid stretch: the line goes on where the last reading and its direction say
            foreach (int j0 in joints)
                foreach (int dir in new[] { 1, -1 })
                {
                    if (!float.IsNaN(o.Y[o.I(j0 + 2 * dir)]) && o.ring[o.I(j0 + 2 * dir)]) continue;
                    int from = j0; while (float.IsNaN(o.Y[o.I(from)]) && Mathf.Abs(from - j0) < 6) from -= dir; if (float.IsNaN(o.Y[o.I(from)])) continue;
                    Follow(o.Y, yel, true); Follow(o.L, whi, false); Follow(o.R, whi, false);
                    void Follow(float[] a, Dictionary<int, List<Vector2>> d, bool two)
                    {
                        float last = a[o.I(from)], slope = 0f; int blank = 0; if (float.IsNaN(last)) return;
                        for (int q = 1; q < Mathf.RoundToInt(240f / Step); q++)
                        {
                            int k = o.I(from + q * dir); if (o.ring[k] && q > 8) break; float want = last + slope * (blank + 1); float got = float.NaN;
                            if (d.TryGetValue(k, out var l))
                            {
                                int b = -1; float bd = 0.5f + 0.05f * blank; for (int i = 0; i < l.Count; i++) { float c = (l[i].x + l[i].y) * 0.5f, e = Mathf.Abs(c - want); if (e < bd) { bd = e; b = i; } }
                                if (b >= 0)
                                {
                                    float x0 = l[b].x, x1 = l[b].y; if (two) foreach (var p in l) if (p.x > x1 - 0.01f && p.y < x0 + 0.5f || p.y < x0 + 0.01f && p.x > x1 - 0.5f) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.y); }
                                    got = (x0 + x1) * 0.5f;
                                }
                            }
                            if (float.IsNaN(got)) { if (++blank > 24) break; continue; }
                            float s = (got - last) / (blank + 1); slope = Mathf.Lerp(slope, Mathf.Clamp(s, -0.25f, 0.25f), 0.35f);
                            for (int m = 1; m <= blank; m++) a[o.I(from + (q - blank - 1 + m) * dir)] = Mathf.Lerp(last, got, m / (float)(blank + 1));      // (a gap in the paint: straight across)
                            a[k] = got; last = got; blank = 0;
                        }
                    }
                }
            return o;
        }

        // ------------------------------------------------------------------ corners
        static float Turn(Lines o, float[] a, int k)
        {
            for (int q = k - 3; q <= k + 3; q++) if (float.IsNaN(a[o.I(q)])) return float.NaN;
            Vector2 x0 = o.X(a, k - 3), x1 = o.X(a, k), x2 = o.X(a, k + 3); return Vector2.SignedAngle(x1 - x0, x2 - x1);
        }
        /// <summary>How much more a line turns within 10 ft than it does before and after.</summary>
        static float Over(Lines o, float[] a, int k)
        {
            float t = Turn(o, a, k); if (float.IsNaN(t)) return 0f; var near = new List<float>(); for (int q = 8; q <= 24; q += 2) foreach (int s in new[] { -1, 1 }) { float v = Turn(o, a, k + s * q); if (!float.IsNaN(v)) near.Add(v); }
            if (near.Count < 6) return 0f; near.Sort(); return t - near[near.Count / 2];
        }

        // ------------------------------------------------------------------ one curve: the least change of bend between two places that stay
        /// <summary>v at k0..k1 (steps) so that the line P + v R has the least third differences; three steps past each end stay as they are.</summary>
        static float[] Smooth(System.Func<int, Vector2> P, System.Func<int, Vector2> R, System.Func<int, float> old, int k0, int k1)
        {
            int n = k1 - k0 + 1; var A = new double[n, 4]; var b = new double[n]; double[] c = { -1, 3, -3, 1 }; var o = P(k0);
            var p = new double[n + 6, 2]; var r = new double[n + 6, 2]; var v = new double[n + 6];
            for (int i = 0; i < n + 6; i++) { int k = k0 - 3 + i; var q = P(k) - o; var d = R(k); p[i, 0] = q.x; p[i, 1] = q.y; r[i, 0] = d.x; r[i, 1] = d.y; v[i] = i < 3 || i >= n + 3 ? old(k) : 0.0; }
            for (int i = 0; i + 3 < n + 6; i++)
            {
                double x = 0, y = 0; for (int q = 0; q < 4; q++) { x += c[q] * (p[i + q, 0] + v[i + q] * r[i + q, 0]); y += c[q] * (p[i + q, 1] + v[i + q] * r[i + q, 1]); }
                for (int q = 0; q < 4; q++)
                {
                    int g = i + q - 3; if (g < 0 || g >= n) continue; b[g] -= c[q] * (r[i + q, 0] * x + r[i + q, 1] * y);
                    for (int w = q; w < 4; w++) { int h = i + w - 3; if (h >= 0 && h < n) A[g, h - g] += c[q] * c[w] * (r[i + q, 0] * r[i + w, 0] + r[i + q, 1] * r[i + w, 1]); }
                }
            }
            // banded LDL
            for (int i = 0; i < n; i++)
            {
                double d = A[i, 0]; if (d < 1e-14) d = A[i, 0] = 1e-14;
                for (int q = 1; q < 4 && i + q < n; q++) { double f = A[i, q] / d; for (int w = q; w < 4 && i + w < n; w++) A[i + q, w - q] -= f * A[i, w]; b[i + q] -= f * b[i]; }
            }
            var z = new float[n]; var xs = new double[n];
            for (int i = n - 1; i >= 0; i--) { double x = b[i]; for (int q = 1; q < 4 && i + q < n; q++) x -= A[i, q] * xs[i + q]; xs[i] = x / A[i, 0]; z[i] = (float)xs[i]; }
            return z;
        }

        // ------------------------------------------------------------------ all of it
        internal static List<Lane> Run(string id, TrackPath path, StringBuilder sb)
        {
            var lanes = new List<Lane>(); var lap = new Lap(path); float half = path.roadWidth * 0.5f; var laid = new List<(MeshRenderer, Mesh)>(); var joints = new List<int>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) if (r.name.StartsWith("SideRoad_W") && !r.name.Contains("Land")) { var m = r.GetComponent<MeshFilter>()?.sharedMesh; if (m != null) laid.Add((r, m)); }
            if (path.HasWide) for (int i = 0; i < path.Count; i++) if (path.WideFlags(i) != 0 != (path.WideFlags(i + 1) != 0) && !(path.HasEnds && i == path.Count - 1)) joints.Add(Mathf.RoundToInt((path.WideFlags(i) != 0 ? i : i + 1) * path.spacing / Step));
            if (laid.Count == 0 || joints.Count == 0) return lanes;
            var o = Read(path, lap, half, laid, joints); int N = o.N; var dY = new float[N]; var dL = new float[N]; var dR = new float[N]; float[] y0 = (float[])o.Y.Clone(), l0 = (float[])o.L.Clone(), r0 = (float[])o.R.Clone();
            for (int k = 0; k < N; k++) { if (float.IsNaN(l0[k])) l0[k] = y0[k] - (half - EdgeIn); if (float.IsNaN(r0[k])) r0[k] = y0[k] + (half - EdgeIn); }
            var spans = new List<(int a, int b)>(); var names = new[] { "middle", "left line", "right line" };
            for (int pass = 0; pass < 4; pass++)
            {
                var bad = new SortedDictionary<int, (float deg, int line)>(); var A = new[] { o.Y, o.L, o.R };
                for (int k = 0; k < N; k++) for (int i = 0; i < 3; i++) { float v = Mathf.Abs(Over(o, A[i], k)); if (v > Kink && (!bad.TryGetValue(k, out var w) || w.deg < v)) bad[k] = (v, i); }
                if (bad.Count == 0) break; var ks = bad.Keys.ToList();
                for (int i = 0; i < ks.Count;)
                {
                    int j = i; while (j + 1 < ks.Count && ks[j + 1] - ks[j] < Mathf.RoundToInt(20f / Step)) j++; int ka = ks[i], kb = ks[j]; var worst = ks.GetRange(i, j - i + 1).OrderByDescending(k => bad[k].deg).First(); i = j + 1;
                    bool joint = joints.Exists(q => Mathf.Abs(q - ka) * Step < 12f || Mathf.Abs(q - kb) * Step < 12f || q > ka && q < kb); float least = joint ? Joint : Inside;
                    (float score, int a, int b, float[] y, float[] wl, float[] wr) best = (float.MaxValue, 0, 0, null, null, null); int st = Mathf.RoundToInt(2f / Step), m0 = Mathf.RoundToInt(4f / Step);
                    for (int a = ka - m0; (kb - a) * Step < Most; a -= 2 * st)
                    {
                        if (lap.ends && a < 6 || float.IsNaN(o.Y[o.I(a - 3)])) break;
                        for (int b = kb + m0; (b - a) * Step <= Most; b += 2 * st)
                        {
                            if (lap.ends && b > N - 7 || float.IsNaN(o.Y[o.I(b + 3)])) break; if (Arc(o, a, b) < least) continue;
                            Vector2 P(int k) { var c = lap.At(k * Step, out _, out _); return new Vector2(c.x, c.z); } Vector2 Rt(int k) { lap.At(k * Step, out _, out var r); return new Vector2(r.x, r.z); }
                            float WL(int k) { float v = o.L[o.I(k)]; return float.IsNaN(v) ? half - EdgeIn : o.Y[o.I(k)] - v; } float WR(int k) { float v = o.R[o.I(k)]; return float.IsNaN(v) ? half - EdgeIn : v - o.Y[o.I(k)]; }
                            var y = Smooth(P, Rt, k => o.Y[o.I(k)], a, b); var wl = Smooth(_ => Vector2.zero, _ => Vector2.right, WL, a, b); var wr = Smooth(_ => Vector2.zero, _ => Vector2.right, WR, a, b);
                            float dev = 0f; for (int k = a; k <= b; k++) { float yo = o.Y[o.I(k)]; dev = Mathf.Max(dev, Mathf.Max(Mathf.Abs(y[k - a] - yo), Mathf.Max(Mathf.Abs(y[k - a] - wl[k - a] - (yo - WL(k))), Mathf.Abs(y[k - a] + wr[k - a] - (yo + WR(k)))))); }
                            if (dev >= best.score) continue; float left = 0f; var (sy, sl, sr) = (new float[b - a + 1], new float[b - a + 1], new float[b - a + 1]);
                                for (int k = a; k <= b; k++) { int g = o.I(k); (sy[k - a], sl[k - a], sr[k - a]) = (o.Y[g], o.L[g], o.R[g]); o.Y[g] = y[k - a]; if (!float.IsNaN(o.L[g])) o.L[g] = y[k - a] - wl[k - a]; if (!float.IsNaN(o.R[g])) o.R[g] = y[k - a] + wr[k - a]; }
                                for (int k = a - 4; k <= b + 4; k += 2) foreach (var ln in new[] { o.Y, o.L, o.R }) left = Mathf.Max(left, Mathf.Abs(Over(o, ln, k)));
                                for (int k = a; k <= b; k++) { int g = o.I(k); (o.Y[g], o.L[g], o.R[g]) = (sy[k - a], sl[k - a], sr[k - a]); }
                            float score = dev + 0.6f * Mathf.Max(0f, left - 1f); if (score < best.score) best = (score, a, b, y, wl, wr);
                        }
                    }
                    string what = $"{id} {worst * Step:0} m: the {names[bad[worst].line]} turns {bad[worst].deg:0.0} degrees within 10 ft"; if (best.y == null) { sb.AppendLine(what + ": no room for a curve, left"); continue; }
                    float moved = 0f; for (int k = best.a; k <= best.b; k++)
                    {
                        int g = o.I(k), z = k - best.a; float ny = best.y[z], nl = ny - best.wl[z], nr = ny + best.wr[z]; o.Y[g] = ny; if (!float.IsNaN(o.L[g])) o.L[g] = nl; if (!float.IsNaN(o.R[g])) o.R[g] = nr;
                        dY[g] = ny - y0[g]; dL[g] = nl - l0[g]; dR[g] = nr - r0[g]; moved = Mathf.Max(moved, Mathf.Max(Mathf.Abs(dY[g]), Mathf.Max(Mathf.Abs(dL[g]), Mathf.Abs(dR[g]))));
                    }
                    spans.Add((best.a, best.b)); sb.AppendLine($"{what}: one curve from {best.a * Step:0} to {best.b * Step:0} m ({Arc(o, best.a, best.b) / 0.3048f:0} ft), at most {moved * 100f:0} cm to the side");
                }
            }
            if (spans.Count > 0) Move(id, path, lap, o, y0, l0, r0, dY, dL, dR, spans, half, lanes, sb);
            Close(id, lap, joints, laid, sb); Age(id, lap, o, laid, half, sb); AssetDatabase.SaveAssets(); return lanes;
        }

        static float Arc(Lines o, int a, int b) { float m = 0f; var p = o.X(o.Y, a); for (int k = a + 4; k <= b; k += 4) { var q = o.X(o.Y, k); m += (q - p).magnitude; p = q; } return m; }

        /// <summary>Everything the lines run on and beside moves with them.</summary>
        static void Move(string id, TrackPath path, Lap lap, Lines o, float[] y0, float[] l0, float[] r0, float[] dY, float[] dL, float[] dR, List<(int a, int b)> spans, float half, List<Lane> lanes, StringBuilder sb)
        {
            float By(float s, float lat)
            {
                float y = o.At(y0, s), dy = o.At(dY, s); if (float.IsNaN(y)) return 0f; float l = o.At(l0, s), r = o.At(r0, s), dl = o.At(dL, s), dr = o.At(dR, s); if (float.IsNaN(l)) { l = y - half + EdgeIn; dl = dy; } if (float.IsNaN(r)) { r = y + half - EdgeIn; dr = dy; }
                if (lat <= l) return dl * (1f - Mathf.SmoothStep(0f, 1f, (l - lat - Shoulder) / RunOut)); if (lat >= r) return dr * (1f - Mathf.SmoothStep(0f, 1f, (lat - r - Shoulder) / RunOut));
                return lat < y ? Mathf.Lerp(dl, dy, Mathf.InverseLerp(l, y, lat)) : Mathf.Lerp(dy, dr, Mathf.InverseLerp(y, r, lat));
            }
            var box = new List<Bounds>(); foreach (var (a, b) in spans) { var c = lap.At(a * Step, out _, out _); var g = new Bounds(c, Vector3.zero); for (int k = a; k <= b; k += 2) g.Encapsulate(lap.At(k * Step, out _, out _)); g.Expand(new Vector3(2f * Look + 6f, 24f, 2f * Look + 6f)); box.Add(g); }
            bool In(float s) { foreach (var (a, b) in spans) { float x = s; if (!lap.ends) { if (x < a * Step - 2f) x += lap.len; else if (x > b * Step + 2f) x -= lap.len; } if (x > a * Step && x < b * Step) return true; } return false; }
            var user = new Dictionary<Mesh, List<Transform>>(); void Use(Mesh m, Transform t) { if (m == null) return; if (!user.TryGetValue(m, out var l)) user[m] = l = new List<Transform>(); if (!l.Contains(t)) l.Add(t); }
            foreach (var f in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Use(f.sharedMesh, f.transform); foreach (var c in Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Use(c.sharedMesh, c.transform);
            int meshes = 0, points = 0; float most = 0f; var fixedOnes = new List<string>(); var done = new HashSet<Transform>();
            foreach (var kv in user)
            {
                var m = kv.Key; var t = kv.Value[0]; var wb = new Bounds(t.TransformPoint(m.bounds.center), Vector3.Scale(m.bounds.size, t.lossyScale) + Vector3.one * 0.1f); bool plain = t.rotation == Quaternion.identity && t.lossyScale == Vector3.one; if (!plain) wb.size = Vector3.one * wb.size.magnitude;
                bool same = kv.Value.TrueForAll(x => x.position == t.position && x.rotation == t.rotation && x.lossyScale == t.lossyScale);
                if (!same || !AssetDatabase.Contains(m) || !AssetDatabase.GetAssetPath(m).EndsWith(".asset") || !plain)
                {   // a thing of its own (a sign, a stone): it stays; named if it stands where the ground moves by more than a hand
                    foreach (var x in kv.Value) if (done.Add(x) && box.Exists(g => g.Contains(x.position)) && lap.Of(x.position, Look, out float s, out float lat) && In(s) && Mathf.Abs(By(s, lat)) > 0.1f) fixedOnes.Add($"{x.name} at {s:0} m, {lat:0.0} m, {By(s, lat) * 100f:0} cm");
                    continue;
                }
                if (!box.Exists(g => g.Intersects(wb))) continue; var V = m.vertices; int n = 0;
                for (int k = 0; k < V.Length; k++)
                {
                    var q = t.TransformPoint(V[k]); if (!box.Exists(g => g.Contains(q)) || !lap.Of(q, Look, out float s, out float lat) || !In(s)) continue; float d = By(s, lat); if (Mathf.Abs(d) < 5e-4f) continue;
                    lap.At(s, out _, out var rt); V[k] = t.InverseTransformPoint(q + rt * d); n++; most = Mathf.Max(most, Mathf.Abs(d));
                }
                if (n == 0) continue; m.vertices = V; m.RecalculateBounds(); EditorUtility.SetDirty(m); meshes++; points += n;
            }
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (!(c is MeshCollider) && done.Add(c.transform) && box.Exists(g => g.Contains(c.bounds.center)) && lap.Of(c.bounds.center, Look, out float s, out float lat) && In(s) && Mathf.Abs(By(s, lat)) > 0.1f) fixedOnes.Add($"{c.name} (collider) at {s:0} m, {lat:0.0} m, {By(s, lat) * 100f:0} cm");
            sb.AppendLine($"{id}: {points} points of {meshes} meshes moved, at most {most * 100f:0} cm" + (fixedOnes.Count > 0 ? $"; NOT moved, where the ground went more than 10 cm: {string.Join("; ", fixedOnes.Take(12))}{(fixedOnes.Count > 12 ? $" and {fixedOnes.Count - 12} more" : "")}" : ""));
            // the lanes of rivals and traffic
            if (!path.HasWide) return;
            for (int i = 0; i < path.Count; i++)
            {
                float s = i * path.spacing; if (!In(s)) continue; bool own = path.wideFlag[i] != 0; float q = path.roadWidth * 0.25f; float wl = own && path.wideL[i] > 0f ? path.wideL[i] : half, wr = own && path.wideR[i] > 0f ? path.wideR[i] : half, lf = own ? path.laneF[i] : 0f, lb = own ? path.laneB[i] : 0f, mid = own ? path.ownMid[i] : 0f;
                float yl = o.At(l0, s), yr = o.At(r0, s); if (float.IsNaN(yl) || float.IsNaN(yr)) continue; float ml = o.At(dL, s), mr = o.At(dR, s); if (Mathf.Max(Mathf.Abs(ml), Mathf.Max(Mathf.Abs(mr), Mathf.Abs(o.At(dY, s)))) < 0.02f) continue;
                lanes.Add(new Lane { at = path.GetPoint(i), w = new Vector4(wl - ml, wr + mr, lf + By(s, q + lf), lb + By(s, lb - q)), own = mid + By(s, mid + q) });
            }
        }

        /// <summary>The laid paint began a finger past the lap's own: a dark dash across every line at a joint. Its ends go a hand over it.</summary>
        static void Close(string id, Lap lap, List<int> joints, List<(MeshRenderer r, Mesh m)> laid, StringBuilder sb)
        {
            const float Over = 0.15f; int n = 0;
            foreach (var (r, m) in laid)
            {
                var mats = r.sharedMaterials; Vector3[] V = null; var tf = r.transform; bool any = false;
                for (int g = 0; g < m.subMeshCount && g < mats.Length; g++)
                {
                    if (mats[g] == null || !mats[g].name.Contains("SidePaint")) continue; V = V ?? m.vertices; var T = m.GetTriangles(g).Distinct().ToArray(); if (T.Length == 0) continue;
                    var F = new Dictionary<int, Vector2>(); foreach (int k in T) if (joints.Exists(j => (Flat(lap.At(j * Step, out _, out _)) - Flat(tf.TransformPoint(V[k]))).sqrMagnitude < 200f) && lap.Of(tf.TransformPoint(V[k]), 9f, out float s, out float lat)) F[k] = new Vector2(s, lat);
                    foreach (int j in joints)
                    {
                        float e = j * Step; int inward = 0; foreach (var f in F.Values) { if (f.x > e + 0.5f) inward++; else if (f.x < e - 0.5f) inward--; } if (inward == 0) continue; float way = inward > 0 ? -1f : 1f;      // (out of the laid stretch, over the lap's strip)
                        foreach (var f in F) if (Mathf.Abs(f.Value.x - e) < 0.08f && (f.Value.x - e) * way <= 0.02f) { var a = lap.At(e, out var fw, out _); var b = lap.At(e + way * 4f, out _, out _); V[f.Key] = tf.InverseTransformPoint(tf.TransformPoint(V[f.Key]) + fw * (way * Over) + Vector3.up * ((b.y - a.y) * Over / 4f + 0.002f)); any = true; n++; }
                    }
                }
                if (any) { m.vertices = V; m.RecalculateBounds(); EditorUtility.SetDirty(m); }
            }
            if (n > 0) sb.AppendLine($"{id}: {n} ends of lines led over the joint");
        }
        static Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);

        /// <summary>PSX/Lit builds a road's age, tone, wheel tracks and cracks from where on its road a place lies (PSXAsphalt.cginc). The laid pavement said nothing
        /// and was drawn as an old slab. Now: metres along the lap / 4, no joint of its own, the race road's number, its width (two lanes beside the yellow line;
        /// where it has more, so wide that no wheel track falls on a line), and its coordinate across counted from the yellow line.</summary>
        static void Age(string id, Lap lap, Lines o, List<(MeshRenderer r, Mesh m)> laid, float half, StringBuilder sb)
        {
            int n = 0, two = 0;
            foreach (var (r, m) in laid)
            {
                var mats = r.sharedMaterials; Vector3[] V = null; List<Vector4> say = null; Vector2[] U = null; var tf = r.transform;
                for (int g = 0; g < m.subMeshCount && g < mats.Length; g++)
                {
                    if (mats[g] == null || !mats[g].name.Contains("SideAsphalt")) continue; V = V ?? m.vertices; U = U ?? m.uv; if (say == null) { say = new List<Vector4>(); m.GetUVs(2, say); if (say.Count != V.Length) say = new List<Vector4>(new Vector4[V.Length]); }
                    foreach (int k in m.GetTriangles(g).Distinct())
                    {
                        if (say[k].w > 255.5f || !lap.Of(tf.TransformPoint(V[k]), 90f, out float s, out float lat)) continue; float y = o.At(o.Y, s); bool have = !float.IsNaN(y); float l = o.At(o.L, s), rr = o.At(o.R, s); bool pair = have && !float.IsNaN(l) && !float.IsNaN(rr) && y - l < 5f && rr - y < 5f;
                        if (have && Mathf.Abs(U[k].x * AsphaltLook.SideWidthM - lat) < 0.8f) U[k].x = ((Mathf.Abs(lat) < 12f ? lat : U[k].x * AsphaltLook.SideWidthM) - y) / AsphaltLook.SideWidthM;
                        say[k] = new Vector4(Mathf.Round(s) / 4f, 9999f, 0f, 512f + (pair ? Mathf.Round(half * 20f) : 255f)); n++; if (pair) two++;
                    }
                }
                if (say == null) continue; m.uv = U; m.SetUVs(2, say); EditorUtility.SetDirty(m);
            }
            if (n > 0) sb.AppendLine($"{id}: {n} points of the laid pavement say where on the lap they lie, {two} of them on two lanes");
        }
    }
}
