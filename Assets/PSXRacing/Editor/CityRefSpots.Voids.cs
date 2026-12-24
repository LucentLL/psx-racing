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
    /// </summary>
    public static partial class CityRefSpots
    {
        static void RaVoids(string dir, string tag)
        {
            var inv = CultureInfo.InvariantCulture; var map = CityMap.Get(); var none = new Dictionary<long, List<CityBuildings.B>>(); const float c = 0.2f; float T = CityMeshes.TileSize; int N = Mathf.RoundToInt(T / c);
            var part = RaEnv("PSX_VOID_PART", "0/1").Split('/'); int pk = int.Parse(part[0], inv), pn = int.Parse(part[1], inv); var tiles = File.ReadAllLines(RaEnv("PSX_VOID_TILES")).Where(l => l.Trim().Length > 0).Select(l => { var q = l.Split(','); return (x: int.Parse(q[0], inv), z: int.Parse(q[1], inv)); }).ToList();
            var trims = CityMeshes.ComputeTrims(map); var S = new StringBuilder(); var M = new StringBuilder(); var top = new float[N * N]; var seen = new bool[N * N]; int nv = 0, nt = 0; double m2 = 0;
            for (int ti = pk; ti < tiles.Count; ti += pn)
            {
                var (tx, tz) = tiles[ti]; var tm = CityMeshes.Build(map, trims, none, tx, tz); if (tm == null || tm.ground == null) continue; nt++;
                for (int i = 0; i < top.Length; i++) { top[i] = float.NaN; seen[i] = false; }
                float ox = tm.origin.x - tx * T, oz = tm.origin.z - tz * T;
                foreach (var m in new[] { tm.ground, tm.roads, tm.kerbs, tm.barriers, tm.structure, tm.banks, tm.water, tm.buildings })
                {
                    if (m == null) continue; var v = m.vertices;
                    for (int s = 0; s < m.subMeshCount; s++)
                    {
                        var t = m.GetTriangles(s);
                        for (int k = 0; k + 2 < t.Length; k += 3)
                        {
                            var A = v[t[k]]; var B = v[t[k + 1]]; var C = v[t[k + 2]]; float ax = (A.x + ox) / c, az = (A.z + oz) / c, bx = (B.x + ox) / c, bz = (B.z + oz) / c, cx = (C.x + ox) / c, cz = (C.z + oz) / c;
                            double den = (double)(bx - ax) * (cz - az) - (double)(cx - ax) * (bz - az); if (den >= -1e-9) continue;   // (seen from above only)
                            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ax, Mathf.Min(bx, cx)) - 0.5f)), x1 = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(ax, Mathf.Max(bx, cx)))), z0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(az, Mathf.Min(bz, cz)) - 0.5f)), z1 = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(az, Mathf.Max(bz, cz))));
                            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                                {
                                    double px = x + 0.5, pz = z + 0.5, wb = ((px - ax) * (cz - az) - (cx - ax) * (pz - az)) / den, wc = ((bx - ax) * (pz - az) - (px - ax) * (bz - az)) / den, wa = 1 - wb - wc; if (wa < -1e-4 || wb < -1e-4 || wc < -1e-4) continue;
                                    float y = (float)(wa * A.y + wb * B.y + wc * C.y) + tm.origin.y; int i = z * N + x; if (float.IsNaN(top[i]) || y > top[i]) top[i] = y;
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
                    var near = new HashSet<int>(); var rim = new List<(float x, float z, float y)>(); foreach (int i in cells) for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++) { int x = i % N + dx, z = i / N + dz; if (x < 0 || z < 0 || x >= N || z >= N) continue; int w = z * N + x; if (near.Add(w) && !float.IsNaN(top[w])) rim.Add((x + 0.5f, z + 0.5f, top[w])); }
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
                if (nt % 50 == 0) Debug.Log($"[Voids] {nt} tiles, {nv} open places, {m2:0.0} m2");
            }
            File.WriteAllText(Path.Combine(dir, $"voids_{tag}_{pk}.tsv"), S.ToString()); File.WriteAllText(Path.Combine(dir, $"voidmend_{tag}_{pk}.tsv"), M.ToString()); Debug.Log($"[Voids] {nt} tiles, {nv} open places, {m2:0.0} m2");
        }
    }
}
