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
    /// The generator's buildings written out for an offline picture (BLDGCLT, 2026-12-21): runs in Unity or in CITYSIM
    /// (tools/citysim: no editor, no slot). PSX_SIM_SPOTS = "id|lat|lon;...", PSX_SIM_OUT = a folder, PSX_SIM_STATES = "off,old,new":
    /// off = every small-building switch off, old = SMALLBLDG2 (tonight's build), new = + SMALLBLDG3 (+ SB2BRICK with PSX_SB2_JOB_BRICK=1).
    /// Per spot and state, the 3 x 3 tiles round it: &lt;id&gt;_&lt;state&gt;.bin (each mesh: name, slots, world-space vertices, uv, colour,
    /// triangles) and the building pieces' placements; dump.txt holds the triangle counts, the tile hashes and the counters.
    ///   -executeMethod PSXRacing.EditorTools.BldgSimDump.Run
    /// </summary>
    public static class BldgSimDump
    {
        static Vector2 LL(double lat, double lon) =>
            new Vector2((float)((lon + 80.81770185962013) * 111320.0 * System.Math.Cos(35.18456 * System.Math.PI / 180.0)),
                        (float)((lat - 35.18456015184093) * 111132.0));

        public static void Run()
        {
            var I = CultureInfo.InvariantCulture;
            string dir = System.Environment.GetEnvironmentVariable("PSX_SIM_OUT") ?? "simdump";
            Directory.CreateDirectory(dir);
            var log = new StringBuilder("BLDG SIM DUMP " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            CityPropKit.BldgAssume = true;   // (no prefab in CITYSIM: the pieces' placements are what is wanted)
            var map = CityMap.Get();
            CityMeshes.HouseMixPrime(map);
            var trims = CityMeshes.NodeTrims(map);
            var proc = CityBuildings.Precompute(map);
            var fields = typeof(CityMeshes.TileMeshes).GetFields().Where(f => f.FieldType == typeof(Mesh)).ToArray();
            var spots = (System.Environment.GetEnvironmentVariable("PSX_SIM_SPOTS") ?? "dilworth|35.205589|-80.858297").Split(';');
            foreach (var st in (System.Environment.GetEnvironmentVariable("PSX_SIM_STATES") ?? "off,old,new").Split(','))
            {
                CityMeshes.SmallBldg2On = st != "off"; CityMeshes.SmallBldg3On = CityMeshes.SmallBldg3StripOn = st == "new"; CityMeshes.Sb3StripHeights(map);
                CityMeshes.SmallBldg2BrickOn = st == "new" && System.Environment.GetEnvironmentVariable("PSX_SB2_JOB_BRICK") == "1";
                foreach (var item in spots)
                {
                    var p = item.Split('|'); if (p.Length < 3) continue;
                    Vector2 at = LL(double.Parse(p[1], I), double.Parse(p[2], I));
                    int cx = Mathf.FloorToInt(at.x / CityMeshes.TileSize), cz = Mathf.FloorToInt(at.y / CityMeshes.TileSize);
                    long all = 0, bld = 0, pieces = 0; var hashes = new StringBuilder();
                    using (var w = new BinaryWriter(File.Create(Path.Combine(dir, $"{p[0]}_{st}.bin"))))
                    {
                        w.Write(at.x); w.Write(at.y);
                        int reach = p.Length > 3 ? int.Parse(p[3], I) : 1;
                        for (int dz = -reach; dz <= reach; dz++)
                            for (int dx = -reach; dx <= reach; dx++)
                            {
                                var tm = CityMeshes.Build(map, trims, proc, cx + dx, cz + dz);
                                ulong h = 1469598103934665603UL;
                                foreach (var f in fields)
                                {
                                    var m = f.GetValue(tm) as Mesh; if (m == null) continue;
                                    var v = m.vertices; var uv = m.uv; var col = m.colors32; long t = 0;
                                    w.Write(f.Name); w.Write(v.Length); w.Write(m.subMeshCount);
                                    foreach (var q in v) { w.Write(q.x + tm.origin.x); w.Write(q.y + tm.origin.y); w.Write(q.z + tm.origin.z); Mix(ref h, q.x); Mix(ref h, q.y); Mix(ref h, q.z); }
                                    for (int i = 0; i < v.Length; i++) { var u = i < uv.Length ? uv[i] : Vector2.zero; w.Write(u.x); w.Write(u.y); Mix(ref h, u.x); Mix(ref h, u.y); }
                                    for (int i = 0; i < v.Length; i++) { var c = i < col.Length ? col[i] : new Color32(128, 128, 128, 0); w.Write(c.r); w.Write(c.g); w.Write(c.b); w.Write(c.a); Mix(ref h, c.r | c.g << 8 | c.b << 16 | c.a << 24); }
                                    for (int s = 0; s < m.subMeshCount; s++)
                                    {
                                        string slot = f.Name == "buildings" && tm.buildingSlots != null && s < tm.buildingSlots.Length ? tm.buildingSlots[s].ToString() : f.Name + s;
                                        var ix = m.GetTriangles(s); w.Write(slot); w.Write(ix.Length);
                                        foreach (int i in ix) { w.Write(i); Mix(ref h, (float)i); }
                                        t += ix.Length / 3;
                                    }
                                    all += t; if (f.Name == "buildings") bld += t;
                                    Object.DestroyImmediate(m);
                                }
                                w.Write("PROPS"); w.Write(tm.props.Count);
                                foreach (var q in tm.props)
                                {
                                    w.Write(q.kind); w.Write(q.pos.x + tm.origin.x); w.Write(q.pos.y + tm.origin.y); w.Write(q.pos.z + tm.origin.z); w.Write(q.yaw); w.Write(q.length); w.Write(q.flags);
                                    if (q.kind >= CityPropKit.BldgFirst) pieces++;
                                    Mix(ref h, q.pos.x); Mix(ref h, q.pos.z); Mix(ref h, q.kind);
                                }
                                hashes.Append($" {cx + dx},{cz + dz}:{h:x16}");
                            }
                        w.Write("END");
                    }
                    int n = 0; foreach (var c in hashes.ToString()) if (c == ':') n++;
                    log.AppendLine(string.Format(I, "{0} {1}: {2} tiles, {3:0} triangles a tile ({4:0} buildings), {5} pieces;{6}", p[0], st, n, all / (double)n, bld / (double)n, pieces, hashes));
                }
                log.AppendLine($"  {st}: SB3 pack-house lots {CityMeshes.Sb3PropHouses}, wings {CityMeshes.Sb3Wings}, storefronts {CityMeshes.Sb3Storefronts}; {CityMeshes.Sb4Counts}");
            }
            File.WriteAllText(Path.Combine(dir, "dump.txt"), log.ToString());
            Debug.Log(log.ToString()); System.Console.WriteLine(log.ToString());
        }

        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }

        /// <summary>SMALL BUILDINGS 12: a corrected height must not move a road. Every mesh of a tile but its buildings (and the furniture the
        /// buildings carry), hashed on its own, for the tiles a lowered building touches and the ring round them. Run once with letter f (it
        /// writes PSX_SIM_OUT/tiles.txt) and once without: the two hash files must be equal. PSX_SIM_PART = k/n.</summary>
        public static void GroundHash()
        {
            string dir = Env("PSX_SIM_OUT", "simdump"), tag = Env("PSX_SIM_TAG", "x"), tf = Path.Combine(dir, "tiles.txt"); Directory.CreateDirectory(dir);
            var part = Env("PSX_SIM_PART", "0/1").Split('/'); int pk = int.Parse(part[0]), pn = int.Parse(part[1]);
            CityPropKit.BldgAssume = true;   // (the walks' slabs and stalls hang on the canopy's model)
            CityMeshes.Sb10ShrubsOn = Env("PSX_SIM_SHRUBS", "0") == "1";   // (they share the median plants' mesh)
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            float T = CityMeshes.TileSize;
            if (!File.Exists(tf))
            {
                var core = new HashSet<(int, int)>();
                foreach (int fi in CityMeshes.FeetSet)
                {
                    var f = map.footprints[fi]; float r = f.hu + f.hv;
                    for (int z = Mathf.FloorToInt((f.centre.y - r) / T); z <= Mathf.FloorToInt((f.centre.y + r) / T); z++)
                        for (int x = Mathf.FloorToInt((f.centre.x - r) / T); x <= Mathf.FloorToInt((f.centre.x + r) / T); x++) core.Add((x, z));
                }
                int every = int.Parse(Env("PSX_SIM_EVERY", "1")); var l = core.OrderBy(q => q.Item1).ThenBy(q => q.Item2).ToList(); var all = new SortedSet<(int, int)>();
                for (int i = 0; i < l.Count; i += every) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) all.Add((l[i].Item1 + dx, l[i].Item2 + dz));
                File.WriteAllLines(tf, all.Select(q => q.Item1 + " " + q.Item2)); System.Console.WriteLine($"{CityMeshes.FeetSet.Count} buildings in {l.Count} tiles; with neighbours {all.Count}");
            }
            var tiles = File.ReadAllLines(tf).Select(s => s.Split(' ')).Select(s => (x: int.Parse(s[0]), z: int.Parse(s[1]))).ToList();
            var fields = typeof(CityMeshes.TileMeshes).GetFields().Where(f => f.FieldType == typeof(Mesh)).ToArray();
            var sw = System.Diagnostics.Stopwatch.StartNew(); int done = 0;
            using (var w = new StreamWriter(Path.Combine(dir, $"ground_{tag}_{pk}.txt")))
                for (int i = pk; i < tiles.Count; i += pn)
                {
                    var tm = CityMeshes.Build(map, trims, proc, tiles[i].x, tiles[i].z); var sb = new StringBuilder(tiles[i].x + "," + tiles[i].z);
                    foreach (var f in fields)
                    {
                        var m = f.GetValue(tm) as Mesh; if (m == null) { sb.Append(' ').Append(f.Name).Append(":-"); continue; }
                        ulong h = 1469598103934665603UL;
                        foreach (var q in m.vertices) { Mix(ref h, q.x); Mix(ref h, q.y); Mix(ref h, q.z); }
                        foreach (var q in m.uv) { Mix(ref h, q.x); Mix(ref h, q.y); }
                        foreach (var c in m.colors32) Mix(ref h, c.r | c.g << 8 | c.b << 16 | c.a << 24);
                        for (int s = 0; s < m.subMeshCount; s++) foreach (int t in m.GetTriangles(s)) Mix(ref h, t);
                        sb.Append(' ').Append(f.Name).Append(':').Append(h.ToString("x16")); Object.DestroyImmediate(m);
                    }
                    w.WriteLine(sb); done++;
                    if (done % 50 == 0) { w.Flush(); System.Console.WriteLine($"{pk}: {done} tiles, {sw.Elapsed.TotalSeconds / done:0.00} s each"); }
                }
            System.Console.WriteLine($"{pk}: {done} tiles in {sw.Elapsed.TotalSeconds:0} s");
        }

        /// <summary>Every triangle of the ground's meshes of PSX_SIM_TILES ("x,z;x,z"), a line each: what a proof's differing tile differs in.</summary>
        public static void GroundTris()
        {
            var I = CultureInfo.InvariantCulture; string dir = Env("PSX_SIM_OUT", "simdump"), tag = Env("PSX_SIM_TAG", "x"); Directory.CreateDirectory(dir); CityPropKit.BldgAssume = true;
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            foreach (var t in Env("PSX_SIM_TILES", "1,14").Split(';'))
            {
                var c = t.Split(','); var tm = CityMeshes.Build(map, trims, proc, int.Parse(c[0]), int.Parse(c[1])); var sb = new StringBuilder();
                foreach (var name in Env("PSX_SIM_MESHES", "ground,roads,kerbs").Split(','))
                {
                    var m = typeof(CityMeshes.TileMeshes).GetField(name).GetValue(tm) as Mesh; if (m == null) continue;
                    var v = m.vertices; var col = m.colors32;
                    for (int s = 0; s < m.subMeshCount; s++)
                    {
                        var q = m.GetTriangles(s);
                        for (int i = 0; i + 2 < q.Length; i += 3)
                        {
                            sb.Append(name).Append(' ').Append(s);
                            for (int k = 0; k < 3; k++) { var w = v[q[i + k]]; sb.Append(string.Format(I, " {0:0.000} {1:0.000} {2:0.000}", w.x + tm.origin.x, w.y + tm.origin.y, w.z + tm.origin.z)); }
                            if (col.Length > 0) { var w = col[q[i]]; sb.Append($" {w.r} {w.g} {w.b} {w.a}"); }
                            sb.Append('\n');
                        }
                    }
                }
                File.WriteAllText(Path.Combine(dir, $"tris_{t}_{tag}.txt"), sb.ToString());
            }
        }

        /// <summary>Which of the things letter f changes moves a tile's ground: the tiles built with f, then with its heights, classes and
        /// height-table rows put back one after the other. Prints the ground meshes' hash after each (compare with GroundHash without f).</summary>
        public static void FeetWhy()
        {
            CityPropKit.BldgAssume = true;
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            var tiles = Env("PSX_SIM_TILES", "1,14").Split(';').Select(t => t.Split(',')).Select(c => (x: int.Parse(c[0]), z: int.Parse(c[1]))).ToList();
            string H(int x, int z)
            {
                var tm = CityMeshes.Build(map, trims, proc, x, z); var sb = new StringBuilder();
                foreach (var name in new[] { "ground", "roads", "kerbs", "medianPlants" })
                {
                    var m = typeof(CityMeshes.TileMeshes).GetField(name).GetValue(tm) as Mesh; if (m == null) { sb.Append(" -"); continue; }
                    ulong h = 1469598103934665603UL;
                    foreach (var q in m.vertices) { Mix(ref h, q.x); Mix(ref h, q.y); Mix(ref h, q.z); }
                    foreach (var q in m.uv) { Mix(ref h, q.x); Mix(ref h, q.y); }
                    foreach (var c in m.colors32) Mix(ref h, c.r | c.g << 8 | c.b << 16 | c.a << 24);
                    for (int s = 0; s < m.subMeshCount; s++) foreach (int t in m.GetTriangles(s)) Mix(ref h, t);
                    sb.Append(' ').Append(h.ToString("x16").Substring(0, 8));
                }
                return sb.ToString();
            }
            void All(string what) { foreach (var t in tiles) System.Console.WriteLine($"WHY {t.x},{t.z} {what}:{H(t.x, t.z)}"); }
            All("f"); All("again");
            var set = CityMeshes.FeetSet.ToList(); var fs = map.footprints;
            var now = set.Select(i => (fs[i].h, fs[i].style, fs[i].flats, fs[i].propKind)).ToList();
            var lr = (System.Collections.IDictionary)typeof(CityMeshes).GetField("lrOf", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public).GetValue(null);
            foreach (int i in set) fs[i].h = fs[i].feetH0; All("heights");
            for (int k = 0; k < set.Count; k++) { fs[set[k]].h = now[k].h; fs[set[k]].style = fs[set[k]].wasStyle; fs[set[k]].flats = 0; } All("classes");
            for (int k = 0; k < set.Count; k++) { fs[set[k]].style = now[k].style; fs[set[k]].flats = now[k].flats; if (fs[set[k]].propGround != 0) fs[set[k]].propKind = fs[set[k]].propGround; } All("towers");
            foreach (int i in set) { fs[i].propKind = 0; if (fs[i].feetUse) lr.Remove(i); } All("rows");
            foreach (int i in set) { fs[i].h = fs[i].feetH0; fs[i].style = fs[i].wasStyle; fs[i].flats = 0; } All("rows+heights+classes");
            foreach (int i in set) if (fs[i].propGround != 0) fs[i].propKind = fs[i].propGround; All("everything");
        }

        /// <summary>What a tile's ground reads round PSX_SIM_TILES, as text for a diff: the generated buildings, the yards' houses, the outlines' ground
        /// classes, the stations, the lots, the streets' curb classes and every plain static number or cache of CityMeshes.</summary>
        public static void GroundReads()
        {
            const System.Reflection.BindingFlags All = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
            string dir = Env("PSX_SIM_OUT", "simdump"), tag = Env("PSX_SIM_TAG", "x"); Directory.CreateDirectory(dir); CityPropKit.BldgAssume = true; CityMeshes.Sb10ShrubsOn = false;
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            using (var w = new StreamWriter(Path.Combine(dir, "reads_" + tag + ".txt")))
            {
                string Show(object o)
                {
                    if (o == null) return "null";
                    var t = o.GetType();
                    if (o is string || t.IsPrimitive || t.IsEnum) return System.Convert.ToString(o, CultureInfo.InvariantCulture);
                    if (o is Vector2 v2) return $"({v2.x:0.###} {v2.y:0.###})"; if (o is Vector3 v3) return $"({v3.x:0.###} {v3.y:0.###} {v3.z:0.###})"; if (o is Vector4 v4) return $"({v4.x:0.###} {v4.y:0.###} {v4.z:0.###} {v4.w:0.###})";
                    if (o is System.Collections.IEnumerable en) { var q = new List<string>(); foreach (var x in en) { q.Add(Show(x)); if (q.Count > 60) break; } return "[" + string.Join(" ", q) + "]"; }
                    if (o is Object) return t.Name;
                    return "{" + string.Join(" ", t.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).Select(f => f.Name + "=" + Show(f.GetValue(o)))) + "}";
                }
                foreach (var tt in Env("PSX_SIM_TILES", "1,14").Split(';'))
                {
                    var c = tt.Split(','); int X = int.Parse(c[0]), Z = int.Parse(c[1]);
                    var tm = CityMeshes.Build(map, trims, proc, X, Z);
                    for (int z = Z - 1; z <= Z + 1; z++)
                        for (int x = X - 1; x <= X + 1; x++)
                        {
                            if (proc.TryGetValue(((long)x << 24) ^ (z & 0xFFFFFF), out var bl)) foreach (var b in bl) w.WriteLine($"{tt} B {x},{z} {b.pos.x:0.00} {b.pos.y:0.00} yaw {b.yaw:0.000} {b.w:0.00} {b.d:0.00} kind {b.kind} gable {b.gable}");
                            var ht = typeof(CityHouses).GetMethod("TileOf", All).Invoke(null, new object[] { x, z });
                            foreach (var h in (System.Collections.IEnumerable)ht.GetType().GetField("houses", All).GetValue(ht)) w.WriteLine($"{tt} H {x},{z} {Show(h)}");
                            var fl = map.FootprintsInTile(x, z);
                            if (fl != null) foreach (int i in fl) { var f = map.footprints[i]; w.WriteLine($"{tt} F {x},{z} {i} {f.GroundHouse} {f.GroundProp} {f.gable} {f.replaced} {f.hidden} {f.part} {f.landmark} {f.minH} apron {CityMeshes.G2ApronOf(map, i)} yard {CityMeshes.G2YardOf(map, i)} {f.centre.x:0.00} {f.centre.y:0.00} {f.hu:0.00} {f.hv:0.00} {f.pts.Length}"); }
                        }
                    foreach (var e in map.edges)
                    {
                        var m = e.PointAt(e.length * 0.5f); if (m.x < (X - 1) * 256 || m.x > (X + 2) * 256 || m.y < (Z - 1) * 256 || m.y > (Z + 2) * 256) continue;
                        w.WriteLine($"{tt} E {e.index} {e.name} curb {Show(typeof(CityMeshes).GetMethod("Cs3ClassBits", All)?.Invoke(null, new object[] { map, e }))} w {e.width:0.00}");
                    }
                    foreach (var f in typeof(CityMeshes.TileMeshes).GetFields()) if (!typeof(Object).IsAssignableFrom(f.FieldType)) { string t = Show(f.GetValue(tm)); w.WriteLine($"{tt} TM {f.Name} {t.Substring(0, System.Math.Min(4000, t.Length))}"); }
                }
                foreach (var st in map.stations ?? new CityStations.Station[0]) w.WriteLine($"ST {st.index} {st.centre.x:0.00} {st.centre.y:0.00} {st.replaced} {st.claims.Length} {st.lotIndex} {st.paveLots}");
                w.WriteLine("LOTS " + map.lots.Length);
            }
        }

        /// <summary>SMALL BUILDINGS 12: every generated shop and office box of the frontage loop (PSX_SIM_OUT/boxes.txt: x z width depth yaw height
        /// style street), for the offline check against the county's commercial survey (tools/city/box_survey.py).</summary>
        public static void Boxes()
        {
            string dir = Env("PSX_SIM_OUT", "simdump"); Directory.CreateDirectory(dir);
            CityBuildings.FrontageLog = new List<string>(); CityBuildings.Precompute(CityMap.Get());
            File.WriteAllLines(Path.Combine(dir, "boxes_" + Env("PSX_SIM_TAG", "x") + ".txt"), CityBuildings.FrontageLog);
            System.Console.WriteLine(CityBuildings.FrontageLog.Count + " boxes; " + CityBuildings.FrontageReport);
        }

        /// <summary>SMALL BUILDINGS 13: every building with a wall longer than PSX_SIM_LONG (45) m, what class draws it, and the street it looks at.</summary>
        public static void LongList()
        {
            var I = CultureInfo.InvariantCulture; string dir = Env("PSX_SIM_OUT", "simdump"); Directory.CreateDirectory(dir); float min = float.Parse(Env("PSX_SIM_LONG", "45"), I);
            var map = CityMap.Get(); CityBuildings.Precompute(map); var sb = new StringBuilder();
            for (int i = 0; i < map.footprints.Length; i++)
            {
                var f = map.footprints[i]; if (f.pts == null || f.pts.Length < 3 || f.hidden || f.part || f.replaced || f.landmark != 0) continue;
                float L = 0f; for (int k = 0; k < f.pts.Length; k++) L = Mathf.Max(L, Vector2.Distance(f.pts[k], f.pts[(k + 1) % f.pts.Length]));
                if (L < min) continue;
                sb.AppendLine(string.Format(I, "{0}\t{1:0.0}\t{2:0}\t{3}\t{4:0.0}\t{5:0.0}", i, L, map.footprintBounds.Contains(f.centre) ? 1 : 0, CityMeshes.LongDescribe(map, i), f.centre.x, f.centre.y));
            }
            File.WriteAllText(Path.Combine(dir, "long.txt"), sb.ToString()); System.Console.WriteLine("long list written");
        }

        /// <summary>The walls of the buildings PSX_SIM_IDS (a,b,...) as letter l reads them.</summary>
        public static void LongWalls()
        {
            var map = CityMap.Get(); CityBuildings.Precompute(map);
            foreach (var id in Env("PSX_SIM_IDS", "31688").Split(',')) System.Console.WriteLine(CityMeshes.LongWalls(map, int.Parse(id)));
        }

        /// <summary>SMALL BUILDINGS 12: what letter s lays on the tiles round PSX_SIM_SPOTS (slabs, stalls, cars, mill houses) and what a tile costs.</summary>
        public static void Lots()
        {
            CityPropKit.BldgAssume = true;
            var I = CultureInfo.InvariantCulture; var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            foreach (var item in Env("PSX_SIM_SPOTS", "southblvd|35.173172|-80.875983").Split(';'))
            {
                var p = item.Split('|'); Vector2 at = LL(double.Parse(p[1], I), double.Parse(p[2], I)); int cx = Mathf.FloorToInt(at.x / CityMeshes.TileSize), cz = Mathf.FloorToInt(at.y / CityMeshes.TileSize);
                CityMeshes.Sb12Reset(); var sw = System.Diagnostics.Stopwatch.StartNew(); long tris = 0; double worst = 0;
                for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    double t0 = sw.Elapsed.TotalMilliseconds; var tm = CityMeshes.Build(map, trims, proc, cx + dx, cz + dz); worst = System.Math.Max(worst, sw.Elapsed.TotalMilliseconds - t0);
                    foreach (var f in typeof(CityMeshes.TileMeshes).GetFields()) if (f.FieldType == typeof(Mesh) && f.GetValue(tm) is Mesh m && m != null) { for (int s = 0; s < m.subMeshCount; s++) tris += m.GetTriangles(s).Length / 3; Object.DestroyImmediate(m); }
                }
                CityMeshes.Sb12BakeCheck(9, out string line);
                System.Console.WriteLine($"{p[0]}: tile {cx},{cz}; {sw.Elapsed.TotalMilliseconds / 9:0} ms a tile (max {worst:0}), {tris / 9} triangles a tile; {line}; {CityMeshes.LgCounts}");
            }
        }

        /// <summary>What lies on the lots round each PSX_SIM_SPOTS place, for a plan drawn offline: the lots' rings, the tile's stall lines and
        /// parked cars, the buildings and the roads. &lt;id&gt;_lots.tsv in PSX_SIM_OUT.</summary>
        public static void LotMap()
        {
            CityPropKit.BldgAssume = true;
            var I = CultureInfo.InvariantCulture; var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            string S(float v) => v.ToString("0.0#", I); string Pts(IEnumerable<Vector2> l) => string.Join(";", l.Select(q => S(q.x) + "," + S(q.y)));
            foreach (var item in Env("PSX_SIM_SPOTS", "southblvd|35.173172|-80.875983").Split(';'))
            {
                var p = item.Split('|'); Vector2 at = LL(double.Parse(p[1], I), double.Parse(p[2], I)); float R = 170f;
                int cx = Mathf.FloorToInt(at.x / CityMeshes.TileSize), cz = Mathf.FloorToInt(at.y / CityMeshes.TileSize); var o = new StringBuilder($"at\t{S(at.x)},{S(at.y)}\n");
                foreach (var l in map.lots) if (l.ring.Any(q => (q - at).magnitude < R)) o.Append($"lot\t{(l.aisleOnly ? 1 : 0)}\t{(l.runN != null ? l.runN.Length : 0)}\t{Pts(l.ring)}\n");
                for (int i = 0; i < map.footprints.Length; i++) { var f = map.footprints[i]; if (f.pts != null && !f.hidden && (f.centre - at).magnitude < R + 60f) o.Append($"b\t{i}\t{f.style}\t{S(f.h)}\t{(f.replaced ? 1 : 0)}\t{Pts(f.pts)}\n"); }
                foreach (var e in map.edges) for (float s = 0f; s < e.length; s += 6f) { var q = e.PointAt(s); if ((q - at).magnitude < R) o.Append($"r\t{e.index}\t{S(e.width)}\t{S(q.x)},{S(q.y)}\n"); }
                CityMeshes.Sb12Reset();
                for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    CityMeshes.Sb18Map = Enumerable.Repeat('.', 128 * 128).ToArray();
                    var tm = CityMeshes.Build(map, trims, proc, cx + dx, cz + dz); var org = new Vector2((cx + dx) * CityMeshes.TileSize, (cz + dz) * CityMeshes.TileSize);
                    foreach (var b in CityMeshes.Sb15TakenNow()) if ((b.c - at).magnitude < R) o.Append($"s\t{S(b.c.x)},{S(b.c.y)}\t{S(b.n.x)},{S(b.n.y)}\n");
                    foreach (var b in CityMeshes.Sb18StallsNow()) if ((new Vector2(b.x, b.y) - at).magnitude < R) o.Append($"t\t{S(b.x)},{S(b.y)}\t{S(b.z)},{S(b.w)}\n");
                    foreach (var l in tm.lamps) { var w = org + new Vector2(l.foot.x, l.foot.z); if ((w - at).magnitude < R) o.Append($"p\t{l.kind}\t{S(w.x)},{S(w.y)}\n"); }
                    for (int gz = 0; gz < 128; gz++) { var row = new StringBuilder(); for (int gx = 0; gx < 128; gx++) row.Append(CityMeshes.Sb18Map[gz * 128 + gx]); o.Append($"g\t{S(org.x)},{S(org.y + gz * 2f)}\t{row}\n"); }
                    foreach (var q in tm.props) if (q.kind >= CityPropKit.ParkedFirst) { var w = org + new Vector2(q.pos.x, q.pos.z); if ((w - at).magnitude < R) o.Append($"c\t{S(w.x)},{S(w.y)}\t{S(q.yaw)}\n"); }
                }
                File.WriteAllText(Path.Combine(Env("PSX_SIM_OUT", "."), p[0] + "_lots.tsv"), o.ToString());
                CityMeshes.Sb12BakeCheck(9, out string line); System.Console.WriteLine($"{p[0]}: {line}; {CityMeshes.Sb15Counts}; {CityMeshes.LgCounts}");
            }
        }

        static void Mix(ref ulong h, float f) { uint v = (uint)System.BitConverter.SingleToInt32Bits(f); for (int b = 0; b < 4; b++) { h ^= (v >> (8 * b)) & 0xFF; h *= 1099511628211UL; } }
        static void Mix(ref ulong h, int v) { for (int b = 0; b < 4; b++) { h ^= (ulong)((v >> (8 * b)) & 0xFF); h *= 1099511628211UL; } }
    }
}
