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
        const float Look = StageMends.ShiftReach;                // read to 15 m from the race line
        const float EdgeIn = 0.065f;        // the lap's edge line, its middle that far inside the strip's edge (city_road_track_*: 0 to 0.0195 of the width)

        /// <summary>Where the photo has a curb and no edge line, and the lap's strip paints one: stage, side (-1 left), from, to (m).
        /// Blowing Rock (NC OneMap, read 12-28 and again 12-31): walk and curb on the left as far as the joint at 7,756 m, the line ends at the lot's mouth at 7,504 m;
        /// on the right the line is there until the curb begins, and stays.</summary>
        static readonly (string id, int side, float from, float to)[] NoLine = { ("BlowingRock", -1, 7504f, 7756f) };

        internal sealed class Lane { public Vector3 at; public Vector4 w; public float own; }
        /// <summary>What <see cref="StageMends.By"/> needs of the last run: the field the ground was moved by, and the things that stay behind in the scene.</summary>
        internal static readonly List<Vector3> shiftAt = new List<Vector3>(), shiftRight = new List<Vector3>(), shiftLine = new List<Vector3>(), shiftBy = new List<Vector3>(), thingAt = new List<Vector3>(); internal static readonly List<int> shiftSpan = new List<int>();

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
                // round like the ribbon (Catmull-Rom), not the waypoints' polygon: on the polygon every waypoint in a bend looks like a corner of a line beside it
                float u = (ends ? Mathf.Clamp(s, 0f, len) : s) / sp; int i = Mathf.FloorToInt(u); if (ends) i = Mathf.Clamp(i, 0, n - 2); float k = u - i;
                Vector3 b = p.GetPoint(i), c = p.GetPoint(i + 1), a = ends && i == 0 ? 2f * b - c : p.GetPoint(i - 1), d = ends && i >= n - 2 ? 2f * c - b : p.GetPoint(i + 2);
                Vector3 A1 = c - a, A2 = 2f * a - 5f * b + 4f * c - d, A3 = 3f * b - a - 3f * c + d; var t = A1 + 2f * k * A2 + 3f * k * k * A3; t.y = 0f; fwd = t.normalized; right = Vector3.Cross(Vector3.up, fwd).normalized;
                var o = 0.5f * (2f * b + A1 * k + A2 * k * k + A3 * k * k * k); if (ends && s > len) o += fwd * (s - len); else if (ends && s < 0f) o += fwd * s; return o;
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
                    Vector3 c0 = W(3 * i + 1), c1 = W(3 * i + 4); if (!lap.Of(c0, 4f, out float s0, out float a0) || !lap.Of(c1, 4f, out float s1, out float a1) || Mathf.Abs(a0) > 1f || Mathf.Abs(a1) > 1f) continue;      // (the lap crosses over itself at Little Switzerland)
                    Seg(o, o.Y, s0, a0, s1, a1); { float u0 = s0, u1 = s1; if (!lap.ends && u1 < u0 - lap.len * 0.5f) u1 += lap.len; for (int k = Mathf.CeilToInt(u0 / Step - 1e-3f); k * Step <= u1 + 1e-3f; k++) o.ring[o.I(k)] = true; }
                    foreach (int side in new[] { 0, 2 })
                    {
                        Vector3 e0 = Vector3.Lerp(c0, W(3 * i + side), inL), e1 = Vector3.Lerp(c1, W(3 * i + 3 + side), inL);
                        if (lap.Of(e0, 8f, out float z0, out float b0) && lap.Of(e1, 8f, out float z1, out float b1) && Near(z0 - s0) && Near(z1 - s1)) Seg(o, side == 0 ? o.L : o.R, z0, b0, z1, b1); bool Near(float d) { d = Mathf.Abs(d); return Mathf.Min(d, lap.ends ? d : lap.len - d) < 4f; }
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
                                    float x0 = l[b].x, x1 = l[b].y; if (two) foreach (var p in l) if (p.x > x1 - 0.01f && p.y < x0 + 0.8f || p.y < x0 + 0.01f && p.x > x1 - 0.8f) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.y); }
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
        /// <summary>How much more a line turns within 10 ft than it does before and after. corner: and at least <see cref="Kink"/> and a third of the whole more than
        /// 2.5 to 4 m beside it - the top of a round hairpin is none.</summary>
        static float Over(Lines o, float[] a, int k, bool corner = true)
        {
            float t = Turn(o, a, k); if (float.IsNaN(t)) return 0f; var near = new List<float>(); for (int q = 8; q <= 24; q += 2) foreach (int s in new[] { -1, 1 }) { float v = Turn(o, a, k + s * q); if (!float.IsNaN(v)) near.Add(v); }
            if (near.Count < 6) return 0f; near.Sort(); if (!corner) return t - near[near.Count / 2];
            float big = 0f; foreach (int w in new[] { -1, 1 }) { float z = 0f; for (int q = 5; q <= 8; q++) { float v = Turn(o, a, k + w * q); if (!float.IsNaN(v)) z += v * 0.25f; } big = Mathf.Max(big, z * Mathf.Sign(t)); }
            float c = Mathf.Abs(t) - big; return c < Kink || c < Mathf.Abs(t) / 3f ? 0f : t - near[near.Count / 2];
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
            shiftAt.Clear(); shiftRight.Clear(); shiftLine.Clear(); shiftBy.Clear(); shiftSpan.Clear(); thingAt.Clear();
            var lanes = new List<Lane>(); var lap = new Lap(path); float half = path.roadWidth * 0.5f; var laid = new List<(MeshRenderer, Mesh)>(); var joints = new List<int>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) if (r.name.StartsWith("SideRoad_W") && !r.name.Contains("Land")) { var m = r.GetComponent<MeshFilter>()?.sharedMesh; if (m != null) laid.Add((r, m)); }
            if (path.HasWide) for (int i = 0; i < path.Count; i++) if (path.WideFlags(i) != 0 != (path.WideFlags(i + 1) != 0) && !(path.HasEnds && i == path.Count - 1)) joints.Add(Mathf.RoundToInt((path.WideFlags(i) != 0 ? i : i + 1) * path.spacing / Step));
            Unpaint(id, lap, sb); Round(id, sb);
            var o = Read(path, lap, half, laid, joints); if (Meet(id, lap, o, joints, laid, sb)) o = Read(path, lap, half, laid, joints); int N = o.N; var dY = new float[N]; var dL = new float[N]; var dR = new float[N]; float[] y0 = (float[])o.Y.Clone(), l0 = (float[])o.L.Clone(), r0 = (float[])o.R.Clone();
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
                        for (int b = lap.ends && kb < N - 7 ? Mathf.Min(kb + m0, N - 7) : kb + m0; (b - a) * Step <= Most; b += 2 * st)
                        {
                            if (lap.ends && b > N - 7 || float.IsNaN(o.Y[o.I(b + 3)])) break; if (Arc(o, a, b) < least) continue;
                            Vector2 P(int k) { var c = lap.At(k * Step, out _, out _); return new Vector2(c.x, c.z); } Vector2 Rt(int k) { lap.At(k * Step, out _, out var r); return new Vector2(r.x, r.z); }
                            float WL(int k) { float v = o.L[o.I(k)]; return float.IsNaN(v) ? half - EdgeIn : o.Y[o.I(k)] - v; } float WR(int k) { float v = o.R[o.I(k)]; return float.IsNaN(v) ? half - EdgeIn : v - o.Y[o.I(k)]; }
                            var y = Smooth(P, Rt, k => o.Y[o.I(k)], a, b); var wl = Smooth(_ => Vector2.zero, _ => Vector2.right, WL, a, b); var wr = Smooth(_ => Vector2.zero, _ => Vector2.right, WR, a, b);
                            float dev = 0f; for (int k = a; k <= b; k++) { float yo = o.Y[o.I(k)]; dev = Mathf.Max(dev, Mathf.Max(Mathf.Abs(y[k - a] - yo), Mathf.Max(Mathf.Abs(y[k - a] - wl[k - a] - (yo - WL(k))), Mathf.Abs(y[k - a] + wr[k - a] - (yo + WR(k)))))); }
                            if (dev >= best.score) continue; float left = 0f; var (sy, sl, sr) = (new float[b - a + 1], new float[b - a + 1], new float[b - a + 1]);
                                for (int k = a; k <= b; k++) { int g = o.I(k); (sy[k - a], sl[k - a], sr[k - a]) = (o.Y[g], o.L[g], o.R[g]); o.Y[g] = y[k - a]; if (!float.IsNaN(o.L[g])) o.L[g] = y[k - a] - wl[k - a]; if (!float.IsNaN(o.R[g])) o.R[g] = y[k - a] + wr[k - a]; }
                                for (int k = a - 4; k <= b + 4; k += 2) foreach (var ln in new[] { o.Y, o.L, o.R }) left = Mathf.Max(left, Mathf.Abs(Over(o, ln, k, false)));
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

        /// <summary>The laid edge lines were drawn for a lap line 0.32 m inside its strip; the texture has it 0.065 inside: a sidestep of a foot at each joint. The PAINT of
        /// each such line is led to the lap's own over 200 ft (the asphalt under it lies right).</summary>
        static bool Meet(string id, Lap lap, Lines o, List<int> joints, List<(MeshRenderer r, Mesh m)> laid, StringBuilder sb)
        {
            bool any = false; int far = Mathf.RoundToInt(Joint / Step);
            foreach (int j in joints) foreach (int dir in new[] { 1, -1 })
            {
                if (o.ring[o.I(j + 2 * dir)]) continue;      // (that way lies the lap's own)
                foreach (var (a, name) in new[] { (o.L, "left"), (o.R, "right") })
                {
                    float own = float.NaN, his = float.NaN; for (int q = 0; q < 6 && float.IsNaN(own); q++) if (o.ring[o.I(j - q * dir)]) own = a[o.I(j - q * dir)]; for (int q = 2; q < 8 && float.IsNaN(his); q++) his = a[o.I(j + q * dir)];
                    if (float.IsNaN(own) || float.IsNaN(his)) continue; float gap = own - his; { float s2 = a[o.I(j + 8 * dir)]; if (!float.IsNaN(s2)) gap += (s2 - his) / 3f; } if (Mathf.Abs(gap) < 0.03f || Mathf.Abs(gap) > 0.6f) continue; int n = 0;
                    foreach (var (r, m) in laid)
                    {
                        var mats = r.sharedMaterials; Vector3[] V = null; bool put = false; var U = m.uv;
                        for (int g = 0; g < m.subMeshCount && g < mats.Length; g++)
                        {
                            if (mats[g] == null || !mats[g].name.Contains("SidePaint")) continue; V = V ?? m.vertices;
                            foreach (int k in m.GetTriangles(g).Distinct())
                            {
                                if (U[k].x > 0.25f) continue; var p = r.transform.TransformPoint(V[k]); if (!lap.Of(p, Look, out float s, out float lat)) continue; float d = (s / Step - j) * dir; if (!lap.ends) d = Mathf.Repeat(d + o.N * 0.5f, o.N) - o.N * 0.5f; if (d < -1f || d > far) continue; int at = o.I(j + dir * Mathf.Max(2, Mathf.RoundToInt(d))); if (float.IsNaN(a[at]) || Mathf.Abs(a[at] - lat) > 0.25f) continue;
                                lap.At(s, out _, out var rt); V[k] = r.transform.InverseTransformPoint(p + rt * (gap * (1f - Mathf.SmoothStep(0f, 1f, d / far)))); put = true; n++;
                            }
                        }
                        if (put) { m.vertices = V; m.RecalculateBounds(); EditorUtility.SetDirty(m); any = true; }
                    }
                    if (n > 0) sb.AppendLine($"{id} {j * Step:0} m: the laid {name} line stood {Mathf.Abs(gap) * 100f:0} cm beside the lap's, led to it over 200 ft (paint only)");
                }
            }
            return any;
        }

        static float Arc(Lines o, int a, int b) { float m = 0f; var p = o.X(o.Y, a); for (int k = a + 4; k <= b; k += 4) { var q = o.X(o.Y, k); m += (q - p).magnitude; p = q; } return m; }

        /// <summary>Everything the lines run on and beside moves with them.</summary>
        static void Move(string id, TrackPath path, Lap lap, Lines o, float[] y0, float[] l0, float[] r0, float[] dY, float[] dL, float[] dR, List<(int a, int b)> spans, float half, List<Lane> lanes, StringBuilder sb)
        {
            float By(float s, float lat)
            {
                float y = o.At(y0, s), dy = o.At(dY, s); if (float.IsNaN(y)) return 0f; float l = o.At(l0, s), r = o.At(r0, s), dl = o.At(dL, s), dr = o.At(dR, s); if (float.IsNaN(l)) { l = y - half + EdgeIn; dl = dy; } if (float.IsNaN(r)) { r = y + half - EdgeIn; dr = dy; }
                return StageMends.Beside(lat, l, y, r, dl, dy, dr);
            }
            for (int q = 0; q < spans.Count; q++) for (int k = spans[q].a; k <= spans[q].b; k += 2)
            {
                int g = o.I(k); if (float.IsNaN(y0[g])) continue; var c = lap.At(k * Step, out _, out var rt); shiftAt.Add(c); shiftRight.Add(rt); shiftSpan.Add(q); shiftLine.Add(new Vector3(l0[g], y0[g], r0[g])); shiftBy.Add(new Vector3(dL[g], dY[g], dR[g]));
            }
            var kinds = new SortedDictionary<string, (int n, float cm)>(); void Named(string n, float d) { kinds.TryGetValue(n, out var v); kinds[n] = (v.n + 1, Mathf.Max(v.cm, Mathf.Abs(d) * 100f)); }
            var box = new List<Bounds>(); foreach (var (a, b) in spans) { var c = lap.At(a * Step, out _, out _); var g = new Bounds(c, Vector3.zero); for (int k = a; k <= b; k += 2) g.Encapsulate(lap.At(k * Step, out _, out _)); g.Expand(new Vector3(2f * Look + 6f, 24f, 2f * Look + 6f)); box.Add(g); }
            bool In(float s) { foreach (var (a, b) in spans) { float x = s; if (!lap.ends) { if (x < a * Step - 2f) x += lap.len; else if (x > b * Step + 2f) x -= lap.len; } if (x > a * Step && x < b * Step) return true; } return false; }
            var user = new Dictionary<Mesh, List<Transform>>(); void Use(Mesh m, Transform t) { if (m == null) return; if (!user.TryGetValue(m, out var l)) user[m] = l = new List<Transform>(); if (!l.Contains(t)) l.Add(t); }
            foreach (var f in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Use(f.sharedMesh, f.transform); foreach (var c in Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Use(c.sharedMesh, c.transform);
            int meshes = 0, points = 0; float most = 0f; var done = new HashSet<Transform>();
            foreach (var kv in user)
            {
                var m = kv.Key; var t = kv.Value[0]; var wb = new Bounds(t.TransformPoint(m.bounds.center), Vector3.Scale(m.bounds.size, t.lossyScale) + Vector3.one * 0.1f); bool plain = t.rotation == Quaternion.identity && t.lossyScale == Vector3.one; if (!plain) wb.size = Vector3.one * wb.size.magnitude;
                bool same = kv.Value.TrueForAll(x => x.position == t.position && x.rotation == t.rotation && x.lossyScale == t.lossyScale);
                if (!same || !AssetDatabase.Contains(m) || !AssetDatabase.GetAssetPath(m).EndsWith(".asset") || !plain)
                {   // a thing of its own (a sign, a stone): it stays; named if it stands where the ground moves by more than a hand
                    foreach (var x in kv.Value) if (done.Add(x) && box.Exists(g => g.Contains(x.position)) && lap.Of(x.position, Look, out float s, out float lat) && In(s) && Mathf.Abs(By(s, lat)) > 0.01f)
                        { bool with = x.GetComponent<Collider>() != null && x.GetComponent<Renderer>() == null; if (with) thingAt.Add(x.position); Named(x.name + (with ? "" : " (STAYS)"), By(s, lat)); }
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
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (!(c is MeshCollider) && done.Add(c.transform) && box.Exists(g => g.Contains(c.bounds.center)) && lap.Of(c.bounds.center, Look, out float s, out float lat) && In(s) && Mathf.Abs(By(s, lat)) > 0.01f)
                { bool with = c.GetComponent<Renderer>() == null; if (with) thingAt.Add(c.transform.position); Named(c.name + (with ? "" : " (STAYS)"), By(s, lat)); }
            sb.AppendLine($"{id}: {points} points of {meshes} meshes moved, at most {most * 100f:0} cm; {thingAt.Count} colliders go with them when the stage loads" + (kinds.Count > 0 ? ": " + string.Join(", ", kinds.Select(k => $"{k.Value.n} {k.Key} up to {k.Value.cm:0} cm")) : ""));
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

        /// <summary>Takes an edge line off one side of the lap's strip: that half of its rungs a second time, the texture beginning inside its painted line
        /// (the line lies on the first 0.0195 of the width; what is left is plain asphalt).</summary>
        static void Unpaint(string id, Lap lap, StringBuilder sb)
        {
            const float Clear = 0.03f;
            foreach (var w in NoLine)
            {
                if (w.id != id) continue; int n = 0, was = 0;
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    if (r.name != "Road") continue; var m = r.GetComponent<MeshFilter>()?.sharedMesh; if (m == null || m.vertexCount % 3 != 0 || !AssetDatabase.Contains(m)) continue;
                    var V = m.vertices; var U = m.uv; var tf = r.transform; int edge = w.side < 0 ? 0 : 2, rows = V.Length / 3; var twin = new Dictionary<int, int>(); var order = new List<int>();
                    for (int i = 0; i < rows; i++) if (lap.Of(tf.TransformPoint(V[3 * i + 1]), 4f, out float s, out _) && s > w.from - 0.3f && s < w.to + 0.3f && Mathf.Abs(U[3 * i + edge].x - (edge == 0 ? 0f : 1f)) < 0.01f) { twin[i] = rows + order.Count; order.Add(i); }
                    if (order.Count < 2) continue; var from = new List<int>(V.Length + 3 * order.Count); for (int k = 0; k < V.Length; k++) from.Add(k); foreach (int i in order) for (int q = 0; q < 3; q++) from.Add(3 * i + q);
                    var subs = new List<int[]>(); for (int g = 0; g < m.subMeshCount; g++)
                    {
                        var T = m.GetTriangles(g); for (int t = 0; t + 2 < T.Length; t += 3)
                        {
                            bool half = false, all = true; for (int q = 0; q < 3; q++) { half |= T[t + q] % 3 == edge; all &= T[t + q] % 3 != 2 - edge && twin.ContainsKey(T[t + q] / 3); }
                            if (half && all) { for (int q = 0; q < 3; q++) T[t + q] = twin[T[t + q] / 3] * 3 + T[t + q] % 3; n++; }
                        }
                        subs.Add(T);
                    }
                    if (n == was) continue; was = n;      // (done before)
                    var nv = from.ConvertAll(k => V[k]); var nn = m.normals.Length == V.Length ? from.ConvertAll(k => m.normals[0]) : null; if (nn != null) { var N = m.normals; for (int k = 0; k < nn.Count; k++) nn[k] = N[from[k]]; }
                    var uvs = new List<List<Vector4>>(); for (int ch = 0; ch < 8; ch++) { var l = new List<Vector4>(); m.GetUVs(ch, l); uvs.Add(l.Count == V.Length ? from.ConvertAll(k => l[k]) : null); } var C = m.colors32; var nc = C.Length == V.Length ? from.ConvertAll(k => C[k]) : null; var X = m.tangents; var nx = X.Length == V.Length ? from.ConvertAll(k => X[k]) : null;
                    for (int k = 0; k < order.Count; k++) { int v = V.Length + 3 * k + edge; var u = uvs[0][v]; u.x = edge == 0 ? Clear : 1f - Clear; uvs[0][v] = u; }
                    if (nv.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32; m.SetVertices(nv); if (nn != null) m.SetNormals(nn); if (nx != null) m.SetTangents(nx); if (nc != null) m.SetColors(nc);
                    for (int ch = 0; ch < 8; ch++) if (uvs[ch] != null) { if (ch == 0) m.SetUVs(0, uvs[0].ConvertAll(q => new Vector2(q.x, q.y))); else m.SetUVs(ch, uvs[ch]); }
                    for (int g = 0; g < subs.Count; g++) m.SetTriangles(subs[g], g); m.RecalculateBounds(); EditorUtility.SetDirty(m);
                }
                if (n > 0) sb.AppendLine($"{id}: the {(w.side < 0 ? "left" : "right")} edge line taken off from {w.from:0} to {w.to:0} m (the photo has a curb there and no line), {n} triangles"); AssetDatabase.SaveAssets();
            }
        }

        /// <summary>A line drawn from a few points of a photo or a map is a chain of straight pieces, 4 m and longer: 3 to 6 degrees on one spot of a yellow line. Every such
        /// corner of a painted stripe's outline becomes an arc over up to 5 m each way (half of the straight piece beside it at most); only the paint moves, by a few centimetres.</summary>
        static void Round(string id, StringBuilder sb)
        {
            const float Reach = 5f, Piece = 0.5f; int corners = 0, tris = 0; float worst = 0f, most = 0f; string where = ""; var done = new HashSet<Mesh>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.name.StartsWith("SideRoad_")) continue; var m = r.GetComponent<MeshFilter>()?.sharedMesh; if (m == null || !AssetDatabase.GetAssetPath(m).EndsWith(".asset") || !done.Add(m) || r.transform.rotation != Quaternion.identity || r.transform.lossyScale != Vector3.one) continue;
                var mats = r.sharedMaterials; List<Vector3> V = null, Nn = null; List<Vector4> Tg = null; List<Color32> Co = null; List<Vector4>[] Uv = null; var sub = new Dictionary<int, List<int>>();
                for (int g = 0; g < m.subMeshCount && g < mats.Length; g++)
                {
                    if (mats[g] == null || !mats[g].name.Contains("aint")) continue; var T = m.GetTriangles(g); if (T.Length < 6) continue; if (V == null) { V = new List<Vector3>(m.vertices); }
                    var weld = new Dictionary<(int, int), int>(); var id0 = new Dictionary<int, int>(); var P = new List<Vector2>(); int Id(int k) { if (id0.TryGetValue(k, out int w)) return w; var q = V[k]; var key = (Mathf.RoundToInt(q.x * 100f), Mathf.RoundToInt(q.z * 100f)); if (!weld.TryGetValue(key, out w)) { weld[key] = w = P.Count; P.Add(new Vector2(q.x, q.z)); } return id0[k] = w; }
                    var cnt = new Dictionary<(int, int), int>(); (int, int) Ed(int a, int b) => a < b ? (a, b) : (b, a);
                    for (int t = 0; t < T.Length; t += 3) for (int q = 0; q < 3; q++) { int a = Id(T[t + q]), b = Id(T[t + (q + 1) % 3]); if (a != b) { cnt.TryGetValue(Ed(a, b), out int c); cnt[Ed(a, b)] = c + 1; } }
                    var adj = new Dictionary<int, List<int>>(); void Put(int a, int b) { if (!adj.TryGetValue(a, out var l)) adj[a] = l = new List<int>(); l.Add(b); } foreach (var kv in cnt) if (kv.Value == 1) { Put(kv.Key.Item1, kv.Key.Item2); Put(kv.Key.Item2, kv.Key.Item1); }
                    var used = new HashSet<(int, int)>(); var disp = new Dictionary<int, Vector2>(); var split = new Dictionary<(int, int), List<(float t, Vector2 d)>>();
                    List<int> Go(int a, int b)
                    {
                        var l = new List<int> { a, b }; while (true)
                        {
                            int x = l[l.Count - 1], z = l[l.Count - 2]; var d = (P[x] - P[z]).normalized; int best = -1; float bc = 0.7f; foreach (int n in adj[x]) { if (n == z || used.Contains(Ed(x, n))) continue; float c = Vector2.Dot(d, (P[n] - P[x]).normalized); if (c > bc) { bc = c; best = n; } }
                            if (best < 0) return l; used.Add(Ed(x, best)); l.Add(best);
                        }
                    }
                    foreach (var kv in cnt)
                    {
                        var e = kv.Key; if (kv.Value != 1 || used.Contains(e) || (P[e.Item1] - P[e.Item2]).magnitude < 0.3f) continue; used.Add(e); var back = Go(e.Item2, e.Item1); back.Reverse(); var line = back; line.AddRange(Go(e.Item1, e.Item2).Skip(2)); int nn = line.Count; if (nn < 3) continue;
                        var at = new float[nn]; for (int i = 1; i < nn; i++) at[i] = at[i - 1] + (P[line[i]] - P[line[i - 1]]).magnitude; if (at[nn - 1] < 6f) continue;
                        // the points that count (1 cm), and the corner at each of them
                        var keep = new bool[nn]; keep[0] = keep[nn - 1] = true; void Dp(int a, int b) { if (b - a < 2) return; Vector2 A = P[line[a]], d = P[line[b]] - A; float l = d.magnitude; int far = -1; float fd = 0.01f; for (int i = a + 1; i < b; i++) { var q = P[line[i]] - A; float h = l > 1e-4f ? Mathf.Abs(q.x * d.y - q.y * d.x) / l : q.magnitude; if (h > fd) { fd = h; far = i; } } if (far > 0) { keep[far] = true; Dp(a, far); Dp(far, b); } } Dp(0, nn - 1);
                        var ks = Enumerable.Range(0, nn).Where(i => keep[i]).ToList(); var cor = new List<(float at, float half, Vector2 d)>(); float big = 0f; int bigAt = 0;
                        for (int i = 1; i + 1 < ks.Count; i++)
                        {
                            Vector2 a = P[line[ks[i - 1]]], b = P[line[ks[i]]], c = P[line[ks[i + 1]]]; Vector2 d0 = (b - a).normalized, d1 = (c - b).normalized; float deg = Vector2.Angle(d0, d1); if (deg < 0.8f || deg > 30f) continue;
                            float l0 = (b - a).magnitude * (i == 1 ? 1f : 0.5f), l1 = (c - b).magnitude * (i + 2 == ks.Count ? 1f : 0.5f), h = Mathf.Min(Reach, Mathf.Min(l0, l1)); if (h < 0.75f) continue; cor.Add((at[ks[i]], h, (d1 - d0).normalized * (deg * Mathf.Deg2Rad))); if (deg > big) { big = deg; bigAt = ks[i]; }
                        }
                        if (big < Kink) continue; corners += cor.Count(c => c.d.magnitude * Mathf.Rad2Deg >= Kink); if (big > worst) { worst = big; var q = P[line[bigAt]]; where = $"{r.name}, x {q.x:0} z {q.y:0}"; }
                        Vector2 D(float s) { var d = Vector2.zero; foreach (var c in cor) { float x = Mathf.Abs(s - c.at); if (x < c.half) d += c.d * ((c.half - x) * (c.half - x) / (4f * c.half)); } most = Mathf.Max(most, d.magnitude); return d; }
                        for (int i = 0; i < nn; i++) { var d = D(at[i]); if (d != Vector2.zero) disp[line[i]] = d; }
                        for (int i = 0; i + 1 < nn; i++)
                        {
                            float l = at[i + 1] - at[i]; if (l < 0.6f || !cor.Exists(c => c.at + c.half > at[i] && c.at - c.half < at[i + 1])) continue; int k = Mathf.CeilToInt(l / Piece); var ed = Ed(line[i], line[i + 1]); var pts = new List<(float, Vector2)>(); for (int q = 1; q < k; q++) { float t = q / (float)k; pts.Add((ed.Item1 == line[i] ? t : 1f - t, D(at[i] + l * t))); } if (ed.Item1 != line[i]) pts.Reverse(); split[ed] = pts;
                        }
                    }
                    if (disp.Count == 0 && split.Count == 0) continue;
                    if (Uv == null) { Nn = new List<Vector3>(m.normals); if (Nn.Count != V.Count) Nn = null; Tg = new List<Vector4>(m.tangents); if (Tg.Count != V.Count) Tg = null; Co = new List<Color32>(m.colors32); if (Co.Count != V.Count) Co = null; Uv = new List<Vector4>[8]; for (int c = 0; c < 8; c++) { var l = new List<Vector4>(); m.GetUVs(c, l); Uv[c] = l.Count == V.Count ? l : null; } }
                    int New(int a, int b, float t, Vector2 d) { var q = Vector3.Lerp(V[a], V[b], t); V.Add(new Vector3(q.x + d.x, q.y, q.z + d.y)); Nn?.Add(Vector3.Lerp(Nn[a], Nn[b], t).normalized); Tg?.Add(Vector4.Lerp(Tg[a], Tg[b], t)); Co?.Add(Color32.Lerp(Co[a], Co[b], t)); foreach (var l in Uv) l?.Add(Vector4.Lerp(l[a], l[b], t)); return V.Count - 1; }
                    var outT = new List<int>(); void Emit(int a, int b, int c, List<int> ab, List<int> bc, List<int> ca)
                    {
                        if (ab == null && bc == null && ca == null) { outT.Add(a); outT.Add(b); outT.Add(c); return; } if (ab == null) { Emit(b, c, a, bc, ca, ab); return; }
                        int p = a; for (int i = 0; i <= ab.Count; i++) { int q = i < ab.Count ? ab[i] : b; Emit(p, q, c, null, i == ab.Count ? bc : null, i == 0 ? ca : null); p = q; tris++; }
                    }
                    List<int> Cut(int a, int b) { int x = Id(a), y = Id(b); if (x == y || !split.TryGetValue(Ed(x, y), out var l) || l.Count == 0) return null; var o = new List<int>(); bool same = Ed(x, y).Item1 == x; for (int i = 0; i < l.Count; i++) { var z = same ? l[i] : l[l.Count - 1 - i]; o.Add(New(a, b, same ? z.t : 1f - z.t, z.d)); } return o; }
                    for (int t = 0; t < T.Length; t += 3) Emit(T[t], T[t + 1], T[t + 2], Cut(T[t], T[t + 1]), Cut(T[t + 1], T[t + 2]), Cut(T[t + 2], T[t]));
                    foreach (var kv in id0) if (disp.TryGetValue(kv.Value, out var d)) V[kv.Key] += new Vector3(d.x, 0f, d.y); sub[g] = outT;
                }
                if (sub.Count == 0) continue; var all = Enumerable.Range(0, m.subMeshCount).Select(g => sub.TryGetValue(g, out var l) ? l.ToArray() : m.GetTriangles(g)).ToList();
                if (V.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32; m.SetVertices(V); if (Nn != null) m.SetNormals(Nn); if (Tg != null) m.SetTangents(Tg); if (Co != null) m.SetColors(Co); for (int c = 0; c < 8; c++) if (Uv[c] != null) { if (c == 0) m.SetUVs(0, Uv[0].ConvertAll(q => new Vector2(q.x, q.y))); else m.SetUVs(c, Uv[c]); }
                for (int g = 0; g < all.Count; g++) m.SetTriangles(all[g], g); m.RecalculateBounds(); EditorUtility.SetDirty(m);
            }
            if (corners > 0) sb.AppendLine($"{id}: {corners} corners in painted lines made round (the worst {worst:0.0} degrees, {where}), at most {most * 100f:0} cm to the side, {tris} triangles more");
        }

        /// <summary>PSX/Lit builds a road's age, tone, wheel tracks and cracks from where on its road a place lies (PSXAsphalt.cginc). The laid pavement said nothing
        /// and was drawn as an old slab. Now: metres along the lap / 4, no joint of its own, the race road's number, 1024 (the race road itself: its full traffic) and
        /// its width; the coordinate across counts from the yellow line, the one along like the lap's own.</summary>
        static void Age(string id, Lap lap, Lines o, List<(MeshRenderer r, Mesh m)> laid, float half, StringBuilder sb)
        {
            int n = 0;
            foreach (var (r, m) in laid)
            {
                var mats = r.sharedMaterials; Vector3[] V = null; List<Vector4> say = null; Vector2[] U = null; var tf = r.transform;
                for (int g = 0; g < m.subMeshCount && g < mats.Length; g++)
                {
                    if (mats[g] == null || !mats[g].name.Contains("SideAsphalt")) continue; V = V ?? m.vertices; U = U ?? m.uv; if (say == null) { say = new List<Vector4>(); m.GetUVs(2, say); if (say.Count != V.Length) say = new List<Vector4>(new Vector4[V.Length]); }
                    foreach (int k in m.GetTriangles(g).Distinct())
                    {
                        if (say[k].w > 255.5f || !lap.Of(tf.TransformPoint(V[k]), 90f, out float s, out float lat)) continue; float y = o.At(o.Y, s); bool have = !float.IsNaN(y); { float v = s / 12.192f; U[k].y += Mathf.Round(v - U[k].y); }
                        if (have && Mathf.Abs(U[k].x * AsphaltLook.SideWidthM - lat) < 0.8f) U[k].x = ((Mathf.Abs(lat) < 12f ? lat : U[k].x * AsphaltLook.SideWidthM) - y) / AsphaltLook.SideWidthM;
                        say[k] = new Vector4(Mathf.Round(s) / 4f, 9999f, 0f, 1024f + Mathf.Round(half * 20f)); n++;
                    }
                }
                if (say == null) continue; m.uv = U; m.SetUVs(2, say); EditorUtility.SetDirty(m);
            }
            if (n > 0) sb.AppendLine($"{id}: {n} points of the laid pavement say where on the lap they lie");
        }
    }
}
