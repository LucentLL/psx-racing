using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>(MEDIANS-1225, the owner's slide 20: "grass appearing in road") The same count on FINISHED tiles, by what lies on top and how high: round every signalised junction a square of
    /// 90 m in 20 cm cells; a piece of the ground mesh shut in by pavement on all sides whose middle does not stand over the asphalt round it is a hole (an island with a kerb stands 15 cm over it).
    /// PSX_HR_TILES (the folder; several with ; between, the first that has the tile), PSX_HC_DIR, PSX_HC_TAG, PSX_HC_PART=k/n, PSX_HC_NEAR=x,z,r, PSX_HC_SIG=0 (every junction of three arms) -> real_TAG[_kofn].tsv.</summary>
    public static partial class CityRefSpots
    {
        sealed class HrTile { public Vector3[] v; public int[] t; public byte[] k; public byte[] s; }
        static HrTile HrRead(string dir, int tx, int tz)
        {
            foreach (var d in dir.Split(';')) if (File.Exists(CityTileCache.PathOf(d, tx, tz))) { dir = d; goto Found; } return null; Found: var a = CityTileCache.Apply(CityTileCache.Read(dir, tx, tz, false)); if (a == null) return null; var o = a.origin; var V = new List<Vector3>(); var I = new List<int>(); var K = new List<byte>(); var S = new List<byte>(); byte k = 0;
            foreach (var m in new[] { a.ground, a.roads, a.kerbs, a.barriers, a.banks })
            {
                if (m != null) { var sl = k == 0 ? a.groundSlots : k == 1 ? a.roadSlots : null; int b = V.Count; foreach (var p in m.vertices) V.Add(p + o); for (int s = 0; s < m.subMeshCount; s++) { var ix = m.GetTriangles(s); for (int i = 0; i + 2 < ix.Length; i += 3) { Vector3 p = V[b + ix[i]], q = V[b + ix[i + 1]], r = V[b + ix[i + 2]]; if (Vector3.Cross(q - p, r - p).normalized.y < 0.2f) continue; I.Add(b + ix[i]); I.Add(b + ix[i + 1]); I.Add(b + ix[i + 2]); K.Add(k); S.Add((byte)Mathf.Min(255, sl != null && s < sl.Length ? (int)sl[s] : 255)); } } }
                k++;
            }
            foreach (var m in new[] { a.ground, a.roads, a.barriers, a.kerbs, a.water, a.banks, a.buildings, a.buildingCollider, a.lampPosts }) if (m != null) UnityEngine.Object.DestroyImmediate(m);
            return new HrTile { v = V.ToArray(), t = I.ToArray(), k = K.ToArray(), s = S.ToArray() };
        }

        public static void RunHolesReal()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_HC_DIR") ?? "hc", tag = FcEnv("PSX_HC_TAG") ?? "x", part = FcEnv("PSX_HC_PART"), near = FcEnv("PSX_HC_NEAR"), tiles = FcEnv("PSX_HR_TILES"); Directory.CreateDirectory(dir); var go = new GameObject("~holes");
            const float half = 45f, cell = 0.2f; const int N = 450; var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; float T = CityMeshes.TileSize; bool all = FcEnv("PSX_HC_SIG") == "0";
                var sig = new HashSet<int>(); foreach (var j in CitySignals.All(map, trims)) if (j.signal) foreach (int m in j.nodes) sig.Add(m);
                var P = new List<int>(); for (int n = 0; n < map.nodes.Length; n++) { if (!all && !sig.Contains(n)) continue; int arms = 0; foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a != e.b && !e.tunnel) arms++; } if (arms >= 3 || sig.Contains(n)) P.Add(n); }
                P.Sort((a, b) => sig.Contains(a) != sig.Contains(b) ? (sig.Contains(a) ? -1 : 1) : a.CompareTo(b)); var taken = new Dictionary<long, List<int>>(); var Q = new List<int>();
                foreach (int n in P)
                {
                    var p = map.nodes[n]; int cx = Mathf.FloorToInt(p.x / 25f), cz = Mathf.FloorToInt(p.y / 25f); bool near1 = false;
                    for (int i = -1; i <= 1 && !near1; i++) for (int k = -1; k <= 1 && !near1; k++) if (taken.TryGetValue(((long)(cx + i) << 32) ^ (uint)(cz + k), out var l)) foreach (int m in l) if ((map.nodes[m] - p).sqrMagnitude < 625f) { near1 = true; break; }
                    if (near1) continue; long key = ((long)cx << 32) ^ (uint)cz; if (!taken.TryGetValue(key, out var t2)) taken[key] = t2 = new List<int>(); t2.Add(n); Q.Add(n);
                }
                if (near != null) { var q = near.Split(','); var np = new Vector2(float.Parse(q[0], inv), float.Parse(q[1], inv)); float nr = float.Parse(q[2], inv); Q.RemoveAll(n => (map.nodes[n] - np).magnitude > nr); }
                if (part != null) { var q = part.Split('/'); int k = int.Parse(q[0], inv), m = int.Parse(q[1], inv); Q.RemoveAll(n => ((Mathf.FloorToInt(map.nodes[n].y / T) + 4096) / 4) % m != k); }
                Q.Sort((a, b) => { var A = map.nodes[a]; var B = map.nodes[b]; int az = Mathf.FloorToInt(A.y / T), bz = Mathf.FloorToInt(B.y / T); return az != bz ? az.CompareTo(bz) : A.x != B.x ? A.x.CompareTo(B.x) : a.CompareTo(b); });
                var cache = new Dictionary<long, HrTile>(); HrTile TileAt(int tx, int tz) { long key = ((long)tx << 32) ^ (uint)tz; if (!cache.TryGetValue(key, out var t)) cache[key] = t = HrRead(tiles, tx, tz); return t; }
                var top = new float[N * N]; var kind = new byte[N * N]; var sub = new byte[N * N]; var seen = new byte[N * N]; var st = new int[N * N]; var told = new HashSet<long>(); var segs = new HashSet<int>(); int holes = 0, done = 0, rowNow = int.MinValue; double area = 0; var C = new List<int>(); var parts = new int[256];
                using (var w = new StreamWriter(Path.Combine(dir, $"real_{tag}{(part != null ? "_" + part.Replace("/", "of") : "")}.tsv")))
                {
                    w.NewLine = "\n"; w.WriteLine("m2\tx\tz\tmiddle_over_road_m\tlowest_m\thighest_m\tpart\tlot_rim\tlong_m\tnode\tsignal\tfrom_node_m\tedge\tcls\tfrom_line_m\tname");
                    foreach (int n in Q)
                    {
                        var c = map.nodes[n]; var ec = map.edges[map.nodeEdges[n][0]]; float yc = ec.YAt(ec.a == n ? 0f : ec.length), x0 = c.x - half, z0 = c.y - half; int rz = Mathf.FloorToInt(c.y / T);
                        if (rz != rowNow) { rowNow = rz; var old = new List<long>(); foreach (var kv in cache) if ((int)(uint)(kv.Key & 0xffffffffL) < rz - 1) old.Add(kv.Key); foreach (long k in old) cache.Remove(k); }
                        for (int i = 0; i < N * N; i++) { top[i] = float.NaN; kind[i] = 255; seen[i] = 0; }
                        for (int tx = Mathf.FloorToInt((x0 - 24f) / T); tx <= Mathf.FloorToInt((x0 + 2f * half + 24f) / T); tx++) for (int tz = Mathf.FloorToInt((z0 - 24f) / T); tz <= Mathf.FloorToInt((z0 + 2f * half + 24f) / T); tz++)
                        {
                            var t = TileAt(tx, tz); if (t == null) continue;
                            for (int f = 0, i = 0; i + 2 < t.t.Length; i += 3, f++)
                            {
                                Vector3 p = t.v[t.t[i]], q = t.v[t.t[i + 1]], r = t.v[t.t[i + 2]]; float lx = Mathf.Min(p.x, Mathf.Min(q.x, r.x)), hx = Mathf.Max(p.x, Mathf.Max(q.x, r.x)), lz = Mathf.Min(p.z, Mathf.Min(q.z, r.z)), hz = Mathf.Max(p.z, Mathf.Max(q.z, r.z)); if (hx < x0 || lx > x0 + 2f * half || hz < z0 || lz > z0 + 2f * half || p.y > yc + 4.5f) continue;
                                float det = (q.x - p.x) * (r.z - p.z) - (r.x - p.x) * (q.z - p.z); if (Mathf.Abs(det) < 1e-9f) continue; int i0 = Mathf.Max(0, Mathf.CeilToInt((lx - x0) / cell - 0.5f)), i1 = Mathf.Min(N - 1, Mathf.FloorToInt((hx - x0) / cell - 0.5f)), j0 = Mathf.Max(0, Mathf.CeilToInt((lz - z0) / cell - 0.5f)), j1 = Mathf.Min(N - 1, Mathf.FloorToInt((hz - z0) / cell - 0.5f));
                                for (int j = j0; j <= j1; j++) for (int m = i0; m <= i1; m++) { float x = x0 + (m + 0.5f) * cell, z = z0 + (j + 0.5f) * cell, u = ((x - p.x) * (r.z - p.z) - (r.x - p.x) * (z - p.z)) / det, v = ((q.x - p.x) * (z - p.z) - (x - p.x) * (q.z - p.z)) / det; if (u < -1e-4f || v < -1e-4f || u + v > 1.0001f) continue; float y = p.y + u * (q.y - p.y) + v * (r.y - p.y); int at = j * N + m; if (!float.IsNaN(top[at]) && y <= top[at]) continue; top[at] = y; kind[at] = t.k[f]; sub[at] = t.s[f]; }
                            }
                        }
                        for (int s0 = 0; s0 < N * N; s0++)
                        {
                            if (kind[s0] != 0 || seen[s0] != 0) continue; int sp = 0; st[sp++] = s0; seen[s0] = 1; C.Clear(); bool rim = false; int mi = N, mj = N, xi = 0, xj = 0; double sx = 0, sz = 0, sy = 0; float lo = 1e9f, hi = -1e9f; int nr = 0; Array.Clear(parts, 0, 256); int lotRim = 0;
                            while (sp > 0)
                            {
                                int q = st[--sp], i = q % N, j = q / N; C.Add(q); sx += i; sz += j; mi = Math.Min(mi, i); mj = Math.Min(mj, j); xi = Math.Max(xi, i); xj = Math.Max(xj, j); parts[sub[q]]++; if (i == 0 || j == 0 || i == N - 1 || j == N - 1) rim = true;
                                for (int d = 0; d < 4; d++) { int ni = i + (d == 0 ? 1 : d == 1 ? -1 : 0), nj = j + (d == 2 ? 1 : d == 3 ? -1 : 0); if (ni < 0 || nj < 0 || ni >= N || nj >= N) continue; int m = nj * N + ni; if (kind[m] == 0) { if (seen[m] == 0) { seen[m] = 1; st[sp++] = m; } } else if (kind[m] == 1) { sy += top[m]; nr++; if (sub[m] == (int)CityMeshes.Slot.Pavement) lotRim++; lo = Mathf.Min(lo, top[q] - top[m]); hi = Mathf.Max(hi, top[q] - top[m]); } }
                            }
                            float m2 = C.Count * cell * cell; if (rim || m2 < 0.25f || nr < 4) continue;
                            // the middle of the piece (the upper half of its cells by height, a kerb's foot lies at the asphalt) against the asphalt nearest to it
                            double my = 0; int mn = 0; foreach (int q in C) { int i = q % N, j = q / N; bool inner = true; for (int d = 0; d < 4 && inner; d++) { int ni = i + (d == 0 ? 2 : d == 1 ? -2 : 0), nj = j + (d == 2 ? 2 : d == 3 ? -2 : 0); inner = ni >= 0 && nj >= 0 && ni < N && nj < N && kind[nj * N + ni] == 0; } if (!inner) continue; my += top[q]; mn++; } if (mn == 0) { foreach (int q in C) my += top[q]; mn = C.Count; }
                            float over = (float)(my / mn - sy / nr); if (over > 0.05f) continue; float px = x0 + (float)(sx / C.Count + 0.5) * cell, pz = z0 + (float)(sz / C.Count + 0.5) * cell;
                            bool dup = false; for (int i = -1; i <= 1 && !dup; i++) for (int j = -1; j <= 1; j++) if (told.Contains(((long)(Mathf.RoundToInt(px) + i) << 32) ^ (uint)(Mathf.RoundToInt(pz) + j))) { dup = true; break; } if (dup) continue; told.Add(((long)Mathf.RoundToInt(px) << 32) ^ (uint)Mathf.RoundToInt(pz));
                            int best = -1; float bd = 1e9f; segs.Clear(); map.EdgeSegsNear(new Vector2(px - 20f, pz - 20f), new Vector2(px + 20f, pz + 20f), segs); var hp = new Vector2(px, pz);
                            foreach (int pk in segs) { int ei = pk >> 12, k0 = pk & 0xFFF; var pp = map.edges[ei].pts; if (k0 + 1 >= pp.Length) continue; Vector2 pa = pp[k0], pd = pp[k0 + 1] - pa; float dd = (hp - pa - pd * Mathf.Clamp01(Vector2.Dot(hp - pa, pd) / Mathf.Max(1e-6f, pd.sqrMagnitude))).magnitude; if (dd < bd) { bd = dd; best = ei; } }
                            int pt = 0; for (int i = 1; i < 256; i++) if (parts[i] > parts[pt]) pt = i; holes++; area += m2;
                            w.WriteLine(string.Format(inv, "{0:0.0}\t{1:0.0}\t{2:0.0}\t{3:0.000}\t{4:0.000}\t{5:0.000}\t{6}\t{15:0.00}\t{7:0.0}\t{8}\t{9}\t{10:0}\t{11}\t{12}\t{13:0.0}\t{14}", m2, px, pz, over, lo, hi, pt, Mathf.Max(xi - mi + 1, xj - mj + 1) * cell, n, sig.Contains(n) ? 1 : 0, (hp - c).magnitude, best, best >= 0 ? map.edges[best].cls : -1, bd, best >= 0 ? map.edges[best].name : "-", lotRim / (float)nr));
                        }
                        done++; if (done % 200 == 0) { w.Flush(); Debug.Log($"[holes] {done} of {Q.Count} junctions, {holes} pieces, {clock.Elapsed.TotalSeconds:0} s"); }
                    }
                }
                Debug.Log($"[holes] {done} junctions, {holes} pieces of ground level with the asphalt round them, {area:0} m2, {clock.Elapsed.TotalSeconds:0} s -> real_{tag}.tsv");
            }
            catch (Exception ex) { Debug.LogError("[holes] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
