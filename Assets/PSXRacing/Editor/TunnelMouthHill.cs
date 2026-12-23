using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>(mouths-1223) The ground a stage really draws: triangles of its finished meshes, asked for the height at a point.
    /// Nothing here touches an engine object, so the shapes can be run and measured outside the editor.</summary>
    public sealed class DrawnGround
    {
        const float Cell = 1f;      // a rock cut has hundreds of small triangles in a 4 m square, and every question walks its cell's list
        readonly List<Vector3> t = new List<Vector3>();
        readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>();
        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
        public int Triangles => t.Count / 3;

        public void Add(Vector3 a, Vector3 b, Vector3 c)
        {
            if (Mathf.Abs((b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z)) < 1e-6f) return;   // upright: no height of its own
            int k = t.Count; t.Add(a); t.Add(b); t.Add(c);
            int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / Cell), x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / Cell);
            int z0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / Cell), z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / Cell);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    if (!grid.TryGetValue(Key(x, z), out var l)) grid[Key(x, z)] = l = new List<int>();
                    l.Add(k);
                }
        }

        /// <summary>The highest drawn ground at (x, z) between <paramref name="from"/> and <paramref name="to"/>; NaN where there is none.</summary>
        public float Top(float x, float z, float from = float.NegativeInfinity, float to = float.PositiveInfinity)
        {
            float best = float.NaN;
            if (!grid.TryGetValue(Key(Mathf.FloorToInt(x / Cell), Mathf.FloorToInt(z / Cell)), out var l)) return best;
            foreach (int k in l)
            {
                Vector3 a = t[k], b = t[k + 1], c = t[k + 2];
                float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                float l1 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / den; if (l1 < -1e-4f || l1 > 1.0001f) continue;
                float l2 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / den, l3 = 1f - l1 - l2;
                if (l2 < -1e-4f || l3 < -1e-4f) continue;
                float y = l1 * a.y + l2 * b.y + l3 * c.y;
                if (y >= from && y <= to && !(y <= best)) best = y;
            }
            return best;
        }
    }

    /// <summary>
    /// (mouths-1223) How a stone sits: turned and sized already, let down on the drawn ground until its lowest side is a quarter
    /// of its height in the ground and no side of it has air under it.
    /// </summary>
    public static class BoulderSeat
    {
        public const float Sunk = 0.25f, Least = 0.24f, Air = 0.05f, NoGround = 9f;
        const int Sides = 16;

        /// <summary>The rim of a stone: for 16 directions how far it reaches, how low it is there and how high.</summary>
        public static void Rim(IList<Vector3> s, float[] reach, float[] foot, float[] head, out float lo, out float hi)
        {
            lo = float.MaxValue; hi = float.MinValue;
            for (int i = 0; i < Sides; i++) { reach[i] = 0f; foot[i] = float.MaxValue; head[i] = float.MinValue; }
            int Side(Vector3 p) { float a = Mathf.Atan2(p.z, p.x) / (2f * Mathf.PI) * Sides; int i = Mathf.RoundToInt(a); return ((i % Sides) + Sides) % Sides; }
            foreach (var p in s)
            {
                lo = Mathf.Min(lo, p.y); hi = Mathf.Max(hi, p.y);
                int i = Side(p); reach[i] = Mathf.Max(reach[i], Mathf.Sqrt(p.x * p.x + p.z * p.z));
            }
            foreach (var p in s)
            {
                int i = Side(p); float r = Mathf.Sqrt(p.x * p.x + p.z * p.z);
                if (r >= 0.75f * reach[i]) foot[i] = Mathf.Min(foot[i], p.y);
                if (r >= 0.3f * reach[i]) head[i] = Mathf.Max(head[i], p.y);
            }
        }

        /// <summary>Seat stone <paramref name="s"/> (about its own origin) at (x, z). False: no ground under a side, or it would
        /// not show. <paramref name="y"/> = the origin's height.</summary>
        public static bool Fit(IList<Vector3> s, float x, float z, Func<float, float, float> ground, out float y)
        {
            var reach = new float[Sides]; var foot = new float[Sides]; var head = new float[Sides];
            Rim(s, reach, foot, head, out float lo, out float hi);
            if (!Sits(reach, foot, lo, hi, x, z, ground, out y)) return false;
            float h = hi - lo, shows = 0f;
            for (int i = 0; i < Sides; i++)
            {
                if (reach[i] <= 0f) continue;
                float a = i * 2f * Mathf.PI / Sides;
                shows = Mathf.Max(shows, y + head[i] - ground(x + Mathf.Cos(a) * reach[i] * 0.6f, z + Mathf.Sin(a) * reach[i] * 0.6f));
            }
            return shows >= 0.35f * h;
        }

        /// <summary>The height at which every side is in the ground and the lowest a quarter of the stone's height. False: a side has no ground.</summary>
        static bool Sits(float[] reach, float[] foot, float lo, float hi, float x, float z, Func<float, float, float> ground, out float y)
        {
            float h = hi - lo; y = float.MaxValue;
            for (int i = 0; i < Sides; i++)
            {
                if (reach[i] <= 0f) continue;
                float a = i * 2f * Mathf.PI / Sides, cx = Mathf.Cos(a), cz = Mathf.Sin(a);
                foreach (float q in Q)
                {
                    float g = ground(x + cx * reach[i] * q, z + cz * reach[i] * q);
                    if (float.IsNaN(g)) return false;
                    y = Mathf.Min(y, Mathf.Min(g - Sunk * h - lo, g - 0.02f - foot[i]));
                }
            }
            return y < 1e8f;
        }
        static readonly float[] Q = { 0.8f, 0.9f, 1f };

        /// <summary>How a stone stands. <c>lean</c> as MeshForest's instTilt: degrees about x and z, after the turn.</summary>
        public struct Stand { public Vector3 pos; public float yaw, scale; public Vector2 lean; }

        /// <summary>What the driver sees of a stone, level and from its low side: the height that stands out of the ground, and the
        /// square root of the outline's area.</summary>
        public struct Look { public float high, size; }

        /// <summary>The stone's points as it stands, about its own origin: R(lean.x about x) R(lean.y about z) R(yaw), as Quaternion.Euler
        /// (written out, so that the check outside the editor runs the same code).</summary>
        public static Vector3[] Points(IList<Vector3> unit, in Stand st, Vector3[] o = null)
        {
            float a = st.lean.x * Mathf.Deg2Rad, b = st.lean.y * Mathf.Deg2Rad, c = st.yaw * Mathf.Deg2Rad;
            float ca = Mathf.Cos(a), sa = Mathf.Sin(a), cb = Mathf.Cos(b), sb = Mathf.Sin(b), cc = Mathf.Cos(c), sc = Mathf.Sin(c);
            o ??= new Vector3[unit.Count];
            for (int i = 0; i < o.Length; i++)
            {
                var p = unit[i] * st.scale; float x = p.x * cc + p.z * sc, z = -p.x * sc + p.z * cc;
                float x1 = x * cb - p.y * sb, y1 = x * sb + p.y * cb;
                o[i] = new Vector3(x1, y1 * ca - z * sa, y1 * sa + z * ca);
            }
            return o;
        }

        const int Across = 24;
        /// <summary>(dx, dz) = down the slope, a unit vector.</summary>
        public static Look See(IList<Vector3> s, Vector3 at, float dx, float dz, Func<float, float, float> ground)
        {
            float from = float.MaxValue, to = float.MinValue, low = float.MaxValue, top = float.MinValue;
            foreach (var p in s) { float t = p.z * dx - p.x * dz; from = Mathf.Min(from, t); to = Mathf.Max(to, t); }
            var lo = new float[Across]; var up = new float[Across]; for (int i = 0; i < Across; i++) { lo[i] = float.MaxValue; up[i] = float.MinValue; }
            foreach (var p in s)
            {
                float y = at.y + p.y; if (!(y > ground(at.x + p.x, at.z + p.z))) continue;
                int i = Mathf.Clamp((int)((p.z * dx - p.x * dz - from) / (to - from + 1e-5f) * Across), 0, Across - 1);
                lo[i] = Mathf.Min(lo[i], y); up[i] = Mathf.Max(up[i], y); low = Mathf.Min(low, y); top = Mathf.Max(top, y);
            }
            float area = 0f; for (int i = 0; i < Across; i++) if (up[i] > lo[i]) area += (up[i] - lo[i]) * (to - from) / Across;
            return new Look { high = Mathf.Max(0f, top - low), size = Mathf.Sqrt(area) };
        }

        /// <summary>A stone that sits in the ground is not touched. One that does not is let down, and has to show what it showed: turned;
        /// if that is not enough leaned with the slope (a rock on a bank lies along it; at its own size it then shows as much as before);
        /// if that is not enough up to half as big again, the same on all axes; last a step to the side, at most 2.8 m. Never nearer the
        /// road than it stood. 0 = as it was or only let down, 1 turned or leaned, 2 bigger, 3 moved; -1 = no ground anywhere (leave it
        /// out). <paramref name="unit"/> = the stone at scale 1, not turned. <paramref name="free"/>: may a stone of this radius stand at
        /// (x, z); <paramref name="road"/>: how far (x, z) is from the road; <paramref name="coarsest"/>: no stone grows past this scale
        /// (the largest one already there: its texture's grain is then never coarser than a neighbour's).</summary>
        public static int Seat(IList<Vector3> unit, ref Stand st, Func<float, float, float> ground, Func<float, float, float, bool> free,
                               Func<float, float, float> road, float coarsest, out Look was, out Look now)
        {
            float r0 = 0f; foreach (var p in unit) r0 = Mathf.Max(r0, p.x * p.x + p.z * p.z);
            r0 = Mathf.Sqrt(r0) * st.scale; var pos = st.pos;
            float gx = (ground(pos.x + 0.7f, pos.z) - ground(pos.x - 0.7f, pos.z)) / 1.4f, gz = (ground(pos.x, pos.z + 0.7f) - ground(pos.x, pos.z - 0.7f)) / 1.4f, m = Mathf.Sqrt(gx * gx + gz * gz);
            if (float.IsNaN(m) || m < 1e-3f) { gx = m = 1e-3f; gz = 0f; }
            float dx = -gx / m, dz = -gz / m, down = Mathf.Atan2(dz, dx);
            var s = Points(unit, st); was = now = See(s, pos, dx, dz, ground);
            // the talus is set INTO the rock face on purpose: what sits stays
            Measure(s, pos, ground, out float air0, out float sunk0);
            if (air0 <= Air && sunk0 >= Least) return 0;

            // away from the road, and how far the stone kept from it
            float d0 = road(pos.x, pos.z), ox = 0f, oz = 0f; bool by = d0 < 1e6f;
            if (by) { ox = road(pos.x + 0.5f, pos.z) - road(pos.x - 0.5f, pos.z); oz = road(pos.x, pos.z + 0.5f) - road(pos.x, pos.z - 0.5f); float l = Mathf.Sqrt(ox * ox + oz * oz); if (l > 0.1f && l < 1e3f) { ox /= l; oz /= l; } else by = false; }
            float Toward(Vector3[] q) { float t = float.MinValue; foreach (var p in q) t = Mathf.Max(t, -p.x * ox - p.z * oz); return t; }
            float kept = by ? d0 - Toward(s) : 0f, wasHigh = Mathf.Max(was.high, 0.05f), wasSize = Mathf.Max(was.size, 0.05f);

            var reach = new float[Sides]; var foot = new float[Sides]; var head = new float[Sides]; var first = st; var best = st; float score = -1f; int how = -1;
            for (int step = 0; step < 5; step++)
            {
                for (int way = 0; way < (step == 0 ? 1 : 8); way++)
                {
                    float a = down + ((way + 1) / 2) * ((way & 1) == 0 ? 1f : -1f) * Mathf.PI / 4f, x = pos.x + Mathf.Cos(a) * 0.7f * step, z = pos.z + Mathf.Sin(a) * 0.7f * step, d = by ? road(x, z) : 0f;
                    foreach (var (lean, size) in Ways)
                    {
                        if (size > 1f && first.scale * size > coarsest + 1e-3f) break;
                        if ((step > 0 || size > 1f) && !free(x, z, r0 * size)) break;
                        float tan = Mathf.Tan(Mathf.Atan(Mathf.Min(m, 1.2f)) * lean);
                        var t = new Stand { scale = first.scale * size, lean = lean > 0f ? new Vector2(Mathf.Atan(dz * tan) * Mathf.Rad2Deg, -Mathf.Atan(dx * tan) * Mathf.Rad2Deg) : first.lean };
                        for (int turn = 0; turn < 12; turn++)
                        {
                            t.yaw = first.yaw + ((turn + 1) / 2) * ((turn & 1) == 0 ? 30f : -30f); Points(unit, t, s); float px = x, pz = z;
                            if (by)
                            {
                                float lack = kept - (d - Toward(s));
                                if (lack > 0.6f) continue;
                                if (lack > 0f) { px += ox * lack; pz += oz * lack; if (kept - (road(px, pz) - Toward(s)) > 0.02f) continue; }
                            }
                            Rim(s, reach, foot, head, out float lo, out float hi);
                            if (!Sits(reach, foot, lo, hi, px, pz, ground, out float y)) continue;
                            t.pos = new Vector3(px, y, pz); var look = See(s, t.pos, dx, dz, ground); float w = Mathf.Min(look.high / wasHigh, look.size / wasSize);
                            if (w <= score) continue;
                            score = w; best = t; now = look; how = step > 0 ? 3 : size > 1f ? 2 : turn > 0 || lean > 0f ? 1 : 0;
                            if (w >= Enough) { st = best; return how; }
                        }
                    }
                }
                if (score >= Least70) break;
            }
            if (how < 0) return -1;
            st = best; return how;
        }
        /// <summary>A stone shows enough at 0.9 of what it showed; a step to the side is only tried under 0.7.</summary>
        const float Enough = 0.9f, Least70 = 0.7f;
        /// <summary>Lean (part of the slope's angle) and size, in the order they are tried.</summary>
        static readonly (float lean, float size)[] Ways = { (0f, 1f), (0.5f, 1f), (0.8f, 1f), (0.8f, 1.1f), (0.8f, 1.2f), (0.8f, 1.35f), (0.8f, 1.5f) };

        /// <summary>The check, on the stone as it stands: the widest air under a side (m) and the share of its height its lowest side is
        /// in the ground. <see cref="NoGround"/> = one side has no drawn ground under it at all.</summary>
        public static void Measure(IList<Vector3> s, Vector3 at, Func<float, float, float> ground, out float air, out float sunk)
        {
            var reach = new float[Sides]; var foot = new float[Sides]; var head = new float[Sides];
            Rim(s, reach, foot, head, out float lo, out float hi);
            air = -NoGround; float g0 = float.MaxValue; bool none = false;
            for (int i = 0; i < Sides; i++)
            {
                if (reach[i] <= 0f) continue;
                float a = i * 2f * Mathf.PI / Sides, g = ground(at.x + Mathf.Cos(a) * reach[i] * 0.9f, at.z + Mathf.Sin(a) * reach[i] * 0.9f);
                if (float.IsNaN(g)) { none = true; continue; }
                air = Mathf.Max(air, at.y + foot[i] - g); g0 = Mathf.Min(g0, g);
            }
            if (none) air = NoGround;
            sunk = (g0 - (at.y + lo)) / Mathf.Max(hi - lo, 1e-3f);
        }
    }

    /// <summary>
    /// (mouths-1223, BUILD TIME, PSX_TUNNEL4; 0 = the hill of round 2b, BuildHill3) THE HILLSIDE OVER A TUNNEL AND ROUND ITS MOUTHS.
    /// What was wrong with the old one, seen from the driver's seat at Little Switzerland: a 3.5 m upright step ran 35 m up the hill on
    /// both sides of the portal (the wall's top was carried back at its full width, the ground beside it was not); rock or leaves was
    /// chosen square by square, so the ledges had stair-step edges; right of one mouth the hill stood 0.4 m proud of the verge; and
    /// the drawn ground's own edges hung free over it.
    /// This one is a single surface: tied to the drawn ground all round the opening the tube cuts in it, to the verge in front, to the
    /// top of the masonry, never under the crown's cover, and drawn tight between them with the land's own shape behind. In front the two
    /// sides come down in a V onto the wall's ends (the photographs). Rock where the slope is steep over more than one step, its border a
    /// wandering line through the triangles, no patch under 7 m2, standing a little out of the leaves.
    /// </summary>
    public sealed class TunnelMouthHill
    {
        // ---- in ----
        public Func<float, (Vector3 c, Vector3 r)> frame;    // the road's centre (its height) and its right, at a distance along; beyond both ends too
        public DrawnGround drawn;
        public Func<float, float, float> land;               // the land's own height (over the opening)
        public float total, roadHalf, halfW, wallX, stepX, top, stepTop, crown, tile = 13f;
        public bool[,] rail = new bool[2, 2];                // [mouth, side -/+]: a guard rail runs up to the portal there

        // ---- out ----
        public readonly List<Vector3> verts = new List<Vector3>(), norms = new List<Vector3>();
        public readonly List<Vector2> uvs = new List<Vector2>();
        public readonly List<int> leaves = new List<int>(), rock = new List<int>();
        public int R, C;
        public Vector3[] p;                                  // every point of the grid (Off ones too)
        public float[] vis;                                  // what is seen there: this hill or the ground over it
        public bool[] on, open, stone;                       // part of the surface; not under other ground; rock
        public float worstLip, steepest; public int rockParts, steps;

        const float Out = 32f, KerbOut = 0.9f, V = 1.1f;     // V: the sides' slope in front, about 48 degrees
        float[] ds, us, xs; bool[] atA;

        static float Hash(int x, int y, int z) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177); h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xffffff) / 16777215f; } }
        public static float Noise(float a, float b, float c)
        {
            int x = Mathf.FloorToInt(a), y = Mathf.FloorToInt(b), z = Mathf.FloorToInt(c); float u = a - x, v = b - y, w = c - z;
            u = u * u * (3f - 2f * u); v = v * v * (3f - 2f * v); w = w * w * (3f - 2f * w);
            float X(int j, int k) => Mathf.Lerp(Hash(x, y + j, z + k), Hash(x + 1, y + j, z + k), u);
            return Mathf.Lerp(Mathf.Lerp(X(0, 0), X(1, 0), v), Mathf.Lerp(X(0, 1), X(1, 1), v), w);
        }

        static float Step(float u) => u > 14f ? 3f : u > 6f ? 1.4f : u > -9f ? 0.7f : u > -20f ? 1.4f : 3f;

        void Grid()
        {
            var ul = new List<float>(); float half = total * 0.5f;
            for (float u = Out; u > -half + 1.6f; u -= Step(u - 1e-3f)) ul.Add(u);
            float[] own = { -0.1f, -0.6f, -1.1f };
            ul.RemoveAll(u => u < 0.25f && u > -1.45f); ul.AddRange(own);
            var l = new List<float>();
            foreach (float u in ul) { l.Add(-u); l.Add(total + u); }
            l.Sort(); ds = l.ToArray(); R = ds.Length; us = new float[R]; atA = new bool[R];
            for (int i = 0; i < R; i++) { atA[i] = ds[i] < half; us[i] = atA[i] ? -ds[i] : ds[i] - total; }
            var xl = new List<float>();
            for (float x = 0f; x < 35.5f; x += x < 13.9f ? 0.7f : x < 22f ? 1.4f : 3.2f) xl.Add(x);
            float[] mark = { roadHalf + 0.3f, roadHalf + KerbOut, wallX - 0.1f, wallX + 0.04f };
            xl.RemoveAll(x => Array.Exists(mark, m => Mathf.Abs(m - x) < 0.3f)); xl.AddRange(mark);
            var xa = new List<float>(); foreach (float x in xl) { xa.Add(x); if (x > 0.01f) xa.Add(-x); }
            xa.Sort(); xs = xa.ToArray(); C = xs.Length;
        }

        const byte Off = 0, Fixed = 1, Free = 2;
        const float Under = 0.04f, Beyond = 9.4f;            // how deep this hill lies under other ground; the rock cuts end nearer the road than that

        /// <summary>The drawn ground breaks off between two points (a sheet's edge over another one): the height of the step.</summary>
        float Break(Vector3 a, Vector3 b)
        {
            float At(float t) => drawn.Top(Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.z, b.z, t));
            int n = Mathf.Max(2, Mathf.CeilToInt(new Vector2(b.x - a.x, b.z - a.z).magnitude / 0.1f)); float last = At(0f), best = 0f;
            for (int i = 1; i <= n; i++)
            {
                float y = At(i / (float)n); if (float.IsNaN(y) || float.IsNaN(last)) return 0f;
                if (Mathf.Abs(y - last) > 0.1f)
                {
                    // a true step stays when looked at from closer up, a steep slope does not
                    float t0 = (i - 1) / (float)n, t1 = i / (float)n, y0 = last, y1 = y;
                    for (int q = 0; q < 6; q++) { float t = 0.5f * (t0 + t1), m = At(t); if (float.IsNaN(m)) break; if (Mathf.Abs(m - y0) > Mathf.Abs(y1 - m)) { t1 = t; y1 = m; } else { t0 = t; y0 = m; } }
                    if (Mathf.Abs(y1 - y0) > 0.08f && Mathf.Abs(y1 - y0) > Mathf.Abs(best)) best = y1 - y0;
                }
                last = y;
            }
            return best;
        }

        public void Build()
        {
            Grid();
            int N = R * C;
            p = new Vector3[N]; vis = new float[N]; on = new bool[N]; open = new bool[N]; stone = new bool[N];
            var kind = new byte[N]; var y = new float[N]; var lo = new float[N]; var hi = new float[N]; var pull = new float[N]; var aim = new float[N];
            var g = new float[N]; var rr = new Vector3[R];
            float yA = frame(0f).c.y, yB = frame(total).c.y;
            for (int ri = 0; ri < R; ri++)
            {
                var (c, r) = frame(ds[ri]); rr[ri] = r;
                float u = us[ri], y0 = atA[ri] ? yA : yB;
                for (int ci = 0; ci < C; ci++)
                {
                    int k = ri * C + ci; float x = xs[ci], ax = Mathf.Abs(x);
                    Vector3 q = c + r * x; p[k] = q; lo[k] = float.NegativeInfinity; hi[k] = float.PositiveInfinity; g[k] = float.NaN;
                    bool inner = ax < wallX - 0.05f, front = u > -0.2f, slab = u < -0.2f && u > -1.0f;
                    if (front && ax < roadHalf + 0.25f) { y[k] = c.y; vis[k] = float.NaN; continue; }
                    if (inner && slab) { y[k] = c.y; vis[k] = y0 + (ax <= stepX ? top : stepTop); stone[k] = true; continue; }   // the masonry stands there
                    on[k] = true; kind[k] = Free;
                    bool hasRail = rail[atA[ri] ? 0 : 1, x < 0f ? 0 : 1];
                    float foot = hasRail ? roadHalf + 1.65f : roadHalf + KerbOut + 0.05f;       // where the side starts to climb
                    // what is drawn here already (inside the hill only what lies over the crown: the verge strips run on through the bore)
                    g[k] = drawn.Top(q.x, q.z, u < -0.2f && ax < halfW + 2f ? c.y + crown - 0.5f : float.NegativeInfinity);
                    bool under = !float.IsNaN(g[k]);
                    // the V: from the verge up onto the wall's end, running out in front of the wall
                    float side = float.NegativeInfinity;
                    if (u < 6f && u > -3f && (front || !inner))
                        side = y0 + (hasRail ? 0f : 0.2f) + Mathf.Min(V * (ax - foot), stepTop - 0.6f) - Mathf.Max(0f, ax - wallX - 1.5f) * 0.7f - Mathf.Max(0f, u) * (hasRail ? 2f : 0.75f + 0.5f * (Noise(q.x / 1.9f, 9.1f, q.z / 1.9f) - 0.5f)) + Mathf.Max(0f, -u) * 0.3f;
                    if (front)
                    {
                        hi[k] = c.y + Mathf.Max(-0.05f, V * (ax - foot)) + (hasRail && u > 0.4f ? 0f : 2.5f * Mathf.Max(0f, ax - wallX + 0.4f));
                        if (hasRail)
                        {
                            // low behind the rail from 1.4 m out of the wall on (its solid is taller than the rail: nothing drawn may stand a
                            // little way behind it at that height)
                            float low = Mathf.Min(hi[k], c.y + 0.4f + 6f * Mathf.Max(0f, ax - (roadHalf + 5.2f)));
                            hi[k] = Mathf.Lerp(hi[k], low, Mathf.Clamp01((u - 0.4f) / 1f));
                        }
                        lo[k] = c.y - 0.1f - Mathf.Max(0f, ax - (roadHalf + 2.5f));
                        if (u > 14f) lo[k] = float.NegativeInfinity;
                        lo[k] = Mathf.Min(Mathf.Max(lo[k], side), hi[k]);
                        if (ax < roadHalf + KerbOut + 0.02f) { kind[k] = Fixed; y[k] = c.y - 0.07f; open[k] = !under; continue; }
                    }
                    else
                    {
                        lo[k] = side;
                        float cover = c.y + crown - Mathf.Max(0f, ax - (halfW + 1.5f)) * 1.6f;
                        if (ax < wallX + 1f) lo[k] = Mathf.Max(lo[k], cover);
                        if (inner && u > -1.2f) { kind[k] = Fixed; y[k] = y0 + (ax <= stepX ? top : stepTop) - 0.06f; open[k] = true; continue; }
                    }
                    if (under)
                    {
                        kind[k] = Fixed;
                        // just under the ground that is there; over it only where the side or the crown's cover needs it
                        float need = front ? side : lo[k];
                        if (need > g[k] + 0.12f) { y[k] = need; open[k] = true; } else y[k] = g[k] - Under;
                        continue;
                    }
                    open[k] = true;
                    aim[k] = land(q.x, q.z); pull[k] = front ? 0f : 0.05f * Mathf.SmoothStep(0f, 1f, (-u - 1f) / 6f);
                    y[k] = Mathf.Clamp(front ? c.y : Mathf.Max(aim[k], c.y + crown), lo[k], hi[k]);
                }
            }

            // ---- where one sheet of the ground ends over another: a slope of leaves up to its edge ----
            var lift = new float[N];
            for (int ri = 0; ri < R; ri++)
                for (int ci = 0; ci < C; ci++)
                {
                    int k = ri * C + ci; if (kind[k] != Fixed || open[k] || Mathf.Abs(xs[ci]) < Beyond) continue;
                    void Look(int j) { if (kind[j] != Fixed || open[j] || Mathf.Abs(xs[j % C]) < Beyond) return; float s = Break(p[k], p[j]); if (s > 0f) lift[k] = Mathf.Max(lift[k], s); else if (s < 0f) lift[j] = Mathf.Max(lift[j], -s); }
                    if (ci + 1 < C) Look(k + 1);
                    if (ri + 1 < R) Look(k + C);
                    if (ri + 1 < R && ci + 1 < C) Look(k + C + 1);
                    if (ri + 1 < R && ci > 0) Look(k + C - 1);
                }
            for (int pass = 0; pass < 4; pass++)
                for (int q = 0; q < N; q++)
                {
                    int k = (pass & 1) == 0 ? q : N - 1 - q, ri = k / C, ci = k % C; if (kind[k] != Fixed || open[k] || Mathf.Abs(xs[ci]) < Beyond) continue;
                    for (int a = -1; a <= 1; a++)
                        for (int b = -1; b <= 1; b++)
                        {
                            int r2 = ri + a, c2 = ci + b; if (r2 < 0 || c2 < 0 || r2 >= R || c2 >= C) continue;
                            int j = r2 * C + c2; float e = ds[ri] - ds[r2], f = xs[ci] - xs[c2];
                            // only on the lower side: never back up over the sheet that ends here
                            if (g[j] >= g[k] - 0.05f || lift[j] > 0f) lift[k] = Mathf.Max(lift[k], Mathf.Min(lift[j], g[j] + lift[j] - g[k]) - 0.7f * Mathf.Sqrt(e * e + f * f));
                        }
                }
            for (int k = 0; k < N; k++) if (lift[k] > 0.1f) { y[k] = g[k] + lift[k] - 0.05f; open[k] = true; steps++; }

            // ---- where the ground ends between two points, the hill reaches its very edge ----
            for (int k = 0; k < N; k++)
            {
                if (kind[k] != Free || !float.IsNaN(g[k])) continue;
                int ri = k / C, ci = k % C; float sum = 0f, w = 0f; bool inside = us[ri] < -0.2f;
                for (int a = -1; a <= 1; a++)
                    for (int b = -1; b <= 1; b++)
                    {
                        int r2 = ri + a, c2 = ci + b; if ((a == 0 && b == 0) || r2 < 0 || c2 < 0 || r2 >= R || c2 >= C) continue;
                        int j = r2 * C + c2; if (!on[j] || float.IsNaN(g[j]) || open[j] || Mathf.Abs(xs[c2]) < Beyond) continue;
                        float from = inside && Mathf.Abs(xs[ci]) < halfW + 2f ? p[k].y + crown - 0.5f : float.NegativeInfinity, t0 = 0f, t1 = 1f, ye = g[j];
                        for (int q = 0; q < 7; q++) { float t = 0.5f * (t0 + t1), m = drawn.Top(Mathf.Lerp(p[k].x, p[j].x, t), Mathf.Lerp(p[k].z, p[j].z, t), from); if (float.IsNaN(m)) t0 = t; else { t1 = t; ye = m; } }
                        if (t1 > 0.75f) continue;
                        float v = (ye - Under - t1 * y[j]) / (1f - t1), q1 = 1f - t1; sum += q1 * Mathf.Clamp(v, ye - 1.5f, ye + 1.5f); w += q1;
                    }
                if (w > 0f) { kind[k] = Fixed; y[k] = Mathf.Clamp(sum / w, lo[k], hi[k]); }
            }

            // ---- drawn tight between what is fixed ----
            bool Tied(int ra, int ca, int rb, int cb)
            {
                if (!on[ra * C + ca] || !on[rb * C + cb]) return false;
                // the masonry's end stands between the hill on it and the hill beside it
                return !(ca != cb && us[ra] > -1.2f && us[ra] < -0.2f && Mathf.Abs(xs[ca]) < wallX != Mathf.Abs(xs[cb]) < wallX);
            }
            for (int it = 0; it < 700; it++)
                for (int ri = 0; ri < R; ri++)
                    for (int ci = 0; ci < C; ci++)
                    {
                        int k = ri * C + ci; if (kind[k] != Free) continue;
                        float w = pull[k], s = pull[k] * aim[k];
                        float hu = 0.5f * ((ri > 0 ? ds[ri] - ds[ri - 1] : 1f) + (ri + 1 < R ? ds[ri + 1] - ds[ri] : 1f)), hx = 0.5f * ((ci > 0 ? xs[ci] - xs[ci - 1] : 1f) + (ci + 1 < C ? xs[ci + 1] - xs[ci] : 1f));
                        if (ri > 0 && Tied(ri, ci, ri - 1, ci)) { float q = 1f / (hu * (ds[ri] - ds[ri - 1])); w += q; s += q * y[k - C]; }
                        if (ri + 1 < R && Tied(ri, ci, ri + 1, ci)) { float q = 1f / (hu * (ds[ri + 1] - ds[ri])); w += q; s += q * y[k + C]; }
                        if (ci > 0 && Tied(ri, ci, ri, ci - 1)) { float q = 1f / (hx * (xs[ci] - xs[ci - 1])); w += q; s += q * y[k - 1]; }
                        if (ci + 1 < C && Tied(ri, ci, ri, ci + 1)) { float q = 1f / (hx * (xs[ci + 1] - xs[ci])); w += q; s += q * y[k + 1]; }
                        if (w <= 0f) continue;
                        y[k] = Mathf.Clamp(y[k] + 1.8f * (s / w - y[k]), lo[k], hi[k]);
                    }

            // ---- the way to the nearest fixed point, and to the nearest other ground ----
            float[] Way(Func<int, bool> zero)
            {
                var d = new float[N]; for (int k = 0; k < N; k++) d[k] = on[k] && zero(k) ? 0f : 99f;
                for (int pass = 0; pass < 6; pass++)
                    for (int q = 0; q < N; q++)
                    {
                        int k = (pass & 1) == 0 ? q : N - 1 - q, ri = k / C, ci = k % C; if (!on[k]) continue;
                        for (int a = -1; a <= 1; a++)
                            for (int b = -1; b <= 1; b++)
                            {
                                int r2 = ri + a, c2 = ci + b; if ((a == 0 && b == 0) || r2 < 0 || c2 < 0 || r2 >= R || c2 >= C || !on[r2 * C + c2]) continue;
                                if (a == 0 && !Tied(ri, ci, r2, c2)) continue;
                                float e = ds[ri] - ds[r2], f = xs[ci] - xs[c2]; d[k] = Mathf.Min(d[k], d[r2 * C + c2] + Mathf.Sqrt(e * e + f * f));
                            }
                    }
                return d;
            }
            var tie = Way(k => kind[k] == Fixed); var other = Way(k => !open[k]);
            var wall = Way(k => Mathf.Abs(xs[k % C]) < wallX && us[k / C] < -1f && us[k / C] > -1.2f);
            for (int k = 0; k < N; k++)
            {
                if (kind[k] != Free) continue;
                float a = Mathf.Clamp01(tie[k] / 3f);
                y[k] += ((Noise(p[k].x / 5.5f, 0f, p[k].z / 5.5f) - 0.5f) * 1.1f + (Noise(p[k].x / 2.3f, 3.7f, p[k].z / 2.3f) - 0.5f) * 0.45f) * a;
                y[k] = Mathf.Clamp(y[k], lo[k], hi[k]);
            }

            // ---- slopes ----
            void Slope(int k, out float dx, out float du)
            {
                int ri = k / C, ci = k % C; float ya = y[k], yb = y[k], xa = xs[ci], xb = xs[ci]; dx = du = 0f;
                if (ci > 0 && Tied(ri, ci, ri, ci - 1)) { ya = y[k - 1]; xa = xs[ci - 1]; }
                if (ci + 1 < C && Tied(ri, ci, ri, ci + 1)) { yb = y[k + 1]; xb = xs[ci + 1]; }
                if (xb - xa > 1e-4f) dx = (yb - ya) / (xb - xa);
                ya = yb = y[k]; xa = xb = ds[ri];
                if (ri > 0 && Tied(ri, ci, ri - 1, ci)) { ya = y[k - C]; xa = ds[ri - 1]; }
                if (ri + 1 < R && Tied(ri, ci, ri + 1, ci)) { yb = y[k + C]; xb = ds[ri + 1]; }
                if (xb - xa > 1e-4f) du = (yb - ya) / (xb - xa);
            }
            var deg = new float[N];
            for (int k = 0; k < N; k++) if (on[k]) { Slope(k, out float a, out float b); deg[k] = Mathf.Atan(Mathf.Sqrt(a * a + b * b)) * Mathf.Rad2Deg; }
            for (int pass = 0; pass < 2; pass++)
            {
                var m = new float[N];
                for (int k = 0; k < N; k++)
                {
                    if (!on[k]) continue;
                    int ri = k / C, ci = k % C; float s = 2f * deg[k], w = 2f;
                    if (ri > 0 && Tied(ri, ci, ri - 1, ci)) { s += deg[k - C]; w++; }
                    if (ri + 1 < R && Tied(ri, ci, ri + 1, ci)) { s += deg[k + C]; w++; }
                    if (ci > 0 && Tied(ri, ci, ri, ci - 1)) { s += deg[k - 1]; w++; }
                    if (ci + 1 < C && Tied(ri, ci, ri, ci + 1)) { s += deg[k + 1]; w++; }
                    m[k] = s / w;
                }
                deg = m;
            }

            // ---- on steep ground the border to the other ground wanders: this hill comes over its edge here and there ----
            var bare = Way(k => open[k]);
            for (int k = 0; k < N; k++)
            {
                if (!on[k] || open[k] || bare[k] > 2.4f || Mathf.Abs(xs[k % C]) < Beyond || deg[k] < 44f) continue;
                float over = (Noise(p[k].x / 1.9f + 3f, 2f, p[k].z / 1.9f) - 0.25f - 0.22f * bare[k]) * 0.9f;
                if (over > 0.04f) { y[k] = g[k] + Mathf.Min(over, 0.35f); open[k] = true; }
            }
            other = Way(k => !open[k]);

            // ---- rock ----
            var rho = new float[N];
            for (int k = 0; k < N; k++)
            {
                float ax = Mathf.Abs(xs[k % C]);
                if (!on[k] || !open[k] || (us[k / C] > -0.2f && ax < roadHalf + 1.6f)) { rho[k] = -9f; continue; }
                var q = p[k];
                rho[k] = deg[k] - 51f + (Noise(q.x / 3.1f + 17f, y[k] / 3.1f, q.z / 3.1f) - 0.5f) * 24f + (Noise(q.x / 1.4f + 5f, y[k] / 1.4f, q.z / 1.4f) - 0.5f) * 8f
                    - Mathf.Max(0f, 1.6f - other[k]) * 12f * Mathf.Clamp01((68f - deg[k]) / 14f) - Mathf.Max(0f, 2.2f - wall[k]) * 14f;
            }
            float Area(int k) { int ri = k / C, ci = k % C; return 0.25f * (ds[Mathf.Min(R - 1, ri + 1)] - ds[Mathf.Max(0, ri - 1)]) * (xs[Mathf.Min(C - 1, ci + 1)] - xs[Mathf.Max(0, ci - 1)]); }
            void Sweep(bool of, float least, float set, bool count)
            {
                var seen = new bool[N]; var st = new Stack<int>(); var part = new List<int>();
                for (int k0 = 0; k0 < N; k0++)
                {
                    if (seen[k0] || !on[k0] || rho[k0] > 0f != of) continue;
                    part.Clear(); st.Push(k0); seen[k0] = true; float sum = 0f;
                    while (st.Count > 0)
                    {
                        int k = st.Pop(), ri = k / C, ci = k % C; part.Add(k); sum += Area(k);
                        void Go(int r2, int c2) { if (r2 < 0 || c2 < 0 || r2 >= R || c2 >= C) return; int j = r2 * C + c2; if (!seen[j] && on[j] && rho[j] > 0f == of && Tied(ri, ci, r2, c2)) { seen[j] = true; st.Push(j); } }
                        Go(ri - 1, ci); Go(ri + 1, ci); Go(ri, ci - 1); Go(ri, ci + 1);
                    }
                    if (sum < least) foreach (int k in part) rho[k] = set; else if (count) rockParts++;
                }
            }
            {
                var m = new float[N];
                for (int k = 0; k < N; k++)
                {
                    m[k] = rho[k]; int ri = k / C, ci = k % C; if (!on[k] || rho[k] <= -9f) continue; float s = 2f * rho[k], w = 2f;
                    void Add(int r2, int c2) { if (r2 < 0 || c2 < 0 || r2 >= R || c2 >= C) return; int j = r2 * C + c2; if (on[j] && rho[j] > -9f && Tied(ri, ci, r2, c2)) { s += rho[j]; w++; } }
                    Add(ri - 1, ci); Add(ri + 1, ci); Add(ri, ci - 1); Add(ri, ci + 1); m[k] = s / w;
                }
                rho = m;
            }
            Sweep(false, 4f, 1.5f, false); Sweep(true, 15f, -2f, true);
            for (int k = 0; k < N; k++) if (rho[k] > 0f && kind[k] == Free)
                {
                    // standing out of the leaves, in blocks, nothing at its border
                    float b = Noise(p[k].x / 1.7f + 31f, y[k] / 1.2f, p[k].z / 1.7f), block = 0.5f * Mathf.Floor(b * 4f) / 3f + 0.5f * b;
                    y[k] += 0.75f * Mathf.SmoothStep(0f, 1f, rho[k] / 9f) * (0.2f + 0.8f * block);
                    if (us[k / C] > -0.2f) y[k] = Mathf.Min(y[k], hi[k] + 0.25f);
                }
            for (int k = 0; k < N; k++)
            {
                if (!on[k]) continue;
                p[k].y = y[k]; vis[k] = open[k] ? Mathf.Max(y[k], float.IsNaN(g[k]) ? y[k] : g[k]) : g[k]; stone[k] = rho[k] > 0f && open[k];
                if (open[k]) steepest = Mathf.Max(steepest, deg[k]);
            }

            // ---- triangles ----
            bool Hole(Vector3 a, Vector3 b, Vector3 d, Vector3 e, bool inside)
            {
                for (int i = 0; i <= 5; i++)
                    for (int j = 0; j <= 5; j++)
                    {
                        Vector3 q = Vector3.Lerp(Vector3.Lerp(a, b, i / 5f), Vector3.Lerp(d, e, i / 5f), j / 5f);
                        if (float.IsNaN(drawn.Top(q.x, q.z, inside ? q.y - 1.5f : float.NegativeInfinity))) return true;
                    }
                return false;
            }
            var at = new int[N]; for (int k = 0; k < N; k++) at[k] = -1;
            var cut = new Dictionary<long, int>();
            Vector3 Normal(int k) { Slope(k, out float a, out float b); Vector3 r = rr[k / C], f = Vector3.Cross(r, Vector3.up); return (Vector3.up - r * a - f * b).normalized; }
            int Vert(Vector3 q, Vector3 n) { verts.Add(q); norms.Add(n); uvs.Add(new Vector2(q.x, q.z) / tile); return verts.Count - 1; }
            int Node(int k) => at[k] >= 0 ? at[k] : at[k] = Vert(p[k], Normal(k));
            int Between(int a, int b)
            {
                if (a > b) { int s = a; a = b; b = s; }
                long key = ((long)a << 32) | (uint)b;
                if (cut.TryGetValue(key, out int i)) return i;
                float w = Mathf.Clamp(rho[a] / (rho[a] - rho[b]), 0.08f, 0.92f);
                return cut[key] = Vert(Vector3.Lerp(p[a], p[b], w), Vector3.Lerp(Normal(a), Normal(b), w).normalized);
            }
            void Put(List<int> l, int a, int b, int c)
            {
                Vector3 n = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]); if (n.sqrMagnitude < 1e-10f) return;
                l.Add(a); if (n.y >= 0f) { l.Add(b); l.Add(c); } else { l.Add(c); l.Add(b); }
            }
            void Tri(int a, int b, int c)
            {
                bool A = rho[a] > 0f, B = rho[b] > 0f, D = rho[c] > 0f;
                if (A == B && B == D) { Put(A ? rock : leaves, Node(a), Node(b), Node(c)); return; }
                if (A == B) { int s = a; a = c; c = b; b = s; } else if (A == D) { int s = a; a = b; b = c; c = s; }     // a: the one that differs
                int ab = Between(a, b), ac = Between(a, c); var one = rho[a] > 0f ? rock : leaves; var two = rho[a] > 0f ? leaves : rock;
                Put(one, Node(a), ab, ac); Put(two, ab, Node(b), Node(c)); Put(two, ab, Node(c), ac);
            }
            for (int ri = 0; ri + 1 < R; ri++)
                for (int ci = 0; ci + 1 < C; ci++)
                {
                    int a = ri * C + ci, b = a + 1, d = a + C, e = d + 1;
                    if (!on[a] || !on[b] || !on[d] || !on[e]) continue;
                    float m0 = Mathf.Min(us[ri], us[ri + 1]), m1 = Mathf.Max(us[ri], us[ri + 1]);
                    bool face = m0 < -0.2f && m0 > -1.2f && m1 > -1.2f && m1 < 0f;                                     // beside the masonry's end
                    if (face && Mathf.Abs(xs[ci]) < wallX != Mathf.Abs(xs[ci + 1]) < wallX) continue;
                    if (!(open[a] || open[b] || open[d] || open[e]) && !Hole(p[a], p[b], p[d], p[e], m0 < -0.2f)) continue;
                    if (Mathf.Abs(y[a] - y[e]) <= Mathf.Abs(y[b] - y[d])) { Tri(a, d, e); Tri(a, e, b); } else { Tri(a, d, b); Tri(b, d, e); }
                    // the lip: how far this hill lies under the edge of the ground it is tied to
                    foreach (int k in new[] { a, b, d, e }) if (!open[k]) worstLip = Mathf.Max(worstLip, g[k] - y[k]);
                }
            // beside the masonry's end the hill runs 14 cm into it, at the height it has beside it
            for (int ri = 0; ri + 1 < R; ri++)
            {
                if (atA[ri] != atA[ri + 1] || Mathf.Min(us[ri], us[ri + 1]) < -1.2f || Mathf.Max(us[ri], us[ri + 1]) > 0f) continue;
                for (int ci = 0; ci < C; ci++)
                {
                    if (Mathf.Abs(Mathf.Abs(xs[ci]) - (wallX + 0.04f)) > 0.001f) continue;
                    int a = ri * C + ci, d = a + C; Vector3 wa = rr[ri] * (-Mathf.Sign(xs[ci]) * 0.14f), wd = rr[ri + 1] * (-Mathf.Sign(xs[ci]) * 0.14f);
                    if (!on[a] || !on[d] || !(open[a] || open[d])) continue;
                    int i0 = Node(a), i1 = Node(d), i2 = Vert(p[a] + wa, Normal(a)), i3 = Vert(p[d] + wd, Normal(d)); var l = rho[a] > 0f || rho[d] > 0f ? rock : leaves;
                    Put(l, i0, i1, i3); Put(l, i0, i3, i2);
                }
            }
        }

        /// <summary>Every square of the grid as it is seen (this hill or the ground over it), for the planting: corners and "rock".</summary>
        public void Seen(Action<Vector3, Vector3, Vector3, bool> tri)
        {
            for (int ri = 0; ri + 1 < R; ri++)
                for (int ci = 0; ci + 1 < C; ci++)
                {
                    int a = ri * C + ci, b = a + 1, d = a + C, e = d + 1;
                    if (float.IsNaN(vis[a] + vis[b] + vis[d] + vis[e])) continue;
                    Vector3 S(int k) => new Vector3(p[k].x, vis[k], p[k].z);
                    bool rk = stone[a] || stone[b] || stone[d] || stone[e];
                    tri(S(a), S(d), S(e), rk); tri(S(a), S(e), S(b), rk);
                }
        }
    }
}
