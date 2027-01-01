using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing
{
    /// <summary>
    /// WHAT IS WRONG IN THE BAKED CITY AND CAN BE PUT RIGHT WHILE A TILE IS READ (cityfix-1231, the owner's slides of 12-31). It stands
    /// outside Scripts/City on purpose: the 39,140 baked tiles are good for one number made of the files there, and a new bake takes a
    /// night. The hook is CityTileCache.Edit: on the tile's worker, after its arrays are read and before a mesh is made, so nothing is
    /// drawn, collided with or knocked over in the wrong place first.
    ///
    ///   THE STREET FURNITURE (slide 16: two trash cans inside each other on the median of West Trade Street, benches that float).
    ///   Both halves of a divided street furnished the same median, at the road's height plus a curb. The 57 pieces that stand on a
    ///   median are left out (<see cref="OnMedians"/>; each is looked for by its kind and its place, and one that is not there is left
    ///   alone and logged). Every other bench, bin, planter and statue gets its feet on the ground that is drawn under it.
    ///
    ///   THE PARKING DECKS' ENTRANCES (slide 17: cars in the air with no floor, a yellow beam across the picture). An entrance starts at
    ///   the street, and what one sees past its sides is the deck's lowest storey: up to 7 m higher. Now that storey begins at the
    ///   entrance's own inner end (PSXDeckRoom draws plain wall below it), and the clearance bar hangs right under the lintel.
    ///
    /// A new bake with the causes cured finds nothing to do here. PSX_TILEFIX=0: the tiles as they were baked.
    /// </summary>
    public static partial class CityTileFixes
    {
        public const string Env = "PSX_TILEFIX";
        public static bool On = Environment.GetEnvironmentVariable(Env) != "0";

        /// <summary>For the log and the checks: pieces left out, set on the ground (and the most one moved, m), rows of the list that
        /// were not in their tile, entrances given a floor, the longest tile, ms.</summary>
        public static int Removed, Settled, NotFound, Entrances;
        public static float MostMoved; public static double WorstMs;
        static readonly object said = new object();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Arm()
        {
            CityTileCache.Edit -= Hook; if (On) CityTileCache.Edit += Hook;
        }

        // tile x, tile z, kind (0 bench, 1 bin, 2 planter), x, y, z in the city's metres. From the check of every piece against the roads
        // on both sides of it (MEDIANS, 12-31); all 57 found in the tiles of 12-26.
        static readonly float[] OnMedians =
        {
            // West Trade Street
            -13, 21, 0, -3077.58f, 113.71f, 5513.95f,  -13, 21, 1, -3078.74f, 113.71f, 5514.98f,  -13, 21, 2, -3092.69f, 112.94f, 5527.17f,
            -13, 21, 0, -3107.92f, 112.13f, 5540.37f,  -13, 21, 1, -3109.09f, 112.13f, 5541.38f,  -13, 21, 2, -3118.31f, 111.46f, 5547.43f,
            -13, 21, 0, -3103.57f, 112.32f, 5533.54f,  -13, 21, 1, -3102.42f, 112.32f, 5532.50f,  -13, 21, 2, -3088.87f, 113.14f, 5519.65f,
            -13, 21, 0, -3073.96f, 113.93f, 5505.98f,  -13, 21, 1, -3072.81f, 113.93f, 5504.95f,
            // West Trade Street
            -12, 20, 2, -2816.23f, 122.08f, 5270.86f,  -12, 20, 0, -2826.00f, 121.88f, 5282.99f,  -12, 20, 1, -2827.11f, 121.88f, 5284.07f,
            -12, 20, 2, -2840.82f, 121.77f, 5297.15f,
            // West Trade Street
            -12, 21, 2, -3062.56f, 114.46f, 5500.52f,  -12, 21, 0, -2982.55f, 117.82f, 5427.90f,  -12, 21, 1, -2983.69f, 117.82f, 5428.94f,
            -12, 21, 2, -2997.46f, 117.24f, 5441.46f,  -12, 21, 0, -3012.38f, 116.67f, 5455.01f,  -12, 21, 1, -3013.53f, 116.67f, 5456.06f,
            -12, 21, 2, -3009.07f, 116.78f, 5447.30f,  -12, 21, 0, -2993.65f, 117.39f, 5433.39f,  -12, 21, 1, -2992.51f, 117.39f, 5432.34f,
            // West Trade Street
            -11, 19, 2, -2631.77f, 130.09f, 5077.83f,  -11, 19, 0, -2618.46f, 131.14f, 5064.05f,  -11, 19, 1, -2617.39f, 131.14f, 5062.94f,
            -11, 19, 2, -2605.17f, 131.59f, 5050.26f,  -11, 19, 0, -2591.88f, 131.91f, 5036.48f,  -11, 19, 1, -2590.80f, 131.91f, 5035.36f,
            -11, 19, 2, -2594.75f, 131.75f, 5041.66f,
            // West Trade Street
            -11, 20, 0, -2801.77f, 122.27f, 5257.11f,  -11, 20, 1, -2800.68f, 122.27f, 5256.02f,  -11, 20, 2, -2811.41f, 121.98f, 5268.59f,
            -11, 20, 0, -2713.55f, 126.39f, 5166.42f,  -11, 20, 1, -2712.48f, 126.39f, 5165.31f,  -11, 20, 2, -2699.93f, 127.50f, 5151.90f,
            -11, 20, 0, -2685.81f, 128.49f, 5137.87f,  -11, 20, 1, -2684.74f, 128.49f, 5136.75f,  -11, 20, 2, -2763.99f, 123.36f, 5219.58f,
            -11, 20, 2, -2777.19f, 122.81f, 5233.35f,  -11, 20, 0, -2790.49f, 122.39f, 5247.22f,  -11, 20, 1, -2791.56f, 122.39f, 5248.33f,
            -11, 20, 2, -2788.18f, 122.57f, 5243.91f,  -11, 20, 0, -2774.80f, 122.98f, 5230.77f,  -11, 20, 1, -2773.72f, 122.98f, 5229.66f,
            -11, 20, 2, -2698.34f, 127.61f, 5150.44f,  -11, 20, 0, -2711.32f, 126.55f, 5164.05f,  -11, 20, 1, -2712.39f, 126.55f, 5165.17f,
            // East Trade Street
            -9, 17, 2, -2116.93f, 123.23f, 4538.66f,  -9, 17, 0, -2104.59f, 122.83f, 4526.00f,  -9, 17, 1, -2103.51f, 122.83f, 4524.89f,
            -9, 17, 2, -2130.36f, 123.99f, 4551.74f,  -9, 17, 2, -2072.84f, 122.27f, 4492.94f,  -9, 17, 0, -2061.65f, 122.29f, 4481.29f,
            -9, 17, 1, -2062.72f, 122.29f, 4482.40f,  -9, 17, 2, -2076.51f, 122.33f, 4496.53f,
        };
        // the same house twice: a second mailbox inside the first (kind 37)
        static readonly float[] Twins = { -52, 24, 37, -13199.70f, 107.19f, 6335.23f, 65, 50, 37, 16823.01f, 81.45f, 13043.75f };

        static void Hook(CityTileCache.Decoded d)
        {
            if (!On || d == null || d.error != null || d.tm == null) return;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try { Furniture(d); Decks(d); }
            catch (Exception e) { Debug.LogWarning($"[CityTileFixes] tile {d.tx},{d.tz} stays as it was baked: {e.GetType().Name}: {e.Message}"); }
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            lock (said) if (ms > WorstMs) WorstMs = ms;
        }

        // ---- the street furniture -----------------------------------------------------------------------------------
        const byte Statue0 = 6, Statue1 = 9;
        static bool Stands(byte kind) => kind <= CityPropKit.PlanterHotel || kind >= Statue0 && kind <= Statue1;
        /// <summary>Half the footprint along the piece and across it, m.</summary>
        static Vector2 Foot(byte kind) => kind == CityPropKit.Bench ? new Vector2(0.76f, 0.21f) : kind == CityPropKit.Bin ? new Vector2(0.24f, 0.24f)
            : kind == CityPropKit.PlanterSquare ? new Vector2(0.52f, 0.52f) : kind == CityPropKit.PlanterHotel ? new Vector2(0.45f, 0.45f) : new Vector2(0.8f, 0.8f);

        static void Furniture(CityTileCache.Decoded d)
        {
            var props = d.tm.props; if (props == null || props.Count == 0) return;
            var o = d.tm.origin;
            int gone = Out(d, props, o, OnMedians) + Out(d, props, o, Twins);
            int set = 0; float most = 0f;
            List<int> mine = null;
            for (int i = 0; i < props.Count; i++) if (Stands(props[i].kind)) (mine ??= new List<int>()).Add(i);
            if (mine != null)
            {
                var near = Under(d, props, mine);
                for (int k = 0; k < mine.Count; k++)
                {
                    var p = props[mine[k]]; if (!FloorOf(p, near[k], out float y)) continue;
                    float dy = y - p.pos.y; if (Mathf.Abs(dy) < 0.01f) continue;
                    var from = p.pos; p.pos.y = y; props[mine[k]] = p; set++; most = Mathf.Max(most, Mathf.Abs(dy));
                    Leaves(d, p.kind, from, p.yaw, dy, false);
                }
            }
            if (gone + set == 0) return;
            Interlocked.Add(ref Removed, gone); Interlocked.Add(ref Settled, set);
            lock (said) if (most > MostMoved) MostMoved = most;
        }

        /// <summary>The list's pieces of this tile, taken out.</summary>
        static int Out(CityTileCache.Decoded d, List<CityPropKit.Placement> props, Vector3 o, float[] list)
        {
            int n = 0;
            for (int r = 0; r + 5 < list.Length; r += 6)
            {
                if ((int)list[r] != d.tx || (int)list[r + 1] != d.tz) continue;
                byte kind = (byte)list[r + 2]; var at = new Vector3(list[r + 3] - o.x, list[r + 4] - o.y, list[r + 5] - o.z);
                int hit = -1; float best = 0.05f * 0.05f;   // (5 cm: the nearest twins stand 3.7 cm and 8.5 cm apart, the list is good to 1)
                for (int i = 0; i < props.Count; i++)
                {
                    if (props[i].kind != kind) continue;
                    float q = (props[i].pos - at).sqrMagnitude; if (q < best) { best = q; hit = i; }
                }
                if (hit < 0)
                {
                    Interlocked.Increment(ref NotFound);
                    Debug.Log($"[CityTileFixes] tile {d.tx},{d.tz}: no piece of kind {kind} at ({list[r + 3]:0.00}, {list[r + 5]:0.00}): left alone");
                    continue;
                }
                var p = props[hit]; props.RemoveAt(hit); n++;
                Leaves(d, kind, p.pos, p.yaw, 0f, true);
            }
            return n;
        }

        /// <summary>The shrub in a planter is no part of the kit's piece: a block of leaves in the walls' mesh, and in their collider.
        /// It moves with its pot, or goes with it.</summary>
        static void Leaves(CityTileCache.Decoded d, byte kind, Vector3 foot, float yaw, float dy, bool gone)
        {
            float half, lo, hi;
            if (kind == CityPropKit.PlanterSquare) { half = 0.50f; lo = 0.49f; hi = 1.00f; }
            else if (kind == CityPropKit.PlanterHotel) { half = 0.36f; lo = 0.95f; hi = 1.55f; }
            else return;
            var f = Front(yaw); var a = new Vector2(f.y, -f.x);
            for (int m = 6; m <= 7; m++)
            {
                var q = d.meshes[m]; if (q == null) continue;
                bool[] hit = null;
                for (int i = 0; i < q.n; i++)
                {
                    var v = q.v[i]; float x = v.x - foot.x, z = v.z - foot.z, y = v.y - foot.y;
                    if (x * x + z * z > 0.55f || Mathf.Abs(y - lo) > 0.015f && Mathf.Abs(y - hi) > 0.015f) continue;
                    if (Mathf.Abs(Mathf.Abs(x * a.x + z * a.y) - half) > 0.015f || Mathf.Abs(Mathf.Abs(x * f.x + z * f.y) - half) > 0.015f) continue;
                    if (gone) (hit ??= new bool[q.n])[i] = true;
                    else { v.y += dy; q.v[i] = v; }
                }
                if (hit != null) Cut(q, hit);
            }
        }

        /// <summary>The triangles whose three corners are all marked, taken out of the mesh.</summary>
        static void Cut(CityTileCache.MeshArrays q, bool[] hit)
        {
            for (int s = 0; s < q.subs; s++)
            {
                var I = q.idx[s]; int n = q.idxN[s], w = 0;
                for (int k = 0; k + 2 < n; k += 3)
                {
                    if (hit[I[k]] && hit[I[k + 1]] && hit[I[k + 2]]) continue;
                    if (w != k) { I[w] = I[k]; I[w + 1] = I[k + 1]; I[w + 2] = I[k + 2]; }
                    w += 3;
                }
                q.idxN[s] = w;
            }
        }

        /// <summary>The way a piece faces (Placement.yaw: degrees about +Y from +Z), as x, z.</summary>
        static Vector2 Front(float yaw) { float r = yaw * Mathf.Deg2Rad; return new Vector2(Mathf.Sin(r), Mathf.Cos(r)); }

        /// <summary>What lies under each piece: the upward triangles of the ground and the roads that come within reach of it.</summary>
        static List<Vector3>[] Under(CityTileCache.Decoded d, List<CityPropKit.Placement> props, List<int> mine)
        {
            const float R = 1.2f;
            var l = new List<Vector3>[mine.Count]; for (int k = 0; k < l.Length; k++) l[k] = new List<Vector3>();
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (int i in mine) { var p = props[i].pos; x0 = Mathf.Min(x0, p.x - R); x1 = Mathf.Max(x1, p.x + R); z0 = Mathf.Min(z0, p.z - R); z1 = Mathf.Max(z1, p.z + R); }
            for (int m = 0; m <= 1; m++)
            {
                var q = d.meshes[m]; if (q == null) continue;
                var slots = m == 0 ? d.tm.groundSlots : d.tm.roadSlots;
                for (int s = 0; s < q.subs; s++)
                {
                    if (slots != null && s < slots.Length && slots[s] == CityMeshes.Slot.Water) continue;
                    var I = q.idx[s]; int n = q.idxN[s];
                    for (int t = 0; t + 2 < n; t += 3)
                    {
                        Vector3 a = q.v[I[t]], b = q.v[I[t + 1]], c = q.v[I[t + 2]];
                        float ax = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), bx = Mathf.Max(a.x, Mathf.Max(b.x, c.x)); if (bx < x0 || ax > x1) continue;
                        float az = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), bz = Mathf.Max(a.z, Mathf.Max(b.z, c.z)); if (bz < z0 || az > z1) continue;
                        if ((b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z) > -1e-5f) continue;   // (upward faces)
                        for (int k = 0; k < l.Length; k++)
                        {
                            var p = props[mine[k]].pos; if (bx < p.x - R || ax > p.x + R || bz < p.z - R || az > p.z + R) continue;
                            l[k].Add(a); l[k].Add(b); l[k].Add(c);
                        }
                    }
                }
            }
            return l;
        }

        static bool HeightAt(List<Vector3> t, float x, float z, float lo, float hi, out float y)
        {
            y = float.MinValue;
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector3 a = t[i], b = t[i + 1], c = t[i + 2]; float det = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
                float u = ((x - a.x) * (c.z - a.z) - (c.x - a.x) * (z - a.z)) / det, v = ((b.x - a.x) * (z - a.z) - (x - a.x) * (b.z - a.z)) / det;
                if (u < -1e-3f || v < -1e-3f || u + v > 1.001f) continue;
                float h = a.y + u * (b.y - a.y) + v * (c.y - a.y); if (h > y && h >= lo && h <= hi) y = h;
            }
            return y > float.MinValue;
        }

        /// <summary>Where the piece's feet belong: the lowest ground under its four corners and its middle, so that on a slope no foot hangs
        /// (a corner over the curb's edge does not count). False: nothing is drawn under it.</summary>
        static bool FloorOf(in CityPropKit.Placement p, List<Vector3> near, out float y)
        {
            const float Down = 1.3f, Up = 0.6f, Step = 0.11f;
            y = 0f; if (!HeightAt(near, p.pos.x, p.pos.z, p.pos.y - Down, p.pos.y + Up, out float mid)) return false;
            y = mid; var f = Front(p.yaw); var a = new Vector2(f.y, -f.x); var h = Foot(p.kind);
            for (int c = 0; c < 4; c++)
            {
                float s = (c & 1) == 0 ? -h.x : h.x, t = (c & 2) == 0 ? -h.y : h.y;
                if (HeightAt(near, p.pos.x + a.x * s + f.x * t, p.pos.z + a.y * s + f.y * t, mid - Step, mid + Step, out float q) && q < y) y = q;
            }
            return true;
        }

        // ---- the parking decks' entrances ---------------------------------------------------------------------------
        const float DoorW = 7.2f;                // CityMeshes.GroundFloors.cs DeckDoorW
        const int Room = 0, Inside = 2;          // PSXDeckRoom.shader: the room behind an opening, a face inside the entrance

        static void Decks(CityTileCache.Decoded d)
        {
            var q = d.meshes[6]; var slots = d.tm.buildingSlots; if (q == null || slots == null) return;
            int sub = -1; for (int s = 0; s < slots.Length && s < q.subs; s++) if (slots[s] == CityMeshes.Slot.DeckRoom) sub = s;
            if (sub < 0 || q.idxN[sub] == 0 || q.col == null || q.nrm == null || !(q.uv[1] is Vector4[] plan)) return;
            var I = q.idx[sub]; int n = q.idxN[sub];
            var used = new bool[q.n]; for (int k = 0; k < n; k++) used[I[k]] = true;
            var floors = new List<int>();
            for (int i = 0; i < q.n; i++) if (used[i] && q.col[i].a == Inside && q.nrm[i].y > 0.5f) floors.Add(i);
            int made = 0; List<(int[], HashSet<int>, Mouth)> shut = null;
            for (int g = 0; g + 3 < floors.Count; g += 4)
            {
                // (CityMeshes.DfMouth writes it: the street's edge left and right, then the inner end right and left)
                int i0 = floors[g]; if (floors[g + 3] != i0 + 3) continue;
                Vector3 a = q.v[i0], b = q.v[i0 + 1], c = q.v[i0 + 2];
                var along = new Vector2(b.x - a.x, b.z - a.z); var into = new Vector2(c.x - b.x, c.z - b.z); float w = along.magnitude, deep = into.magnitude;
                if (Mathf.Abs(w - DoorW) > 0.1f || deep < 0.9f) { if (SeenGate != null && Mathf.Abs(w - DoorW) <= 0.1f) SeenGate(d.tx, d.tz, d.tm.origin + (a + b) * 0.5f, new Vector3(-into.x, 0f, -into.y) / Mathf.Max(deep, 0.01f), 0f, deep, "not deep"); continue; }
                along /= w; into /= deep;
                float street = a.y, end = c.y, head = float.MinValue;
                bool In(Vector3 v) { float s = (v.x - a.x) * along.x + (v.z - a.z) * along.y, o = (v.x - a.x) * into.x + (v.z - a.z) * into.y; return s > -0.03f && s < w + 0.03f && o > -0.03f && o < deep + 0.03f && v.y > street - 12f && v.y < street + 9f; }
                for (int i = 0; i < q.n; i++) if (used[i] && q.col[i].a == Inside && q.nrm[i].y < -0.5f && In(q.v[i])) head = Mathf.Max(head, q.v[i].y);
                if (head < street + 1.5f) { SeenGate?.Invoke(d.tx, d.tz, d.tm.origin + (a + b) * 0.5f, new Vector3(-into.x, 0f, -into.y), head - street, deep, "no head"); continue; }
                var take = new HashSet<int>();
                for (int k = 0; k + 2 < n; k += 3)
                {
                    int x = I[k], y = I[k + 1], z = I[k + 2]; int kind = q.col[x].a; if (kind != Room && kind != Inside) continue;
                    if (!In(q.v[x]) || !In(q.v[y]) || !In(q.v[z]) || Mathf.Max(q.v[x].y, Mathf.Max(q.v[y].y, q.v[z].y)) > head + 0.05f) continue;
                    take.Add(x); take.Add(y); take.Add(z);
                }
                // the storey one looks into begins at the entrance's inner end
                foreach (int i in take) { var p = plan[i]; p.x = (q.v[i].y - end) / (2.5f + q.col[i].r / 255f * 1.5f); plan[i] = p; }
                // the clearance bar: from 7 ft over the street to right under the lintel
                float was = Mathf.Min(street + 2.15f, head - 0.25f), up = head - 0.25f - was;
                if (up > 0.01f)
                    for (int i = 0; i < q.n; i++)
                    {
                        var v = q.v[i]; if (used[i] || Mathf.Abs(v.y - was) > 0.01f && Mathf.Abs(v.y - was - 0.14f) > 0.01f) continue;
                        float s = (v.x - a.x) * along.x + (v.z - a.z) * along.y, o = (v.x - a.x) * into.x + (v.z - a.z) * into.y;
                        if (Mathf.Min(Mathf.Abs(s - 0.5f), Mathf.Abs(s - w + 0.5f)) > 0.02f || o < -0.24f || o > -0.08f) continue;
                        v.y += up; q.v[i] = v;
                    }
                made++;
                if (Gates) { shut ??= new List<(int[], HashSet<int>, Mouth)>(); shut.Add((new[] { i0, i0 + 1, i0 + 2, i0 + 3 }, take, new Mouth { a = a, along = along, into = into, w = w, deep = deep, street = street, head = head })); }
                else SeenGate?.Invoke(d.tx, d.tz, d.tm.origin + (a + b) * 0.5f, new Vector3(-into.x, 0f, -into.y), head - street, deep, "open");
            }
            // (light-1231, CityTileFixes.Gates.cs) one cannot drive in here: they are shut - once all have been read, for a shutter's corners make the arrays grow
            if (shut != null) foreach (var (floor, inside, m) in shut)
            {
                bool done = ShutGate(d, q, sub, floor, inside, m);
                if (done) Interlocked.Increment(ref Shut);
                else { Interlocked.Increment(ref NotShut); Debug.LogWarning(FormattableString.Invariant($"[CityTileFixes] tile {d.tx},{d.tz}: an entrance at {m.a.x + d.tm.origin.x:0},{m.a.z + d.tm.origin.z:0} stays open: no clearance bar found")); }
                SeenGate?.Invoke(d.tx, d.tz, d.tm.origin + m.a + new Vector3(m.along.x, 0f, m.along.y) * (m.w * 0.5f), new Vector3(-m.into.x, 0f, -m.into.y), m.head - m.street, m.deep, done ? "shut" : "open");
            }
            if (made > 0) Interlocked.Add(ref Entrances, made);
        }
    }
}
