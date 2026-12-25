using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// HOW HARD THE CITY'S GROUND TURNS UP (physics-1225): the largest angle between the plane a wheel has been riding on (it follows
    /// the ground by 90 degrees a second, as CarController.Curb.cs) and the ground under it now, on the deck laps, 200 streets drawn
    /// by lot (with the end of the street before and the start of the one after), bridges, 50 lot entrances, 50 surveyed driveways and
    /// the level crossings. Edit mode, no graphics: the tiles' own meshes as CityWorld makes colliders of them.
    /// PSX_KINKS_OUT the list; PSX_PLACES_OUT a folder: the places to drive (.bin and .txt, as PlaceExport's).
    /// </summary>
    public static class CityKinks
    {
        const float Step = 0.1f; const int Mask = (1 << 0) | (1 << 8);
        static CityMap map; static CityMeshes.Trims trims; static Dictionary<long, List<CityBuildings.B>> proc;
        static readonly Dictionary<(int, int), List<(string name, int layer, Vector3 at, Mesh m)>> made = new Dictionary<(int, int), List<(string, int, Vector3, Mesh)>>();
        static readonly Dictionary<(int, int), GameObject> stands = new Dictionary<(int, int), GameObject>(); static readonly Queue<(int, int)> age = new Queue<(int, int)>();
        static string S(float f, string s = "0.0") => f.ToString(s, CultureInfo.InvariantCulture);
        static string Env(string k) => System.Environment.GetEnvironmentVariable(k) ?? "";
        /// <summary>A finished build's CityTiles folder (read only): the city as the game stands it up. Empty: the tiles are built here.</summary>
        // (PSX_KINK_TILES: a folder of finished tiles, or "new|old": a tile that is not in the first comes from the second)
        static readonly string Baked = Env("PSX_KINK_TILES"); static int missing;

        static void Tile(int x, int z)
        {
            if (stands.ContainsKey((x, z))) return;
            if (stands.Count > 200) { var o = age.Dequeue(); Object.DestroyImmediate(stands[o]); foreach (var q in made[o]) Object.DestroyImmediate(q.m); stands.Remove(o); made.Remove(o); }
            CityMeshes.TileMeshes tm; if (Baked == "") tm = CityMeshes.Build(map, trims, proc, x, z);
            else { var home = Baked.Split('|').FirstOrDefault(q => File.Exists(Path.Combine(q, $"t{x}_{z}.bin"))) ?? Baked.Split('|').Last(); var d = CityTileCache.Read(home, x, z, false); tm = CityTileCache.Apply(d); if (tm == null) { missing++; if (missing < 6) System.Console.WriteLine($"[CityKinks] tile {x} {z}: {d.error}"); stands[(x, z)] = new GameObject("none"); made[(x, z)] = new List<(string, int, Vector3, Mesh)>(); age.Enqueue((x, z)); return; } }
            var root = new GameObject($"tile {x} {z}"); root.transform.position = tm.origin; var l = new List<(string, int, Vector3, Mesh)>();
            foreach (var f in typeof(CityMeshes.TileMeshes).GetFields().Where(f => f.FieldType == typeof(Mesh)))
            {
                var m = f.GetValue(tm) as Mesh; if (m == null) continue; string n = f.Name; int layer = n == "ground" ? 0 : n == "roads" ? 8 : 9;
                bool solid = n == "ground" || n == "roads" || n == "barriers" || n == "noiseWalls" || n == "guardrails" || n == "buildingCollider" || n == "buildings" && tm.buildingCollider == null;
                if (!solid || m.vertexCount == 0) { Object.DestroyImmediate(m); continue; }
                var g = new GameObject(char.ToUpper(n[0]) + n.Substring(1)) { layer = layer }; g.transform.SetParent(root.transform, false);
                var mc = g.AddComponent<MeshCollider>(); mc.cookingOptions = CityMeshes.CookOptions; mc.sharedMesh = m; l.Add((g.name, layer, tm.origin, m));
            }
            stands[(x, z)] = root; made[(x, z)] = l; age.Enqueue((x, z));
        }
        // (every tile within 80 m of the line, not only the ones under it: the road's strip at a corner of four tiles can belong to the fourth. 2026-12-25, a hole that was none)
        static List<(int, int)> TilesOf(List<Vector3> line) => line.SelectMany(p => new[] { (-1, -1), (-1, 0), (-1, 1), (0, -1), (0, 0), (0, 1), (1, -1), (1, 0), (1, 1) }.Select(d => (Mathf.FloorToInt((p.x + d.Item1 * 80f) / CityMeshes.TileSize), Mathf.FloorToInt((p.z + d.Item2 * 80f) / CityMeshes.TileSize)))).Distinct().ToList();
        static void Cover(List<Vector3> line) { foreach (var k in TilesOf(line)) Tile(k.Item1, k.Item2); Physics.SyncTransforms(); }

        class Kink { public float up, down, rise, mph, lat, at; public string on = "", who = "", said = ""; public Vector3 p; }
        static readonly List<Kink> all = new List<Kink>();

        /// <summary>One line (its height a guess to start each ray from), read every 0.1 m at a few offsets, then ridden at four speeds from six starts each.</summary>
        static void Ride(string who, List<Vector3> raw, float[] lats, bool followGround)
        {
            var line = new List<Vector3>();
            for (int i = 0; i + 1 < raw.Count; i++) { float d = Vector3.Distance(raw[i], raw[i + 1]); int m = Mathf.Max(1, Mathf.RoundToInt(d / Step)); for (int k = 0; k < m; k++) line.Add(Vector3.Lerp(raw[i], raw[i + 1], k / (float)m)); }
            if (line.Count < 40) return; Cover(line); var best = new Kink { who = who }; int n = line.Count;
            foreach (float lat in lats)
            {
                var nrm = new Vector3[n]; var ys = new float[n]; var on = new string[n]; var go = new Vector3[n]; var at = new Vector3[n]; float y = float.NaN;
                for (int i = 0; i < n; i++)
                {
                    Vector3 f = line[Mathf.Min(i + 10, n - 1)] - line[Mathf.Max(0, i - 10)]; f.y = 0f; go[i] = f.normalized;
                    Vector3 o = line[i] + Vector3.Cross(Vector3.up, go[i]) * lat; if (followGround && !float.IsNaN(y)) o.y = y; at[i] = o;
                    if (Physics.Raycast(o + Vector3.up * 1.2f, Vector3.down, out var h, 4f, Mask)) { nrm[i] = h.normal; ys[i] = h.point.y; on[i] = h.collider.name; at[i] = h.point; y = h.point.y; }
                }
                foreach (float mph in new[] { 15f, 30f, 60f, 100f })
                    for (int s0 = 0; s0 < 6; s0++)
                    {
                        float step = mph * 0.44704f / 60f / Step; Vector3 ride = Vector3.zero; float last = 0f;
                        for (float x = s0 * step / 6f; x < n; x += step)
                        {
                            int i = (int)x; if (nrm[i] == Vector3.zero) { ride = Vector3.zero; continue; } if (ride == Vector3.zero) { ride = nrm[i]; last = ys[i]; continue; }
                            ride = Vector3.RotateTowards(ride, nrm[i], 1.5f * Mathf.Deg2Rad, 0f); float a = Vector3.Angle(ride, nrm[i]); bool up = Vector3.Dot(nrm[i], go[i]) < Vector3.Dot(ride, go[i]);
                            if (up && a > best.up) { best.up = a; best.rise = ys[i] - last; best.mph = mph; best.lat = lat; best.at = i * Step; best.on = on[i]; best.p = at[i]; }
                            if (!up) best.down = Mathf.Max(best.down, a); last = ys[i];
                        }
                    }
            }
            best.said = $"      {who}: up {S(best.up)} degrees at {S(best.at)} m, {S(best.lat)} m from the line, {best.mph} mph, on {best.on}, the ground {S(best.rise * 100f)} cm higher than a step before; down {S(best.down)}; at {S(best.p.x)} {S(best.p.y)} {S(best.p.z)}"; all.Add(best);
        }

        static void Sum(StringBuilder log, string head, int show = 8)
        {
            var o = all.OrderByDescending(k => k.up).ToList(); all.Clear(); if (o.Count == 0) { log.AppendLine(head + ": none"); return; }
            log.AppendLine($"{head}: {o.Count} lines; turning up more than 4 degrees {o.Count(k => k.up > 4f)}, 6: {o.Count(k => k.up > 6f)}, 8: {o.Count(k => k.up > 8f)} (of them on the road's own surface {o.Count(k => k.up > 8f && k.on == "Roads")}), 12: {o.Count(k => k.up > 12f)}, 20: {o.Count(k => k.up > 20f)}; the largest {S(o[0].up)}, the middle one {S(o[o.Count / 2].up)}");
            foreach (var k in o.Take(show)) log.AppendLine(k.said); File.WriteAllText(Env("PSX_KINKS_OUT"), log.ToString());
        }

        static List<Vector3> Of(CityMap.Edge e, float s0, float s1)
        {
            var l = new List<Vector3>(); int m = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(s1 - s0))); for (int i = 0; i <= m; i++) { float s = Mathf.Lerp(s0, s1, i / (float)m); var p = e.PointAt(s); l.Add(new Vector3(p.x, e.YAt(s), p.y)); } return l;
        }

        // the street, 30 m of the one before and of the one after (the straightest on)
        static List<Vector3> Through(CityMap.Edge e)
        {
            Vector2 Out(CityMap.Edge q, int node) => q.a == node ? q.TangentAt(0f) : -q.TangentAt(q.length);
            CityMap.Edge Next(int node, Vector2 dir) { CityMap.Edge b = null; float bd = 0.5f; foreach (int i in map.nodeEdges[node]) { var q = map.edges[i]; if (q == e || q.tunnel) continue; float d = Vector2.Dot(Out(q, node), dir); if (d > bd) { bd = d; b = q; } } return b; }
            var l = new List<Vector3>(); var was = Next(e.a, -e.TangentAt(0f));
            if (was != null) { float d = Mathf.Min(30f, was.length); var q = was.a == e.a ? Of(was, 0f, d) : Of(was, was.length, was.length - d); q.Reverse(); l.AddRange(q); }
            l.AddRange(Of(e, 0f, e.length)); var then = Next(e.b, e.TangentAt(e.length));
            if (then != null) { float d = Mathf.Min(30f, then.length); l.AddRange(then.a == e.b ? Of(then, 0f, d) : Of(then, then.length, then.length - d)); }
            var o = new List<Vector3>(); foreach (var p in l) if (o.Count == 0 || (p - o[o.Count - 1]).sqrMagnitude > 0.04f) o.Add(p); return o;
        }

        static void Export(string name, string what, List<Vector3> raw, StringBuilder log)
        {
            string dir = Env("PSX_PLACES_OUT"); if (dir == "") return; Cover(raw);
            var line = new List<Vector3>(); float left = 0f; for (int i = 0; i + 1 < raw.Count; i++) { float d = Vector3.Distance(raw[i], raw[i + 1]); while (left < d) { line.Add(Vector3.Lerp(raw[i], raw[i + 1], left / d)); left += 2f; } left -= d; }
            var got = new List<(string name, int layer, Vector3 at, List<Vector3> v, List<int> t)>(); int tris = 0;
            foreach (var key in TilesOf(raw))
                foreach (var (n, layer, at, m) in made[key])
                {
                    var v = m.vertices; var t = m.triangles; var id = new Dictionary<int, int>(); var nv = new List<Vector3>(); var nt = new List<int>();
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        var b = new Bounds(v[t[i]] + at, Vector3.zero); b.Encapsulate(v[t[i + 1]] + at); b.Encapsulate(v[t[i + 2]] + at); bool near = false; for (int k = 0; k < line.Count && !near; k += 3) near = b.SqrDistance(line[k]) < 30f * 30f; if (!near) continue;
                        for (int k = 0; k < 3; k++) { if (!id.TryGetValue(t[i + k], out int j)) { j = nv.Count; nv.Add(v[t[i + k]]); id[t[i + k]] = j; } nt.Add(j); }
                    }
                    if (nt.Count > 0) { got.Add((n, layer, at, nv, nt)); tris += nt.Count / 3; }
                }
            using (var w = new BinaryWriter(File.Create(Path.Combine(dir, name + ".bin"))))
            {
                w.Write(got.Count);
                foreach (var g in got)
                {
                    var s = Encoding.UTF8.GetBytes(g.name); w.Write(s.Length); w.Write(s); w.Write(g.layer); w.Write(g.at.x); w.Write(g.at.y); w.Write(g.at.z);
                    w.Write(g.v.Count); foreach (var q in g.v) { w.Write(q.x); w.Write(q.y); w.Write(q.z); } w.Write(g.t.Count); foreach (int i in g.t) w.Write(i);
                }
            }
            File.WriteAllLines(Path.Combine(dir, name + ".txt"), new[] { "# " + what }.Concat(line.Select(q => $"{S(q.x, "0.0000")} {S(q.y, "0.0000")} {S(q.z, "0.0000")}"))); log.AppendLine($"  written: {name}, {what}, {line.Count} points, {tris} triangles");
        }

        // ---- LIPS ACROSS THE WAY (the coordinator, 2026-12-25 11:10): every upright step of 1 in and more in the lanes a car drives ----
        class Lip { public string way, road, low, high; public int edge, tri; public float along, s, rise, lat0 = 99f, lat1 = -99f; public Vector3 p; public readonly HashSet<int> lines = new HashSet<int>(); public (int, int) tile; public bool up; }
        class Gap { public string way, road; public int edge; public float along, len, deep, lat0 = 99f, lat1 = -99f; public bool none; public Vector3 p; public readonly HashSet<int> lines = new HashSet<int>(); }
        static readonly List<Gap> gaps = new List<Gap>();
        const float LipM = 0.025f;
        static int holes; static double metres, rays;

        /// <summary>One edge, in the direction of travel: the lanes' band (no shoulders) read along lines <paramref name="gap"/> m apart, a ray every <paramref name="fine"/> m.
        /// A lip = the ground rises or falls by LipM and more within 10 cm of the way.</summary>
        static void Lips(string way, CityMap.Edge e, int dir, float alongAtStart, float fine, float gap, List<Lip> into)
        {
            int m = Mathf.Max(1, Mathf.CeilToInt(e.length)); var c = new Vector3[m + 1]; var r = new Vector3[m + 1]; var hw = new float[m + 1];
            for (int i = 0; i <= m; i++)
            {
                float s = e.length * i / m; if (dir < 0) s = e.length - s; var p = LineModel.LanePoint(e, s); var t = e.TangentAt(s) * dir; LineModel.CentreAt(e, s, out _, out float half); c[i] = new Vector3(p.x, e.YAt(s), p.y); r[i] = new Vector3(t.y, 0f, -t.x); hw[i] = Mathf.Max(0.4f, half - 0.5f * (e.shl + e.shr) - 0.5f);
            }
            Cover(c.ToList()); int n = Mathf.Max(8, Mathf.CeilToInt(e.length / fine)); int win = Mathf.Max(1, Mathf.RoundToInt(0.1f / fine)); float widest = hw.Max(); int L = Mathf.CeilToInt(widest / gap); metres += e.length;
            var y = new float[n + 1]; var name = new string[n + 1]; var tri = new int[n + 1]; var at = new Vector3[n + 1];
            for (int l = -L; l <= L; l++)
            {
                float lat = l * gap; float last = float.NaN;
                for (int i = 0; i <= n; i++)
                {
                    float f = (float)i / n * m; int k = Mathf.Min((int)f, m - 1); f -= k; float w = Mathf.Lerp(hw[k], hw[k + 1], f); y[i] = float.NaN; name[i] = null; if (Mathf.Abs(lat) > w) { last = float.NaN; continue; }
                    Vector3 o = Vector3.Lerp(c[k], c[k + 1], f) + Vector3.Lerp(r[k], r[k + 1], f) * lat; if (!float.IsNaN(last)) o.y = last; rays++;
                    if (Physics.Raycast(o + Vector3.up * 1.2f, Vector3.down, out var h, 4f, Mask)) { y[i] = last = h.point.y; name[i] = h.collider.name; tri[i] = h.triangleIndex; at[i] = h.point; } else holes++;
                }
                // GAPS (the coordinator, 11:27): no ground at all, or ground more than 4 in under the way on both sides of it, over 0.3 m of the way and more
                for (int i = 0; i < n; i++)
                {
                    if (i > 0 && float.IsNaN(y[i - 1])) continue; int near = Mathf.Max(2, Mathf.RoundToInt(0.2f / fine)); float y0 = i > 0 ? y[Mathf.Max(0, i - near)] : c[0].y; if (float.IsNaN(y0)) y0 = y[i - 1]; bool Off(int k) { float f = (float)k / n * m; int j = Mathf.Min((int)f, m - 1); return Mathf.Abs(lat) > Mathf.Lerp(hw[j], hw[j + 1], f - j); }
                    if (Off(i) || i > 0 && (name[i - 1] != "Roads" || name[Mathf.Max(0, i - near)] != "Roads") || !float.IsNaN(y[i]) && (i == 0 || y[i] > y0 - 0.1016f)) continue; int b = i; int far = Mathf.Min(n, i + Mathf.CeilToInt(40f / fine)); while (b < far && !Off(b) && (float.IsNaN(y[b]) || b < i + 2 || !(float.IsNaN(y[b - 1]) || y[b] - y[Mathf.Max(i, b - near)] > 0.08f))) b++;
                    float len = (b - i) * e.length / n; if (b >= far && b < n || Off(b) || len < 0.3f || b < n && name[b] != "Roads") { if (b > i) i = b; continue; }
                    float deep = 0f; bool none = false; for (int k = i; k < b; k++) if (float.IsNaN(y[k])) none = true; else deep = Mathf.Max(deep, y0 - y[k]); float along = alongAtStart + i * e.length / n; var q = gaps.LastOrDefault(x => x.way == way && x.edge == e.index && Mathf.Abs(x.along - along) < 4f);
                    if (q == null) { q = new Gap { way = way, road = e.name, edge = e.index, along = along, p = i > 0 ? at[i - 1] : c[0] }; gaps.Add(q); } q.lines.Add(l); q.lat0 = Mathf.Min(q.lat0, lat); q.lat1 = Mathf.Max(q.lat1, lat); q.len = Mathf.Max(q.len, len); q.deep = Mathf.Max(q.deep, deep); q.none |= none; i = b;
                }
                for (int i = 0; i + win <= n; i++)
                {
                    float d = y[i + win] - y[i]; if (float.IsNaN(d) || Mathf.Abs(d) < LipM) continue;
                    // (the whole face: as long as the next 10 cm go on the same way)
                    int a = i, b = i + win; while (b + 1 <= n && !float.IsNaN(y[b + 1]) && (y[b + 1] - y[b]) * Mathf.Sign(d) > 0.006f * fine / 0.05f) b++; float rise = y[b] - y[a]; int mid = (a + b) / 2; float along = alongAtStart + mid * e.length / n;
                    var q = into.LastOrDefault(x => x.way == way && x.edge == e.index && x.up == rise > 0f && Mathf.Abs(x.along - along) < 2.5f); if (q == null) { q = new Lip { way = way, road = e.name, edge = e.index, up = rise > 0f, along = along }; into.Add(q); }
                    q.lines.Add(l); q.lat0 = Mathf.Min(q.lat0, lat); q.lat1 = Mathf.Max(q.lat1, lat);
                    if (Mathf.Abs(rise) > Mathf.Abs(q.rise)) { q.rise = rise; q.p = at[mid]; q.low = name[rise > 0f ? a : b]; q.high = name[rise > 0f ? b : a]; q.tri = tri[mid]; q.s = dir > 0 ? mid * e.length / n : e.length - mid * e.length / n; q.tile = (Mathf.FloorToInt(at[mid].x / CityMeshes.TileSize), Mathf.FloorToInt(at[mid].z / CityMeshes.TileSize)); }
                    i = b;
                }
            }
        }
        /// <summary>What a lip is: the road's own surface against itself, the edge between road and verge, or a curb (5 cm and more up onto the ground: a median, an island, a corner).</summary>
        static string Kind(Lip q) => q.high == "Roads" && q.low == "Roads" ? "road on road" : q.high == "Ground" && Mathf.Abs(q.rise) > 0.07f ? "curb or island" : q.high == "Ground" ? "ground over road" : "road over ground";
        static string Say(Lip q, float gap) => $"      {q.way} at {S(q.along, "0")} m, {q.road}: {(q.up ? "up" : "down")} {S(Mathf.Abs(q.rise) * 39.37f)} in, {S((q.lines.Count) * gap)} m wide, from {S(q.lat0)} to {S(q.lat1)} m right of the lanes' middle, {Kind(q)}; at {S(q.p.x)} {S(q.p.y, "0.00")} {S(q.p.z)}; tile {q.tile.Item1},{q.tile.Item2} {q.high} tri {q.tri}; edge {q.edge} s {S(q.s)}";
        static void Table(StringBuilder log, List<Lip> l, float gap, string head, int show)
        {
            log.AppendLine($"{head}: {S((float)(metres / 1000.0))} km of road, {rays / 1e6:0.0} million rays, no ground under {holes} of them; {l.Count} lips of 1 in and more");
            log.AppendLine($"  GAPS in the driving surface, 0.3 m of the way and more: {gaps.Count}, the longest first (depth under the way before it):"); foreach (var q in gaps.OrderByDescending(x => x.len * Mathf.Min(8, x.lines.Count)).Take(60)) log.AppendLine($"      {q.way} at {S(q.along, "0")} m, {q.road}: {S(q.len)} m long, {S(q.lines.Count * gap)} m wide, from {S(q.lat0)} to {S(q.lat1)} m right of the lanes' middle, {(q.none ? "NO ground" : "")} {(q.deep > 0f ? $"{S(q.deep * 39.37f)} in deep" : "")}; at {S(q.p.x)} {S(q.p.y, "0.00")} {S(q.p.z)}; edge {q.edge}");
            foreach (var g in l.GroupBy(Kind).OrderByDescending(g => g.Count())) log.AppendLine($"    {g.Key,-18} {g.Count(),5}: up {g.Count(x => x.up),5} (1 to 2 in {g.Count(x => x.up && x.rise < 0.0508f)}, 2 to 4 in {g.Count(x => x.up && x.rise >= 0.0508f && x.rise < 0.1016f)}, 4 to 6 in {g.Count(x => x.up && x.rise >= 0.1016f && x.rise < 0.1524f)}, over 6 in {g.Count(x => x.up && x.rise >= 0.1524f)}); at least 1.5 m wide {g.Count(x => x.up && x.lines.Count * gap >= 1.5f)}");
            foreach (var g in l.Where(x => x.up).GroupBy(Kind).OrderBy(g => g.Key == "road on road" ? 0 : g.Key == "ground over road" ? 1 : g.Key == "road over ground" ? 2 : 3)) { log.AppendLine($"  {g.Key}, up in the direction of travel, the widest first:"); foreach (var q in g.OrderByDescending(x => x.lines.Count * gap * Mathf.Min(0.15f, x.rise)).Take(show)) log.AppendLine(Say(q, gap)); }
            File.WriteAllText(Env("PSX_KINKS_OUT"), log.ToString());
        }
        static void Tsv(string file, List<Lip> l, float gap) => File.WriteAllLines(file, new[] { "way\talong_m\troad\tedge\ts_m\tup\trise_cm\twidth_m\tlat_from\tlat_to\tkind\tx\ty\tz\ttile\tupper_mesh\ttriangle" }.Concat(l.OrderBy(q => q.way).ThenBy(q => q.along).Select(q => string.Join("\t", q.way, S(q.along), q.road, q.edge.ToString(), S(q.s), q.up ? "1" : "0", S(q.rise * 100f), S(q.lines.Count * gap), S(q.lat0), S(q.lat1), Kind(q), S(q.p.x, "0.00"), S(q.p.y, "0.000"), S(q.p.z, "0.00"), q.tile.Item1 + "," + q.tile.Item2, q.high, q.tri.ToString()))));

        public static void Run()
        {
            var log = new StringBuilder("HOW HARD THE CITY'S GROUND TURNS UP against the plane a wheel rides on (90 degrees a second), read every 0.1 m, ridden at 15, 30, 60, 100 mph from six starts\n"); var sw = System.Diagnostics.Stopwatch.StartNew(); var rnd = new System.Random(1225); int bad = 0;
            try
            {
                map = CityMap.Get(); CityMeshes.HouseMixPrime(map); trims = CityMeshes.NodeTrims(map); proc = CityBuildings.Precompute(map); System.Console.WriteLine($"[CityKinks] the map after {sw.Elapsed.TotalSeconds:0} s");
                string pick = Env("PSX_KINK_GROUPS") == "" ? "decks,crossings,streets,bridges,entrances,driveways" : Env("PSX_KINK_GROUPS"); bool Do(string g) => pick.Split(',').Contains(g);
                float W(CityMap.Edge e) => Mathf.Min(3f, e.width * 0.25f); string Link(CityMap.Edge e) => $"{e.name}, class {e.cls}{(e.link ? " link" : "")}";
                if (Do("decks"))
                {
                    foreach (var d in CityDecks.All)
                    {
                        if (!d.Listed || !CityDecks.Solve(map, d)) continue; var lap = d.lap.ToList(); Ride($"deck {d.way}, {d.levels} levels", lap, new[] { -1.2f, -0.7f, 0f, 0.7f, 1.2f }, false); int cut = lap.Count * 25 / Mathf.Max(100, Mathf.RoundToInt(lap.Zip(lap.Skip(1), (a, b) => (a - b).magnitude).Sum())); Ride($"INSIDE deck {d.way}, {d.levels} levels, without the first and last 25 m", lap.Skip(cut).Take(lap.Count - 2 * cut).ToList(), new[] { -1.2f, -0.7f, 0f, 0.7f, 1.2f }, false);
                        if (d.way == 255159816u) Export("deckreal_uptown_7", $"the whole lap of deck {d.way}, {d.levels} levels", lap, log); if (d.way == 90480727u) Export("deckreal_tryon_7", $"the whole lap of deck {d.way}, {d.levels} levels", lap, log);
                    }
                    Sum(log, "DECK LAPS, street, driveway, up, roof, down, street", 20);
                }
                if (Do("crossings"))
                {
                    CityRail.SolveAll(map, trims, proc); var lines = new Dictionary<string, List<Vector3>>();
                    foreach (var c in CityRail.Crossings.Where(c => c.kind == "AT-GRADE" && c.edge >= 0).GroupBy(c => (c.edge, Mathf.RoundToInt(c.at.x / 20f))).Select(g => g.First()).OrderBy(c => rnd.Next()).Take(80).ToList())
                    {
                        if (!map.NearestRoadPoint(c.at, 12f, false, out int ei, out float s, out _)) continue; var e = map.edges[ei]; var l = Of(e, Mathf.Max(0f, s - 60f), Mathf.Min(e.length, s + 60f)); string who = $"crossing {lines.Count} {Link(e)}"; lines[who] = l; Ride(who, l, new[] { -W(e), 0f, W(e) }, false);
                    }
                    var worst = all.OrderByDescending(k => k.up).FirstOrDefault(k => lines[k.who].Count > 90); if (worst != null) Export("crossing_real", "the hardest level crossing with 90 m of its road: " + worst.who, lines[worst.who], log); Sum(log, "LEVEL CROSSINGS");
                }
                if (Do("streets"))
                {
                    var lines = new Dictionary<string, List<Vector3>>(); int i = 0;
                    foreach (var e in map.edges.Where(e => !e.tunnel && e.length > 40f && e.length < 900f).OrderBy(e => rnd.Next()).Take(200).ToList())
                    {
                        string who = $"street {i++} {Link(e)}"; var l = Through(e); lines[who] = l; Ride(who, l, new[] { -W(e), 0f, W(e) }, false); if (i % 25 == 0) System.Console.WriteLine($"[CityKinks] {i} streets, {sw.Elapsed.TotalSeconds:0} s");
                    }
                    var worst = all.Where(k => k.on == "Roads").OrderByDescending(k => k.up).FirstOrDefault(); int no = 0; foreach (var k in all.Where(k => k.on == "Roads" && k.up > 8f).OrderByDescending(k => k.up).Take(12).ToList()) Export("street_" + ++no, "a street that turns up hard on its own surface: " + k.said.Trim(), lines[k.who], log); Sum(log, "STREETS DRAWN BY LOT, through both junctions", 14);
                }
                if (Do("bridges"))
                {
                    int i = 0; foreach (var e in map.edges.Where(e => e.bridge && !e.tunnel && e.length > 15f).OrderBy(e => rnd.Next()).Take(80).ToList()) Ride($"bridge {i++} {Link(e)}", Through(e), new[] { -W(e), 0f, W(e) }, false);
                    Sum(log, "BRIDGES, both joints");
                }
                // off the street into the entrance: from the middle of the street to some way past its edge
                List<Vector3> Across(CityMap.Edge e, float s, Vector2 n, float past)
                {
                    var p = e.PointAt(s); var t = e.TangentAt(s); float half = Mathf.Max(3f, Mathf.Abs(e.PaveEdgeM(s, Vector2.Dot(new Vector2(t.y, -t.x), n) > 0f ? 1 : -1))); var l = new List<Vector3>(); for (float x = 0f; x <= half + past; x += 1f) l.Add(new Vector3(p.x + n.x * x, e.YAt(s), p.y + n.y * x)); return l;
                }
                if (Do("entrances"))
                {
                    int i = 0; var lines = new Dictionary<string, List<Vector3>>();
                    foreach (var q in map.lotEntrances.OrderBy(q => rnd.Next()).Take(50).ToList()) { var e = map.edges[q.edge]; var t = e.TangentAt(q.s); var l = Across(e, q.s, new Vector2(-t.y, t.x) * q.side, 14f); string who = $"entrance {i++} {e.name} in"; lines[who] = l; Ride(who, l, new[] { -0.8f, 0f, 0.8f }, true); }
                    var worst = all.Where(k => k.on == "Roads").OrderByDescending(k => k.up).FirstOrDefault(); if (worst != null) Export("entrance_real", "the lot entrance that turns up hardest: " + worst.who, lines[worst.who], log); Sum(log, "LOT ENTRANCES off the street");
                }
                if (Do("driveways"))
                {
                    if (map.surveyLotsFrom < 0) CityMeshes.Build(map, trims, proc, 0, 9);   // (the surveyed lots join the map with the first tile that is built)
                    System.Console.WriteLine($"[CityKinks] {map.lots.Length} lots, the survey's from {map.surveyLotsFrom}, driveways {map.lots.Count(l => l.survey == 2)}");
                    var lines = new Dictionary<string, List<Vector3>>(); int i = 0;
                    foreach (var lot in map.lots.Where(l => l.survey == 2 && l.ring.Length > 2).OrderBy(l => rnd.Next()).Take(140).ToList())
                    {
                        if (i >= 50) break; var c = Vector2.zero; foreach (var p in lot.ring) c += p; c /= lot.ring.Length; if (!map.NearestRoadPoint(c, 40f, true, out int ei, out float s, out float dist) || dist < 5f) continue;
                        var e = map.edges[ei]; var l = Across(e, s, (c - e.PointAt(s)).normalized, 10f); string who = $"driveway {i++} {e.name} in"; lines[who] = l; Ride(who, l, new[] { -0.8f, 0f, 0.8f }, true);
                    }
                    var worst = all.OrderByDescending(k => k.up).FirstOrDefault(); if (worst != null) Export("driveway_real", "the driveway that turns up hardest: " + worst.who, lines[worst.who], log); Sum(log, "SURVEYED DRIVEWAYS off the street");
                }
                if (Do("spots"))
                {
                    // (PSX_KINK_SPOTS name:route:along:lat;...: 130 m of the race's way before the place and 90 after it, for the drive checks)
                    CityTracks.Register(map);
                    foreach (var w in Env("PSX_KINK_SPOTS").Split(';').Where(w => w.Length > 3).Select(w => w.Split(':')))
                    {
                        var q = map.routes.First(z => z.id == w[1]); float want = float.Parse(w[2], CultureInfo.InvariantCulture), lat = float.Parse(w[3], CultureInfo.InvariantCulture), along = 0f; var l = new List<Vector3>();
                        for (int k = 0; k < q.edges.Length; k++) { var e = map.edges[q.edges[k]]; int m = Mathf.Max(1, Mathf.CeilToInt(e.length)); for (int i = 0; i <= m; i++) { float a = along + e.length * i / m; if (a < want - 130f || a > want + 90f) continue; float s = q.dirs[k] > 0 ? e.length * i / m : e.length - e.length * i / m; var p = LineModel.LanePoint(e, s); var tt = e.TangentAt(s) * q.dirs[k]; var v = new Vector3(p.x + tt.y * lat, e.YAt(s), p.y - tt.x * lat); if (l.Count == 0 || (v - l[l.Count - 1]).magnitude > 0.5f) l.Add(v); } along += e.length; }
                        if (l.Count > 20) Export(w[0], $"{q.name}, 130 m before to 90 m after {w[2]} m, {w[3]} m right of the lanes' middle", l, log);
                    }
                }
                // (PSX_KINK_NODES name:node:most:lat;...: every way a car may drive through a node of the map, the straightest and widest first, 130 m before to 90 m after)
                foreach (var w in Env("PSX_KINK_NODES").Split(';').Where(w => w.Length > 3).Select(w => w.Split(':')))
                {
                    int node = int.Parse(w[1]); float lat = float.Parse(w[3], CultureInfo.InvariantCulture); var at = map.edges.Where(e => !e.tunnel && e.length > 1f && (e.a == node || e.b == node)).ToList(); if (at.Count < 2) { log.AppendLine($"  {w[0]}: node {node} has {at.Count} roads"); continue; }
                    Vector2 Out(CityMap.Edge e, int from) { var v = e.a == from ? e.TangentAt(Mathf.Min(8f, e.length * 0.5f)) : -e.TangentAt(e.length - Mathf.Min(8f, e.length * 0.5f)); return v.normalized; }
                    var ways = (from i in at from o in at where i != o && Vector2.Dot(Out(i, node), Out(o, node)) < -0.5f && (!i.oneway || i.b == node) && (!o.oneway || o.a == node) orderby -Vector2.Dot(Out(i, node), Out(o, node)) * 20f + i.width + o.width descending select (i, o)).Take(int.Parse(w[2])).ToList(); if (ways.Count == 0) log.AppendLine($"  {w[0]}: no way straight through node {node}"); int nth = 0;
                    foreach (var best in ways)
                    { nth++;
                    // the chain of edges: back from the node, then on from it, always the straightest road
                    List<(CityMap.Edge e, int dir)> Chain(CityMap.Edge e, int from, float want, bool on) { var c = new List<(CityMap.Edge, int)>(); float got = 0f; while (e != null && got < want && c.Count < 40) { int d = (e.a == from) == on ? 1 : -1; c.Add((e, d)); got += e.length; int next = e.a == from ? e.b : e.a; var was = e; Vector2 go = -Out(e, next); e = map.edges.Where(q => q != was && !q.tunnel && q.length > 1f && (q.a == next || q.b == next) && (!q.oneway || (q.a == next) == on) && Vector2.Dot(Out(q, next), go) > 0.7f).OrderByDescending(q => Vector2.Dot(Out(q, next), go) * 20f + (q.cls == was.cls ? 3f : 0f)).FirstOrDefault(); from = next; } return c; }
                    var back = Chain(best.i, node, 130f, false); var fwd = Chain(best.o, node, 90f, true); float before = back.Sum(q => q.e.length), al = 0f; back.Reverse(); var l = new List<Vector3>(); var names = new List<string>();
                    foreach (var (e, d) in back.Concat(fwd)) { names.Add($"{e.index}{(d > 0 ? "+" : "-")}"); int m = Mathf.Max(1, Mathf.CeilToInt(e.length)); for (int i = 0; i <= m; i++) { float a = al + e.length * i / m; if (a < before - 130f || a > before + 90f) continue; float s = d > 0 ? e.length * i / m : e.length - e.length * i / m; var p = LineModel.LanePoint(e, s); var tt = e.TangentAt(s) * d; float r = lat + (e.oneway ? 0f : e.width * 0.25f); var v = new Vector3(p.x + tt.y * r, e.YAt(s), p.y - tt.x * r); if (l.Count == 0 || (v - l[l.Count - 1]).magnitude > 0.5f) l.Add(v); } al += e.length; }
                    if (l.Count > 20) Export($"{w[0]}_{nth}", $"{best.i.name}, {Mathf.Min(130f, before):0} m before to 90 m after node {node}, way {nth} of {ways.Count}, {w[3]} m right of the driver's half, edges {string.Join(" ", names)}, bend {180f - Vector2.Angle(Out(best.i, node), Out(best.o, node)):0} degrees", l, log); else log.AppendLine($"  {w[0]}: line of {l.Count} points only"); }
                }
                if (Do("edges"))   // every edge of the map, to say what kind of place a lip is
                {
                    var t = new StringBuilder("edge\tlen\ta\tb\tdegA\tdegB\tcls\tlink\toneway\tbridge\ttunnel\tlayer\twidth\tax\taz\tbx\tbz\tname\n"); var deg = new Dictionary<int, int>(); foreach (var e in map.edges) { deg[e.a] = deg.GetValueOrDefault(e.a) + 1; deg[e.b] = deg.GetValueOrDefault(e.b) + 1; }
                    foreach (var e in map.edges) { Vector2 A = e.PointAt(0f), B = e.PointAt(e.length); t.Append(System.FormattableString.Invariant($"{e.index}\t{e.length:0.0}\t{e.a}\t{e.b}\t{deg[e.a]}\t{deg[e.b]}\t{e.cls}\t{(e.link ? 1 : 0)}\t{(e.oneway ? 1 : 0)}\t{(e.bridge ? 1 : 0)}\t{(e.tunnel ? 1 : 0)}\t{e.layer}\t{e.width:0.0}\t{A.x:0.0}\t{A.y:0.0}\t{B.x:0.0}\t{B.y:0.0}\t{e.name}\n")); }
                    File.WriteAllText(Env("PSX_KINKS_OUT") + ".edges.tsv", t.ToString()); log.AppendLine($"  {map.edges.Length} edges written");
                }
                if (Do("patches"))   // PSX_KINK_PATCHES name:x:y:z;... every triangle within 60 m, for near.js, cut.js and view.js
                    foreach (var w in Env("PSX_KINK_PATCHES").Split(';').Where(w => w.Length > 3).Select(w => w.Split(':')))
                    {
                        float x = float.Parse(w[1], CultureInfo.InvariantCulture), y = float.Parse(w[2], CultureInfo.InvariantCulture), z = float.Parse(w[3], CultureInfo.InvariantCulture); var l = new List<Vector3>(); for (int i = -30; i <= 30; i++) l.Add(new Vector3(x + i, y, z)); Export(w[0], $"60 m of ground around {w[1]} {w[3]}", l, log);
                    }
                if (Do("raceways"))
                {
                    CityTracks.Register(map); var l = new List<Lip>(); int count = 0; metres = rays = 0; holes = 0; gaps.Clear();
                    foreach (var q in map.routes.Where(q => Env("PSX_KINK_ROUTES") == "" || Env("PSX_KINK_ROUTES").Split(',').Contains(q.id)))
                    {
                        float along = 0f; int was = l.Count; for (int k = 0; k < q.edges.Length; k++) { var e = map.edges[q.edges[k]]; if (!e.tunnel) Lips(q.id, e, q.dirs[k], along, 0.05f, 0.5f, l); along += e.length; }
                        count++; log.AppendLine($"  route {q.id} ({q.name}), {S(along / 1000f)} km, {q.edges.Length} edges: up {l.Skip(was).Count(x => x.up)}, of them the road's own surface {l.Skip(was).Count(x => x.up && Kind(x) == "road on road")}"); System.Console.WriteLine($"[CityKinks] route {q.id}, {sw.Elapsed.TotalSeconds:0} s"); File.WriteAllText(Env("PSX_KINKS_OUT"), log.ToString());
                    }
                    Table(log, l, 0.5f, $"LIPS ON {count} RACE ROUTES", 40); Tsv(Env("PSX_KINKS_OUT") + ".tsv", l, 0.5f);
                }
                if (Do("allroads"))
                {
                    var l = new List<Lip>(); metres = rays = 0; holes = 0; gaps.Clear(); int i = 0; float T(float v) => Mathf.Floor(v / (CityMeshes.TileSize * 8f)); float cap = Env("PSX_KINK_MINUTES") == "" ? 40f : float.Parse(Env("PSX_KINK_MINUTES"), CultureInfo.InvariantCulture); double t0 = sw.Elapsed.TotalMinutes;
                    var es = map.edges.Where(e => !e.tunnel && e.length > 1f).OrderBy(e => T(e.PointAt(0f).x)).ThenBy(e => T(e.PointAt(0f).y)).ThenBy(e => Mathf.Floor(e.PointAt(0f).x / CityMeshes.TileSize)).ToList();
                    foreach (var e in es) { if (sw.Elapsed.TotalMinutes - t0 > cap) { log.AppendLine($"  stopped after {cap} minutes: {i} of {es.Count} edges read"); break; } Lips("city", e, 1, 0f, 0.1f, 0.75f, l); if (++i % 1000 == 0) { System.Console.WriteLine($"[CityKinks] {i} of {es.Count} edges, {l.Count} lips, {sw.Elapsed.TotalSeconds:0} s"); if (i % 5000 == 0) Tsv(Env("PSX_KINKS_OUT") + ".tsv", l, 0.75f); } }
                    Table(log, l, 0.75f, "LIPS IN THE LANES OF THE CITY", 40); Tsv(Env("PSX_KINKS_OUT") + ".tsv", l, 0.75f);
                }
            }
            catch (System.Exception x) { log.AppendLine("STOPPED: " + x); bad = 1; }
            log.AppendLine(Baked == "" ? "tiles built here" : $"tiles read from {Baked}, {missing} not there"); log.AppendLine($"done after {sw.Elapsed.TotalSeconds:0} s"); File.WriteAllText(Env("PSX_KINKS_OUT"), log.ToString()); System.Console.WriteLine(log); EditorApplication.Exit(bad);
        }
    }
}
