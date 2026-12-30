using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>(MEDIANS-1225) THE GUARD: no solid post stands in the open road. Reads FINISHED tiles (the files a build ships), takes the foot of everything thin that carries a collider - signal
    /// poles and pedestals, sign posts, utility poles, street lamps that do not break away, bridge columns - and asks what a car would meet there: drawn asphalt at the foot's height with no kerb,
    /// walk, island or wall on it. depth_m: how far from the foot the nearest place is that is not open road (16 ways, 10 cm steps).
    /// PSX_PR_TILES (folders with ; between, the first that has the tile), PSX_PR_DIR, PSX_PR_TAG, PSX_PR_PLACES=x,z;x,z (only the tiles round these), PSX_PR_MIN (0.15 m: what is written) -> poles_TAG.tsv.
    /// Exit 3 when a post stands deeper than PSX_PR_MAX (0.6 m) in the road.</summary>
    public static partial class CityRefSpots
    {
        sealed class PrPost { public string kind; public Vector3 foot; public float top, half; }
        sealed class PrTile { public Vector3[] v; public int[] t; public byte[] k; public Dictionary<int, List<int>> at = new Dictionary<int, List<int>>(); public List<PrPost> posts = new List<PrPost>(); public Vector3 o; }
        const float PrCell = 8f;
        static PrTile PrRead(string dirs, int tx, int tz)
        {
            string dir = null; foreach (var d in dirs.Split(';')) if (File.Exists(CityTileCache.PathOf(d, tx, tz))) { dir = d; break; } if (dir == null) return null;
            var dec = CityTileCache.Read(dir, tx, tz, true); var ta = dec.trees; var a = CityTileCache.Apply(dec); if (a == null) return null; var R = new PrTile { o = a.origin }; var o = a.origin; var V = new List<Vector3>(); var I = new List<int>(); var K = new List<byte>(); byte k = 0;
            foreach (var m in new[] { a.roads, a.ground, a.kerbs, a.barriers, a.banks })
            {
                if (m != null) { int b = V.Count; foreach (var p in m.vertices) V.Add(p + o); for (int s = 0; s < m.subMeshCount; s++) { var ix = m.GetTriangles(s); for (int i = 0; i + 2 < ix.Length; i += 3) { Vector3 p = V[b + ix[i]], q = V[b + ix[i + 1]], r = V[b + ix[i + 2]]; if (Vector3.Cross(q - p, r - p).normalized.y < 0.2f) continue; I.Add(b + ix[i]); I.Add(b + ix[i + 1]); I.Add(b + ix[i + 2]); K.Add(k); } } }
                k++;
            }
            foreach (var m in new[] { a.ground, a.roads, a.barriers, a.kerbs, a.water, a.banks, a.buildings, a.buildingCollider, a.lampPosts }) if (m != null) UnityEngine.Object.DestroyImmediate(m);
            R.v = V.ToArray(); R.t = I.ToArray(); R.k = K.ToArray();
            for (int f = 0, i = 0; i + 2 < R.t.Length; i += 3, f++)
            {
                Vector3 p = R.v[R.t[i]], q = R.v[R.t[i + 1]], r = R.v[R.t[i + 2]]; int x0 = Mathf.FloorToInt((Mathf.Min(p.x, Mathf.Min(q.x, r.x)) - o.x) / PrCell), x1 = Mathf.FloorToInt((Mathf.Max(p.x, Mathf.Max(q.x, r.x)) - o.x) / PrCell), z0 = Mathf.FloorToInt((Mathf.Min(p.z, Mathf.Min(q.z, r.z)) - o.z) / PrCell), z1 = Mathf.FloorToInt((Mathf.Max(p.z, Mathf.Max(q.z, r.z)) - o.z) / PrCell);
                for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) { int key = (x + 512) * 4096 + z + 512; if (!R.at.TryGetValue(key, out var l)) R.at[key] = l = new List<int>(); l.Add(f); }
            }
            void Post(string kind, Vector3 foot, float top, float half) => R.posts.Add(new PrPost { kind = kind, foot = foot, top = top, half = half });
            foreach (var l in a.lamps) if (!l.breakaway) Post("street lamp", l.foot + o, l.foot.y + o.y + l.height, 0.13f);
            foreach (var b in a.solids) { float w = b.round ? 2f * b.radius : Mathf.Max(b.size.x, b.size.z); if (w > 2.6f || b.size.y < 1f) continue; Post(b.round ? "column" : "block", b.center + o - Vector3.up * (0.5f * b.size.y), b.center.y + o.y + 0.5f * b.size.y, 0.5f * w); }
            var tt = ta != null ? CityTileCache.MakeTrees(ta) : null;
            if (tt != null)
            {
                var sg = tt.signals; if (sg != null) { for (int i = 0; i < sg.poles.Count; i++) Post(sg.postPoles.Contains(i) ? "signal pedestal" : "signal pole", sg.poles[i].foot, sg.poles[i].top, sg.postPoles.Contains(i) ? 0.17f : 0.18f); foreach (var m in new[] { sg.mesh, sg.lamps, sg.halos }) if (m != null) UnityEngine.Object.DestroyImmediate(m); }
                if (tt.signs != null) { foreach (var p in tt.signs.posts) if (Mathf.Max(p.size.x, p.size.z) < 2.6f) Post("sign post", p.centre - Vector3.up * (0.5f * p.size.y), p.centre.y + 0.5f * p.size.y, 0.5f * Mathf.Max(p.size.x, p.size.z)); foreach (var m in new[] { tt.signs.mesh, tt.signs.guideMesh }) if (m != null) UnityEngine.Object.DestroyImmediate(m); }
                if (tt.poles != null) { foreach (var p in tt.poles.poles) { var (c, s) = CityPoles.ColliderOf(p); Post("utility pole", c - Vector3.up * (0.5f * s.y), c.y + 0.5f * s.y, 0.5f * s.x); } if (tt.poles.mesh != null) UnityEngine.Object.DestroyImmediate(tt.poles.mesh); }
            }
            return R;
        }

        /// <summary>How far outside the road's drawn edge a place lies, metres left of its line (minus: on it).</summary>
        static float PrOutside(CityMap.Edge e, float s, float left) { LineModel.Extents(e, s, out float em, out float ep); return Mathf.Max(left - ep, -em - left); }

        public static void RunPoleRoad()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_PR_DIR") ?? "pr", tag = FcEnv("PSX_PR_TAG") ?? "x", tiles = FcEnv("PSX_PR_TILES"), places = FcEnv("PSX_PR_PLACES"); Directory.CreateDirectory(dir);
            float least = float.Parse(FcEnv("PSX_PR_MIN") ?? "0.15", inv), most = float.Parse(FcEnv("PSX_PR_MAX") ?? "0.6", inv); var clock = System.Diagnostics.Stopwatch.StartNew(); float T = CityMeshes.TileSize;
            try
            {
                var map = CityMap.Get(); var want = new HashSet<long>(); long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
                if (places != null) foreach (var q in places.Split(';')) { var s = q.Split(','); want.Add(Key(Mathf.FloorToInt(float.Parse(s[0], inv) / T), Mathf.FloorToInt(float.Parse(s[1], inv) / T))); }
                else foreach (var e in map.edges) if (!e.tunnel && (FcEnv("PSX_PR_ROUTES") != "1" || RaceRunOff.OnRoute(map, e.index))) for (float s = 0f; ; s += 40f) { var p = e.PointAt(Mathf.Min(s, e.length)); for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) want.Add(Key(Mathf.FloorToInt((p.x + i * 30f) / T), Mathf.FloorToInt((p.y + j * 30f) / T))); if (s >= e.length) break; }
                // the roads by place (for the names)
                var by = new Dictionary<long, List<int>>(); for (int ei = 0; ei < map.edges.Length; ei++) { var e = map.edges[ei]; if (e.tunnel) continue; long last = long.MinValue; for (float s = 0f; ; s += 8f) { var p = e.PointAt(Mathf.Min(s, e.length)); long key = Key(Mathf.FloorToInt(p.x / 32f), Mathf.FloorToInt(p.y / 32f)); if (key != last) { if (!by.TryGetValue(key, out var l)) by[key] = l = new List<int>(); if (l.Count == 0 || l[l.Count - 1] != ei) l.Add(ei); last = key; } if (s >= e.length) break; } }
                var cache = new Dictionary<long, PrTile>(); PrTile At(int x, int z) { long key = Key(x, z); if (!cache.TryGetValue(key, out var t)) cache[key] = t = PrRead(tiles, x, z); return t; }
                // open road at (x,z) near the height y: the asphalt's height, or NaN where there is none or something a hand's breadth higher lies on it
                float Open(float x, float z, float y)
                {
                    float road = float.NaN, cover = float.MinValue; int tx = Mathf.FloorToInt(x / T), tz = Mathf.FloorToInt(z / T); float fx = x - tx * T, fz = z - tz * T;
                    for (int i = fx < 48f ? -1 : 0; i <= (fx > T - 48f ? 1 : 0); i++) for (int j = fz < 48f ? -1 : 0; j <= (fz > T - 48f ? 1 : 0); j++)
                    {
                        var t = At(tx + i, tz + j); if (t == null || !t.at.TryGetValue((Mathf.FloorToInt((x - t.o.x) / PrCell) + 512) * 4096 + Mathf.FloorToInt((z - t.o.z) / PrCell) + 512, out var l)) continue;
                        foreach (int f in l)
                        {
                            Vector3 a = t.v[t.t[3 * f]], b = t.v[t.t[3 * f + 1]], c = t.v[t.t[3 * f + 2]]; float d = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z); if (Mathf.Abs(d) < 1e-7f) continue;
                            float u = ((x - a.x) * (c.z - a.z) - (c.x - a.x) * (z - a.z)) / d, w = ((b.x - a.x) * (z - a.z) - (x - a.x) * (b.z - a.z)) / d; if (u < -1e-4f || w < -1e-4f || u + w > 1.0001f) continue; float h = a.y + u * (b.y - a.y) + w * (c.y - a.y); if (Mathf.Abs(h - y) > 1.7f) continue;
                            if (t.k[f] == 0) { if (Mathf.Abs(h - y) < 1.1f && (float.IsNaN(road) || h > road)) road = h; } else if (h > cover) cover = h;
                        }
                    }
                    return !float.IsNaN(road) && cover > road + 0.07f ? float.NaN : road;
                }
                var L = new List<long>(want); L.Sort((p, q) => { int pz = (int)(uint)(p & 0xffffffffL), qz = (int)(uint)(q & 0xffffffffL), px = (int)(p >> 32), qx = (int)(q >> 32); int c = (pz >> 3).CompareTo(qz >> 3); if (c != 0) return c; c = (px >> 3).CompareTo(qx >> 3); if (c != 0) return c; c = pz.CompareTo(qz); return c != 0 ? c : px.CompareTo(qx); });
                int posts = 0, inRoad = 0, deep = 0, nt = 0; long block = long.MinValue; var kinds = new SortedDictionary<string, int[]>();
                using (var w = new StreamWriter(Path.Combine(dir, $"poles_{tag}.tsv")))
                {
                    w.NewLine = "\n"; w.WriteLine("depth_m\tkind\tx\tz\troad_y\tfoot_under_road_m\ttop_over_road_m\tedge\tarc_m\tright_of_line_m\twidth_m\toneway\tcls\tfrom_junction_m\tnode\trace_route\tname\ttile\toutside_m\tlot");
                    foreach (long key in L)
                    {
                        int tx = (int)(key >> 32), tz = (int)(uint)(key & 0xffffffffL); long bk = Key(tx >> 3, tz >> 3);
                        if (bk != block) { block = bk; var old = new List<long>(); foreach (var c in cache.Keys) { int cx = (int)(c >> 32), cz = (int)(uint)(c & 0xffffffffL); if (cx < ((tx >> 3) << 3) - 1 || cx > ((tx >> 3) << 3) + 8 || cz < ((tz >> 3) << 3) - 1 || cz > ((tz >> 3) << 3) + 8) old.Add(c); } foreach (long c in old) cache.Remove(c); w.Flush(); if (nt % 640 < 64) Debug.Log($"[PoleRoad] {nt} of {L.Count} tiles, {posts} posts, {inRoad} in the road, {clock.Elapsed.TotalSeconds:0} s"); }
                        nt++; var t = At(tx, tz); if (t == null) continue;
                        foreach (var P in t.posts)
                        {
                            posts++; if (!kinds.TryGetValue(P.kind, out var kn)) kinds[P.kind] = kn = new int[3]; kn[0]++;
                            // the asphalt a car would be on when it meets the post: the foot sunk up to a metre in it, half a metre of the post over it
                            float y = float.NaN; for (float up = 0.3f; up <= Mathf.Min(P.top - P.foot.y, 60f) + 0.3f && float.IsNaN(y); up += P.kind == "column" || P.kind == "block" ? 2f : 100f) y = Open(P.foot.x, P.foot.z, P.foot.y + up); if (float.IsNaN(y) || P.top < y + 0.5f) continue;
                            float depth = 12f; for (int d = 0; d < 16; d++) { float an = d * Mathf.PI / 8f, cs = Mathf.Cos(an), sn = Mathf.Sin(an); for (float r = 0.1f; r < depth; r += 0.1f) { float h = Open(P.foot.x + r * cs, P.foot.z + r * sn, y); if (float.IsNaN(h)) { depth = r; break; } } }
                            if (depth < least) continue; inRoad++; kn[1]++; if (depth > most) { deep++; kn[2]++; }
                            // the road it stands in
                            int be = -1; float bs = 0f, bl = 0f, bd = 1e9f; var fp = new Vector2(P.foot.x, P.foot.z); int cx0 = Mathf.FloorToInt(fp.x / 32f), cz0 = Mathf.FloorToInt(fp.y / 32f);
                            for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) if (by.TryGetValue(Key(cx0 + i, cz0 + j), out var el)) foreach (int ei in el) { var e = map.edges[ei]; for (float s = 0f; ; s += 1f) { s = Mathf.Min(s, e.length); var p = e.PointAt(s); float d = (p - fp).magnitude; if (d < bd && Mathf.Abs(e.YAt(s) - y) < 3f) { bd = d; be = ei; bs = s; var tn = e.TangentAt(s); bl = Vector2.Dot(fp - p, new Vector2(tn.y, -tn.x)); } if (s >= e.length) break; } }
                            var E = be >= 0 ? map.edges[be] : null; float na = E != null ? (map.nodes[E.a] - fp).magnitude : 0f, nb = E != null ? (map.nodes[E.b] - fp).magnitude : 0f;
                            w.WriteLine(string.Format(inv, "{0:0.0}\t{1}\t{2:0.0}\t{3:0.0}\t{4:0.00}\t{5:0.00}\t{6:0.0}\t{7}\t{8:0.0}\t{9:0.0}\t{10:0.0}\t{11}\t{12}\t{13:0}\t{14}\t{15}\t{16}\t{17},{18}\t{19:0.0}\t{20}", depth, P.kind, P.foot.x, P.foot.z, y, y - P.foot.y, P.top - y, be, bs, bl, E != null ? E.width : 0f, E != null && E.oneway ? 1 : 0, E != null ? E.cls : -1, Mathf.Min(na, nb), E == null ? -1 : na < nb ? E.a : E.b, be >= 0 && RaceRunOff.OnRoute(map, be) ? "yes" : "no", E != null ? E.name : "", tx, tz, E == null ? 99f : PrOutside(E, bs, -bl), CityMeshes.LotAt(map, fp) ? 1 : 0));
                        }
                    }
                }
                foreach (var q in kinds) Debug.Log($"[PoleRoad] {tag} {q.Key}: {q.Value[0]}, in the road {q.Value[1]}, deeper than {most.ToString("0.0", inv)} m {q.Value[2]}");
                Debug.Log($"[PoleRoad] {tag}: {nt} tiles, {posts} solid posts, {inRoad} on open asphalt by {least.ToString("0.00", inv)} m or more, {deep} deeper than {most.ToString("0.0", inv)} m; {clock.Elapsed.TotalSeconds:0} s"); if (deep > 0) code = 3;
            }
            catch (Exception ex) { Debug.LogError("[PoleRoad] " + ex); code = 1; }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
        /// <summary>(MEDIANS-1225) Every signal pole of the city as the generator places it now, and the heads each signalised approach shows, without a bake: PSX_PR_DIR, PSX_PR_TAG -> signals_TAG.tsv, heads_TAG.tsv.
        /// PSX_PR_ONLY=file: only the tiles "x,z" it lists.
        /// PSX_PR_PLACES=x,z;x,z: what lies between the halves of the road at these places instead -> say_TAG.txt.</summary>
        static CityMeshes.TileMeshes prTm; static int prTx, prTz;
        public static void RunPolePlan()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_PR_DIR") ?? "pr", tag = FcEnv("PSX_PR_TAG") ?? "x", places = FcEnv("PSX_PR_PLACES"); Directory.CreateDirectory(dir); var go = new GameObject("~poles"); var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims;
                if (places != null && places[0] == '@')
                {
                    // (a list signals_X.tsv: what the foot rule says to every pole of it)
                    int bad = 0, all = 0; using (var w = new StreamWriter(Path.Combine(dir, $"why_{tag}.tsv"))) { w.NewLine = "\n"; w.WriteLine("x\tz\tkind\twhy"); foreach (var l in File.ReadAllLines(places.Substring(1))) { var s = l.Split('\t'); if (s.Length < 5 || s[0] == "x") continue; var f = new Vector2(float.Parse(s[0], inv), float.Parse(s[1], inv)); char c = CityMeshes.PfWhyAt(map, trims, f, s[4] == "pedestal" ? 0.17f : 0.18f); all++; if (c != 0) bad++; w.WriteLine($"{s[0]}\t{s[1]}\t{s[4]}\t{(c == 0 ? "-" : c.ToString())}"); } }
                    Debug.Log($"[PolePlan] {tag}: {all} poles, {bad} refused; {clock.Elapsed.TotalSeconds:0} s");
                }
                else if (places == "furniture")
                {
                    int all = 0, bad = 0; using (var w = new StreamWriter(Path.Combine(dir, $"furniture_{tag}.tsv"))) { w.NewLine = "\n"; w.WriteLine("x\tz\twhat\tedge\tname\twhy"); CityMeshes.FurnitureFeet(map, trims, (p, e, what, c) => { all++; if (c != 0) bad++; w.WriteLine(string.Format(inv, "{0:0.0}\t{1:0.0}\t{2}\t{3}\t{4}\t{5}", p.x, p.y, what == 1 ? "bench and bin" : "planter", e, map.edges[e].name, c == 0 ? "-" : c.ToString())); }); }
                    Debug.Log($"[PolePlan] {tag}: {all} pieces of street furniture, {bad} on asphalt or a curb between two halves; {clock.Elapsed.TotalSeconds:0} s");
                }
                else if (places != null && FcEnv("PSX_PR_HEIGHTS") == "1")
                {
                    // (how high the drawn road lies at these places, in the tile as it is built now: every face over or under the point)
                    using (var w = new StreamWriter(Path.Combine(dir, $"say_{tag}.txt"))) foreach (var q in places.Split(';')) { var s = q.Split(','); float px = float.Parse(s[0], inv), pz = float.Parse(s[1], inv); int tx = Mathf.FloorToInt(px / CityMeshes.TileSize), tz = Mathf.FloorToInt(pz / CityMeshes.TileSize); if (prTm == null || prTx != tx || prTz != tz) { prTm = CityMeshes.Build(map, trims, world.Buildings, tx, tz); prTx = tx; prTz = tz; }
                        var sb = new System.Text.StringBuilder(q + ":"); foreach (var (nm, m) in new[] { ("road", prTm.roads), ("ground", prTm.ground), ("curb", prTm.kerbs) }) { if (m == null) continue; var v = m.vertices; var t = m.triangles; float x = px - prTm.origin.x, z = pz - prTm.origin.z; for (int f = 0; f + 2 < t.Length; f += 3) { Vector3 a = v[t[f]], b = v[t[f + 1]], c = v[t[f + 2]]; float d = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z); if (Mathf.Abs(d) < 1e-7f) continue; float u = ((x - a.x) * (c.z - a.z) - (c.x - a.x) * (z - a.z)) / d, k = ((b.x - a.x) * (z - a.z) - (x - a.x) * (b.z - a.z)) / d; if (u < 0f || k < 0f || u + k > 1f) continue; sb.Append(string.Format(inv, " {0} {1:0.000}", nm, a.y + u * (b.y - a.y) + k * (c.y - a.y) + prTm.origin.y)); } } w.WriteLine(sb.ToString()); }
                }
                else if (places != null)
                {
                    using (var w = new StreamWriter(Path.Combine(dir, $"say_{tag}.txt"))) foreach (var q in places.Split(';')) { var s = q.Split(','); var f = new Vector2(float.Parse(s[0], inv), float.Parse(s[1], inv)); w.WriteLine($"{q}: foot {(CityMeshes.FootOnRoad(map, trims, f, 0.16f) ? "refused" : "free")}; {CityMeshes.PfSay(map, trims, f, 0.16f)}"); }
                }
                else
                {
                    int n = 0, poles = 0, bare = 0; var L = new List<(int x, int z)>(); var only = FcEnv("PSX_PR_ONLY") is string of && File.Exists(of) ? new HashSet<string>(File.ReadAllLines(of)) : null; foreach (var t in CitySignals.Tiles(map, trims)) if (only == null || only.Contains(t.x + "," + t.y)) L.Add((t.x, t.y)); L.Sort();
                    var byId = new Dictionary<int, CitySignals.Junction>(); foreach (var j in CitySignals.All(map, trims)) byId[j.id] = j; CitySignals.OwnFails = new List<string>(); CitySignals.WireLog = new List<string>(); if (FcEnv("PSX_PR_WHY") is string wy) { CitySignals.WhyAsk = new HashSet<string>(wy.Split(',')); CitySignals.WhyOut = new List<string>(); } var weight = new List<string> { "tile\tjunctions\tpoles\theads\ttris_furniture\ttris_lamps\ttris_halos" };
                    using (var w = new StreamWriter(Path.Combine(dir, $"signals_{tag}.tsv"))) using (var h = new StreamWriter(Path.Combine(dir, $"heads_{tag}.tsv")))
                    {
                        w.NewLine = h.NewLine = "\n"; w.WriteLine("x\tz\tfoot_y\ttop\tkind\ttile"); h.WriteLine("junction\tapproach\theads\tin_view\thow\ttile\tx\tz\theading\tedge\tlanes\tcx\tcz\tname\tin_l\tin_r\theads_at");
                        foreach (var t in L)
                        {
                            CityMeshes.TileMeshes rt = null; RoadsideOccupancy ro = null; if (FcEnv("PSX_PR_REAL") == "1") { rt = CityMeshes.Build(map, trims, world.Buildings, t.x, t.z); ro = RoadsideOccupancy.Build(map, trims, world.Buildings, rt, t.x, t.z); }
                            var st = CitySignals.Build(map, trims, world.Buildings, rt, ro, t.x, t.z); if (rt != null) foreach (var f in typeof(CityMeshes.TileMeshes).GetFields()) if (f.FieldType == typeof(Mesh) && f.GetValue(rt) is Mesh rm && rm != null) UnityEngine.Object.DestroyImmediate(rm); if (st == null) continue; for (int i = 0; i < st.poles.Count; i++) { var p = st.poles[i]; poles++; w.WriteLine(string.Format(inv, "{0:0.00}\t{1:0.00}\t{2:0.00}\t{3:0.00}\t{4}\t{5},{6}", p.foot.x, p.foot.z, p.foot.y, p.top, st.postPoles.Contains(i) ? "pedestal" : "pole", t.x, t.z)); }
                            foreach (var a in st.approachHeads) { if (a.view < 1) bare++; var ap = byId[a.junction].approaches[a.approach];
                                // (where every head that faces this approach hangs: across, + = travel-right, @ metres past the line)
                                var at = new System.Text.StringBuilder(); var rr = new Vector2(ap.u.y, -ap.u.x); foreach (var hd in st.heads) { var hp = new Vector2(hd.pos.x, hd.pos.z) - ap.at; float al = Vector2.Dot(hp, ap.u); if (Vector2.Dot(hd.face, ap.u) < -0.94f && al > -3f && al < 90f && Mathf.Abs(Vector2.Dot(hp, rr)) < 35f) at.Append(string.Format(inv, "{0:0.0}@{1:0}@{2:0.0} ", Vector2.Dot(hp, rr), al, hd.pos.y - ap.roadY)); }
                                h.WriteLine(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5},{6}\t{7:0.0}\t{8:0.0}\t{9:0}\t{10}\t{11}\t{12:0}\t{13:0}\t{14}\t{15:0.0}\t{16:0.0}\t{17}", a.junction, a.approach, a.heads, a.view, a.how, t.x, t.z, ap.at.x, ap.at.y, (Mathf.Atan2(ap.u.x, ap.u.y) * Mathf.Rad2Deg + 360f) % 360f, ap.edge, ap.lanesIn, byId[a.junction].centre.x, byId[a.junction].centre.y, map.edges[ap.edge].name, ap.inL, ap.inR, at)); }
                            weight.Add($"{t.x},{t.z}\t{st.signalJunctions}\t{st.poles.Count}\t{st.heads.Count}\t{(st.mesh != null ? st.mesh.triangles.Length / 3 : 0)}\t{(st.lamps != null ? st.lamps.triangles.Length / 3 : 0)}\t{(st.halos != null ? st.halos.triangles.Length / 3 : 0)}"); foreach (var m in new[] { st.mesh, st.lamps, st.halos }) if (m != null) UnityEngine.Object.DestroyImmediate(m); if (++n % 100 == 0) Debug.Log($"[PolePlan] {n} of {L.Count} tiles, {clock.Elapsed.TotalSeconds:0} s");
                        }
                    }
                    File.WriteAllLines(Path.Combine(dir, $"fails_{tag}.txt"), CitySignals.OwnFails); CitySignals.OwnFails = null; if (CitySignals.WhyOut != null) { File.WriteAllLines(Path.Combine(dir, $"whymap_{tag}.txt"), CitySignals.WhyOut); CitySignals.WhyOut = null; CitySignals.WhyAsk = null; } CitySignals.WireLog.Insert(0, "junction\tkind\tax\taz\tbx\tbz\theads\tuptown"); File.WriteAllLines(Path.Combine(dir, $"wires_{tag}.tsv"), CitySignals.WireLog); CitySignals.WireLog = null; File.WriteAllLines(Path.Combine(dir, $"weight_{tag}.tsv"), weight);
                    Debug.Log($"[PolePlan] {tag}: {n} tiles, {poles} signal poles, {bare} approaches without a head in view; {CityMeshes.PfAsked} feet asked, {CityMeshes.PfRefused} refused, {CitySignals.OwnWires} wires, {CitySignals.OwnArms} arms and {CitySignals.OwnPosts} posts of an approach's own, {CitySignals.OwnTwos} of them for a second light, {CitySignals.OwnShared} on an own wire already there, {CitySignals.OwnBack} supplements off again, {CitySignals.OwnGone} corner wires and {CitySignals.OwnBare} of their poles gone, islands kept inside a signal on {CityMeshes.NwKept.Count} roads, noses read from the other half on {CityMeshes.NwTwins.Count}; {clock.Elapsed.TotalSeconds:0} s");
                }
            }
            catch (Exception ex) { Debug.LogError("[PolePlan] " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
