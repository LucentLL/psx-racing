using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>UPTOWN'S PICTURES, TILES AND PRICE (uptown-1224). Edit mode, the PC picture (PSX_HD=1), tiles built live but for one check.
    ///   PSX_UP_DO = pics,cost,tiles   PSX_UP_HOURS = noon,night,nightrain   PSX_UP_SPOTS = ids (all when empty)   PSX_UP_TAG
    ///   PSX_UP_EXTRA = "id ex ez eh tx tz th fov;..." in game metres   PSX_UP_TILES = a folder for the tile check (never a build's)
    /// Pictures: Screenshots/bldg/up_ID_HOUR_STATE_TAG.jpg, state old (tiles and look of before), off (the LAB row off on new tiles), new.
    /// Log: Screenshots/uptown/log_TAG.txt, last line UPTOWN OK / FAILED.</summary>
    public static partial class CityRefSpots
    {
        struct UpSpot { public string id; public Vector3 eye; public Quaternion rot; public float fov; }

        static void UpState(CityWorld world, string state, ref bool baked)
        {
            bool b = state != "old";
            if (b != baked) { baked = b; UptownFacades.Baked = b; world.DropAll(); }
            UptownFacades.Look = state == "new"; UptownFacades.Sync();
        }

        /// <summary>The wall numbers, ribs and lamps through a tile FILE and back, without a scene or a graphics card (CITYSIM or -nographics):
        /// PSX_UP_TILES = a folder, PSX_UP_TILELIST = "x,z;..", PSX_UP_SIM=1 in CITYSIM. Prints a line a tile.</summary>
        public static void RunUptownTiles()
        {
            var I = CultureInfo.InvariantCulture; string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable("PSX_UP_" + k); return string.IsNullOrEmpty(v) ? d : v; }
            string at = Env("TILES", ""); if (at.Length == 0) throw new System.Exception("PSX_UP_TILES is not set"); Directory.CreateDirectory(at);
            if (Env("SIM", "0") == "1") typeof(CityPropKit).GetField("BldgAssume")?.SetValue(null, true);
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map); int bad = 0, n = 0;
            foreach (var p in Env("TILELIST", "-10,18;-9,18;-9,19;-13,15").Split(';').Select(t => t.Split(',')))
            {
                int x = int.Parse(p[0], I), z = int.Parse(p[1], I); CityMeshes.UptownBases = CityMeshes.UptownBaseLamps = 0;
                var tm = CityMeshes.Build(map, trims, proc, x, z); var f = new List<Vector4>(); tm.buildings.GetUVs(1, f); string live = CityTileCache.DataHash(tm);
                CityTileCache.Write(CityTileCache.PathOf(at, x, z), x, z, CityTileCache.Encode(tm), null, null);
                var d = CityTileCache.Read(at, x, z, false); string why = d == null ? "no file" : d.error; var back = why == null ? CityTileCache.Apply(d) : null; var g = new List<Vector4>(); if (back != null) back.buildings.GetUVs(1, g);
                int off = f.Count == g.Count ? 0 : -1; for (int i = 0; off >= 0 && i < f.Count; i++) if (f[i].x != g[i].x || f[i].y != g[i].y || f[i].z != g[i].z || f[i].w != g[i].w) off++;
                bool same = back != null && off == 0 && live == CityTileCache.DataHash(back); if (!same) bad++; n++;
                System.Console.WriteLine($"[UptownTiles] {x},{z}: {(same ? "SAME" : "DIFFERENT")} {why}; {f.Count} wall corners, {off} read back otherwise; of a row {f.Count(v => v.w >= 4096f)}, ribs {f.Count(v => v.z < -8000f)}, " +
                                         $"room panes {f.Count(v => v.z < -3900f && v.z > -4100f)}; new bases {CityMeshes.UptownBases}, wall lamps {CityMeshes.UptownBaseLamps}; {UpPosts(tm)}; lamps {tm.lamps.Count} -> {(back == null ? -1 : back.lamps.Count)}");
            }
            System.Console.WriteLine($"[UptownTiles] {(bad == 0 && n > 0 ? "OK" : "FAILED")}: {n} tiles, {bad} differ");
            if (bad > 0 || n == 0) throw new System.Exception("UptownTiles: " + bad + " tiles differ");
        }

        /// <summary>What a rib, a ledge and a stone part bring along in finished tiles (no graphics card): color, normal against the triangle's own, uv,
        /// and the nine towers' places. PSX_UP_TILES = folder.</summary>
        public static void RunUptownRibs()
        {
            var I = CultureInfo.InvariantCulture; string at = System.Environment.GetEnvironmentVariable("PSX_UP_TILES"); var map = CityMap.Get(); var log = new StringBuilder();
            for (int n = 1; n <= UptownFacades.Towers; n++) { var f = map.footprints.FirstOrDefault(x => !(x.part && x.outline >= 0) && UptownFacades.Tower(x) == n); if (f != null) log.Append(string.Format(I, "tower {0}: {1:0.0}, {2:0.0}\n", n, f.centre.x, f.centre.y)); }
            var by = new SortedDictionary<string, (int n, float dot, float min, float up, Vector2 lo, Vector2 hi, Vector4 fac, Vector3 at, Vector3 nn)>();
            foreach (var file in Directory.GetFiles(at, "t*_*.bin"))
            {
                var xz = Path.GetFileNameWithoutExtension(file).Substring(1).Split('_'); var d = CityTileCache.Read(at, int.Parse(xz[0], I), int.Parse(xz[1], I), false); if (d == null || d.error != null) throw new System.Exception(file + ": " + (d == null ? "none" : d.error)); var tm = CityTileCache.Apply(d); var m = tm.buildings; if (m == null) continue;
                var v = m.vertices; var nn = m.normals; var c = m.colors32; var uv = m.uv; var fac = new List<Vector4>(); m.GetUVs(1, fac); if (c.Length != v.Length || fac.Count != v.Length) continue;
                for (int sub = 0; sub < m.subMeshCount; sub++)
                {
                    var t = m.GetTriangles(sub);
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        int a = t[i]; bool rib = fac[a].z < -8000f, part = !rib && (c[a].a >> 5) == 7 && (c[a].r & 1) == 0; if (!rib && !part) continue;
                        var tn = Vector3.Cross(v[t[i + 1]] - v[a], v[t[i + 2]] - v[a]).normalized; float dot = nn.Length == v.Length ? Vector3.Dot(tn, nn[a]) : -9f;
                        string key = $"sub {sub} {(rib ? fac[a].z < -8196f ? "ledge" : "rib  " : "part ")} color {c[a].r},{c[a].g},{c[a].b},{c[a].a}"; if (part) key = $"sub {sub} part, all colors";
                        if (!by.TryGetValue(key, out var q)) q = (0, 0f, 9f, 0f, uv[a], uv[a], fac[a], v[a] + tm.origin, nn.Length == v.Length ? nn[a] : default);
                        q.n++; q.dot += dot; q.min = Mathf.Min(q.min, dot); if (Mathf.Abs(tn.y) > 0.5f) q.up++; for (int k = 0; k < 3; k++) { q.lo = Vector2.Min(q.lo, uv[t[i + k]]); q.hi = Vector2.Max(q.hi, uv[t[i + k]]); } by[key] = q;
                    }
                }
            }
            foreach (var k in by) log.Append(string.Format(I, "{0}: {1} triangles, normal along the triangle {2:0.000} mean {3:0.000} worst, {4} level, uv {5} to {6}, first fac {7} at {8} normal {9}\n", k.Key, k.Value.n, k.Value.dot / k.Value.n, k.Value.min, k.Value.up, k.Value.lo, k.Value.hi, k.Value.fac, k.Value.at, k.Value.nn));
            Debug.Log("[UptownRibs]\n" + log); string outp = System.Environment.GetEnvironmentVariable("PSX_UP_OUT"); if (!string.IsNullOrEmpty(outp)) File.WriteAllText(outp, log.ToString());
        }

        /// <summary>The street posts of tiles in FILES against what those tiles draw, the neighbors' meshes too - no road model, no footprints: on a triangle of a road
        /// mesh (pavement, paint, crosswalks; within half a metre of its height), within 0.8 m of a bench, bin, planter or statue, within 1.0 m of a drawn wall at
        /// chest height, and under 4 m from another street post. PSX_UP_TILES = folders, | between them; PSX_UP_OUT = a file with a line a finding.</summary>
        public static void RunUptownPosts()
        {
            var I = CultureInfo.InvariantCulture; var all = new StringBuilder(); string outp = System.Environment.GetEnvironmentVariable("PSX_UP_OUT");
            foreach (var at in System.Environment.GetEnvironmentVariable("PSX_UP_TILES").Split('|'))
            {
                var T = new Dictionary<Vector2Int, (CityMeshes.TileMeshes tm, Vector3[] rv, int[] rt, Vector3[] bv, int[] bt)>(); int[] Tris(Mesh m) { var l = new List<int>(); for (int s = 0; m != null && s < m.subMeshCount; s++) l.AddRange(m.GetTriangles(s)); return l.ToArray(); }
                foreach (var f in Directory.GetFiles(at, "t*_*.bin"))
                {
                    var xz = Path.GetFileNameWithoutExtension(f).Substring(1).Split('_'); int x = int.Parse(xz[0], I), z = int.Parse(xz[1], I); var d = CityTileCache.Read(at, x, z, false); if (d == null || d.error != null) throw new System.Exception(f + ": " + (d == null ? "not there" : d.error));
                    var tm = CityTileCache.Apply(d); T[new Vector2Int(x, z)] = (tm, tm.roads != null ? tm.roads.vertices : new Vector3[0], Tris(tm.roads), tm.buildings != null ? tm.buildings.vertices : new Vector3[0], Tris(tm.buildings));
                }
                int posts = 0, road = 0, prop = 0, wall = 0, twin = 0, edge = 0, most = 0; var per = new List<int>();
                foreach (var kv in T)
                {
                    int here = 0;
                    foreach (var l in kv.Value.tm.lamps)
                    {
                        if (l.kind > 2 && !CityMeshes.IsAcornKind(l.kind)) continue; posts++; here++; var w = l.foot + kv.Value.tm.origin; bool onRoad = false, byProp = false, byWall = false, two = false; if (Mathf.Abs(kv.Key.x + 10) == 3 || Mathf.Abs(kv.Key.y - 17) == 3) edge++;
                        for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
                        {
                            if (!T.TryGetValue(kv.Key + new Vector2Int(dx, dz), out var o)) continue; float X = w.x - o.tm.origin.x, Z = w.z - o.tm.origin.z, Y = w.y - o.tm.origin.y;
                            for (int i = 0; i < o.rt.Length && !onRoad; i += 3)
                            {
                                Vector3 a = o.rv[o.rt[i]], b = o.rv[o.rt[i + 1]], c = o.rv[o.rt[i + 2]]; if (Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > X || Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < X || Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > Z || Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < Z) continue;
                                float e = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z); if (Mathf.Abs(e) < 1e-6f) continue; float u = ((X - a.x) * (c.z - a.z) - (c.x - a.x) * (Z - a.z)) / e, v = ((b.x - a.x) * (Z - a.z) - (X - a.x) * (b.z - a.z)) / e;
                                if (u < 0f || v < 0f || u + v > 1f) continue; onRoad = Mathf.Abs(a.y + u * (b.y - a.y) + v * (c.y - a.y) - Y) < 0.5f;
                            }
                            for (int i = 0; i < o.bt.Length && !byWall; i += 3)
                            {
                                Vector3 a = o.bv[o.bt[i]], b = o.bv[o.bt[i + 1]], c = o.bv[o.bt[i + 2]]; float lo = Mathf.Min(a.y, Mathf.Min(b.y, c.y)), hi = Mathf.Max(a.y, Mathf.Max(b.y, c.y)), up = Y + 1.2f; if (lo > up || hi < up) continue;
                                if (Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > X + 1f || Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < X - 1f || Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > Z + 1f || Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < Z - 1f) continue;
                                if (Mathf.Abs(Vector3.Cross(b - a, c - a).normalized.y) > 0.2f) continue; Vector2 p = new Vector2(a.x, a.z), q = p; foreach (var g in new[] { b, c }) { var h = new Vector2(g.x, g.z); if ((h - p).sqrMagnitude > (q - p).sqrMagnitude) q = h; }
                                var dd = q - p; float t = dd.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(new Vector2(X, Z) - p, dd) / dd.sqrMagnitude); byWall = (p + dd * t - new Vector2(X, Z)).magnitude < 1f;
                            }
                            foreach (var p in o.tm.props) if (p.length <= 0f && Mathf.Abs(p.pos.y - Y) < 2f && new Vector2(p.pos.x - X, p.pos.z - Z).magnitude < 0.8f) byProp = true;
                            foreach (var m in o.tm.lamps) { if (m.kind > 2 && !CityMeshes.IsAcornKind(m.kind)) continue; float r = new Vector2(m.foot.x - X, m.foot.z - Z).magnitude; if (r < 4f && !(dx == 0 && dz == 0 && m.foot == l.foot && m.head == l.head)) two = true; }
                        }
                        int same = kv.Value.tm.lamps.Count(m => m.foot == l.foot && (m.kind <= 2 || CityMeshes.IsAcornKind(m.kind))); if (same > 1) two = true;
                        if (onRoad) road++; if (byProp) prop++; if (byWall) wall++; if (two) twin++;
                        if (onRoad || byProp || byWall || two) all.Append(string.Format(I, "{0}\t{1}\t{2:0.00}\t{3:0.00}\t{4:0.00}\tkind {5}\t{6}{7}{8}{9}\n", Path.GetFileName(at), kv.Key, w.x, w.y, w.z, l.kind, onRoad ? "ROAD " : "", byProp ? "PROP " : "", byWall ? "WALL " : "", two ? "TWO" : ""));
                    }
                    per.Add(here); most = Mathf.Max(most, here);
                }
                System.Console.WriteLine(string.Format(I, "[UptownPosts] {0}: {1} tiles, {2} street posts ({3:0.0} a tile, most {4}); on a drawn road {5}, against a bench, bin or planter {6}, within 1 m of a drawn wall {7}, under 4 m from another post {8}; {9} stand in the outer ring of tiles, whose outer neighbors are not in the files", Path.GetFileName(at), T.Count, posts, per.Average(), most, road, prop, wall, twin, edge));
            }
            if (!string.IsNullOrEmpty(outp)) File.WriteAllText(outp, all.ToString());
        }

        /// <summary>LAMP SIDES counted (12-25): every tile where a road's line lies off the middle of its pavement - nowhere else can the two rules
        /// differ - its roads built and its lamps placed by both. PSX_UP_OUT = folder; PSX_UP_MINUTES; PSX_UP_TILELIST = these tiles only.
        /// The tiles in a shuffled order, so that a run that ends early is a fair sample. lamps.tsv, edges.tsv, tiles.tsv.</summary>
        public static void RunLampSides()
        {
            var I = CultureInfo.InvariantCulture; string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable("PSX_UP_" + k); return string.IsNullOrEmpty(v) ? d : v; }
            string at = Env("OUT", ""); if (at.Length == 0) throw new System.Exception("PSX_UP_OUT is not set"); Directory.CreateDirectory(at);
            if (Env("SIM", "0") == "1") typeof(CityPropKit).GetField("BldgAssume")?.SetValue(null, true);
            var clock = System.Diagnostics.Stopwatch.StartNew(); double minutes = double.Parse(Env("MINUTES", "60"), I);
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            var tiles = new HashSet<Vector2Int>(); var et = new StringBuilder("edge\tcls\toneway\tlanes\tlength\twidth\toff\tplaced\tpatchA\tpatchB\tname\n"); int off = 0; float ts = CityMeshes.TileSize;
            foreach (var e in map.edges)
            {
                float worst = 0f, L = 0f, P = 0f;
                for (float s = 0f; ; s = Mathf.Min(s + 8f, e.length))
                {
                    LineModel.ExtentsAlongOsm(e, s, out float eM, out float eP); float d = Mathf.Abs(eP - eM); if (d > worst) { worst = d; L = eM; P = eP; }
                    if (d > 0.02f) { var p = e.PointAt(s); for (int k = 0; k < 4; k++) tiles.Add(new Vector2Int(Mathf.FloorToInt((p.x + ((k & 1) == 0 ? -30f : 30f)) / ts), Mathf.FloorToInt((p.y + (k < 2 ? -30f : 30f)) / ts))); }
                    if (s >= e.length) break;
                }
                bool lampy = !(e.link || e.tunnel || e.bridge); if (worst > 0.6f && lampy) off++;
                et.Append(string.Format(I, "{0}\t{1}\t{2}\t{3}\t{4:0.0}\t{5:0.0}\t{6:0.00}\t{7}\t{8}\t{9}\t{10}\n", e.index, e.cls, e.oneway ? 1 : 0, e.lanes, e.length, L + P, worst, lampy ? 1 : 0, trims.patch[e.a] ? 1 : 0, trims.patch[e.b] ? 1 : 0, e.name));
            }
            File.WriteAllText(Path.Combine(at, "edges.tsv"), et.ToString());
            // (of those only the tiles a street with posts of its own runs through; less the ones an earlier run has done: PSX_UP_DONE = its tiles.tsv)
            var lit = new HashSet<Vector2Int>(); int all = tiles.Count;
            foreach (var e in map.edges)
                if (CityMeshes.ToolsStandsLamps(map, e))
                    for (float s = 0f; ; s = Mathf.Min(s + 4f, e.length)) { var p = e.PointAt(s); lit.Add(new Vector2Int(Mathf.FloorToInt(p.x / ts), Mathf.FloorToInt(p.y / ts))); if (s >= e.length) break; }
            tiles = lit; int can = tiles.Count;   // (every one: a street on its own middle line can have two posts in one spot as well)
            if (Env("DONE", "").Length > 0) foreach (var l in File.ReadAllLines(Env("DONE", ""))) { var q = l.Split('\t'); if (q.Length == 2) tiles.Remove(new Vector2Int(int.Parse(q[0], I), int.Parse(q[1], I))); }
            File.WriteAllText(Path.Combine(at, "count.txt"), $"{all} tiles touch an off-centre road; {can} tiles have a street with posts of its own, {tiles.Count} left to count\n");
            var list = tiles.OrderBy(t => t.x >= -13 && t.x <= -7 && t.y >= 14 && t.y <= 20 ? 0 : 1).ThenBy(t => unchecked((uint)((t.x * 73856093) ^ (t.y * 19349663)) * 2654435761u)).ToList();   // Uptown first
            if (Env("TILELIST", "").Length > 0) list = Env("TILELIST", "").Split(';').Select(t => t.Split(',')).Select(q => new Vector2Int(int.Parse(q[0], I), int.Parse(q[1], I))).ToList();
            System.Console.WriteLine($"[LampSides] {off} lamp streets of {map.edges.Length} edges lie more than 0.6 m off the middle; {tiles.Count} tiles can differ; {list.Count} to count; {clock.Elapsed.TotalSeconds:0} s");
            int n = 0, before = 0, after = 0;
            using (var lamps = new StreamWriter(Path.Combine(at, "lamps.tsv"))) using (var done = new StreamWriter(Path.Combine(at, "tiles.tsv")))
            {
                CityMeshes.LampPlaced = (e, s, side, kind, foot, bad) =>
                {
                    if (CityMeshes.LampSides) after++; else before++;
                    lamps.WriteLine(string.Format(I, "{0}\t{1}\t{2:0.00}\t{3}\t{4}\t{5:0.00}\t{6:0.00}\t{7}", CityMeshes.LampSides ? "new" : "old", e, s, side, kind, foot.x, foot.y, bad));
                };
                bool was = CityMeshes.LampSides; CityMeshes.ToolsLampsOnly = CityMeshes.LampSides = true;
                try
                {
                    foreach (var t in list)
                    {
                        if (clock.Elapsed.TotalMinutes > minutes) break;
                        CityMeshes.Build(map, trims, proc, t.x, t.y); n++; done.WriteLine(t.x + "\t" + t.y);
                        if (n % 250 == 0 || n == 20) { lamps.Flush(); done.Flush(); System.Console.WriteLine($"[LampSides] {n} of {list.Count} tiles, {clock.Elapsed.TotalSeconds:0} s, posts {before} -> {after}"); }
                    }
                }
                finally { CityMeshes.LampPlaced = null; CityMeshes.ToolsLampsOnly = false; CityMeshes.LampSides = was; }
            }
            System.Console.WriteLine($"[LampSides] END {n} of {list.Count} tiles, {clock.Elapsed.TotalSeconds:0} s, posts {before} -> {after}");
        }

        /// <summary>The street posts of a built tile against what is DRAWN, not against the road model they were placed by: how many stand on a triangle of
        /// the road mesh (within half a metre of its height: pavement, paint and crosswalks), and how many within 0.8 m of a bench, bin, planter or statue.</summary>
        static string UpPosts(CityMeshes.TileMeshes tm)
        {
            int posts = 0, on = 0, prop = 0; float near = 99f; var v = tm.roads != null ? tm.roads.vertices : new Vector3[0]; var tris = new List<int>();
            for (int s = 0; tm.roads != null && s < tm.roads.subMeshCount; s++) tris.AddRange(tm.roads.GetTriangles(s));
            foreach (var l in tm.lamps)
            {
                if (l.kind > 2 && !CityMeshes.IsAcornKind(l.kind)) continue; posts++;
                float x = l.foot.x, z = l.foot.z; bool hit = false;
                for (int i = 0; i < tris.Count && !hit; i += 3)
                {
                    Vector3 a = v[tris[i]], b = v[tris[i + 1]], c = v[tris[i + 2]];
                    if (Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > x || Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < x || Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > z || Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < z) continue;
                    float d = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z); if (Mathf.Abs(d) < 1e-6f) continue;
                    float u = ((x - a.x) * (c.z - a.z) - (c.x - a.x) * (z - a.z)) / d, w = ((b.x - a.x) * (z - a.z) - (x - a.x) * (b.z - a.z)) / d; if (u < 0f || w < 0f || u + w > 1f) continue;
                    hit = Mathf.Abs(a.y + u * (b.y - a.y) + w * (c.y - a.y) - l.foot.y) < 0.5f;
                }
                if (hit) on++;
                foreach (var p in tm.props) { if (p.length > 0f) continue; float r = new Vector2(p.pos.x - x, p.pos.z - z).magnitude; if (Mathf.Abs(p.pos.y - l.foot.y) < 2f && r < near) near = r; if (r < 0.8f && Mathf.Abs(p.pos.y - l.foot.y) < 2f) prop++; }
            }
            return $"posts {posts}, on a drawn road {on}, against a prop {prop} (nearest {near:0.0} m)";
        }

        public static void RunUptown1224()
        {
            var I = CultureInfo.InvariantCulture; int code = 0; var log = new StringBuilder(); var clock = System.Diagnostics.Stopwatch.StartNew();
            string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable("PSX_UP_" + k); return string.IsNullOrEmpty(v) ? d : v; }
            string root = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots"), dir = Path.Combine(root, "uptown");
            Directory.CreateDirectory(dir); Directory.CreateDirectory(Path.Combine(root, "bldg"));
            string tag = Env("TAG", "a"); string[] doing = Env("DO", "pics").Split(','), only = Env("SPOTS", "").Split(',').Where(s => s.Length > 0).ToArray();
            void Save() => File.WriteAllText(Path.Combine(dir, $"log_{tag}.txt"), log.ToString());
            try
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var output = Object.FindAnyObjectByType<PSXCameraOutput>(); if (output != null) output.height = TexShotHeight;
                TexturePrefs.Enhanced = true;
                var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get(); var sun = NightLookShots.FindSun(); var car = player.GetComponent<CarController>();
                foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                // the night as play has it: the world active, every lamp's view found in the push (as Night4ProdShots)
                typeof(CityWorld).GetMethod("OnEnable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(world, null);
                CarLights.OccAsync = false; CarLights.ToolOccSnap = true; StreetLights.N4ToolEdit = true; cam.farClipPlane = Mathf.Max(cam.farClipPlane, 1500f);
                UptownFacades.Look = true; UptownFacades.Sync();
                log.Append($"tier {UptownFacades.Tier} on {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}; HD wanted {TextureHD.Want}\n"); Save();
                if (UptownFacades.Tier != 2) throw new System.Exception("the HD wall arrays are not on (kit staged? PSX_HD=1?)");

                // ---- the tiles: baked, read back, against the same tiles built live ----
                if (doing.Contains("tiles"))
                {
                    string at = Env("TILES", ""); if (at.Length == 0) throw new System.Exception("PSX_UP_TILES is not set");
                    var list = Env("TILELIST", "-10,18;-9,18;-9,19;-13,15").Split(';').Select(t => t.Split(',')).Select(p => new Vector2Int(int.Parse(p[0], I), int.Parse(p[1], I))).ToList();
                    if (!CityTileBake.Bake(at, list, out string rep)) throw new System.Exception("bake: " + rep);
                    foreach (var t in list)
                    {
                        CityMeshes.UptownBases = CityMeshes.UptownBaseLamps = 0;
                        var tm = CityMeshes.Build(map, CityWorld.SharedTrims, CityWorld.SharedBuildings, t.x, t.y);
                        var d = CityTileCache.Read(at, t.x, t.y, false); string live = CityTileCache.DataHash(tm), read = d == null || d.error != null ? "not read" : CityTileCache.DataHash(CityTileCache.Apply(d));
                        var f = new List<Vector4>(); tm.buildings.GetUVs(1, f); int rows = f.Count(v => v.w >= 4096f), trim = f.Count(v => v.z < -8000f), glass = f.Count(v => v.z < -3900f && v.z > -4100f);
                        UptownFacades.Baked = false; var old = CityMeshes.Build(map, CityWorld.SharedTrims, CityWorld.SharedBuildings, t.x, t.y); UptownFacades.Baked = true;
                        log.Append($"TILE {t.x},{t.y}: live {live}, read back {read} {(live == read ? "SAME" : "DIFFERENT")}; building vertices {tm.buildings.vertexCount} (before {old.buildings.vertexCount}), of a row {rows}, trim {trim}, lobby glass {glass}; " +
                                   $"new bases {CityMeshes.UptownBases}, wall lamps {CityMeshes.UptownBaseLamps}; file {new FileInfo(CityTileCache.PathOf(at, t.x, t.y)).Length / 1024} KB\n");
                        if (live != read) code = 1;
                    }
                    Save();
                }

                // ---- the places ----
                Vector3 Lane(Vector2 q, string road, out Vector3 fwd, bool east)
                {
                    if (!Snap(map, q, road, out var e, out float s, out bool named) || !named) throw new System.Exception("no " + road);
                    var p = e.PointAt(s); var t = e.TangentAt(s).normalized; bool f = t.x >= 0f == east; if (!f) t = -t;
                    LineModel.ExtentsAlongOsm(e, s, out var minus, out var plus);
                    float curb = f ? minus - e.shr : plus - e.shl, off = Mathf.Clamp(curb - 1.8f, 0f, 5.3f);
                    fwd = new Vector3(t.x, 0f, t.y);
                    return new Vector3(p.x, e.YAt(s), p.y) + new Vector3(t.y, 0f, -t.x) * off;
                }
                var spots = new List<UpSpot>();
                var from = LL(35.22235, -80.85016); var to = LL(35.22862, -80.84100);
                for (int i = 0; i < 9; i++)
                {
                    var at = Lane(Vector2.Lerp(from, to, 0.015f + 0.97f * i / 8f), "Tryon", out var fwd, true) + Vector3.up * 1.15f;
                    spots.Add(new UpSpot { id = "drive" + i, eye = at, rot = Quaternion.LookRotation(fwd + Vector3.up * 0.09f), fov = 62f });
                    if (i % 2 == 1) for (int k = 0; k < 2; k++)
                        spots.Add(new UpSpot { id = "block" + i + (k == 0 ? "l" : "r"), eye = at, rot = Quaternion.LookRotation(Quaternion.AngleAxis(k == 0 ? -54f : 54f, Vector3.up) * fwd + Vector3.up * 0.16f), fov = 62f });
                }
                void Far(string id, double lat, double lon, string road, float lift, float fov)
                {
                    try
                    {
                        var at = Lane(LL(lat, lon), road, out _, true) + Vector3.up * lift; var c = LL(35.2262, -80.8440);
                        spots.Add(new UpSpot { id = id, eye = at, rot = Quaternion.LookRotation(new Vector3(c.x - at.x, 45f, c.y - at.z)), fov = fov });
                    }
                    catch (System.Exception ex) { log.Append($"{id}: {ex.Message}\n"); }
                }
                Far("sky277", 35.23363, -80.83582, "277", 1.4f, 60f);      // the inner loop, north side
                Far("sky77", 35.22700, -80.86208, "77", 1.4f, 60f);        // the freeway west of the center
                Far("skyfifth", 35.23801, -80.85467, "West 5th", 1.4f, 40f);
                Far("skynorth", 35.2391, -80.8273, "Tryon", 1.4f, 45f);
                // The places of the reference photos (their GPS, their driving direction; the lens and the camera's height are not known):
                // ph.. by day on Brooklyn Village Avenue toward Tryon and past it. n1 and n3 have no GPS: the place is an ESTIMATE from the towers in them.
                void Photo(string id, double lat, double lon, string road, float up)
                {
                    try { var at = Lane(LL(lat, lon), road, out var fwd, false) + Vector3.up * 1.4f; spots.Add(new UpSpot { id = id, eye = at, rot = Quaternion.LookRotation(fwd + Vector3.up * up), fov = 50f }); }
                    catch (System.Exception ex) { log.Append($"{id}: {ex.Message}\n"); }
                }
                Photo("ph03", 35.217904, -80.842297, "Brooklyn Village", 0f); Photo("ph06", 35.219688, -80.844254, "Brooklyn Village", 0f);
                Photo("ph10", 35.221104, -80.845834, "Brooklyn Village", 0f); Photo("ph12", 35.221797, -80.846609, "Brooklyn Village", 0f);
                Photo("ph17", 35.223352, -80.848370, "Brooklyn Village", 0f);
                Photo("phn1", 35.2252, -80.8466, "Tryon", 0.18f); Photo("phn3", 35.2274, -80.8427, "Tryon", 0.10f);
                foreach (var x in Env("EXTRA", "").Split(';'))
                {
                    var q = x.Split(' '); if (q.Length < 8) continue; float F(int k) => float.Parse(q[k], I);
                    Vector3 P(float px, float h, float pz) => new Vector3(px, CityElevation.GroundY(map, px, pz) + h, pz);
                    var a = P(F(1), F(3), F(2)); spots.Add(new UpSpot { id = q[0], eye = a, rot = Quaternion.LookRotation(P(F(4), F(6), F(5)) - a), fov = F(7) });
                }
                if (only.Length > 0) spots.RemoveAll(s => !only.Contains(s.id));
                bool baked = true;
                void At(string h)
                {
                    bool rain = h.EndsWith("rain"); int hour = HourOf(rain ? h.Substring(0, h.Length - 4) : h);
                    RaceHandoff.CalendarDay = 0; RaceHandoff.WeatherOverride = rain ? (int)Weather.Rain : (int)Weather.Clear; TimeOfDay.Apply(hour, sun);
                    var g = Object.FindAnyObjectByType<PSXGlobals>(); if (g != null) g.Apply();
                    var t = TimeOfDay.At(hour); NightGlow.PreviewAll(t.lightsOn);
                    foreach (var l in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) l.PreviewBuild(t.lightsOn);
                    PSXTexDecode.StampAll(); CarLights.PushGlobals(); CityDeckLook.Push(); UptownFacades.Sync();
                }
                void Stand(UpSpot s)
                {
                    world.EnsureRing(s.eye, 3); Physics.SyncTransforms();
                    var fl = Vector3.ProjectOnPlane(s.rot * Vector3.forward, Vector3.up).normalized;
                    if (car != null) car.TeleportTo(s.eye - Vector3.up * 0.8f - fl * 2.2f, Quaternion.LookRotation(fl));
                    cam.fieldOfView = s.fov; cam.transform.SetPositionAndRotation(s.eye, s.rot);
                    if (TimeOfDay.At(TimeOfDay.Current).lightsOn) StreetLights.N4PrepareNow(true, false);
                    StreetLights.Push(s.eye, s.rot * Vector3.forward); CarLights.PushGlobals();
                }
                string[] hours = Env("HOURS", "noon,night,nightrain").Split(',');
                if (doing.Contains("pics"))   // (a state at a time: its tiles stay for the next spot)
                    foreach (var state in Env("STATES", "old,new").Split(','))
                    {
                        UpState(world, state, ref baked);
                        foreach (var s in spots)
                        {
                            bool ph = s.id.StartsWith("ph"); if (ph && state != "new") continue;   // beside a photo: the new look only, by the photo's own light
                            Stand(s);
                            foreach (var h in hours)
                            {
                                if (ph && (h == "noon") == s.id.StartsWith("phn")) continue;
                                At(h); Stand(s);
                                if (h.EndsWith("rain")) WeatherFx.Preview(Weather.Rain, cam, 2.5f);
                                HmPcShot(cam, $"up_{s.id}_{h}_{state}_{tag}", s.eye, s.rot, log); Save();
                                // (PSX_UP_COSTAT = ids: the price on this state's tiles, the city built once for both)
                                if (Env("COSTAT", "").Split(',').Contains(s.id)) { log.Append(UpCost(cam, int.Parse(Env("ROUNDS", "60"), I), $"{s.id} {h} on {state} tiles")); UptownFacades.Look = state == "new"; UptownFacades.Sync(); Save(); }
                            }
                            log.Append(string.Format(I, "{0} {1}: eye ({2:0.0}, {3:0.0}, {4:0.0}) after {5:0} s\n", s.id, state, s.eye.x, s.eye.y, s.eye.z, clock.Elapsed.TotalSeconds)); Save();
                        }
                    }
                if (doing.Contains("cost"))
                {
                    int rounds = int.Parse(Env("ROUNDS", "60"), I);
                    foreach (var s in spots)
                        foreach (var h in hours)
                        {
                            foreach (var tiles in new[] { "old", "new" })
                            {
                                UpState(world, tiles, ref baked); Stand(s); At(h); Stand(s);
                                HmPcShot(cam, $"up_cost_{s.id}_{h}_{tiles}_{tag}", s.eye, s.rot, log);
                                log.Append(UpCost(cam, rounds, $"{s.id} {h} on {tiles} tiles"));
                                Save();
                            }
                        }
                }
                log.Append((code == 0 ? "UPTOWN OK " : "UPTOWN FAILED ") + clock.Elapsed.TotalSeconds.ToString("0", I) + " s\n");
            }
            catch (System.Exception ex) { log.Append("UPTOWN FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally { RaceHandoff.WeatherOverride = -1; Save(); Debug.Log("[Uptown]\n" + log); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>A FEW BLOCKS WITHOUT THE CITY: the tiles out of files (RunUptownTiles, built offline: PSX_UP_TILES = the new ones,
        /// PSX_UP_OLDTILES = those before), the map only parsed - no heights solved, no skyline, trees, signs or signals. For walls, bases
        /// and lamps, not for a whole street view. PSX_UP_SPOTS, HOURS, STATES, TAG, COSTAT, ROUNDS as above; EXTRA is not read.</summary>
        public static void RunUptownSmall()
        {
            var I = CultureInfo.InvariantCulture; int code = 0; var log = new StringBuilder(); var clock = System.Diagnostics.Stopwatch.StartNew();
            string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable("PSX_UP_" + k); return string.IsNullOrEmpty(v) ? d : v; }
            string root = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots"), dir = Path.Combine(root, "uptown"), tag = Env("TAG", "s");
            Directory.CreateDirectory(dir); Directory.CreateDirectory(Path.Combine(root, "bldg"));
            void Save() => File.WriteAllText(Path.Combine(dir, $"log_{tag}.txt"), log.ToString());
            void Say(string t) { log.Append($"{clock.Elapsed.TotalSeconds:0} s: {t}\n"); Save(); }
            const System.Reflection.BindingFlags NP = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
            try
            {
                // (12-25: a sandbox whose scripts were not linked to its scenes drew pictures that meant nothing)
                int scripts = 0, linked = 0; foreach (var g in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets/PSXRacing/Scripts" })) { var ms = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(g)); scripts++; if (ms != null && ms.GetClass() != null) linked++; }
                Say($"{linked} of {scripts} scripts linked"); if (linked < scripts / 4) throw new System.Exception("the scripts are not linked: this box shows nothing true");
                if (Env("HOLD", "") != "" && File.Exists(Env("HOLD", ""))) throw new System.OperationCanceledException("his game runs: not begun");
                // the map as far as its footprints and road lines, and no further
                CityMap map = null; System.Action<CityMap, string> stage = (m, what) => { if (what == "parsed") map = m; };
                CityHeights.Stage += stage;
                try { while (map == null && !CityMap.Step()) { } }
                finally { CityHeights.Stage -= stage; }
                if (map == null) throw new System.Exception("the map did not parse");
                typeof(CityMap).GetField("loading", NP).SetValue(null, null); typeof(CityMap).GetField("loaded", NP).SetValue(null, map);
                Say($"map parsed, {map.footprints.Length} footprints, no heights");

                UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/Charlotte.unity");
                var cam = GameObject.Find("PSXCamera").GetComponent<Camera>(); var player = GameObject.Find("RX-7 Player");
                foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) c.enabled = false;
                foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                foreach (var c in player.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                foreach (var cv in Object.FindObjectsByType<CockpitView>(FindObjectsInactive.Exclude)) cv.PreviewShow(false);
                var output = Object.FindAnyObjectByType<PSXCameraOutput>(); if (output != null) output.height = TexShotHeight;
                TexturePrefs.Enhanced = true; hmTreesHidden = true;
                var world = Object.FindAnyObjectByType<CityWorld>(); var sun = NightLookShots.FindSun();
                typeof(CityWorld).GetMethod("OnEnable", NP).Invoke(world, null);
                CarLights.OccAsync = false; CarLights.ToolOccSnap = true; StreetLights.N4ToolEdit = true; cam.farClipPlane = Mathf.Max(cam.farClipPlane, 1500f);
                CityPropKit.Prime(); UptownFacades.Look = true; UptownFacades.Sync();
                Say($"scene open; tier {UptownFacades.Tier} on {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}; HD wanted {TextureHD.Want}");
                if (UptownFacades.Tier != 2) throw new System.Exception("the HD wall arrays are not on (kit staged? PSX_HD=1?)");

                // the places: a road and a side of it, the eye over the road surface that stands there
                var places = new List<(string id, Vector2 at, string road, bool east, float yaw, float up, float fov)>();
                var from = LL(35.22235, -80.85016); var to = LL(35.22862, -80.84100);
                for (int i = 0; i < 9; i++)
                {
                    var at = Vector2.Lerp(from, to, 0.015f + 0.97f * i / 8f); places.Add(("drive" + i, at, "Tryon", true, 0f, 0.09f, 62f));
                    places.Add(("foot" + i + "l", at, "Tryon", true, -52f, 0.02f, 62f)); places.Add(("foot" + i + "r", at, "Tryon", true, 52f, 0.02f, 62f));   // the ground floors, at a driver's eye
                    places.Add(("chase" + i, at, "Tryon", true, 0f, -0.10f, 62f));   // the chase camera's height, at the curb: the lamps' pools on the ground
                    if (i % 2 == 1) { places.Add(("block" + i + "l", at, "Tryon", true, -54f, 0.16f, 62f)); places.Add(("block" + i + "r", at, "Tryon", true, 54f, 0.16f, 62f)); }
                }
                // (eight frames in a row at 40 mph and 60 frames a second, at two places 200 m apart: does a window flicker from one to the next?)
                for (int i = 0; i < 2; i++) places.Add(("roll" + (i + 1), Vector2.Lerp(from, to, 0.13625f) + (to - from).normalized * (200f * i), "Tryon", true, 0f, 0.09f, 62f));
                void Ph(string id, double la, double lo, string road, float up) => places.Add((id, LL(la, lo), road, false, 0f, up, 50f));
                Ph("ph03", 35.217904, -80.842297, "Brooklyn Village", 0f); Ph("ph06", 35.219688, -80.844254, "Brooklyn Village", 0f); Ph("ph10", 35.221104, -80.845834, "Brooklyn Village", 0f);
                Ph("ph12", 35.221797, -80.846609, "Brooklyn Village", 0f); Ph("ph17", 35.223352, -80.848370, "Brooklyn Village", 0f);
                Ph("phn1", 35.2252, -80.8466, "Tryon", 0.18f); Ph("phn3", 35.2274, -80.8427, "Tryon", 0.10f);
                Ph("out1", 35.22035, -80.81230, "Central", 0.05f);   // outside Uptown (state "out": the look on, tiles from PSX_UP_OUTTILES): what it costs where it draws nothing
                string[] only = Env("SPOTS", "").Split(',').Where(x => x.Length > 0).ToArray(), hours = Env("HOURS", "noon,night").Split(',');
                // (dockN: the N-th roll-up door from the middle of Tryon, whole in the frame; towerN: that tower from the nearest free stretch of Tryon)
                for (int i = 1; i <= 3; i++) places.Add(("dock" + i, default, "", true, 0f, 0f, 62f));
                for (int i = 1; i <= UptownFacades.Towers; i++) places.Add(("tower" + i, default, "Tryon", true, 0f, 0f, 70f));
                // (wallC_D: a wall of atlas column C from D metres, square on, a driver's eye over the ground there; "walls" = every column at 10, 30 and 100 m)
                foreach (int c in new[] { 0, 1, 2, 3, 4, 5, 6, 8, 9, 10, 11, 12, 13, 14, 15 }) foreach (int m in new[] { 10, 30, 100 }) places.Add(($"wall{c}_{m}", default, "", true, 0f, 0f, 62f));
                // (walls30: every column from 30 m; walls1_30: those from 30 m of the columns after the 1)
                var every = places; string[] Ids(string id) => !id.StartsWith("walls") ? new[] { id } : every.Where(x => x.id.StartsWith("wall") && (id == "walls" || x.id.EndsWith("_" + id.Substring(5)))).Select(x => x.id).ToArray();
                var faces = new Dictionary<int, List<(Vector3 c, Vector3 n, float area)>>(); var stand = new Dictionary<int, (Vector3 c, Vector3 n)>();
                void Faces(CityMeshes.TileMeshes tm)
                {
                    if (tm.buildings == null) return; var v = tm.buildings.vertices; var nn = tm.buildings.normals; var col = tm.buildings.colors32; var fac = new List<Vector4>(); tm.buildings.GetUVs(1, fac); if (col.Length != v.Length || fac.Count != v.Length) return;
                    for (int i = 0; i + 3 < v.Length; i++)
                    {
                        // (a neighbor's wall: its row in the wall code; the towers have their own spots)
                        if (Mathf.Abs(nn[i].y) > 0.1f || fac[i].w < 0f || fac[i].z < -1f || Mathf.Floor((fac[i].w + 0.5f) / 4096f) < 9.5f) continue;
                        if ((nn[i + 1] - nn[i]).sqrMagnitude > 1e-4f || (nn[i + 2] - nn[i]).sqrMagnitude > 1e-4f || (nn[i + 3] - nn[i]).sqrMagnitude > 1e-4f) continue;
                        var b = new Bounds(v[i], Vector3.zero); for (int k = 1; k < 4; k++) b.Encapsulate(v[i + k]); float wide = new Vector2(b.size.x, b.size.z).magnitude; if (wide < 8f || b.size.y < 9f) continue;
                        int look = ((col[i].r & 1) << 3) | (col[i].a >> 5); if (!faces.TryGetValue(look, out var l)) faces[look] = l = new List<(Vector3, Vector3, float)>();
                        l.Add((new Vector3(b.center.x, b.min.y, b.center.z) + tm.origin, nn[i].normalized, Mathf.Min(wide, 30f) * Mathf.Min(b.size.y, 30f))); i += 3;
                    }
                }
                bool EyeAt((Vector3 c, Vector3 n) w, float m, out Vector3 at)
                {
                    at = w.c + w.n * m; var down = Physics.RaycastAll(new Vector3(at.x, w.c.y + 60f, at.z), Vector3.down, 120f); if (down.Length == 0) return false;
                    at.y = down.Max(h => h.point.y); if (at.y > w.c.y + 2f || at.y < w.c.y - 12f) return false; at.y += 1.7f; return !Physics.Linecast(w.c + w.n * 0.4f + Vector3.up * 5f, at);
                }
                var doors = new List<(Vector3 c, Vector3 n)>(); var mid = Vector2.Lerp(from, to, 0.4f);
                void Doors(CityMeshes.TileMeshes tm)
                {
                    if (tm.buildings == null) return; var v = tm.buildings.vertices; var uv = tm.buildings.uv; var nn = tm.buildings.normals;
                    for (int i = 0; i + 3 < v.Length; i++)
                    {
                        bool door = true; for (int k = 0; k < 4 && door; k++) door = uv[i + k].x > 0.4821f && uv[i + k].x < 0.4827f && uv[i + k].y > 0.7722f && uv[i + k].y < 0.7727f; if (!door) continue;
                        var b = new Bounds(v[i], Vector3.zero); for (int k = 1; k < 4; k++) b.Encapsulate(v[i + k]);
                        float wide = new Vector2(b.size.x, b.size.z).magnitude; if (wide > 3.5f && wide < 4.1f && b.size.y > 2.3f && Mathf.Abs(nn[i].y) < 0.2f) { doors.Add((b.center + tm.origin, nn[i].normalized)); i += 3; }
                    }
                }

                bool noMirror = false, rooms = false; float art = 0f, light = 0f, stoneK = 0f, steep = 0f, boxes = 0f; Texture mass = null;
                // (the owner plays: the runner lays a file down, and nothing is drawn until it is gone)
                bool Held() => Env("HOLD", "") != "" && File.Exists(Env("HOLD", ""));
                // (the card's memory is his too: this editor ends itself in order, exit code 7; started again with PSX_UP_RESUME=1 it leaves out what is there)
                void Free() { if (Held()) throw new System.OperationCanceledException("his game runs: this editor ends, the run goes on later"); }
                bool Priced(string id) => Env("COSTAT", "").Split(',').Contains(id);
                bool Done(string id, string h, string state) => Env("RESUME", "") == "1" && File.Exists(Path.Combine(root, "bldg", $"up_{id}_{h}_{state}_{tag}.jpg")) && (!Priced(id) || File.Exists(Path.Combine(dir, $"cost_{id}_{h}_{state}_{tag}.txt")));
                bool partsSeen = false;
                // (a material whose column 7 parts are on with their texture gone draws every rib, pier and cornice at 0.43 of its light: no picture
                // of it counts. After the first picture: the HD look goes on with it)
                void Parts()
                {
                    if (partsSeen) return; partsSeen = true; int n = 0;
                    foreach (var m in Resources.FindObjectsOfTypeAll<Material>().Where(m => m.HasProperty("_FacadePartsOn") && m.name.StartsWith("CityFacadeGlass")))
                    {
                        bool partsOn = m.GetFloat("_FacadePartsOn") > 0.5f, there = m.GetTexture("_FacadeParts") != null; n++;
                        Say($"PARTS {m.name}: {(partsOn ? "on" : "off")}, texture {(there ? "there" : "none")}, HD arrays {m.GetFloat("_FacadeHDArr"):0}, main {(m.mainTexture == null ? "none" : m.mainTexture.name)}");
                        if (partsOn && !there) throw new System.Exception("column 7's parts are on without their texture in " + m.name);
                    }
                    if (n == 0) throw new System.Exception("no facade material found: the parts check saw nothing");
                }
                void At(int hour)
                {
                    Free();
                    RaceHandoff.CalendarDay = 0; RaceHandoff.WeatherOverride = (int)Weather.Clear; TimeOfDay.Apply(hour, sun);
                    var g = Object.FindAnyObjectByType<PSXGlobals>(); if (g != null) g.Apply();
                    NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn); PSXTexDecode.StampAll(); CarLights.PushGlobals(); CityDeckLook.Push(); UptownFacades.Sync();
                    if (mass == null) mass = Shader.GetGlobalTexture("_UptownMass"); Shader.SetGlobalFloat("_UptownRooms", rooms ? 1f : 0f); Shader.SetGlobalFloat("_UptownOldArt", art); Shader.SetGlobalFloat("_PSXIdMask", light); Shader.SetGlobalFloat("_UptownStoneK", stoneK); Shader.SetGlobalFloat("_UptownSteep", steep); Shader.SetGlobalFloat("_UptownBoxes", boxes);
                    if (Env("RELIEF", "") != "") Shader.SetGlobalFloat("_PSXHDFrame", Env("RELIEF", "") == "1" ? 1f : 0f);   // (street5-1225's cure of the mirrored relief, where the shader has it)
                    if (mass != null) Shader.SetGlobalTexture("_UptownMass", noMirror ? Texture2D.blackTexture : mass);   // (no box in it: every pane keeps its own look)
                }
                // PSX_UP_PASSES = "spots@hours@states;.." one after the other in one start; a state "off" = the new tiles with the LAB row off, "nomirror" = new without the traced neighbors in the panes, "rooms" = new with a ceiling line in the lit offices, "keep" = new light and glass over today's wall art, "all" = the new art on every wall, "sun" and "albedo" = the light taken apart (PSX/Lit _PSXIdMask 5 and 6)
                string passes = Env("PASSES", ""); if (passes.Length == 0) passes = Env("SPOTS", "") + "@" + Env("HOURS", "noon,night") + "@" + Env("STATES", "new,old"); string stoodUp = "";
                foreach (var (pass, state) in passes.Split(';').SelectMany(x => { var q = x.Split('@'); return q[2].Split(',').Select(st => (q, st)); }))
                {
                    only = pass[0].Split(',').Where(x => x.Length > 0).ToArray(); hours = pass[1].Split(','); Say($"pass {string.Join("@", pass)}: {state}");
                    places = only.Length == 0 ? every : only.SelectMany(Ids).Select(id => every.FirstOrDefault(x => x.id == id)).Where(x => x.id != null).ToList();   // in the order asked for
                    if (places.All(x => hours.All(h => Done(x.id, h, state)))) { Say("  all there already"); continue; }
                    bool fresh = !state.StartsWith("old"); noMirror = state == "nomirror"; steep = state == "uncured" ? 1f : 0f; boxes = state == "box8" || steep > 0f ? 8f : state == "box3" ? 3f : 0f; rooms = state == "rooms"; art = state == "keep" ? 1f : state == "all" ? 2f : 0f; stoneK = state.StartsWith("stone") ? int.Parse(state.Substring(5), I) / 100f : 0f; light = state == "sun" ? 5f : state == "albedo" ? 6f : state == "normal" ? 7f : 0f; string folder = Env(state.StartsWith("out") ? "OUTTILES" : fresh ? "TILES" : "OLDTILES", ""); int all = state.StartsWith("out") ? 1 : int.Parse(Env("TILECOUNT", "1"), I); var wait = System.Diagnostics.Stopwatch.StartNew();
                    int Have() => folder.Length > 0 && Directory.Exists(folder) ? Directory.GetFiles(folder, "t*_*.bin").Length : 0;
                    while (Have() < all && wait.Elapsed.TotalMinutes < 12) System.Threading.Thread.Sleep(2000);   // (they may still be building beside this run)
                    if (Have() < all) throw new System.Exception($"{Have()} of {all} tiles in {folder}"); if (wait.Elapsed.TotalSeconds > 1) System.Threading.Thread.Sleep(3000);
                    int stood = 0; bool again = stoodUp != folder; if (again) world.DropFiles(); if (again && fresh) { doors.Clear(); faces.Clear(); stand.Clear(); }
                    foreach (var f in again ? Directory.GetFiles(folder, "t*_*.bin") : new string[0])
                    {
                        var xz = Path.GetFileNameWithoutExtension(f).Substring(1).Split('_'); int x = int.Parse(xz[0], I), z = int.Parse(xz[1], I);
                        Free(); var d = CityTileCache.Read(folder, x, z, false); if (d == null || d.error != null) throw new System.Exception($"tile {x},{z}: {(d == null ? "not there" : d.error)}");
                        var tm = CityTileCache.Apply(d); if (fresh) { Doors(tm); Faces(tm); } world.StandFile(x, z, tm); stood++;
                    }
                    stoodUp = folder; if (fresh && again) { doors.Sort((a, b) => (new Vector2(a.c.x, a.c.z) - mid).sqrMagnitude.CompareTo((new Vector2(b.c.x, b.c.z) - mid).sqrMagnitude)); Say($"{doors.Count} dock doors in these tiles"); }
                    Physics.SyncTransforms(); UptownFacades.Look = fresh && !state.EndsWith("off"); UptownFacades.Sync(); Say($"{state}: {stood} tiles stood up from {folder}");
                    if (fresh && stand.Count == 0 && places.Any(x => x.id.StartsWith("wall")))
                        foreach (var kv in faces.OrderBy(k => k.Key))
                        {
                            int most = 0; foreach (var w in kv.Value.OrderByDescending(x => x.area).Take(400)) { int n = 0; foreach (float m in new[] { 10f, 30f, 100f }) if (EyeAt((w.c, w.n), m, out _)) n++; if (n > most) { most = n; stand[kv.Key] = (w.c, w.n); if (n == 3) break; } }
                            Say($"wall column {kv.Key}: {kv.Value.Count} faces, one with {most} of 3 distances free");
                        }
                    foreach (var s in places)
                    {
                        if (s.id.StartsWith("ph") && state == "old") continue;
                        if (s.id.StartsWith("wall"))
                        {
                            var cd = s.id.Substring(4).Split('_'); if (!stand.TryGetValue(int.Parse(cd[0], I), out var w)) { Say(s.id + ": no such wall in these tiles"); continue; }
                            if (!EyeAt(w, float.Parse(cd[1], I), out var from1)) { Say(s.id + ": not free"); continue; }
                            var look1 = Quaternion.LookRotation(w.c + Vector3.up * 6f - from1);
                            foreach (var h in hours)
                            {
                                if (Done(s.id, h, state)) continue;
                                cam.fieldOfView = s.fov; cam.transform.SetPositionAndRotation(from1, look1); int hour = HourOf(h); At(hour); if (TimeOfDay.At(hour).lightsOn) StreetLights.N4PrepareNow(true, false);
                                StreetLights.Push(from1, look1 * Vector3.forward); CarLights.PushGlobals(); HmPcShot(cam, $"up_{s.id}_{h}_{state}_{tag}", from1, look1, log); Save(); Parts();
                            }
                            continue;
                        }
                        Vector2 q, t; Vector3? aim = null;
                        if (s.id.StartsWith("dock"))
                        {
                            // (nine metres out and three aside, nothing between; the N-th door that can be seen so)
                            int want = s.id[4] - '0'; bool got = false; q = t = default;
                            foreach (var o in doors)
                            {
                                var c = o.c + o.n * 9f + Vector3.Cross(Vector3.up, o.n) * 3f; if (Physics.Linecast(o.c + o.n * 0.3f, c)) continue;
                                if (--want > 0) continue; q = new Vector2(c.x, c.z); t = new Vector2(-o.n.x, -o.n.z).normalized; aim = o.c + Vector3.up * 0.4f; got = true; break;
                            }
                            if (!got) { Say(s.id + ": no such door in sight"); continue; }
                        }
                        else if (s.id.StartsWith("tower"))
                        {
                            int n = s.id[5] - '0'; bool seen = n != 6 && n != 8; q = t = default; float best = float.MaxValue; var f = map.footprints.FirstOrDefault(x => !(x.part && x.outline >= 0) && UptownFacades.Tower(x) == n);
                            if (f == null) { Say(s.id + ": not on the map"); continue; }
                            for (int i = 0; i <= 60; i++)
                                {
                                    // (the two that Tryon does not see: from any street within 250 m)
                                    var at = seen ? Vector2.Lerp(from, to, i / 60f) : f.centre + new Vector2(Mathf.Cos(i * 0.7f), Mathf.Sin(i * 0.7f)) * (90f + i * 2.5f);
                                    if (!Snap(map, at, seen ? "Tryon" : "", out var e1, out float a1, out bool n1) || seen && !n1) continue;
                                    var c = e1.PointAt(a1); float off = Mathf.Abs((c - f.centre).magnitude - 130f); if (off >= best) continue;
                                    var top = new Vector3(f.centre.x, 0f, f.centre.y); var down = Physics.RaycastAll(new Vector3(c.x, 400f, c.y), Vector3.down, 600f); if (down.Length == 0) continue;
                                    var low1 = down.OrderBy(h => h.point.y).First().point + Vector3.up * 1.3f; top.y = low1.y + 45f;
                                    if (Physics.Raycast(low1, top - low1, out var hit, 600f) && (new Vector2(hit.point.x, hit.point.z) - f.centre).magnitude > 60f) continue;
                                    best = off; q = c; t = (f.centre - c).normalized; aim = top;
                                }
                            if (best == float.MaxValue) { Say(s.id + ": not in sight from a street"); continue; }
                        }
                        else
                        {
                            if (!Snap(map, s.at, s.road, out var e, out float arc, out bool named) || !named) { Say(s.id + ": no " + s.road); continue; }
                            var p = e.PointAt(arc); t = e.TangentAt(arc).normalized; if (t.x >= 0f != s.east) t = -t;
                            q = p + new Vector2(t.y, -t.x) * (s.id.StartsWith("chase") ? 6.2f : 4f);
                        }
                        var hits = Physics.RaycastAll(new Vector3(q.x, 400f, q.y), Vector3.down, 600f);
                        if (hits.Length == 0) { Say(s.id + ": no ground under it"); continue; }
                        float low = hits.Min(h => h.point.y), y = hits.Where(h => h.point.y < low + 0.8f).Max(h => h.point.y);
                        var eye = new Vector3(q.x, y + (s.id.StartsWith("chase") ? 2.4f : 1.25f), q.y); var fwd = Quaternion.AngleAxis(s.yaw, Vector3.up) * new Vector3(t.x, 0f, t.y); var rot = Quaternion.LookRotation(aim.HasValue ? aim.Value - eye : fwd + Vector3.up * s.up);
                        foreach (var h in hours)
                        {
                            if (s.id.StartsWith("ph") && (h == "noon") == s.id.StartsWith("phn")) continue;
                            if (Done(s.id, h, state)) continue;
                            cam.fieldOfView = s.fov; cam.transform.SetPositionAndRotation(eye, rot); int hour = HourOf(h); At(hour);
                            if (TimeOfDay.At(hour).lightsOn) StreetLights.N4PrepareNow(true, false);
                            StreetLights.Push(eye, rot * Vector3.forward); CarLights.PushGlobals();
                            HmPcShot(cam, $"up_{s.id}_{h}_{state}_{tag}", eye, rot, log); Save(); Parts();
                            for (int n = 1; s.id.StartsWith("roll") && n < 8; n++)
                            {
                                var on = eye + new Vector3(t.x, 0f, t.y) * (n * 17.88f / 60f); StreetLights.Push(on, rot * Vector3.forward);
                                HmPcShot(cam, $"up_{s.id}_{h}_{state}f{n}_{tag}", on, rot, log);
                            }
                            if (Priced(s.id))
                            {
                                string what = $"{s.id} {h} on {state} tiles, no trees", other = Env("COSTSHADER", "");
                                string cost = other.Length > 0 ? UpShaderCost(cam, other, what, Path.Combine(dir, $"shader_{s.id}_{h}_{tag}_")) : UpCost(cam, int.Parse(Env("ROUNDS", "60"), I), what); System.Threading.Thread.Sleep(7000);
                                if (Held()) cost = "VOID (his game started in these seconds) " + cost; else File.WriteAllText(Path.Combine(dir, $"cost_{s.id}_{h}_{state}_{tag}.txt"), cost);
                                log.Append(cost); UptownFacades.Look = fresh && !state.EndsWith("off"); UptownFacades.Sync(); Save();
                            }
                        }
                        Say(string.Format(I, "{0} {1}: eye ({2:0.0}, {3:0.0}, {4:0.0})", s.id, state, eye.x, eye.y, eye.z));
                    }
                }
                Say("UPTOWN OK");
            }
            catch (System.OperationCanceledException ex) { log.Append(ex.Message + "\n"); code = 7; }
            catch (System.Exception ex) { log.Append("UPTOWN FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally { RaceHandoff.WeatherOverride = -1; hmTreesHidden = false; Save(); Debug.Log("[Uptown]\n" + log); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>What everyone pays for the longer shader, the look OFF: every material of the scene with PSX/Lit and with another shader file
        /// (PSX_UP_COSTSHADER, a copy from before the branch, only in the test project) in turns of twenty frames, the first three after a change left
        /// out. Three pictures: the shader as it is, the other one, as it is again.</summary>
        static string UpShaderCost(Camera cam, string other, string what, string pic)
        {
            var I = CultureInfo.InvariantCulture; string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable("PSX_UP_" + k); return string.IsNullOrEmpty(v) ? d : v; }
            Shader now = Shader.Find("PSX/Lit"), before = Shader.Find(other); if (now == null || before == null) return $"COST {what}: no shader {other}\n";
            UptownFacades.Look = false; UptownFacades.Sync(); StreetLights.Push(cam.transform.position, cam.transform.forward);
            var mats = Resources.FindObjectsOfTypeAll<Material>().Where(m => m.shader == now).Select(m => (m, m.renderQueue)).ToArray();
            void Use(Shader sh) { foreach (var (m, q) in mats) { m.shader = sh; m.renderQueue = q; } }
            var size = Env("COSTSIZE", "2572x1447").Split('x'); int runs = Mathf.Max(1, int.Parse(Env("COSTRUNS", "1"), I)); var w = new System.Diagnostics.Stopwatch();
            var rt = new RenderTexture(int.Parse(size[0], I), int.Parse(size[1], I), 32, RenderTextureFormat.ARGB32); rt.Create(); var px = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            (double all, double card) Frame()
            {
                w.Restart(); var q = new RenderPipeline.StandardRequest { destination = rt }; RenderPipeline.SubmitRenderRequest(cam, q); double sent = w.Elapsed.TotalMilliseconds;
                var act = RenderTexture.active; RenderTexture.active = rt; px.ReadPixels(new Rect(rt.width / 2, rt.height / 2, 1, 1), 0, 0); RenderTexture.active = act; w.Stop();
                return (w.Elapsed.TotalMilliseconds, w.Elapsed.TotalMilliseconds - sent);
            }
            var full = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            void Shot(string name) { for (int i = 0; i < 6; i++) Frame(); var act = RenderTexture.active; RenderTexture.active = rt; full.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); RenderTexture.active = act; File.WriteAllBytes(pic + name + ".png", full.EncodeToPNG()); }
            var text = new System.Text.StringBuilder($"COST {what}: {mats.Length} materials change from PSX/Lit to {other} and back\n"); var d = new[] { new List<double>(), new List<double>(), new List<double>() };
            double M(List<double> l) => l[l.Count / 2]; double T(List<double> l) => l[l.Count / 10];
            try
            {
                Shot("now"); Use(before); Shot("before"); Use(now); Shot("again"); Object.DestroyImmediate(full);
                for (int run = 1; run <= runs; run++)
                {
                    var all = new[] { new List<double>(), new List<double>() }; var card = new[] { new List<double>(), new List<double>() };
                    for (int b = 0; b < 20; b++)
                    {
                        int k = (b + b / 2 + run) % 2; Use(k == 1 ? now : before);
                        for (int i = -3; i < 20; i++) { var f = Frame(); if (i >= 0) { all[k].Add(f.all); card[k].Add(f.card); } }
                    }
                    foreach (var l in all.Concat(card)) l.Sort();
                    d[0].Add(M(card[1]) - M(card[0])); d[1].Add(T(card[1]) - T(card[0])); d[2].Add(M(all[1]) - M(all[0]));
                    text.AppendFormat(I, "COST {0} at {1}x{2}, run {3}, the look OFF: the card's part before the branch {4:0.00} ms, now {5:0.00} = {6:+0.00;-0.00}; its quickest tenth {7:0.00}, {8:0.00} = {9:+0.00;-0.00}; the whole frame {10:0.00}, {11:0.00} = {12:+0.00;-0.00}; {13} and {14} frames\n",
                        what, rt.width, rt.height, run, M(card[0]), M(card[1]), d[0][run - 1], T(card[0]), T(card[1]), d[1][run - 1], M(all[0]), M(all[1]), d[2][run - 1], card[0].Count, card[1].Count);
                }
            }
            finally { Use(now); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(px); }
            foreach (var l in d) l.Sort();
            string Of(List<double> l) => string.Format(I, "{0:+0.00;-0.00} ({1:+0.00;-0.00} to {2:+0.00;-0.00})", l[runs / 2], l[0], l[runs - 1]);
            return text + $"COST {what}, the look OFF, this shader against {other}: the middle of {runs} runs, the card's part {Of(d[0])} ms, its quickest tenth {Of(d[1])}, the whole frame {Of(d[2])}\n";
        }

        /// <summary>One view, the look off, off again and on in turn, a pixel read back each time (as the decks' price). PSX_UP_COSTSIZE
        /// "3840x2160" (default: the owner's window), PSX_UP_COSTRUNS: so many times over, and the middle one of their differences.</summary>
        static string UpCost(Camera cam, int rounds, string what)
        {
            var I = CultureInfo.InvariantCulture; var px = new Texture2D(1, 1, TextureFormat.RGBA32, false); var w = new System.Diagnostics.Stopwatch();
            string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable("PSX_UP_" + k); return string.IsNullOrEmpty(v) ? d : v; }
            var size = Env("COSTSIZE", "2572x1447").Split('x'); int runs = Mathf.Max(1, int.Parse(Env("COSTRUNS", "1"), I));
            var rt = new RenderTexture(int.Parse(size[0], I), int.Parse(size[1], I), 32, RenderTextureFormat.ARGB32); rt.Create();
            var text = new System.Text.StringBuilder(); var all = new[] { new List<double>(), new List<double>(), new List<double>() };
            for (int run = 1; run <= runs; run++)
            {
                // the look off and on in turns. Two clocks: the whole frame, and from the last command to the finished picture - the card's own
                // part (an edit-mode call has no frame of its own, so the engine's GPU timer never ticks here)
                var ms = new[] { new List<double>(), new List<double>() }; var gp = new[] { new List<double>(), new List<double>() };
                for (int i = -8; i < rounds * 2; i++)
                {
                    int round = (i + 8) / 2, k = ((i + 8) % 2 + round) % 2;
                    UptownFacades.Look = k == 1; UptownFacades.Sync(); StreetLights.Push(cam.transform.position, cam.transform.forward);
                    w.Restart();
                    var q = new RenderPipeline.StandardRequest { destination = rt }; RenderPipeline.SubmitRenderRequest(cam, q); double sent = w.Elapsed.TotalMilliseconds;
                    var act = RenderTexture.active; RenderTexture.active = rt; px.ReadPixels(new Rect(rt.width / 2, rt.height / 2, 1, 1), 0, 0); RenderTexture.active = act; w.Stop();
                    if (i >= 0) { ms[k].Add(w.Elapsed.TotalMilliseconds); gp[k].Add(w.Elapsed.TotalMilliseconds - sent); }
                }
                foreach (var l in ms.Concat(gp)) l.Sort();
                double M(List<double> l) => l[l.Count / 2]; double T(List<double> l) => l[l.Count / 10];
                all[0].Add(M(gp[1]) - M(gp[0])); all[1].Add(T(gp[1]) - T(gp[0])); all[2].Add(M(ms[1]) - M(ms[0]));
                text.AppendFormat(I, "COST {0} at {1}x{2}, run {3}: the card's part off {4:0.00} ms, on {5:0.00} = {6:+0.00;-0.00}; its quickest tenth {7:0.00}, {8:0.00} = {9:+0.00;-0.00}; the whole frame {10:0.00}, {11:0.00} = {12:+0.00;-0.00}; {13} frames each\n",
                    what, rt.width, rt.height, run, M(gp[0]), M(gp[1]), all[0][run - 1], T(gp[0]), T(gp[1]), all[1][run - 1], M(ms[0]), M(ms[1]), all[2][run - 1], rounds);
            }
            rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(px);
            foreach (var l in all) l.Sort();
            string Of(List<double> l) => string.Format(I, "{0:+0.00;-0.00} ({1:+0.00;-0.00} to {2:+0.00;-0.00})", l[runs / 2], l[0], l[runs - 1]);
            return text + $"COST {what}: the middle of {runs} runs, the card's part {Of(all[0])} ms, its quickest tenth {Of(all[1])}, the whole frame {Of(all[2])}\n";
        }
    }
}
