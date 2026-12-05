using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE GROUND AUDIT (city-ground, 2026-12-03; the owner: "large angular
    /// patches of grass/concrete that aren't accurate"). City-wide, in one run:
    ///   1. CENSUS: every PSX_GROUND_STRIDE-th tile each way (default 4: a
    ///      sixteenth of the city), every 8 m cell: the old rule's concrete by
    ///      cause (the Uptown disc, the 20 m halo, the frontage), the new
    ///      ground's paved share (4x4 points a cell), and the STAIRCASE: the
    ///      length of grass/concrete boundary that runs along the 8 m lattice,
    ///      all of it and where it can be seen (not under a road, a lot or a
    ///      building) - old, and new (only a median cell can still step).
    ///   2. PLACES: a dozen spread places of each kind (picked by a fixed hash,
    ///      never by look), each a 160 m square rasterised at 1 m: the old and
    ///      new class of every metre (grass, concrete, lot asphalt, building,
    ///      road), the buildings by kind and the frontage distance - for the
    ///      scorecard against the state aerials (tools/city/ground/score.py; aerials fetched by tools/city/ground/fetch_aerials.py into scratch only),
    ///      and the old Uptown disc as one 2,400 m raster.
    ///   3. COST: PSX_GROUND_COST tiles built old and new (quickest of three):
    ///      ground vertices, triangles, build ms.
    ///   -executeMethod PSXRacing.EditorTools.CityAudit.RunGround
    /// PSX_GROUND_OUT: the folder (default ground_audit beside Assets).
    /// PSX_GROUND_PARTS: any of "census,places,disc,cost" (default all).
    /// </summary>
    public static partial class CityAudit
    {
        const float GrBox = 160f;
        static readonly string[] GrKinds = { "uptown_block", "strip_mall", "big_box", "office_park", "industrial", "school", "church", "apartments", "house_street", "highway_verge", "interchange" };

        /// <summary>
        /// (city-ground round 3) The yards' rows worked out live and kept in Resources/charlotte_yards.bytes,
        /// and the lot entrances for that lot set in Resources/charlotte_lotent.bytes (both read at load when
        /// they were made for the same data and rule).
        ///   -executeMethod PSXRacing.EditorTools.CityAudit.YardBake
        /// </summary>
        public static void YardBake()
        {
            Environment.SetEnvironmentVariable("PSX_YARDS_LIVE", "1");
            Environment.SetEnvironmentVariable("PSX_LOTENT_LIVE", "1");
            int code = 0;
            var map = CityMap.Get();
            if (map == null || !CityMeshes.YardsOn || !CityMeshes.Ground2On) { Debug.LogError("[YardBake] no map, or the yards are off"); code = 1; }
            else
            {
                // (yards fix 12-04 PM) THE SIGNS: every business pole sign and billboard on the tiles a yard's driveway
                // reaches, as placed (no sign yields to a yard or its driveway); a sign foot inside a yard driveway's way
                // (+1.5 m) becomes a veto the next pass moves that driveway off. Run until "conflicts 0".
                {
                    var trims = CityMeshes.NodeTrims(map);
                    var bld = CityBuildings.Precompute(map);
                    var tileSet = new HashSet<long>();
                    foreach (var w in CityMeshes.YardWays)
                        for (int k = 0; k <= 1; k++)
                        {
                            var p = w.mouth + w.n * (k * w.gap);
                            tileSet.Add(((long)Mathf.FloorToInt(p.x / CityMeshes.TileSize) << 32) ^ (uint)Mathf.FloorToInt(p.y / CityMeshes.TileSize));
                        }
                    int conflicts = 0, signs = 0, tilesN = 0;
                    var newV = new List<Vector2>(CityMeshes.YardVetoes);
                    foreach (long key in tileSet)
                    {
                        int tx = (int)(key >> 32), tz = (int)(uint)(key & 0xFFFFFFFF);
                        var tm = CityMeshes.Build(map, trims, bld, tx, tz);
                        if (tm == null) continue;
                        var tt = CityTrees.Build(map, trims, bld, tm, tx, tz);
                        tilesN++;
                        if (tt != null && tt.signs != null)
                            foreach (var sg in tt.signs.signs)
                            {
                                signs++;
                                foreach (var w in CityMeshes.YardWays)
                                {
                                    var d = sg.pos - w.mouth;
                                    if (d.sqrMagnitude > (w.gap + 40f) * (w.gap + 40f)) continue;
                                    float a = Vector2.Dot(d, w.n), b = Vector2.Dot(d, w.t);
                                    if (a >= -3.5f - CityMeshes.YardSignClearM && a <= w.gap + 1f + CityMeshes.YardSignClearM && Mathf.Abs(b) <= w.half + 2.3f + CityMeshes.YardSignClearM)
                                    {
                                        conflicts++;
                                        bool have = false; foreach (var v in newV) if ((v - sg.pos).sqrMagnitude < 0.01f) have = true;
                                        if (!have) newV.Add(sg.pos);
                                        Debug.Log($"[YardBake] SIGN {sg.kind} at ({sg.pos.x:0.0},{sg.pos.y:0.0}) inside a yard driveway's way at ({w.mouth.x:0.0},{w.mouth.y:0.0})");
                                        break;
                                    }
                                }
                            }
                        if (tt != null && tt.mesh != null) UnityEngine.Object.DestroyImmediate(tt.mesh);
                        CnDestroy(tm);
                    }
                    Debug.Log($"[YardBake] SIGNS: {tilesN} tiles with a yard driveway, {signs} signs, conflicts {conflicts} (vetoes {CityMeshes.YardVetoes.Count} -> {newV.Count}); {CityMeshes.LotEntStats.yieldedToSign} driveway places passed over for a sign");
                    CityMeshes.YardVetoes.Clear(); CityMeshes.YardVetoes.AddRange(newV);
                }
                string p1 = "Assets/PSXRacing/Resources/" + CityMeshes.YardResName + ".bytes";
                var b1 = CityMeshes.YardBytes();
                File.WriteAllBytes(p1, b1); AssetDatabase.ImportAsset(p1);
                Debug.Log($"[YardBake] {p1}: {b1.Length} bytes; {CityMeshes.YardStats.Line()}");
                foreach (var d in CityMeshes.YardDebug) Debug.Log("[YardBake] DEBUG " + d);
                var b2 = CityMeshes.LotEntBytes(map);
                string p2 = "Assets/PSXRacing/Resources/" + CityMeshes.LotEntResName + ".bytes";
                if (b2 == null) { Debug.LogError("[YardBake] no lot entrance result"); code = 1; }
                else { File.WriteAllBytes(p2, b2); AssetDatabase.ImportAsset(p2); Debug.Log($"[YardBake] {p2}: {b2.Length} bytes; {CityMeshes.LotEntStats.Line()}"); }
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>
        /// (yards round, 12-04 PM) THE SAME-CITY CHECK: on the 24 cost tiles (and the Milton Road and big_box_04
        /// tiles) every building as built (its tile's buildings mesh, vertex by vertex: kind, variant, shopfront,
        /// place) and every sign (kind, place) written to same_buildings.tsv / same_signs.tsv; a run with
        /// PSX_CITY_YARDS=0 and one without are compared line by line.
        /// </summary>
        static void GrSame(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> buildings, string dir)
        {
            var tiles = new List<Vector2Int>();
            int utx = Mathf.FloorToInt(map.uptown.x / CityMeshes.TileSize), utz = Mathf.FloorToInt(map.uptown.y / CityMeshes.TileSize);
            tiles.Add(new Vector2Int(utx, utz));
            var seen = new HashSet<long>();
            var order = new List<(uint h, int fi)>();
            for (int fi = 0; fi < map.footprints.Length; fi++) if (!(map.footprints[fi].style == 3 || map.footprints[fi].gable)) order.Add((GrHash((uint)fi * 40503u + 3u), fi));
            order.Sort((a, b) => a.h.CompareTo(b.h));
            foreach (var o in order)
            {
                if (tiles.Count >= 24) break;
                var c = map.footprints[o.fi].centre;
                int tx = Mathf.FloorToInt(c.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(c.y / CityMeshes.TileSize);
                if (seen.Add(((long)tx << 32) ^ (uint)tz)) tiles.Add(new Vector2Int(tx, tz));
            }
            foreach (var p in new[] { new Vector2(5923.8f, 6855.5f), new Vector2(7349.4f, 5623.0f), new Vector2(8228.8f, -4464.8f) })
                tiles.Add(new Vector2Int(Mathf.FloorToInt(p.x / CityMeshes.TileSize), Mathf.FloorToInt(p.y / CityMeshes.TileSize)));
            // (yards fix) widened: the 20 tiles with the most yard rows and 14 more spread by a second hash; a run with
            // PSX_SAME_TILES takes the list the other run wrote (same_tiles.txt), so both runs build the same tiles
            string fixedList = Environment.GetEnvironmentVariable("PSX_SAME_TILES");
            if (!string.IsNullOrEmpty(fixedList))
            {
                tiles.Clear();
                foreach (var it in fixedList.Split('/')) { var v = it.Split(','); if (v.Length == 2) tiles.Add(new Vector2Int(int.Parse(v[0]), int.Parse(v[1]))); }
            }
            else
            {
                var cnt = new Dictionary<long, int>();
                foreach (var L in map.lots)
                    if (L.yard) { var c = 0.5f * (L.ring[0] + L.ring[2]); long k = ((long)Mathf.FloorToInt(c.x / CityMeshes.TileSize) << 32) ^ (uint)Mathf.FloorToInt(c.y / CityMeshes.TileSize); cnt[k] = (cnt.TryGetValue(k, out int n0) ? n0 : 0) + 1; }
                var top = new List<KeyValuePair<long, int>>(cnt); top.Sort((a, b) => b.Value.CompareTo(a.Value));
                foreach (var kv in top) { if (tiles.Count >= 47) break; var t2 = new Vector2Int((int)(kv.Key >> 32), (int)(uint)(kv.Key & 0xFFFFFFFF)); if (!tiles.Contains(t2)) tiles.Add(t2); }
                var order2 = new List<(uint h, int fi)>();
                for (int fi = 0; fi < map.footprints.Length; fi++) if (!(map.footprints[fi].style == 3 || map.footprints[fi].gable)) order2.Add((GrHash((uint)fi * 69069u + 17u), fi));
                order2.Sort((a, b) => a.h.CompareTo(b.h));
                foreach (var o in order2) { if (tiles.Count >= 61) break; var c = map.footprints[o.fi].centre; var t2 = new Vector2Int(Mathf.FloorToInt(c.x / CityMeshes.TileSize), Mathf.FloorToInt(c.y / CityMeshes.TileSize)); if (!tiles.Contains(t2)) tiles.Add(t2); }
            }
            var tl = new StringBuilder(); foreach (var t2 in tiles) tl.Append(tl.Length > 0 ? "/" : "").Append($"{t2.x},{t2.y}");
            File.WriteAllText(Path.Combine(dir, "same_tiles.txt"), tl.ToString());
            var bsb = new StringBuilder("tile\tvertices\ttriangles\thash\n"); var msb = new StringBuilder("tile\troads_tris\tground_tris\tkerbs_tris\troads_hash\n"); var ssb = new StringBuilder("tile\tkind\tx\tz\tground\ttop\n");
            foreach (var t in tiles)
            {
                var tm = CityMeshes.Build(map, trims, buildings, t.x, t.y);
                if (tm == null) continue;
                uint h = 2166136261u; int nv = 0, nt = 0;
                if (tm.buildings != null)
                {
                    var v = tm.buildings.vertices; var uv = tm.buildings.uv; var tri = tm.buildings.triangles; nv = v.Length; nt = tri.Length / 3;
                    unchecked
                    {
                        for (int i = 0; i < v.Length; i++)
                        {
                            h = (h ^ (uint)Mathf.RoundToInt(v[i].x * 100f)) * 16777619u; h = (h ^ (uint)Mathf.RoundToInt(v[i].y * 100f)) * 16777619u; h = (h ^ (uint)Mathf.RoundToInt(v[i].z * 100f)) * 16777619u;
                            if (uv != null && i < uv.Length) { h = (h ^ (uint)Mathf.RoundToInt(uv[i].x * 1000f)) * 16777619u; h = (h ^ (uint)Mathf.RoundToInt(uv[i].y * 1000f)) * 16777619u; }
                        }
                        foreach (int k in tri) h = (h ^ (uint)k) * 16777619u;
                    }
                }
                bsb.AppendLine($"{t.x},{t.y}\t{nv}\t{nt}\t{h:x8}");
                {
                    uint rh = 2166136261u;
                    if (tm.roads != null) unchecked { foreach (var vv in tm.roads.vertices) { rh = (rh ^ (uint)Mathf.RoundToInt(vv.x * 100f)) * 16777619u; rh = (rh ^ (uint)Mathf.RoundToInt(vv.y * 100f)) * 16777619u; rh = (rh ^ (uint)Mathf.RoundToInt(vv.z * 100f)) * 16777619u; } }
                    msb.AppendLine($"{t.x},{t.y}\t{(tm.roads != null ? tm.roads.triangles.Length / 3 : 0)}\t{(tm.ground != null ? tm.ground.triangles.Length / 3 : 0)}\t{(tm.kerbs != null ? tm.kerbs.triangles.Length / 3 : 0)}\t{rh:x8}");
                }
                var tt = CityTrees.Build(map, trims, buildings, tm, t.x, t.y);
                if (tt != null && tt.signs != null)
                    foreach (var s in tt.signs.signs) ssb.AppendLine($"{t.x},{t.y}\t{s.kind}\t{s.pos.x:0.00}\t{s.pos.y:0.00}\t{s.ground:0.00}\t{s.top:0.00}");
                if (tt != null && tt.mesh != null) UnityEngine.Object.DestroyImmediate(tt.mesh);
                CnDestroy(tm);
            }
            File.WriteAllText(Path.Combine(dir, "same_buildings.tsv"), bsb.ToString());
            File.WriteAllText(Path.Combine(dir, "same_signs.tsv"), ssb.ToString());
            File.WriteAllText(Path.Combine(dir, "same_meshes.tsv"), msb.ToString());
        }

        public static void RunGround()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string dir = Environment.GetEnvironmentVariable("PSX_GROUND_OUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(root, "ground_audit");
            Directory.CreateDirectory(dir);
            string parts = Environment.GetEnvironmentVariable("PSX_GROUND_PARTS") ?? "census,places,disc,cost";
            int code = 0;
            var log = new StringBuilder();
            try
            {
                var map = CityMap.Get();
                var trims = CityMeshes.NodeTrims(map);
                var buildings = CityBuildings.Precompute(map);
                // warm every table a tile build fills (lots, lattice, line model) on the Uptown tile
                int utx = Mathf.FloorToInt(map.uptown.x / CityMeshes.TileSize), utz = Mathf.FloorToInt(map.uptown.y / CityMeshes.TileSize);
                var warm = CityMeshes.Build(map, trims, buildings, utx, utz); CnDestroy(warm);
                log.AppendLine($"[Ground] Ground2On default {CityMeshes.Ground2On}; yards shop {CityMeshes.G2YardShop} work {CityMeshes.G2YardWork} other {CityMeshes.G2YardOther}; frontage uptown {CityMeshes.G2FrontageUptownM}; aprons shop {CityMeshes.G2ApronShop} work {CityMeshes.G2ApronWork} school {CityMeshes.G2ApronSchool} worship {CityMeshes.G2ApronWorship} homes {CityMeshes.G2ApronHomes} other {CityMeshes.G2ApronOther} uptown {CityMeshes.G2ApronUptown} (within {CityMeshes.G2UptownM} m); frontage {CityMeshes.G2FrontageM} m past the walk");
                if (parts.Contains("same")) GrSame(map, trims, buildings, dir);
                if (parts.Contains("meshes"))
                {
                    // (yards fix) a tile's cost by mesh: triangles and submeshes (draws), and its trees
                    foreach (var p in new[] { new Vector2(7349.4f, 5623.0f), new Vector2(8228.8f, -4464.8f) })
                    {
                        int tx = Mathf.FloorToInt(p.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(p.y / CityMeshes.TileSize);
                        var tm = CityMeshes.Build(map, trims, buildings, tx, tz);
                        var sbm = new StringBuilder($"MESHES tile {tx},{tz} ({p.x:0},{p.y:0}):");
                        foreach (var (nm, m) in new[] { ("ground", tm.ground), ("roads", tm.roads), ("kerbs", tm.kerbs), ("barriers", tm.barriers), ("buildings", tm.buildings), ("structure", tm.structure) })
                            if (m != null) sbm.Append($" {nm} {m.triangles.Length / 3} tris {m.vertexCount} v {m.subMeshCount} sub;");
                        var tt = CityTrees.Build(map, trims, buildings, tm, tx, tz);
                        sbm.Append($" trees {(tt != null ? tt.trees.Count : 0)}, tree tris {(tt != null && tt.mesh != null ? tt.mesh.triangles.Length / 3 : 0)}; lot stall pieces {CityMeshes.LotStats.stallPieces}, islands {CityMeshes.LotStats.islands}");
                        log.AppendLine(sbm.ToString());
                        if (tt != null && tt.mesh != null) UnityEngine.Object.DestroyImmediate(tt.mesh);
                        CnDestroy(tm);
                    }
                }
                if (parts.Contains("yards"))
                {
                    // (round 3) the yards: rows, islands, driveways (the map's pass at load, and the census)
                    log.AppendLine("YARDS: " + CityMeshes.YardStats.Line() + $"; setback m (commercial, retail, industrial) {CityMeshes.YardSetbackM[1]}, {CityMeshes.YardSetbackM[2]}, {CityMeshes.YardSetbackM[3]}");
                    log.AppendLine("LOT ENTRANCES: " + CityMeshes.LotEntStats.Line());
                    var yc = CityMeshes.YardCensus(map);
                    log.AppendLine($"YARD CENSUS: {yc.yards} yard parcels; {yc.fronting} front a street (within walk + 12 m); {yc.withDrive} have a driveway (an entrance's way runs into the parcel within 30 m); " +
                                   $"{yc.frontingNoDrive} front a street with no driveway (a kerb all along); {yc.laid} have rows; " +
                                   $"green outlines {(CityMeshes.GreenOn ? "ON" : "OFF")} ({CityMeshes.GreenRingCount} rings): yard lots touching one {yc.yardLotsInGreen}, entrance corridors touching one {yc.corridorsInGreen}");
                    foreach (var s in yc.noDriveAt) log.AppendLine("  no driveway: " + s);
                    foreach (var d in CityMeshes.YardDebug) log.AppendLine("  YARD DEBUG " + d);
                    // the probe: yard lots and entrances within 150 m of each place
                    foreach (var item in (Environment.GetEnvironmentVariable("PSX_YARD_PROBE") ?? "").Split('/'))
                    {
                        var v = item.Split(','); if (v.Length < 3) continue;
                        var at = new Vector2(float.Parse(v[1], System.Globalization.CultureInfo.InvariantCulture), float.Parse(v[2], System.Globalization.CultureInfo.InvariantCulture));
                        int nl = 0, stalls = 0, mapped = 0; var sbp = new StringBuilder();
                        for (int li = 0; li < map.lots.Length; li++)
                        {
                            var L = map.lots[li]; if (L.ring == null) continue;
                            var c = 0.5f * (L.ring[0] + L.ring[L.ring.Length / 2]);
                            if ((c - at).magnitude > 150f) continue;
                            if (L.yard) { nl++; foreach (var n in L.runN) stalls += n; if (sbp.Length < 300) sbp.Append($" ({c.x:0},{c.y:0})"); } else mapped++;
                        }
                        int pk = CityMeshes.ParcelKindForTools(map, at, out bool hb);
                        log.AppendLine($"  probe {v[0]}: parcel kind {pk} building {hb}; yard lots within 150 m {nl} ({stalls} stalls) at{sbp}; other lots {mapped}; green {CityMeshes.GreenAt(at)}");
                    }
                }
                if (parts.Contains("census")) GrCensus(map, trims, buildings, log);
                if (parts.Contains("places")) GrPlaces(map, trims, buildings, dir, log);
                if (parts.Contains("disc")) GrRaster(map, trims, buildings, Path.Combine(dir, "disc.bin"), map.uptown - Vector2.one * 1200f, 2400, 2400);
                if (parts.Contains("cost")) GrCost(map, trims, buildings, dir, log);
            }
            catch (Exception ex) { log.AppendLine("FAILED: " + ex); Debug.LogException(ex); code = 1; }
            File.WriteAllText(Path.Combine(dir, "ground_audit.txt"), log.ToString());
            Debug.Log("[GroundAudit]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        // ---------------------------------------------------------------- census
        static void GrCensus(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> buildings, StringBuilder log)
        {
            int stride = int.TryParse(Environment.GetEnvironmentVariable("PSX_GROUND_STRIDE"), out int st) ? Mathf.Max(1, st) : 4;
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var n in map.nodes) { x0 = Mathf.Min(x0, n.x); z0 = Mathf.Min(z0, n.y); x1 = Mathf.Max(x1, n.x); z1 = Mathf.Max(z1, n.y); }
            int tx0 = Mathf.FloorToInt(x0 / CityMeshes.TileSize), tx1 = Mathf.FloorToInt(x1 / CityMeshes.TileSize);
            int tz0 = Mathf.FloorToInt(z0 / CityMeshes.TileSize), tz1 = Mathf.FloorToInt(z1 / CityMeshes.TileSize);
            const int R = CityMeshes.GroundRes; float cell = CityMeshes.TileSize / R;
            long tiles = 0, cells = 0, oldPaved = 0, byDisc = 0, byHalo = 0, byFront = 0, medChanged = 0;
            double newPavedPts = 0, newPts = 0, stairOld = 0, stairOldVis = 0, stairNew = 0, stairNewVis = 0, outlineNew = 0;
            double oldPavedVisM2 = 0, newPavedVisM2 = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var oldC = new bool[R * R]; var medC = new int[R * R];
            for (int tx = tx0; tx <= tx1; tx += stride)
                for (int tz = tz0; tz <= tz1; tz += stride)
                {
                    tiles++;
                    CityMeshes.G2PrepareForTools(map, trims, buildings, tx, tz);
                    int ix0 = tx * R, iz0 = tz * R;
                    for (int j = 0; j < R; j++)
                        for (int i = 0; i < R; i++)
                        {
                            var c = new Vector2((ix0 + i + 0.5f) * cell, (iz0 + j + 0.5f) * cell);
                            int causes = CityMeshes.OldCausesForTools(map, c);
                            bool p = CityMeshes.PavedRule(map, c);
                            oldC[j * R + i] = p; cells++;
                            if (p) { oldPaved++; if ((causes & 1) != 0) byDisc++; else if ((causes & 2) != 0) byHalo++; else if ((causes & 4) != 0) byFront++; else medChanged++; }
                            medC[j * R + i] = CityMeshes.G2MedForTools(map, ix0 + i, iz0 + j);
                            // the new ground: 4x4 points a cell
                            int np = 0;
                            for (int b = 0; b < 4; b++)
                                for (int a = 0; a < 4; a++)
                                    if (CityMeshes.G2PavedForTools(map, (ix0 + i + (a + 0.5f) / 4f) * cell, (iz0 + j + (b + 0.5f) / 4f) * cell)) np++;
                            newPavedPts += np; newPts += 16;
                            bool vis = GrVisible(map, c);
                            if (vis) { if (p) oldPavedVisM2 += cell * cell; newPavedVisM2 += np / 16.0 * cell * cell; }
                        }
                    // the lattice edges: old classes differing across one; the new ground's step at one
                    for (int j = 0; j < R; j++)
                        for (int i = 0; i < R; i++)
                            for (int dir = 0; dir < 2; dir++)
                            {
                                int i2 = i + (dir == 0 ? 1 : 0), j2 = j + (dir == 1 ? 1 : 0);
                                if (i2 >= R || j2 >= R) continue;
                                // the shared edge's middle, and points 0.5 m either side of it
                                var mid = dir == 0 ? new Vector2((ix0 + i + 1) * cell, (iz0 + j + 0.5f) * cell) : new Vector2((ix0 + i + 0.5f) * cell, (iz0 + j + 1) * cell);
                                var off = dir == 0 ? new Vector2(0.5f, 0f) : new Vector2(0f, 0.5f);
                                if (oldC[j * R + i] != oldC[j2 * R + i2])
                                {
                                    stairOld += cell;
                                    if (GrVisible(map, mid)) stairOldVis += cell;
                                }
                                bool na = CityMeshes.G2PavedForTools(map, mid.x - off.x, mid.y - off.y), nb = CityMeshes.G2PavedForTools(map, mid.x + off.x, mid.y + off.y);
                                if (na != nb && (medC[j * R + i] >= 0 || medC[j2 * R + i2] >= 0))
                                {
                                    stairNew += cell;
                                    if (GrVisible(map, mid)) stairNewVis += cell;
                                }
                            }
                    // the new outline's length (crossings on a 2 m grid, x pi/4)
                    for (int j = 0; j < R * 4; j++)
                    {
                        bool prev = false;
                        for (int i = 0; i < R * 4; i++)
                        {
                            bool v = CityMeshes.G2PavedForTools(map, ix0 * cell + (i + 0.5f) * 2f, iz0 * cell + (j + 0.5f) * 2f);
                            if (i > 0 && v != prev) outlineNew += 2.0 * Math.PI / 4.0 * 2.0;   // each crossing ~ one 2 m step across; both axes
                            prev = v;
                        }
                    }
                }
            double k = stride * stride;
            log.AppendLine($"CENSUS: every {stride}th tile each way ({tiles} of the city's tiles, {cells} cells, {clock.Elapsed.TotalSeconds:0} s); city-wide figures = sample x {k}");
            log.AppendLine($"  OLD concrete cells {oldPaved} ({100.0 * oldPaved / Math.Max(1, cells):0.0}% of the ground) = {oldPaved * 64.0 * k / 1e6:0.0} km2 city-wide: the Uptown disc {byDisc} ({byDisc * 64.0 * k / 1e6:0.00} km2), the 20 m halo {byHalo} ({byHalo * 64.0 * k / 1e6:0.0} km2), walk frontage {byFront} ({byFront * 64.0 * k / 1e6:0.0} km2), concrete medians {medChanged}");
            log.AppendLine($"  NEW paved share {100.0 * newPavedPts / Math.Max(1, newPts):0.0}% of the ground = {newPavedPts / 16.0 * 64.0 * k / 1e6:0.0} km2 city-wide");
            log.AppendLine($"  visible ground (not under a road, lot or building): OLD concrete {oldPavedVisM2 * k / 1e6:0.0} km2, NEW {newPavedVisM2 * k / 1e6:0.0} km2");
            log.AppendLine($"  STAIRCASE (grass/concrete boundary along the 8 m lattice): OLD {stairOld * k / 1000:0} km ({stairOldVis * k / 1000:0} km where it can be seen); NEW {stairNew * k / 1000:0} km ({stairNewVis * k / 1000:0} km seen: median cells only)");
            log.AppendLine($"  NEW outline boundary (along real outlines, estimate) {outlineNew * k / 1000:0} km");
        }

        static readonly HashSet<int> grSegs = new HashSet<int>();
        /// <summary>Is a plan point's ground seen: not on a road or its walk, not in a lot, not in a building?</summary>
        static bool GrVisible(CityMap map, Vector2 p)
        {
            if (map.NearestRoadPoint(p, 30f, false, out int ei, out _, out float d) && ei >= 0)
            {
                var e = map.edges[ei];
                if (d < e.width * 0.5f + 0.5f + (CityMeshes.WalkEdge(map, e) ? CityMeshes.WalkW : 0f)) return false;
            }
            if (CityMeshes.LotPavedForTools(map, p) >= 0 || CityMeshes.LotIslandForTools(map, p)) return false;
            if (!map.FootprintClear(p, 0.01f)) return false;
            return true;
        }

        // ---------------------------------------------------------------- places
        static uint GrHash(uint h) { h ^= h >> 16; h *= 0x7feb352d; h ^= h >> 15; h *= 0x846ca68b; h ^= h >> 16; return h; }

        static void GrPlaces(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> buildings, string dir, StringBuilder log)
        {
            var cand = new List<(string kind, Vector2 c, uint h)>();
            for (int fi = 0; fi < map.footprints.Length; fi++)
            {
                var f = map.footprints[fi];
                if (f.part || f.replaced || f.pts == null || f.pts.Length < 3) continue;
                float du = Vector2.Distance(f.centre, map.uptown);
                float area = 4f * f.hu * f.hv;
                bool house = f.style == 3 || f.gable;
                byte kind = CityMeshes.LowRiseKindOf(fi);
                string k = null;
                if (house) { if (du > 3000f && (GrHash((uint)fi) & 15) == 0) k = "house_street"; }
                else if (du < 900f) k = "uptown_block";
                else if (du > 2500f)
                {
                    if (kind == 2) k = area > 8000f ? "big_box" : area > 800f ? "strip_mall" : null;
                    else if (kind == 1) k = area > 1500f ? "industrial" : null;
                    else if (kind == 4) k = "school";
                    else if (kind == 3) k = "church";
                    else if (kind == 5) k = "apartments";
                    else if (kind == 0 && f.use == 1 && area > 1500f) k = "office_park";
                }
                if (k != null) cand.Add((k, f.centre, GrHash((uint)fi * 2654435761u)));
            }
            for (int ei = 0; ei < map.edges.Length; ei++)
            {
                var e = map.edges[ei];
                if (e.tunnel || e.bridge || e.length < 200f || Vector2.Distance(e.PointAt(0f), map.uptown) < 2500f && e.cls == 5 && !e.link) continue;
                if (e.cls == 5 && !e.link)
                {
                    var p = e.PointAt(e.length * 0.5f); var t = e.TangentAt(e.length * 0.5f);
                    cand.Add(("highway_verge", p + new Vector2(-t.y, t.x) * (e.width * 0.5f + 25f), GrHash((uint)ei * 977u + 1u)));
                }
                if (e.link && e.cls >= 4) cand.Add(("interchange", e.PointAt(e.length * 0.5f), GrHash((uint)ei * 31u + 7u)));
            }
            cand.Sort((a, b) => a.h.CompareTo(b.h));
            var sb = new StringBuilder("id\tkind\tcx\tcz\tx0\tz0\tsize\n");
            var pdir = Path.Combine(dir, "places"); Directory.CreateDirectory(pdir);
            foreach (var kind in GrKinds)
            {
                var got = new List<Vector2>();
                float spread = kind == "uptown_block" ? 220f : 1500f;
                foreach (var c in cand)
                {
                    if (c.kind != kind || got.Count >= 12) continue;
                    bool ok = true;
                    foreach (var g in got) if (Vector2.Distance(g, c.c) < spread) { ok = false; break; }
                    if (!ok) continue;
                    got.Add(c.c);
                    string id = $"{kind}_{got.Count:00}";
                    var x0 = c.c - Vector2.one * (GrBox * 0.5f);
                    sb.AppendLine($"{id}\t{kind}\t{c.c.x:0.0}\t{c.c.y:0.0}\t{x0.x:0.0}\t{x0.y:0.0}\t{GrBox:0}");
                    GrRaster(map, trims, buildings, Path.Combine(pdir, id + ".bin"), x0, (int)GrBox, (int)GrBox);
                }
                log.AppendLine($"PLACES {kind}: {got.Count}");
            }
            File.WriteAllText(Path.Combine(dir, "places.tsv"), sb.ToString());
        }

        /// <summary>One place at 1 m: layers old class, new class (0 grass, 1 concrete, 2 lot,
        /// 3 building, 4 road), building kind (0 none, 1 shop, 2 works, 3 school, 4 worship,
        /// 5 apartments, 6 other, 7 Uptown, 8 house), frontage distance (m past the walk, 255 none).</summary>
        static void GrRaster(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> buildings, string path, Vector2 x0, int W, int H)
        {
            var oldL = new byte[W * H]; var newL = new byte[W * H]; var bk = new byte[W * H]; var fr = new byte[W * H]; var pk = new byte[W * H]; var cn = new byte[W * H];
            for (int i = 0; i < fr.Length; i++) fr[i] = 255;
            var road = new bool[W * H]; var lot = new bool[W * H];
            var x1 = x0 + new Vector2(W, H);
            // roads (+ the walk on a walk street) as capsules; the frontage distance
            grSegs.Clear();
            map.EdgeSegsInRect(x0 - Vector2.one * 80f, x1 + Vector2.one * 80f, grSegs);
            foreach (int packed in grSegs)
            {
                var e = map.edges[packed >> 12]; int si = packed & 0xFFF;
                if (si + 1 >= e.pts.Length || e.tunnel) continue;
                Vector2 a = e.pts[si], b = e.pts[si + 1];
                bool walk = CityMeshes.WalkEdge(map, e), front = CityMeshes.FrontageEdgeForTools(map, e);
                float hw = e.width * 0.5f + (walk ? CityMeshes.WalkW : 0f);
                float reach = hw + (front ? 60f : 0.5f);
                int px0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - reach - x0.x)), px1 = Mathf.Min(W - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + reach - x0.x));
                int pz0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - reach - x0.y)), pz1 = Mathf.Min(H - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + reach - x0.y));
                var d = b - a; float L2 = Mathf.Max(1e-6f, d.sqrMagnitude);
                for (int z = pz0; z <= pz1; z++)
                    for (int x = px0; x <= px1; x++)
                    {
                        var p = x0 + new Vector2(x + 0.5f, z + 0.5f);
                        float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / L2);
                        float dd = Vector2.Distance(p, a + d * t);
                        int i = z * W + x;
                        if (dd < hw) road[i] = true;
                        if (front) { float f = dd - (e.width * 0.5f + CityMeshes.WalkW); if (f < 254f) fr[i] = (byte)Mathf.Min(fr[i], Mathf.Max(0f, f)); }
                    }
            }
            // buildings by kind
            int ftx0 = Mathf.FloorToInt(x0.x / CityMeshes.TileSize) - 1, ftx1 = Mathf.FloorToInt(x1.x / CityMeshes.TileSize) + 1;
            int ftz0 = Mathf.FloorToInt(x0.y / CityMeshes.TileSize) - 1, ftz1 = Mathf.FloorToInt(x1.y / CityMeshes.TileSize) + 1;
            for (int tx = ftx0; tx <= ftx1; tx++)
                for (int tz = ftz0; tz <= ftz1; tz++)
                {
                    var list = map.FootprintsInTile(tx, tz);
                    if (list == null) continue;
                    foreach (int fi in list)
                    {
                        var f = map.footprints[fi];
                        if (f.part || f.replaced || f.pts == null || f.pts.Length < 3) continue;
                        float r = Mathf.Max(f.hu, f.hv) + 1f;
                        if (f.centre.x + r < x0.x || f.centre.x - r > x1.x || f.centre.y + r < x0.y || f.centre.y - r > x1.y) continue;
                        byte code;
                        if (f.style == 3 || f.gable) code = 8;
                        else if (Vector2.Distance(f.centre, map.uptown) < CityMeshes.G2UptownM) code = 7;
                        else
                        {
                            byte kd = CityMeshes.LowRiseKindOf(fi);
                            code = kd == 2 ? (byte)1 : kd == 1 ? (byte)2 : kd == 4 ? (byte)3 : kd == 3 ? (byte)4 : kd == 5 ? (byte)5 : (byte)6;
                        }
                        int px0 = Mathf.Max(0, Mathf.FloorToInt(f.centre.x - r - x0.x)), px1 = Mathf.Min(W - 1, Mathf.CeilToInt(f.centre.x + r - x0.x));
                        int pz0 = Mathf.Max(0, Mathf.FloorToInt(f.centre.y - r - x0.y)), pz1 = Mathf.Min(H - 1, Mathf.CeilToInt(f.centre.y + r - x0.y));
                        for (int z = pz0; z <= pz1; z++)
                            for (int x = px0; x <= px1; x++)
                                if (GrInPoly(f.pts, x0 + new Vector2(x + 0.5f, z + 0.5f))) bk[z * W + x] = code;
                    }
                }
            // lots
            if (map.lots != null)
                foreach (var L in map.lots)
                {
                    var b = L.box;
                    if (b.z < x0.x || b.x > x1.x || b.w < x0.y || b.y > x1.y) continue;
                    int px0 = Mathf.Max(0, Mathf.FloorToInt(b.x - x0.x)), px1 = Mathf.Min(W - 1, Mathf.CeilToInt(b.z - x0.x));
                    int pz0 = Mathf.Max(0, Mathf.FloorToInt(b.y - x0.y)), pz1 = Mathf.Min(H - 1, Mathf.CeilToInt(b.w - x0.y));
                    for (int z = pz0; z <= pz1; z++)
                        for (int x = px0; x <= px1; x++)
                        {
                            var p = x0 + new Vector2(x + 0.5f, z + 0.5f);
                            if (!GrInPoly(L.ring, p)) continue;
                            bool hole = false;
                            for (int h = 0; h < L.holes.Length && !hole; h++) if (L.holeKind[h] == 0 && GrInPoly(L.holes[h], p)) hole = true;
                            if (!hole) lot[z * W + x] = true;
                        }
                }
            // the classes: old by its cell (cached), new by its point (the tile's outline rects)
            var oldCell = new Dictionary<long, bool>();
            const float cell = CityMeshes.TileSize / CityMeshes.GroundRes;
            int ttx0 = Mathf.FloorToInt(x0.x / CityMeshes.TileSize), ttx1 = Mathf.FloorToInt((x1.x - 0.01f) / CityMeshes.TileSize);
            int ttz0 = Mathf.FloorToInt(x0.y / CityMeshes.TileSize), ttz1 = Mathf.FloorToInt((x1.y - 0.01f) / CityMeshes.TileSize);
            for (int tx = ttx0; tx <= ttx1; tx++)
                for (int tz = ttz0; tz <= ttz1; tz++)
                {
                    CityMeshes.G2PrepareForTools(map, trims, buildings, tx, tz);
                    int px0 = Mathf.Max(0, Mathf.FloorToInt(tx * CityMeshes.TileSize - x0.x)), px1 = Mathf.Min(W - 1, Mathf.CeilToInt((tx + 1) * CityMeshes.TileSize - x0.x) - 1);
                    int pz0 = Mathf.Max(0, Mathf.FloorToInt(tz * CityMeshes.TileSize - x0.y)), pz1 = Mathf.Min(H - 1, Mathf.CeilToInt((tz + 1) * CityMeshes.TileSize - x0.y) - 1);
                    for (int z = pz0; z <= pz1; z++)
                        for (int x = px0; x <= px1; x++)
                        {
                            var p = x0 + new Vector2(x + 0.5f, z + 0.5f);
                            if (p.x < tx * CityMeshes.TileSize || p.x >= (tx + 1) * CityMeshes.TileSize || p.y < tz * CityMeshes.TileSize || p.y >= (tz + 1) * CityMeshes.TileSize) continue;
                            int i = z * W + x;
                            int pkind = CityMeshes.ParcelKindForTools(map, p, out bool pb); pk[i] = (byte)(pkind | (pb ? 4 : 0));
                            cn[i] = (byte)Mathf.RoundToInt(100f * CityCanopy.Fraction(p.x, p.y));
                            byte top = road[i] ? (byte)4 : bk[i] != 0 ? (byte)3 : lot[i] ? (byte)2 : (byte)255;
                            // (round 3) in the NEW layer a lot's stall rows are 5 (paved; drawn lighter) and its islands 0
                            if (top == 2) { oldL[i] = 2; newL[i] = CityMeshes.LotStallBandForTools(map, p) ? (byte)5 : (byte)2; continue; }
                            if (top != 255) { oldL[i] = newL[i] = top; continue; }
                            if (CityMeshes.LotIslandForTools(map, p)) { long k0 = ((long)Mathf.FloorToInt(p.x / cell) << 32) ^ (uint)Mathf.FloorToInt(p.y / cell); if (!oldCell.TryGetValue(k0, out bool op0)) oldCell[k0] = op0 = CityMeshes.OldPavedForTools(map, p.x, p.y); oldL[i] = op0 ? (byte)1 : (byte)0; newL[i] = 0; continue; }
                            long key = ((long)Mathf.FloorToInt(p.x / cell) << 32) ^ (uint)Mathf.FloorToInt(p.y / cell);
                            if (!oldCell.TryGetValue(key, out bool op)) oldCell[key] = op = CityMeshes.OldPavedForTools(map, p.x, p.y);
                            oldL[i] = op ? (byte)1 : (byte)0;
                            newL[i] = (byte)CityMeshes.G2ClassForTools(map, p.x, p.y);
                        }
                }
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(0x31445247); w.Write(W); w.Write(H); w.Write(x0.x); w.Write(x0.y);
                w.Write(oldL); w.Write(newL); w.Write(bk); w.Write(fr); w.Write(pk); w.Write(cn);
            }
        }

        static bool GrInPoly(Vector2[] poly, Vector2 p)
        {
            bool c = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                var a = poly[i]; var b = poly[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) c = !c;
            }
            return c;
        }

        // ---------------------------------------------------------------- cost
        static void GrCost(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> buildings, string dir, StringBuilder log)
        {
            var tiles = new List<Vector2Int>();
            string spec = Environment.GetEnvironmentVariable("PSX_GROUND_COST");
            if (!string.IsNullOrEmpty(spec))
                foreach (var item in spec.Split(';')) { var v = item.Split(','); tiles.Add(new Vector2Int(int.Parse(v[0]), int.Parse(v[1]))); }
            else
            {
                // the Uptown tile and 23 spread tiles with buildings on them (a fixed hash)
                int utx = Mathf.FloorToInt(map.uptown.x / CityMeshes.TileSize), utz = Mathf.FloorToInt(map.uptown.y / CityMeshes.TileSize);
                tiles.Add(new Vector2Int(utx, utz));
                var seen = new HashSet<long>();
                var order = new List<(uint h, int fi)>();
                for (int fi = 0; fi < map.footprints.Length; fi++) if (!(map.footprints[fi].style == 3 || map.footprints[fi].gable)) order.Add((GrHash((uint)fi * 40503u + 3u), fi));
                order.Sort((a, b) => a.h.CompareTo(b.h));
                foreach (var o in order)
                {
                    if (tiles.Count >= 24) break;
                    var c = map.footprints[o.fi].centre;
                    int tx = Mathf.FloorToInt(c.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(c.y / CityMeshes.TileSize);
                    long k = ((long)tx << 32) ^ (uint)tz;
                    if (seen.Add(k)) tiles.Add(new Vector2Int(tx, tz));
                }
            }
            bool was = CityMeshes.Ground2On;
            var sb = new StringBuilder("tile\tground_v_old\tground_v_new\tground_t_old\tground_t_new\tbuild_ms_old\tbuild_ms_new\tground_ms_new\tmax_step_ms_old\tmax_step_ms_new\ttrees_old\ttrees_new\ton_paving_old\ton_paving_new\n");
            var treeAt = new StringBuilder(); var bigAt = new StringBuilder();
            double stepWorst0 = 0, stepWorst1 = 0; long tr0 = 0, tr1 = 0, op0 = 0, op1 = 0; int refused = 0;
            double sv0 = 0, sv1 = 0, st0 = 0, st1 = 0, sm0 = 0, sm1 = 0; int n = 0;
            int wv = 0, wt = 0; string worst = ""; double wm = 0;
            foreach (var t in tiles)
            {
                var ms = new[] { double.MaxValue, double.MaxValue }; var gv = new int[2]; var gt = new int[2]; double g2ms = 0;
                for (int rep = 0; rep < 3; rep++)
                    for (int on = 0; on < 2; on++)
                    {
                        CityMeshes.Ground2On = on == 1;
                        CityMeshes.G2Stats.Reset();
                        var c = System.Diagnostics.Stopwatch.StartNew();
                        var tm = CityMeshes.Build(map, trims, buildings, t.x, t.y);
                        double el = c.Elapsed.TotalMilliseconds;
                        if (rep > 0) ms[on] = Math.Min(ms[on], el);
                        if (tm == null) continue;
                        gv[on] = tm.ground != null ? tm.ground.vertexCount : 0;
                        gt[on] = tm.ground != null ? tm.ground.triangles.Length / 3 : 0;
                        if (on == 1) g2ms = CityMeshes.G2Stats.ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                        CnDestroy(tm);
                    }
                // the longest step of a stepped build (as the game runs it), and the trees on paving
                var mstep = new double[2]; var ntr = new int[2]; var npv = new int[2];
                for (int on = 0; on < 2; on++)
                {
                    CityMeshes.Ground2On = on == 1;
                    for (int rep = 0; rep < 2; rep++)
                    {
                        var job = CityMeshes.Begin(map, trims, buildings, t.x, t.y);
                        if (rep == 1) { job.BigSteps = new List<(int phase, int item, int part, float ms, float missMs)>(); job.BigStepMs = 15f; }
                        while (!job.Step(0.0)) { }
                        if (rep == 1) foreach (var bs in job.BigSteps) bigAt.Append($" tile {t.x},{t.y} ground2 {(on == 1 ? "on" : "off")}: phase {bs.phase} item {bs.item} part {bs.part} {bs.ms:0.0} ms;");
                        if (rep == 1) mstep[on] = job.MaxStepMs;
                        if (rep == 1 && job.Result != null)
                        {
                            int r0 = CityTrees.PavedRefusals;
                            var tt = CityTrees.Build(map, trims, buildings, job.Result, t.x, t.y);
                            if (on == 1) refused += CityTrees.PavedRefusals - r0;
                            CityMeshes.G2PrepareForTools(map, trims, buildings, t.x, t.y);
                            foreach (var tr in tt.trees)
                            {
                                var f = new Vector2(tr.foot.x, tr.foot.z);
                                if (!GrVisible(map, f)) continue;   // a street tree in its grate, a lot's island tree, in a building
                                ntr[on]++;
                                bool paved = on == 1 ? CityMeshes.G2ClassForTools(map, f.x, f.y) != 0 : CityMeshes.OldPavedForTools(map, f.x, f.y);
                                if (paved) { npv[on]++; if (on == 1 && treeAt.Length < 2000) treeAt.Append($" ({f.x:0.0},{f.y:0.0}) class {CityMeshes.G2ClassForTools(map, f.x, f.y)} median {CityMeshes.G2MedForTools(map, Mathf.FloorToInt(f.x / 8f), Mathf.FloorToInt(f.y / 8f))} trees-say {CityMeshes.G2PavedForTrees(map, f)};"); }
                            }
                            if (tt.mesh != null) UnityEngine.Object.DestroyImmediate(tt.mesh);
                        }
                        if (job.Result != null) CnDestroy(job.Result);
                    }
                }
                stepWorst0 = Math.Max(stepWorst0, mstep[0]); stepWorst1 = Math.Max(stepWorst1, mstep[1]);
                tr0 += ntr[0]; tr1 += ntr[1]; op0 += npv[0]; op1 += npv[1];
                sb.AppendLine($"{t.x},{t.y}\t{gv[0]}\t{gv[1]}\t{gt[0]}\t{gt[1]}\t{ms[0]:0}\t{ms[1]:0}\t{g2ms:0.0}\t{mstep[0]:0.0}\t{mstep[1]:0.0}\t{ntr[0]}\t{ntr[1]}\t{npv[0]}\t{npv[1]}");
                sv0 += gv[0]; sv1 += gv[1]; st0 += gt[0]; st1 += gt[1]; sm0 += ms[0]; sm1 += ms[1]; n++;
                if (gt[1] - gt[0] > wt) { wt = gt[1] - gt[0]; wv = gv[1] - gv[0]; worst = $"{t.x},{t.y}"; }
                wm = Math.Max(wm, ms[1] - ms[0]);
            }
            CityMeshes.Ground2On = was;
            File.WriteAllText(Path.Combine(dir, "cost.tsv"), sb.ToString());
            log.AppendLine($"COST over {n} tiles: ground vertices mean {sv0 / n:0} -> {sv1 / n:0}, triangles {st0 / n:0} -> {st1 / n:0}; worst tile {worst} +{wv} v +{wt} tris; build ms mean {sm0 / n:0} -> {sm1 / n:0}, worst +{wm:0} ms; longest single step (stepped, as the game) old {stepWorst0:0.0} ms new {stepWorst1:0.0} ms");
            log.AppendLine($"TREES on the cost tiles (not street / lot / in-building trees): old {tr0}, {op0} on concrete; new {tr1}, {op1} on concrete or asphalt; {refused} planting points refused for paving (moved on); yard island trees planted over all these builds {CityTrees.IslandPlantedTotal}");
            log.AppendLine("  new trees on paving at:" + treeAt);
            log.AppendLine("STEPS over 15 ms:" + bigAt);
        }
    }
}
