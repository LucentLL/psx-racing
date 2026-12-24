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
    // (MEDIANS-1224, 12-24) IS THE ROAD THERE? Every metre of every bridge deck, and of every road that passes under one, read off the
    // drawn tiles: a road face (class roads, facing up) at the road's own height under the middle and 0.7 m inside either edge.
    public static partial class CityRefSpots
    {
        sealed class HoTile { public Vector3 o; public Vector3[] v; public List<int>[] cell; }
        static HoTile HoRead(CityMeshes.TileMeshes tm)
        {
            var t = new HoTile { o = tm.origin, cell = new List<int>[McN * McN] }; var l = new List<Vector3>(1 << 16); var m = tm.roads;
            if (m != null)
            {
                var v = m.vertices;
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var ix = m.GetTriangles(s);
                    for (int i = 0; i + 2 < ix.Length; i += 3)
                    {
                        Vector3 a = v[ix[i]], b = v[ix[i + 1]], c = v[ix[i + 2]]; float ny = (b.z - a.z) * (c.x - a.x) - (b.x - a.x) * (c.z - a.z); if (ny < 1e-5f) continue; int id = l.Count; l.Add(a); l.Add(b); l.Add(c);
                        int i0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / McCell), 0, McN - 1), i1 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / McCell), 0, McN - 1);
                        int j0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / McCell), 0, McN - 1), j1 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / McCell), 0, McN - 1);
                        for (int j = j0; j <= j1; j++) for (int k = i0; k <= i1; k++) (t.cell[j * McN + k] ?? (t.cell[j * McN + k] = new List<int>(8))).Add(id);
                    }
                }
            }
            t.v = l.ToArray(); return t;
        }
        static bool HoOn(HoTile t, Vector2 p, float y, float tol)
        {
            if (t == null) return false; float x = p.x - t.o.x, z = p.y - t.o.z; if (x < -40f || z < -40f || x > CityMeshes.TileSize + 40f || z > CityMeshes.TileSize + 40f) return false;
            var l = t.cell[Mathf.Clamp(Mathf.FloorToInt(z / McCell), 0, McN - 1) * McN + Mathf.Clamp(Mathf.FloorToInt(x / McCell), 0, McN - 1)]; if (l == null) return false; y -= t.o.y;
            foreach (int id in l)
            {
                Vector3 a = t.v[id], b = t.v[id + 1], c = t.v[id + 2]; float det = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z); if (Mathf.Abs(det) < 1e-7f) continue;
                float w1 = ((x - a.x) * (c.z - a.z) - (c.x - a.x) * (z - a.z)) / det, w2 = ((b.x - a.x) * (z - a.z) - (x - a.x) * (b.z - a.z)) / det; if (w1 < -2e-3f || w2 < -2e-3f || w1 + w2 > 1.002f) continue;
                if (Mathf.Abs(a.y + w1 * (b.y - a.y) + w2 * (c.y - a.y) - y) <= tol) return true;
            }
            return false;
        }
        /// <summary>A tile as shipped (PSX_HC_DIRS "patch;pc140": the first folder that holds it) or built now (no folders).</summary>
        static CityMeshes.TileMeshes HoTm(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> noBld, string[] dirs, int tx, int tz)
        {
            if (dirs == null) return CityMeshes.Build(map, trims, noBld, tx, tz);
            foreach (var d in dirs)
            {
                if (!File.Exists(CityTileCache.PathOf(d, tx, tz))) continue; var r = CityTileCache.Read(d, tx, tz, false); if (r.error != null) throw new Exception($"tile {tx},{tz} in {d}: {r.error}"); return CityTileCache.Apply(r);
            }
            return null;
        }
        static string[] HoDirs() { var q = FcEnv("PSX_HC_DIRS"); return q == null ? null : q.Split(';').Where(x => x.Length > 0).ToArray(); }

        /// <summary>PSX_HC_OUT folder, PSX_HC_TAG, PSX_HC_DIRS (the shipped tiles; none: built now), PSX_HC_EDGES (only these roads).</summary>
        public static void DeckHoleCensus()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_HC_OUT") ?? "Screenshots/City/medians", tag = FcEnv("PSX_HC_TAG") ?? "x"; Directory.CreateDirectory(dir); var go = new GameObject("~deckholes"); CityMeshes.ToolsGroundOnly = true;
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>(); float T = CityMeshes.TileSize; var dirs = HoDirs();
                var only = FcEnv("PSX_HC_EDGES") != null ? new HashSet<int>(FcEnv("PSX_HC_EDGES").Split(',').Select(int.Parse)) : null;
                // the metres to look at: every deck, and every road that passes more than 3 m under or over it
                var want = new Dictionary<(int e, int s), char>(); var segs = new HashSet<int>();
                foreach (var e in map.edges)
                {
                    if (e.stElev == null || e.tunnel || e.a == e.b) continue;
                    for (int s = 0; s <= (int)e.length; s++)
                    {
                        if (!e.ElevatedAt(s)) continue; want[(e.index, s)] = 'D'; var p = e.PointAt(s); segs.Clear(); map.EdgeSegsInRect(p - Vector2.one * 22f, p + Vector2.one * 22f, segs); int last = -1;
                        foreach (int seg in segs)
                        {
                            int oi = seg >> 12; if (oi == last || oi == e.index) continue; var o = map.edges[oi]; if (o.tunnel) continue; CityElevation.ProjectOn(o, p, out float t); if ((o.PointAt(t) - p).sqrMagnitude > 484f || Mathf.Abs(o.YAt(t) - e.YAt(s)) < 3f) continue; last = oi;
                            for (int q = Mathf.Max(0, (int)t - 1); q <= Mathf.Min((int)o.length, (int)t + 2); q++) if (!want.ContainsKey((oi, q))) want[(oi, q)] = 'U';
                        }
                    }
                }
                var by = new SortedDictionary<(int tz, int tx), List<(int e, int s, char k)>>(); foreach (var kv in want) { if (only != null && !only.Contains(kv.Key.e)) continue; var p = map.edges[kv.Key.e].PointAt(kv.Key.s); var key = (Mathf.FloorToInt(p.y / T), Mathf.FloorToInt(p.x / T)); if (!by.TryGetValue(key, out var l)) by[key] = l = new List<(int, int, char)>(); l.Add((kv.Key.e, kv.Key.s, kv.Value)); }
                Console.WriteLine($"[HC] {want.Values.Count(c => c == 'D')} m of deck, {want.Values.Count(c => c == 'U')} m of road under or over one, {by.Count} tiles"); var cache = new Dictionary<(int, int), HoTile>(); int read = 0, done = 0, row = int.MinValue; var clock = System.Diagnostics.Stopwatch.StartNew();
                HoTile At(int tx, int tz) { if (cache.TryGetValue((tz, tx), out var t)) return t; var tm = HoTm(map, trims, noBld, dirs, tx, tz); read++; t = null; if (tm != null) { t = HoRead(tm); McDrop(tm); } cache[(tz, tx)] = t; return t; }
                bool On(Vector2 p, float y, float tol) { int tx = Mathf.FloorToInt(p.x / T), tz = Mathf.FloorToInt(p.y / T); if (HoOn(At(tx, tz), p, y, tol)) return true; for (int z = Mathf.FloorToInt((p.y - 30f) / T); z <= Mathf.FloorToInt((p.y + 30f) / T); z++) for (int x = Mathf.FloorToInt((p.x - 30f) / T); x <= Mathf.FloorToInt((p.x + 30f) / T); x++) if ((x != tx || z != tz) && HoOn(At(x, z), p, y, tol)) return true; return false; }
                var miss = new List<(int e, int s, char k, int n, bool other, int tx, int tz)>(); int seen = 0;
                foreach (var kv in by)
                {
                    if (kv.Key.tz != row) { row = kv.Key.tz; foreach (var k in cache.Keys.Where(k => k.Item1 < row - 1).ToList()) cache.Remove(k); }
                    if (++done % 100 == 0) Console.WriteLine($"[HC] {done} of {by.Count} tiles, {read} read, {clock.Elapsed.TotalSeconds:0} s, {miss.Count} m missing");
                    foreach (var (ei, s, k) in kv.Value)
                    {
                        var e = map.edges[ei]; float ss = Mathf.Min(s, e.length - 0.01f); CityMeshes.LaneExtents(map, trims, e, ss, out float hL, out float hR); if (hL + hR < 1.6f) continue; var tan = e.TangentAt(ss); var rt = new Vector2(-tan.y, tan.x); var p = e.PointAt(ss); float y = e.YAt(ss); seen++; int n = 0;
                        // the lanes' middle and 0.7 m inside either edge (the banking: 6 % of the way out more to go on)
                        foreach (float lat in new[] { 0.5f * (hR - hL), hR - 0.7f, -hL + 0.7f }) if (!On(p + rt * lat, y, 0.7f + 0.06f * Mathf.Abs(lat))) n++;
                        if (n == 0) continue; bool other = false; foreach (var b in JunctionSurfaces.All) { if (!b.Solved) continue; var q = p - b.origin; if (q.x < b.min.x || q.x > b.max.x || q.y < b.min.y || q.y > b.max.y || !JunctionOutline.InPoly(b.res.outline, q)) continue; if (CityMeshes.OtherLevel(b, q, y)) { other = true; break; } }
                        miss.Add((ei, s, k, n, other, kv.Key.tx, kv.Key.tz));
                    }
                }
                var o1 = new StringBuilder("kind\tm\twhole\tx\tz\ty\tedge\ts0\ts1\tof\tjunction_on_another_level\ttiles\tname\n"); int runs = 0, runsWhole = 0; float mAll = 0f, mWhole = 0f;
                foreach (var g in miss.GroupBy(q => q.e).OrderBy(g => g.Key))
                {
                    var l = g.OrderBy(q => q.s).ToList(); var e = map.edges[g.Key];
                    for (int i = 0; i < l.Count;)
                    {
                        int j = i; while (j + 1 < l.Count && l[j + 1].s - l[j].s <= 2) j++; var run = l.GetRange(i, j - i + 1); i = j + 1; if (run.Count < 2) continue; int whole = run.Count(q => q.n == 3); runs++; mAll += run.Count; if (whole > 0) runsWhole++; mWhole += whole; var pm = e.PointAt(run[run.Count / 2].s);
                        o1.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5:0.0}\t{6}\t{7}\t{8}\t{9:0}\t{10}\t{11}\t{12}\n", run[0].k, run.Count, whole, pm.x, pm.y, e.YAt(run[run.Count / 2].s), e.index, run[0].s, run[run.Count - 1].s, e.length, run.Count(q => q.other), string.Join(" ", run.Select(q => q.tx + "," + q.tz).Distinct()), e.name));
                    }
                }
                File.WriteAllText(Path.Combine(dir, "hc_" + tag + ".tsv"), o1.ToString()); string R = string.Format(inv, "[HC] {0}: {1} m looked at, {2} tiles read, {3:0} s; road missing in {4} stretches, {5:0} m in all, of them {6} stretches with the whole width gone, {7:0} m", tag, seen, read, clock.Elapsed.TotalSeconds, runs, mAll, runsWhole, mWhole);
                File.WriteAllText(Path.Combine(dir, "hc_" + tag + ".txt"), R + "\n"); Console.WriteLine(R); Debug.Log(R);
            }
            catch (Exception ex) { Debug.LogError("[HC] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        /// <summary>EVERY TILE THE HEIGHT CHECK CHANGES: the tiles round every solved junction that a road passes over or under (its line, or
        /// anything of it up to 12 m beside it), built now, and how many pieces the check kept in each. PSX_HC_OUT, PSX_HC_TAG.</summary>
        public static void DeckMaskTiles()
        {
            int code = 0; string dir = FcEnv("PSX_HC_OUT") ?? "Screenshots/City/medians", tag = FcEnv("PSX_HC_TAG") ?? "x"; Directory.CreateDirectory(dir); var go = new GameObject("~deckmask"); CityMeshes.ToolsGroundOnly = true;
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>(); float T = CityMeshes.TileSize; var R = new StringBuilder();
                var tiles = new SortedDictionary<(int tz, int tx), HashSet<string>>(); var segs = new HashSet<int>(); int nj = 0; var nodes = new HashSet<int>();
                foreach (var b in JunctionSurfaces.All)
                {
                    if (!b.Solved) continue; nj++; var lo = b.min + b.origin - Vector2.one * 12f; var hi = b.max + b.origin + Vector2.one * 12f; segs.Clear(); map.EdgeSegsInRect(lo, hi, segs); var c = 0.5f * (lo + hi) - b.origin;
                    foreach (int ei in segs.Select(x => x >> 12).Distinct())
                    {
                        var e = map.edges[ei]; if (e.tunnel) continue;
                        for (float s = 0f; s <= e.length; s += 2f)
                        {
                            var p = e.PointAt(s); if (p.x < lo.x || p.x > hi.x || p.y < lo.y || p.y > hi.y) continue; float y = e.YAt(s), jy = CityMeshes.SurfaceYIn(b.res, p - b.origin); if (Mathf.Abs(y - jy) < 2.5f) continue; nodes.Add(b.ownerNode);
                            for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) { var q = p + new Vector2(dx, dz) * 20f; var k = (Mathf.FloorToInt(q.y / T), Mathf.FloorToInt(q.x / T)); if (!tiles.TryGetValue(k, out var l)) tiles[k] = l = new HashSet<string>(); l.Add($"n{b.ownerNode}/e{ei}"); }
                        }
                    }
                }
                Console.WriteLine($"[DM] {nj} solved junctions, {nodes.Count} with a road over or under them, {tiles.Count} tiles"); int hit = 0;
                foreach (var kv in tiles)
                {
                    CityMeshes.DeckMaskKept = 0; var tm = CityMeshes.Build(map, trims, noBld, kv.Key.tx, kv.Key.tz); if (tm != null) McDrop(tm); if (CityMeshes.DeckMaskKept == 0) continue; hit++; R.Append($"{kv.Key.tx},{kv.Key.tz}\t{CityMeshes.DeckMaskKept} pieces kept\t{string.Join(" ", kv.Value)}\n");
                }
                R.Append($"{nj} solved junctions, {nodes.Count} with a road over or under them, {tiles.Count} tiles built, {hit} changed by the height check\n"); File.WriteAllText(Path.Combine(dir, "dm_" + tag + ".txt"), R.ToString()); Console.WriteLine("[DM]\n" + R);
            }
            catch (Exception ex) { Debug.LogError("[DM] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        /// <summary>One hash a tile for every tile with a bridge deck within 20 m (its ground, roads, walls and structure; no buildings): two runs
        /// with a switch off and on say which tiles the switch changes. PSX_HC_OUT, PSX_HC_TAG.</summary>
        public static void DeckTileHash()
        {
            int code = 0; string dir = FcEnv("PSX_HC_OUT") ?? "Screenshots/City/medians", tag = FcEnv("PSX_HC_TAG") ?? "x"; Directory.CreateDirectory(dir); var go = new GameObject("~deckhash"); CityMeshes.ToolsGroundOnly = true;
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>(); float T = CityMeshes.TileSize; var tiles = new SortedSet<(int tz, int tx)>();
                foreach (var e in map.edges) { if (e.stElev == null || e.tunnel || e.a == e.b) continue; for (float s = 0f; s <= e.length; s += 5f) if (e.ElevatedAt(s)) { var p = e.PointAt(s); for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) tiles.Add((Mathf.FloorToInt((p.y + dz * 20f) / T), Mathf.FloorToInt((p.x + dx * 20f) / T))); } }
                using (var w = new StreamWriter(Path.Combine(dir, "th_" + tag + ".txt"))) foreach (var (tz, tx) in tiles) { var tm = CityMeshes.Build(map, trims, noBld, tx, tz); w.WriteLine($"{tx},{tz}\t{(tm == null ? "-" : CityTileCache.DataHash(tm))}"); if (tm != null) McDrop(tm); }
                Console.WriteLine($"[TH] {tiles.Count} tiles");
            }
            catch (Exception ex) { Debug.LogError("[TH] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        /// <summary>THE DRIVE TEST, in the editor with its physics: the shipped tiles' own collision meshes stood up, a ray and a wheel-sized
        /// ball let down every 0.25 m along each road of PSX_HC_EDGES and the roads it runs on into, on five lines across it; and a ray
        /// outward 0.45 m over the road every metre of the deck, both sides, for its wall. PSX_HC_DIRS as above.</summary>
        public static void DeckRayCheck()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_HC_OUT") ?? "Screenshots/City/medians", tag = FcEnv("PSX_HC_TAG") ?? "x"; Directory.CreateDirectory(dir); var go = new GameObject("~deckrays"); var made = new List<GameObject>();
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; float T = CityMeshes.TileSize; var dirs = HoDirs(); var R = new StringBuilder(); var stood = new HashSet<(int, int)>();
                void Stand(int tx, int tz)
                {
                    if (!stood.Add((tx, tz))) return; var tm = HoTm(map, trims, null, dirs, tx, tz); if (tm == null) return; int n = 0;
                    foreach (var m in CityTileCache.ColliderMeshes(tm)) { n++; if (m == null || n > 4) continue; var g = new GameObject($"t{tx}_{tz}_{n}"); g.transform.position = tm.origin; g.AddComponent<MeshCollider>().sharedMesh = m; made.Add(g); }
                }
                foreach (int e0 in FcEnv("PSX_HC_EDGES").Split(',').Select(int.Parse))
                {
                    var chain = new List<int> { e0 }; var e = map.edges[e0];
                    foreach (var o in map.edges) if (o.index != e0 && !o.tunnel && (o.a == e.a || o.a == e.b || o.b == e.a || o.b == e.b)) { int node = o.a == e.a || o.b == e.a ? e.a : e.b; Vector2 te = e.a == node ? e.TangentAt(0f) : -e.TangentAt(e.length), to = o.a == node ? o.TangentAt(0f) : -o.TangentAt(o.length); if (Vector2.Dot(te, to) < -0.85f) chain.Add(o.index); }
                    foreach (int ci in chain)
                    {
                        var c = map.edges[ci]; bool atStart = c.a == e.a || c.a == e.b; float s0 = 0f, s1 = c.length; if (ci != e0) { if (atStart) s1 = Mathf.Min(s1, 60f); else s0 = Mathf.Max(0f, s1 - 60f); }
                        for (float s = s0; s <= s1; s += 20f) { var p = c.PointAt(Mathf.Min(s, s1)); for (int z = Mathf.FloorToInt((p.y - 30f) / T); z <= Mathf.FloorToInt((p.y + 30f) / T); z++) for (int x = Mathf.FloorToInt((p.x - 30f) / T); x <= Mathf.FloorToInt((p.x + 30f) / T); x++) Stand(x, z); }
                        Physics.SyncTransforms(); var last = new float[5]; int rays = 0, none = 0, ball = 0, wall = 0, noWall = 0; float step = 0f, stepS = 0f, off = 0f; var gone = new List<string>();
                        for (float s = s0; s <= s1 - 0.01f; s += 0.25f)
                        {
                            CityMeshes.LaneExtents(map, trims, c, s, out float hL, out float hR); if (hL + hR < 1.6f) { last = new float[5]; continue; } var p = c.PointAt(s); var tan = c.TangentAt(s); var rt = new Vector2(-tan.y, tan.x); float y = c.YAt(s); bool deck = c.ElevatedAt(s);
                            for (int k = 0; k < 5; k++)
                            {
                                float lat = Mathf.Lerp(-hL + 0.5f, hR - 0.5f, k / 4f); var q = p + rt * lat; var from = new Vector3(q.x, y + 2.5f, q.y); rays++; bool hit = Physics.Raycast(from, Vector3.down, out var h, 3.4f + 0.06f * Mathf.Abs(lat));
                                if (!hit) { none++; last[k] = float.NaN; if (gone.Count < 6) gone.Add(string.Format(inv, "s {0:0.0} line {1}", s, k)); continue; }
                                if (!Physics.SphereCast(from, 0.3f, Vector3.down, out _, 3.4f + 0.06f * Mathf.Abs(lat))) ball++; float hy = h.point.y; off = Mathf.Max(off, Mathf.Abs(hy - y)); if (s > s0 && !float.IsNaN(last[k]) && last[k] != 0f && Mathf.Abs(hy - last[k]) > step) { step = Mathf.Abs(hy - last[k]); stepS = s; } last[k] = hy;
                            }
                            if (deck && Mathf.Abs(s - Mathf.Round(s)) < 0.01f) foreach (int side in new[] { 1, -1 }) { var q = p + rt * (side > 0 ? hR - 0.6f : -hL + 0.6f); if (Physics.Raycast(new Vector3(q.x, y + 0.45f, q.y), new Vector3(rt.x * side, 0f, rt.y * side), 6f)) wall++; else noWall++; }
                        }
                        R.Append(string.Format(inv, "e{0}{1} '{2}' s {3:0}-{4:0} of {5:0}: {6} rays, {7} fell through, {8} balls fell through; largest step in 0.25 m {9:0.000} m at s {10:0.0}; furthest from the road's own height {11:0.00} m; wall on the deck: {12} of {13} looks{14}\n", ci, ci == e0 ? "" : " (runs on)", c.name, s0, s1, c.length, rays, none, ball, step, stepS, off, wall, wall + noWall, none > 0 ? "; first: " + string.Join(", ", gone) : ""));
                    }
                }
                R.Append($"{stood.Count} tiles stood up: {string.Join(" ", stood.Select(t => t.Item1 + "," + t.Item2))}\n"); File.WriteAllText(Path.Combine(dir, "rays_" + tag + ".txt"), R.ToString()); Debug.Log("[RAYS] " + R);
            }
            catch (Exception ex) { Debug.LogError("[RAYS] FAILED " + ex); code = 1; }
            foreach (var g in made) UnityEngine.Object.DestroyImmediate(g); UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        /// <summary>Two of the same class field by field: a list by its elements, a class of ours by its own fields. Meshes are left out.</summary>
        static void TdWalk(string path, object a, object b, StringBuilder R, ref int bad, int depth)
        {
            if (a == null && b == null || bad > 60) return; if (a == null || b == null) { bad++; R.Append($"  {path}: {(a == null ? "none" : "there")} / {(b == null ? "none" : "there")}\n"); return; }
            var t = a.GetType(); if (a is UnityEngine.Object) return;
            if (t.Name == "MeshArrays")
            {
                // (its arrays are lent from a pool and longer than what they hold: only the first n count)
                const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance; object G(object o, string f) => t.GetField(f, F).GetValue(o);
                int na = (int)G(a, "n"), nb = (int)G(b, "n"); if (na != nb) { bad++; R.Append($"  {path}: {na} / {nb} vertices\n"); return; } string dif = ""; float far = 0f; int moved = 0;
                var va = (Vector3[])G(a, "v"); var vb = (Vector3[])G(b, "v"); for (int i = 0; i < na; i++) if (va[i] != vb[i]) { moved++; far = Mathf.Max(far, (va[i] - vb[i]).magnitude); } if (moved > 0) dif += $" {moved} vertices moved, {far:0.000} m at most;";
                var ua = (Array)G(a, "uv"); var ub = (Array)G(b, "uv"); for (int ch = 0; ch < ua.Length; ch++) { var xa = ua.GetValue(ch) as Array; var xb = ub.GetValue(ch) as Array; if (xa == null || xb == null) { if (xa != xb) dif += $" uv{ch} only in one;"; continue; } int d = 0; for (int i = 0; i < na; i++) if (!xa.GetValue(i).Equals(xb.GetValue(i))) d++; if (d > 0) dif += $" uv{ch}: {d} differ;"; }
                foreach (var nm in new[] { "nrm", "col" }) { var xa = G(a, nm) as Array; var xb = G(b, nm) as Array; if (xa == null || xb == null) continue; int d = 0; for (int i = 0; i < na; i++) if (!xa.GetValue(i).Equals(xb.GetValue(i))) d++; if (d > 0) dif += $" {nm}: {d} differ;"; }
                var ia = (Array)G(a, "idx"); var ib = (Array)G(b, "idx"); var ca = (int[])G(a, "idxN"); var cb = (int[])G(b, "idxN"); int sa = (int)G(a, "subs"), sb = (int)G(b, "subs"); if (sa != sb) dif += $" {sa} / {sb} parts;"; else for (int q = 0; q < sa; q++) { if (ca[q] != cb[q]) { dif += $" part {q}: {ca[q]} / {cb[q]} indices;"; continue; } var xa = (int[])ia.GetValue(q); var xb = (int[])ib.GetValue(q); int d = 0; for (int i = 0; i < ca[q]; i++) if (xa[i] != xb[i]) d++; if (d > 0) dif += $" part {q}: {d} indices differ;"; }
                if (dif.Length > 0) { bad++; R.Append($"  {path} ({na} vertices):{dif}\n"); } return;
            }
            if (t.IsPrimitive || t.IsEnum || a is string) { if (!a.Equals(b)) { bad++; R.Append($"  {path}: {a} / {b}\n"); } return; }
            if (a is System.Collections.IList x && b is System.Collections.IList y)
            {
                var et = t.IsArray ? t.GetElementType() : t.IsGenericType ? t.GetGenericArguments()[0] : typeof(object); if (typeof(UnityEngine.Object).IsAssignableFrom(et)) return;
                if (!et.IsValueType && et != typeof(string)) { if (x.Count != y.Count) { bad++; R.Append($"  {path}: {x.Count} / {y.Count}\n"); } for (int i = 0; i < Mathf.Min(x.Count, y.Count) && bad < 60; i++) TdWalk(path + "[" + i + "]", x[i], y[i], R, ref bad, depth + 1); return; }
                int d = Mathf.Abs(x.Count - y.Count), first = -1; for (int i = 0; i < Mathf.Min(x.Count, y.Count); i++) if (!Equals(x[i], y[i])) { d++; if (first < 0) first = i; }
                if (d > 0) { bad++; R.Append($"  {path}: {x.Count} / {y.Count} {et.Name}, {d} differ{(first >= 0 ? $", first [{first}] {x[first]} / {y[first]}" : "")}\n"); } return;
            }
            if (t.IsValueType) { if (!a.Equals(b)) { bad++; R.Append($"  {path}: {a} / {b}\n"); } return; }
            if (depth > 4 || a is System.Collections.IEnumerable) return;
            foreach (var f in t.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)) TdWalk(path + "." + f.Name, f.GetValue(a), f.GetValue(b), R, ref bad, depth + 1);
        }

        /// <summary>WHAT A PATCHED TILE CHANGES: PSX_TD_A and PSX_TD_B two folders of tiles, PSX_TD_TILES x,z;x,z. Every mesh's triangles (their
        /// corners to the millimetre) that only one of the two holds: how many, where, and how near the tile's border.</summary>
        public static void TileDiff()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_HC_OUT") ?? "Screenshots/City/medians", tag = FcEnv("PSX_HC_TAG") ?? "x"; var R = new StringBuilder(); float T = CityMeshes.TileSize;
            try
            {
                string[] nm = { "ground", "roads", "barriers", "guardrails", "kerbs", "lampPosts", "banks", "water", "buildings", "structure", "medianPlants", "noiseWalls", "rail" };
                foreach (var q in FcEnv("PSX_TD_TILES").Split(';'))
                {
                    var w = q.Split(','); int tx = int.Parse(w[0]), tz = int.Parse(w[1]); string fa = CityTileCache.PathOf(FcEnv("PSX_TD_A"), tx, tz), fb = CityTileCache.PathOf(FcEnv("PSX_TD_B"), tx, tz);
                    if (File.ReadAllBytes(fa).SequenceEqual(File.ReadAllBytes(fb))) { R.Append($"{tx},{tz}: the same file, byte for byte\n"); continue; }
                    var a = CityTileCache.Apply(CityTileCache.Read(FcEnv("PSX_TD_A"), tx, tz, false)); var b = CityTileCache.Apply(CityTileCache.Read(FcEnv("PSX_TD_B"), tx, tz, false)); R.Append($"{tx},{tz}: {new FileInfo(fa).Length} / {new FileInfo(fb).Length} bytes\n"); bool any = false;
                    foreach (var name in nm)
                    {
                        var f = typeof(CityMeshes.TileMeshes).GetField(name); if (f == null) { R.Append("  (no mesh " + name + ")\n"); continue; }
                        Dictionary<(Vector3Int, Vector3Int, Vector3Int), int> Set(Mesh m) { var d = new Dictionary<(Vector3Int, Vector3Int, Vector3Int), int>(); if (m == null) return d; var v = m.vertices; Vector3Int K(int i) => new Vector3Int(Mathf.RoundToInt(v[i].x * 1000f), Mathf.RoundToInt(v[i].y * 1000f), Mathf.RoundToInt(v[i].z * 1000f)); for (int s = 0; s < m.subMeshCount; s++) { var ix = m.GetTriangles(s); for (int i = 0; i + 2 < ix.Length; i += 3) { var k = (K(ix[i]), K(ix[i + 1]), K(ix[i + 2])); d.TryGetValue(k, out int c); d[k] = c + 1; } } return d; }
                        var A = Set((Mesh)f.GetValue(a)); var B = Set((Mesh)f.GetValue(b)); var lo = Vector3.one * 1e9f; var hi = -lo; int gone = 0, came = 0; float edge = 1e9f;
                        void See(Dictionary<(Vector3Int, Vector3Int, Vector3Int), int> X, Dictionary<(Vector3Int, Vector3Int, Vector3Int), int> Y, ref int n) { foreach (var kv in X) { Y.TryGetValue(kv.Key, out int c); if (c >= kv.Value) continue; n += kv.Value - c; foreach (var p in new[] { kv.Key.Item1, kv.Key.Item2, kv.Key.Item3 }) { var u = new Vector3(p.x, p.y, p.z) / 1000f; lo = Vector3.Min(lo, u); hi = Vector3.Max(hi, u); edge = Mathf.Min(edge, Mathf.Min(Mathf.Min(u.x, T - u.x), Mathf.Min(u.z, T - u.z))); } } }
                        See(A, B, ref gone); See(B, A, ref came); if (FcEnv("PSX_TD_LIST") != null) foreach (var (X, Y, w0) in new[] { (A, B, "A"), (B, A, "B") }) foreach (var kv in X) { Y.TryGetValue(kv.Key, out int c0); if (c0 >= kv.Value) continue; Vector3 W(Vector3Int k) => new Vector3(k.x, k.y, k.z) / 1000f + a.origin; Vector3 p0 = W(kv.Key.Item1), p1 = W(kv.Key.Item2), p2 = W(kv.Key.Item3); R.Append(string.Format(inv, "    {0} {1} mid ({2:0.00}, {3:0.00}, {4:0.00}) area {5:0.0000} m2 {6:0.000} {7:0.000} {8:0.000}\n", w0, name, (p0.x + p1.x + p2.x) / 3f, (p0.y + p1.y + p2.y) / 3f, (p0.z + p1.z + p2.z) / 3f, 0.5f * Vector3.Cross(p1 - p0, p2 - p0).magnitude, p0, p1, p2)); } if (gone + came == 0) continue; any = true; var o = a.origin;
                        R.Append(string.Format(inv, "  {0}: {1} triangles only in A, {2} only in B (of {3} / {4}); x {5:0.0}..{6:0.0}, y {7:0.0}..{8:0.0}, z {9:0.0}..{10:0.0}; nearest the border {11:0.0} m\n", name, gone, came, A.Values.Sum(), B.Values.Sum(), lo.x + o.x, hi.x + o.x, lo.y + o.y, hi.y + o.y, lo.z + o.z, hi.z + o.z, edge));
                    }
                    if (!any) R.Append("  every mesh has the same triangles\n");
                    // ...and what is not a mesh: the tile's lists and counts, its lattice, its trees, poles, signals and signs
                    int bad = 0; TdWalk("tile", a, b, R, ref bad, 0); var ra = CityTileCache.Read(FcEnv("PSX_TD_A"), tx, tz); var rb = CityTileCache.Read(FcEnv("PSX_TD_B"), tx, tz);
                    int la = 0, lb = 0, ld = 0; if (ra.lattice != null && rb.lattice != null) { foreach (var kv in ra.lattice) if (!rb.lattice.TryGetValue(kv.Key, out float v)) la++; else if (v != kv.Value) ld++; foreach (var k in rb.lattice.Keys) if (!ra.lattice.ContainsKey(k)) lb++; }
                    R.Append($"  lattice {ra.lattice?.Count} / {rb.lattice?.Count} corners: {la} only in A, {lb} only in B, {ld} at another height\n"); TdWalk("trees", ra.trees, rb.trees, R, ref bad, 0); var fm = typeof(CityTileCache.Decoded).GetField("meshes", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public); TdWalk("mesh", fm.GetValue(ra), fm.GetValue(rb), R, ref bad, 0); ra.Release(); rb.Release(); McDrop(a); McDrop(b);
                }
                Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "td_" + tag + ".txt"), R.ToString()); Console.WriteLine("[TD]\n" + R);
            }
            catch (Exception ex) { Debug.LogError("[TD] FAILED " + ex); code = 1; }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
