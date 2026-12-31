using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE GROUND WITHOUT HAIRLINES (GROUND-143, PSX_CITY_SEAL = 1 / 0; the default: SealOn, below. It shapes baked tiles).
    //
    //  The ground is cut by many passes (lots, aprons, yards, a mouth's grade), each cell by itself. Where a cut ends on the side of a triangle
    //  that was not cut, one sheet has a corner there and the other a straight side, up to a centimetre above or below it: the gap between the two
    //  shows what is behind the ground, which is the sky. Near by it is the pale hairline across a walk at a driveway; a hundred yards off it is
    //  the white specks in the grass (their color is the horizon's, to the digit).
    //
    //  Here, at the end of the build, every OPEN side of a ground or road triangle gets the corners that lie on it. Nothing moves in plan;
    //  a side bends by no more than SealY.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool SealOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SEAL") != "0";
        public static int sealCorners, sealSides; public static long sealTicks;
        const float SealCell = 1f, SealOnM = 0.004f, SealEndM = 0.004f, SealY = 0.012f; const int SealGrid = 288, SealPad = 16;

        struct SealSide { public int bk, tri, k, a, c; }
        static readonly List<Bucket> sealBk = new List<Bucket>(64);
        static readonly Dictionary<(int, int, int), int> sealId = new Dictionary<(int, int, int), int>(65536);
        static readonly List<Vector3> sealP = new List<Vector3>(65536); static readonly List<int> sealNext = new List<int>(65536); static int[] sealHead;
        static readonly Dictionary<long, SealSide> sealEdge = new Dictionary<long, SealSide>(131072);
        static readonly Dictionary<(int, int), List<int>> sealTris = new Dictionary<(int, int), List<int>>(4096);
        static readonly List<(float f, int id)> sealOn = new List<(float, int)>(16);

        /// <summary>One number for a side, whichever way it runs. (A long's hash is its two halves crossed: two corners made one after the other give the
        /// same few hashes for thousands of sides, 7 s a tile. The product spreads them and stays one to one.)</summary>
        static long SealKey(int a, int c) => unchecked((long)((((ulong)(uint)Mathf.Min(a, c) << 32) | (uint)Mathf.Max(a, c)) * 0x9E3779B97F4A7C15UL));

        static int SealVert(Vector3 p)
        {
            var key = (Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
            // (a corner near the edge of its millimetre may have been rounded to the next one before)
            if (sealId.TryGetValue(key, out int id)) return id;
            int sx = Side(p.x * 1000f - key.Item1), sy = Side(p.y * 1000f - key.Item2), sz = Side(p.z * 1000f - key.Item3);
            if ((sx | sy | sz) != 0)
                for (int m = 1; m < 8; m++)
                {
                    int dx = (m & 1) != 0 ? sx : 0, dy = (m & 2) != 0 ? sy : 0, dz = (m & 4) != 0 ? sz : 0; if ((dx | dy | dz) == 0) continue;
                    if (sealId.TryGetValue((key.Item1 + dx, key.Item2 + dy, key.Item3 + dz), out id)) return id;
                }
            int Side(float r) => r > 0.3f ? 1 : r < -0.3f ? -1 : 0;
            id = sealP.Count; sealId[key] = id; sealP.Add(p);
            int c = Mathf.Clamp(Mathf.FloorToInt(p.z / SealCell) + SealPad, 0, SealGrid - 1) * SealGrid + Mathf.Clamp(Mathf.FloorToInt(p.x / SealCell) + SealPad, 0, SealGrid - 1);
            sealNext.Add(sealHead[c]); sealHead[c] = id; return id;
        }

        /// <summary>The tile's ground and road sheets, their open sides given every corner that lies on them.</summary>
        static void SealGround() { long c0 = System.Diagnostics.Stopwatch.GetTimestamp(); for (int round = 0; round < 2; round++) { int was = sealCorners; SealRound(); if (sealCorners == was) break; } sealTicks += System.Diagnostics.Stopwatch.GetTimestamp() - c0; }
        static void SealRound()
        {
            sealBk.Clear(); sealId.Clear(); sealP.Clear(); sealNext.Clear(); sealEdge.Clear(); sealTris.Clear();
            if (sealHead == null) sealHead = new int[SealGrid * SealGrid]; for (int i = 0; i < sealHead.Length; i++) sealHead[i] = -1;
            for (int s = 0; s < buckets.Length; s++) if (buckets[s] != null && buckets[s].t.Count > 0 && (MouthGroundSlot(s) || RoadSlot(s, out _, out _))) sealBk.Add(buckets[s]);
            // the sides that have one triangle only (a wall's side, a kerb's face, counts as closing it: it is drawn there)
            for (int b = 0; b < sealBk.Count; b++)
            {
                var bk = sealBk[b];
                for (int t = 0; t + 2 < bk.t.Count; t += 3)
                {
                    int i0 = SealVert(bk.v[bk.t[t]]), i1 = SealVert(bk.v[bk.t[t + 1]]), i2 = SealVert(bk.v[bk.t[t + 2]]); if (i0 == i1 || i1 == i2 || i0 == i2) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int a = k == 0 ? i0 : k == 1 ? i1 : i2, c = k == 0 ? i1 : k == 1 ? i2 : i0; long key = SealKey(a, c);
                        if (sealEdge.ContainsKey(key)) sealEdge[key] = new SealSide { bk = -1 }; else sealEdge[key] = new SealSide { bk = b, tri = t, k = k, a = a, c = c };
                    }
                }
            }
            foreach (var kv in sealEdge)
            {
                var S = kv.Value; if (S.bk < 0) continue; int a = Mathf.Min(S.a, S.c), c = Mathf.Max(S.a, S.c);
                if (!SealAny(sealP[a], sealP[c])) continue;
                if (!sealTris.TryGetValue((S.bk, S.tri), out var l)) sealTris[(S.bk, S.tri)] = l = new List<int>(3); l.Add(S.k);
            }
            foreach (var kv in sealTris) SealCut(sealBk[kv.Key.Item1], kv.Key.Item2, kv.Value);
            sealId.Clear(); sealP.Clear(); sealNext.Clear(); sealEdge.Clear(); sealTris.Clear(); sealBk.Clear();
        }

        static bool SealAny(Vector3 A, Vector3 B)
        {
            sealOn.Clear(); float dx = B.x - A.x, dz = B.z - A.z, L = Mathf.Sqrt(dx * dx + dz * dz); if (L < 0.05f) return false;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(A.x, B.x) - SealOnM) / SealCell) + SealPad, 0, SealGrid - 1), x1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(A.x, B.x) + SealOnM) / SealCell) + SealPad, 0, SealGrid - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(A.z, B.z) - SealOnM) / SealCell) + SealPad, 0, SealGrid - 1), z1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(A.z, B.z) + SealOnM) / SealCell) + SealPad, 0, SealGrid - 1);
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
            {
                float cx = (x - SealPad + 0.5f) * SealCell, cz = (z - SealPad + 0.5f) * SealCell; if (Mathf.Abs((cx - A.x) * dz - (cz - A.z) * dx) / L > 0.72f * SealCell + SealOnM) continue;
                for (int id = sealHead[z * SealGrid + x]; id >= 0; id = sealNext[id])
                {
                    var o = sealP[id]; float f = ((o.x - A.x) * dx + (o.z - A.z) * dz) / (L * L); if (f * L < SealEndM || (1f - f) * L < SealEndM) continue;
                    if (Mathf.Abs((o.x - A.x) * dz - (o.z - A.z) * dx) / L > SealOnM || Mathf.Abs(A.y + (B.y - A.y) * f - o.y) > SealY) continue;
                    sealOn.Add((f, id));
                }
            }
            return sealOn.Count > 0;
        }

        /// <summary>One triangle cut at the corners on its open sides: its place in the list keeps one piece, the rest go to the end.</summary>
        static void SealCut(Bucket bk, int t, List<int> sides)
        {
            sealSides += sides.Count; var ring = new List<int>(16);   // the triangle's outline, in the bucket's own vertices
            for (int k = 0; k < 3; k++)
            {
                int i = bk.t[t + k], j = bk.t[t + (k + 1) % 3]; ring.Add(i); if (!sides.Contains(k)) continue;
                SealAny(bk.v[i], bk.v[j]); sealOn.Sort((p, q) => p.f.CompareTo(q.f)); float was = -1f; float L = (bk.v[j] - bk.v[i]).magnitude;
                foreach (var (f, id) in sealOn)
                {
                    if ((f - was) * L < SealEndM) continue; was = f; int n = bk.v.Count;
                    bk.v.Add(sealP[id]); bk.uv.Add(Vector2.Lerp(bk.uv[i], bk.uv[j], f)); if (bk.col != null) bk.col.Add(Color32.Lerp(bk.col[i], bk.col[j], f)); if (bk.fac != null) bk.fac.Add(Vector4.Lerp(bk.fac[i], bk.fac[j], f));
                    ring.Add(n); sealCorners++;
                }
            }
            // ears, the best shaped first, measured in the triangle's own plane (a corner a centimetre off a side makes an upright sliver, not a piece)
            Vector3 P0 = bk.v[bk.t[t]], N = Vector3.Cross(bk.v[bk.t[t + 1]] - P0, bk.v[bk.t[t + 2]] - P0); float whole = N.magnitude; if (whole < 1e-9f) return; N /= whole;
            float Area(Vector3 a, Vector3 b, Vector3 c) => Vector3.Dot(Vector3.Cross(b - a, c - a), N);
            bool first = true;
            while (ring.Count > 3)
            {
                int at = -1; float best = 1e-6f, all = 0f; for (int i = 2; i < ring.Count; i++) all += Area(bk.v[ring[0]], bk.v[ring[i - 1]], bk.v[ring[i]]);
                if (all < 1e-5f * whole) return;
                for (int i = 0; i < ring.Count; i++)
                {
                    Vector3 a = bk.v[ring[(i + ring.Count - 1) % ring.Count]], b = bk.v[ring[i]], c = bk.v[ring[(i + 1) % ring.Count]];
                    float n = Area(a, b, c), q = n / Mathf.Max((b - a).sqrMagnitude, Mathf.Max((c - b).sqrMagnitude, (a - c).sqrMagnitude)); if (q <= best) continue;
                    // (what is left must keep an area: the corner across from the cut side takes all of it, and leaves the side as it was)
                    if (n > 0.9999f * all) continue;
                    best = q; at = i;
                }
                if (at < 0) { for (int i = 1; i + 1 < ring.Count; i++) Emit(ring[0], ring[i], ring[i + 1]); return; }
                Emit(ring[(at + ring.Count - 1) % ring.Count], ring[at], ring[(at + 1) % ring.Count]); ring.RemoveAt(at);
            }
            if (ring.Count == 3) Emit(ring[0], ring[1], ring[2]);
            void Emit(int a, int b, int c) { if (first) { bk.t[t] = a; bk.t[t + 1] = b; bk.t[t + 2] = c; first = false; } else { bk.t.Add(a); bk.t.Add(b); bk.t.Add(c); } }
        }

        // ------------------------------------------------------------------
        //  A CRACK UNDER 2 IN WIDE BETWEEN TWO SHEETS (GROUND 145, PSX_CITY_SEAMLAP=1; off: nothing). A walk's area that ends along the street's edge
        //  misses it by up to an inch where the two were cut by different passes, and 16 in of nothing shows between them (South Boulevard, beside the
        //  way in north of Magnolia). Every open side of the ground's walks, pads and asphalt is looked at: where the surface drops away right beside it and
        //  comes back within 2 in at the same height, the sheet goes on under the other bank, out of sight below its top.
        // ------------------------------------------------------------------
        public static readonly bool SeamLapOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SEAMLAP") == "1";
        public static int SeamLaps; public static float SeamLapM;
        const float SlBin = 2f, SlDeepM = 0.04f, SlBankM = 0.20f, SlPanM = 0.20f; const int SlGrid = 144, SlPad = 8;

        static void SeamLap(Vector3 org)
        {
            // every face that looks up, by place
            var F = new List<(Vector3 a, Vector3 b, Vector3 c)>(65536); var bin = new List<int>[SlGrid * SlGrid];
            int Bin(float x) => Mathf.Clamp(Mathf.FloorToInt(x / SlBin) + SlPad, 0, SlGrid - 1);
            void Face(Vector3 a, Vector3 b, Vector3 c)
            {
                var n = Vector3.Cross(b - a, c - a); if (Mathf.Abs(n.y) < 0.5f * n.magnitude || Mathf.Abs(n.y) < 1e-7f) return; int id = F.Count; F.Add((a, b, c));
                int x0 = Bin(Mathf.Min(a.x, Mathf.Min(b.x, c.x))), x1 = Bin(Mathf.Max(a.x, Mathf.Max(b.x, c.x))), z0 = Bin(Mathf.Min(a.z, Mathf.Min(b.z, c.z))), z1 = Bin(Mathf.Max(a.z, Mathf.Max(b.z, c.z)));
                for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) { var l = bin[z * SlGrid + x]; if (l == null) bin[z * SlGrid + x] = l = new List<int>(16); l.Add(id); }
            }
            void Faces(Bucket bk) { if (bk == null) return; for (int k = 0; k + 2 < bk.t.Count; k += 3) Face(bk.v[bk.t[k]], bk.v[bk.t[k + 1]], bk.v[bk.t[k + 2]]); }
            for (int s = 0; s < buckets.Length; s++) if (MouthGroundSlot(s) || RoadSlot(s, out _, out _)) Faces(buckets[s]);
            int curbs0 = F.Count; Faces(kerbBucket); Faces(structBucket); int curbs = F.Count;
            float Top(float x, float z, float yRef)
            {
                float top = float.MinValue; var l = bin[Bin(z) * SlGrid + Bin(x)]; if (l == null) return top;
                foreach (int id in l)
                {
                    var (a, b, c) = F[id]; float d = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x), w1 = ((x - a.x) * (c.z - a.z) - (z - a.z) * (c.x - a.x)) / d, w2 = ((b.x - a.x) * (z - a.z) - (b.z - a.z) * (x - a.x)) / d;
                    if (w1 < -1e-4f || w2 < -1e-4f || w1 + w2 > 1.0002f) continue; float h = a.y + w1 * (b.y - a.y) + w2 * (c.y - a.y); if (h <= top || (id >= curbs0 && id < curbs && Mathf.Abs(h - yRef) < SlPanM)) continue; top = h;   // (gutters and dressed curbs are only drawn: they lie over a crack and do not fill it)
                }
                return top;
            }
            // the open sides (as SealRound finds them), of everything but the lawn
            sealBk.Clear(); sealId.Clear(); sealP.Clear(); sealNext.Clear(); sealEdge.Clear();
            if (sealHead == null) sealHead = new int[SealGrid * SealGrid]; for (int i = 0; i < sealHead.Length; i++) sealHead[i] = -1;
            int lawnAt = -1;
            for (int s = 0; s < buckets.Length; s++) if (buckets[s] != null && buckets[s].t.Count > 0 && (MouthGroundSlot(s) || RoadSlot(s, out _, out _))) { if (s == (int)Slot.Ground) lawnAt = sealBk.Count; sealBk.Add(buckets[s]); }
            for (int b = 0; b < sealBk.Count; b++)
            {
                var bk = sealBk[b];
                for (int t = 0; t + 2 < bk.t.Count; t += 3)
                {
                    int i0 = SealVert(bk.v[bk.t[t]]), i1 = SealVert(bk.v[bk.t[t + 1]]), i2 = SealVert(bk.v[bk.t[t + 2]]); if (i0 == i1 || i1 == i2 || i0 == i2) continue;
                    // (only what looks up: a side wall, or a sliver that stands on its edge, does not close the gap in front of it)
                    { var up = Vector3.Cross(bk.v[bk.t[t + 1]] - bk.v[bk.t[t]], bk.v[bk.t[t + 2]] - bk.v[bk.t[t]]); if (Mathf.Abs(up.y) < 0.5f * up.magnitude) continue; }
                    for (int k = 0; k < 3; k++)
                    {
                        int a = k == 0 ? i0 : k == 1 ? i1 : i2, c = k == 0 ? i1 : k == 1 ? i2 : i0; long key = SealKey(a, c);
                        if (sealEdge.ContainsKey(key)) sealEdge[key] = new SealSide { bk = -1 }; else sealEdge[key] = new SealSide { bk = b, tri = t, k = k, a = a, c = c };
                    }
                }
            }
            int lapsHere = 0; float lapM = 0f;
            if (SeamLapOn) foreach (var kv in sealEdge)
            {
                var S = kv.Value; if (S.bk < 0 || S.bk == lawnAt) continue; var bk = sealBk[S.bk]; int va = bk.t[S.tri + S.k], vc = bk.t[S.tri + (S.k + 1) % 3]; Vector3 A = bk.v[va], C = bk.v[vc], O = bk.v[bk.t[S.tri + (S.k + 2) % 3]];
                float dx = C.x - A.x, dz = C.z - A.z, L = Mathf.Sqrt(dx * dx + dz * dz); if (L < 0.03f) continue; var fn = Vector3.Cross(C - A, O - A); if (Mathf.Abs(fn.y) < 0.5f * fn.magnitude) continue;
                float nx = dz / L, nz = -dx / L; if ((O.x - A.x) * nx + (O.z - A.z) * nz > 0f) { nx = -nx; nz = -nz; }   // away from its own triangle
                int m = Mathf.Max(1, Mathf.CeilToInt(L / 0.12f)); float f0 = 2f, f1 = -1f, wide = 0f, low = 0f;
                for (int i = 0; i < m; i++)
                {
                    float f = (i + 0.5f) / m, x = A.x + dx * f, z = A.z + dz * f, y = A.y + (C.y - A.y) * f; if (Top(x + nx * 0.004f, z + nz * 0.004f, y) > y - SlDeepM) continue;
                    for (int w = 1; w <= 6; w++)
                    {
                        float o = 0.004f + 0.008f * w, h = Top(x + nx * o, z + nz * o, y); if (h < y - SlDeepM) continue; if (h > y + SlBankM) break;
                        f0 = Mathf.Min(f0, (float)i / m); f1 = Mathf.Max(f1, (i + 1f) / m); wide = Mathf.Max(wide, o); low = Mathf.Max(low, y - h); break;
                    }
                }
                if (f1 < 0f) continue; f0 = Mathf.Max(0f, f0 - 0.12f / L); f1 = Mathf.Min(1f, f1 + 0.12f / L); wide += 0.03f;
                int r0 = bk.v.Count; var dn = new Vector3(nx * wide, -Mathf.Max(0f, low) - 0.008f, nz * wide);
                for (int k = 0; k < 4; k++)
                {
                    float f = k == 0 || k == 3 ? f0 : f1; bk.v.Add(Vector3.Lerp(A, C, f) + (k >= 2 ? dn : Vector3.zero)); bk.uv.Add(Vector2.Lerp(bk.uv[va], bk.uv[vc], f)); if (bk.col != null) bk.col.Add(Color32.Lerp(bk.col[va], bk.col[vc], f)); if (bk.fac != null) bk.fac.Add(Vector4.Lerp(bk.fac[va], bk.fac[vc], f));
                }
                bool upw = Vector3.Cross(bk.v[r0 + 1] - bk.v[r0], bk.v[r0 + 2] - bk.v[r0]).y > 0f;
                foreach (int k in upw ? new[] { 0, 1, 2, 0, 2, 3 } : new[] { 0, 2, 1, 0, 3, 2 }) bk.t.Add(r0 + k);
                Face(bk.v[r0], bk.v[r0 + 1], bk.v[r0 + 2]); Face(bk.v[r0], bk.v[r0 + 2], bk.v[r0 + 3]);   // (the other bank's side finds it closed)
                SeamLaps++; SeamLapM += (f1 - f0) * L; lapsHere++; lapM += (f1 - f0) * L; if (lapsHere <= 40) Debug.Log($"[SeamLap] ({A.x + dx * 0.5f * (f0 + f1) + org.x:0.00},{A.z + dz * 0.5f * (f0 + f1) + org.z:0.00}): {(f1 - f0) * L / 0.3048f:0.0} ft");
            }
            if (lapsHere > 0) Debug.Log($"[SeamLap] tile {Mathf.FloorToInt((org.x + 1f) / TileSize)}_{Mathf.FloorToInt((org.z + 1f) / TileSize)}: {lapsHere} laps, {lapM / 0.3048f:0} ft; walk joints evened {JointEven}, apart {JointApart}");
            if (EdgeFaceOn) EfClose(org, lawnAt, Top);   // (GROUND 12-31) no sidewalk ends as a sheet (CityMeshes.EdgeFace.cs)
            sealId.Clear(); sealP.Clear(); sealNext.Clear(); sealEdge.Clear(); sealBk.Clear();
        }
    }
}
