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
            bool keepOn = CityRail.On, keepFix = CityRail.FixOn, keepR2 = CityRail.Round2Look;
            // (RAIL-1215) PSX_RAIL_AB=fix: every two-pass phase compares PSX_CITY_RAILFIX off (OLD) with on (NEW), the track on
            // in both, instead of the track OFF | ON; =old / =new: that one pass alone (frames, top, air)
            railAB = System.Environment.GetEnvironmentVariable("PSX_RAIL_AB");
            if (string.IsNullOrEmpty(railAB)) railAB = null;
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
                log.Append("NETWORK:\n  " + string.Join("\n  ", CityRail.NetLog) + "\n");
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
                    places.Add((f[0], "extra", at, new Vector3(p0.x, e.YAt(s0) + EyeM, p0.y), new Vector3(at.x, e.YAt(s) + (back < 12f ? 0.2f : 1.5f), at.y)));
                    // (round 3) a SECTION: an elevation (orthographic, 25 m wide) from the road 30 m back, level, so the rail top's line either side of the road shows against the road's surface
                    {
                        float sS = Mathf.Clamp(s - Mathf.Sign(back) * 30f, 0f, e.length);
                        var pS = e.PointAt(sS);
                        float yS = e.YAt(s) + 0.3f;
                        places.Add((f[0] + "s", "section", at, new Vector3(pS.x, yS, pS.y), new Vector3(at.x, yS, at.y)));
                    }
                    // (round 2) and one from beside the track, past the pavement's edge, looking back at where the bed meets the road
                    {
                        CityRail.Way bw = null; int bi = -1; float bd = 60f * 60f;
                        foreach (var w in CityRail.Ways)
                        {
                            if (!w.Drawn || !w.solved || w.tunnel || w.p == null) continue;
                            if (at.x < w.min.x - 60f || at.y < w.min.y - 60f || at.x > w.max.x + 60f || at.y > w.max.y + 60f) continue;
                            for (int i = 0; i <= w.n; i++) { float d2 = (w.p[i] - at).sqrMagnitude; if (d2 < bd) { bd = d2; bw = w; bi = i; } }
                        }
                        if (bw != null)
                        {
                            var alongT = new Vector2(bw.nrm[bi].y, -bw.nrm[bi].x);
                            var c0 = bw.p[bi];
                            float half = e.width * 0.5f;
                            var ep = c0 + alongT * (half + 9f) + bw.nrm[bi] * 4f;
                            var lk = c0 + alongT * (half + 1.5f);
                            float gy = CityMeshes.SharedGroundAt(map, trims, bld, ep.x, ep.y);
                            places.Add((f[0] + "b", "beside the track", at, new Vector3(ep.x, Mathf.Max(gy, e.YAt(s)) + 1.7f, ep.y), new Vector3(lk.x, e.YAt(s) + 0.2f, lk.y)));
                        }
                    }

                }
                // (RAIL-1215) PSX_RAIL_EYES = "id,eyeX,eyeZ,lookX,lookZ[,up];...": a frame from any eye (the owner's own picture): the
                // eye `up` metres (1.1: a hood camera) over the road it stands on, or over the ground
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_RAIL_EYES") ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
                {
                    var f = item.Split(',');
                    if (f.Length < 5) continue;
                    var ep = new Vector2(float.Parse(f[1], inv), float.Parse(f[2], inv));
                    var lp = new Vector2(float.Parse(f[3], inv), float.Parse(f[4], inv));
                    float up = f.Length > 5 ? float.Parse(f[5], inv) : 1.1f;
                    float ey = map.NearestRoadPoint(ep, 12f, false, out int ei, out float s, out float dd) && dd < map.edges[ei].width * 0.5f + 0.5f ? map.edges[ei].YAt(s) : CityMeshes.SharedGroundAt(map, trims, bld, ep.x, ep.y);
                    float ly = CityMeshes.SharedGroundAt(map, trims, bld, lp.x, lp.y);
                    places.Add((f[0], "eye", lp, new Vector3(ep.x, ey + up, ep.y), new Vector3(lp.x, ly + 0.3f, lp.y)));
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

                // (round 3) one FILL and one CUT away from any road: the heavy-rail stations whose formation stands most over / under the
                // natural ground (within 2.5 m), no road within 30 m
                if (!string.IsNullOrEmpty(only) && (only.Split(',').Contains("fill1") || only.Split(',').Contains("cut1")))
                {
                    CityRail.Way wf = null, wc = null; int fi = -1, ci = -1; float fBest = 0.6f, cBest = -0.6f;
                    foreach (var w in CityRail.Ways)
                    {
                        if (w.kind != CityRail.KRail || !w.solved || w.isBridge || w.bridge || w.past == null || w.service != "-") continue;
                        for (int i = 20; i <= w.n - 20; i += 2)
                        {
                            if (w.st[i] != CityRail.StDress || w.past[i] < 1e6f) continue;
                            float dF = w.tor[i] - CityRail.TorOverBed - CityRail.BedRise - w.g[i];
                            if ((dF > fBest && dF < 2.5f) || (dF < cBest && dF > -2.5f))
                            {
                                // not among buildings: none within 45 m
                                bool built = false;
                                for (int dz = -1; dz <= 1 && !built; dz++)
                                    for (int dx = -1; dx <= 1 && !built; dx++)
                                    {
                                        var fl = map.FootprintsInTile(Mathf.FloorToInt(w.p[i].x / CityMeshes.TileSize) + dx, Mathf.FloorToInt(w.p[i].y / CityMeshes.TileSize) + dz);
                                        if (fl == null) continue;
                                        foreach (int fpi in fl) { var fp = map.footprints[fpi]; if (fp.pts != null && fp.pts.Length > 0 && (fp.pts[0] - w.p[i]).sqrMagnitude < 45f * 45f) { built = true; break; } }
                                    }
                                if (built) continue;
                            }
                            if (dF > fBest && dF < 2.5f) { fBest = dF; wf = w; fi = i; }
                            if (dF < cBest && dF > -2.5f) { cBest = dF; wc = w; ci = i; }
                        }
                    }
                    void AddSide(string id, CityRail.Way w, int i, float dF)
                    {
                        if (w == null) return;
                        var along = new Vector2(w.nrm[i].y, -w.nrm[i].x);
                        var ep = w.p[i] + w.nrm[i] * 11f - along * 20f;
                        float gy = CityMeshes.SharedGroundAt(map, trims, bld, ep.x, ep.y);
                        // (round 4) and an eye ON the track 18 m back (no tree stands on the bed or its earthwork)
                        { var et = w.p[i] - along * 18f; places.Add((id + "t", "earthwork", w.p[i], new Vector3(et.x, w.tor[Mathf.Clamp(i - 6, 0, w.n)] + 2.6f, et.y), new Vector3(w.p[i].x + along.x * 8f, w.tor[i], w.p[i].y + along.y * 8f))); }
                        places.Add((id, "earthwork", w.p[i], new Vector3(ep.x, Mathf.Max(gy, w.tor[i]) + 3.5f, ep.y), new Vector3(w.p[i].x, w.tor[i], w.p[i].y)));
                        log.Append(string.Format(inv, "PLACE {0}: w{1} i{2} ({3:0.0}, {4:0.0}) {5}: the formation {6:+0.00;-0.00} m against the natural ground\n", id, w.id, i, w.p[i].x, w.p[i].y, LL(w.p[i]), dF));
                    }
                    AddSide("fill1", wf, fi, fBest); AddSide("cut1", wc, ci, cBest);
                }
                // ---- (round 3) grades: the rail top's own line, OLD | round 2 | NEW ----
                if (Has("grades"))
                {
                    bool f0 = CityRail.FixOn, r0 = CityRail.Round2Look;
                    CityRail.FixOn = false; CityRail.Round2Look = false; RailGrades(map, trims, bld, log, LL, "OLD (PC125)");
                    CityRail.FixOn = true; CityRail.Round2Look = true; RailGrades(map, trims, bld, log, LL, "ROUND 2 (the solve's line; its mesh-time lift of up to 1 m is NOT in these numbers)");
                    CityRail.FixOn = true; CityRail.Round2Look = false; RailGrades(map, trims, bld, log, LL, "NEW");
                    CityRail.FixOn = f0; CityRail.Round2Look = r0; CityRail.Unsolve(); CityRail.SolveAll(map, trims, bld);
                }
                // ---- (round 4) holes: PSX_RAIL_HOLES=1 counts them in every tile the air census builds; the phase 'holes' counts the
                // tiles of the crossings in PSX_RAIL_PLACES alone, PC125 | round 2 | NEW, and (PSX_RAIL_HOLES_VARIANT=<place id>) that place
                // again with one cut switched off at a time ----
                holePlaces.Clear();
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_RAIL_PLACES") ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
                { var f = item.Split(','); if (f.Length >= 3) holePlaces.Add((f[0], new Vector2(float.Parse(f[1], inv), float.Parse(f[2], inv)))); }
                holesOn = System.Environment.GetEnvironmentVariable("PSX_RAIL_HOLES") == "1";
                if (Has("holes"))
                {
                    bool f0 = CityRail.FixOn, g0 = CityRail.GradeOn;
                    var tl = new HashSet<(int, int)>();
                    foreach (var pl in holePlaces) for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
                        tl.Add((Mathf.FloorToInt((pl.at.x + dx * 15f) / CityMeshes.TileSize), Mathf.FloorToInt((pl.at.y + dz * 15f) / CityMeshes.TileSize)));
                    void Run(string tag, IEnumerable<(int, int)> which)
                    {
                        CityRail.Unsolve(); CityRail.SolveAll(map, trims, bld);
                        foreach (var (tx, tz) in which)
                        {
                            var tm = CityMeshes.Build(map, trims, bld, tx, tz);
                            RailHolesTile(tm, tx, tz, tag);
                            foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.banks, tm.buildings, tm.structure, tm.rail }) if (m != null) Object.DestroyImmediate(m);
                        }
                    }
                    CityRail.On = true;
                    CityRail.FixOn = false; CityRail.GradeOn = false; Run("PC125", tl);
                    CityRail.FixOn = true; CityRail.GradeOn = false; Run("round2", tl);
                    CityRail.FixOn = true; CityRail.GradeOn = true; Run("NEW", tl);
                    string vid = System.Environment.GetEnvironmentVariable("PSX_RAIL_HOLES_VARIANT");
                    var vp = holePlaces.FirstOrDefault(q => q.id == vid);
                    if (!string.IsNullOrEmpty(vid) && vp.id == vid)
                    {
                        var keepPlaces = holePlaces.ToList(); holePlaces.Clear(); holePlaces.Add(vp);
                        var one = new HashSet<(int, int)>();
                        for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) one.Add((Mathf.FloorToInt((vp.at.x + dx * 15f) / CityMeshes.TileSize), Mathf.FloorToInt((vp.at.y + dz * 15f) / CityMeshes.TileSize)));
                        string[] names = { "ground", "paved ground", "walks", "median beds", "walk pavers", "banks" };
                        for (int b = 0; b < 6; b++) { CityMeshes.RailCutMask = 0x3F & ~(1 << b); Run("no cut of " + names[b], one); }
                        CityMeshes.RailCutMask = 0; Run("no cut at all", one);
                        CityMeshes.RailCutMask = 0x3F; CityRail.EndFaceOn = false; Run("no end face", one);
                        CityRail.EndFaceOn = true; CityRail.EarthOn = false; Run("no earth laid", one);
                        CityRail.EarthOn = true;
                        holePlaces.Clear(); holePlaces.AddRange(keepPlaces);
                    }
                    CityRail.FixOn = f0; CityRail.GradeOn = g0; CityRail.Unsolve(); CityRail.SolveAll(map, trims, bld);
                }
                // ---- (RAIL-1215) air: every drawn track part against the DRAWN surface under it ----
                if (Has("air"))
                {
                    bool airNewOnly = System.Environment.GetEnvironmentVariable("PSX_RAIL_AIR_PASS") == "new";   // PSX_RAIL_AB=fix with the census of NEW alone
                    if (railAB != "new" && !airNewOnly) { RailPass(0); RailAir(map, trims, bld, log, dir, LL, railAB == "r2" ? "R2" : railAB != null ? "OLD" : "ON"); }
                    if (railAB == "fix" || railAB == "new" || railAB == "r2") { RailPass(1); RailAir(map, trims, bld, log, dir, LL, "NEW", places); }
                    RailPass(1);
                }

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
                    int removedOnBed = 0, changedElsewhere = 0, keptOnBed = 0; var droppedBy = new int[2];
                    var stillOn = new List<string>(); var objRemoved = new Dictionary<string, int>(); var objChanged = new Dictionary<string, int>(); var removedPoleAt = new List<Vector2>();
                    string Key(CityTrees.Tree t) => string.Format(inv, "{0:0.00},{1:0.00},{2:0.00},{3},{4:0.00},{5:0.0}", t.foot.x, t.foot.z, t.foot.y, (int)t.species, t.h, t.yawDeg);
                    foreach (var (tx, tz) in tiles)
                    {
                        var lists = new List<CityTrees.Tree>[2];
                        var objs = new List<(string kind, string key, Vector2 foot, Vector2 foot2)>[2];
                        for (int pass = 0; pass < 2; pass++)
                        {
                            RailPass(pass);
                            var tm = CityMeshes.Build(map, trims, bld, tx, tz);
                            int dropped0 = CityRail.StatTreesDropped;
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
                            foreach (var t in tt.trees) { var tp = new Vector2(t.foot.x, t.foot.z); if (CityRail.OnBed(map, trims, bld, tp) || CityRail.OnSlope(map, trims, bld, tp, tx, tz)) onBed[pass]++; }
                            droppedBy[pass] += CityRail.StatTreesDropped - dropped0;
                        }
                        // (12-04 follow-up) every OFF tree off the bed must stand in ON exactly (place, height, species, yaw), and ON has nothing new
                        var onKeys = new HashSet<string>(lists[1].Select(Key));
                        var offKeys = new HashSet<string>(lists[0].Select(Key));
                        foreach (var t in lists[0])
                        {
                            var tq = new Vector2(t.foot.x, t.foot.z);
                            bool bed = CityRail.OnBed(map, trims, bld, tq) || CityRail.OnSlope(map, trims, bld, tq, tx, tz) || CityRail.OnTrack(tq);   // (round 3) or within the earthwork's reach by the map (the planter's own test)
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
                    log.Append($"TREES over {tiles.Count} track tiles: OFF {total[0]} trees, {onBed[0]} on a drawn bed | ON {total[1]} trees, {onBed[1]} on a bed. Removed from the bed: {removedOnBed}; trees changed anywhere else (moved, resized, new or gone off the bed): {changedElsewhere}. Trees the track took out as it planted (DropTrees): first pass {droppedBy[0]} | second pass {droppedBy[1]}\n");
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
                    if (railAB != null)
                    {
                        // (RAIL-1215) OLD | NEW: the rail step alone, each tile built once to solve its ways and then timed
                        log.Append("  (PSX_RAIL_AB: the rail step OLD | NEW: ms | tris | metres; the first build of a tile solves its ways and is not timed)\n");
                        var sum = new double[2]; var worstMs = new double[2]; var trisS = new long[2]; var worstT = new int[2]; var mS = new float[2];
                        for (int pass = 0; pass < 2; pass++)
                        {
                            RailPass(pass);
                            foreach (var (tx, tz) in pick)
                            {
                                CityMeshes.Build(map, trims, bld, tx, tz);
                                double r0b = CityRail.StatMs; int t0b = CityRail.StatTris; float m0b = CityRail.StatMetres;
                                CityMeshes.Build(map, trims, bld, tx, tz);
                                double rms = CityRail.StatMs - r0b; int tris = CityRail.StatTris - t0b; float mm = CityRail.StatMetres - m0b;
                                sum[pass] += rms; worstMs[pass] = System.Math.Max(worstMs[pass], rms); trisS[pass] += tris; worstT[pass] = System.Math.Max(worstT[pass], tris); mS[pass] += mm;
                            }
                        }
                        int nP = pick.Count;
                        log.Append(string.Format(inv, "  MEAN over {0} tiles: rail step OLD {1:0.00} ms (worst {2:0.00}) | NEW {3:0.00} ms (worst {4:0.00}); rail tris OLD {5:0} (worst {6}) | NEW {7:0} (worst {8}); track drawn OLD {9:0} m | NEW {10:0} m in all\n",
                            nP, sum[0] / nP, worstMs[0], sum[1] / nP, worstMs[1], (double)trisS[0] / nP, worstT[0], (double)trisS[1] / nP, worstT[1], mS[0], mS[1]));
                        pick.Clear();
                    }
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
                    if (nT > 0) log.Append(string.Format(inv, "  MEAN over {0} tiles: OFF {1:0.0} ms, ON {2:0.0} ms, rail {3:0.00} ms (worst {4:0.00}), rail tris {5:0} (worst {6}), {7:0} m a tile; {8:0} tris per km\n",
                        nT, sumOff / nT, sumOn / nT, sumRail / nT, worstD, (float)sumTris / nT, worstTris, sumM / nT, sumM > 0 ? sumTris / (sumM / 1000f) : 0));
                }

                // ---- rays ----
                if (Has("rays"))
                {
                    CityRail.On = true;
                    log.Append("RAYS at every at-grade crossing (lane lines 15 m each side, 0.1 m): largest step cm, walls, holes, rail collider\n");
                    // (round 6) PSX_RAIL_RAYS_NEAR="x,z,r": only the crossings within r metres of the point (a box check)
                    var raysNear = (System.Environment.GetEnvironmentVariable("PSX_RAIL_RAYS_NEAR") ?? "").Split(',');
                    bool raysBox = raysNear.Length == 3;
                    var raysInv = System.Globalization.CultureInfo.InvariantCulture;
                    Vector2 raysAt = raysBox ? new Vector2(float.Parse(raysNear[0], raysInv), float.Parse(raysNear[1], raysInv)) : Vector2.zero;
                    float raysR = raysBox ? float.Parse(raysNear[2], raysInv) : 0f;
                    int nX = 0, bad = 0, kerbX = 0;
                    var kerbList = new StringBuilder();
                    float worst = 0f;
                    foreach (var c in xs.Where(c => c.kind == "AT-GRADE" && c.edge >= 0 && (!raysBox || (c.at - raysAt).magnitude <= raysR)))
                    {
                        var e = map.edges[c.edge];
                        if (!map.NearestRoadPoint(c.at, 30f, false, out int ei, out float s, out _) || ei != c.edge) { s = 0f; ei = c.edge; }
                        float maxStep = 0f, offStep = 0f; int walls = 0, holes = 0;
                        int lanes = Mathf.Max(1, e.lanes);
                        for (int pass = 0; pass < 2; pass++)
                        {
                            RailPass(pass);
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
                            RailPass(pass);
                            string tag = railAB != null ? (pass == 1 ? "NEW" : railAB == "r2" ? "R2" : "OLD") : (pass == 1 ? "ON" : "OFF"); if (railAB == "old" && pass == 1) continue; if (railAB == "new" && pass == 0) continue; if (pass == 0 && System.Environment.GetEnvironmentVariable("PSX_RAIL_FRAMES_PASS") == "new") continue;
                            world.EnsureRing(pl.eye, 1);
                            world.EnsureRing(new Vector3(pl.at.x, 0f, pl.at.y), 1);
                            if (Has("frames")) { Noon(); if (pl.kind == "section") ShootSection(dir, $"{pl.id}_drv_{tag}", pl.eye, Quaternion.LookRotation(pl.look - pl.eye)); else ShootW(dir, $"{pl.id}_drv_{tag}", pl.eye, Quaternion.LookRotation(pl.look - pl.eye), 0f, 1920, 1080); }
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
            finally { CityRail.On = keepOn; CityRail.FixOn = keepFix; CityRail.Round2Look = keepR2; CityRail.AirProbe = null; Object.DestroyImmediate(go); }
            RailHolesReport(log, dir);
            File.WriteAllText(Path.Combine(dir, "rail_probe.txt"), log.ToString());
            Debug.Log("[CityRail]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>
        /// (RAIL-1215 round 3) THE RAIL TOP'S OWN LINE, per kind of line, from the solve (every drawn piece, bridges too): the steepest
        /// grade between two stations, the greatest change of grade from one 3 m piece to the next, the greatest change of rail-top
        /// height within 9 m (three stations) outside a level crossing's pavement, and the step where two ways meet end to end.
        /// Limits counted: grade 2 % heavy rail, 4 % light rail; change of grade 0.5 % a station (the coordinator's) and the tighter one
        /// the curves are laid out to (0.2 % heavy, 0.5 % light); 0.10 m within 9 m of a pavement edge; 2 cm at a join. A streetcar in a
        /// lane follows its street: listed, no limit.
        /// </summary>
        static void RailGrades(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, StringBuilder log, System.Func<Vector2, string> LL, string tag)
        {
            var inv = CultureInfo.InvariantCulture;
            CityRail.On = true; CityRail.Unsolve(); CityRail.SolveAll(map, trims, bld);
            string[] kn = { "heavy rail", "light rail", "streetcar" };
            float[] gLim = { 0.02f, 0.04f, 9f }, cLim2 = { 0.002f, 0.005f, 9f };
            var gMax = new float[3]; var cMax = new float[3]; var eMax = new float[3]; var jMax = new float[3];
            var nPc = new int[3]; var gOver = new int[3]; var cOver = new int[3]; var cOver2 = new int[3]; var nX = new int[3]; var eOver = new int[3]; var nJ = new int[3]; var jOver = new int[3];
            var worstG = new List<(float g, CityRail.Way w, int i)>(); var worstE = new List<(float d, CityRail.Crossing c)>(); var worstJ = new List<(float d, CityRail.Way w, int end, CityRail.Way o, int io)>(); int jStruct = 0;
            foreach (var w in CityRail.Ways)
            {
                if (!w.Drawn || !w.solved || w.tunnel || w.tor == null) continue;
                int k = w.kind == CityRail.KRail ? 0 : w.kind == CityRail.KLight ? 1 : 2;
                float gPrev = float.NaN;
                for (int i = 0; i < w.n; i++)
                {
                    if (w.st[i] == CityRail.StNone || w.st[i + 1] == CityRail.StNone) { gPrev = float.NaN; continue; }
                    float L = Vector2.Distance(w.p[i], w.p[i + 1]);
                    if (L < 0.5f) { gPrev = float.NaN; continue; }
                    float g = (w.tor[i + 1] - w.tor[i]) / L;
                    nPc[k]++;
                    if (Mathf.Abs(g) > gMax[k]) gMax[k] = Mathf.Abs(g);
                    if (Mathf.Abs(g) > gLim[k]) { gOver[k]++; worstG.Add((Mathf.Abs(g), w, i)); }
                    if (!float.IsNaN(gPrev))
                    {
                        float dg = Mathf.Abs(g - gPrev);
                        if (dg > cMax[k]) cMax[k] = dg;
                        if (dg > 0.005f) cOver[k]++;
                        if (dg > cLim2[k]) cOver2[k]++;
                    }
                    gPrev = g;
                }
                foreach (var c in w.xings)
                {
                    if (c.kind != "AT-GRADE" || w.st[(c.i0 + c.i1) / 2] != CityRail.StCross) continue;
                    float d = 0f;
                    for (int q = 1; q <= 3; q++)
                    {
                        int a = c.i0 - q, b = c.i1 + q;
                        if (a >= 0 && w.st[a] != CityRail.StNone) d = Mathf.Max(d, Mathf.Abs(w.tor[a] - w.tor[c.i0]));
                        if (b <= w.n && w.st[b] != CityRail.StNone) d = Mathf.Max(d, Mathf.Abs(w.tor[b] - w.tor[c.i1]));
                    }
                    nX[k]++;
                    if (d > eMax[k]) eMax[k] = d;
                    if (d > 0.10f) { eOver[k]++; worstE.Add((d, c)); }
                }
                for (int end = 0; end < 2; end++)
                {
                    int ie = end == 0 ? 0 : w.n;
                    if (w.st[ie] == CityRail.StNone) continue;
                    Vector2 q = w.p[ie];
                    foreach (var o in CityRail.Ways)
                    {
                        if (o == w || o.id < w.id || !o.Drawn || !o.solved || o.tunnel || o.tor == null) continue;
                        if (q.x < o.min.x - 2f || q.y < o.min.y - 2f || q.x > o.max.x + 2f || q.y > o.max.y + 2f) continue;
                        for (int oe = 0; oe < 2; oe++)
                        {
                            int io = oe == 0 ? 0 : o.n;
                            if (o.st[io] == CityRail.StNone || (o.p[io] - q).sqrMagnitude > 2.25f) continue;
                            float d = Mathf.Abs(o.tor[io] - w.tor[ie]);
                            // (round 4) an end on a structure (a rail bridge's deck) is not a join of two tracks on the ground
                            if (o.bridge || o.isBridge || w.bridge || w.isBridge) { if (d > 0.02f) jStruct++; continue; }
                            nJ[k]++;
                            if (d > jMax[k]) jMax[k] = d;
                            if (d > 0.02f) { jOver[k]++; worstJ.Add((d, w, end, o, io)); }
                        }
                    }
                }
            }
            log.Append($"RAIL TOP {tag}\n");
            for (int k = 0; k < 3; k++)
                log.Append(string.Format(inv, "  {0,-10}: {1} pieces | steepest grade {2:0.00} %, over {3:0} %: {4} | greatest change of grade a station {5:0.00} %, over 0.5 %: {6}, over {7:0.0} %: {8} | {9} level crossings: greatest change of rail top within 9 m of the pavement {10:0.00} m, over 0.10 m: {11} | {12} joins of two ways: greatest step {13:0.000} m, over 2 cm: {14}\n",
                    kn[k], nPc[k], gMax[k] * 100f, gLim[k] > 1f ? 0f : gLim[k] * 100f, k == 2 ? 0 : gOver[k], cMax[k] * 100f, cOver[k], cLim2[k] > 1f ? 0f : cLim2[k] * 100f, k == 2 ? 0 : cOver2[k], nX[k], eMax[k], eOver[k], nJ[k], jMax[k], jOver[k]));
            // (round 4) the ten worst WAYS, each with the two fixed points its worst piece lies between (a level crossing's road, a way's
            // end: tied to another way, or free)
            string Fixed(CityRail.Way w, int i, int dir, out int at, out float y)
            {
                for (int k = i; k >= 0 && k <= w.n; k += dir)
                {
                    if (w.st[k] == CityRail.StCross || w.st[k] == CityRail.StEmbed)
                    {
                        at = k; y = w.tor[k];
                        var c = w.xings.FirstOrDefault(q => k >= q.i0 - 1 && k <= q.i1 + 1);
                        return "crossing '" + (c != null ? c.road : "?") + "'";
                    }
                    if (w.st[k] == CityRail.StNone) { at = k; y = w.tor[Mathf.Clamp(k - dir, 0, w.n)]; return "a gap (a deck, a bridge, a fault)"; }
                }
                at = dir < 0 ? 0 : w.n; y = w.tor[at];
                return "the way's " + (dir < 0 ? "start" : "end") + " (" + w.n + " stations long)";
            }
            foreach (var x in worstG.GroupBy(x => x.w).Select(gp => gp.OrderByDescending(q => q.g).First()).OrderByDescending(x => x.g).Take(tag == "NEW" ? 10 : 4))
            {
                string fa = Fixed(x.w, x.i, -1, out int ia, out float ya), fb = Fixed(x.w, x.i + 1, 1, out int ib, out float yb);
                float dist = Mathf.Max(1f, (ib - ia) * (x.w.length / x.w.n));
                log.Append(string.Format(inv, "    grade {0:0.0} % | {1} w{2} i{3} | {4:0.0}, {5:0.0} | {6} | between {7} (i{8}, {9:0.00}) and {10} (i{11}, {12:0.00}): {13:0} m apart, {14:+0.00;-0.00} m = {15:0.0} %\n", x.g * 100f, CityRail.KindName(x.w.kind), x.w.id, x.i, x.w.p[x.i].x, x.w.p[x.i].y, LL(x.w.p[x.i]), fa, ia, ya, fb, ib, yb, dist, yb - ya, Mathf.Abs(yb - ya) / dist * 100f));
            }
            foreach (var x in worstE.OrderByDescending(x => x.d).Take(8))
                log.Append(string.Format(inv, "    crossing {0:0.00} m within 9 m | {1} w{2} | {3:0.0}, {4:0.0} | {5} '{6}'\n", x.d, CityRail.KindName(x.c.way.kind), x.c.way.id, x.c.at.x, x.c.at.y, LL(x.c.at), x.c.road));
            log.Append($"    (joins where one end is on a rail bridge, not counted above: {jStruct} over 2 cm)\n");
            string StName(byte s) => s == CityRail.StDress ? "bed" : s == CityRail.StCross ? "IN A CROSSING" : s == CityRail.StEmbed ? "in a street" : "not drawn";
            foreach (var x in worstJ.OrderByDescending(x => x.d).Take(tag == "NEW" ? 16 : 6))
            {
                int ie = x.end == 0 ? 0 : x.w.n;
                var q = x.w.p[ie];
                int room = 0, stp = x.io == 0 ? 1 : -1; while (room < x.o.n && x.o.st[x.io + stp * (room + 1)] == CityRail.StDress) room++;
                int roomW = 0, stw = x.end == 0 ? 1 : -1; while (roomW < x.w.n && x.w.st[ie + stw * (roomW + 1)] == CityRail.StDress) roomW++;
                log.Append(string.Format(inv, "    join {0:0.000} m | {1} w{2} end {3} ({7}, rail top {8:0.00}, {9} stations of bed to its next fixed point) with w{10} end {11} ({12}, rail top {13:0.00}, {14} stations) | {4:0.0}, {5:0.0} | {6}\n", x.d, CityRail.KindName(x.w.kind), x.w.id, x.end, q.x, q.y, LL(q), StName(x.w.st[ie]), x.w.tor[ie], roomW, x.o.id, x.io == 0 ? 0 : 1, StName(x.o.st[x.io]), x.o.tor[x.io], room));
            }
        }

        /// <summary>(round 3) A SECTION of a crossing: an elevation from the road, no perspective, 36 m wide and 3 m tall (heights drawn
        /// 4 times larger than lengths), of the slab of world 18 to 44 m ahead (the eye stands 30 m before the rails): the rail top's
        /// line either side of the road against the road's surface, without the street's furniture in front.</summary>
        static void ShootSection(string dir, string name, Vector3 pos, Quaternion rot)
        {
            const int W = 1920, H = 1080;
            var camGO = new GameObject("~railSection");
            var cam = camGO.AddComponent<Camera>();
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.72f, 0.78f, 0.86f);
            cam.orthographic = true;
            cam.nearClipPlane = 18f; cam.farClipPlane = 44f;
            cam.projectionMatrix = Matrix4x4.Ortho(-18f, 18f, -1.5f, 1.5f, 18f, 44f);
            var rt = new RenderTexture(W, H, 24);
            cam.targetTexture = rt;
            // (round 4) only the ground, the roads, their kerbs and banks, and the track: the street's furniture, signs, signals, trees
            // and buildings are hidden for this one picture
            var hidden = new List<Renderer>();
            var keep = new HashSet<string> { "Ground", "Roads", "Rail", "Kerbs", "Banks" };
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
                if (r.enabled && !keep.Contains(r.gameObject.name)) { r.enabled = false; hidden.Add(r); }
            cam.Render();
            foreach (var r in hidden) if (r != null) r.enabled = true;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex); Object.DestroyImmediate(rt); Object.DestroyImmediate(camGO);
        }

        // ---- (RAIL-1215 round 4) THE HOLE DETECTOR -------------------------------------------------------------
        struct HoleTally { public long pts, holes, steps; }
        static bool holesOn;
        static readonly Dictionary<string, HoleTally> holeTotals = new Dictionary<string, HoleTally>();
        static readonly Dictionary<string, Dictionary<string, HoleTally>> holeAt = new Dictionary<string, Dictionary<string, HoleTally>>();
        static readonly List<(string id, Vector2 at)> holePlaces = new List<(string id, Vector2 at)>();
        static readonly Dictionary<string, List<string>> holeLists = new Dictionary<string, List<string>>();
        static byte[] hMark; static float[] hD2, hRef, hTop; static List<int>[] hGrid;
        static readonly List<Vector3> hTv = new List<Vector3>(1 << 17); static readonly List<bool> hFlat = new List<bool>(1 << 15);

        /// <summary>One built tile: rays straight down on a 0.5 m grid over every drawn track's corridor and 8 m each side (15 m round the
        /// track within 15 m of a crossing, which takes in the road's edges there). HOLE: a ray that meets no surface of any of the
        /// tile's meshes. OPEN STEP: two grid points 0.5 m apart whose top surfaces (not more than 3 m over the rail top: a deck
        /// overhead is not one) differ by over 0.25 m with no face between them (a level line from one to the other at the middle
        /// height meets no triangle): the sky shows under the upper surface's edge.</summary>
        static void RailHolesTile(CityMeshes.TileMeshes tm, int tx, int tz, string tag)
        {
            const float G = 0.5f, Cell = 2f; float T = CityMeshes.TileSize; int NG = Mathf.RoundToInt(T / G), N = Mathf.CeilToInt(T / Cell);
            var tmin = new Vector2(tx * T, tz * T);
            if (hMark == null)
            {
                hMark = new byte[NG * NG]; hD2 = new float[NG * NG]; hRef = new float[NG * NG]; hTop = new float[NG * NG];
                hGrid = new List<int>[N * N]; for (int i = 0; i < hGrid.Length; i++) hGrid[i] = new List<int>(8);
            }
            System.Array.Clear(hMark, 0, hMark.Length);
            for (int i = 0; i < hD2.Length; i++) hD2[i] = float.MaxValue;
            bool any = false;
            foreach (var w in CityRail.Ways)
            {
                if (!w.Drawn || w.tunnel || !w.solved || w.p == null || w.tor == null || w.isBridge) continue;
                if (w.max.x < tmin.x - 16f || w.min.x > tmin.x + T + 16f || w.max.y < tmin.y - 16f || w.min.y > tmin.y + T + 16f) continue;
                for (int i = 0; i <= w.n; i++)
                {
                    if (w.st[i] == CityRail.StNone) continue;
                    var p = w.p[i];
                    if (p.x < tmin.x - 16f || p.x > tmin.x + T + 16f || p.y < tmin.y - 16f || p.y > tmin.y + T + 16f) continue;
                    float r = 10.5f;
                    for (int k = Mathf.Max(0, i - 5); k <= Mathf.Min(w.n, i + 5); k++) if (w.st[k] == CityRail.StCross) { r = 15f; break; }
                    int x0 = Mathf.Max(0, Mathf.CeilToInt((p.x - r - tmin.x) / G - 0.5f)), x1 = Mathf.Min(NG - 1, Mathf.FloorToInt((p.x + r - tmin.x) / G - 0.5f));
                    int z0 = Mathf.Max(0, Mathf.CeilToInt((p.y - r - tmin.y) / G - 0.5f)), z1 = Mathf.Min(NG - 1, Mathf.FloorToInt((p.y + r - tmin.y) / G - 0.5f));
                    for (int gz = z0; gz <= z1; gz++)
                        for (int gx = x0; gx <= x1; gx++)
                        {
                            float dx = tmin.x + (gx + 0.5f) * G - p.x, dz = tmin.y + (gz + 0.5f) * G - p.y, d2 = dx * dx + dz * dz;
                            if (d2 > r * r) continue;
                            int id = gz * NG + gx;
                            hMark[id] = 1; any = true;
                            if (d2 < hD2[id]) { hD2[id] = d2; hRef[id] = w.tor[i]; }
                        }
                }
            }
            if (!any) return;
            hTv.Clear(); hFlat.Clear(); foreach (var l in hGrid) l.Clear();
            foreach (var m in new[] { tm.ground, tm.roads, tm.kerbs, tm.banks, tm.structure, tm.rail, tm.buildings, tm.barriers })
            {
                if (m == null) continue;
                var vs = m.vertices;
                for (int sub = 0; sub < m.subMeshCount; sub++)
                {
                    var ts = m.GetTriangles(sub);
                    for (int k = 0; k + 2 < ts.Length; k += 3)
                    {
                        Vector3 a = vs[ts[k]] + tm.origin, b = vs[ts[k + 1]] + tm.origin, c = vs[ts[k + 2]] + tm.origin;
                        float xa = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), xb = Mathf.Max(a.x, Mathf.Max(b.x, c.x)), za = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), zb = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                        if (xb < tmin.x || xa > tmin.x + T || zb < tmin.y || za > tmin.y + T) continue;
                        int x0 = Mathf.Clamp(Mathf.FloorToInt((xa - tmin.x) / Cell), 0, N - 1), x1 = Mathf.Clamp(Mathf.FloorToInt((xb - tmin.x) / Cell), 0, N - 1);
                        int z0 = Mathf.Clamp(Mathf.FloorToInt((za - tmin.y) / Cell), 0, N - 1), z1 = Mathf.Clamp(Mathf.FloorToInt((zb - tmin.y) / Cell), 0, N - 1);
                        // only the cells the corridor's points lie in
                        bool used = false;
                        for (int gz = z0; gz <= z1 && !used; gz++) for (int gx = x0; gx <= x1 && !used; gx++)
                        {
                            int px0 = gx * 4, pz0 = gz * 4;
                            for (int q = 0; q < 16 && !used; q++) { int pid = (pz0 + (q >> 2)) * NG + px0 + (q & 3); if (pid < hMark.Length && hMark[pid] != 0) used = true; }
                        }
                        if (!used) continue;
                        int idx = hFlat.Count;
                        float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
                        hTv.Add(a); hTv.Add(b); hTv.Add(c); hFlat.Add(Mathf.Abs(area) >= 1e-4f);
                        for (int gz = z0; gz <= z1; gz++) for (int gx = x0; gx <= x1; gx++) hGrid[gz * N + gx].Add(idx);
                    }
                }
            }
            if (!holeTotals.TryGetValue(tag, out var tot)) tot = default;
            if (!holeAt.TryGetValue(tag, out var at)) holeAt[tag] = at = new Dictionary<string, HoleTally>();
            if (!holeLists.TryGetValue(tag, out var list)) holeLists[tag] = list = new List<string>();
            var inv = CultureInfo.InvariantCulture;
            void Count(Vector2 q, int kind)
            {
                if (kind == 0) tot.pts++; else if (kind == 1) tot.holes++; else tot.steps++;
                foreach (var pl in holePlaces)
                {
                    if ((pl.at - q).sqrMagnitude > 15f * 15f) continue;
                    at.TryGetValue(pl.id, out var t);
                    if (kind == 0) t.pts++; else if (kind == 1) t.holes++; else t.steps++;
                    at[pl.id] = t;
                }
                if (kind != 0 && list.Count < 4000) list.Add(string.Format(inv, "{0}\t{1}\t{2:0.00}\t{3:0.00}", tag, kind == 1 ? "hole" : "step", q.x, q.y));
            }
            for (int gz = 0; gz < NG; gz++)
                for (int gx = 0; gx < NG; gx++)
                {
                    int id = gz * NG + gx;
                    if (hMark[id] == 0) continue;
                    float px = tmin.x + (gx + 0.5f) * G, pz = tmin.y + (gz + 0.5f) * G;
                    bool cov = false; float top = float.NaN, lim = hRef[id] + 3f;
                    foreach (int idx in hGrid[(gz >> 2) * N + (gx >> 2)])
                    {
                        if (!hFlat[idx]) continue;
                        Vector3 a = hTv[idx * 3], b = hTv[idx * 3 + 1], c = hTv[idx * 3 + 2];
                        float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                        float l1 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / d;
                        float l2 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / d;
                        float l3 = 1f - l1 - l2;
                        if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) continue;
                        cov = true;
                        float y = l1 * a.y + l2 * b.y + l3 * c.y;
                        if (y <= lim && (float.IsNaN(top) || y > top)) top = y;
                    }
                    hTop[id] = top;
                    Count(new Vector2(px, pz), 0);
                    if (!cov) { Count(new Vector2(px, pz), 1); hMark[id] = 2; }
                }
            for (int gz = 0; gz < NG; gz++)
                for (int gx = 0; gx < NG; gx++)
                {
                    int id = gz * NG + gx;
                    if (hMark[id] != 1 || float.IsNaN(hTop[id])) continue;
                    for (int dir = 0; dir < 2; dir++)
                    {
                        int nx = gx + (dir == 0 ? 1 : 0), nz = gz + (dir == 0 ? 0 : 1);
                        if (nx >= NG || nz >= NG) continue;
                        int jd = nz * NG + nx;
                        if (hMark[jd] != 1 || float.IsNaN(hTop[jd]) || Mathf.Abs(hTop[jd] - hTop[id]) <= 0.25f) continue;
                        float my = 0.5f * (hTop[id] + hTop[jd]);
                        var o = new Vector3(tmin.x + (gx + 0.5f) * G, my, tmin.y + (gz + 0.5f) * G);
                        var e = new Vector3(tmin.x + (nx + 0.5f) * G, my, tmin.y + (nz + 0.5f) * G);
                        bool closed = false;
                        for (int pass = 0; pass < 2 && !closed; pass++)
                        {
                            int cg = pass == 0 ? (gz >> 2) * N + (gx >> 2) : (nz >> 2) * N + (nx >> 2);
                            if (pass == 1 && cg == (gz >> 2) * N + (gx >> 2)) break;
                            foreach (int idx in hGrid[cg]) if (SegTri(o, e, hTv[idx * 3], hTv[idx * 3 + 1], hTv[idx * 3 + 2])) { closed = true; break; }
                        }
                        if (!closed) Count(new Vector2(0.5f * (o.x + e.x), 0.5f * (o.z + e.z)), 2);
                    }
                }
            holeTotals[tag] = tot;
        }

        static bool SegTri(Vector3 o, Vector3 e, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 d = e - o, e1 = b - a, e2 = c - a, h = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, h);
            if (Mathf.Abs(det) < 1e-9f) return false;
            float f = 1f / det; Vector3 s = o - a;
            float u = f * Vector3.Dot(s, h);
            if (u < -0.02f || u > 1.02f) return false;
            Vector3 q = Vector3.Cross(s, e1);
            float v = f * Vector3.Dot(d, q);
            if (v < -0.02f || u + v > 1.04f) return false;
            float t = f * Vector3.Dot(e2, q);
            return t >= -0.02f && t <= 1.02f;
        }

        static void RailHolesReport(StringBuilder log, string dir)
        {
            if (holeTotals.Count == 0) return;
            log.Append("HOLES (rays straight down on a 0.5 m grid over the corridor and 8 m each side, 15 m round the track at a crossing; a HOLE = no surface of any mesh under the ray; an OPEN STEP = two points 0.5 m apart, tops over 0.25 m apart, no face between):\n");
            foreach (var kv in holeTotals) log.Append($"  {kv.Key,-10}: points {kv.Value.pts}, HOLES {kv.Value.holes}, OPEN STEPS {kv.Value.steps}\n");
            if (holePlaces.Count > 0)
            {
                log.Append("  by crossing (within 15 m of it), holes / open steps:\n");
                foreach (var pl in holePlaces)
                {
                    var sb = new StringBuilder($"    {pl.id}:");
                    foreach (var kv in holeAt) { kv.Value.TryGetValue(pl.id, out var t); sb.Append($"  {kv.Key} {t.holes} / {t.steps} (of {t.pts})"); }
                    log.Append(sb.Append('\n').ToString());
                }
            }
            var all = new List<string> { "pass\tkind\tx\tz" };
            foreach (var kv in holeLists) all.AddRange(kv.Value);
            File.WriteAllLines(Path.Combine(dir, "rail_holes.tsv"), all);
        }

        static string railAB;
        static readonly HashSet<int> railBldOld = new HashSet<int>();
        /// <summary>(RAIL-1215) A two-pass phase's switch: the track OFF | ON, or (PSX_RAIL_AB) the track on and
        /// PSX_CITY_RAILFIX off | on, every way solved again when it changes.</summary>
        static void RailPass(int pass)
        {
            if (railAB == null) { CityRail.On = pass == 1; return; }
            CityRail.On = true;
            if (railAB == "r2")
            {
                // (round 3) round 2's look | NEW, the fix on in both
                bool want2 = pass == 0;
                if (!CityRail.FixOn || CityRail.Round2Look != want2) { CityRail.FixOn = true; CityRail.Round2Look = want2; CityRail.Unsolve(); }
                return;
            }
            if (CityRail.FixOn != (pass == 1)) { CityRail.FixOn = pass == 1; CityRail.Unsolve(); }
        }

        /// <summary>
        /// (RAIL-1215, the owner 12-15: "railroad tracks floating in the air all over town") THE AIR CENSUS. Every tile the
        /// drawn kinds of line run through is built (CityMeshes.Build) and every drawn track part's underside, as CityRail
        /// emitted it (CityRail.AirProbe: shoulder toes, bed edges, bare rails, crossing panels, flush heads, median kerb feet,
        /// the bed's open ends), is measured against the DRAWN surface under it: the tile's own ground, roads, kerbs, banks and
        /// structure meshes (the highest one not more than 2.5 m over the part, so a deck overhead does not count). A station
        /// (3 m of track) is IN THE AIR when any part of it stands more than 5 cm over that surface, UNDER when the surface
        /// stands more than 5 cm over a bed edge, a rail or a flush part. PSX_RAIL_AIR_SCOPE=sample: the tiles within 6 km of
        /// University City and an even 150 of the rest (the whole-city run prints that sample's totals too).
        /// </summary>
        static void RailAir(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, StringBuilder log, string dir, System.Func<Vector2, string> LL, string tag, List<(string id, string kind, Vector2 at, Vector3 eye, Vector3 look)> places = null)
        {
            var inv = CultureInfo.InvariantCulture;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            CityRail.On = true;
            CityRail.SolveAll(map, trims, bld);
            float T = CityMeshes.TileSize;
            var tiles = new List<(int x, int z)>(); var seenT = new HashSet<(int, int)>();
            var bridgeEnds = new List<Vector2>();
            foreach (var w in CityRail.Ways.OrderBy(w => w.id))
            {
                if (!w.Drawn || w.tunnel || !w.solved || w.p == null) continue;
                if (w.bridge) { bridgeEnds.Add(w.pts[0]); bridgeEnds.Add(w.pts[w.pts.Length - 1]); }
                for (int i = 0; i <= w.n; i++)
                {
                    var key = (Mathf.FloorToInt(w.p[i].x / T), Mathf.FloorToInt(w.p[i].y / T));
                    if (seenT.Add(key)) tiles.Add(key);
                }
            }
            // the sample: within 6 km of University City, and an even 150 of the rest
            var uc = new Vector2(5700f, 12300f);
            var sample = new HashSet<(int, int)>();
            var rest = new List<(int x, int z)>();
            foreach (var t in tiles) { if ((new Vector2((t.x + 0.5f) * T, (t.z + 0.5f) * T) - uc).magnitude <= 6000f) sample.Add(t); else rest.Add(t); }
            int nearN = sample.Count;
            for (int q = 0; q < 150 && rest.Count > 0; q++) sample.Add(rest[(int)((long)q * rest.Count / 150)]);
            bool sampleOnly = System.Environment.GetEnvironmentVariable("PSX_RAIL_AIR_SCOPE") == "sample";
            string onlyT = System.Environment.GetEnvironmentVariable("PSX_RAIL_AIR_TILES");   // "tx,tz;tx,tz": these tiles alone
            HashSet<(int, int)> onlySet = null;
            if (!string.IsNullOrEmpty(onlyT)) { onlySet = new HashSet<(int, int)>(); foreach (var it in onlyT.Split(';')) { var f = it.Split(','); if (f.Length == 2) onlySet.Add((int.Parse(f[0]), int.Parse(f[1]))); } }

            const float Cell = 8f; int N = Mathf.CeilToInt(T / Cell);
            var grid = new List<int>[N * N]; for (int i = 0; i < grid.Length; i++) grid[i] = new List<int>(16);
            var tv = new List<Vector3>(1 << 16); var tk = new List<byte>(1 << 14); var tslot = new List<short>(1 << 14);
            // (round 2) a bed whose top stands over a surface of the roads mesh: the slot of that surface and how far under the bed's top it lies
            var laneInfo = new Dictionary<(long, int), (short slot, float gap)>();
            var underBy = new Dictionary<string, int>();
            string[] partName0 = { "shoulder toe", "bed edge", "bare rail", "crossing panel", "flush rail head", "median kerb foot", "bed end", "bed top at the rails" };
            var probe = new List<CityRail.AirSample>(8192);
            var st = new Dictionary<(long, int), (float air, byte airPart, float under, byte underPart, float end, Vector2 p, CityRail.Way w, bool inSample, byte surf, float bench, bool lane)>();
            int built = 0, holes = 0, samples = 0, outside = 0;
            // a station on a tile's edge is drawn by two tiles (each its own piece): the bed's top there as each drew it
            var seatIn = new Dictionary<(long, int), float>(); var seatOut = new Dictionary<(long, int), float>();
            string[] surfName = { "ground", "road", "kerb", "bank", "structure" };
            foreach (var (tx, tz) in tiles)
            {
                if (sampleOnly && !sample.Contains((tx, tz))) continue;
                if (onlySet != null && !onlySet.Contains((tx, tz))) continue;
                probe.Clear();
                CityRail.AirProbe = probe;
                CityMeshes.TileMeshes tm;
                try { tm = CityMeshes.Build(map, trims, bld, tx, tz); } finally { CityRail.AirProbe = null; }
                built++;
                if (holesOn) RailHolesTile(tm, tx, tz, tag);
                if (probe.Count > 0)
                {
                    tv.Clear(); tk.Clear(); tslot.Clear(); foreach (var l in grid) l.Clear();
                    var tmin = new Vector2(tx * T, tz * T);
                    var meshes = new[] { tm.ground, tm.roads, tm.kerbs, tm.banks, tm.structure };
                    for (int mi = 0; mi < meshes.Length; mi++)
                    {
                        var m = meshes[mi];
                        if (m == null) continue;
                        var vs = m.vertices;
                        var slotsOf = mi == 0 ? tm.groundSlots : mi == 1 ? tm.roadSlots : null;
                        for (int sub = 0; sub < m.subMeshCount; sub++)
                        {
                        var ts = m.GetTriangles(sub);
                        short slotOf = slotsOf != null && sub < slotsOf.Length ? (short)(int)slotsOf[sub] : (short)-1;
                        for (int k = 0; k + 2 < ts.Length; k += 3)
                        {
                            Vector3 a = vs[ts[k]] + tm.origin, b = vs[ts[k + 1]] + tm.origin, c = vs[ts[k + 2]] + tm.origin;
                            float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
                            if (Mathf.Abs(area) >= 1e-4f) tslot.Add(slotOf);
                            if (Mathf.Abs(area) < 1e-4f) continue;
                            int idx = tk.Count;
                            tv.Add(a); tv.Add(b); tv.Add(c); tk.Add((byte)mi);
                            int x0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - tmin.x) / Cell), 0, N - 1);
                            int x1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - tmin.x) / Cell), 0, N - 1);
                            int z0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - tmin.y) / Cell), 0, N - 1);
                            int z1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - tmin.y) / Cell), 0, N - 1);
                            for (int gz = z0; gz <= z1; gz++) for (int gx = x0; gx <= x1; gx++) grid[gz * N + gx].Add(idx);
                        }
                        }
                    }
                    bool inS = sample.Contains((tx, tz));
                    foreach (var s in probe)
                    {
                        int gx = Mathf.FloorToInt((s.p.x - tmin.x) / Cell), gz = Mathf.FloorToInt((s.p.y - tmin.y) / Cell);
                        if (s.part == CityRail.PSeat && s.side == 0) { if (gx < 0 || gz < 0 || gx >= N || gz >= N) seatOut[(s.w.id, s.i)] = s.y; else seatIn[(s.w.id, s.i)] = s.y; }
                        if (gx < 0 || gz < 0 || gx >= N || gz >= N) { outside++; continue; }
                        // the highest drawn surface not more than 2.5 m over the part (a deck overhead stands 4.3 m or more over the line)
                        float top = float.NaN; byte topK = 0; short topSlot = -1;
                        foreach (int idx in grid[gz * N + gx])
                        {
                            Vector3 a = tv[idx * 3], b = tv[idx * 3 + 1], c = tv[idx * 3 + 2];
                            float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                            if (Mathf.Abs(d) < 1e-8f) continue;
                            float l1 = ((b.z - c.z) * (s.p.x - c.x) + (c.x - b.x) * (s.p.y - c.z)) / d;
                            float l2 = ((c.z - a.z) * (s.p.x - c.x) + (a.x - c.x) * (s.p.y - c.z)) / d;
                            float l3 = 1f - l1 - l2;
                            if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) continue;
                            float y = l1 * a.y + l2 * b.y + l3 * c.y;
                            if (y > s.y + 2.5f) continue;
                            if (float.IsNaN(top) || y > top) { top = y; topK = tk[idx]; topSlot = tslot[idx]; }
                        }
                        samples++;
                        if (float.IsNaN(top)) { holes++; continue; }
                        float gap = s.y - top;
                        float air = 0f, under = 0f, end = 0f, bench = 0f; bool laneHit = false;
                        switch (s.part)
                        {
                            case CityRail.PToe: case CityRail.PKerb: air = gap; break;
                            case CityRail.PEdge: bench = -gap; break;
                            case CityRail.PSeat: under = -gap; if (topK == 1 && gap > 0.02f) laneHit = true; break;   // UNVERIFIED (RAIL-1215): meant as "a bed in a lane"; it read 1,484 and then 33,114 stations on two runs of nearly the same code and was not explained
                            case CityRail.PRail: air = gap; under = -gap - 0.04f; break;
                            case CityRail.PPanel: case CityRail.PHead: air = gap; under = -gap; break;
                            case CityRail.PEnd: end = gap; break;
                        }
                        var key = (s.w.id, s.i);
                        st.TryGetValue(key, out var r);
                        if (r.w == null) { r.w = s.w; r.p = s.w.p[s.i]; r.inSample = inS; }
                        if (air > r.air) { r.air = air; r.airPart = s.part; r.surf = topK; }
                        if (under > r.under) { r.under = under; r.underPart = s.part; }
                        if (under > 0.05f) { string uk = surfName[topK] + (topSlot >= 0 ? " / " + (CityMeshes.RoadSlot(topSlot, out int upr, out int usf) ? "driving surface (profile " + upr + ", surface " + usf + ")" : ((CityMeshes.Slot)topSlot).ToString()) : "") + " over a " + partName0[s.part]; underBy.TryGetValue(uk, out int ubN); underBy[uk] = ubN + 1; }
                        if (end > r.end) r.end = end;
                        if (bench > r.bench) r.bench = bench;
                        if (laneHit) { r.lane = true; if (!laneInfo.TryGetValue(key, out var li) || gap < li.gap) laneInfo[key] = (topSlot, gap); }
                        st[key] = r;
                    }
                }
                // the tile's big meshes are this build's own: freed, or 1,700 tiles do not fit in memory
                foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.banks, tm.buildings, tm.structure, tm.rail })
                    if (m != null) Object.DestroyImmediate(m);
            }
            string[] partName = { "shoulder toe", "bed edge", "bare rail", "crossing panel", "flush rail head", "median kerb foot", "bed end", "bed top at the rails" };
            string Cls(CityRail.Way w, int i, byte part)
            {
                if (w.kind == CityRail.KTram) return "streetcar";
                if (part == CityRail.PPanel || part == CityRail.PHead) return "crossing flush band";
                if (w.median != null && w.median[i]) return "light rail in a median";
                if (w.bridge || w.isBridge) return "rail bridge";
                for (int k = Mathf.Max(0, i - 10); k <= Mathf.Min(w.n, i + 10); k++) if (w.st[k] == CityRail.StCross) return "crossing approach";
                if ((i <= 30 && bridgeEnds.Any(q => (q - w.pts[0]).sqrMagnitude < 4f)) || (i >= w.n - 30 && bridgeEnds.Any(q => (q - w.pts[w.pts.Length - 1]).sqrMagnitude < 4f))) return "rail bridge approach";
                for (int k = Mathf.Max(0, i - 4); k <= Mathf.Min(w.n, i + 4); k++) if (w.st[k] == CityRail.StNone) return "end of dress (a gap, a fault)";
                if (w.past != null && w.past[i] < CityRail.VergeM) return "beside a road";
                return "own ground / embankment";
            }
            var rows = st.Select(kv => (key: kv.Key, r: kv.Value, step: kv.Value.w.length / kv.Value.w.n, heavy: kv.Value.w.kind == CityRail.KRail)).ToList();
            log.Append($"AIR CENSUS {tag} (PSX_CITY_RAILFIX {(CityRail.FixOn ? "on" : "off")}): {built} tiles built of {tiles.Count} the drawn kinds of line run through ({nearN} within 6 km of University City; the sample = those + 150 = {sample.Count}); {samples} part samples, {holes} with no drawn surface under them, {outside} outside their tile (not measured); {st.Count} stations measured; {clock.Elapsed.TotalSeconds:0} s\n");
            for (int scope = 0; scope < 2; scope++)
            {
                if (scope == 0 && (sampleOnly || onlySet != null)) continue;
                var set = scope == 0 ? rows : rows.Where(x => x.r.inSample).ToList();
                log.Append(scope == 0 ? $" {tag} WHOLE CITY" : $" {tag} SAMPLE ({sample.Count} tiles)");
                log.Append(string.Format(inv, ": stations measured {0} ({1:0.0} km)\n", set.Count, set.Sum(x => x.step) / 1000f));
                foreach (bool heavy in new[] { true, false })
                {
                    var hs = set.Where(x => x.heavy == heavy).ToList();
                    log.Append(string.Format(inv, "  {0}: IN THE AIR over 5 cm: {1} stations, {2:0} m, worst {3:0.00} m | UNDER the drawn surface over 5 cm: {4} stations, {5:0} m, worst {6:0.00} m | open bed ends over 5 cm high: {7} | a bed EDGE under a slope beside it (a bench; the rails clear): {8} stations | (UNVERIFIED column, see HANDOFF RAIL-1215) bed top over a surface of the ROADS mesh: {9} stations\n",
                        heavy ? "HEAVY RAIL" : "LIGHT RAIL + STREETCAR",
                        hs.Count(x => x.r.air > 0.05f), hs.Where(x => x.r.air > 0.05f).Sum(x => x.step), hs.Count > 0 ? hs.Max(x => x.r.air) : 0f,
                        hs.Count(x => x.r.under > 0.05f), hs.Where(x => x.r.under > 0.05f).Sum(x => x.step), hs.Count > 0 ? hs.Max(x => x.r.under) : 0f,
                        hs.Count(x => x.r.end > 0.05f), hs.Count(x => x.r.bench > 0.05f && x.r.under <= 0.05f), hs.Count(x => x.r.lane)));
                    foreach (var g in hs.Where(x => x.r.air > 0.05f).GroupBy(x => Cls(x.r.w, x.key.Item2, x.r.airPart) + " / " + partName[x.r.airPart]).OrderByDescending(g => g.Count()))
                        log.Append(string.Format(inv, "      air   {0,-58} {1,5} stations {2,6:0} m, worst {3:0.00} m\n", g.Key, g.Count(), g.Sum(x => x.step), g.Max(x => x.r.air)));
                    foreach (var g in hs.Where(x => x.r.under > 0.05f).GroupBy(x => Cls(x.r.w, x.key.Item2, x.r.underPart) + " / " + partName[x.r.underPart]).OrderByDescending(g => g.Count()))
                        log.Append(string.Format(inv, "      under {0,-58} {1,5} stations {2,6:0} m, worst {3:0.00} m\n", g.Key, g.Count(), g.Sum(x => x.step), g.Max(x => x.r.under)));
                    foreach (var g in hs.Where(x => x.r.end > 0.05f).GroupBy(x => Cls(x.r.w, x.key.Item2, CityRail.PEnd)).OrderByDescending(g => g.Count()))
                        log.Append(string.Format(inv, "      end   {0,-58} {1,5} ends, highest {2:0.00} m\n", g.Key, g.Count(), g.Max(x => x.r.end)));
                }
            }
            log.Append($" {tag} UNDER, BY WHAT STANDS OVER THE PART (samples, not stations):\n");
            foreach (var kv in underBy.OrderByDescending(kv => kv.Value).Take(12)) log.Append($"      {kv.Value,7} {kv.Key}\n");
            // (round 2) WHAT THE ROADS-MESH COLUMN IS: by slot, by the map's road there, and its longest runs
            {
                string SlotName(short sl)
                {
                    if (sl < 0) return "?";
                    if (CityMeshes.RoadSlot(sl, out int prof, out int surf)) return "driving surface (profile " + prof + ", surface " + surf + ")";
                    return ((CityMeshes.Slot)sl).ToString();
                }
                log.Append($" {tag} ROADS-MESH COLUMN: {laneInfo.Count} stations whose bed top stands over a surface of the roads mesh\n");
                foreach (var g in laneInfo.GroupBy(kv => SlotName(kv.Value.slot)).OrderByDescending(g => g.Count()))
                    log.Append(string.Format(inv, "      slot {0,-46} {1,6} stations; the surface lies {2:0.00} to {3:0.00} m under the bed's top (median {4:0.00})\n", g.Key, g.Count(), g.Min(kv => kv.Value.gap), g.Max(kv => kv.Value.gap), g.Select(kv => kv.Value.gap).OrderBy(x => x).ElementAt(g.Count() / 2)));
                int inPav = 0, deck = 0, noRoad = 0; var byRoad = new Dictionary<string, int>();
                foreach (var kv in laneInfo)
                {
                    var w0 = st[kv.Key].w; var p0 = w0.p[kv.Key.Item2];
                    if (!map.NearestRoadPoint(p0, 40f, false, out int ei, out float es, out float ed)) { noRoad++; continue; }
                    var e = map.edges[ei];
                    bool inside = ed < e.width * 0.5f;
                    if (inside) inPav++;
                    if (e.bridge || e.ElevatedAt(es)) deck++;
                    string nm = (inside ? "IN the map's pavement of " : "beside (" + (ed - e.width * 0.5f).ToString("0", inv) + " m) ") + (string.IsNullOrEmpty(e.name) ? (e.link ? "(ramp)" : "(unnamed)") : e.name) + " cls " + e.cls + (e.bridge ? " BRIDGE" : "") + (e.tunnel ? " TUNNEL" : "");
                    if (inside) { byRoad.TryGetValue(nm, out int c0); byRoad[nm] = c0 + 1; }
                }
                log.Append($"      the map's nearest road (40 m): {inPav} stations stand inside its pavement width, {deck} have a bridge or elevated road nearest, {noRoad} have no road within 40 m\n");
                foreach (var kv in byRoad.OrderByDescending(kv => kv.Value).Take(8)) log.Append($"        {kv.Value,5} {kv.Key}\n");
                // the runs: consecutive stations of one way
                var runs = new List<(long way, int i0, int i1)>();
                foreach (var g in laneInfo.Keys.GroupBy(k => k.Item1))
                {
                    var idxs = g.Select(k => k.Item2).OrderBy(x => x).ToList();
                    int a0 = idxs[0], prev = idxs[0];
                    for (int q = 1; q <= idxs.Count; q++)
                    {
                        if (q < idxs.Count && idxs[q] == prev + 1) { prev = idxs[q]; continue; }
                        runs.Add((g.Key, a0, prev));
                        if (q < idxs.Count) { a0 = idxs[q]; prev = idxs[q]; }
                    }
                }
                log.Append($"      {runs.Count} runs; the longest:\n");
                int rk = 0;
                foreach (var rn in runs.OrderByDescending(x => x.i1 - x.i0).Take(8))
                {
                    var w0 = st[(rn.way, rn.i0)].w; int mid = (rn.i0 + rn.i1) / 2;
                    var li = laneInfo[(rn.way, mid)];
                    string road = map.NearestRoadPoint(w0.p[mid], 40f, false, out int ei, out float es, out float ed) ? (string.IsNullOrEmpty(map.edges[ei].name) ? "(unnamed)" : map.edges[ei].name) + " cls " + map.edges[ei].cls + string.Format(inv, " w {0:0.0} m, its centre {1:0.0} m from the track{2}{3}", map.edges[ei].width, ed, map.edges[ei].bridge ? " BRIDGE" : "", map.edges[ei].ElevatedAt(es) ? " ELEVATED" : "") : "no road within 40 m";
                    log.Append(string.Format(inv, "        run {0}: {1} w{2} i{3}-{4} ({5:0} m), from ({6:0.0}, {7:0.0}) to ({8:0.0}, {9:0.0}), middle ({10:0.0}, {11:0.0}) {12}; slot {13}, {14:0.00} m under the bed top; state {15}; tor {16:0.00} ground {17:0.00}; nearest road: {18}\n",
                        ++rk, CityRail.KindName(w0.kind), rn.way, rn.i0, rn.i1, (rn.i1 - rn.i0 + 1) * w0.length / w0.n, w0.p[rn.i0].x, w0.p[rn.i0].y, w0.p[rn.i1].x, w0.p[rn.i1].y, w0.p[mid].x, w0.p[mid].y, LL(w0.p[mid]), SlotName(li.slot), li.gap,
                        w0.st[mid] == CityRail.StDress ? "dress" : w0.st[mid] == CityRail.StCross ? "cross" : w0.st[mid] == CityRail.StEmbed ? "embed" : "none", w0.tor[mid], w0.g[mid], road));
                    if (rk <= 3 && places != null && tag == "NEW")
                    {
                        float gy = CityMeshes.SharedGroundAt(map, trims, bld, w0.p[mid].x, w0.p[mid].y);
                        var along = new Vector2(w0.nrm[mid].y, -w0.nrm[mid].x);
                        var ep = w0.p[mid] - along * 16f + w0.nrm[mid] * 5f;
                        places.Add(($"lane{rk}", "roads-mesh run", w0.p[mid], new Vector3(ep.x, gy + 2.2f, ep.y), new Vector3(w0.p[mid].x, gy + 0.3f, w0.p[mid].y)));
                    }
                }
            }
            {
                int stepN = 0, both = 0; float stepWorst = 0f; (long, int) stepAt = (0, 0);
                foreach (var kv in seatOut) if (seatIn.TryGetValue(kv.Key, out float yIn)) { both++; float dStep = Mathf.Abs(yIn - kv.Value); if (dStep > 0.02f) stepN++; if (dStep > stepWorst) { stepWorst = dStep; stepAt = kv.Key; } }
                log.Append(string.Format(inv, " {0} STEPS WHERE TWO TILES MEET (the bed top at a station as each of the two tiles drew it): {1} stations compared, {2} differ by over 2 cm, worst {3:0.000} m (w{4} i{5})\n", tag, both, stepN, stepWorst, stepAt.Item1, stepAt.Item2));
            }
            log.Append($" {tag} WORST 30 IN THE AIR (m of air | part | over | class | line | way station | game x, z | lat,lon)\n");
            foreach (var x in rows.OrderByDescending(x => x.r.air).Take(30))
                if (x.r.air > 0.05f)
                    log.Append(string.Format(inv, "   {0:0.00} | {1} | {2} | {3} | {4} | w{5} i{6} | {7:0.0}, {8:0.0} | {9}\n", x.r.air, partName[x.r.airPart], surfName[x.r.surf], Cls(x.r.w, x.key.Item2, x.r.airPart), CityRail.KindName(x.r.w.kind), x.key.Item1, x.key.Item2, x.r.p.x, x.r.p.y, LL(x.r.p)));
            log.Append($" {tag} WORST 12 UNDER THE DRAWN SURFACE\n");
            foreach (var x in rows.OrderByDescending(x => x.r.under).Take(12))
                if (x.r.under > 0.05f)
                    log.Append(string.Format(inv, "   {0:0.00} | {1} | {2} | {3} | w{4} i{5} | {6:0.0}, {7:0.0} | {8}\n", x.r.under, partName[x.r.underPart], Cls(x.r.w, x.key.Item2, x.r.underPart), CityRail.KindName(x.r.w.kind), x.key.Item1, x.key.Item2, x.r.p.x, x.r.p.y, LL(x.r.p)));
            // (round 2) THE BUILDINGS THE BED'S DRAWN FOOTPRINT REACHES (the bed top, its shoulders and end slopes as built; list only)
            {
                var hit = new Dictionary<int, Vector2>();
                var boxes = new List<(int fi, Vector2 lo, Vector2 hi)>(512);
                foreach (var ft in CityRail.FootTiles)
                {
                    if (ft.feet.Count == 0) continue;
                    boxes.Clear();
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            var list = map.FootprintsInTile(ft.tx + dx, ft.tz + dz);
                            if (list == null) continue;
                            foreach (int fi in list)
                            {
                                var fp = map.footprints[fi];
                                if (fp.pts == null || fp.pts.Length < 3 || hit.ContainsKey(fi)) continue;
                                Vector2 lo = fp.pts[0], hi = fp.pts[0];
                                foreach (var q in fp.pts) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
                                boxes.Add((fi, lo, hi));
                            }
                        }
                    foreach (var f in ft.feet)
                    {
                        Vector2 flo = Vector2.Min(Vector2.Min(f.aL, f.bL), Vector2.Min(f.aR, f.bR)), fhi = Vector2.Max(Vector2.Max(f.aL, f.bL), Vector2.Max(f.aR, f.bR));
                        foreach (var bx in boxes)
                        {
                            if (bx.hi.x < flo.x || bx.hi.y < flo.y || bx.lo.x > fhi.x || bx.lo.y > fhi.y || hit.ContainsKey(bx.fi)) continue;
                            var pts = map.footprints[bx.fi].pts;
                            bool o = Inside(pts, f.aL, 0f) || Inside(pts, f.bL, 0f) || Inside(pts, f.aR, 0f) || Inside(pts, f.bR, 0f) || Inside(pts, (f.a + f.b) * 0.5f, 0f) || Inside(pts, (f.aL + f.bL) * 0.5f, 0f) || Inside(pts, (f.aR + f.bR) * 0.5f, 0f);
                            if (!o) { var quad = new[] { f.aL, f.bL, f.bR, f.aR }; foreach (var q in pts) if (Inside(quad, q, 0f)) { o = true; break; } }
                            if (o) hit[bx.fi] = (f.a + f.b) * 0.5f;
                        }
                    }
                }
                log.Append($" {tag} BUILDING FOOTPRINTS THE BED'S DRAWN FOOTPRINT REACHES (top, shoulders, end slopes; OSM footprints): {hit.Count}\n");
                if (tag == "OLD") { railBldOld.Clear(); foreach (var k in hit.Keys) railBldOld.Add(k); }
                else if (railBldOld.Count > 0)
                {
                    var fresh = hit.Where(kv => !railBldOld.Contains(kv.Key)).ToList();
                    log.Append($"   reached in NEW and not in OLD: {fresh.Count}; reached in OLD and not in NEW: {railBldOld.Count(k => !hit.ContainsKey(k))}. The first 40 new ones (footprint index, height, where the bed meets it, lat lon):\n");
                    foreach (var kv in fresh.Take(40)) log.Append(string.Format(inv, "     fp{0} h {1:0} m at ({2:0.0}, {3:0.0}) {4}\n", kv.Key, map.footprints[kv.Key].h, kv.Value.x, kv.Value.y, LL(kv.Value)));
                }
            }
            using (var sw = new StreamWriter(Path.Combine(dir, $"rail_air_{tag}.tsv")))
            {
                sw.WriteLine("way\tstation\tline\tx\tz\tlatlon\tair\tairPart\tairClass\tunder\tunderPart\tend\tsample\tbedInLane");
                foreach (var x in rows.Where(x => x.r.air > 0.05f || x.r.under > 0.05f || x.r.end > 0.05f || x.r.lane).OrderByDescending(x => x.r.air))
                    sw.WriteLine(string.Format(inv, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5}\t{6:0.000}\t{7}\t{8}\t{9:0.000}\t{10}\t{11:0.000}\t{12}\t{13}", x.key.Item1, x.key.Item2, CityRail.KindName(x.r.w.kind), x.r.p.x, x.r.p.y, LL(x.r.p), x.r.air, partName[x.r.airPart], Cls(x.r.w, x.key.Item2, x.r.airPart), x.r.under, partName[x.r.underPart], x.r.end, x.r.inSample ? 1 : 0, x.r.lane ? 1 : 0));
            }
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
