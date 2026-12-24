using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROADSALL-66 (12-23): OPEN GROUND. Everything a tile lays (ground, roads, kerbs, walls, structure, banks, water, buildings) drawn from straight above on 20 cm
    /// cells: where nothing at all lies, the player looks through the ground into the sky. The seat census knows the holes in the pavement at a junction; nobody counted those in the grass
    /// (MEDIANS found two beside a race route by eye).
    /// PSX_RA_PHASES=voids; PSX_VOID_TILES = a file of tiles "x,z" (one a line), PSX_VOID_PART=k/n a share of them. Out: voids_(tag)_(k).tsv: tile, x, y, z, m2, width, depth, cells on the tile's edge, rim's height range;
    /// voidmend_(tag)_(k).tsv: what closes it, in the mending plan's rows (tools/city/mend_plan.py).
    /// And GRASS IN THE ROAD: a piece of lawn that lies on the pavement in front of a median's nose, asphalt round at least half of it and no kerb of its own (the owner's slide 20).
    /// wedges_(tag)_(k).tsv: tile, x, y, z, m2, share of asphalt and of kerb round it, height under the asphalt; wedgemend_(tag)_(k).tsv: the asphalt over it.
    /// </summary>
    public static partial class CityRefSpots
    {
        static void RaVoids(string dir, string tag)
        {
            var inv = CultureInfo.InvariantCulture; var map = CityMap.Get(); var none = new Dictionary<long, List<CityBuildings.B>>(); const float c = 0.2f; float T = CityMeshes.TileSize; int N = Mathf.RoundToInt(T / c);
            var part = RaEnv("PSX_VOID_PART", "0/1").Split('/'); int pk = int.Parse(part[0], inv), pn = int.Parse(part[1], inv); var tiles = File.ReadAllLines(RaEnv("PSX_VOID_TILES")).Where(l => l.Trim().Length > 0).Select(l => { var q = l.Split(','); return (x: int.Parse(q[0], inv), z: int.Parse(q[1], inv)); }).ToList();
            var trims = CityMeshes.ComputeTrims(map); var S = new StringBuilder(); var M = new StringBuilder(); var top = new float[N * N]; var cls = new byte[N * N]; var seen = new bool[N * N]; int nv = 0, nt = 0, nw = 0; double m2 = 0; var WS = new StringBuilder(); var WM = new StringBuilder();
            for (int ti = pk; ti < tiles.Count; ti += pn)
            {
                var (tx, tz) = tiles[ti]; var tm = CityMeshes.Build(map, trims, none, tx, tz); if (tm == null || tm.ground == null) continue; nt++;
                for (int i = 0; i < top.Length; i++) { top[i] = float.NaN; seen[i] = false; cls[i] = 0; }
                float ox = tm.origin.x - tx * T, oz = tm.origin.z - tz * T;
                foreach (var m in new[] { tm.ground, tm.roads, tm.kerbs, tm.barriers, tm.structure, tm.banks, tm.water, tm.buildings })
                {
                    if (m == null) continue; var v = m.vertices; var slots = m == tm.ground ? tm.groundSlots : m == tm.roads ? tm.roadSlots : null;
                    for (int s = 0; s < m.subMeshCount; s++)
                    {
                        var t = m.GetTriangles(s); byte kl = 4; if (slots != null && s < slots.Length) { int sl = (int)slots[s]; if (m == tm.ground) kl = (byte)(sl == (int)CityMeshes.Slot.Ground ? 1 : 3); else if (sl >= (int)CityMeshes.Slot.RoadFirst) kl = (byte)(10 + VoidSurf(sl)); }
                        for (int k = 0; k + 2 < t.Length; k += 3)
                        {
                            var A = v[t[k]]; var B = v[t[k + 1]]; var C = v[t[k + 2]]; float ax = (A.x + ox) / c, az = (A.z + oz) / c, bx = (B.x + ox) / c, bz = (B.z + oz) / c, cx = (C.x + ox) / c, cz = (C.z + oz) / c;
                            double den = (double)(bx - ax) * (cz - az) - (double)(cx - ax) * (bz - az); if (den >= -1e-9) continue;   // (seen from above only)
                            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ax, Mathf.Min(bx, cx)) - 0.5f)), x1 = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(ax, Mathf.Max(bx, cx)))), z0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(az, Mathf.Min(bz, cz)) - 0.5f)), z1 = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(az, Mathf.Max(bz, cz))));
                            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                                {
                                    double px = x + 0.5, pz = z + 0.5, wb = ((px - ax) * (cz - az) - (cx - ax) * (pz - az)) / den, wc = ((bx - ax) * (pz - az) - (px - ax) * (bz - az)) / den, wa = 1 - wb - wc; if (wa < -1e-4 || wb < -1e-4 || wc < -1e-4) continue;
                                    float y = (float)(wa * A.y + wb * B.y + wc * C.y) + tm.origin.y; int i = z * N + x; if (float.IsNaN(top[i]) || y > top[i]) { top[i] = y; cls[i] = kl; }
                                }
                        }
                    }
                }
                var q = new Queue<int>(); var cells = new List<int>();
                for (int i0 = 0; i0 < top.Length; i0++)
                {
                    if (seen[i0] || !float.IsNaN(top[i0])) continue; cells.Clear(); q.Enqueue(i0); seen[i0] = true; double sx = 0, sz = 0; int lx = N, hx = 0, lz = N, hz = 0, edge = 0;
                    while (q.Count > 0)
                    {
                        int i = q.Dequeue(); cells.Add(i); int x = i % N, z = i / N; sx += x; sz += z; lx = Math.Min(lx, x); hx = Math.Max(hx, x); lz = Math.Min(lz, z); hz = Math.Max(hz, z); if (x == 0 || z == 0 || x == N - 1 || z == N - 1) edge++;
                        for (int d = 0; d < 4; d++) { int x2 = x + (d == 0 ? 1 : d == 1 ? -1 : 0), z2 = z + (d == 2 ? 1 : d == 3 ? -1 : 0); if (x2 < 0 || z2 < 0 || x2 >= N || z2 >= N) continue; int w = z2 * N + x2; if (seen[w] || !float.IsNaN(top[w])) continue; seen[w] = true; q.Enqueue(w); }
                    }
                    float a = cells.Count * c * c; if (a < 0.12f || hx == lx || hz == lz) continue;
                    // the rim's heights
                    var near = new HashSet<int>(); var rim = new List<(float x, float z, float y)>(); foreach (int i in a > 150f ? cells.Take(200) : cells) for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++) { int x = i % N + dx, z = i / N + dz; if (x < 0 || z < 0 || x >= N || z >= N) continue; int w = z * N + x; if (near.Add(w) && !float.IsNaN(top[w])) rim.Add((x + 0.5f, z + 0.5f, top[w])); }
                    float ym = rim.Count > 0 ? rim.Average(r => r.y) : float.NaN, lo = rim.Count > 0 ? rim.Min(r => r.y) : 0f, hi = rim.Count > 0 ? rim.Max(r => r.y) : 0f; float wx = (float)(sx / cells.Count + 0.5) * c + tx * T, wz = (float)(sz / cells.Count + 0.5) * c + tz * T; nv++; m2 += a;
                    S.Append(string.Format(inv, "{0},{1}\t{2:0.00}\t{3:0.00}\t{4:0.00}\t{5:0.00}\t{6:0.0}\t{7:0.0}\t{8}\t{9:0.00}\n", tx, tz, wx, ym, wz, a, (hx - lx + 1) * c, (hz - lz + 1) * c, edge, hi - lo));
                    if (rim.Count < 6 || a > 150f || hi - lo > 1.5f) continue;   // (over that it is no crack in the lawn: listed, not closed)
                    if (rim.Count > 400) { int st = rim.Count / 400 + 1; rim = rim.Where((_, i) => i % st == 0).ToList(); }
                    var hy = new Dictionary<int, float>(); float Y(int i, int j)   // (corner i, j of the cells: the rim's heights by distance, and 8 mm under everything that touches it)
                    {
                        int key = j * (N + 1) + i; if (hy.TryGetValue(key, out float y)) return y; double wy = 0, ws = 0; foreach (var r in rim) { double d2 = (r.x - i) * (double)(r.x - i) + (r.z - j) * (double)(r.z - j) + 0.02, w = 1.0 / (d2 * d2); wy += w * r.y; ws += w; } y = (float)(wy / ws) - 0.010f;
                        for (int dz = -1; dz <= 0; dz++) for (int dx = -1; dx <= 0; dx++) { int x = i + dx, z = j + dz; if (x < 0 || z < 0 || x >= N || z >= N) continue; float g = top[z * N + x]; if (!float.IsNaN(g)) y = Mathf.Min(y, g - 0.008f); } hy[key] = y; return y;
                    }
                    int step = a > 20f ? 4 : 2; var tri = new List<Vector3>(); var done = new HashSet<int>();
                    foreach (int i in near) { int bx = (i % N) / step * step, bz = (i / N) / step * step; if (!done.Add(bz * N + bx)) continue; int ex = Math.Min(N, bx + step), ez = Math.Min(N, bz + step); Vector3 P(int x, int z) => new Vector3(x * c + tx * T, Y(x, z), z * c + tz * T); var A = P(bx, bz); var B = P(ex, bz); var C = P(ex, ez); var D = P(bx, ez); tri.Add(A); tri.Add(C); tri.Add(B); tri.Add(A); tri.Add(D); tri.Add(C); }
                    double cx0 = Math.Round(tri.Average(p => (double)p.x), 3), cy0 = Math.Round(tri.Average(p => (double)p.y), 3), cz0 = Math.Round(tri.Average(p => (double)p.z), 3);
                    M.Append(string.Format(inv, "v{0}_{1}\tV\t0\t{2:0.000}\t{3:0.000}\t{4:0.000}\t{5:0.00}\t", tx, tz, cx0, cy0, cz0, a)); foreach (var p in tri) M.Append(string.Format(inv, "{0:0},{1:0},{2:0} ", (p.x - cx0) * 1000.0, (p.y - cy0) * 1000.0, (p.z - cz0) * 1000.0)); M.Append('\n');
                }
                nw += VoidWedges(tx, tz, T, c, N, top, cls, WS, WM);
                if (nt % 25 == 0) { File.WriteAllText(Path.Combine(dir, $"voids_{tag}_{pk}.tsv"), S.ToString()); File.WriteAllText(Path.Combine(dir, $"voidmend_{tag}_{pk}.tsv"), M.ToString()); File.WriteAllText(Path.Combine(dir, $"wedges_{tag}_{pk}.tsv"), WS.ToString()); File.WriteAllText(Path.Combine(dir, $"wedgemend_{tag}_{pk}.tsv"), WM.ToString()); }
                if (nt % 25 == 0) Debug.Log($"[Voids] {nt} tiles, {nv} open places, {m2:0.0} m2, {nw} pieces of grass in the road");
            }
            File.WriteAllText(Path.Combine(dir, $"voids_{tag}_{pk}.tsv"), S.ToString()); File.WriteAllText(Path.Combine(dir, $"voidmend_{tag}_{pk}.tsv"), M.ToString()); File.WriteAllText(Path.Combine(dir, $"wedges_{tag}_{pk}.tsv"), WS.ToString()); File.WriteAllText(Path.Combine(dir, $"wedgemend_{tag}_{pk}.tsv"), WM.ToString());
            Debug.Log($"[Voids] {nt} tiles, {nv} open places, {m2:0.0} m2, {nw} pieces of grass in the road");
        }
        static int VoidSurf(int slot) { for (int p = 0; p <= RoadProfiles.ProfileCount; p++) { int b = (int)CityMeshes.SlotOf(p, 0); if (slot >= b && slot < b + CityMeshes.SurfaceCount) return slot - b; } return 0; }
        static int VoidWedges(int tx, int tz, float T, float c, int N, float[] top, byte[] cls, StringBuilder S, StringBuilder M)
        {
            var inv = CultureInfo.InvariantCulture; int n = 0; var core = new bool[N * N]; var seen = new bool[N * N]; var q = new Queue<int>(); var cells = new List<int>();
            for (int z = 1; z < N - 1; z++) for (int x = 1; x < N - 1; x++) { int i = z * N + x; core[i] = cls[i] == 1 && cls[i - 1] == 1 && cls[i + 1] == 1 && cls[i - N] == 1 && cls[i + N] == 1; }
            for (int i0 = 0; i0 < core.Length; i0++)
            {
                if (!core[i0] || seen[i0]) continue; cells.Clear(); q.Enqueue(i0); seen[i0] = true;
                while (q.Count > 0) { int i = q.Dequeue(); if (cells.Count < 2000) cells.Add(i); foreach (int w in new[] { i - 1, i + 1, i - N, i + N }) if (core[w] && !seen[w]) { seen[w] = true; q.Enqueue(w); } }
                if (cells.Count >= 1000) continue;   // (40 m2 and more is a lawn)
                var full = new HashSet<int>(cells); for (int go = 0; go < 4; go++) foreach (int i in full.ToArray()) foreach (int w in new[] { i - 1, i + 1, i - N, i + N }) if (w >= 0 && w < cls.Length && cls[w] == 1) full.Add(w);   // (out into its points)
                int road = 0, curb = 0, other = 0; var surf = new int[4]; foreach (int i in full) foreach (int w in new[] { i - 1, i + 1, i - N, i + N }) { if (w < 0 || w >= cls.Length || full.Contains(w)) continue; if (cls[w] >= 10) { road++; surf[cls[w] - 10]++; } else if (cls[w] >= 3) curb++; else other++; }
                int all = road + curb + other; if (all == 0 || road < 0.5f * all || other > 0.2f * all) continue; float a = full.Count * c * c;
                var rim = new List<(float x, float z, float y)>(); var area = new HashSet<int>(); foreach (int i in full) for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++) { int x = i % N + dx, z = i / N + dz; if (x < 0 || z < 0 || x >= N || z >= N) continue; int w = z * N + x; if (area.Add(w) && cls[w] >= 10) rim.Add((x + 0.5f, z + 0.5f, top[w])); }
                if (rim.Count < 4) continue; float ym = rim.Average(r => r.y), gm = full.Average(i => top[i]); double sx = full.Average(i => (double)(i % N) + 0.5) * c + tx * T, sz = full.Average(i => (double)(i / N) + 0.5) * c + tz * T; n++;
                S.Append(string.Format(inv, "{0},{1}\t{2:0.00}\t{3:0.00}\t{4:0.00}\t{5:0.00}\t{6:0.00}\t{7:0.00}\t{8:0.000}\n", tx, tz, sx, ym, sz, a, road / (float)all, curb / (float)all, ym - gm));
                if (a > 16f) continue; var hy = new Dictionary<int, float>(); float Y(int i, int j)   // (the asphalt round it carried on over the lawn; under the asphalt that is there, over the grass)
                {
                    int key = j * (N + 1) + i; if (hy.TryGetValue(key, out float y)) return y; double wy = 0, ws = 0; foreach (var r in rim) { double d2 = (r.x - i) * (double)(r.x - i) + (r.z - j) * (double)(r.z - j) + 0.02, w = 1.0 / (d2 * d2); wy += w * r.y; ws += w; } y = (float)(wy / ws) - 0.008f; float g = float.NaN;
                    for (int dz = -1; dz <= 0; dz++) for (int dx = -1; dx <= 0; dx++) { int x = i + dx, z = j + dz; if (x < 0 || z < 0 || x >= N || z >= N) continue; int w = z * N + x; if (cls[w] >= 10) y = Mathf.Min(y, top[w] - 0.006f); else if (cls[w] == 1 && (float.IsNaN(g) || top[w] > g)) g = top[w]; }
                    if (!float.IsNaN(g) && y < g + 0.012f) y = g + 0.012f; hy[key] = y; return y;
                }
                var tri = new List<Vector3>(); foreach (int i in area) { if (cls[i] != 1 && cls[i] < 10 && !full.Contains(i - 1 < 0 ? i : i - 1) && !full.Contains(i + 1 >= cls.Length ? i : i + 1) && !full.Contains(i - N < 0 ? i : i - N) && !full.Contains(i + N >= cls.Length ? i : i + N)) continue; int bx = i % N, bz = i / N; Vector3 P(int x, int z) => new Vector3(x * c + tx * T, Y(x, z), z * c + tz * T); var A = P(bx, bz); var B = P(bx + 1, bz); var C = P(bx + 1, bz + 1); var D = P(bx, bz + 1); tri.Add(A); tri.Add(C); tri.Add(B); tri.Add(A); tri.Add(D); tri.Add(C); }
                double cx0 = Math.Round(tri.Average(p => (double)p.x), 3), cy0 = Math.Round(tri.Average(p => (double)p.y), 3), cz0 = Math.Round(tri.Average(p => (double)p.z), 3); int sb = 0; for (int k = 1; k < 4; k++) if (surf[k] > surf[sb]) sb = k;
                M.Append(string.Format(inv, "w{0}_{1}\tH\t{7}\t{2:0.000}\t{3:0.000}\t{4:0.000}\t{5:0.00}\t", tx, tz, cx0, cy0, cz0, a, 0, sb)); foreach (var p in tri) M.Append(string.Format(inv, "{0:0},{1:0},{2:0} ", (p.x - cx0) * 1000.0, (p.y - cy0) * 1000.0, (p.z - cz0) * 1000.0)); M.Append('\n');
            }
            return n;
        }
    }
}
