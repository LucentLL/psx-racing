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
            new WdPlace { id = "i85", lat = 35.2830, lon = -80.7650, kind = 0, shot = true, what = "I-85 north-east" },
            new WdPlace { id = "us74", roads = new[] { "Independence" }, lat = 35.1950, lon = -80.7750, kind = 1, shot = true, what = "US 74 (Independence Blvd)" },
            new WdPlace { id = "providence", roads = new[] { "Providence Road" }, lat = 35.1650, lon = -80.8010, kind = 1, shot = true, cost = true, what = "Providence Rd: a four-lane arterial" },
            new WdPlace { id = "harris", roads = new[] { "W T Harris", "W.T. Harris", "Harris Boulevard" }, lat = 35.2520, lon = -80.7300, kind = 1, shot = false, what = "W.T. Harris Blvd: an arterial" },
            new WdPlace { id = "myerspark", lat = 35.19280, lon = -80.83678, kind = 2, shot = true, cost = true, what = "Myers Park: the streets within 500 m" },
            new WdPlace { id = "dilworth", lat = 35.20225, lon = -80.84758, kind = 2, shot = false, what = "Dilworth: the streets within 500 m" },
            new WdPlace { id = "subdivision", lat = 35.0950, lon = -80.8020, kind = 2, shot = true, what = "a south Charlotte subdivision: the streets within 500 m" },
        };

        /// <summary>The settings compared: OLD, round 1's wall, round 2's edge on the freeways, round 2 on every road.</summary>
        static readonly string[] WdTags = { "old", "r1", "r2", "r2all", "r2nodeep", "r3", "r4" };
        const float WdR = 500f, WdReach = 60f, WdBand = 5f, WdStation = 10f;

        static void WdSet(int mode)
        {
            CityTrees.SetWoods(0);
            if (mode == 0) return;
            CityTrees.WoodsOn = true;
            CityTrees.WoodsM2 = CityTrees.CrownM2; CityTrees.WoodsYardM2 = CityTrees.CrownM2; CityTrees.WoodsMaxPerTile = CityTrees.MaxPerTile;
            if (mode == 1) { CityTrees.WoodsStyle = 1; CityTrees.WoodsWallRows = 2; CityTrees.WoodsBackRows = 0; CityTrees.WoodsAllRoads = false; CityTrees.WoodsDeepCards = false; CityTrees.WoodsHardCap = 640; return; }
            // (mode 5: round 3 - the look and the next tiles' sign lines; the round 2 modes are round 2 as it shipped)
            CityTrees.WoodsStyle = mode == 6 ? 4 : mode == 5 ? 3 : 2; CityTrees.WoodsSignNeighbours = mode >= 5 || System.Environment.GetEnvironmentVariable("PSX_WOODS_R2_SIGNFIX") == "1";
            CityTrees.WoodsWallRows = WdEnvI("PSX_WOODS_R2_ROWS", 1); CityTrees.WoodsBackRows = WdEnvI("PSX_WOODS_R2_BACK", 2);
            CityTrees.WoodsAllRoads = mode == 3; CityTrees.WoodsDeepCards = mode != 4 && System.Environment.GetEnvironmentVariable("PSX_WOODS_R2_DEEP") != "0"; CityTrees.WoodsHardCap = 1600;
        }
        static int WdEnvI(string k, int d) => int.TryParse(System.Environment.GetEnvironmentVariable(k), out int v) ? v : d;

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
                log.Append("R1: round 1's wall (2 skirt trees a station, 2 rows of models). R2: round 2's edge on freeways and ramps (5 skirt trees a station in two lines, tall rows, backdrop rows as cards; trees deep in a wood as cards). R2ALL: R2 on every road + street rows.\n");
                log.Append($"land-cover class layer loaded: {CityCanopy.ClassLoaded}\n");

                string only = System.Environment.GetEnvironmentVariable("PSX_WOODS_ONLY");
                string modesEnv = System.Environment.GetEnvironmentVariable("PSX_WOODS_MODES");
                var modes = new List<int>();
                foreach (var m in (string.IsNullOrEmpty(modesEnv) ? "0,1,2" : modesEnv).Split(',')) if (int.TryParse(m, out int mi) && mi >= 0 && mi < WdTags.Length) modes.Add(mi);
                string extras = System.Environment.GetEnvironmentVariable("PSX_WOODS_EXTRAS") ?? "";   // "seasons" (fall, winter, night cells), "signs", "seq"
                var bandCsv = new StringBuilder("place,mode,side,samples,foliage_pct,trunk_pct,sky_pct,ground_pct\n");
                bool noShots = System.Environment.GetEnvironmentVariable("PSX_WOODS_NOSHOTS") == "1";
                bool noAudit = System.Environment.GetEnvironmentVariable("PSX_WOODS_NOAUDIT") == "1";
                string auditOnly = System.Environment.GetEnvironmentVariable("PSX_WOODS_AUDIT");
                var audits = new[] { new AuditSum(), new AuditSum(), new AuditSum(), new AuditSum(), new AuditSum(), new AuditSum(), new AuditSum() };
                var totals = new double[7, 8];
                // THE REAL CANOPY (owner 12-14: "Yes download tree map data"; the coordinator's download, never in the repo):
                // USDA Forest Service NLCD 2021 Tree Canopy Cover on a lat / lon grid of about 27 m. PSX_WOODS_REAL = its folder.
                // Credit: Tree canopy and land cover data: USDA Forest Service and U.S. Geological Survey (MRLC).
                bool real = WdRealLoad(System.Environment.GetEnvironmentVariable("PSX_WOODS_REAL"), log);
                // [mode, group: 0 freeways, 1 expressway and arterials, 2 neighbourhood streets, 3 all] x (blocks, game, real, diff, |diff|, within 15)
                var realTot = new double[7, 4, 6];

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
                        // ---- the edge's parts: how many, how tall as drawn ----
                        {
                            var hSkirt = new List<float>(); var hRow = new List<float>(); var hCard = new List<float>();
                            foreach (long key in mt.FittedKeys)
                            {
                                var plants = mt.PlantsOf(key); var fr = mt.FrameOf(key);
                                if (plants == null || fr == null) continue;
                                for (int i = 0; i < fr.trees.Count; i++)
                                {
                                    var t = fr.trees[i];
                                    if (CityTrees.IsCard(t)) { hCard.Add(t.h); continue; }
                                    if (i >= plants.Count) continue;
                                    float hh = kit.variants[plants[i].variant].height * plants[i].scale;
                                    if (t.stem == CityTrees.StemSkirt) hSkirt.Add(hh); else if (t.stem == CityTrees.StemWallRow) hRow.Add(hh);
                                }
                            }
                            string Q3(List<float> l) { if (l.Count == 0) return "none"; l.Sort(); return $"{l.Count}: {l[l.Count / 10]:0.0} / {l[l.Count / 2]:0.0} / {l[l.Count * 9 / 10]:0.0} m (p10 / p50 / p90)"; }
                            var ec = CityTrees.EdgeCount;
                            log.Append($"     EDGE PARTS {tag}: skirt models {Q3(hSkirt)}; tall-row models {Q3(hRow)}; backdrop cards {Q3(hCard)} ({mt.BackdropTrees} standing as cards and {mt.PineCardTrees} as wall pine cards{(mt.WallAtlasOn ? " with the owned pine's picture" : "")}, {mt.BrushBushes} brush bushes; planted: skirt {ec[0]}, tall {ec[1]}, backdrop rows {ec[2]}, street row {ec[3]}, deep-wood or over-cap trees made cards {ec[4]})\n");
                            System.Array.Clear(ec, 0, ec.Length);
                        }
                        if (extras.Contains("signs")) WdSigns(mt, map, kit, tag, log);
                        if (pl.shot && !noShots)
                        {
                            if (car != null) car.TeleportTo(eye - fwd * 3f - Vector3.up * 0.8f, Quaternion.LookRotation(fwd));
                            void Light(int hour, int dress)
                            {
                                RaceHandoff.CalendarDay = 0;
                                TimeOfDay.Apply(hour, sun);
                                var globals = Object.FindAnyObjectByType<PSXGlobals>();
                                if (globals != null) globals.Apply();
                                var hd = TimeOfDay.At(hour);
                                NightGlow.PreviewAll(hd.lightsOn);
                                foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(hd.lightsOn);
                                SetDress(dressing, world, dress);
                                mt.Flush();   // (the backdrop cards take the dress)
                                CarLights.PushGlobals();
                                cam.transform.SetPositionAndRotation(eye, rot);
                                SunShadows.RenderFor(cam);
                                MeshForest.MeshTreesOn = true; mt.Forest.DrawNow(cam);
                            }
                            Light(TimeOfDay.Noon, (int)Season.Summer);
                            PSXScreenshotTool.ShotAs(cam, $"woods/{pl.id}_{tag}", eye, rot);
                            shots++;
                            // THE MEASURE THAT COUNTS (round 2): from this seat, what fills the band where the wood stands
                            WdBandMeasure(cam, mt, world, map, e, s, eye, fwd, rot, pl.id, tag, log, bandCsv);
                            // NOTHING HIDDEN (round 3): every guide sign face looked at from 150 m and from 60 m, with and without the trees
                            if (extras.Contains("signlook")) { WdSignLook(cam, mt, world, kit, pl.id, tag, dir, log); cam.transform.SetPositionAndRotation(eye, rot); SunShadows.RenderFor(cam); MeshForest.MeshTreesOn = true; mt.Forest.DrawNow(cam); }
                            if (pl.cost && !extras.Contains("nocost")) Cost(cam, mt, pl.id + " " + tag, eye, rot, log);
                            // THE PINE'S LIGHT MATCH (round 3)
                            if (extras.Contains("lightmatch") && mode == 6 && pl.kind == 0 && pl.cost)
                            {
                                WdLightMatch(cam, mt, world, map, e, s, eye, fwd, rot, pl.id, tag, Light, log);
                                // (round 4) THE SWEEP: PSX_WOODS_LMSWEEP="sat,gain,r,g,b/sat,gain,r,g,b/..." - the lit pine card's
                                // look set to each in turn and the match read again (the default look put back after)
                                var sweep = System.Environment.GetEnvironmentVariable("PSX_WOODS_LMSWEEP");
                                if (!string.IsNullOrEmpty(sweep))
                                {
                                    float sat0 = CityMeshTrees.PineCardSat, gain0 = CityMeshTrees.PineCardGain; var tint0 = CityMeshTrees.PineCardTint; var light0 = CityMeshTrees.PineCardLight; float depth0 = CityMeshTrees.PineCardDepth;
                                    int si = 0;
                                    foreach (var part in sweep.Split('/'))
                                    {
                                        var q = part.Split(',');
                                        var f = new float[8];
                                        bool ok = q.Length == 5 || q.Length == 7 || q.Length == 8;
                                        f[7] = depth0;
                                        f[5] = light0.x; f[6] = light0.y;
                                        for (int k = 0; ok && k < q.Length; k++) ok = float.TryParse(q[k], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f[k]);
                                        if (!ok) continue;
                                        si++;
                                        CityMeshTrees.PineCardSat = f[0]; CityMeshTrees.PineCardGain = f[1]; CityMeshTrees.PineCardTint = new Color(f[2], f[3], f[4], 1f); CityMeshTrees.PineCardLight = new Vector2(f[5], f[6]); CityMeshTrees.PineCardDepth = f[7];
                                        mt.RetunePineCards();
                                        log.Append($"     SWEEP {si}: saturation {f[0]:0.00}, gain {f[1]:0.00}, tint {f[2]:0.00} {f[3]:0.00} {f[4]:0.00}, night normal {f[5]:0.00} {f[6]:0.00}, depth {f[7]:0.00}\n");
                                        WdLightMatch(cam, mt, world, map, e, s, eye, fwd, rot, pl.id, tag + "_s" + si, Light, log);
                                    }
                                    CityMeshTrees.PineCardSat = sat0; CityMeshTrees.PineCardGain = gain0; CityMeshTrees.PineCardTint = tint0; CityMeshTrees.PineCardLight = light0; CityMeshTrees.PineCardDepth = depth0;
                                    mt.RetunePineCards();
                                }
                            }
                            // fall, winter and night cells (the round 2 setting at a freeway place)
                            if (extras.Contains("seasons") && mode >= 2 && pl.kind == 0 && pl.cost)
                            {
                                Light(TimeOfDay.Noon, (int)Season.Fall); PSXScreenshotTool.ShotAs(cam, $"woods/{pl.id}_{tag}_fall", eye, rot);
                                Light(TimeOfDay.Noon, (int)Season.Winter); PSXScreenshotTool.ShotAs(cam, $"woods/{pl.id}_{tag}_winter", eye, rot);
                                Light(TimeOfDay.Night, (int)Season.Summer); PSXScreenshotTool.ShotAs(cam, $"woods/{pl.id}_{tag}_night", eye, rot);
                                shots += 3;
                                Light(TimeOfDay.Noon, (int)Season.Summer);
                            }
                        }
                        // ---- THE COST, OLD AGAINST THIS SETTING: two standing forests over this city (the old planting's
                        // plants in a twin pool of the old slot size, this planting's in the live one), swapped ABBA ----
                        if (pl.cost && mode == 0)
                        {
                            oldPlants.Clear();
                            foreach (long key in mt.FittedKeys) { var pls = mt.PlantsOf(key); if (pls != null) oldPlants[key] = new List<MeshForest.PoolPlant>(pls); }
                        }
                        else if (pl.cost && oldPlants.Count > 0 && !extras.Contains("nocost"))
                        {
                            var twin = mt.TwinForestOf(oldPlants, 480);
                            if (twin != null)
                            {
                                var a = twin; var b = mt.Forest;
                                // (the backdrop cards are this planting's alone: hidden while the old planting's forest is timed)
                                var backs = new List<MeshRenderer>();
                                foreach (var r in world.GetComponentsInChildren<MeshRenderer>(true)) if (r.gameObject.name == CityMeshTrees.BackdropName || r.gameObject.name == CityMeshTrees.PinesName || r.gameObject.name == CityMeshTrees.BrushName) backs.Add(r);
                                System.Func<int, MeshForest> setMode = m => { a.gameObject.SetActive(m == 0); b.gameObject.SetActive(m == 1); foreach (var r in backs) r.forceRenderingOff = m == 0; return m == 0 ? a : b; };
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
                                    foreach (var r in backs) if (r != null) r.forceRenderingOff = false;
                                    MeshForest.MeshTreesOn = true;
                                }
                            }
                        }
                        // THE DRIVE (rounds 2 and 3): the same road driven 2 km - frames 50 m apart ("seq"), the band every 200 m
                        // ("drive"). LAST in a setting: it stands more tiles, which the cost and the audits above must not see.
                        if (pl.shot && !noShots)
                        {
                            bool seqHere = extras.Contains("seq") && mode == WdEnvI("PSX_WOODS_SEQMODE", 2) && pl.id == "i485w";
                            bool driveHere = extras.Contains("drive") && pl.kind == 0 && e.cls >= 5;
                            if (seqHere || driveHere)
                                shots += WdSequence(cam, mt, world, map, e, s, eye - new Vector3(p0.x, 0f, p0.y) - Vector3.up * e.YAt(s), tag, log, pl.id, seqHere, driveHere, bandCsv);
                        }
                    }
                    // (a crash later in the run loses nothing measured so far)
                    File.WriteAllText(Path.Combine(dir, "woods_log.txt"), log.ToString() + "(RUN NOT FINISHED)\n");
                    File.WriteAllText(Path.Combine(dir, "woods_band.csv"), bandCsv.ToString());
                }
                WdSet(0);
                world.DropAll(); mt.Flush();

                File.WriteAllText(Path.Combine(dir, "woods_band.csv"), bandCsv.ToString());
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

        // ------------------------------------------------------------------
        //  THE DRIVER'S-SEAT MEASURE (round 2; the coordinator: "the owner judges
        //  from the road"). The band where the wood stands: on each side, the
        //  vertical strip over the wood's ground line (the road's edge + its clear
        //  zone + 2 m; across a one-way road's median: the far carriageway's own),
        //  30 to 150 m ahead, from the ground to 12 m. Each sample of it is looked
        //  up in the frame the seat sees: a TREE pixel (the frame differs from the
        //  same frame rendered with no tree) that is leaf-coloured is FOLIAGE, any
        //  other tree pixel TRUNK (bark, twigs); a pixel with no tree in it is SKY
        //  (bright and blue) or GROUND (lawn, road, a building, anything else).
        //  His photos are close to 100 % foliage there. Noon, summer.
        // ------------------------------------------------------------------
        /// <summary>Foliage share right and left (-1: off the frame) and the survey's mean canopy behind each line.</summary>
        static (float fr, float fl, float cr, float cl) WdBandMeasure(Camera cam, CityMeshTrees mt, CityWorld world, CityMap map, CityMap.Edge e, float s, Vector3 eye, Vector3 fwd, Quaternion rot,
                                  string place, string tag, StringBuilder log, StringBuilder csv, bool quiet = false)
        {
            (float fr, float fl, float cr, float cl) res = (-1f, -1f, 0f, 0f);
            const int W = 1920, H = 1080;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            var keepTarget = cam.targetTexture;
            var hidden = new List<Renderer>();
            try
            {
                cam.targetTexture = rt;
                cam.transform.SetPositionAndRotation(eye, rot);
                Color32[] Frame() { cam.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = null; return tex.GetPixels32(); }
                MeshForest.MeshTreesOn = true; mt.Forest.DrawNow(cam);
                var F = Frame();
                // (round 4) THE ID PASS in place of the colour split: the same frame drawn with PSX/Lit's class colours
                // (_PSXIdMask 4): a model's leaves green, its bark red, a tree card blue, the understory's and the brush's
                // cards magenta, the lit pine card yellow, every other PSX/Lit surface black
                WdIdSet(mt, true);
                Shader.SetGlobalFloat("_PSXIdMask", 4f);
                MeshForest.MeshTreesOn = true; mt.Forest.DrawNow(cam);
                var B = Frame();
                Shader.SetGlobalFloat("_PSXIdMask", 0f);
                WdIdSet(mt, false);

                var right = Vector3.Cross(Vector3.up, fwd);
                var c0 = e.PointAt(s);
                float lat0 = Vector3.Dot(eye - new Vector3(c0.x, eye.y, c0.y), right);
                LineModel.Extents(e, s, out float eMinus, out float ePlus);
                float hw = Mathf.Max(eMinus, ePlus), clear = RoadsideOccupancy.ClearZoneOf(e);
                float dR = hw + clear + 2f - lat0, dL = hw + clear + 2f + lat0;
                if (e.oneway)
                {
                    // across the median: the farthest carriageway of the road's class within 150 m to the left
                    var c2 = new Vector2(c0.x, c0.y); var l2 = new Vector2(-right.x, -right.z);
                    var segs = new HashSet<int>();
                    map.EdgeSegsInRect(Vector2.Min(c2, c2 + l2 * 150f) - Vector2.one, Vector2.Max(c2, c2 + l2 * 150f) + Vector2.one, segs);
                    float far = -1f; CityMap.Edge fe = null;
                    foreach (int packed in segs)
                    {
                        int ei = packed >> 12, si = packed & 0xFFF;
                        var o = map.edges[ei];
                        if (o == e || o.link || o.tunnel || !o.oneway || o.cls < e.cls || si + 1 >= o.pts.Length) continue;
                        Vector2 a = o.pts[si], b = o.pts[si + 1], d = b - a;
                        float den = l2.x * d.y - l2.y * d.x;
                        if (Mathf.Abs(den) < 1e-5f) continue;
                        float t = ((a.x - c2.x) * d.y - (a.y - c2.y) * d.x) / den, u = ((a.x - c2.x) * l2.y - (a.y - c2.y) * l2.x) / den;
                        if (t > 1f && t <= 150f && u >= 0f && u <= 1f && t > far) { far = t; fe = o; }
                    }
                    if (fe != null) dL = far + fe.width * 0.5f + RoadsideOccupancy.ClearZoneOf(fe) + 2f + lat0;
                }
                var sb = new StringBuilder($"     BAND {place} {tag} (the wood's line {dR:0} m right of the seat, {dL:0} m left; 30-150 m ahead, 0-12 m up):");
                long tf = 0, tt = 0, ts = 0, tg = 0, tn = 0;
                // (round 3) the colour of the trees' pixels in the band, and the samples kept for a hand-marked check
                double cR = 0, cG = 0, cB = 0, cL = 0, cL2 = 0; long cN = 0;
                bool mark = !quiet && System.Environment.GetEnvironmentVariable("PSX_WOODS_MARK") == place + ":" + tag;
                var marks = mark ? new List<(int x, int y, int k)>() : null;
                for (int side = 0; side < 2; side++)
                {
                    long nf = 0, nt = 0, ns = 0, ng = 0, n = 0, nLeaf = 0, nCard = 0, nBrush = 0;
                    float d = side == 0 ? dR : -dL;
                    float can = 0f; int canN = 0;
                    for (float a = 30f; a <= 150f; a += 3f)
                    {
                        var g = eye + fwd * a + right * d;
                        // (the survey's canopy 12 m into the wood behind this point of its line)
                        var gc = g + right * (side == 0 ? 12f : -12f);
                        can += CityCanopy.Fraction(gc.x, gc.z); canN++;
                        float gy = CityMeshes.LatticeAt(map, g.x, g.z);
                        for (float h = 0.5f; h <= 12f; h += 0.5f)
                        {
                            var v = cam.WorldToViewportPoint(new Vector3(g.x, gy + h, g.z));
                            if (v.z <= 0f || v.x < 0f || v.y < 0f || v.x >= 1f || v.y >= 1f) continue;
                            int i = (int)(v.y * H) * W + (int)(v.x * W);
                            Color32 f = F[i], b = B[i];
                            n++;
                            // (round 4) BY ID: 0 a model's leaves, 1 a model's bark (trunk and limbs), 4 a tree card, 5 a brush or
                            // understory card, 6 the lit pine card; every other pixel is no tree: sky by its colour, else ground
                            // (an id colour is pure: every channel full or empty - a dim blue dusk sky is not a tree card)
                            bool idOk = (b.r > 200 || b.r < 40) && (b.g > 200 || b.g < 40) && (b.b > 200 || b.b < 40);
                            bool iR = idOk && b.r > 200, iG = idOk && b.g > 200, iB = idOk && b.b > 200;
                            int kind = iG && !iR && !iB ? 0 : iR && !iG && !iB ? 1 : iB && !iR && !iG ? 4 : iR && iB && !iG ? 5 : iR && iG && !iB ? 6 : -1;
                            if (kind >= 0)
                            {
                                if (kind == 1) nt++; else nf++;
                                if (kind == 0) nLeaf++; else if (kind == 4 || kind == 6) nCard++; else if (kind == 5) nBrush++;
                                float lum = 0.299f * f.r + 0.587f * f.g + 0.114f * f.b;
                                cR += f.r; cG += f.g; cB += f.b; cL += lum; cL2 += lum * lum; cN++;
                            }
                            else if (f.b >= f.g && f.b >= f.r * 0.95f && f.r + f.g + f.b > 300) { ns++; kind = 2; }
                            else { ng++; kind = 3; }
                            marks?.Add(((int)(v.x * W), (int)(v.y * H), kind));
                        }
                    }
                    if (side == 0) res.cr = canN > 0 ? can / canN : 0f; else res.cl = canN > 0 ? can / canN : 0f;
                    if (n == 0) { sb.Append($" {(side == 0 ? "RIGHT" : "LEFT")} off the frame;"); continue; }
                    if (side == 0) res.fr = 100f * nf / n; else res.fl = 100f * nf / n;
                    sb.Append($" {(side == 0 ? "RIGHT" : "LEFT")} foliage {100.0 * nf / n:0.0} % (models' leaves {100.0 * nLeaf / n:0.0}, tree cards {100.0 * nCard / n:0.0}, brush {100.0 * nBrush / n:0.0}), trunk {100.0 * nt / n:0.0} %, sky {100.0 * ns / n:0.0} %, ground or other {100.0 * ng / n:0.0} % ({n} samples);");
                    csv.Append($"{place},{tag},{(side == 0 ? "right" : "left")},{n},{(100.0 * nf / n).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)},{(100.0 * nt / n).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)},{(100.0 * ns / n).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)},{(100.0 * ng / n).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}\n");
                    tf += nf; tt += nt; ts += ns; tg += ng; tn += n;
                }
                if (tn > 0) sb.Append($" BOTH foliage {100.0 * tf / tn:0.0} %");
                sb.Append($" [survey canopy behind the line: right {res.cr * 100f:0} %, left {res.cl * 100f:0} %]");
                if (cN > 0)
                {
                    double ml = cL / cN;
                    sb.Append($" [the trees' pixels: mean colour {cR / cN:0} {cG / cN:0} {cB / cN:0}, luma {ml:0.0} +- {System.Math.Sqrt(System.Math.Max(0.0, cL2 / cN - ml * ml)):0.0} of 255]");
                }
                if (!quiet) log.Append(sb).Append('\n');
                // THE HAND-MARKED CHECK (PSX_WOODS_MARK=place:tag): forty of the band's samples, each a 41 x 41 crop of the frame
                // round its pixel (four ticks point at it), numbered; what the colour test called each is in the log, not in the
                // picture, so a person can name them first
                if (marks != null && marks.Count >= 40)
                {
                    string mdir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "woods");
                    const int R = 20, S = 2 * R + 1;
                    var crop = new Texture2D(S, S, TextureFormat.RGB24, false);
                    var cpx = new Color32[S * S];
                    var ms = new StringBuilder($"     MARK {place} {tag} (0 foliage, 1 trunk, 2 sky, 3 ground or other; crops woods/mark_{place}_{tag}_NN.png):");
                    int step = marks.Count / 40;
                    for (int j = 0; j < 40; j++)
                    {
                        var m = marks[j * step + step / 2];
                        for (int yy = 0; yy < S; yy++)
                            for (int xx = 0; xx < S; xx++)
                            {
                                int sx = Mathf.Clamp(m.x + xx - R, 0, W - 1), sy = Mathf.Clamp(m.y + yy - R, 0, H - 1);
                                var c = F[sy * W + sx]; c.a = 255;
                                int dx = Mathf.Abs(xx - R), dy = Mathf.Abs(yy - R);
                                if ((dx == 0 && dy >= 5 && dy <= 8) || (dy == 0 && dx >= 5 && dx <= 8)) c = new Color32(255, 0, 255, 255);
                                cpx[yy * S + xx] = c;
                            }
                        crop.SetPixels32(cpx); crop.Apply();
                        File.WriteAllBytes(Path.Combine(mdir, $"mark_{place}_{tag}_{j:00}.png"), crop.EncodeToPNG());
                        ms.Append($" {j}:{m.k}");
                    }
                    Object.DestroyImmediate(crop);
                    log.Append(ms).Append('\n');
                }
            }
            finally
            {
                foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
                MeshForest.MeshTreesOn = true;
                cam.targetTexture = keepTarget;
                mt.Forest.DrawNow(cam);
                Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            }
            return res;
        }


        // ------------------------------------------------------------------
        //  THE ID PASS (round 4): PSX/Lit's class colour per material (_PSXIdCol,
        //  drawn under _PSXIdMask 4). Green a model's leaves (every dress's leaf
        //  material of the kit, its twigs in winter), red its bark, blue a tree
        //  card (the city's card material, the kit's far cards), magenta the
        //  understory's material (the brush wears it), yellow the lit pine card.
        //  By the kit's own lists, and by name for the copies the game makes.
        // ------------------------------------------------------------------
        static readonly int WdIdColId = Shader.PropertyToID("_PSXIdCol");
        static void WdIdSet(CityMeshTrees mt, bool on)
        {
            var kit = CityTreeKit.Get(); var ck = CityKit.Get();
            // 1 leaf, 2 bark, 3 card, 4 brush. A name asked for twice: BARK wins over leaf (a variant's leaf submesh holds its
            // bark as a placeholder - the dress's leaf material is what is drawn there), a tree's part wins over a card.
            var cls = new Dictionary<string, int>();
            int Rank(int c) => c == 2 ? 0 : c == 1 ? 1 : c == 3 ? 2 : 3;
            void Name(Material m, int c) { if (m != null && (!cls.TryGetValue(m.name, out int had) || Rank(c) < Rank(had))) cls[m.name] = c; }
            if (mt != null && mt.Forest != null && mt.Forest.leafByDress != null) foreach (var m in mt.Forest.leafByDress) Name(m, 1);
            if (kit != null && kit.variants != null)
                foreach (var v in kit.variants)
                {
                    if (v == null) continue;
                    if (v.leafDress != null) foreach (var m in v.leafDress) Name(m, 1);
                    if (v.mats != null) for (int s = 0; s < v.mats.Length; s++) Name(v.mats[s], v.leafSub != null && s < v.leafSub.Length && v.leafSub[s] ? 1 : 2);
                    if (v.matchDress != null) foreach (var m in v.matchDress) Name(m, 3);
                    if (v.impostorDress != null) foreach (var m in v.impostorDress) Name(m, 3);
                }
            if (ck != null)
            {
                if (ck.trees != null) foreach (var m in ck.trees) Name(m, 3);
                if (ck.understory != null) foreach (var m in ck.understory) Name(m, 4);
            }
            var keys = new List<string>(cls.Keys);
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || m.shader == null || m.shader.name != "PSX/Lit") continue;   // (_PSXIdCol is a plain uniform: no HasProperty)
                int c = 0;
                if (on)
                {
                    string n = m.name;
                    if (n.EndsWith("(wall pines)")) c = 5;
                    // (a copy the game made - "<name>_fade", "<name> (tree match)": the LONGEST of the kit's names it begins with)
                    else if (!cls.TryGetValue(n, out c)) { c = 0; int best = 0; foreach (var k in keys) if (k.Length > best && n.StartsWith(k)) { best = k.Length; c = cls[k]; } }
                }
                m.SetVector(WdIdColId, c == 1 ? new Vector4(0, 1, 0, 1) : c == 2 ? new Vector4(1, 0, 0, 1) : c == 3 ? new Vector4(0, 0, 1, 1) : c == 4 ? new Vector4(1, 0, 1, 1) : c == 5 ? new Vector4(1, 1, 0, 1) : Vector4.zero);
            }
        }

        // ------------------------------------------------------------------
        //  THE PINE'S LIGHT MATCH (rounds 3 and 4): from the seat, the wall's lit
        //  pine cards against the leaves of the broadleaf MODELS beside them, in
        //  one frame, at noon, at dusk and at night. Which pixel is which: the
        //  id pass (yellow the pine card, green a model's leaves), over the right
        //  half of the frame above the road. Of each: the mean colour, the luma's
        //  mean, lit third and shaded third, the saturation, the blue; and each of
        //  the pine's as a share of the models' (the gate: within 15 %).
        // ------------------------------------------------------------------
        static void WdLightMatch(Camera cam, CityMeshTrees mt, CityWorld world, CityMap map, CityMap.Edge e, float s, Vector3 eye, Vector3 fwd, Quaternion rot,
                                 string place, string tag, System.Action<int, int> light, StringBuilder log)
        {
            const int W = 1920, H = 1080;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            var keepTarget = cam.targetTexture;
            try
            {
                // the wood's line on the right of the seat (as the band works it out)
                var right = Vector3.Cross(Vector3.up, fwd);
                var c0 = e.PointAt(s);
                float lat0 = Vector3.Dot(eye - new Vector3(c0.x, eye.y, c0.y), right);
                LineModel.Extents(e, s, out float eMinus, out float ePlus);
                float dR = Mathf.Max(eMinus, ePlus) + RoadsideOccupancy.ClearZoneOf(e) + 2f - lat0;
                var names = new[] { "noon", "dusk", "night" };
                var hours = new[] { TimeOfDay.Noon, TimeOfDay.Dusk, TimeOfDay.Night };
                var barkPix = new HashSet<int>();
                for (int ti = 0; ti < 3; ti++)
                {
                    cam.targetTexture = keepTarget;
                    light(hours[ti], (int)Season.Summer);
                    PSXScreenshotTool.ShotAs(cam, $"woods/{place}_{tag}_lm_{names[ti]}", eye, rot);
                    cam.targetTexture = rt;
                    cam.transform.SetPositionAndRotation(eye, rot);
                    Color32[] Frame() { cam.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = null; return tex.GetPixels32(); }
                    MeshForest.MeshTreesOn = true; mt.Forest.DrawNow(cam);
                    var A = Frame();
                    WdIdSet(mt, true);
                    Shader.SetGlobalFloat("_PSXIdMask", 4f);
                    mt.Forest.DrawNow(cam);
                    var I = Frame();
                    Shader.SetGlobalFloat("_PSXIdMask", 0f);
                    WdIdSet(mt, false);
                    mt.Forest.DrawNow(cam);

                    var pine = new List<Color32>(); var leaf = new List<Color32>(); var card = new List<Color32>();
                    // BESIDE THEM: the upper wall alone - 10 to 24 m over the wood's ground, on the tall row's line and the
                    // backdrop rows' lines behind it, 30 to 150 m ahead on the right - where the pines' crowns and the
                    // tall row's crowns stand in the same light (not the skirt and the lamp-lit foot of the wall)
                    var seen = new HashSet<int>();
                    for (float back = 2f; back <= 14f; back += 4f)
                        for (float a = 30f; a <= 150f; a += 1.5f)
                        {
                            var g = eye + fwd * a + right * (dR + back);
                            float gy = CityMeshes.LatticeAt(map, g.x, g.z);
                            for (float h = 10f; h <= 24f; h += 0.4f)
                            {
                                var v = cam.WorldToViewportPoint(new Vector3(g.x, gy + h, g.z));
                                if (v.z <= 0f || v.x < 0f || v.y < 0f || v.x >= 1f || v.y >= 1f) continue;
                                int i = (int)(v.y * H) * W + (int)(v.x * W);
                                if (!seen.Add(i)) continue;
                                var d = I[i];
                                bool idOk = (d.r > 200 || d.r < 40) && (d.g > 200 || d.g < 40) && (d.b > 200 || d.b < 40);
                                bool iR = idOk && d.r > 200, iG = idOk && d.g > 200, iB = idOk && d.b > 200;
                                // (the pine card's NEEDLES against the models' LEAVES: its bark - redder than green in the NOON frame, the same
                                // pixels left out at dusk and at night, when the lamps redden everything - is not foliage; a model's bark has its own id)
                                if (iR && iG && !iB) { if (ti == 0 && A[i].r > A[i].g) barkPix.Add(i); if (!barkPix.Contains(i)) pine.Add(A[i]); }
                                else if (iG && !iR && !iB) leaf.Add(A[i]);
                                else if (iB && !iR && !iG) card.Add(A[i]);
                            }
                        }
                    double[] Stat(List<Color32> l, out string text)
                    {
                        if (l.Count < 50) { text = $"{l.Count} pixels (too few)"; return null; }
                        double r = 0, g = 0, b = 0, sat = 0; var lum = new List<float>(l.Count);
                        foreach (var c in l)
                        {
                            r += c.r; g += c.g; b += c.b;
                            int mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), mn = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
                            sat += mx > 0 ? (mx - mn) / (double)mx : 0;
                            lum.Add(0.299f * c.r + 0.587f * c.g + 0.114f * c.b);
                        }
                        lum.Sort();
                        int third = Mathf.Max(1, lum.Count / 3);
                        double lo = 0, hi = 0, all = 0;
                        for (int k = 0; k < lum.Count; k++) { all += lum[k]; if (k < third) lo += lum[k]; if (k >= lum.Count - third) hi += lum[k]; }
                        var v = new[] { hi / third, lo / third, sat / l.Count, b / l.Count, all / lum.Count };
                        text = $"{l.Count} pixels, mean colour {r / l.Count:0} {g / l.Count:0} {b / l.Count:0}, luma {v[4]:0.0} (lit third {v[0]:0.0}, shaded third {v[1]:0.0}), saturation {v[2]:0.00}, blue {v[3]:0.0}";
                        return v;
                    }
                    var sp = Stat(pine, out string tp); var sl = Stat(leaf, out string tl); var sc = Stat(card, out string tc);
                    string gate = "";
                    if (sp != null && sl != null)
                    {
                        var nm = new[] { "lit third", "shaded third", "saturation", "blue" };
                        bool pass = true; var gs = new StringBuilder();
                        for (int k = 0; k < 4; k++)
                        {
                            double ratio = sl[k] > 1e-6 ? sp[k] / sl[k] : 0;
                            bool ok = ratio >= 0.85 && ratio <= 1.15;
                            pass &= ok;
                            gs.Append($" {nm[k]} x{ratio:0.00}{(ok ? "" : " OUT")};");
                        }
                        gate = $" | THE PINE'S AS A SHARE OF THE MODELS':{gs} {(pass ? "WITHIN 15 %" : "NOT WITHIN 15 %")}";
                    }
                    // (for the reading, not the gate) against the CITY'S OWN CARDS in the same rows - the same distance from the road's lamps
                    string vsCards = "";
                    if (sp != null && sc != null)
                    {
                        var nm2 = new[] { "lit third", "shaded third", "saturation", "blue" };
                        var cs = new StringBuilder();
                        for (int k = 0; k < 4; k++) cs.Append($" {nm2[k]} x{(sc[k] > 1e-6 ? sp[k] / sc[k] : 0):0.00};");
                        vsCards = $" | THE PINE'S AS A SHARE OF THE CITY CARDS':{cs}";
                    }
                    log.Append($"     LIGHT MATCH {place} {tag} {names[ti]}: PINE CARDS {tp} | BROADLEAF MODELS' LEAVES {tl} | THE CITY'S OWN CARDS IN THE SAME ROWS {tc}{gate}{vsCards}\n");
                }
            }
            finally
            {
                Shader.SetGlobalFloat("_PSXIdMask", 0f);
                MeshForest.MeshTreesOn = true;
                cam.targetTexture = keepTarget;
                light(TimeOfDay.Noon, (int)Season.Summer);
                Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            }
        }

        // ------------------------------------------------------------------
        //  NOTHING HIDDEN THAT MUST BE SEEN (round 2, E): every sign face's line
        //  from the driver it was turned to (CitySigns.Face.viewer), and every
        //  signal head's line from 70 m up its approach, against every drawn
        //  tree's crown (a model's own radius at that height; a card's); and the
        //  trees whose low crown reaches a junction's sight triangle on the mask.
        // ------------------------------------------------------------------
        static void WdSigns(CityMeshTrees mt, CityMap map, CityTreeKit kit, string tag, StringBuilder log)
        {
            var feet = new List<Vector3>(); var hs = new List<float>(); var vars = new List<int>(); var scs = new List<float>(); var ws = new List<float>();
            var stems = new List<float>();
            var grid = new Dictionary<long, List<int>>();
            int sightTrees = 0;
            foreach (long key in mt.FittedKeys)
            {
                var plants = mt.PlantsOf(key); var fr = mt.FrameOf(key);
                if (plants == null || fr == null) continue;
                for (int i = 0; i < fr.trees.Count; i++)
                {
                    var t = fr.trees[i];
                    bool card = CityTrees.IsCard(t);
                    if (!card && i >= plants.Count) continue;
                    Vector3 foot = card ? t.foot : plants[i].pos;
                    float hh = card ? t.h : kit.variants[plants[i].variant].height * plants[i].scale;
                    int idx = feet.Count;
                    feet.Add(foot); hs.Add(hh); vars.Add(card ? -1 : plants[i].variant); scs.Add(card ? 1f : plants[i].scale); ws.Add(t.w); stems.Add(t.stem);
                    long gk = WdKey(new Vector2(foot.x, foot.z), 16f);
                    if (!grid.TryGetValue(gk, out var l)) grid[gk] = l = new List<int>();
                    l.Add(idx);
                    // its low crown (at 1.2 m) against the mask's sight triangles
                    if (fr.occ != null)
                    {
                        float rl = card ? t.w * 0.3f : kit.CrownR(plants[i].variant, Mathf.Clamp((int)(1.2f / Mathf.Max(hh, 1f) * CityTreeKit.Bands), 0, CityTreeKit.Bands - 1)) * plants[i].scale;
                        bool hit = false;
                        for (float dz = -rl; dz <= rl && !hit; dz += 2f)
                            for (float dx = -rl; dx <= rl && !hit; dx += 2f)
                                if (dx * dx + dz * dz <= rl * rl && (fr.occ.At(new Vector2(foot.x + dx, foot.z + dz)) & RoadsideOccupancy.Sight) != 0) hit = true;
                        if (hit) sightTrees++;
                    }
                }
            }
            bool Blocked(Vector3 a, Vector3 b) => BlockedBy(a, b) >= 0;
            int BlockedBy(Vector3 a, Vector3 b)
            {
                var ab = b - a; float abLen = ab.magnitude; var abDir = abLen > 0.01f ? ab / abLen : Vector3.forward;
                for (int k = 1; k <= 13; k++)
                {
                    var q = Vector3.Lerp(a, b, k / 15f);
                    int gx = Mathf.FloorToInt(q.x / 16f), gz = Mathf.FloorToInt(q.z / 16f);
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (!grid.TryGetValue(((long)(gx + dx) << 32) ^ (uint)(gz + dz), out var l)) continue;
                            foreach (int i in l)
                            {
                                float up = q.y - feet[i].y;
                                if (up < 0f || up > hs[i]) continue;
                                // (a tree standing behind the face, or beside it within 2 m of its plane, hides nothing)
                                if (Vector3.Dot(feet[i] - a, abDir) > abLen - 2f) continue;
                                float r = vars[i] < 0 ? (up > hs[i] * 0.12f ? ws[i] * 0.42f : 0.3f)
                                                      : kit.CrownR(vars[i], Mathf.Clamp((int)(up / Mathf.Max(hs[i], 1f) * CityTreeKit.Bands), 0, CityTreeKit.Bands - 1)) * scs[i];
                                float ddx = q.x - feet[i].x, ddz = q.z - feet[i].z;
                                if (ddx * ddx + ddz * ddz < r * r) return i;
                            }
                        }
                }
                return -1;
            }
            int guide = 0, guideHid = 0, other = 0, otherHid = 0, heads = 0, headsHid = 0;
            foreach (long key in mt.FittedKeys)
            {
                var fr = mt.FrameOf(key);
                if (fr == null) continue;
                if (fr.signs != null)
                    foreach (var f in fr.signs.faces)
                    {
                        bool g = f.kind == CitySigns.Kind.Gantry || f.kind == CitySigns.Kind.Guide || f.kind == CitySigns.Kind.Bridge;
                        bool hid = Blocked(f.viewer, f.centre);
                        if (g) { guide++; if (hid) guideHid++; } else { other++; if (hid) otherHid++; }
                    }
                if (fr.signals != null)
                    foreach (var h in fr.signals.heads)
                    {
                        var from = h.pos + new Vector3(h.face.x, 0f, h.face.y) * 70f - Vector3.up * 4.2f;
                        heads++; if (Blocked(from, h.pos)) headsHid++;
                    }
            }
            log.Append($"     SEEN {tag}: guide / exit / bridge sign faces with a tree on the driver's line {guideHid} of {guide}; billboard and pole sign faces {otherHid} of {other}; signal heads from 70 m {headsHid} of {heads}; trees whose low crown reaches a junction's sight triangle {sightTrees} (of {feet.Count} trees)\n");
            // (round 3) which tree it is, face by face (the faces numbered as WdSignLook numbers them)
            var gl = WdGuideFaces(mt); var det = new StringBuilder();
            for (int i = 0; i < gl.Count; i++)
            {
                int by = BlockedBy(gl[i].viewer, gl[i].centre);
                if (by < 0) continue;
                float st = stems[by];
                string part = st == CityTrees.StemSkirt ? "skirt tree" : st == CityTrees.StemWallRow ? "tall-row tree" : st == CityTrees.StemBackRow ? "backdrop-row card" : st == CityTrees.StemCard ? "deep-wood card" : "ordinary tree";
                var c2 = new Vector2(gl[i].centre.x, gl[i].centre.z); var v2 = new Vector2(gl[i].viewer.x, gl[i].viewer.z); var p2 = new Vector2(feet[by].x, feet[by].z);
                float along = Vector2.Dot(p2 - c2, (v2 - c2).normalized);
                bool same = Mathf.FloorToInt(p2.x / CityMeshes.TileSize) == Mathf.FloorToInt(c2.x / CityMeshes.TileSize) && Mathf.FloorToInt(p2.y / CityMeshes.TileSize) == Mathf.FloorToInt(c2.y / CityMeshes.TileSize);
                det.Append($" #{i} {gl[i].kind}: a {part} {hs[by]:0} m tall, {along:0} m before the face{(same ? "" : ", in ANOTHER tile than the sign")};");
            }
            log.Append($"     SEEN detail {tag} ({gl.Count} guide faces):{(det.Length == 0 ? " none" : det.ToString())}\n");
        }

        static long WdFaceKey(in CitySigns.Face f) => ((long)(Mathf.RoundToInt(f.centre.x * 2f) & 0xFFFFF) << 40) ^ ((long)(Mathf.RoundToInt(f.centre.z * 2f) & 0xFFFFF) << 20) ^ (long)(Mathf.RoundToInt(f.centre.y * 2f) & 0xFFFFF);
        /// <summary>The standing tiles' guide, exit and bridge sign faces, each once, in one order for every setting.</summary>
        static List<CitySigns.Face> WdGuideFaces(CityMeshTrees mt)
        {
            var faces = new List<CitySigns.Face>(); var seen = new HashSet<long>();
            foreach (long key in mt.FittedKeys)
            {
                var fr = mt.FrameOf(key);
                if (fr == null || fr.signs == null) continue;
                foreach (var f in fr.signs.faces)
                    if ((f.kind == CitySigns.Kind.Gantry || f.kind == CitySigns.Kind.Guide || f.kind == CitySigns.Kind.Bridge) && seen.Add(WdFaceKey(f))) faces.Add(f);
            }
            faces.Sort((a, b) => WdFaceKey(a).CompareTo(WdFaceKey(b)));
            return faces;
        }

        // ------------------------------------------------------------------
        //  NOTHING HIDDEN, LOOKED AT (round 3): every guide, exit and bridge
        //  sign face seen from its driver (150 m up the road) and from 60 m on
        //  the same line, the camera turned to the face: the frame with the
        //  trees and the same frame with none. The share of the face (a 9 x 5
        //  lattice over it) where the two differ is the share a tree covers.
        //  A 480 x 270 crop round the face is saved for each (woods/sign_...).
        // ------------------------------------------------------------------
        static void WdSignLook(Camera cam, CityMeshTrees mt, CityWorld world, CityTreeKit kit, string place, string tag, string dir, StringBuilder log)
        {
            const int W = 1920, H = 1080, CW = 480, CH = 270;
            var faces = WdGuideFaces(mt);
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(CW, CH, TextureFormat.RGB24, false);   // (no alpha: the crops are pictures)
            var keepTarget = cam.targetTexture;
            var treeRs = new List<Renderer>();
            foreach (var r in world.GetComponentsInChildren<MeshRenderer>(true))
                if ((r.gameObject.name == "Trees" || r.gameObject.name == CityMeshTrees.BackdropName || r.gameObject.name == CityMeshTrees.PinesName || r.gameObject.name == CityMeshTrees.BrushName) && !r.forceRenderingOff) treeRs.Add(r);
            var sb = new StringBuilder();
            int n150 = 0, n60 = 0, faces150 = 0, faces60 = 0;
            try
            {
                cam.targetTexture = rt;
                Color32[] Grab()
                {
                    cam.Render(); RenderTexture.active = rt;
                    tex.ReadPixels(new Rect((W - CW) / 2, (H - CH) / 2, CW, CH), 0, 0); tex.Apply(); RenderTexture.active = null;
                    return tex.GetPixels32();
                }
                for (int i = 0; i < faces.Count; i++)
                {
                    var f = faces[i];
                    var back = new Vector3(f.viewer.x - f.centre.x, 0f, f.viewer.z - f.centre.z);
                    float len = back.magnitude;
                    if (len < 5f) continue;
                    back /= len;
                    var right = Vector3.Cross(Vector3.up, f.normal).normalized;
                    sb.Append($" #{i} {f.kind} {f.w:0.0}x{f.h:0.0} m at ({f.centre.x:0},{f.centre.z:0}):");
                    for (int d = 0; d < 2; d++)
                    {
                        float D = d == 0 ? len : 60f;
                        // (from its driver: the very point the face is turned to; from 60 m: on the same line, at the driver's height)
                        var eye = d == 0 ? f.viewer : new Vector3(f.centre.x + back.x * D, f.viewer.y, f.centre.z + back.z * D);
                        var rot = Quaternion.LookRotation(f.centre - eye);
                        cam.transform.SetPositionAndRotation(eye, rot);
                        SunShadows.RenderFor(cam);
                        MeshForest.MeshTreesOn = true; mt.Forest.DrawNow(cam);
                        var F = Grab();
                        File.WriteAllBytes(Path.Combine(dir, $"sign_{place}_{tag}_{i:00}_{(d == 0 ? 150 : 60)}.png"), tex.EncodeToPNG());
                        MeshForest.MeshTreesOn = false; mt.Forest.CardsNow();
                        // (the tiles' own cards show once the forest stops drawing: gathered NOW, so the frame below has no tree in any form)
                        treeRs.Clear();
                        foreach (var r in world.GetComponentsInChildren<MeshRenderer>(true))
                            if ((r.gameObject.name == "Trees" || r.gameObject.name == CityMeshTrees.BackdropName || r.gameObject.name == CityMeshTrees.PinesName || r.gameObject.name == CityMeshTrees.BrushName) && !r.forceRenderingOff) treeRs.Add(r);
                        foreach (var r in treeRs) if (r != null) r.forceRenderingOff = true;
                        var B = Grab();
                        foreach (var r in treeRs) if (r != null) r.forceRenderingOff = false;
                        MeshForest.MeshTreesOn = true;
                        int n = 0, cov = 0;
                        for (int a = 0; a < 9; a++)
                            for (int b = 0; b < 5; b++)
                            {
                                var p = f.centre + right * ((a / 8f - 0.5f) * f.w * 0.9f) + Vector3.up * ((b / 4f - 0.5f) * f.h * 0.9f);
                                var v = cam.WorldToViewportPoint(p);
                                if (v.z <= 0f) continue;
                                int px = (int)(v.x * W) - (W - CW) / 2, py = (int)(v.y * H) - (H - CH) / 2;
                                if (px < 0 || py < 0 || px >= CW || py >= CH) continue;
                                Color32 x = F[py * CW + px], y = B[py * CW + px];
                                n++;
                                if (Mathf.Abs(x.r - y.r) + Mathf.Abs(x.g - y.g) + Mathf.Abs(x.b - y.b) > 18) cov++;
                            }
                        int pc = n > 0 ? Mathf.RoundToInt(100f * cov / n) : -1;
                        sb.Append($" {(d == 0 ? $"{len:0} m" : "60 m")} {pc} %{(d == 0 ? "," : ";")}");
                        if (pc >= 0) { if (d == 0) { n150 += pc; faces150++; } else { n60 += pc; faces60++; } }
                    }
                }
            }
            finally
            {
                foreach (var r in treeRs) if (r != null) r.forceRenderingOff = false;
                MeshForest.MeshTreesOn = true;
                cam.targetTexture = keepTarget;
                Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            }
            log.Append($"     SIGN LOOK {place} {tag} (the share of each guide / exit / bridge face that a tree covers in the frame, from its driver and from 60 m; crops woods/sign_{place}_{tag}_NN_150|60.png):{sb}\n");
            log.Append($"     SIGN LOOK {place} {tag} SUM: {faces.Count} faces; mean cover from the driver {(faces150 > 0 ? (float)n150 / faces150 : 0f):0.0} %, from 60 m {(faces60 > 0 ? (float)n60 / faces60 : 0f):0.0} %\n");
        }

        // ------------------------------------------------------------------
        //  THE POP LOOK (round 2, D): the freeway driven from the place, a frame
        //  every 50 m for 2 km, the ring kept round the car as the game keeps it
        //  (nine by nine tiles). An EDIT-MODE drive: tiles stand at once (no
        //  streaming fade) and CityFar's far trees past the ring are not drawn.
        // ------------------------------------------------------------------
        static int WdSequence(Camera cam, CityMeshTrees mt, CityWorld world, CityMap map, CityMap.Edge e0, float s0, Vector3 seat, string tag, StringBuilder log,
                              string place = "i485w", bool frames = true, bool band = false, StringBuilder csv = null)
        {
            var e = e0; float s = s0, sgn = 1f; int n = 0, stopAt = -1;
            // THE BAND ALONG THE DRIVE: the driver's-seat measure every 200 m, each side, and the survey's canopy behind its line
            var bandSb = new StringBuilder(); int bN = 0, bWood = 0, bWood90 = 0; double bSum = 0, bWoodSum = 0; float bWoodMin = 999f;
            var lodP = new long[4]; var lodT = new long[4];
            var tallyRt = new RenderTexture(640, 360, 24, RenderTextureFormat.ARGB32);
            var sb = new StringBuilder($"     DRIVE {tag} (frames woods/seq_{tag}_NN, 50 m apart; plants drawn HIGH / MID / LOW / FAR by frame):");
            for (int k = 0; k <= 40; k++)
            {
                var p = e.PointAt(s); var t2 = e.TangentAt(s);
                var fwd = new Vector3(t2.x, 0f, t2.y).normalized * sgn;
                var right = Vector3.Cross(Vector3.up, fwd);
                var eye = new Vector3(p.x, e.YAt(s), p.y) + Vector3.up * 1.15f + right * (e.oneway ? Mathf.Max(0f, e.width * 0.5f - 4.5f) : e.width * 0.25f);
                var rot = Quaternion.LookRotation(Quaternion.AngleAxis(8f, Vector3.up) * fwd + Vector3.up * 0.04f);
                world.EnsureRing(eye, 4); mt.Flush();
                cam.transform.SetPositionAndRotation(eye, rot);
                SunShadows.RenderFor(cam);
                MeshForest.MeshTreesOn = true; mt.Forest.DrawNow(cam);
                if (frames)
                {
                    PSXScreenshotTool.ShotAs(cam, $"woods/seq_{tag}_{k:00}", eye, rot);
                    // (the tally's own render goes to a texture: a camera rendered with no target takes the batch editor down)
                    var keepT = cam.targetTexture; cam.targetTexture = tallyRt;
                    mt.Forest.DrawNow(cam, true); cam.Render();
                    cam.targetTexture = keepT;
                    System.Array.Clear(lodP, 0, 4); System.Array.Clear(lodT, 0, 4);
                    mt.Forest.DebugTally(lodP, lodT);
                    sb.Append($" {k * 50}m {lodP[0]}/{lodP[1]}/{lodP[2]}/{lodP[3]};");
                    n++;
                }
                if (band && k % 4 == 0)
                {
                    var rotB = Quaternion.LookRotation(Quaternion.AngleAxis(14f, Vector3.up) * fwd + Vector3.up * 0.04f);
                    var m = WdBandMeasure(cam, mt, world, map, e, s, eye, fwd, rotB, place + "@" + (k * 50) + "m", tag, log, csv ?? new StringBuilder(), true);
                    bandSb.Append($" {k * 50}m R {(m.fr < 0f ? "-" : m.fr.ToString("0"))} ({m.cr * 100f:0}) L {(m.fl < 0f ? "-" : m.fl.ToString("0"))} ({m.cl * 100f:0});");
                    for (int sd = 0; sd < 2; sd++)
                    {
                        float fv = sd == 0 ? m.fr : m.fl, cv = sd == 0 ? m.cr : m.cl;
                        if (fv < 0f) continue;
                        bN++; bSum += fv;
                        if (cv >= CityTrees.WoodsEdgeMin) { bWood++; bWoodSum += fv; bWoodMin = Mathf.Min(bWoodMin, fv); if (fv >= 90f) bWood90++; }
                    }
                }
                // 50 m on: along this edge, then the freeway's next edge (the straightest one leaving its end)
                float left = 50f;
                while (left > 0f)
                {
                    float room = sgn > 0f ? e.length - s : s;
                    if (left <= room) { s += sgn * left; left = 0f; break; }
                    left -= room;
                    int node = sgn > 0f ? e.b : e.a;
                    var head = e.TangentAt(sgn > 0f ? e.length : 0f) * sgn;
                    CityMap.Edge next = null; float best = 60f, nsgn = 1f;
                    foreach (int oi in map.nodeEdges[node])
                    {
                        var o = map.edges[oi];
                        if (o == e || o.cls < 5 || o.link) continue;
                        // (either way round - an edge is drawn as its line was, not always along the traffic - and over a deck or
                        // through a tunnel: round 2's drive stopped 200 m up I-77 at such a node)
                        if (o.a == node) { float ang = Vector2.Angle(head, o.TangentAt(0f)); if (ang < best) { best = ang; next = o; nsgn = 1f; } }
                        if (o.b == node) { float ang = Vector2.Angle(head, -o.TangentAt(o.length)); if (ang < best) { best = ang; next = o; nsgn = -1f; } }
                    }
                    if (next == null) { stopAt = k * 50; k = 99; break; }
                    e = next; sgn = nsgn; s = sgn > 0f ? 0f : e.length;
                }
            }
            Object.DestroyImmediate(tallyRt);
            if (frames) log.Append(sb).Append($" ({n} frames)\n");
            if (band)
                log.Append($"     DRIVE BAND {place} {tag} (2 km, a seat every 200 m; foliage % of the band right R and left L, the survey's canopy % behind the line in brackets):{bandSb}\n")
                   .Append($"     DRIVE BAND {place} {tag} SUM: all {bN} side-seats mean {(bN > 0 ? bSum / bN : 0):0.0} %; the {bWood} where the survey has woods ({CityTrees.WoodsEdgeMin * 100f:0} % or more): mean {(bWood > 0 ? bWoodSum / bWood : 0):0.0} %, lowest {(bWood > 0 ? bWoodMin : 0f):0.0} %, at 90 % or more {bWood90} of {bWood}\n");
            return n;
        }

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
