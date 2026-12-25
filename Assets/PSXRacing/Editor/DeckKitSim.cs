using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE PARKING DECKS, COUNTED (decks2-1224): every mapped deck of the city, what is drawn there and how much of it the race
    /// routes see. Runs in Unity or in CITYSIM (tools/citysim.ps1 -Method PSXRacing.EditorTools.DeckKitSim.Census). PSX_SIM_OUT = a folder.
    /// </summary>
    public static class DeckKitSim
    {
        static readonly CultureInfo I = CultureInfo.InvariantCulture;
        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }

        public static void Census()
        {
            string dir = Env("PSX_SIM_OUT", "simdump"); Directory.CreateDirectory(dir);
            var map = CityMap.Get(); CityTracks.Register(map);
            // the routes' stations, 20 m apart
            var st = new List<(string id, float at, Vector2 p)>();
            foreach (var r in map.routes)
            {
                if (r.id.EndsWith(CheckpointFile.RevSuffix)) continue;
                float run = 0f, next = 0f;
                for (int i = 0; i < r.edges.Length; i++)
                {
                    var e = map.edges[r.edges[i]];
                    for (; next <= run + e.length; next += 20f) { float s = next - run; st.Add((r.id, next, e.PointAt(r.dirs[i] < 0 ? e.length - s : s))); }
                    run += e.length;
                }
                System.Console.WriteLine($"route {r.id}: {run:0} m, {r.name}");
            }
            // (CITYSIM reads no folder of resources: the added tracks' stations come as a list, "id metres x z" a line)
            string extra = Env("PSX_SIM_STATIONS", "");
            if (extra.Length > 0 && File.Exists(extra))
                foreach (var l in File.ReadAllLines(extra)) { var q = l.Split(' '); if (q.Length == 4 && !map.routes.Any(r => r.id == q[0])) st.Add((q[0], float.Parse(q[1], I), new Vector2(float.Parse(q[2], I), float.Parse(q[3], I)))); }
            // the streets inside the freeway loop, for the free drive
            foreach (var e in map.edges)
                if (!e.link && !e.tunnel && e.cls >= 1 && e.cls <= 4 && CityPoles.Uptown(map, e.PointAt(e.length * 0.5f)))
                    for (float s = 10f; s < e.length; s += 20f) st.Add(("streets", s, e.PointAt(s)));
            var sb = new StringBuilder("row\tx\tz\tlevels\tbld\tloop\tfront\tdrivable\th\tarea\tstyle\treplaced\tprop\tparts\tnearest\tnearRoute\tatM\tscore\tstreets\tseenM\tbyRoute\tlat\tlon\twhy\n");
            foreach (var d in CityMeshes.DeckRows(map))
            {
                float h = 0f, area = 0f, near = 1e9f, nearAt = 0f, score = 0f, street = 0f; int seen = 0, style = -1, prop = 0, parts = 0; bool repl = false; string nearR = "";
                var by = new Dictionary<string, float>();
                if (d.bld >= 0)
                {
                    var f = map.footprints[d.bld]; h = f.h; style = f.style; repl = f.replaced; prop = f.propKind;
                    for (int i = 0, j = f.pts.Length - 1; i < f.pts.Length; j = i++) area += (f.pts[j].x * f.pts[i].y - f.pts[i].x * f.pts[j].y) * 0.5f;
                    area = Mathf.Abs(area);
                    for (int q = 0; q < map.footprints.Length; q++) if (map.footprints[q].part && map.footprints[q].outline == d.bld) parts++;
                    foreach (var (id, at, p) in st)
                    {
                        float c = Vector2.Distance(p, f.centre);
                        if (c > 420f) continue;
                        // each wall that faces the station with nothing in between
                        float s = 0f; bool any = false;
                        for (int i = 0; i < f.pts.Length; i++)
                        {
                            Vector2 a = f.pts[i], b = f.pts[(i + 1) % f.pts.Length], w = b - a; float len = w.magnitude;
                            if (len < 6f) continue;
                            var n = new Vector2(w.y, -w.x) / len; var m = (a + b) * 0.5f; var to = p - m; float dist = to.magnitude;
                            if (dist < near && id != "streets") { near = dist; nearR = id; nearAt = at; }
                            float cos = Vector2.Dot(to, n) / Mathf.Max(dist, 1f);
                            if (cos < 0.08f || dist > 300f) continue;
                            bool clear = true;
                            for (float t = 2.5f; t < dist - 3f && clear; t += 4f) clear = map.FootprintClear(m + to * (t / dist), 0.3f);
                            if (!clear) continue;
                            any = true; s += len * Mathf.Min(h, 14f) * cos / Mathf.Max(dist * dist, 100f);
                        }
                        if (!any) continue;
                        if (id == "streets") { street += s; continue; }
                        seen++; score += s; by.TryGetValue(id, out float o); by[id] = o + 20f;
                    }
                }
                double lat = 35.18456015184093 + d.at.y / 111132.0, lon = -80.81770185962013 + d.at.x / (111320.0 * System.Math.Cos(35.18456 * System.Math.PI / 180.0));
                sb.AppendLine(string.Join("\t", d.row, d.at.x.ToString("0", I), d.at.y.ToString("0", I), d.levels, d.bld, d.loop ? 1 : 0, d.front ? 1 : 0, d.drivable ? 1 : 0, h.ToString("0.0", I), area.ToString("0", I), style, repl ? 1 : 0, prop, parts,
                    near.ToString("0", I), nearR, nearAt.ToString("0", I), score.ToString("0.00", I), street.ToString("0.00", I), seen * 20, string.Join(",", by.OrderByDescending(q => q.Value).Select(q => q.Key + ":" + q.Value.ToString("0", I))), lat.ToString("0.00000", I), lon.ToString("0.00000", I), d.why));
            }
            File.WriteAllText(Path.Combine(dir, "deck_census.tsv"), sb.ToString());
            System.Console.WriteLine(sb.ToString().Split('\n').Length - 2 + " decks -> deck_census.tsv");
        }

        /// <summary>Tiles for the offline picture (scratch only): PSX_SIM_SPOTS = "id x z reach;..." -> id_TAG.bin: every mesh's slots with their
        /// vertices (world), UV0, UV1, colour and triangles, then the placements. And a line a tile: what the decks add.</summary>
        public static void Dump()
        {
            string dir = Env("PSX_SIM_OUT", "simdump"), tag = Env("PSX_SIM_TAG", "new"); Directory.CreateDirectory(dir);
            CityPropKit.BldgAssume = true;
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            var fields = typeof(CityMeshes.TileMeshes).GetFields().Where(f => f.FieldType == typeof(Mesh) && f.Name != "buildingCollider").ToArray();
            foreach (var spot in Env("PSX_SIM_SPOTS", "a -3314 3844 0").Split(';'))
            {
                var q = spot.Split(' '); if (q.Length < 4) continue;
                float px = float.Parse(q[1], I), pz = float.Parse(q[2], I); int reach = int.Parse(q[3]);
                // (a deck's own tile: the one its middle stands in)
                foreach (var d in CityMeshes.DeckRows(map)) if (d.bld >= 0 && (d.at - new Vector2(px, pz)).sqrMagnitude < 4f) { var c = map.footprints[d.bld].centre; px = c.x; pz = c.y; break; }
                int cx = Mathf.FloorToInt(px / CityMeshes.TileSize), cz = Mathf.FloorToInt(pz / CityMeshes.TileSize);
                using (var w = new BinaryWriter(File.Create(Path.Combine(dir, $"{q[0]}_{tag}.bin"))))
                {
                    w.Write(px); w.Write(pz);
                    for (int dz = -reach; dz <= reach; dz++)
                        for (int dx = -reach; dx <= reach; dx++)
                        {
                            CityMeshes.DeckKitStats.Reset();
                            var tm = CityMeshes.Build(map, trims, proc, cx + dx, cz + dz); int all = 0, room = 0, bld = 0, draws = 0;
                            foreach (var f in fields)
                            {
                                var m = f.GetValue(tm) as Mesh; if (m == null) continue;
                                var v = m.vertices; var uv = m.uv; var col = m.colors32; var fac = new List<Vector4>(); m.GetUVs(1, fac);
                                for (int s = 0; s < m.subMeshCount; s++)
                                {
                                    var ix = m.GetTriangles(s); if (ix.Length == 0) continue;
                                    string slot = f.Name == "buildings" && tm.buildingSlots != null && s < tm.buildingSlots.Length ? tm.buildingSlots[s].ToString() : f.Name == "roads" && tm.roadSlots != null && s < tm.roadSlots.Length && tm.roadSlots[s] == CityMeshes.Slot.DeckFloor ? "DeckFloor" : f.Name == "ground" && tm.groundSlots != null && s < tm.groundSlots.Length && tm.groundSlots[s] != CityMeshes.Slot.Ground ? "ground" + tm.groundSlots[s] : f.Name;
                                    draws++; all += ix.Length / 3; if (f.Name == "buildings") bld += ix.Length / 3; if (slot == "DeckRoom") room += ix.Length / 3;
                                    var at = new Dictionary<int, int>(); var list = new List<int>(); foreach (int i in ix) if (!at.ContainsKey(i)) { at[i] = list.Count; list.Add(i); }
                                    w.Write(slot); w.Write(list.Count); w.Write(ix.Length);
                                    foreach (int i in list)
                                    {
                                        w.Write(v[i].x + tm.origin.x); w.Write(v[i].y + tm.origin.y); w.Write(v[i].z + tm.origin.z);
                                        var u = i < uv.Length ? uv[i] : Vector2.zero; w.Write(u.x); w.Write(u.y);
                                        var g = i < fac.Count ? fac[i] : Vector4.zero; w.Write(g.x); w.Write(g.y); w.Write(g.z); w.Write(g.w);
                                        var c = i < col.Length ? col[i] : new Color32(128, 128, 128, 0); w.Write(c.r); w.Write(c.g); w.Write(c.b); w.Write(c.a);
                                    }
                                    foreach (int i in ix) w.Write(at[i]);
                                }
                                Object.DestroyImmediate(m);
                            }
                            w.Write("PROPS"); w.Write(tm.props.Count);
                            foreach (var o in tm.props) { w.Write(o.kind); w.Write(o.pos.x + tm.origin.x); w.Write(o.pos.y + tm.origin.y); w.Write(o.pos.z + tm.origin.z); w.Write(o.yaw); w.Write(o.length); w.Write(o.tint.r); w.Write(o.tint.g); w.Write(o.tint.b); w.Write(o.tint.a); }
                            System.Console.WriteLine($"{q[0]} {tag} tile {cx + dx},{cz + dz}: {all} triangles ({bld} buildings, {room} rooms) {draws} submeshes; decks {CityMeshes.DeckKitStats.decks} walls {CityMeshes.DeckKitStats.walls} plain {CityMeshes.DeckKitStats.plain} mouths {CityMeshes.DeckKitStats.mouths} poles {CityMeshes.DeckKitStats.poles} cars {CityMeshes.DeckKitStats.cars}");
                        }
                    w.Write("END");
                }
            }
            foreach (var d in CityDecks.All) if (d.ok) System.Console.WriteLine($"drivable deck at {d.c.x:0},{d.c.y:0}: {d.levels} levels, stair core {(d.stair ? "stands" : "none, " + d.stairWhy)}, {d.trisDeck} triangles");
            System.Console.WriteLine(CityMeshes.DeckFrontReport);
        }

        /// <summary>The far copies of every deck, the skyline's and the proxies': triangles, what landed in slots they do not draw, and a mesh a kind to look at.</summary>
        public static void Far()
        {
            string dir = Env("PSX_SIM_OUT", "simdump"), tag = Env("PSX_SIM_TAG", "new"); Directory.CreateDirectory(dir); CityPropKit.BldgAssume = true;
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); CityBuildings.Precompute(map);
            var el = new List<int>(); var rows = new HashSet<int>(CityMeshes.DeckRows(map).Where(r => r.bld >= 0).Select(r => r.bld));
            for (int i = 0; i < map.footprints.Length; i++) { var f = map.footprints[i]; if (f.hidden || f.pts == null || f.pts.Length < 3) continue; if (rows.Contains(i) || f.part && rows.Contains(f.outline)) el.Add(i); }
            var sm = CityMeshes.BuildSkyline(map, trims, el);
            var o = new CityMeshes.ProxyOut(); int none = 0, most = 0;
            foreach (int i in el) { int t0 = o.t.Sum(l => l == null ? 0 : l.Count); CityMeshes.EmitProxy(map, trims, i, o, Vector2.zero); int n = o.t.Sum(l => l == null ? 0 : l.Count) - t0; if (n == 0) none++; most = Mathf.Max(most, n / 3); }
            System.Console.WriteLine($"{tag}: {el.Count} shapes; skyline {sm.triangles} triangles; proxies {o.t.Sum(l => l == null ? 0 : l.Count) / 3} triangles, the heaviest {most}, {none} empty; slots " + string.Join(" ", o.t.Select((l, k) => l == null || l.Count == 0 ? null : (CityMeshes.Slot)k + "=" + l.Count / 3).Where(x => x != null)));
            using (var w = new BinaryWriter(File.Create(Path.Combine(dir, $"far_{tag}.bin"))))
            {
                w.Write(0f); w.Write(0f);
                var v = sm.mesh.vertices; var uv = sm.mesh.uv; var col = sm.mesh.colors32; var fac = new List<Vector4>(); sm.mesh.GetUVs(1, fac);
                for (int s = 0; s < sm.slots.Length; s++)
                {
                    var ix = sm.indices[s]; if (ix.Length == 0) continue; w.Write(sm.slots[s].ToString()); w.Write(v.Length); w.Write(ix.Length);
                    for (int i = 0; i < v.Length; i++) { w.Write(v[i].x); w.Write(v[i].y); w.Write(v[i].z); w.Write(uv[i].x); w.Write(uv[i].y); w.Write(fac[i].x); w.Write(fac[i].y); w.Write(fac[i].z); w.Write(fac[i].w); w.Write(col[i].r); w.Write(col[i].g); w.Write(col[i].b); w.Write(col[i].a); }
                    foreach (int i in ix) w.Write(i);
                }
                w.Write("END");
            }
        }

        /// <summary>What stands before the decks' entrances: every deck tile built and planted, each entrance found by its own light, and every tree, pole,
        /// lamp, signal, sign and prop within the entrance's width + 0.5 m a side, from the wall to the pavement's edge -> deck_blocked_part.tsv.</summary>
        public static void Blocked()
        {
            string dir = Env("PSX_SIM_OUT", "simdump"); var part = Env("PSX_SIM_PART", "0/1").Split('/'); int pk = int.Parse(part[0]), pn = int.Parse(part[1]);
            Directory.CreateDirectory(dir); CityPropKit.BldgAssume = true;
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            var decks = CityMeshes.DeckRows(map).Where(r => r.bld >= 0 && !r.drivable && map.footprints[r.bld].deck > 0).ToList();
            if (Env("PSX_SIM_ROWS", "").Length > 0) { var only = new HashSet<string>(Env("PSX_SIM_ROWS", "").Split(',')); decks = decks.Where(r => only.Contains(r.row.ToString())).ToList(); }   // some rows only
            if (Env("PSX_SIM_ALL", "").Length > 0) decks = decks.Where(r => r.row.ToString() == Env("PSX_SIM_ALL", "")).ToList();
            var tiles = decks.Select(r => map.footprints[r.bld].centre).Select(c => (x: Mathf.FloorToInt(c.x / CityMeshes.TileSize), z: Mathf.FloorToInt(c.y / CityMeshes.TileSize))).Distinct().OrderBy(t => t.x).ThenBy(t => t.z).ToList();
            var fields = typeof(CityMeshes.TileMeshes).GetFields().Where(f => f.FieldType == typeof(Mesh)).ToArray();
            var had = new Dictionary<(int, int), (List<(string what, Vector2 p)> things, List<Vector2> lights)>();
            (List<(string, Vector2)>, List<Vector2>) Tile(int x, int z)
            {
                if (had.TryGetValue((x, z), out var got)) return got;
                var l = new List<(string, Vector2)>(); var li = new List<Vector2>();
                var tm = CityMeshes.Build(map, trims, proc, x, z); Vector2 P(Vector3 v) => new Vector2(v.x + tm.origin.x, v.z + tm.origin.z);
                foreach (var a in tm.lamps) if (a.kind == CityMeshes.LampDeck) li.Add(P(a.foot)); else l.Add(("lamp", P(a.foot)));
                foreach (var a in tm.props) if (a.kind < CityPropKit.DeckLight) l.Add(("prop " + a.kind, P(a.pos)));
                foreach (var a in tm.streetTrees) l.Add((a.dress == CityMeshes.DressMedian ? "median tree" : "street tree", P(a.foot)));
                var tt = CityTrees.Build(map, trims, proc, tm, x, z);
                foreach (var a in tt.trees) l.Add(("tree", new Vector2(a.foot.x, a.foot.z)));
                if (tt.poles != null) { foreach (var a in tt.poles.poles) l.Add(("power pole", new Vector2(a.foot.x, a.foot.z))); }
                if (tt.signals != null) foreach (var a in tt.signals.poles) l.Add(("signal pole", new Vector2(a.foot.x, a.foot.z)));
                if (tt.signs != null) foreach (var a in tt.signs.posts) l.Add(("sign post", new Vector2(a.centre.x, a.centre.z)));
                foreach (var f in fields) if (f.GetValue(tm) is Mesh m && m != null) Object.DestroyImmediate(m);
                return had[(x, z)] = (l, li);
            }
            using (var w = new StreamWriter(Path.Combine(dir, $"deck_blocked_{pk}.tsv")))
                for (int i = pk; i < tiles.Count; i += pn)
                {
                    int tx = tiles[i].x, tz = tiles[i].z; var (_, lights) = Tile(tx, tz);
                    foreach (var r in decks)
                    {
                        var f = map.footprints[r.bld]; if (Mathf.FloorToInt(f.centre.x / CityMeshes.TileSize) != tx || Mathf.FloorToInt(f.centre.y / CityMeshes.TileSize) != tz) continue;
                        int mouths = 0;
                        foreach (var q in lights)
                        {
                            float best = 1.6f; Vector2 n = default;
                            for (int k = 0; k < f.pts.Length; k++) { Vector2 a = f.pts[k], b = f.pts[(k + 1) % f.pts.Length]; float d = RoadsideOccupancy.DistToSeg(q, a, b); if (d < best && Vector2.Distance(a, b) > 7f) { best = d; n = new Vector2(b.y - a.y, a.x - b.x).normalized; } }
                            if (n == default || best < 0.3f) continue;
                            mouths++;
                            Vector2 wall = q + n * 0.8f, side = new Vector2(-n.y, n.x);
                            float curb = 12f; for (float o = 0.5f; o < 20f; o += 0.5f) if (map.NearestRoadPoint(wall + n * o, 12f, true, out int ei, out float arc, out _) && CityMeshes.OffRoadModel(map.edges[ei], trims, arc, wall + n * o) <= 0.05f) { curb = o; break; }
                            var seen = new HashSet<(int, int)> { (tx, tz) };
                            foreach (var c in new[] { wall + n * curb + side * 5f, wall + n * curb - side * 5f, wall + side * 5f, wall - side * 5f }) seen.Add((Mathf.FloorToInt(c.x / CityMeshes.TileSize), Mathf.FloorToInt(c.y / CityMeshes.TileSize)));
                            var hit = new List<string>(); string all = Env("PSX_SIM_ALL", "");   // (a row: everything within 14 m of its entrance)
                            if (all == r.row.ToString()) for (int ix = -1; ix < 2; ix++) for (int iz = -1; iz < 2; iz++) foreach (var (what, p) in Tile(tx + ix, tz + iz).Item1) if (Vector2.Distance(p, wall) < 26f) w.WriteLine(string.Format(I, "A\t{0}\t{1}\t{2:0.0}\t{3:0.0}\tout {4:0.0}\taside {5:0.0}", r.row, what, p.x, p.y, Vector2.Dot(p - wall, n), Vector2.Dot(p - wall, side)));
                            foreach (var t in seen) foreach (var (what, p) in Tile(t.Item1, t.Item2).Item1) { float o = Vector2.Dot(p - wall, n), s = Vector2.Dot(p - wall, side); if (o > 0.1f && o < curb + 1f && Mathf.Abs(s) < 4.1f) hit.Add(string.Format(I, "{0} ({1:0.0} out, {2:0.0} aside)", what, o, s)); }
                            w.WriteLine(string.Format(I, "M\t{0}\t{1:0.0}\t{2:0.0}\t{3}\tcurb {4:0.0}\t{5}", r.row, wall.x, wall.y, r.loop ? "loop" : "outside", curb, hit.Count == 0 ? "free" : string.Join("; ", hit)));
                        }
                        if (mouths == 0) w.WriteLine($"N\t{r.row}");
                    }
                    w.Flush(); had.Clear();
                }
            System.Console.WriteLine($"{pk}: done");
        }

        /// <summary>Every deck of the city as it is built: its tile's meshes made with the switch as it stands -> deck_all_TAG_part.tsv, a line a
        /// deck (what was drawn, its entrance, how far its walls stand off the ground outside), and a line a tile with triangles and submeshes.</summary>
        public static void All()
        {
            string dir = Env("PSX_SIM_OUT", "simdump"), tag = Env("PSX_SIM_TAG", "new"); var part = Env("PSX_SIM_PART", "0/1").Split('/'); int pk = int.Parse(part[0]), pn = int.Parse(part[1]);
            Directory.CreateDirectory(dir); CityPropKit.BldgAssume = true;
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            var rows = CityMeshes.DeckRows(map).Where(r => r.bld >= 0).ToList();
            var tiles = rows.Select(r => map.footprints[r.bld].centre).Select(c => (x: Mathf.FloorToInt(c.x / CityMeshes.TileSize), z: Mathf.FloorToInt(c.y / CityMeshes.TileSize))).Distinct().OrderBy(t => t.x).ThenBy(t => t.z).ToList();
            var fields = typeof(CityMeshes.TileMeshes).GetFields().Where(f => f.FieldType == typeof(Mesh)).ToArray();
            using (var w = new StreamWriter(Path.Combine(dir, $"deck_all_{tag}_{pk}.tsv")))
            {
                for (int i = pk; i < tiles.Count; i += pn)
                {
                    CityMeshes.DeckKitStats.Reset(); CityMeshes.DfDrawn.Clear();
                    var tm = CityMeshes.Build(map, trims, proc, tiles[i].x, tiles[i].z); int tris = 0, sub = 0, bt = 0, coll = 0;
                    foreach (var f in fields)
                    {
                        if (!(f.GetValue(tm) is Mesh m) || m == null) continue; int n = 0; for (int s = 0; s < m.subMeshCount; s++) { int k = (int)m.GetIndexCount(s) / 3; n += k; if (k > 0 && f.Name != "buildingCollider") sub++; }
                        if (f.Name == "buildingCollider") coll = n; else tris += n; if (f.Name == "buildings") bt = n; Object.DestroyImmediate(m);
                    }
                    w.WriteLine(string.Format(I, "T\t{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8}", tiles[i].x, tiles[i].z, tris, bt, coll, sub, tm.lamps.Count, tm.props.Count(o => o.kind >= CityPropKit.DeckLight && o.kind <= CityPropKit.DeckCabinet), tm.props.Count));
                    foreach (var r in rows)
                    {
                        var f = map.footprints[r.bld]; if (Mathf.FloorToInt(f.centre.x / CityMeshes.TileSize) != tiles[i].x || Mathf.FloorToInt(f.centre.y / CityMeshes.TileSize) != tiles[i].z) continue;
                        string got = r.drivable ? "drivable" : CityMeshes.DfDrawn.TryGetValue(r.bld, out var g) ? g : f.deck == 0 ? "not marked" : "NOT DRAWN";
                        w.WriteLine(string.Format(I, "D\t{0}\t{1:0}\t{2:0}\t{3}\t{4}\t{5}\t{6:0.0}\t{7}\t{8}\t{9}\t{10}\t{11}\t{12}\t{13}", r.row, f.centre.x, f.centre.y, r.bld, r.loop ? "loop" : "outside", f.deck, f.h, got, f.landmark, f.replaced, f.hidden, f.style, f.wasStyle, r.why));
                    }
                    w.Flush();
                }
            }
            System.Console.WriteLine($"{pk}: {tiles.Count} deck tiles; {CityMeshes.DeckFrontReport}");
        }
    }
}
