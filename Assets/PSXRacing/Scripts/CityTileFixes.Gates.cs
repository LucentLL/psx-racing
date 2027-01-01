using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing
{
    /// <summary>
    /// A PARKING DECK IS OPEN OR IT IS SHUT (light-1231, the owner's slide 3 of 12-31, West 6th Street: "Parking decks need to either be
    /// accessible or not. Showing an entrance like this is unacceptable"). The city's decks one can drive into have floors, ramps and a
    /// roof (CityDecks, CityMeshes.Decks.cs); nothing here touches them. All other entrances were a picture: 6 m of floor behind three
    /// yellow posts, parked cars behind that, and no way in. Each of these is now plainly shut: a steel shutter down to the sill, its rails
    /// and its drum box, a small CLOSED sign, solid, a foot behind the wall's face. What stood behind it is not drawn, the post in
    /// the middle of the lane is gone; the clearance bar and the two posts at the sides stay. Done while a tile is read, like the rest of CityTileFixes; the
    /// tiles are not baked anew. PSX_DECKGATES=0: open, as they were.
    /// </summary>
    public static partial class CityTileFixes
    {
        public const string GatesEnv = "PSX_DECKGATES";
        public static bool Gates = Environment.GetEnvironmentVariable(GatesEnv) != "0";
        /// <summary>Entrances shut; entrances without a steel vertex near them to take the look from (left open, and in the log).</summary>
        public static int Shut, NotShut;
        /// <summary>The tools: every entrance as it is read (tile, the middle of its sill, the way out, its height, deep, shut or not).</summary>
        public static Action<int, int, Vector3, Vector3, float, float, string> SeenGate;

        const float GateIn = 0.30f, Slat = 0.16f, Rail = 0.11f, Drum = 0.42f;

        // p(s, o, y): s along the wall from the entrance's left edge, o into the building, y
        struct Mouth
        {
            public Vector3 a; public Vector2 along, into; public float w, deep, street, head;
            public Vector3 P(float s, float o, float y) => new Vector3(a.x + along.x * s + into.x * o, y, a.z + along.y * s + into.y * o);
            public bool Box(Vector3 v, float s0, float s1, float o0, float o1, float y0, float y1)
            {
                float s = (v.x - a.x) * along.x + (v.z - a.z) * along.y, o = (v.x - a.x) * into.x + (v.z - a.z) * into.y;
                return s >= s0 && s <= s1 && o >= o0 && o <= o1 && v.y >= y0 && v.y <= y1;
            }
        }

        /// <summary>The highest point of one of a tile's meshes over a place (tile's own metres), not above <paramref name="top"/>; float.MinValue: nothing is there.</summary>
        public static float Top(CityTileCache.Decoded d, int mesh, float x, float z, float top)
        {
            float h = float.MinValue; var a = mesh < d.meshes.Length ? d.meshes[mesh] : null; if (a == null) return h;
            for (int u = 0; u < a.subs; u++)
                for (int k = 0; k + 2 < a.idxN[u]; k += 3)
                {
                    Vector3 A = a.v[a.idx[u][k]], B = a.v[a.idx[u][k + 1]], C = a.v[a.idx[u][k + 2]]; float det = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z); if (Mathf.Abs(det) < 1e-6f) continue;
                    float e = ((x - A.x) * (C.z - A.z) - (C.x - A.x) * (z - A.z)) / det, f = ((B.x - A.x) * (z - A.z) - (x - A.x) * (B.z - A.z)) / det; if (e < 0f || f < 0f || e + f > 1f) continue;
                    float g = A.y + e * (B.y - A.y) + f * (C.y - A.y); if (g > h && g < top) h = g;
                }
            return h;
        }

        /// <summary>Shuts one entrance. The steel is the clearance bar's own (its place on the sheet, its facade numbers), in galvanized gray.</summary>
        static bool ShutGate(CityTileCache.Decoded d, CityTileCache.MeshArrays q, int room, int[] floor, HashSet<int> inside, Mouth m)
        {
            // the bar: its corners are the look's pattern
            int steel = -1, sub = -1;
            for (int s = 0; s < q.subs && sub < 0; s++)
                for (int k = 0; k < q.idxN[s] && s != room; k++)
                    if (m.Box(q.v[q.idx[s][k]], 0.45f, m.w - 0.45f, -0.24f, -0.08f, m.street + 1.2f, m.head)) { steel = q.idx[s][k]; sub = s; break; }
            if (steel < 0) return false;
            // what goes: the room behind (all of it) and the post in the middle of the lane, drawn and solid
            Drop(q, room, i => inside.Contains(i));
            for (int s = 0; s < q.subs; s++)
                if (s != room) Drop(q, s, i => m.Box(q.v[i], m.w * 0.5f - 0.12f, m.w * 0.5f + 0.12f, -0.46f, -0.22f, m.street - 0.4f, m.street + 1.1f));
            var solid = d.meshes[7];
            if (solid != null) for (int s = 0; s < solid.subs; s++) Drop(solid, s, i => m.Box(solid.v[i], m.w * 0.5f - 0.12f, m.w * 0.5f + 0.12f, -0.46f, -0.22f, m.street - 0.4f, m.street + 1.1f));
            // the floor's first foot stays, as the sill the shutter stands on
            float keep = Mathf.Clamp01((GateIn + 0.04f) / m.deep);
            for (int e = 0; e < 2; e++)
            {
                int to = floor[2 + e], from = floor[1 - e];
                q.v[to] = Vector3.Lerp(q.v[from], q.v[to], keep);
                for (int c = 0; c < 4; c++)
                {
                    if (q.uv[c] is Vector2[] u2) u2[to] = Vector2.Lerp(u2[from], u2[to], keep);
                    else if (q.uv[c] is Vector3[] u3) u3[to] = Vector3.Lerp(u3[from], u3[to], keep);
                    else if (q.uv[c] is Vector4[] u4) u4[to] = Vector4.Lerp(u4[from], u4[to], keep);
                }
            }
            Undrop(q, room, floor);

            var pen = new Pen(q, sub, steel, m);
            float y0 = m.street, y1 = m.head, yd = Mathf.Max(y1 - Drum, y0 + 1.5f), s0 = Rail, s1 = m.w - Rail;
            // the rails, from the wall's face to the shutter
            pen.Steel(0.78f);
            pen.Quad(new Vector3(Rail, 0.02f, y0), new Vector3(Rail, GateIn, y0), new Vector3(Rail, GateIn, y1), new Vector3(Rail, 0.02f, y1), 1f, 0f);
            pen.Quad(new Vector3(m.w - Rail, GateIn, y0), new Vector3(m.w - Rail, 0.02f, y0), new Vector3(m.w - Rail, 0.02f, y1), new Vector3(m.w - Rail, GateIn, y1), -1f, 0f);
            pen.Quad(new Vector3(0f, 0.02f, y0), new Vector3(Rail, 0.02f, y0), new Vector3(Rail, 0.02f, y1), new Vector3(0f, 0.02f, y1), 0f, -1f);
            pen.Quad(new Vector3(m.w - Rail, 0.02f, y0), new Vector3(m.w, 0.02f, y0), new Vector3(m.w, 0.02f, y1), new Vector3(m.w - Rail, 0.02f, y1), 0f, -1f);
            // the drum's box under the lintel
            pen.Steel(0.88f);
            pen.Quad(new Vector3(s0, 0.06f, yd), new Vector3(s1, 0.06f, yd), new Vector3(s1, 0.06f, y1), new Vector3(s0, 0.06f, y1), 0f, -1f);
            pen.Quad(new Vector3(s0, GateIn, yd), new Vector3(s1, GateIn, yd), new Vector3(s1, 0.06f, yd), new Vector3(s0, 0.06f, yd), 0f, 0f, -1f);
            // the slats: each leans out toward its foot, over a dark lip
            int n = Mathf.Max(4, Mathf.RoundToInt((yd - y0) / Slat)); float h = (yd - y0) / n;
            for (int k = 0; k < n; k++)
            {
                float a = y0 + k * h, b = a + h * 0.86f, c = a + h;
                float shade = k == 0 ? 0.66f : 0.94f + 0.05f * ((k * 7 + d.tx * 3 + d.tz) & 1);
                pen.Steel(shade);
                pen.Quad(new Vector3(s0, GateIn - 0.035f, a), new Vector3(s1, GateIn - 0.035f, a), new Vector3(s1, GateIn, b), new Vector3(s0, GateIn, b), 0f, -1f, 0.16f);
                pen.Steel(0.45f);
                pen.Quad(new Vector3(s0, GateIn, b), new Vector3(s1, GateIn, b), new Vector3(s1, GateIn - 0.035f, c), new Vector3(s0, GateIn - 0.035f, c), 0f, -1f, -0.5f);
            }
            // the sign, at a driver's eye: dark letters of five rows on a white plate
            {
                const float Px = 0.042f; string word = "CLOSED"; int[][] font = { new[] { 7, 4, 4, 4, 7 }, new[] { 4, 4, 4, 4, 7 }, new[] { 7, 5, 5, 5, 7 }, new[] { 7, 4, 7, 1, 7 }, new[] { 7, 4, 7, 4, 7 }, new[] { 6, 5, 5, 5, 6 } };
                float wide = (word.Length * 4 - 1) * Px, sy = y0 + Mathf.Min(1.65f, (yd - y0) * 0.55f), mid = m.w * 0.5f, on = GateIn - 0.06f;
                float dir = m.along.x * m.into.y - m.along.y * m.into.x > 0f ? 1f : -1f;   // (s runs to the right as one stands before it, or to the left)
                void Plate(float l, float r, float a, float b, float o) { float p = mid + dir * l, z = mid + dir * r; if (p > z) (p, z) = (z, p); pen.Quad(new Vector3(p, o, a), new Vector3(z, o, a), new Vector3(z, o, b), new Vector3(p, o, b), 0f, -1f); }
                pen.Tint(1.95f, 1.95f, 1.92f); Plate(-wide * 0.5f - 0.09f, wide * 0.5f + 0.09f, sy - 0.08f, sy + 5f * Px + 0.08f, on);
                pen.Tint(0.80f, 0.35f, 0.35f);
                for (int c = 0; c < word.Length; c++)
                    for (int r = 0; r < 5; r++)
                    {
                        int bits = font[c][r], x = 0; float left = -wide * 0.5f + c * 4 * Px, low = sy + (4 - r) * Px;
                        while (x < 3)
                        {
                            if ((bits & (4 >> x)) == 0) { x++; continue; }
                            int e = x; while (e < 3 && (bits & (4 >> e)) != 0) e++;
                            Plate(left + x * Px, left + e * Px, low, low + Px, on - 0.012f); x = e;
                        }
                    }
            }
            pen.Done();
            Apron(d, q, solid, m);
            // a car bumps into it (the bumped mesh is its own where a tile has things that are only drawn)
            if (solid != null)
            {
                int s = 0; for (int k = 1; k < solid.subs; k++) if (solid.idxN[k] > solid.idxN[s]) s = k;
                var wall = new Pen(solid, s, solid.idxN[s] > 0 ? solid.idx[s][0] : 0, m);
                wall.Quad(new Vector3(0f, GateIn - 0.04f, y0 - 0.2f), new Vector3(m.w, GateIn - 0.04f, y0 - 0.2f), new Vector3(m.w, GateIn - 0.04f, y1), new Vector3(0f, GateIn - 0.04f, y1), 0f, -1f);
                wall.Done();
            }
            return true;
        }

        /// <summary>Slabs laid (Apron), for the tools.</summary>
        public static int Aprons;

        /// <summary>
        /// The ground before some entrances is a heap: the lot's pavement, the walk and the terrain end there at three heights, a foot apart (the
        /// lump and the dent on West 6th Street). Where it is, a flat slab of the deck's own concrete lies from the wall across the walk, as a
        /// drive does, at the height the walk has to its left and right. Where the ground is even nothing is laid.
        /// </summary>
        static void Apron(CityTileCache.Decoded d, CityTileCache.MeshArrays q, CityTileCache.MeshArrays solid, Mouth m)
        {
            const float Side = 1.3f, StepS = 0.75f, StepO = 0.5f; const int Rows = 11;   // (rows: 0.5 m .. 5.5 m before the wall)
            int cols = Mathf.RoundToInt((m.w + 2f * Side) / StepS) + 1; float ds = (m.w + 2f * Side) / (cols - 1); var top = new float[Rows, cols];
            for (int r = 0; r < Rows; r++) for (int c = 0; c < cols; c++) top[r, c] = float.MinValue;
            // the highest ground or pavement at every half metre
            for (int k = 0; k < 2; k++)
            {
                var a = d.meshes[k]; if (a == null) continue;
                for (int u = 0; u < a.subs; u++)
                    for (int t = 0; t + 2 < a.idxN[u]; t += 3)
                    {
                        Vector3 A = a.v[a.idx[u][t]], B = a.v[a.idx[u][t + 1]], C = a.v[a.idx[u][t + 2]];
                        float cx = m.a.x + m.along.x * m.w * 0.5f, cz = m.a.z + m.along.y * m.w * 0.5f;
                        if (Mathf.Min(A.x, Mathf.Min(B.x, C.x)) > cx + 9f || Mathf.Max(A.x, Mathf.Max(B.x, C.x)) < cx - 9f || Mathf.Min(A.z, Mathf.Min(B.z, C.z)) > cz + 9f || Mathf.Max(A.z, Mathf.Max(B.z, C.z)) < cz - 9f) continue;
                        float det = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z); if (Mathf.Abs(det) < 1e-6f) continue;
                        for (int r = 0; r < Rows; r++)
                            for (int c = 0; c < cols; c++)
                            {
                                var p = m.P(-Side + c * ds, -(r + 1) * StepO, 0f);
                                float e = ((p.x - A.x) * (C.z - A.z) - (C.x - A.x) * (p.z - A.z)) / det, f = ((B.x - A.x) * (p.z - A.z) - (p.x - A.x) * (B.z - A.z)) / det; if (e < 0f || f < 0f || e + f > 1f) continue;
                                float h = A.y + e * (B.y - A.y) + f * (C.y - A.y); if (h < m.street + 1f && h > top[r, c]) top[r, c] = h;
                            }
                    }
            }
            // the first row that lies as straight as a walk or a street does
            int row = -1; float left = 0f, right = 0f;
            for (int r = 4; r < Rows && row < 0; r++)
            {
                left = top[r, 0]; right = top[r, cols - 1]; if (left < m.street - 1f || right < m.street - 1f) continue;
                bool even = true; for (int c = 1; c < cols - 1 && even; c++) even = Mathf.Abs(top[r, c] - Mathf.Lerp(left, right, c / (float)(cols - 1))) < 0.06f;
                if (even) row = r;
            }
            if (row < 0) return;
            float over = 0f, under = 0f;
            for (int r = 0; r < row; r++) for (int c = 0; c < cols; c++) { float h = top[r, c] - Mathf.Lerp(left, right, c / (float)(cols - 1)); over = Mathf.Max(over, h); under = Mathf.Max(under, -h); }
            float foot = Mathf.Max(Mathf.Lerp(left, right, Side / (m.w + 2f * Side)), Mathf.Lerp(left, right, 1f - Side / (m.w + 2f * Side)));
            if (Mathf.Max(over, under) < 0.10f || over > 0.30f || foot > m.street + 0.30f || foot < m.street - 0.9f) return;
            // the deck's own concrete: the riser under the entrance's floor
            int stone = -1, sub = -1;
            for (int s = 0; s < q.subs && sub < 0; s++)
                for (int k = 0; k < q.idxN[s]; k++)
                {
                    var v = q.v[q.idx[s][k]];
                    if (q.nrm != null && Mathf.Abs(q.nrm[q.idx[s][k]].y) < 0.1f && q.col[q.idx[s][k]].a != Inside && m.Box(v, -0.02f, m.w + 0.02f, -0.02f, 0.02f, m.street - 0.02f, m.street + 0.02f)) { stone = q.idx[s][k]; sub = s; break; }
                }
            if (stone < 0) return;
            float lift = Mathf.Clamp(over + 0.01f, 0.02f, 0.12f), deep = (row + 1) * StepO + 0.1f, s0 = -Side, s1 = m.w + Side, y0 = left + lift, y1 = right + lift;
            void Slab(Pen p)
            {
                p.Quad(new Vector3(s0, -deep, y0), new Vector3(s1, -deep, y1), new Vector3(s1, 0.01f, y1), new Vector3(s0, 0.01f, y0), 0f, 0f, 1f);
                p.Quad(new Vector3(s0, -deep, y0 - 0.35f), new Vector3(s1, -deep, y1 - 0.35f), new Vector3(s1, -deep, y1), new Vector3(s0, -deep, y0), 0f, -1f);
                p.Quad(new Vector3(s0, 0f, y0 - 0.35f), new Vector3(s0, -deep, y0 - 0.35f), new Vector3(s0, -deep, y0), new Vector3(s0, 0f, y0), -1f, 0f);
                p.Quad(new Vector3(s1, -deep, y1 - 0.35f), new Vector3(s1, 0f, y1 - 0.35f), new Vector3(s1, 0f, y1), new Vector3(s1, -deep, y1), 1f, 0f);
                p.Done();
            }
            var slab = new Pen(q, sub, stone, m); slab.Dim(0.80f); Slab(slab);   // (it looks up, into the sun that the wall does not get)
            if (solid != null) { int s = 0; for (int k = 1; k < solid.subs; k++) if (solid.idxN[k] > solid.idxN[s]) s = k; if (solid.idxN[s] > 0) Slab(new Pen(solid, s, solid.idx[s][0], m)); }
            Interlocked.Increment(ref Aprons);
        }

        /// <summary>The triangles whose three corners are all <paramref name="gone"/> draw nothing any more.</summary>
        static void Drop(CityTileCache.MeshArrays q, int sub, Func<int, bool> gone)
        {
            var I = q.idx[sub]; int n = q.idxN[sub];
            for (int k = 0; k + 2 < n; k += 3) if (gone(I[k]) && gone(I[k + 1]) && gone(I[k + 2])) I[k + 1] = I[k + 2] = I[k];
        }
        /// <summary>The floor's own two triangles again (they went with the room).</summary>
        static void Undrop(CityTileCache.MeshArrays q, int sub, int[] f)
        {
            var I = q.idx[sub]; int n = q.idxN[sub], t = 0;
            for (int k = 0; k + 2 < n && t < 2; k += 3)
                if (I[k + 1] == I[k] && I[k + 2] == I[k] && I[k] >= f[0] && I[k] <= f[3])
                {
                    var x = new Vector3Int(f[0], t == 0 ? f[1] : f[2], t == 0 ? f[2] : f[3]);
                    // (round the way its normal looks)
                    if (Vector3.Dot(Vector3.Cross(q.v[x.y] - q.v[x.x], q.v[x.z] - q.v[x.x]), Vector3.up) < 0f) x = new Vector3Int(x.x, x.z, x.y);
                    I[k] = x.x; I[k + 1] = x.y; I[k + 2] = x.z; t++;
                }
        }

        /// <summary>Quads added to a mesh that is still arrays: every number a corner of <c>like</c> has, but its place, its normal, its tint and its place on the sheet.</summary>
        sealed class Pen
        {
            readonly CityTileCache.MeshArrays q; readonly int sub, like; readonly Mouth m; readonly byte own; Color32 tint; bool matte; readonly Vector3 at; readonly Vector2 uv0;
            readonly List<Vector3> v = new List<Vector3>(), nrm = new List<Vector3>(); readonly List<Color32> col = new List<Color32>(); readonly List<Vector2> uv = new List<Vector2>(); readonly List<int> idx = new List<int>();
            public Pen(CityTileCache.MeshArrays q, int sub, int like, Mouth m)
            {
                this.q = q; this.sub = sub; this.like = like; this.m = m; at = q.n > 0 ? q.v[like] : default; if (q.col != null && q.n > 0) tint = q.col[like]; own = tint.a;
                uv0 = q.uv[0] is Vector2[] a ? a[like] : q.uv[0] is Vector3[] b ? (Vector2)b[like] : q.uv[0] is Vector4[] c ? (Vector2)c[like] : default;
            }
            static byte B(float k) => (byte)(Mathf.Clamp(Mathf.RoundToInt(k * 127.5f), 45, 254) & 0xFE);   // CityMeshes.TintByte
            public void Tint(float r, float g, float b) { matte = false; tint = new Color32(B(r), B(g), B(b), own); }
            /// <summary>Dull gray steel. The facades' metal mirrors half of what is before it: a shutter in it was sky blue by day and, tinted against
            /// that, brown by night. So it is the matte surface of the city's own doors and posts (CityMeshes.GfDark: the brick column's wall-only
            /// strip, its red taken out by the tint), as light as that goes; <paramref name="k"/> at most 1.</summary>
            public void Steel(float k) { matte = true; tint = new Color32(B(0.66f * k), B(1.46f * k), B(1.99f * k), 4 * 32); }
            /// <summary>The pattern's own tint, darker (the low bit of red is part of the surface's number: CityMeshes.TintR).</summary>
            public void Dim(float k) => tint = new Color32((byte)((Mathf.RoundToInt(tint.r * k) & 0xFE) | (tint.r & 1)), (byte)Mathf.RoundToInt(tint.g * k), (byte)Mathf.RoundToInt(tint.b * k), tint.a);
            /// <summary>Corners as (s, o, y), left foot, right foot, right top, left top as one stands before it; n: along, into, up.</summary>
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float ns, float no, float ny = 0f)
            {
                var n = new Vector3(m.along.x * ns + m.into.x * no, ny, m.along.y * ns + m.into.y * no).normalized; int k = v.Count;
                foreach (var p in new[] { a, b, c, d })
                {
                    v.Add(m.P(p.x, p.y, p.z)); nrm.Add(n); col.Add(tint);
                    uv.Add(matte ? new Vector2(Mathf.Lerp(0.475f, 0.486f, p.x / m.w), 0.775f) : new Vector2(uv0.x + (p.x + (ny > 0.9f ? 0f : p.y)) * 0.5f, uv0.y + (ny > 0.9f ? p.y : p.z - at.y) / 8f));   // (CityMeshes.GfUv: 2 m across, 8 m up)
                }
                if (Vector3.Dot(Vector3.Cross(v[k + 1] - v[k], v[k + 2] - v[k]), n) >= 0f) idx.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
                else idx.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
            }
            public void Done()
            {
                int n0 = q.n, n = n0 + v.Count;
                Grow(ref q.v, n0, n); for (int i = 0; i < v.Count; i++) q.v[n0 + i] = v[i];
                if (q.nrm != null) { Grow(ref q.nrm, n0, n); for (int i = 0; i < v.Count; i++) q.nrm[n0 + i] = nrm[i]; }
                if (q.col != null) { Grow(ref q.col, n0, n); for (int i = 0; i < v.Count; i++) q.col[n0 + i] = col[i]; }
                if (q.tan != null) { Grow(ref q.tan, n0, n); for (int i = 0; i < v.Count; i++) q.tan[n0 + i] = q.tan[like]; }
                for (int c = 0; c < 4; c++)
                {
                    if (q.uv[c] is Vector2[] u2) { Grow(ref u2, n0, n); for (int i = 0; i < v.Count; i++) u2[n0 + i] = c == 0 ? uv[i] : u2[like]; q.uv[c] = u2; }
                    else if (q.uv[c] is Vector3[] u3) { Grow(ref u3, n0, n); for (int i = 0; i < v.Count; i++) { var w = u3[like]; if (c == 0) { w.x = uv[i].x; w.y = uv[i].y; } u3[n0 + i] = w; } q.uv[c] = u3; }
                    else if (q.uv[c] is Vector4[] u4) { Grow(ref u4, n0, n); for (int i = 0; i < v.Count; i++) { var w = u4[like]; if (c == 0) { w.x = uv[i].x; w.y = uv[i].y; } u4[n0 + i] = w; } q.uv[c] = u4; }
                }
                int k0 = q.idxN[sub]; Grow(ref q.idx[sub], k0, k0 + idx.Count); for (int i = 0; i < idx.Count; i++) q.idx[sub][k0 + i] = n0 + idx[i];
                q.idxN[sub] = k0 + idx.Count; q.n = n; if (n > 65535) q.u32 = true;
            }
            static void Grow<T>(ref T[] a, int have, int want)
            {
                if (a.Length >= want) return;
                var b = ArrayPool<T>.Shared.Rent(want); Array.Copy(a, b, have); ArrayPool<T>.Shared.Return(a); a = b;
            }
        }
    }
}
