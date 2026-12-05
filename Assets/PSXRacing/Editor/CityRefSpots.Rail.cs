using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>
        /// (12-05) A BAKED tile's rail mesh beside the same tile built LIVE by this project's code, in numbers.
        ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunRailBake
        ///   PSX_RAILBAKE_FOLDER  a CityTiles folder holding a bake (read only)
        ///   PSX_RAILBAKE_TILES   "tx,tz;tx,tz"      PSX_RAILBAKE_OUT  the report file
        /// </summary>
        public static void RunRailBake()
        {
            int code = 0;
            var log = new StringBuilder($"RAIL BAKE CHECK {System.DateTime.Now:yyyy-MM-dd HH:mm}\n");
            string folder = System.Environment.GetEnvironmentVariable("PSX_RAILBAKE_FOLDER");
            string outFile = System.Environment.GetEnvironmentVariable("PSX_RAILBAKE_OUT") ?? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "rail_bake_check.txt");
            var go = new GameObject("~cityRailBake");
            try
            {
                var map = CityMap.Get();
                PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>();
                world.EnsureRing(new Vector3(0f, 0f, 0f), 0);
                world.DropAll();
                var trims = world.NodeTrims; var bld = world.Buildings;
                CityRail.On = true;
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_RAILBAKE_TILES") ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
                {
                    var f = item.Split(',');
                    int tx = int.Parse(f[0]), tz = int.Parse(f[1]);
                    log.Append($"TILE {tx},{tz}\n BAKED ({folder}):\n");
                    log.Append(CityTileCache.RailSummary(folder, tx, tz));
                    var tm = CityMeshes.Build(map, trims, bld, tx, tz);
                    log.Append(" LIVE (this code, built alone):\n");
                    var v = tm.rail != null ? tm.rail.vertices : null;
                    log.Append(CityTileCache.VertexSummary(v, v != null ? v.Length : 0));
                }
            }
            catch (System.Exception e) { log.Append("EXCEPTION " + e + "\n"); code = 1; }
            finally { Object.DestroyImmediate(go); File.WriteAllText(outFile, log.ToString()); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>
        /// (12-05) EVERY mesh of BAKED tiles beside the same tiles built LIVE by this project's code, in numbers
        /// (CityTileCache.BakeDiff). For a fault seen in the built game that a fresh build does not show.
        ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunBakeDiff
        ///   PSX_BAKEDIFF_FOLDER  a CityTiles folder holding a bake (read only)
        ///   PSX_BAKEDIFF_TILES   "tx,tz;tx,tz"      PSX_BAKEDIFF_OUT  the report file
        /// The live tiles are built in the order given, each alone (a bake builds every tile of the map in order).
        /// </summary>
        public static void RunBakeDiff()
        {
            int code = 0;
            var log = new StringBuilder($"BAKE DIFF {System.DateTime.Now:yyyy-MM-dd HH:mm}\n");
            string folder = System.Environment.GetEnvironmentVariable("PSX_BAKEDIFF_FOLDER");
            string outFile = System.Environment.GetEnvironmentVariable("PSX_BAKEDIFF_OUT") ?? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "bake_diff.txt");
            var go = new GameObject("~cityBakeDiff");
            try
            {
                var map = CityMap.Get();
                PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>();
                world.EnsureRing(new Vector3(0f, 0f, 0f), 0);
                world.DropAll();
                var trims = world.NodeTrims; var bld = world.Buildings;
                log.Append($"baked folder: {folder}\nswitches: decks {(CityMeshes.DecksOn ? "ON" : "OFF")}, rail {(CityRail.On ? "ON" : "OFF")}\n");
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_BAKEDIFF_TILES") ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
                {
                    var f = item.Split(',');
                    int tx = int.Parse(f[0]), tz = int.Parse(f[1]);
                    var tm = CityMeshes.Build(map, trims, bld, tx, tz);
                    log.Append($"TILE {tx},{tz}\n");
                    log.Append(CityTileCache.BakeDiff(folder, tx, tz, tm));
                }
            }
            catch (System.Exception e) { log.Append("EXCEPTION " + e + "\n"); code = 1; }
            finally { Object.DestroyImmediate(go); File.WriteAllText(outFile, log.ToString()); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>
        /// CITY RAIL (12-04): the proof of CityRail in edit mode.
        ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunRail   (no -nographics)
        ///   PSX_RAIL_DIR       output folder (default: the project's Screenshots/City/rail)
        ///   PSX_RAIL_PHASES    any of census,trees,cost,rays,frames,top,light (default all)
        /// census: CityRail.Census, every crossing (kind, game x z, lat lon, road, class), the level-crossing
        ///   nodes no drawn line met, building footprints on a drawn bed, platforms; picks the proof places
        ///   (8 busiest at-grade crossings by road class, 4 roads beside a line for 200 m+, North Tryon at
        ///   University City Blvd, 3 rail-over-road bridges) into rail_places.txt.
        /// trees: the trees of every tile a place stands in, planted with the track OFF and ON: on the bed / total.
        /// cost: CityMeshes.Build of 40+ track tiles OFF | ON (ms, triangles).
        /// rays: down-rays every 0.1 m along every lane line 15 m each side of each at-grade crossing.
        /// frames: driver's seat 1920x1080 OFF | ON at every place (EDITOR; noon).  top: plan views OFF | ON.
        /// light: the track's pixels against what they replaced, noon and dusk, at every driver frame.
        /// </summary>
        public static void RunRail()
        {
            int code = 0;
            var inv = CultureInfo.InvariantCulture;
            var log = new StringBuilder($"CITY RAIL PROBE {System.DateTime.Now:yyyy-MM-dd HH:mm}\n");
            string dir = System.Environment.GetEnvironmentVariable("PSX_RAIL_DIR") ?? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "City", "rail");
            string phases = System.Environment.GetEnvironmentVariable("PSX_RAIL_PHASES") ?? "census,trees,cost,rays,frames,top,light";
            bool Has(string p) => phases.Split(',').Contains(p);
            Directory.CreateDirectory(dir);
            var go = new GameObject("~cityRail");
            bool keepOn = CityRail.On;
            try
            {
                var map = CityMap.Get();
                PSXRacingBuilder.EnsureCityTextures();
                Noon();
                var world = go.AddComponent<CityWorld>();
                // the trims and the building table are made on the first tile
                world.EnsureRing(new Vector3(0f, 0f, 0f), 0);
                world.DropAll();
                if (world.NodeTrims == null) throw new System.Exception("no trims after a tile");
                var trims = world.NodeTrims; var bld = world.Buildings;

                // ---- census ----
                CityRail.On = true;
                var clockC = System.Diagnostics.Stopwatch.StartNew();
                log.Append(CityRail.Census(map, trims, bld));
                log.Append($"  (solve of every way: {clockC.Elapsed.TotalSeconds:0.0} s)\n");
                const float LAT0 = 35.18456015184093f, LON0 = -80.81770185962013f;
                float mLon = 111320f * Mathf.Cos(LAT0 * Mathf.Deg2Rad);
                string LL(Vector2 p) => string.Format(inv, "{0:0.000000},{1:0.000000}", LAT0 + p.y / 111132f, LON0 + p.x / mLon);
                var xs = CityRail.Crossings.Where(c => CityRail.InCity(map, c.at)).ToList();
                if (Has("census"))
                {
                    log.Append("CROSSINGS (kind, way, game x z, lat lon, road, class, mapped LC, road y, line y, why)\n");
                    foreach (var c in xs.OrderBy(c => c.kind).ThenByDescending(c => c.cls))
                        log.Append(string.Format(inv, "  {0,-12} {11,-10} w{1} ({2:0.0}, {3:0.0}) {4} '{5}' cls {6} {7} road {8:0.00} line {9:0.00} {10}\n",
                            c.kind, c.way.id, c.at.x, c.at.y, LL(c.at), c.road, c.cls, c.mapped ? "LC" : "--", c.roadY, c.lineY, c.why ?? "", CityRail.KindName(c.way.kind)));
                    // the level-crossing nodes in the city no drawn line's crossing met
                    int lcAll = 0, lcMet = 0;
                    var unmet = new StringBuilder();
                    foreach (var nd in CityRail.Nodes)
                    {
                        if (!nd.level || !CityRail.InCity(map, nd.p)) continue;
                        lcAll++;
                        if (xs.Any(c => (c.at - nd.p).sqrMagnitude < 20f * 20f)) lcMet++;
                        else if (unmet.Length < 6000) unmet.Append(string.Format(inv, "    n{0} ({1:0.0}, {2:0.0}) {3}\n", nd.id, nd.p.x, nd.p.y, LL(nd.p)));
                    }
                    log.Append($"LEVEL-CROSSING NODES in the road box: {lcAll}, met by a drawn crossing {lcMet}; not met (no game road there, or a line not drawn):\n{unmet}");
                    // buildings on a drawn bed
                    log.Append("BUILDING FOOTPRINTS ON A DRAWN BED (OSM building, game x z of the first station inside, lat lon):\n");
                    var seen = new HashSet<int>();
                    int overl = 0;
                    foreach (var w in CityRail.Ways)
                    {
                        if (!w.Drawn || w.tunnel || !w.solved) continue;
                        for (int i = 0; i <= w.n; i++)
                        {
                            if (w.st[i] == CityRail.StNone) continue;
                            var p = w.p[i];
                            var list = map.FootprintsInTile(Mathf.FloorToInt(p.x / CityMeshes.TileSize), Mathf.FloorToInt(p.y / CityMeshes.TileSize));
                            if (list == null) continue;
                            foreach (int fi in list)
                            {
                                if (seen.Contains(fi)) continue;
                                var f = map.footprints[fi];
                                if (f.pts == null || !Inside(f.pts, p, CityRail.BedHalf)) continue;
                                seen.Add(fi); overl++;
                                log.Append(string.Format(inv, "  fp{0} h {1:0} m, way w{2} at ({3:0.0}, {4:0.0}) {5}\n", fi, f.h, w.id, p.x, p.y, LL(p)));
                            }
                        }
                    }
                    log.Append($"  {overl} footprints\n");
                    log.Append("PLATFORMS (mapped stations, not drawn):\n");
                    foreach (var pf in CityRail.Platforms) if (CityRail.InCity(map, pf.p)) log.Append(string.Format(inv, "  {0} p{1} ({2:0.0}, {3:0.0}) {4}\n", pf.kind, pf.id, pf.p.x, pf.p.y, LL(pf.p)));
                }

                // ---- the places ----
                var places = new List<(string id, string kind, Vector2 at, Vector3 eye, Vector3 look)>();
                {
                    var used = new List<Vector2>();
                    bool Far(Vector2 p) => used.All(u => (u - p).sqrMagnitude > 400f * 400f);
                    int k = 0;
                    foreach (var c in xs.Where(c => c.kind == "AT-GRADE" && c.way.kind == CityRail.KRail && c.edge >= 0).OrderByDescending(c => c.cls).ThenByDescending(c => map.edges[c.edge].lanes))
                    {
                        if (k >= 8 || !Far(c.at)) continue;
                        if (!RoadPose(map, c.edge, c.at, 55f, 0f, out var eye, out var look)) continue;
                        places.Add(($"xing{++k}", "at-grade", c.at, eye, look)); used.Add(c.at);
                    }
                    // (12-04 follow-up) THE JUNCTION MOUTH RULE: how many at-grade crossings it touches, and three to show
                    {
                        int touched = 0, cut = 0, stopsOut = 0, rxrOut = 0;
                        var mouths = new List<CityRail.Crossing>();
                        foreach (var c in xs.Where(c => c.kind == "AT-GRADE" && c.edge >= 0))
                        {
                            CityRail.MouthCensus(map, trims, c, out int so, out int ro);
                            c.stopsDropped = so; c.rxrDropped = ro;
                            if (c.mouth) cut++;
                            stopsOut += so; rxrOut += ro;
                            if (c.mouth || so > 0 || ro > 0) { touched++; mouths.Add(c); }
                        }
                        log.Append($"JUNCTION MOUTHS: {touched} of {xs.Count(c => c.kind == "AT-GRADE")} at-grade crossings touched: panels cut at a crosswalk / bar band at {cut}, stop lines left to the junction's bar {stopsOut}, RXR left out {rxrOut}\n");
                        int m = 0;
                        foreach (var c in mouths.OrderByDescending(c => c.cls).ThenByDescending(c => (c.mouth ? 2 : 0) + c.stopsDropped))
                        {
                            if (m >= 3) break;
                            if (places.Any(p => p.kind == "junction-mouth" && (p.at - c.at).sqrMagnitude < 300f * 300f)) continue;
                            if (places.Any(p => (p.at - c.at).sqrMagnitude < 1f)) { log.Append($"  (a proof crossing is a junction mouth: ({c.at.x:0.0}, {c.at.y:0.0}))\n"); }
                            if (!RoadPose(map, c.edge, c.at, 40f, 0f, out var eye, out var look)) continue;
                            places.Add(($"mouth{++m}", "junction-mouth", c.at, eye, look));
                            log.Append(string.Format(inv, "  mouth{0}: ({1:0.0}, {2:0.0}) {3} '{4}' cls {5} panels cut {6}, stop lines out {7}, RXR out {8}\n", m, c.at.x, c.at.y, LL(c.at), c.road, c.cls, c.mouth, c.stopsDropped, c.rxrDropped));
                        }
                    }
                    k = 0;
                    foreach (var c in xs.Where(c => c.kind == "RAIL-OVER" && c.edge >= 0 && c.way.kind == CityRail.KRail).OrderByDescending(c => c.cls))
                    {
                        if (k >= 3 || !Far(c.at)) continue;
                        if (!RoadPose(map, c.edge, c.at, 45f, 4f, out var eye, out var look)) continue;
                        places.Add(($"bridge{++k}", "rail-over-road", c.at, eye, look)); used.Add(c.at);
                    }
                    // roads beside a line for 200 m or more (the same named road within 4-30 m of the bed)
                    k = 0;
                    var beside = new List<(float len, int edge, Vector2 mid, int cls)>();
                    foreach (var w in CityRail.Ways)
                    {
                        if (w.kind != CityRail.KRail || !w.solved || w.service != "-") continue;
                        int runEdge = -1, runStart = -1;
                        for (int i = 0; i <= w.n + 1; i++)
                        {
                            int ei = -1;
                            if (i <= w.n && w.st[i] == CityRail.StDress && map.NearestRoadPoint(w.p[i], 30f, false, out int e0, out _, out float dd))
                            {
                                var e = map.edges[e0];
                                float past = dd - e.width * 0.5f;
                                if (past > 4f && past < 30f && !e.bridge && !string.IsNullOrEmpty(e.name)) ei = e0;
                            }
                            string nm = ei >= 0 ? map.edges[ei].name : null;
                            if (runEdge >= 0 && (ei < 0 || map.edges[ei].name != map.edges[runEdge].name))
                            {
                                float len = (i - runStart) * w.length / w.n;
                                if (len >= 200f) beside.Add((len, runEdge, w.p[(runStart + i - 1) / 2], map.edges[runEdge].cls));
                                runEdge = -1;
                            }
                            if (ei >= 0 && runEdge < 0) { runEdge = ei; runStart = i; }
                        }
                    }
                    log.Append($"ROADS BESIDE A LINE 200 m+: {beside.Count} runs\n");
                    foreach (var b in beside.OrderByDescending(b => b.cls).ThenByDescending(b => b.len))
                    {
                        if (k >= 4 || !Far(b.mid)) continue;
                        // on the road beside, 60 m back along it, looking 80 m ahead, a little toward the line
                        if (!map.NearestRoadPoint(b.mid, 40f, false, out int ei, out float s, out _)) continue;
                        var e = map.edges[ei];
                        float s0 = Mathf.Clamp(s - 50f, 0f, e.length), s1 = Mathf.Clamp(s + 40f, 0f, e.length);
                        var p0 = e.PointAt(s0); var p1 = e.PointAt(s1);
                        var eye = new Vector3(p0.x, e.YAt(s0) + EyeM, p0.y);
                        var lk = Vector2.Lerp(p1, b.mid, 0.35f);
                        var look = new Vector3(lk.x, e.YAt(s1), lk.y);
                        places.Add(($"beside{++k}", "road-beside", b.mid, eye, look)); used.Add(b.mid);
                        log.Append(string.Format(inv, "  beside{0}: '{1}' cls {2}, {3:0} m, mid ({4:0.0}, {5:0.0}) {6}\n", k, e.name, e.cls, b.len, b.mid.x, b.mid.y, LL(b.mid)));
                    }
                    // North Tryon at University City Blvd (the owner's sea of asphalt)
                    {
                        var at = new Vector2((-80.757139f - LON0) * mLon, (35.290788f - LAT0) * 111132f);
                        if (map.NearestRoadPoint(at, 60f, false, out int ei, out float s, out _))
                        {
                            var e = map.edges[ei];
                            float s0 = Mathf.Clamp(s - 45f, 0f, e.length);
                            var p0 = e.PointAt(s0);
                            var eye = new Vector3(p0.x, e.YAt(s0) + EyeM, p0.y);
                            places.Add(("ntryonx", "owner-spot", at, eye, new Vector3(at.x, e.YAt(s), at.y)));
                        }
                        // the nearest light-rail median station to it: from the carriageway beside, 50 m back, looking along
                        float bestD = float.MaxValue; Vector2 bp = at, bn = Vector2.up;
                        foreach (var w in CityRail.Ways)
                        {
                            if (w.kind != CityRail.KLight || !w.solved || w.median == null) continue;
                            for (int i = 0; i <= w.n; i++)
                                if (w.median[i] && (w.p[i] - at).sqrMagnitude < bestD) { bestD = (w.p[i] - at).sqrMagnitude; bp = w.p[i]; bn = w.nrm[i]; }
                        }
                        log.Append(string.Format(inv, "LIGHT-RAIL MEDIAN nearest the owner's spot: {0:0} m away at ({1:0.0}, {2:0.0}) {3}\n", Mathf.Sqrt(bestD), bp.x, bp.y, LL(bp)));
                        if (bestD < 2000f * 2000f && map.NearestRoadPoint(bp + bn * 6f, 20f, false, out int e3, out float s3, out _))
                        {
                            var e = map.edges[e3];
                            float s0 = Mathf.Clamp(s3 - 50f, 0f, e.length);
                            var p0 = e.PointAt(s0);
                            var eye = new Vector3(p0.x, e.YAt(s0) + EyeM, p0.y);
                            places.Add(("ntryon", "light-rail-median", bp, eye, new Vector3(bp.x, e.YAt(s3), bp.y)));
                        }
                    }
                }
                // (debug) the stations round each at-grade place: past, state, top of rail, ground
                foreach (var pl in places.Where(p => p.kind == "at-grade"))
                {
                    var c = xs.FirstOrDefault(x => (x.at - pl.at).sqrMagnitude < 1f);
                    if (c == null) continue;
                    var w = c.way;
                    log.Append($"STATIONS {pl.id} w{w.id} i{c.i0}-{c.i1}:");
                    for (int i = Mathf.Max(0, c.i0 - 12); i <= Mathf.Min(w.n, c.i1 + 12); i++)
                        log.Append(string.Format(inv, " [{0} {1:0.0} {2} {3:0.00}/{4:0.00}]", i, w.past[i], w.st[i] == CityRail.StDress ? "D" : w.st[i] == CityRail.StCross ? "X" : "-", w.tor[i], w.g[i]));
                    log.Append("\n");
                }
                // a yard: the station of a yard way with the most other drawn stations within 12 m (switches, ladders), 40 m back and 8 m up
                {
                    Vector2 bestP = Vector2.zero, bestD = Vector2.up; int bestN = 0;
                    var yards = CityRail.Ways.Where(w => w.kind == CityRail.KRail && w.service == "yard" && w.solved && w.st != null).ToList();
                    foreach (var w in yards)
                        for (int i = 0; i <= w.n; i += 10)
                        {
                            if (w.st[i] != CityRail.StDress) continue;
                            int cnt = 0;
                            foreach (var o in yards)
                            {
                                if (o == w || (o.min - w.p[i]).x > 12f || (w.p[i] - o.max).x > 12f || (o.min - w.p[i]).y > 12f || (w.p[i] - o.max).y > 12f) continue;
                                for (int k = 0; k <= o.n; k++) if ((o.p[k] - w.p[i]).sqrMagnitude < 144f) { cnt++; break; }
                            }
                            if (cnt > bestN) { bestN = cnt; bestP = w.p[i]; bestD = new Vector2(w.nrm[i].y, -w.nrm[i].x); }
                        }
                    if (bestN > 0)
                    {
                        float gy = CityMeshes.SharedGroundAt(map, trims, bld, bestP.x, bestP.y);
                        var e0 = bestP - bestD * 40f;
                        places.Add(("yard1", "yard", bestP, new Vector3(e0.x, gy + 8f, e0.y), new Vector3(bestP.x, gy, bestP.y)));
                        log.Append(string.Format(inv, "YARD place: {0} other yard ways within 12 m at ({1:0.0}, {2:0.0}) {3}\n", bestN, bestP.x, bestP.y, LL(bestP)));
                    }
                }
                // the streetcar in the lane: the longest tram way's middle embedded station, from the street 30 m back
                {
                    var tw = CityRail.Ways.Where(w => w.kind == CityRail.KTram && w.solved && w.st != null).OrderByDescending(w => w.length).FirstOrDefault();
                    if (tw != null)
                    {
                        int best = -1;
                        for (int i = 0; i <= tw.n; i++) if (tw.st[i] == CityRail.StEmbed && (best < 0 || Mathf.Abs(i - tw.n / 2) < Mathf.Abs(best - tw.n / 2))) best = i;
                        if (best >= 0 && map.NearestRoadPoint(tw.p[best], 15f, false, out int ei, out float s, out _))
                        {
                            var e = map.edges[ei];
                            float s0 = Mathf.Clamp(s - 30f, 0f, e.length);
                            var p0 = e.PointAt(s0);
                            var eye = new Vector3(p0.x, e.YAt(s0) + EyeM, p0.y);
                            places.Add(("tram1", "streetcar", tw.p[best], eye, new Vector3(tw.p[best].x, e.YAt(s), tw.p[best].y)));
                        }
                    }
                }
                using (var sw = new StreamWriter(Path.Combine(dir, "rail_places.txt")))
                    foreach (var p in places)
                        sw.WriteLine(string.Format(inv, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4}\teye {5:0.0},{6:0.0},{7:0.0}\tlook {8:0.0},{9:0.0},{10:0.0}", p.id, p.kind, p.at.x, p.at.y, LL(p.at), p.eye.x, p.eye.y, p.eye.z, p.look.x, p.look.y, p.look.z));
                log.Append($"PLACES: {places.Count} (rail_places.txt)\n");
                // (12-05) extra places: PSX_RAIL_PLACES = "id,atX,atZ,back;..." - the eye stands on the nearest road, `back`
                // metres before the place along it (negative: after it), looking at the place
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_RAIL_PLACES") ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
                {
                    var f = item.Split(',');
                    if (f.Length < 4) continue;
                    var at = new Vector2(float.Parse(f[1], inv), float.Parse(f[2], inv));
                    float back = float.Parse(f[3], inv);
                    if (!map.NearestRoadPoint(at, 40f, false, out int ei, out float s, out _)) { log.Append($"PLACE {f[0]}: no road within 40 m\n"); continue; }
                    var e = map.edges[ei];
                    float s0 = Mathf.Clamp(s - back, 0f, e.length);
                    var p0 = e.PointAt(s0);
                    places.Add((f[0], "extra", at, new Vector3(p0.x, e.YAt(s0) + EyeM, p0.y), new Vector3(at.x, e.YAt(s) + 1.5f, at.y)));
                }
                // (12-05) PSX_RAIL_DUMP = "x,z,r": what the solve saw at every station near a point (rail_dump.txt)
                {
                    var f = (System.Environment.GetEnvironmentVariable("PSX_RAIL_DUMP") ?? "").Split(',');
                    if (f.Length >= 3)
                        File.WriteAllText(Path.Combine(dir, "rail_dump.txt"), CityRail.DumpNear(map, new Vector2(float.Parse(f[0], inv), float.Parse(f[1], inv)), float.Parse(f[2], inv)));
                    if (System.Environment.GetEnvironmentVariable("PSX_RAIL_UNDERDECKS") == "1")
                        File.WriteAllText(Path.Combine(dir, "rail_underdecks.txt"), CityRail.UnderDecks(map));
                }
                string only = System.Environment.GetEnvironmentVariable("PSX_RAIL_ONLY");
                if (!string.IsNullOrEmpty(only)) places = places.Where(p => only.Split(',').Contains(p.id)).ToList();

                var poleRemovedPlaces = new List<Vector2>();
                // ---- trees ----
                if (Has("trees"))
                {
                    var tiles = new HashSet<(int, int)>();
                    foreach (var p in places) tiles.Add((Mathf.FloorToInt(p.at.x / CityMeshes.TileSize), Mathf.FloorToInt(p.at.y / CityMeshes.TileSize)));
                    foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_RAIL_EXTRATILES") ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries)) { var xz = item.Split(','); tiles.Add((Mathf.FloorToInt(float.Parse(xz[0], inv) / CityMeshes.TileSize), Mathf.FloorToInt(float.Parse(xz[1], inv) / CityMeshes.TileSize))); }
                    foreach (var w in CityRail.Ways)
                    {
                        if (tiles.Count >= 40) break;
                        if (w.kind != CityRail.KRail || !w.solved) continue;
                        for (int i = 0; i <= w.n && tiles.Count < 40; i += 40) if (w.st[i] == CityRail.StDress) tiles.Add((Mathf.FloorToInt(w.p[i].x / CityMeshes.TileSize), Mathf.FloorToInt(w.p[i].y / CityMeshes.TileSize)));
                    }
                    int[] total = new int[2], onBed = new int[2];
                    int removedOnBed = 0, changedElsewhere = 0, keptOnBed = 0;
                    var stillOn = new List<string>(); var objRemoved = new Dictionary<string, int>(); var objChanged = new Dictionary<string, int>(); var removedPoleAt = new List<Vector2>();
                    string Key(CityTrees.Tree t) => string.Format(inv, "{0:0.00},{1:0.00},{2:0.00},{3},{4:0.00},{5:0.0}", t.foot.x, t.foot.z, t.foot.y, (int)t.species, t.h, t.yawDeg);
                    foreach (var (tx, tz) in tiles)
                    {
                        var lists = new List<CityTrees.Tree>[2];
                        var objs = new List<(string kind, string key, Vector2 foot, Vector2 foot2)>[2];
                        for (int pass = 0; pass < 2; pass++)
                        {
                            CityRail.On = pass == 1;
                            var tm = CityMeshes.Build(map, trims, bld, tx, tz);
                            var tt = CityTrees.Build(map, trims, bld, tm, tx, tz);
                            lists[pass] = new List<CityTrees.Tree>(tt.trees);
                            // (12-04 last pass) the roadside objects, keyed by kind, place and orientation
                            var ol = new List<(string kind, string key, Vector2 foot, Vector2 foot2)>();
                            string F3(Vector3 q) => string.Format(inv, "{0:0.00},{1:0.00},{2:0.00}", q.x, q.y, q.z);
                            if (tt.poles != null)
                            {
                                foreach (var pl in tt.poles.poles) ol.Add(("pole", F3(pl.foot) + "|" + F3(pl.lens), new Vector2(pl.foot.x, pl.foot.z), new Vector2(pl.foot.x, pl.foot.z)));
                                foreach (var (pa, pb) in tt.poles.spans) ol.Add(("span", F3(pa.foot) + "|" + F3(pb.foot), new Vector2(pa.foot.x, pa.foot.z), new Vector2(pb.foot.x, pb.foot.z)));
                            }
                            if (tt.signs != null)
                                foreach (var sg in tt.signs.signs)
                                {
                                    string nrm = sg.faces > 0 && sg.firstFace < tt.signs.faces.Count ? F3(tt.signs.faces[sg.firstFace].normal) : "-";
                                    ol.Add(("sign:" + sg.kind, string.Format(inv, "{0}|{1:0.00},{2:0.00}|{3:0.00}|{4}", sg.kind, sg.pos.x, sg.pos.y, sg.bottom, nrm), sg.pos, sg.pos));
                                }
                            if (tt.signals != null) foreach (var sp in tt.signals.poles) ol.Add(("signal pole", F3(sp.foot) + "|" + sp.top.ToString("0.00", inv), new Vector2(sp.foot.x, sp.foot.z), new Vector2(sp.foot.x, sp.foot.z)));
                            foreach (var lp in tm.lamps) if (lp.kind != CityMeshes.LampDeck) ol.Add(("street lamp", F3(lp.foot + tm.origin) + "|" + F3(lp.head + tm.origin), new Vector2(lp.foot.x + tm.origin.x, lp.foot.z + tm.origin.z), new Vector2(lp.foot.x + tm.origin.x, lp.foot.z + tm.origin.z)));
                            objs[pass] = ol;
                            total[pass] += tt.trees.Count;
                            foreach (var t in tt.trees) if (CityRail.OnBed(map, trims, bld, new Vector2(t.foot.x, t.foot.z))) onBed[pass]++;
                        }
                        // (12-04 follow-up) every OFF tree off the bed must stand in ON exactly (place, height, species, yaw), and ON has nothing new
                        var onKeys = new HashSet<string>(lists[1].Select(Key));
                        var offKeys = new HashSet<string>(lists[0].Select(Key));
                        foreach (var t in lists[0])
                        {
                            bool bed = CityRail.OnBed(map, trims, bld, new Vector2(t.foot.x, t.foot.z));
                            bool there = onKeys.Contains(Key(t));
                            if (bed && !there) removedOnBed++;
                            else if (bed && there) keptOnBed++;
                            else if (!there) changedElsewhere++;
                        }
                        foreach (var t in lists[1]) if (!offKeys.Contains(Key(t))) changedElsewhere++;
                        {
                            var onK = new HashSet<string>(objs[1].Select(o => o.kind + "#" + o.key));
                            var offK = new HashSet<string>(objs[0].Select(o => o.kind + "#" + o.key));
                            foreach (var o in objs[0])
                            {
                                if (onK.Contains(o.kind + "#" + o.key)) continue;
                                bool track = CityRail.OnTrack(o.foot) || CityRail.OnTrack(o.foot2);
                                if (track) { objRemoved.TryGetValue(o.kind, out int c0); objRemoved[o.kind] = c0 + 1; if (o.kind == "pole" && removedPoleAt.Count < 6) removedPoleAt.Add(o.foot); }
                                else { objChanged.TryGetValue(o.kind, out int c1); objChanged[o.kind] = c1 + 1; }
                            }
                            foreach (var o in objs[1]) if (!offK.Contains(o.kind + "#" + o.key)) { objChanged.TryGetValue(o.kind + " (new)", out int c2); objChanged[o.kind + " (new)"] = c2 + 1; }
                            foreach (var o in objs[1]) if (o.kind != "span" && CityRail.OnTrack(o.foot)) { objChanged.TryGetValue(o.kind + " STILL ON TRACK", out int c3); objChanged[o.kind + " STILL ON TRACK"] = c3 + 1; stillOn.Add(o.kind + string.Format(inv, " at ({0:0.0}, {1:0.0}) {2}", o.foot.x, o.foot.y, LL(o.foot))); }
                        }
                    }
                    log.Append("ROADSIDE OBJECTS over the same tiles, removed because they stood on the track: " + (objRemoved.Count == 0 ? "none" : string.Join(", ", objRemoved.Select(kv => kv.Key + " " + kv.Value))) + "; changed anywhere else: " + (objChanged.Count == 0 ? "0" : string.Join(", ", objChanged.Select(kv => kv.Key + " " + kv.Value))) + "\n");
                    foreach (var so in stillOn) log.Append("  still on the track: " + so + "\n");
                    foreach (var rp in removedPoleAt) log.Append(string.Format(inv, "  removed pole at ({0:0.0}, {1:0.0}) {2}\n", rp.x, rp.y, LL(rp)));
                    poleRemovedPlaces.AddRange(removedPoleAt);
                    log.Append($"TREES over {tiles.Count} track tiles: OFF {total[0]} trees, {onBed[0]} on a drawn bed | ON {total[1]} trees, {onBed[1]} on a bed. Removed from the bed: {removedOnBed}; trees changed anywhere else (moved, resized, new or gone off the bed): {changedElsewhere}\n");
                }

                // (12-04 last pass) THE POLE SCAN: every tile the drawn line runs through, its utility poles built with the track on
                if (Has("poles"))
                {
                    CityRail.On = true;
                    var set = new HashSet<(int, int)>();
                    foreach (var w in CityRail.Ways)
                        if (w.Drawn && w.solved)
                            for (int i = 0; i <= w.n; i += 15) if (w.st[i] != CityRail.StNone) set.Add((Mathf.FloorToInt(w.p[i].x / CityMeshes.TileSize), Mathf.FloorToInt(w.p[i].y / CityMeshes.TileSize)));
                    int p0 = CityRail.StatPolesDropped, s0 = CityRail.StatSpansDropped; CityRail.DroppedPoleAt.Clear();
                    foreach (var (tx, tz) in set) CityPoles.Build(map, trims, bld, null, null, tx, tz);
                    log.Append($"POLE SCAN over all {set.Count} tiles the line runs through: {CityRail.StatPolesDropped - p0} utility poles left out on the track, {CityRail.StatSpansDropped - s0} wire spans dropped with them (a span to or from a left-out pole is not drawn; the poles either side keep standing, so no wire ends in mid-air)\n");
                    foreach (var dp in CityRail.DroppedPoleAt.Take(12)) log.Append(string.Format(inv, "  pole left out at ({0:0.0}, {1:0.0}) {2}\n", dp.x, dp.y, LL(dp)));
                    foreach (var dp in CityRail.DroppedPoleAt) if (!poleRemovedPlaces.Any(q => (q - dp).sqrMagnitude < 200f * 200f)) poleRemovedPlaces.Add(dp);
                }
                // (12-04 last pass) two places where a pole was left out, for the near view
                {
                    int pk = 0;
                    foreach (var rp in poleRemovedPlaces)
                    {
                        if (pk >= 2 || places.Any(p => p.kind == "pole-removed" && (p.at - rp).sqrMagnitude < 200f * 200f)) continue;
                        float gy = CityMeshes.SharedGroundAt(map, trims, bld, rp.x, rp.y);
                        Vector3 eye;
                        if (map.NearestRoadPoint(rp, 60f, false, out int pe, out float ps, out _)) { var e = map.edges[pe]; var q = e.PointAt(Mathf.Clamp(ps - 30f, 0f, e.length)); eye = new Vector3(q.x, e.YAt(Mathf.Clamp(ps - 30f, 0f, e.length)) + EyeM, q.y); }
                        else eye = new Vector3(rp.x - 20f, gy + EyeM, rp.y - 20f);
                        places.Add(($"pole{++pk}", "pole-removed", rp, eye, new Vector3(rp.x, gy + 2f, rp.y)));
                        log.Append(string.Format(inv, "  place pole{0}: ({1:0.0}, {2:0.0}) {3}\n", pk, rp.x, rp.y, LL(rp)));
                    }
                }
                // ---- cost ----
                if (Has("cost"))
                {
                    var tiles = new List<(int, int)>();
                    var set = new HashSet<(int, int)>();
                    foreach (var w in CityRail.Ways.OrderBy(w => w.id))
                    {
                        if (!w.Drawn || !w.solved) continue;
                        for (int i = 0; i <= w.n; i += 20)
                        {
                            if (w.st[i] == CityRail.StNone) continue;
                            var key = (Mathf.FloorToInt(w.p[i].x / CityMeshes.TileSize), Mathf.FloorToInt(w.p[i].y / CityMeshes.TileSize));
                            if (set.Add(key)) tiles.Add(key);
                        }
                    }
                    // an even spread over the list, 48 tiles
                    var pick = new List<(int, int)>();
                    for (int q = 0; q < 48 && tiles.Count > 0; q++) pick.Add(tiles[(int)((long)q * tiles.Count / 48)]);
                    log.Append("COST (CityMeshes.Build, whole tile: OFF ms | ON ms | rail ms | rail tris | rail metres)\n");
                    double sumOff = 0, sumOn = 0, worstD = 0, sumRail = 0; int sumTris = 0, worstTris = 0; float sumM = 0;
                    // warm (the first build pays the shader and table setup)
                    CityRail.On = false; CityMeshes.Build(map, trims, bld, pick[0].Item1, pick[0].Item2);
                    foreach (var (tx, tz) in pick)
                    {
                        CityRail.On = false;
                        var c0 = System.Diagnostics.Stopwatch.StartNew();
                        CityMeshes.Build(map, trims, bld, tx, tz);
                        double off = c0.Elapsed.TotalMilliseconds;
                        CityRail.On = true;
                        double r0 = CityRail.StatMs; int t0 = CityRail.StatTris; float m0 = CityRail.StatMetres;
                        var c1 = System.Diagnostics.Stopwatch.StartNew();
                        CityMeshes.Build(map, trims, bld, tx, tz);
                        double on = c1.Elapsed.TotalMilliseconds;
                        double rms = CityRail.StatMs - r0; int tris = CityRail.StatTris - t0; float mm = CityRail.StatMetres - m0;
                        sumOff += off; sumOn += on; sumRail += rms; sumTris += tris; sumM += mm;
                        worstD = System.Math.Max(worstD, rms); worstTris = System.Math.Max(worstTris, tris);
                        log.Append(string.Format(inv, "  tile {0} {1}: {2:0} | {3:0} | {4:0.00} ms | {5} | {6:0} m\n", tx, tz, off, on, rms, tris, mm));
                    }
                    int nT = pick.Count;
                    log.Append(string.Format(inv, "  MEAN over {0} tiles: OFF {1:0.0} ms, ON {2:0.0} ms, rail {3:0.00} ms (worst {4:0.00}), rail tris {5:0} (worst {6}), {7:0} m a tile; {8:0} tris per km\n",
                        nT, sumOff / nT, sumOn / nT, sumRail / nT, worstD, (float)sumTris / nT, worstTris, sumM / nT, sumM > 0 ? sumTris / (sumM / 1000f) : 0));
                }

                // ---- rays ----
                if (Has("rays"))
                {
                    CityRail.On = true;
                    log.Append("RAYS at every at-grade crossing (lane lines 15 m each side, 0.1 m): largest step cm, walls, holes, rail collider\n");
                    int nX = 0, bad = 0, kerbX = 0;
                    var kerbList = new StringBuilder();
                    float worst = 0f;
                    foreach (var c in xs.Where(c => c.kind == "AT-GRADE" && c.edge >= 0))
                    {
                        var e = map.edges[c.edge];
                        if (!map.NearestRoadPoint(c.at, 30f, false, out int ei, out float s, out _) || ei != c.edge) { s = 0f; ei = c.edge; }
                        float maxStep = 0f, offStep = 0f; int walls = 0, holes = 0;
                        int lanes = Mathf.Max(1, e.lanes);
                        for (int pass = 0; pass < 2; pass++)
                        {
                            CityRail.On = pass == 1;
                            world.EnsureRing(new Vector3(c.at.x, 0f, c.at.y), 0);
                            Physics.SyncTransforms();
                            float ms = 0f;
                            for (int ln = 0; ln < lanes; ln++)
                            {
                                float off = -e.width * 0.5f + e.width * (ln + 0.5f) / lanes;
                                float prev = float.NaN;
                                for (float d = -15f; d <= 15f; d += 0.1f)
                                {
                                    float ss = Mathf.Clamp(s + d, 0f, e.length);
                                    var t = e.TangentAt(ss); var p = e.PointAt(ss) + new Vector2(-t.y, t.x) * off;
                                    float y0 = e.YAt(ss);
                                    if (Physics.Raycast(new Vector3(p.x, y0 + 3f, p.y), Vector3.down, out var hit, 8f, ~0, QueryTriggerInteraction.Ignore))
                                    {
                                        if (pass == 1 && hit.collider.gameObject.layer == CityWorld.SolidLayer) walls++;
                                        if (!float.IsNaN(prev)) ms = Mathf.Max(ms, Mathf.Abs(hit.point.y - prev));
                                        prev = hit.point.y;
                                    }
                                    else if (pass == 1) holes++;
                                }
                            }
                            if (pass == 1) maxStep = ms; else offStep = ms;
                            if (pass == 0) world.DropAll();
                        }
                        // (12-04 last pass) A KERB ACROSS THE RAILS: down-rays every 0.1 m along the track through the whole
                        // crossing band (the pavement, its kerb bands, a median joined between two carriageways): a step of
                        // 0.10 m or more inside it is a raised median, island or sidewalk kerb that stays raised across the rails
                        {
                            var w = c.way;
                            int a0 = c.i0, b0 = c.i1;
                            while (a0 - 1 >= 0 && w.st[a0 - 1] == CityRail.StCross) a0--;
                            while (b0 + 1 <= w.n && w.st[b0 + 1] == CityRail.StCross) b0++;
                            float prevY = float.NaN, worstRise = 0f; Vector2 worstAt = c.at;
                            for (int i = a0; i < b0; i++)
                            {
                                float L = Vector2.Distance(w.p[i], w.p[i + 1]);
                                int ns = Mathf.Max(1, Mathf.CeilToInt(L / 0.1f));
                                for (int q = 0; q < ns; q++)
                                {
                                    var p = Vector2.Lerp(w.p[i], w.p[i + 1], q / (float)ns);
                                    if (!Physics.Raycast(new Vector3(p.x, w.tor[i] + 3f, p.y), Vector3.down, out var hit, 8f, ~0, QueryTriggerInteraction.Ignore)) { prevY = float.NaN; continue; }
                                    if (!float.IsNaN(prevY) && Mathf.Abs(hit.point.y - prevY) > worstRise) { worstRise = Mathf.Abs(hit.point.y - prevY); worstAt = p; }
                                    prevY = hit.point.y;
                                }
                            }
                            if (worstRise >= 0.10f)
                            {
                                kerbX++;
                                kerbList.Append(string.Format(inv, "  ({0:0.0}, {1:0.0}) {2} '{3}' cls {4}: a {5:0.00} m step across the rails at ({6:0.0}, {7:0.0})\n", c.at.x, c.at.y, LL(c.at), c.road, c.cls, worstRise, worstAt.x, worstAt.y));
                            }
                        }
                        bool railCol = false;
                        foreach (var col in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include)) if (col.gameObject.name == "Rail") railCol = true;
                        nX++;
                        if (maxStep > 0.02f || walls > 0 || holes > 0 || railCol) bad++;
                        worst = Mathf.Max(worst, maxStep);
                        log.Append(string.Format(inv, "  ({0:0.0}, {1:0.0}) '{2}' lanes {3}: step ON {4:0.0} cm (OFF {8:0.0}{9}), walls {5}, holes {6}{7}\n", c.at.x, c.at.y, c.road, lanes, maxStep * 100f, walls, holes, railCol ? " RAIL COLLIDER" : "", offStep * 100f, Mathf.Abs(offStep - maxStep) < 0.001f ? ", same" : ", DIFFERS"));
                        world.DropAll();
                    }
                    log.Append(string.Format(inv, "  {0} crossings, {1} over 2 cm or with a wall / hole; worst step {2:0.0} cm\n", nX, bad, worst * 100f));
                    log.Append($"KERBS ACROSS THE RAILS (a raised median, island or sidewalk kerb stays raised across the track; for the road rebuild): {kerbX} of {nX} crossings\n{kerbList}");
                }

                // ---- frames, top, light ----
                if (Has("frames") || Has("top") || Has("light") || Has("near"))
                {
                    var lightLog = new StringBuilder("LIGHT (the track's pixels ON against the same pixels OFF: mean luminance 0-255, pixels)\n");
                    foreach (var pl in places)
                    {
                        for (int pass = 0; pass < 2; pass++)
                        {
                            CityRail.On = pass == 1;
                            string tag = pass == 1 ? "ON" : "OFF";
                            world.EnsureRing(pl.eye, 1);
                            world.EnsureRing(new Vector3(pl.at.x, 0f, pl.at.y), 1);
                            if (Has("frames")) { Noon(); ShootW(dir, $"{pl.id}_drv_{tag}", pl.eye, Quaternion.LookRotation(pl.look - pl.eye), 0f, 1920, 1080); }
                            if (Has("near"))
                            {
                                // a closer look: 40 % of the way in, 6 m up, at the place
                                var e2 = Vector3.Lerp(pl.eye, new Vector3(pl.at.x, pl.eye.y, pl.at.y), 0.6f) + Vector3.up * 6f;
                                ShootW(dir, $"{pl.id}_near_{tag}", e2, Quaternion.LookRotation(new Vector3(pl.at.x, pl.look.y - 0.3f, pl.at.y) - e2), 0f, 1280, 720);
                            }
                            if (Has("light") && pass == 1)
                            {
                                // the same tiles with the track's renderers off: exactly the pixels the track covers
                                var rails = go.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.gameObject.name == "Rail").ToList();
                                foreach (var r in rails) r.enabled = false;
                                Noon(); ShootW(dir, $"{pl.id}_drv_X", pl.eye, Quaternion.LookRotation(pl.look - pl.eye), 0f, 1920, 1080);
                                Dusk(); ShootW(dir, $"{pl.id}_dusk_X", pl.eye, Quaternion.LookRotation(pl.look - pl.eye), 0f, 960, 540); Noon();
                                foreach (var r in rails) r.enabled = true;
                            }
                            if (Has("light")) { Dusk(); ShootW(dir, $"{pl.id}_dusk_{tag}", pl.eye, Quaternion.LookRotation(pl.look - pl.eye), 0f, 960, 540); Noon(); }
                            if (Has("top"))
                            {
                                float y = CityMeshes.SharedGroundAt(map, trims, bld, pl.at.x, pl.at.y);
                                float ts = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_RAIL_TOPSIZE"), NumberStyles.Float, inv, out float tsv) ? tsv : 45f;
                                foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true)) if (r.gameObject.name == "Furniture") r.enabled = false;   // the wires draw at a least pixel width: from 150 m up they hide the roads
                                ShootW(dir, $"{pl.id}_top_{tag}", new Vector3(pl.at.x, y + 150f, pl.at.y), Quaternion.Euler(90f, 0f, 0f), ts, 1024, 1024);
                            }
                            world.DropAll();
                        }
                        if (Has("light") && Has("frames"))
                        {
                            lightLog.Append($"  {pl.id} noon: {Lum(dir, pl.id + "_drv")}\n");
                            lightLog.Append($"  {pl.id} dusk: {Lum(dir, pl.id + "_dusk")}\n");
                        }
                    }
                    log.Append(lightLog);
                    log.Append($"frames in {dir}\n");
                }
                log.Append("tiles built with track this run (last 60):\n  " + string.Join("\n  ", CityRail.TileLog.Skip(System.Math.Max(0, CityRail.TileLog.Count - 60))) + "\n");
            }
            catch (System.Exception ex) { log.AppendLine("FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { CityRail.On = keepOn; Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "rail_probe.txt"), log.ToString());
            Debug.Log("[CityRail]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void Noon()
        {
            Shader.SetGlobalFloat("_PSXFogNear", 300f);
            Shader.SetGlobalFloat("_PSXFogFar", FarM);
            Shader.SetGlobalColor("_PSXFogColor", new Color(0.72f, 0.78f, 0.86f));
            Shader.SetGlobalFloat("_PSXSnap", 0f);
            Shader.SetGlobalColor("_PSXAmbient", new Color(0.55f, 0.55f, 0.6f));
            Shader.SetGlobalVector("_PSXLightDir", new Vector4(-0.2f, 0.95f, -0.15f, 0f).normalized);
            Shader.SetGlobalColor("_PSXLightColor", new Color(0.9f, 0.87f, 0.8f));
            Shader.SetGlobalFloat("_PSXNight", 0f);
        }

        /// <summary>The harness's dusk: a low warm sun, a dimmer bluer sky light (not the game's sky system).</summary>
        static void Dusk()
        {
            Shader.SetGlobalColor("_PSXFogColor", new Color(0.55f, 0.5f, 0.55f));
            Shader.SetGlobalColor("_PSXAmbient", new Color(0.28f, 0.28f, 0.36f));
            Shader.SetGlobalVector("_PSXLightDir", new Vector4(-0.85f, 0.18f, -0.3f, 0f).normalized);
            Shader.SetGlobalColor("_PSXLightColor", new Color(0.75f, 0.5f, 0.32f));
        }

        static void ShootW(string dir, string name, Vector3 pos, Quaternion rot, float ortho, int w, int h)
        {
            Shoot(dir, name, pos, rot, ortho, w, h);
        }

        /// <summary>The ON frame's changed pixels: their mean luminance ON and OFF (what the track replaced).</summary>
        static string Lum(string dir, string stem)
        {
            string a = Path.Combine(dir, stem + "_OFF.png"), b = Path.Combine(dir, stem + "_ON.png");
            if (!File.Exists(a) || !File.Exists(b)) return "missing";
            var ta = new Texture2D(2, 2); ta.LoadImage(File.ReadAllBytes(a));
            var tb = new Texture2D(2, 2); tb.LoadImage(File.ReadAllBytes(b));
            var pa = ta.GetPixels32(); var pb = tb.GetPixels32();
            double la = 0, lb = 0; int n = 0;
            for (int i = 0; i < pa.Length && i < pb.Length; i++)
            {
                int d = Mathf.Abs(pa[i].r - pb[i].r) + Mathf.Abs(pa[i].g - pb[i].g) + Mathf.Abs(pa[i].b - pb[i].b);
                if (d < 24) continue;
                la += 0.2126 * pa[i].r + 0.7152 * pa[i].g + 0.0722 * pa[i].b;
                lb += 0.2126 * pb[i].r + 0.7152 * pb[i].g + 0.0722 * pb[i].b;
                n++;
            }
            Object.DestroyImmediate(ta); Object.DestroyImmediate(tb);
            return n == 0 ? "no track pixels" : string.Format(CultureInfo.InvariantCulture, "track {0:0} vs replaced {1:0} ({2} px)", lb / n, la / n, n);
        }

        /// <summary>On the crossing road, back from the place along it, eye at the driver's height, looking at the place (+up).</summary>
        static bool RoadPose(CityMap map, int edge, Vector2 at, float back, float up, out Vector3 eye, out Vector3 look)
        {
            eye = look = Vector3.zero;
            var e = map.edges[edge];
            float best = float.MaxValue, sAt = 0f;
            for (int i = 0; i + 1 < e.pts.Length; i++)
            {
                Vector2 a = e.pts[i], d = e.pts[i + 1] - a;
                float L2 = d.sqrMagnitude;
                float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(at - a, d) / L2) : 0f;
                float dd = (a + d * t - at).sqrMagnitude;
                if (dd < best) { best = dd; sAt = e.s[i] + (e.s[i + 1] - e.s[i]) * t; }
            }
            float s0 = sAt - back;
            if (s0 < 0f) s0 = sAt + back;
            if (s0 > e.length) return false;
            var p0 = e.PointAt(s0); var tg = e.TangentAt(s0);
            // the near lane: a quarter width right of the centre, facing the place
            var fwd = (at - p0).normalized; var right = new Vector2(fwd.y, -fwd.x);
            p0 += right * Mathf.Min(e.width * 0.25f, 3f);
            eye = new Vector3(p0.x, e.YAt(s0) + EyeM, p0.y);
            look = new Vector3(at.x, e.YAt(sAt) + 0.3f + up, at.y);
            return true;
        }

        static bool Inside(Vector2[] poly, Vector2 p, float grow)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if (((poly[i].y > p.y) != (poly[j].y > p.y)) && (p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)) inside = !inside;
            }
            return inside;
        }

        /// <summary>A plan point within the drawn bed (its top and shoulders) plus pad.</summary>
        static bool OnBed(Vector2 p, float pad)
        {
            foreach (var w in CityRail.Ways)
            {
                if (!w.Drawn || !w.solved || w.tunnel) continue;
                if (p.x < w.min.x - 10f || p.y < w.min.y - 10f || p.x > w.max.x + 10f || p.y > w.max.y + 10f) continue;
                for (int i = 0; i < w.n; i++)
                {
                    if (w.st[i] != CityRail.StDress || w.st[i + 1] != CityRail.StDress) continue;
                    Vector2 a = w.p[i], d = w.p[i + 1] - a;
                    float L2 = d.sqrMagnitude;
                    float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
                    if ((a + d * t - p).sqrMagnitude < (CityRail.BedHalf + pad) * (CityRail.BedHalf + pad)) return true;
                }
            }
            return false;
        }
    }
}
