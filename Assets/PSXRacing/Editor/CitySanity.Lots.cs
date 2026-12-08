using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CITY SANITY, LOTS AND GROUND (round L, city faults 12-07; the owner:
    /// "Parking lots with curbs that block the exit. And you can see through the
    /// ground to drawn layers underneath...that's wasted resources and faulting
    /// map-making"). As built:
    ///   L1 - lots with no drivable way in from a street: every drawn lot (OSM's
    ///        own, not an aisle alone, and each filling station's forecourt) run
    ///        through the tile builder's own rules (CityMeshes.LotEntranceAudit:
    ///        a 3 m path off the lane through the street's curb cut, paved all
    ///        the way, no lot kerb, island, building or stall row across it, no
    ///        metre over 20%), or reached through a lot that has one; with how
    ///        many of them are sealed by curb all round and how many MEET a
    ///        street (their ring within 15 m of its drawn edge).
    ///   G1 - stacked ground: m2 of the lattice (the ground mesh's grass and
    ///        concrete) drawn under another surface - a road, fan, lot, walk
    ///        (within 5 cm under to 4 m over it), a building, or the lattice
    ///        itself twice.
    ///   G2 - holes: m2 where nothing is drawn at all, and m2 where the lattice
    ///        shows in a gap under 1 m wide between paved surfaces standing over
    ///        it (a lower layer seen through).
    /// G1 and G2 from the tiles BUILT (CityMeshes.Build: the game's meshes),
    /// rasterised at 0.5 m: every PSX_SANITY_STRIDE-th tile each way (default 4,
    /// a sixteenth of the city; the city figure = sample x stride^2) plus the
    /// Uptown 5 x 5 ring and the Plaza Midwood block (counted apart), each built
    /// with the ground fix off and on (CityMeshes.GroundFixOn) - the cost too:
    /// triangles, submeshes (draw calls) and build ms, OLD | NEW.
    ///   -executeMethod PSXRacing.EditorTools.CitySanity.RunLots
    /// PSX_SANITY_OUT: the folder (default city_sanity beside Assets);
    /// PSX_SANITY_TAG: the files' suffix; PSX_SANITY_LOTPARTS: "L1,G" (default both);
    /// PSX_SANITY_GMODES: "old,new" (default both).
    /// </summary>
    public static partial class CitySanity
    {
        static readonly CultureInfo LtI = CultureInfo.InvariantCulture;

        public static void RunLots()
        {
            int code = 0;
            try { PartLots(); }
            catch (System.Exception ex) { Debug.LogError("[CitySanity] lots FAILED: " + ex); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static string LtDir()
        {
            string dir = System.Environment.GetEnvironmentVariable("PSX_SANITY_OUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "city_sanity");
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static void PartLots()
        {
            var log = new StringBuilder();
            string dir = LtDir();
            string tag = System.Environment.GetEnvironmentVariable("PSX_SANITY_TAG");
            if (string.IsNullOrEmpty(tag)) tag = "run";
            string parts = System.Environment.GetEnvironmentVariable("PSX_SANITY_LOTPARTS");
            if (string.IsNullOrEmpty(parts)) parts = "L1,G";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var map = CityMap.Get();
            if (map == null) throw new System.Exception("charlotte_city.bytes missing");
            var trims = CityMeshes.NodeTrims(map);
            var proc = CityBuildings.Precompute(map);
            log.AppendLine($"CITY SANITY - LOTS AND GROUND ({System.DateTime.Now:yyyy-MM-dd HH:mm}, tag {tag}): PSX_CITY_LOTFIX={System.Environment.GetEnvironmentVariable("PSX_CITY_LOTFIX") ?? "(unset)"} (LotFixOn {CityMeshes.LotFixOn}), " +
                           $"PSX_CITY_GROUNDFIX={System.Environment.GetEnvironmentVariable("PSX_CITY_GROUNDFIX") ?? "(unset)"} (GroundFixOn {CityMeshes.GroundFixOn}, buildings {CityMeshes.GroundFixBuildings}); graph hash {map.graphHash:x8}; " +
                           $"lot entrances {CityMeshes.LotEntSource}; map + trims + buildings {clock.ElapsedMilliseconds} ms");
            log.AppendLine(CityMeshes.LotEntStats.Line());
            if (parts.Contains("L1")) LtL1(map, trims, proc, dir, tag, log);
            if (parts.Contains("G")) LtGround(map, trims, proc, dir, tag, log);
            File.WriteAllText(Path.Combine(dir, "sanity_lots_" + tag + ".txt"), log.ToString());
            // the SANITY lines into city_sanity.txt too (CitySanity.Run's report)
            foreach (var ln in log.ToString().Split('\n'))
                if (ln.StartsWith("SANITY ")) Line(ln.TrimEnd('\r'));
            Line($"  (lots: the cases in {Path.Combine(dir, "sanity_L1_" + tag + ".csv")} and sanity_G_{tag}.csv; the full report sanity_lots_{tag}.txt)");
        }

        // ------------------------------------------------------------------ L1
        static readonly HashSet<int> ltSegs = new HashSet<int>();

        /// <summary>The ring's distance from the nearest street a driveway may leave (not a freeway,
        /// ramp, bridge or tunnel), from its drawn half width; float.MaxValue: none within r.</summary>
        static float LtStreetDist(CityMap map, CityMap.Lot L, float r, out string street)
        {
            float best = float.MaxValue; street = "";
            var b = L.box;
            ltSegs.Clear();
            map.EdgeSegsInRect(new Vector2(b.x - r, b.y - r), new Vector2(b.z + r, b.w + r), ltSegs);
            foreach (int packed in ltSegs)
            {
                var e = map.edges[packed >> 12]; int si = packed & 0xFFF;
                if (si + 1 >= e.pts.Length || e.link || e.tunnel || e.bridge || e.cls >= 5) continue;
                foreach (var p in L.ring)
                {
                    float d = RoadsideOccupancy.DistToSeg(p, e.pts[si], e.pts[si + 1]) - e.HalfMax;
                    if (d < best) { best = d; street = (string.IsNullOrEmpty(e.name) ? "(unnamed)" : e.name.Replace(',', ' ')) + " cls " + e.cls; }
                }
            }
            return best;
        }

        static void LtL1(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> proc, string dir, string tag, StringBuilder log)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var A = CityMeshes.LotEntranceAudit(map, trims, proc);
            var csv = new StringBuilder("lot,x,z,area_m2,state,why,sealed_all_round,street_m,street\n");
            int none = 0, sealedN = 0, meets = 0, meetsSealed = 0, w60 = 0, w150 = 0, blockedOwn = 0, blockedThrough = 0;
            double noneM2 = 0;
            var why = new SortedDictionary<string, int>();
            for (int li = 0; li < A.state.Length; li++)
            {
                if (A.state[li] == 0) continue;
                var L = map.lots[li]; var b = L.box;
                float cx = 0.5f * (b.x + b.z), cz = 0.5f * (b.y + b.w);
                bool shut = A.shut != null && A.shut[li];
                if (A.state[li] != 3)
                {
                    // SERVED BUT BLOCKED (fix round, the review's L-3): its own way in or a lot it joins, yet shut all round as drawn
                    if (shut)
                    {
                        if (A.state[li] == 1) blockedOwn++; else blockedThrough++;
                        csv.AppendLine(string.Format(LtI, "{0},{1:0.0},{2:0.0},{3:0},{4},{5},{6},,", li, cx, cz, A.areaM2[li], A.state[li] == 1 ? "own" : "through", "served but shut all round", 1));
                    }
                    continue;
                }
                none++; noneM2 += A.areaM2[li];
                float d = LtStreetDist(map, L, 160f, out string st);
                if (shut) sealedN++;
                if (d <= 15f) { meets++; if (shut) meetsSealed++; }
                if (d <= 60f) w60++;
                if (d <= 150f) w150++;
                string w = A.why[li] ?? "?";
                why[w] = (why.TryGetValue(w, out int c) ? c : 0) + 1;
                csv.AppendLine(string.Format(LtI, "{0},{1:0.0},{2:0.0},{3:0},none,{4},{5},{6},{7}", li, cx, cz, A.areaM2[li], w.Replace(',', ';'), shut ? 1 : 0, d == float.MaxValue ? "" : d.ToString("0.0", LtI), st));
            }
            // (fix round, the review's L-1) THE HEADLINE IS THE BASELINE'S: lots with no drivable way in from a street - no
            // usable entrance as built (a 3 m path off the lane through the street's CUT curb, paved all the way, no lot kerb,
            // island, building or stall row across it, no metre over 20%) and not reached through a lot that has one. A
            // kerb gap facing a street with no curb cut there (the lot fix's gate) is NOT a way in; "sealed" is a sub-line.
            log.AppendLine(string.Format(LtI, "SANITY L1 {0} (lots with no drivable way in from a street, as built, of {1} drawn lots: {2:0.0} ha; " +
                "{3} of them SEALED (curb, wall or uncut street curb all round); {4} of them MEET a street (ring within 15 m of its drawn edge), {5} of those sealed; {6} within 60 m of a street, {7} within 150 m, the rest further (their service roads are not in the map's road graph); " +
                "SERVED BUT BLOCKED {8} (own way in {9}, through a lot {10}: counted reached yet shut all round as drawn; target 0); " +
                "{11} lots have their own way in, {12} are reached through a lot that has one; lots sealed all round in all {13}; {14} ms)",
                none, A.lots, noneM2 / 1e4, sealedN, meets, meetsSealed, w60, w150, blockedOwn + blockedThrough, blockedOwn, blockedThrough, A.usable, A.served, A.curbedAllRound, clock.ElapsedMilliseconds));
            log.AppendLine(string.Format(LtI, "  L1 sealed (sub-line): {0} of the {1} with no way in are shut all round; served but blocked {2}", sealedN, none, blockedOwn + blockedThrough));
            foreach (var kv in why) log.AppendLine($"  L1 why: {kv.Value,5}  {kv.Key}");
            File.WriteAllText(Path.Combine(dir, "sanity_L1_" + tag + ".csv"), csv.ToString());
        }

        // ------------------------------------------------------------------ G1 / G2
        const int LtN = 512;
        const float LtStep = CityMeshes.TileSize / LtN;
        static float[] ltLat, ltPav;
        static byte[] ltLatIn, ltFlag;
        /// <summary>ltFlag bits: 1 anything drawn, 2 under a road / lot / walk, 4 under a building, 8 lattice twice.</summary>
        sealed class LtAcc
        {
            public double latM2, g1RoadM2, g1BldM2, g1TwiceM2, g1M2, holeM2, sliverM2, ms, fixMs;
            public long latTris, groundTris, allTris, subMeshes, tiles;
        }

        static void LtGround(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> proc, string dir, string tag, StringBuilder log)
        {
            int stride = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_SANITY_STRIDE"), out int st) ? Mathf.Max(1, st) : 4;
            string gm = System.Environment.GetEnvironmentVariable("PSX_SANITY_GMODES");
            if (string.IsNullOrEmpty(gm)) gm = "old,new";
            var modes = new List<bool>();
            if (gm.Contains("old")) modes.Add(false);
            if (gm.Contains("new")) modes.Add(true);
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var n in map.nodes) { x0 = Mathf.Min(x0, n.x); z0 = Mathf.Min(z0, n.y); x1 = Mathf.Max(x1, n.x); z1 = Mathf.Max(z1, n.y); }
            int tx0 = Mathf.FloorToInt(x0 / CityMeshes.TileSize), tx1 = Mathf.FloorToInt(x1 / CityMeshes.TileSize);
            int tz0 = Mathf.FloorToInt(z0 / CityMeshes.TileSize), tz1 = Mathf.FloorToInt(z1 / CityMeshes.TileSize);
            int utx = Mathf.FloorToInt(map.uptown.x / CityMeshes.TileSize), utz = Mathf.FloorToInt(map.uptown.y / CityMeshes.TileSize);
            // the places counted apart: the Uptown ring and the Plaza Midwood block (lots 2187 ... 1873, x 256-640, z 3584-3840)
            var spot = new List<(int tx, int tz, string label)>();
            for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++) spot.Add((utx + dx, utz + dz, "uptown"));
            spot.Add((1, 14, "plaza_midwood")); spot.Add((2, 14, "plaza_midwood")); spot.Add((1, 15, "plaza_midwood")); spot.Add((2, 15, "plaza_midwood"));
            // the sample: every tile of the city's box in a fixed shuffled order (a hash), measured until the time
            // budget is spent (PSX_SANITY_GSECONDS, default 840 s) or every stride-th one has been: an even sample of
            // the whole city however far it gets; the city figure = sample x (tiles in the box / tiles measured)
            int budgetS = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_SANITY_GSECONDS"), out int bs) ? bs : 840;
            var all = new List<(uint h, int tx, int tz)>();
            for (int tx = tx0; tx <= tx1; tx++) for (int tz = tz0; tz <= tz1; tz++)
            {
                uint h = (uint)(tx * 73856093) ^ (uint)(tz * 19349663); h ^= h >> 16; h *= 0x7feb352d; h ^= h >> 15; h *= 0x846ca68b; h ^= h >> 16;
                all.Add((h, tx, tz));
            }
            all.Sort((p, q) => p.h.CompareTo(q.h));
            int cityTiles = all.Count, sampleMax = Mathf.Max(1, cityTiles / (stride * stride));
            // PSX_SANITY_GTILES: exactly this many of the sample (another run's count: the same tiles, no time budget)
            if (int.TryParse(System.Environment.GetEnvironmentVariable("PSX_SANITY_GTILES"), out int gt) && gt > 0) { sampleMax = Mathf.Min(gt, cityTiles); budgetS = int.MaxValue; }
            var tiles = new List<(int tx, int tz, string label)>(spot);
            for (int i = 0; i < sampleMax; i++) tiles.Add((all[i].tx, all[i].tz, "sample"));
            int sampled = 0;
            var acc = new Dictionary<string, LtAcc>();
            LtAcc Acc(string accKey) { if (!acc.TryGetValue(accKey, out var got)) acc[accKey] = got = new LtAcc(); return got; }
            var csv = new StringBuilder("tx,tz,x,z,set,mode,lattice_m2,g1_m2,g1_road_m2,g1_bld_m2,g1_twice_m2,g2_hole_m2,g2_sliver_m2,hole_x,hole_z,sliver_x,sliver_z,lattice_tris,ground_tris,all_tris,submeshes,build_ms\n");
            var worst = new List<(double g1, double g2, int tx, int tz, string set, float hx, float hz, float sx, float sz)>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool was = CityMeshes.GroundFixOn;
            // warm every table a build fills on the Uptown tile
            { var w = CityMeshes.Build(map, trims, proc, utx, utz); LtDestroy(w); }
            // (fix round, the review's L-6) the build order alternates tile by tile - OLD first on even tiles, NEW first
            // on odd ones - so neither side is timed warm after the other; and the drop's longest single step (the
            // sliced build's spike on a phone, which builds its tiles live) is kept per side
            var maxStep = new Dictionary<string, double>();
            int tileNo = 0;
            foreach (var t in tiles)
            {
                if (t.label == "sample") { if (clock.Elapsed.TotalSeconds > budgetS) break; sampled++; }
                var order = new List<bool>(modes);
                if ((tileNo++ & 1) == 1) order.Reverse();
                foreach (bool on in order)
                {
                    CityMeshes.GroundFixOn = on;
                    long fix0 = CityMeshes.GroundFixStats.ticks;
                    CityMeshes.GroundFixStats.maxStepTicks = 0;
                    var c = System.Diagnostics.Stopwatch.StartNew();
                    var tm = CityMeshes.Build(map, trims, proc, t.tx, t.tz);
                    double ms = c.Elapsed.TotalMilliseconds;
                    double fixMs = (CityMeshes.GroundFixStats.ticks - fix0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    if (tm == null) continue;
                    var r = LtMeasure(tm);
                    LtDestroy(tm);
                    string key = (t.label == "sample" ? "sample" : t.label) + (on ? "|new" : "|old");
                    maxStep[key] = System.Math.Max(maxStep.TryGetValue(key, out double ms0) ? ms0 : 0.0, CityMeshes.GroundFixStats.MaxStepMs);
                    var ac = Acc(key);
                    ac.tiles++; ac.latM2 += r.latM2; ac.g1RoadM2 += r.g1RoadM2; ac.g1BldM2 += r.g1BldM2; ac.g1TwiceM2 += r.g1TwiceM2; ac.g1M2 += r.g1M2;
                    ac.holeM2 += r.holeM2; ac.sliverM2 += r.sliverM2; ac.ms += ms; ac.fixMs += fixMs;
                    ac.latTris += r.latTris; ac.groundTris += r.groundTris; ac.allTris += r.allTris; ac.subMeshes += r.subMeshes;
                    var o = tm.origin;
                    csv.AppendLine(string.Format(LtI, "{0},{1},{2:0},{3:0},{4},{5},{6:0},{7:0},{8:0},{9:0},{10:0},{11:0.00},{12:0.00},{13},{14},{15},{16},{17},{18},{19},{20},{21:0.0}",
                        t.tx, t.tz, o.x + 128f, o.z + 128f, t.label, on ? "new" : "old", r.latM2, r.g1M2, r.g1RoadM2, r.g1BldM2, r.g1TwiceM2, r.holeM2, r.sliverM2,
                        float.IsNaN(r.hx) ? "" : (o.x + r.hx).ToString("0.0", LtI), float.IsNaN(r.hx) ? "" : (o.z + r.hz).ToString("0.0", LtI),
                        float.IsNaN(r.sx) ? "" : (o.x + r.sx).ToString("0.0", LtI), float.IsNaN(r.sx) ? "" : (o.z + r.sz).ToString("0.0", LtI),
                        r.latTris, r.groundTris, r.allTris, r.subMeshes, ms));
                    if (on == modes[modes.Count - 1] || modes.Count == 1) worst.Add((r.g1M2, r.holeM2 + r.sliverM2, t.tx, t.tz, t.label, o.x + r.hx, o.z + r.hz, o.x + r.sx, o.z + r.sz));
                }
            }
            CityMeshes.GroundFixOn = was;
            double k = (double)cityTiles / Mathf.Max(1, sampled);
            log.AppendLine(string.Format(LtI, "GROUND (as built, 0.5 m raster): {0} sample tiles (of {1} planned: 1 in {2}) + {3} spot tiles, x {4} modes, in {5:0} s; the sample = a fixed hash order over the {6} tiles of the city's box (city figure = sample x {7:0.0})",
                sampled, sampleMax, stride * stride, spot.Count, modes.Count, clock.Elapsed.TotalSeconds, cityTiles, k));
            foreach (string set in new[] { "sample", "uptown", "plaza_midwood" })
            {
                acc.TryGetValue(set + "|old", out var A0); acc.TryGetValue(set + "|new", out var A1);
                double kk = set == "sample" ? k : 1.0;
                string unit = set == "sample" ? "city-wide est." : "exact";
                string F(LtAcc a, System.Func<LtAcc, double> f, double scale, string fmt) => a == null ? "-" : (f(a) * scale).ToString(fmt, LtI);
                log.AppendLine($"  [{set}, {unit}, {(A0 ?? A1)?.tiles ?? 0} tiles] OLD | NEW");
                log.AppendLine($"    G1 stacked ground m2: {F(A0, a => a.g1M2, kk, "0")} | {F(A1, a => a.g1M2, kk, "0")}   (under a road/lot/walk {F(A0, a => a.g1RoadM2, kk, "0")} | {F(A1, a => a.g1RoadM2, kk, "0")}; under a building {F(A0, a => a.g1BldM2, kk, "0")} | {F(A1, a => a.g1BldM2, kk, "0")}; lattice twice {F(A0, a => a.g1TwiceM2, kk, "0")} | {F(A1, a => a.g1TwiceM2, kk, "0")}); lattice drawn m2 {F(A0, a => a.latM2, kk, "0")} | {F(A1, a => a.latM2, kk, "0")}");
                log.AppendLine($"    G2 holes m2: nothing drawn {F(A0, a => a.holeM2, kk, "0.0")} | {F(A1, a => a.holeM2, kk, "0.0")}; lattice seen in a gap under 1 m {F(A0, a => a.sliverM2, kk, "0.0")} | {F(A1, a => a.sliverM2, kk, "0.0")}");
                log.AppendLine($"    COST: lattice triangles {F(A0, a => a.latTris, kk, "0")} | {F(A1, a => a.latTris, kk, "0")}; ground mesh triangles {F(A0, a => a.groundTris, kk, "0")} | {F(A1, a => a.groundTris, kk, "0")}; all meshes' triangles {F(A0, a => a.allTris, kk, "0")} | {F(A1, a => a.allTris, kk, "0")}; submeshes (draw calls) {F(A0, a => a.subMeshes, kk, "0")} | {F(A1, a => a.subMeshes, kk, "0")}; build ms per tile {F(A0, a => a.ms / Mathf.Max(1, a.tiles), 1, "0.0")} | {F(A1, a => a.ms / Mathf.Max(1, a.tiles), 1, "0.0")} (the order alternating tile by tile; the drop's own {F(A1, a => a.fixMs / Mathf.Max(1, a.tiles), 1, "0.0")}, its longest single step {(maxStep.TryGetValue(set + "|new", out double mx) ? mx.ToString("0.0", LtI) : "-")} ms)");
                if (set == "sample")
                {
                    log.AppendLine(string.Format(LtI, "SANITY G1 {0:0} (m2 of ground drawn under another surface, city-wide est., {1}; OLD {2:0})", A1 != null ? A1.g1M2 * kk : A0.g1M2 * kk, A1 != null ? "NEW (ground fix on)" : "OLD", A0 != null ? A0.g1M2 * kk : double.NaN));
                    log.AppendLine(string.Format(LtI, "SANITY G2 {0:0} (m2 of holes: nothing drawn {1:0} + lattice seen in a gap under 1 m {2:0}, city-wide est., {3}; OLD {4:0})",
                        A1 != null ? (A1.holeM2 + A1.sliverM2) * kk : (A0.holeM2 + A0.sliverM2) * kk, (A1 ?? A0).holeM2 * kk, (A1 ?? A0).sliverM2 * kk, A1 != null ? "NEW" : "OLD", A0 != null ? (A0.holeM2 + A0.sliverM2) * kk : double.NaN));
                }
            }
            worst.Sort((p, q) => q.g1.CompareTo(p.g1));
            for (int i = 0; i < Mathf.Min(8, worst.Count); i++)
                log.AppendLine(string.Format(LtI, "  most G1 #{0}: tile ({1}, {2}) {3}: {4:0} m2", i + 1, worst[i].tx, worst[i].tz, worst[i].set, worst[i].g1));
            worst.Sort((p, q) => q.g2.CompareTo(p.g2));
            for (int i = 0; i < Mathf.Min(8, worst.Count); i++)
                log.AppendLine(string.Format(LtI, "  most G2 #{0}: tile ({1}, {2}) {3}: {4:0.0} m2; a hole at ({5:0.0}, {6:0.0}), a gap at ({7:0.0}, {8:0.0})", i + 1, worst[i].tx, worst[i].tz, worst[i].set, worst[i].g2, worst[i].hx, worst[i].hz, worst[i].sx, worst[i].sz));
            File.WriteAllText(Path.Combine(dir, "sanity_G_" + tag + ".csv"), csv.ToString());
        }

        struct LtTile { public double latM2, g1RoadM2, g1BldM2, g1TwiceM2, g1M2, holeM2, sliverM2; public long latTris, groundTris, allTris, subMeshes; public float hx, hz, sx, sz; }

        static void LtDestroy(CityMeshes.TileMeshes tm)
        {
            if (tm == null) return;
            foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.guardrails, tm.kerbs, tm.lampPosts, tm.banks, tm.water, tm.buildings, tm.buildingCollider, tm.structure, tm.medianPlants, tm.noiseWalls, tm.rail })
                if (m != null) Object.DestroyImmediate(m);
        }

        /// <summary>One built tile at 0.5 m: the lattice (the ground mesh's Ground and Pavement
        /// submeshes) and every other drawn surface over it.</summary>
        static LtTile LtMeasure(CityMeshes.TileMeshes tm)
        {
            var r = new LtTile { hx = float.NaN, hz = float.NaN, sx = float.NaN, sz = float.NaN };
            if (ltLat == null) { ltLat = new float[LtN * LtN]; ltPav = new float[LtN * LtN]; ltLatIn = new byte[LtN * LtN]; ltFlag = new byte[LtN * LtN]; }
            for (int i = 0; i < ltLat.Length; i++) { ltLat[i] = float.NaN; ltPav[i] = float.NaN; }
            System.Array.Clear(ltLatIn, 0, ltLatIn.Length); System.Array.Clear(ltFlag, 0, ltFlag.Length);
            var meshes = new List<(Mesh m, int kind)>();   // kind 0 lattice-bearing ground, 1 paved (roads), 2 building, 3 other
            if (tm.ground != null) meshes.Add((tm.ground, 0));
            if (tm.roads != null) meshes.Add((tm.roads, 1));
            if (tm.buildings != null) meshes.Add((tm.buildings, 2));
            foreach (var m in new[] { tm.water, tm.banks, tm.structure, tm.kerbs, tm.medianPlants, tm.barriers, tm.guardrails, tm.rail }) if (m != null) meshes.Add((m, 3));
            foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.guardrails, tm.kerbs, tm.lampPosts, tm.banks, tm.water, tm.buildings, tm.structure, tm.medianPlants, tm.noiseWalls, tm.rail })
                if (m != null) { r.subMeshes += m.subMeshCount; for (int sm = 0; sm < m.subMeshCount; sm++) r.allTris += (long)m.GetIndexCount(sm) / 3; }
            if (tm.ground != null) for (int sm = 0; sm < tm.ground.subMeshCount; sm++) r.groundTris += (long)tm.ground.GetIndexCount(sm) / 3;
            // pass 1: the lattice
            if (tm.ground != null && tm.groundSlots != null)
            {
                var v = tm.ground.vertices;
                for (int sm = 0; sm < tm.ground.subMeshCount && sm < tm.groundSlots.Length; sm++)
                {
                    var s = tm.groundSlots[sm];
                    if (s != CityMeshes.Slot.Ground && s != CityMeshes.Slot.Pavement) continue;
                    var tr = tm.ground.GetTriangles(sm);
                    r.latTris += tr.Length / 3;
                    for (int q = 0; q + 2 < tr.Length; q += 3) LtTri(v[tr[q]], v[tr[q + 1]], v[tr[q + 2]], 0);
                }
            }
            // pass 2: everything else
            foreach (var (m, kind) in meshes)
            {
                var v = m.vertices;
                for (int sm = 0; sm < m.subMeshCount; sm++)
                {
                    int k = kind;
                    if (kind == 0)
                    {
                        var s = tm.groundSlots != null && sm < tm.groundSlots.Length ? tm.groundSlots[sm] : CityMeshes.Slot.Ground;
                        if (s == CityMeshes.Slot.Ground || s == CityMeshes.Slot.Pavement) continue;
                        k = 1;   // the walks, median beds, pavers
                    }
                    var tr = m.GetTriangles(sm);
                    for (int q = 0; q + 2 < tr.Length; q += 3) LtTri(v[tr[q]], v[tr[q + 1]], v[tr[q + 2]], k == 1 ? 1 : k == 2 ? 2 : 3);
                }
            }
            // the areas
            const float cellA = LtStep * LtStep;
            for (int j = 0; j < LtN; j++)
                for (int i = 0; i < LtN; i++)
                {
                    int idx = j * LtN + i;
                    byte f = ltFlag[idx];
                    bool lat = !float.IsNaN(ltLat[idx]);
                    if (lat) r.latM2 += cellA;
                    if (!lat && (f & 1) == 0) { r.holeM2 += cellA; if (float.IsNaN(r.hx)) { r.hx = (i + 0.5f) * LtStep; r.hz = (j + 0.5f) * LtStep; } continue; }
                    if (!lat) continue;
                    if ((f & 14) != 0)
                    {
                        r.g1M2 += cellA;
                        if ((f & 4) != 0) r.g1BldM2 += cellA; else if ((f & 2) != 0) r.g1RoadM2 += cellA; else r.g1TwiceM2 += cellA;
                    }
                    if ((f & 6) != 0) continue;   // under a road, lot, walk or building: not seen
                    // the ground is the top here (one piece or two): a gap under 1 m between paved surfaces over it?
                    float y = ltLat[idx] + 0.04f;
                    bool Hi(int ii, int jj) => ii >= 0 && jj >= 0 && ii < LtN && jj < LtN && !float.IsNaN(ltPav[jj * LtN + ii]) && ltPav[jj * LtN + ii] > y;
                    bool gapX = (Hi(i - 1, j) || Hi(i - 2, j)) && (Hi(i + 1, j) || Hi(i + 2, j));
                    bool gapZ = (Hi(i, j - 1) || Hi(i, j - 2)) && (Hi(i, j + 1) || Hi(i, j + 2));
                    if (gapX || gapZ) { r.sliverM2 += cellA; if (float.IsNaN(r.sx)) { r.sx = (i + 0.5f) * LtStep; r.sz = (j + 0.5f) * LtStep; } }
                }
            return r;
        }

        /// <summary>mode 0 the lattice (its top; strictly inside: counted, for twice);
        /// 1 a paved surface, 2 a building, 3 anything else drawn.</summary>
        static void LtTri(Vector3 a, Vector3 b, Vector3 c, int mode)
        {
            float minx = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxx = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
            float minz = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxz = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
            int i0 = Mathf.Max(0, Mathf.CeilToInt(minx / LtStep - 0.5f)), i1 = Mathf.Min(LtN - 1, Mathf.FloorToInt(maxx / LtStep - 0.5f));
            int j0 = Mathf.Max(0, Mathf.CeilToInt(minz / LtStep - 0.5f)), j1 = Mathf.Min(LtN - 1, Mathf.FloorToInt(maxz / LtStep - 0.5f));
            if (i0 > i1 || j0 > j1) return;
            float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(d) < 1e-7f) return;
            float inv = 1f / d;
            for (int j = j0; j <= j1; j++)
            {
                float pz = (j + 0.5f) * LtStep;
                for (int i = i0; i <= i1; i++)
                {
                    float px = (i + 0.5f) * LtStep;
                    float w0 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) * inv;
                    if (w0 < -1e-4f) continue;
                    float w1 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) * inv;
                    if (w1 < -1e-4f) continue;
                    float w2 = 1f - w0 - w1;
                    if (w2 < -1e-4f) continue;
                    float y = w0 * a.y + w1 * b.y + w2 * c.y;
                    int k = j * LtN + i;
                    ltFlag[k] |= 1;
                    if (mode == 0)
                    {
                        if (float.IsNaN(ltLat[k]) || y > ltLat[k]) ltLat[k] = y;
                        if (w0 > 1e-3f && w1 > 1e-3f && w2 > 1e-3f) { if (ltLatIn[k] < 255) ltLatIn[k]++; if (ltLatIn[k] >= 2) ltFlag[k] |= 8; }
                        continue;
                    }
                    float l = ltLat[k];
                    if (mode == 2) { if (!float.IsNaN(l)) ltFlag[k] |= 4; continue; }
                    if (mode == 1)
                    {
                        if (!float.IsNaN(l) && y >= l - 0.05f && y <= l + 4f) ltFlag[k] |= 2;
                        if (float.IsNaN(l) || y <= l + 4f) { if (float.IsNaN(ltPav[k]) || y > ltPav[k]) ltPav[k] = y; }
                    }
                }
            }
        }
    }
}
