using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CHARLOTTE'S WOODS, MEASURED (trees-1214, 2026-12-14; owner, with two
    /// road-level photos of I-485's west side: "the very low density of trees
    /// versus real images of the area"). One run, the switch flipped in
    /// process (CityTrees.WoodsOn = PSX_CITY_WOODS): at each place the ring is
    /// built OLD, NEW (full) and NEW (lite), and for each
    ///   * THE ROADSIDE: drawn trees within 60 m of the road's edge per 100 m
    ///     of road, each side; how many 5 m depth bands of a 10 m window hold
    ///     a tree (rows deep); the longest run of road with none; the first
    ///     tree's distance from the edge;
    ///   * THE LAND: the share of the ring's unbuilt, unpaved, non-water
    ///     ground under a drawn crown, beside the canopy map's own value;
    ///   * THE PLANTING: asked, planted, drawn, tiles at their cap, what
    ///     became of every freeway wall point (CityTrees.WallWhy), plant ms;
    ///   * the driver's-eye frame at the same pose (noon, summer) and the
    ///     frame's cost (CityRefSpots.Cost: editor, 1920x1080);
    ///   * the city foliage audit (trees through solids: must be 0).
    ///
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunWoods
    ///   PSX_WOODS_ONLY=place,place  PSX_WOODS_MODES=0,1,2  PSX_WOODS_NOSHOTS=1  PSX_WOODS_NOAUDIT=1
    /// Output: Screenshots/woods/&lt;place&gt;_&lt;old|new|lite&gt;.png, woods_log.txt, woods_measures.csv
    /// </summary>
    public static partial class CityRefSpots
    {
        /// <summary>kind: 0 the nearest straight of freeway, 1 a named road, 2 a neighbourhood's streets, 3 a race route.</summary>
        struct WdPlace { public string id, what; public string[] roads; public double lat, lon; public int kind; public bool shot, cost; }

        static readonly WdPlace[] WdPlaces =
        {
            new WdPlace { id = "i485w", lat = 35.1650, lon = -80.9720, kind = 0, shot = true, cost = true, what = "I-485, the west side (Craig Lawing Fwy): the owner's photos' kind of place" },
            new WdPlace { id = "uptownloop", roads = new[] { "Uptown" }, lat = 35.2180, lon = -80.8370, kind = 3, shot = true, cost = true, what = "the Uptown Loop race route (its longest edge)" },
            new WdPlace { id = "i77", lat = 35.1600, lon = -80.8780, kind = 0, shot = true, what = "I-77 south of Uptown" },
            new WdPlace { id = "i85", lat = 35.2830, lon = -80.7650, kind = 0, shot = false, what = "I-85 north-east" },
            new WdPlace { id = "us74", roads = new[] { "Independence" }, lat = 35.1950, lon = -80.7750, kind = 1, shot = true, what = "US 74 (Independence Blvd)" },
            new WdPlace { id = "providence", roads = new[] { "Providence Road" }, lat = 35.1650, lon = -80.8010, kind = 1, shot = true, what = "Providence Rd: a four-lane arterial" },
            new WdPlace { id = "harris", roads = new[] { "W T Harris", "W.T. Harris", "Harris Boulevard" }, lat = 35.2520, lon = -80.7300, kind = 1, shot = false, what = "W.T. Harris Blvd: an arterial" },
            new WdPlace { id = "myerspark", lat = 35.19280, lon = -80.83678, kind = 2, shot = true, what = "Myers Park: the streets within 500 m" },
            new WdPlace { id = "dilworth", lat = 35.20225, lon = -80.84758, kind = 2, shot = false, what = "Dilworth: the streets within 500 m" },
            new WdPlace { id = "subdivision", lat = 35.0950, lon = -80.8020, kind = 2, shot = false, what = "a south Charlotte subdivision: the streets within 500 m" },
        };

        static readonly string[] WdTags = { "old", "full", "mid", "wall" };
        /// <summary>The settings swept: wall rows behind the skirt, m2 of canopy a stem in woods / elsewhere, the tile's cap from the canopy and in all.</summary>
        static readonly (int rows, float m2, float yard, int cap, int hard)[] WdSettings =
        {
            (0, 95f, 95f, 400, 480),      // OLD (the switch off)
            (4, 40f, 70f, 960, 1000),     // FULL
            (3, 60f, 95f, 640, 800),      // MID
            (2, 95f, 95f, 400, 640),      // WALL: the freeway walls alone; every other tree as OLD
        };
        const float WdR = 500f, WdReach = 60f, WdBand = 5f, WdStation = 10f;

        static void WdSet(int mode)
        {
            CityTrees.WoodsOn = mode != 0;
            var s = WdSettings[mode == 0 ? 1 : mode];
            CityTrees.WoodsWallRows = s.rows; CityTrees.WoodsM2 = s.m2; CityTrees.WoodsYardM2 = s.yard; CityTrees.WoodsMaxPerTile = s.cap; CityTrees.WoodsHardCap = s.hard;
        }

        class WdStationRec
        {
            public int edge, k; public Vector2 pos, dir; public float hw; public bool oneway;
            public readonly int[] n = new int[2]; public readonly int[] bands = new int[2]; public readonly float[] first = { 999f, 999f };
        }

        public static void RunWoods()
        {
            var log = new StringBuilder("CITY WOODS (trees-1214) " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "woods");
            Directory.CreateDirectory(dir);
            var csv = new StringBuilder("place,mode,side,road_m,trees,trees_per_100m,rows_mean,rows_median,empty_share,longest_gap_m,first_tree_median_m\n");
            int code = 0, shots = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int keepLevel = CityTrees.WoodsLevel;
            var oldPlants = new Dictionary<long, List<MeshForest.PoolPlant>>();
            try
            {
                System.Environment.SetEnvironmentVariable("PSX_PC_CONTENT", "1");
                var kitAsset = PSXRacingBuilder.EnsureCityTreeKit(false);
                if (kitAsset == null) throw new System.Exception("no city tree kit (store files?)");
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var output = Object.FindFirstObjectByType<PSXCameraOutput>();
                if (output != null) output.height = TexShotHeight;
                TexturePrefs.Enhanced = true;
                var world = Object.FindAnyObjectByType<CityWorld>();
                var map = CityMap.Get();
                if (world == null || map == null) throw new System.Exception("no CityWorld / city data");
                var sun = NightLookShots.FindSun();
                var car = player.GetComponent<CarController>();
                var dressing = Object.FindAnyObjectByType<SeasonDress>();
                CityMeshTrees.ResetCounts();
                var mt = CityMeshTrees.EnsureFor(world);
                if (mt == null) throw new System.Exception("CityMeshTrees did not start (kit / GPU)");
                var kit = mt.Kit;
                log.Append($"kit: {kit.variants.Length} species; LOD {mt.Forest.lod0To:0}/{mt.Forest.lod1To:0}/{mt.Forest.meshRange:0} m, impostors to {mt.Forest.farRange:0} m (FOREST DETAIL {ForestDetailPrefs.Label}); canopy map {CityCanopy.Year}, {CityCanopy.CellM:0} m cells\n");
                log.Append($"OLD: 2 wall rows out of the count where the cell reads 20 / 40 %, a tree per {CityTrees.CrownM2:0} m2 of canopy, cap {CityTrees.MaxPerTile}\n");
                for (int i = 1; i < WdSettings.Length; i++)
                    log.Append($"{WdTags[i].ToUpperInvariant()}: a skirt of young trees + {WdSettings[i].rows} wall rows on every free cell, a stem per {WdSettings[i].m2:0} m2 of canopy in woods (canopy {CityTrees.WoodsCanopyMin:0.00}+), {WdSettings[i].yard:0} m2 elsewhere, tile cap {WdSettings[i].cap} from the canopy, {WdSettings[i].hard} in all\n");

                string only = System.Environment.GetEnvironmentVariable("PSX_WOODS_ONLY");
                string modesEnv = System.Environment.GetEnvironmentVariable("PSX_WOODS_MODES");
                var modes = new List<int>();
                foreach (var m in (string.IsNullOrEmpty(modesEnv) ? "0,1,2,3" : modesEnv).Split(',')) if (int.TryParse(m, out int mi) && mi >= 0 && mi < WdSettings.Length) modes.Add(mi);
                bool noShots = System.Environment.GetEnvironmentVariable("PSX_WOODS_NOSHOTS") == "1";
                bool noAudit = System.Environment.GetEnvironmentVariable("PSX_WOODS_NOAUDIT") == "1";
                string auditOnly = System.Environment.GetEnvironmentVariable("PSX_WOODS_AUDIT");
                var audits = new[] { new AuditSum(), new AuditSum(), new AuditSum(), new AuditSum() };
                var totals = new double[4, 8];
                // THE REAL CANOPY (owner 12-14: "Yes download tree map data"; the coordinator's download, never in the repo):
                // USDA Forest Service NLCD 2021 Tree Canopy Cover on a lat / lon grid of about 27 m. PSX_WOODS_REAL = its folder.
                // Credit: Tree canopy and land cover data: USDA Forest Service and U.S. Geological Survey (MRLC).
                bool real = WdRealLoad(System.Environment.GetEnvironmentVariable("PSX_WOODS_REAL"), log);
                // [mode, group: 0 freeways, 1 expressway and arterials, 2 neighbourhood streets, 3 all] x (blocks, game, real, diff, |diff|, within 15)
                var realTot = new double[4, 4, 6];

                foreach (var pl in WdPlaces)
                {
                    if (!string.IsNullOrEmpty(only) && System.Array.IndexOf(only.Split(','), pl.id) < 0) continue;
                    CityMap.Edge e = null; float s = 0f; string how = "";
                    var want = LL(pl.lat, pl.lon);
                    HashSet<int> routeEdges = null;
                    if (pl.kind == 0) { if (!WdSnapFreeway(map, want, out e, out s, out how)) { log.Append($"{pl.id}: no freeway straight near\n"); continue; } }
                    else if (pl.kind == 1) { if (!CtSnap(map, want, pl.roads, out e, out s, out bool named)) { log.Append($"{pl.id}: no road near\n"); continue; } how = named ? "named" : "NOT a named road of the place"; }
                    else if (pl.kind == 2) { if (!T3SnapLocal(map, want, out e, out s)) { log.Append($"{pl.id}: no residential street near\n"); continue; } how = "nearest long residential street"; }
                    else
                    {
                        CityMap.Route best = null;
                        var ids = new StringBuilder();
                        if (map.routes != null)
                            foreach (var r in map.routes)
                            {
                                ids.Append(' ').Append(r.id);
                                if (best == null || (r.id != null && r.id.IndexOf(pl.roads[0], System.StringComparison.OrdinalIgnoreCase) >= 0 && best.id.IndexOf(pl.roads[0], System.StringComparison.OrdinalIgnoreCase) < 0)) best = r;
                            }
                        if (best == null) { log.Append($"{pl.id}: no race route\n"); continue; }
                        routeEdges = new HashSet<int>(best.edges);
                        foreach (int ei in best.edges) { var re = map.edges[ei]; if (re.tunnel || re.bridge) continue; if (e == null || re.length > e.length) e = re; }
                        if (e == null) { log.Append($"{pl.id}: the route has no grounded edge\n"); continue; }
                        s = e.length * 0.35f;
                        how = $"route '{best.id}' of [{ids.ToString().Trim()}], its longest grounded edge";
                    }
                    var p0 = e.PointAt(s);
                    var anchor = new Vector3(p0.x, e.YAt(s), p0.y);
                    var t2 = e.TangentAt(s);
                    var fwd = new Vector3(t2.x, 0f, t2.y).normalized;
                    var right = Vector3.Cross(Vector3.up, fwd);
                    float hw0 = e.width * 0.5f;
                    var eye = anchor + Vector3.up * 1.15f + right * (e.oneway ? Mathf.Max(0f, hw0 - 4.5f) : hw0 * 0.5f);
                    // (a freeway: the owner's photo looks ahead and to the right, at the verge and the wall)
                    var look = e.cls >= 5 ? Quaternion.AngleAxis(14f, Vector3.up) * fwd + Vector3.up * 0.05f : fwd + Vector3.up * 0.02f;
                    var rot = Quaternion.LookRotation(look);
                    log.Append($"\n{pl.id}\t'{e.name}' cls {e.cls}{(e.oneway ? " one-way" : "")} w {e.width:0.0} len {e.length:0}\t{CityAudit.LatLon(eye.x, eye.z)} eye ({eye.x:0.0}, {eye.y:0.0}, {eye.z:0.0}) fwd ({fwd.x:0.00}, {fwd.z:0.00}); {how}\t{pl.what}\n");

                    // ---- the stretch: every 10 m station of the place's roads within WdR of the anchor ----
                    var stations = new List<WdStationRec>();
                    foreach (var kv in WdEdges(map, pl, e, p0, routeEdges))
                    {
                        var se = map.edges[kv];
                        for (int k = 0; 5f + WdStation * k < se.length; k++)
                        {
                            float at = 5f + WdStation * k;
                            var q = se.PointAt(at);
                            if (Vector2.Distance(q, p0) > WdR || se.bridge || se.ElevatedAt(at)) continue;
                            LineModel.Extents(se, at, out float eMinus, out float ePlus);
                            stations.Add(new WdStationRec { edge = kv, k = k, pos = q, dir = se.TangentAt(at), hw = Mathf.Max(eMinus, ePlus), oneway = se.oneway });
                        }
                    }
                    var sgrid = new Dictionary<long, List<int>>();
                    for (int i = 0; i < stations.Count; i++)
                    {
                        long gk = WdKey(stations[i].pos, 32f);
                        if (!sgrid.TryGetValue(gk, out var l)) sgrid[gk] = l = new List<int>();
                        l.Add(i);
                    }

                    for (int mi = 0; mi < modes.Count; mi++)
                    {
                        int mode = modes[mi];
                        string tag = WdTags[mode];
                        WdSet(mode);
                        world.DropAll(); mt.Flush(); mt.Rebuild();
                        CityMeshTrees.ResetCounts();
                        System.Array.Clear(CityTrees.WallWhy, 0, CityTrees.WallWhy.Length);
                        var tc = System.Diagnostics.Stopwatch.StartNew();
                        world.EnsureRing(anchor, 2); mt.Flush();
                        if (pl.shot && !noShots && e.cls >= 5) { world.EnsureRing(anchor + fwd * 760f, 1); mt.Flush(); }
                        double ringMs = tc.Elapsed.TotalMilliseconds;

                        // ---- the planting ----
                        int tiles = 0, atCap = 0, lined = 0, planted = CityMeshTrees.Placed + CityMeshTrees.Dropped, drawn = 0;
                        double wanted = 0, plantMs = 0, canopySum = 0; long free = 0, covered = 0, cells = 0;
                        var realHere = new double[6];
                        var cover = new bool[RoadsideOccupancy.Res * RoadsideOccupancy.Res];
                        foreach (var st in stations) { st.n[0] = st.n[1] = 0; st.bands[0] = st.bands[1] = 0; st.first[0] = st.first[1] = 999f; }
                        foreach (long key in new List<long>(mt.FittedKeys))
                        {
                            var plants = mt.PlantsOf(key); var fr = mt.FrameOf(key);
                            if (plants == null || fr == null) continue;
                            tiles++; wanted += fr.wanted; lined += fr.lined; plantMs += fr.ms; drawn += plants.Count;
                            if (fr.trees.Count >= CityTrees.TileCap * 0.97f) atCap++;
                            float ts = CityMeshes.TileSize;
                            var tmin = new Vector2(fr.tx * ts, fr.tz * ts);
                            System.Array.Clear(cover, 0, cover.Length);
                            foreach (var pp in plants)
                            {
                                var f2 = new Vector2(pp.pos.x, pp.pos.z);
                                float cr = MaxR(kit, pp.variant) * pp.scale;
                                int c0x = Mathf.FloorToInt((f2.x - cr - tmin.x) / RoadsideOccupancy.CellM), c1x = Mathf.FloorToInt((f2.x + cr - tmin.x) / RoadsideOccupancy.CellM);
                                int c0z = Mathf.FloorToInt((f2.y - cr - tmin.y) / RoadsideOccupancy.CellM), c1z = Mathf.FloorToInt((f2.y + cr - tmin.y) / RoadsideOccupancy.CellM);
                                for (int cz = Mathf.Max(0, c0z); cz <= Mathf.Min(RoadsideOccupancy.Res - 1, c1z); cz++)
                                    for (int cx = Mathf.Max(0, c0x); cx <= Mathf.Min(RoadsideOccupancy.Res - 1, c1x); cx++)
                                    {
                                        var cc = tmin + new Vector2((cx + 0.5f) * RoadsideOccupancy.CellM, (cz + 0.5f) * RoadsideOccupancy.CellM);
                                        if ((cc - f2).sqrMagnitude <= cr * cr) cover[cz * RoadsideOccupancy.Res + cx] = true;
                                    }
                                // the roadside: the station whose 10 m window the tree is in, nearest carriageway first
                                int bestI = -1; float bestLat = 0f, bestAbs = float.MaxValue;
                                int gx = Mathf.FloorToInt(f2.x / 32f), gz = Mathf.FloorToInt(f2.y / 32f);
                                for (int dz = -3; dz <= 3; dz++)
                                    for (int dx = -3; dx <= 3; dx++)
                                    {
                                        if (!sgrid.TryGetValue(((long)(gx + dx) << 32) ^ (uint)(gz + dz), out var l)) continue;
                                        foreach (int si in l)
                                        {
                                            var st = stations[si];
                                            var rel = f2 - st.pos;
                                            float along = Vector2.Dot(rel, st.dir);
                                            if (Mathf.Abs(along) > WdStation * 0.5f) continue;
                                            float lat = Vector2.Dot(rel, new Vector2(st.dir.y, -st.dir.x));   // right +
                                            if (Mathf.Abs(lat) < bestAbs) { bestAbs = Mathf.Abs(lat); bestLat = lat; bestI = si; }
                                        }
                                    }
                                if (bestI >= 0)
                                {
                                    var st = stations[bestI];
                                    float off = bestAbs - st.hw;
                                    if (off >= 0f && off < WdReach)
                                    {
                                        int side = bestLat > 0f ? 0 : 1;
                                        st.n[side]++; st.bands[side] |= 1 << Mathf.Min(11, (int)(off / WdBand));
                                        if (off < st.first[side]) st.first[side] = off;
                                    }
                                }
                            }
                            if (fr.occ != null)
                                for (int ci = 0; ci < cover.Length; ci++)
                                {
                                    cells++;
                                    byte b = fr.occ.bits[ci];
                                    if ((b & (RoadsideOccupancy.Pavement | RoadsideOccupancy.Building | RoadsideOccupancy.Water | RoadsideOccupancy.Deck | RoadsideOccupancy.Other)) != 0) continue;
                                    free++; if (cover[ci]) covered++;
                                }
                            for (int z = 0; z < 16; z++)
                                for (int x = 0; x < 16; x++) canopySum += CityCanopy.CellFraction(tmin.x + (x + 0.5f) * 16f, tmin.y + (z + 0.5f) * 16f) / 256.0;
                            // the game's canopy against the real one, 32 m block by block (all ground, paved or not: the survey's share is of the cell)
                            if (real)
                                for (int bz = 0; bz < 8; bz++)
                                    for (int bx = 0; bx < 8; bx++)
                                    {
                                        int cov = 0;
                                        for (int cz = 0; cz < 16; cz++)
                                            for (int cx = 0; cx < 16; cx++) if (cover[(bz * 16 + cz) * RoadsideOccupancy.Res + bx * 16 + cx]) cov++;
                                        float rs = 0f; int rn = 0;
                                        for (int a = -1; a <= 1; a++)
                                            for (int b = -1; b <= 1; b++) { float v = WdReal(tmin.x + bx * 32f + 16f + a * 10f, tmin.y + bz * 32f + 16f + b * 10f); if (v >= 0f) { rs += v; rn++; } }
                                        if (rn == 0) continue;
                                        float gs = 100f * cov / 256f, rv = rs / rn, df = gs - rv;
                                        int grp = pl.kind == 0 || pl.kind == 3 ? 0 : pl.kind == 1 ? 1 : 2;
                                        foreach (int g in new[] { grp, 3 })
                                        {
                                            realTot[mode, g, 0]++; realTot[mode, g, 1] += gs; realTot[mode, g, 2] += rv; realTot[mode, g, 3] += df; realTot[mode, g, 4] += Mathf.Abs(df);
                                            if (Mathf.Abs(df) <= 15f) realTot[mode, g, 5]++;
                                        }
                                        realHere[0]++; realHere[1] += gs; realHere[2] += rv; realHere[3] += df; realHere[4] += Mathf.Abs(df); if (Mathf.Abs(df) <= 15f) realHere[5]++;
                                    }
                        }
                        if (real && realHere[0] > 0)
                            log.Append($"     REAL CANOPY (USFS 2021, 27 m): the game's crowns cover {realHere[1] / realHere[0]:0.0} % of the ring against the survey's {realHere[2] / realHere[0]:0.0} %; by 32 m block ({realHere[0]:0}): mean difference {realHere[3] / realHere[0]:+0.0;-0.0} points, mean abs {realHere[4] / realHere[0]:0.0}, within 15 points {100.0 * realHere[5] / realHere[0]:0.0} %\n");
                        System.Array.Clear(realHere, 0, realHere.Length);
                        var ww = CityTrees.WallWhy;
                        int wallAll = 0; foreach (int v in ww) wallAll += v;
                        var wsb = new StringBuilder();
                        for (int i = 0; i < ww.Length; i++) if (ww[i] > 0) wsb.Append($" {CityTrees.WallWhyNames[i]} {ww[i]} ({Pct(ww[i], wallAll)});");
                        log.Append($"  {tag}: {tiles} tiles in {ringMs / 1000.0:0.0} s (the plant frame {plantMs / Mathf.Max(1, tiles):0.0} ms a tile); the canopy asks {wanted:0} trees ({wanted / Mathf.Max(1, tiles):0} a tile, map mean {100.0 * canopySum / Mathf.Max(1, tiles):0.0} %), planted {planted} ({(float)planted / Mathf.Max(1, tiles):0} a tile; {atCap} tiles at the cap), drawn as models {drawn} (the fit dropped {CityMeshTrees.Dropped}, {Pct(CityMeshTrees.Dropped, planted)}); in freeway walls {lined}\n");
                        log.Append($"     freeway wall points in their tile {wallAll}:{wsb}\n");
                        log.Append($"     LAND: {Pct((int)(free / 16), (int)(cells / 16))} of the ring is unbuilt, unpaved, non-water ground; under a drawn crown {100.0 * covered / System.Math.Max(1, free):0.0} % of it (fit {CityMeshTrees.FitMs / Mathf.Max(1, CityMeshTrees.Fitted):0.0} ms a tile, worst {CityMeshTrees.FitMsMaxTile:0.0})\n");
                        totals[mode, 0] += tiles; totals[mode, 1] += wanted; totals[mode, 2] += planted; totals[mode, 3] += drawn; totals[mode, 4] += free; totals[mode, 5] += covered; totals[mode, 6] += plantMs; totals[mode, 7] += ringMs;

                        // ---- the roadside table ----
                        for (int side = 0; side < 2; side++)
                        {
                            foreach (bool ow in new[] { true, false })
                            {
                                var rows = new List<int>(); var firsts = new List<float>();
                                int n = 0, trees = 0, empty = 0, gap = 0, run = 0, lastE = -1, lastK = -9;
                                foreach (var st in stations)
                                {
                                    if (st.oneway != ow) continue;
                                    n++; trees += st.n[side];
                                    int rc = 0; for (int b = 0; b < 12; b++) if ((st.bands[side] & (1 << b)) != 0) rc++;
                                    rows.Add(rc);
                                    if (st.n[side] == 0)
                                    {
                                        empty++;
                                        run = st.edge == lastE && st.k == lastK + 1 ? run + 1 : 1;
                                        if (run > gap) gap = run;
                                        lastE = st.edge; lastK = st.k;
                                    }
                                    else { firsts.Add(st.first[side]); lastE = -1; }
                                }
                                if (n == 0) continue;
                                rows.Sort(); firsts.Sort();
                                double rm = 0; foreach (int r in rows) rm += r; rm /= n;
                                string sideName = ow ? (side == 0 ? "outer (right of travel)" : "inner (median side)") : (side == 0 ? "right" : "left");
                                float per100 = trees / (n * WdStation) * 100f;
                                string fm = firsts.Count > 0 ? firsts[firsts.Count / 2].ToString("0.0") : "-";
                                log.Append($"     ROADSIDE {(ow ? "one-way" : "two-way")} {sideName}: {n * WdStation:0} m of road, {trees} trees within {WdReach:0} m of the edge = {per100:0.0} per 100 m; rows deep mean {rm:0.0} median {rows[rows.Count / 2]}; no tree at all on {Pct(empty, n)} of it, longest gap {gap * WdStation:0} m; first tree {fm} m off the edge (median)\n");
                                csv.Append($"{pl.id},{tag},{(ow ? "oneway_" : "twoway_")}{(side == 0 ? "right" : "left")},{n * WdStation:0},{trees},{per100.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)},{rm.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)},{rows[rows.Count / 2]},{(100f * empty / n).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)},{gap * WdStation:0},{fm}\n");
                            }
                        }

                        if (!noAudit && (string.IsNullOrEmpty(auditOnly) || System.Array.IndexOf(auditOnly.Split(','), pl.id) >= 0))
                        {
                            int bad0 = audits[mode].bad, tr0 = audits[mode].trees, co0 = audits[mode].colliderOnly;
                            AuditRing(mt, map, world, audits[mode], log);
                            log.Append($"     FOLIAGE AUDIT {tag}: {audits[mode].trees - tr0} mesh trees, through solids {audits[mode].bad - bad0}, trunks with no drawn tree {audits[mode].colliderOnly - co0}\n");
                        }
                        if (pl.shot && !noShots)
                        {
                            if (car != null) car.TeleportTo(eye - fwd * 3f - Vector3.up * 0.8f, Quaternion.LookRotation(fwd));
                            RaceHandoff.CalendarDay = 0;
                            TimeOfDay.Apply(TimeOfDay.Noon, sun);
                            var globals = Object.FindAnyObjectByType<PSXGlobals>();
                            if (globals != null) globals.Apply();
                            NightGlow.PreviewAll(false);
                            SetDress(dressing, world, (int)Season.Summer);
                            CarLights.PushGlobals();
                            cam.transform.SetPositionAndRotation(eye, rot);
                            SunShadows.RenderFor(cam);
                            MeshForest.MeshTreesOn = true; mt.Forest.DrawNow(cam);
                            PSXScreenshotTool.ShotAs(cam, $"woods/{pl.id}_{tag}", eye, rot);
                            shots++;
                            if (pl.cost) Cost(cam, mt, pl.id + " " + tag, eye, rot, log);
                        }
                        // ---- THE COST, OLD AGAINST THIS SETTING: two standing forests over this city (the old planting's
                        // plants in a twin pool of the old slot size, this planting's in the live one), swapped ABBA ----
                        if (pl.cost && mode == 0)
                        {
                            oldPlants.Clear();
                            foreach (long key in mt.FittedKeys) { var pls = mt.PlantsOf(key); if (pls != null) oldPlants[key] = new List<MeshForest.PoolPlant>(pls); }
                        }
                        else if (pl.cost && oldPlants.Count > 0)
                        {
                            var twin = mt.TwinForestOf(oldPlants, 480);
                            if (twin != null)
                            {
                                var a = twin; var b = mt.Forest;
                                System.Func<int, MeshForest> setMode = m => { a.gameObject.SetActive(m == 0); b.gameObject.SetActive(m == 1); return m == 0 ? a : b; };
                                string keepRes = System.Environment.GetEnvironmentVariable("PSX_TM_RES");
                                try
                                {
                                    cam.transform.SetPositionAndRotation(eye, rot);
                                    foreach (string res in new[] { "1920x1080", "3832x2054" })
                                    {
                                        System.Environment.SetEnvironmentVariable("PSX_TM_RES", res);
                                        log.Append(TreeMatchAudit.CostAB(cam, setMode, int.TryParse(System.Environment.GetEnvironmentVariable("PSX_WOODS_ROUNDS"), out int wr) ? wr : 3, $"{pl.id} A = the OLD planting, B = {tag}").Replace("packs' far sheets", "A (OLD)").Replace("tree match", "B (" + tag + ")"));
                                    }
                                }
                                finally
                                {
                                    System.Environment.SetEnvironmentVariable("PSX_TM_RES", keepRes);
                                    Object.DestroyImmediate(twin.gameObject);
                                    b.gameObject.SetActive(true);
                                    MeshForest.MeshTreesOn = true;
                                }
                            }
                        }
                    }
                }
                WdSet(0);
                world.DropAll(); mt.Flush();

                log.Append("\nTOTALS over the places built\n");
                foreach (int mode in modes)
                    log.Append($"  {WdTags[mode]}: {totals[mode, 0]:0} tiles; asked {totals[mode, 1]:0}, planted {totals[mode, 2]:0} ({totals[mode, 2] / System.Math.Max(1, totals[mode, 0]):0} a tile), drawn {totals[mode, 3]:0}; free ground under a crown {100.0 * totals[mode, 5] / System.Math.Max(1, totals[mode, 4]):0.0} %; plant frame {totals[mode, 6] / System.Math.Max(1, totals[mode, 0]):0.0} ms a tile, tile and trees {totals[mode, 7] / System.Math.Max(1, totals[mode, 0]):0} ms a tile (editor)\n");
                if (real)
                {
                    log.Append("\nTHE GAME'S CANOPY AGAINST THE REAL ONE (USDA Forest Service NLCD 2021 tree canopy, about 27 m), by 32 m block of the tiles built (a sample, not the whole city)\n");
                    string[] gn = { "freeway places", "expressway and arterial places", "neighbourhood places", "ALL" };
                    foreach (int mode in modes)
                        for (int g = 0; g < 4; g++)
                        {
                            double n = realTot[mode, g, 0];
                            if (n <= 0) continue;
                            log.Append($"  {WdTags[mode]}, {gn[g]}: {n:0} blocks; game {realTot[mode, g, 1] / n:0.0} %, real {realTot[mode, g, 2] / n:0.0} %; mean difference {realTot[mode, g, 3] / n:+0.0;-0.0} points, mean abs {realTot[mode, g, 4] / n:0.0}, within 15 points {100.0 * realTot[mode, g, 5] / n:0.0} %\n");
                        }
                }
                foreach (int mode in modes)
                {
                    var audit = audits[mode];
                    if (audit.tiles == 0) continue;
                    log.Append($"CITY FOLIAGE AUDIT {WdTags[mode]}: {audit.tiles} tiles, {audit.trees} mesh trees, {audit.points} crown points tested -> trees through solids {audit.bad} (must be 0): road envelope {audit.road}, building {audit.bld}, pole/wire {audit.pole}, signal {audit.sig}, collider {audit.col}; trunks standing with no drawn tree {audit.colliderOnly} (must be 0)\n");
                    foreach (var w in audit.worst) log.Append("  " + w + "\n");
                }
                log.Append($"\npool growths {CityMeshTrees.PoolGrowths}; {shots} frames to {dir}; {clock.Elapsed.TotalSeconds:0} s\nCITY WOODS OK\n");
            }
            catch (System.Exception ex) { log.Append("CITY WOODS FAILED: " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally
            {
                CityTrees.SetWoods(keepLevel);
                File.WriteAllText(Path.Combine(dir, "woods_log.txt"), log.ToString());
                File.WriteAllText(Path.Combine(dir, "woods_measures.csv"), csv.ToString());
                Debug.Log("[CityWoods]\n" + log);
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static long WdKey(Vector2 p, float cell) => ((long)Mathf.FloorToInt(p.x / cell) << 32) ^ (uint)Mathf.FloorToInt(p.y / cell);

        // ---- the real canopy grid (a tool's read of the coordinator's download; nothing of it ships) ----
        static byte[] wdReal;
        static int wdRealW, wdRealH;
        static double wdWest, wdNorth, wdDLon, wdDLat;
        const double WdLat0 = 35.18456015184093, WdLon0 = -80.81770185962013;

        static bool WdRealLoad(string folder, StringBuilder log)
        {
            wdReal = null;
            if (string.IsNullOrEmpty(folder)) return false;
            try
            {
                string meta = File.ReadAllText(Path.Combine(folder, "canopy_meta.json"));
                double Num(string key)
                {
                    var m = System.Text.RegularExpressions.Regex.Match(meta, "\"" + key + "\"\\s*:\\s*(-?[0-9.eE+-]+)");
                    if (!m.Success) throw new System.Exception("canopy_meta.json has no " + key);
                    return double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                }
                wdRealW = (int)Num("width"); wdRealH = (int)Num("height");
                wdWest = Num("west_lon"); wdNorth = Num("north_lat"); wdDLon = Num("dlon_per_col"); wdDLat = Num("dlat_per_row");
                var b = File.ReadAllBytes(Path.Combine(folder, "canopy_pct_2021.u8"));
                if (b.Length != wdRealW * wdRealH) throw new System.Exception($"canopy_pct_2021.u8 holds {b.Length} bytes, the meta says {wdRealW} x {wdRealH}");
                wdReal = b;
                // the fit, on places with a name: Uptown's square, the airport's runways, a wood (Reedy Creek), and this round's I-485 carriageway and the wood 40 m east of it
                var u = LL(35.2271, -80.8431); var a = LL(35.2140, -80.9470); var r = LL(35.2640, -80.7170); var f0 = LL(35.176285, -80.969269); var f1 = LL(35.176285, -80.96883);
                log.Append($"real canopy grid {wdRealW} x {wdRealH} from {folder}; the fit: Uptown (Trade and Tryon) {WdReal(u.x, u.y):0} %, the airport between the runways {WdReal(a.x, a.y):0} %, Reedy Creek preserve {WdReal(r.x, r.y):0} %, " +
                           $"I-485 west on the carriageway {WdReal(f0.x, f0.y):0} % and 40 m east of it {WdReal(f1.x, f1.y):0} % (the game's own 60 m grid there: {100f * CityCanopy.CellFraction(f0.x, f0.y):0} / {100f * CityCanopy.CellFraction(f1.x, f1.y):0} %)\n");
                return true;
            }
            catch (System.Exception ex) { log.Append("real canopy grid NOT loaded: " + ex.Message + "\n"); wdReal = null; return false; }
        }

        /// <summary>The survey's canopy percent at a game point (the cell it is in), -1 off the grid.</summary>
        static float WdReal(float x, float z)
        {
            if (wdReal == null) return -1f;
            double lon = WdLon0 + x / (111320.0 * System.Math.Cos(WdLat0 * System.Math.PI / 180.0)), lat = WdLat0 + z / 111132.0;
            int c = (int)System.Math.Floor((lon - wdWest) / wdDLon), r = (int)System.Math.Floor((lat - wdNorth) / wdDLat);
            if (c < 0 || r < 0 || c >= wdRealW || r >= wdRealH) return -1f;
            return wdReal[r * wdRealW + c];
        }

        /// <summary>The edges a place's roadside is measured along.</summary>
        static List<int> WdEdges(CityMap map, WdPlace pl, CityMap.Edge snapped, Vector2 at, HashSet<int> route)
        {
            var list = new List<int>();
            var segs = new HashSet<int>();
            map.EdgeSegsInRect(at - Vector2.one * (WdR + 20f), at + Vector2.one * (WdR + 20f), segs);
            var seen = new HashSet<int>();
            foreach (int packed in segs)
            {
                int ei = packed >> 12;
                if (!seen.Add(ei)) continue;
                var e = map.edges[ei];
                if (e.tunnel || e.link) continue;
                bool ok;
                if (pl.kind == 0) ok = e.cls >= 5;
                else if (pl.kind == 1) ok = e.name != null && snapped.name != null && e.name == snapped.name;
                else if (pl.kind == 2) ok = e.cls <= 1;
                else ok = route != null && route.Contains(ei);
                if (ok) list.Add(ei);
            }
            list.Sort();
            return list;
        }

        /// <summary>The straightest grounded stretch of freeway near a point: 300 m with the least bend, a degree of bend counted as 60 m of distance.</summary>
        static bool WdSnapFreeway(CityMap map, Vector2 p, out CityMap.Edge edge, out float s, out string how)
        {
            edge = null; s = 0f; how = "";
            float best = float.MaxValue, bestBend = 0f, bestDist = 0f;
            for (int pass = 0; pass < 2 && edge == null; pass++)
            {
                float half = pass == 0 ? 150f : 50f;
                foreach (var e in map.edges)
                {
                    if (e.cls < 5 || e.link || e.tunnel || e.bridge || e.length < 2f * half + 20f) continue;
                    if (Vector2.Distance(e.PointAt(e.length * 0.5f), p) > 3000f + e.length) continue;
                    for (float at = half + 10f; at <= e.length - half - 10f; at += 40f)
                    {
                        if (e.ElevatedAt(at) || e.ElevatedAt(at - half) || e.ElevatedAt(at + half)) continue;
                        float dist = Vector2.Distance(e.PointAt(at), p);
                        if (dist > 3000f) continue;
                        float bend = Vector2.Angle(e.TangentAt(at - half), e.TangentAt(at + half));
                        float score = bend * 60f + dist;
                        if (score < best) { best = score; edge = e; s = at; bestBend = bend; bestDist = dist; }
                    }
                }
            }
            how = $"the straightest {(edge != null ? "freeway" : "")} stretch within 3 km: bend {bestBend:0.0} deg, {bestDist:0} m from the asked point";
            return edge != null;
        }
    }
}
