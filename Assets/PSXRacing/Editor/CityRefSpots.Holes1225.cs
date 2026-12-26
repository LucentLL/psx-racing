using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>(MEDIANS-1225, the owner's slide 20: "grass appearing in road") Bare ground inside a junction's paved area, counted on the built tiles: round every junction of three arms or
    /// more a square of 90 m is laid out in 12.5 cm cells; what no pavement, kerb, walk, bed or island covers and what is shut in on all sides is a patch. A patch with a kerb round it is an
    /// island and is meant; one whose edge is mostly bare asphalt is a hole.
    /// PSX_HC_DIR, PSX_HC_TAG, PSX_HC_SIG=1 (signals only), PSX_HC_PART=k/n, PSX_HC_NEAR=x,z,r -> holes_TAG[_kofn].tsv.</summary>
    public static partial class CityRefSpots
    {
        public static void RunHoleCensus()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_HC_DIR") ?? "hc", tag = FcEnv("PSX_HC_TAG") ?? "x", part = FcEnv("PSX_HC_PART"), near = FcEnv("PSX_HC_NEAR"); Directory.CreateDirectory(dir); var go = new GameObject("~holes");
            const float half = 45f, cell = 0.125f; const int N = 720; var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; float T = CityMeshes.TileSize; var noBld = new Dictionary<long, List<CityBuildings.B>>();
                var sig = new HashSet<int>(); foreach (var j in CitySignals.All(map, trims)) if (j.signal) foreach (int m in j.nodes) sig.Add(m);
                var P = new List<int>(); for (int n = 0; n < map.nodes.Length; n++) { if (FcEnv("PSX_HC_SIG") == "1" && !sig.Contains(n)) continue; int arms = 0; foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a != e.b && !e.tunnel) arms++; } if (arms >= 3 || sig.Contains(n)) P.Add(n); }
                // one square serves every node within 25 m of its middle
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
                var cache = new Dictionary<long, FcTile>();
                FcTile TileAt(int tx, int tz)
                {
                    long key = ((long)tx << 32) ^ (uint)tz; if (cache.TryGetValue(key, out var t)) return t; var tm = CityMeshes.Build(map, trims, noBld, tx, tz);
                    if (tm != null) { t = FcRead(tm); foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts }) if (m != null) UnityEngine.Object.DestroyImmediate(m); }
                    cache[key] = t; return t;
                }
                var segs = new HashSet<int>(); var g = new byte[N * N]; var seen = new byte[N * N]; var st = new int[N * N]; var told = new HashSet<long>(); int holes = 0, done = 0; double area = 0; int rowNow = int.MinValue;
                using (var w = new StreamWriter(Path.Combine(dir, $"holes_{tag}{(part != null ? "_" + part.Replace("/", "of") : "")}.tsv")))
                {
                    w.NewLine = "\n"; w.WriteLine("m2\tx\tz\tasphalt_share\tlong_m\tnode\tsignal\tfrom_node_m\tedge\tname");
                    foreach (int n in Q)
                    {
                        var c = map.nodes[n]; var ec = map.edges[map.nodeEdges[n][0]]; float yc = ec.YAt(ec.a == n ? 0f : ec.length); int rz = Mathf.FloorToInt(c.y / T);
                        if (rz != rowNow) { rowNow = rz; var old = new List<long>(); foreach (var kv in cache) if ((int)(uint)(kv.Key & 0xffffffffL) < rz - 2) old.Add(kv.Key); foreach (long k in old) cache.Remove(k); }
                        Array.Clear(g, 0, g.Length); Array.Clear(seen, 0, seen.Length);
                        for (int tx = Mathf.FloorToInt((c.x - half) / T); tx <= Mathf.FloorToInt((c.x + half) / T); tx++)
                            for (int tz = Mathf.FloorToInt((c.y - half) / T); tz <= Mathf.FloorToInt((c.y + half) / T); tz++)
                            {
                                var t = TileAt(tx, tz); if (t == null) continue; float ox = t.origin.x - c.x, oz = t.origin.z - c.y, oy = t.origin.y - yc;
                                void Put(Vector3 a, Vector3 b, Vector3 d, byte kind)
                                {
                                    if (Mathf.Abs(a.y + oy) > 4f) return; double x0 = a.x + ox, z0 = a.z + oz, x1 = b.x + ox, z1 = b.z + oz, x2 = d.x + ox, z2 = d.z + oz, A = (x1 - x0) * (z2 - z0) - (x2 - x0) * (z1 - z0); if (Math.Abs(A) < 1e-9) return;
                                    int i0 = Math.Max(0, (int)Math.Floor((Math.Min(x0, Math.Min(x1, x2)) + half) / cell - 0.5)), i1 = Math.Min(N - 1, (int)Math.Ceiling((Math.Max(x0, Math.Max(x1, x2)) + half) / cell - 0.5)), j0 = Math.Max(0, (int)Math.Floor((Math.Min(z0, Math.Min(z1, z2)) + half) / cell - 0.5)), j1 = Math.Min(N - 1, (int)Math.Ceiling((Math.Max(z0, Math.Max(z1, z2)) + half) / cell - 0.5));
                                    for (int j = j0; j <= j1; j++) { double pz = -half + (j + 0.5) * cell; for (int i = i0; i <= i1; i++) { double px = -half + (i + 0.5) * cell, wa = ((x1 - px) * (z2 - pz) - (x2 - px) * (z1 - pz)) / A, wb = ((x2 - px) * (z0 - pz) - (x0 - px) * (z2 - pz)) / A; if (wa < -1e-6 || wb < -1e-6 || 1.0 - wa - wb < -1e-6) continue; int at = j * N + i; if (g[at] < kind) g[at] = kind; } }
                                }
                                for (int i = 0; i + 2 < t.rt.Length; i += 3) Put(t.rv[t.rt[i]], t.rv[t.rt[i + 1]], t.rv[t.rt[i + 2]], 1); for (int i = 0; i + 2 < t.gt.Length; i += 3) Put(t.gv[t.gt[i]], t.gv[t.gt[i + 1]], t.gv[t.gt[i + 2]], 2);
                            }
                        for (int pass = 0; pass < 2; pass++)
                            for (int s0 = 0; s0 < N * N; s0++)
                            {
                                if (pass == 0) { int i = s0 % N, j = s0 / N; if (i != 0 && j != 0 && i != N - 1 && j != N - 1) continue; } if (g[s0] != 0 || seen[s0] != 0) continue;
                                int top = 0, cells = 0, asph = 0, kerb = 0, mi = N, mj = N, xi = 0, xj = 0; double sx = 0, sz = 0; st[top++] = s0; seen[s0] = 1;
                                while (top > 0)
                                {
                                    int q = st[--top], i = q % N, j = q / N; cells++; sx += i; sz += j; mi = Math.Min(mi, i); mj = Math.Min(mj, j); xi = Math.Max(xi, i); xj = Math.Max(xj, j);
                                    for (int d = 0; d < 4; d++) { int ni = i + (d == 0 ? 1 : d == 1 ? -1 : 0), nj = j + (d == 2 ? 1 : d == 3 ? -1 : 0); if (ni < 0 || nj < 0 || ni >= N || nj >= N) continue; int m = nj * N + ni; if (g[m] == 1) asph++; else if (g[m] == 2) kerb++; else if (seen[m] == 0) { seen[m] = 1; st[top++] = m; } }
                                }
                                if (pass == 0) continue; float m2 = cells * cell * cell; if (m2 < 0.25f) continue; float x = c.x - half + (float)(sx / cells + 0.5) * cell, z = c.y - half + (float)(sz / cells + 0.5) * cell, share = asph / (float)Math.Max(1, asph + kerb); if (share < 0.35f) continue;
                                long id = ((long)Mathf.RoundToInt(x) << 32) ^ (uint)Mathf.RoundToInt(z); bool dup = false; for (int i = -1; i <= 1 && !dup; i++) for (int j = -1; j <= 1; j++) if (told.Contains(((long)(Mathf.RoundToInt(x) + i) << 32) ^ (uint)(Mathf.RoundToInt(z) + j))) { dup = true; break; } if (dup) continue; told.Add(id);
                                int best = -1; float bd = 1e9f; segs.Clear(); map.EdgeSegsNear(new Vector2(x - 20f, z - 20f), new Vector2(x + 20f, z + 20f), segs); foreach (int pk in segs) { int ei = pk >> 12, k0 = pk & 0xFFF; var pp = map.edges[ei].pts; if (k0 + 1 >= pp.Length) continue; var hp = new Vector2(x, z); Vector2 pa = pp[k0], pd = pp[k0 + 1] - pa; float dd = (hp - pa - pd * Mathf.Clamp01(Vector2.Dot(hp - pa, pd) / Mathf.Max(1e-6f, pd.sqrMagnitude))).magnitude; if (dd < bd) { bd = dd; best = ei; } }
                                holes++; area += m2; w.WriteLine(string.Format(inv, "{0:0.0}\t{1:0.0}\t{2:0.0}\t{3:0.00}\t{4:0.0}\t{5}\t{6}\t{7:0}\t{8}\t{9}", m2, x, z, share, Mathf.Max(xi - mi + 1, xj - mj + 1) * cell, n, sig.Contains(n) ? 1 : 0, (new Vector2(x, z) - c).magnitude, best, best >= 0 ? map.edges[best].name : "-"));
                            }
                        done++; if (done % 200 == 0) { w.Flush(); Debug.Log($"[holes] {done} of {Q.Count} junctions, {holes} patches, {clock.Elapsed.TotalSeconds:0} s"); }
                    }
                }
                Debug.Log($"[holes] {done} junctions, {holes} patches with bare asphalt round them, {area:0} m2, {clock.Elapsed.TotalSeconds:0} s -> holes_{tag}.tsv");
            }
            catch (Exception ex) { Debug.LogError("[holes] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
