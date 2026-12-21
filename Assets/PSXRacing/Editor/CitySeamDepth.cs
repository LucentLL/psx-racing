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
    /// PAVEMENT DEPTH (ROADS-3, owner 2026-12-20: "many seams in the asphalt,
    /// especially parking lots, ... have no depth. Just pixel thin ... Razor
    /// thin asphalt that you can see under isnt."). Two tools:
    /// <list type="bullet">
    /// <item><see cref="Audit"/>: each tile built live and attached (colliders
    /// on Kerbs / Banks / Structure too: the render-only closing faces). Every
    /// open edge of the Roads mesh's lying sheets (welded 0.5 mm) walked every
    /// 0.5 m and named by sheet kind (ribbon, fan / one-surface, lot, aisle,
    /// apron, concrete) and by what it is to the eye: FLUSH (what lies 5 cm
    /// past within 2 mm), PROUD with a face reaching the land past, a face
    /// shorter than the step, no face; and SEE-UNDER: a ray from an eye 1.1 or
    /// 1.6 m over the ground 5, 15 or 40 m out, aimed just under the edge,
    /// runs on under the sheet (back faces never hit, as the PSX shaders cull
    /// them). Classes: a see-under; b paper (proud 2-15 mm, or no face); c flush;
    /// d a solid's edge.</item>
    /// <item><see cref="Shots"/>: fourteen places (10 lots by a fixed seed, 4
    /// junction seams of tools/city/census_sample24.tsv) plus the owner's North
    /// Graham Street seam of 2026-11-11, from a standing (1.6 m) and a driver's
    /// (1.1 m) eye along the place's largest paved step and across it, noon and
    /// sunset; once per PSX_DEPTH_MODES entry (PaveDepthOn 0 / 1), the tiles
    /// rebuilt live between.</item>
    /// </list>
    ///   -executeMethod PSXRacing.EditorTools.CitySeamDepth.Audit / .Shots / .Both
    ///   PSX_DEPTH_TILES = "quarter:k/n[:stride]" | "places" | "x,z;x,z"  (Audit; default places)
    ///   PSX_DEPTH_MODES = "0,1"  PSX_DEPTH_TAG = file tag  PSX_DEPTH_ONLY = place ids
    /// Writes city_depth_audit_TAG.txt / Screenshots/depth/*.png + depth_log_TAG.txt.
    /// </summary>
    public static class CitySeamDepth
    {
        static readonly CultureInfo I = CultureInfo.InvariantCulture;
        static string Env(string k) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? null : v; }

        public static void Both()
        {
            noExit = true;
            try { Audit(); } finally { noExit = false; }
            Shots();
        }
        static bool noExit;

        // ---------------------------------------------------------------- places
        public struct Place { public string id, what; public Vector3 target, along, low, target2, along2, low2; public float step; }

        /// <summary>The ten lots (fixed seed 1220: three within 1.2 km of Uptown,
        /// three strip-mall sized 6,000-30,000 m2 boxes 3 km or more out, four at
        /// random) and the four junction seams (the census sample's T, crossing,
        /// branch and merge rows: its first of each).</summary>
        static List<(string id, string what, Vector2 c, int lot, int node)> PickPlaces(CityMap map, StringBuilder log)
        {
            var res = new List<(string, string, Vector2, int, int)>();
            var rng = new System.Random(1220);
            var up = new List<int>(); var strip = new List<int>(); var any = new List<int>();
            for (int i = 0; i < map.lots.Length; i++)
            {
                var L = map.lots[i];
                if (L.ring == null || L.ring.Length < 3 || L.aisleOnly) continue;
                if (CityMeshes.LotsInTile(map, Mathf.FloorToInt(L.ring[0].x / CityMeshes.TileSize), Mathf.FloorToInt(L.ring[0].y / CityMeshes.TileSize)) == null) continue;
                var c = new Vector2(0.5f * (L.box.x + L.box.z), 0.5f * (L.box.y + L.box.w));
                float area = (L.box.z - L.box.x) * (L.box.w - L.box.y);
                float du = Vector2.Distance(c, map.uptown);
                if (area < 600f) continue;
                if (du < 1200f) up.Add(i);
                if (du > 3000f && area >= 6000f && area <= 30000f) strip.Add(i);
                any.Add(i);
            }
            var used = new HashSet<int>();
            void Take(List<int> from, int n, string kind)
            {
                for (int k = 0; k < n && from.Count > 0; k++)
                {
                    int li = from[rng.Next(from.Count)];
                    if (!used.Add(li)) { k--; if (used.Count > from.Count + 20) break; continue; }
                    var L = map.lots[li];
                    var c = new Vector2(0.5f * (L.box.x + L.box.z), 0.5f * (L.box.y + L.box.w));
                    res.Add(($"lot{res.Count}_{kind}", string.Format(I, "lot {0} ({1}) box {2:0} x {3:0} m, {4:0} m from Uptown", li, kind, L.box.z - L.box.x, L.box.w - L.box.y, Vector2.Distance(c, map.uptown)), c, li, -1));
                }
            }
            Take(up, 3, "uptown"); Take(strip, 3, "strip"); Take(any, 4, "random");
            log.AppendLine($"LOTS drawable {any.Count}: near Uptown {up.Count}, strip-mall size {strip.Count}");
            // the census sample's junctions
            string tsv = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "tools", "city", "census_sample24.tsv");
            if (!File.Exists(tsv)) tsv = @"C:\Users\mcgee\PSXWork\wt\joints3\tools\city\census_sample24.tsv";
            var want = new List<string> { "T", "crossing", "branch", "merge" };
            foreach (var line in File.ReadAllLines(tsv))
            {
                var f = line.Split('\t');
                if (f.Length < 7 || f[0] == "id") continue;
                int wi = want.IndexOf(f[1]);
                if (wi < 0) continue;
                want[wi] = "~";
                res.Add(($"jn_{f[1].Replace(' ', '_')}_{f[0]}", $"census junction {f[0]} ({f[1]})", new Vector2(float.Parse(f[3], I), float.Parse(f[4], I)), -1, int.Parse(f[2], I)));
            }
            return res;
        }

        static float GroundY(Vector3 p, float near, out Collider what)
        {
            // the highest surface (roads, ground, kerbs, structure) under the point within 4 m over near; near NaN: anywhere
            what = null; float best = float.NaN;
            float top = float.IsNaN(near) ? 2000f : near + 4f, len = float.IsNaN(near) ? 4000f : 12f;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, top, p.z), Vector3.down, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                string n = h.collider.name;
                if (n != "Roads" && n != "Ground" && n != "Kerbs" && n != "Structure" && n != "Barriers") continue;
                if (float.IsNaN(best) || h.point.y > best) { best = h.point.y; what = h.collider; }
            }
            return best;
        }

        /// <summary>Where at a lot the paved step is largest: its ring walked every
        /// metre, the asphalt 0.3 m in against what lies 0.6 m out.</summary>
        static Place LotPlace(CityMap map, int li, string id, string what)
        {
            var r = map.lots[li].ring;
            float area2 = 0f;
            for (int a = r.Length - 1, c = 0; c < r.Length; a = c++) area2 += r[a].x * r[c].y - r[c].x * r[a].y;
            float sgn = area2 > 0f ? 1f : -1f;   // anticlockwise: the outward normal is (d.y, -d.x)
            var best = new Place { id = id, what = what, step = -1f };
            Vector3 firstT = Vector3.zero; float longest = 0f;
            for (int a = r.Length - 1, c = 0; c < r.Length; a = c++)
            {
                var d = r[c] - r[a]; float L = d.magnitude; if (L < 0.5f) continue;
                var t = d / L; var n = new Vector2(t.y, -t.x) * sgn;
                if (L > longest)
                {
                    var pm = r[a] + t * (L * 0.5f); float ym = GroundY(new Vector3(pm.x, 0f, pm.y), float.NaN, out _);
                    if (!float.IsNaN(ym)) { longest = L; best.target2 = new Vector3(pm.x, ym, pm.y); best.along2 = new Vector3(t.x, 0f, t.y); best.low2 = new Vector3(n.x, 0f, n.y); }
                }
                for (float s = 0.5f; s < L; s += 1f)
                {
                    var p = r[a] + t * s;
                    var pi = p - n * 0.3f; var po = p + n * 0.6f;
                    float yi = GroundY(new Vector3(pi.x, 0f, pi.y), float.NaN, out var ci);
                    if (float.IsNaN(yi) || ci == null || ci.name != "Roads") continue;
                    float yo = GroundY(new Vector3(po.x, 0f, po.y), yi, out var co);
                    if (float.IsNaN(yo)) continue;
                    float step = Mathf.Abs(yi - yo);
                    if (step > 0.6f) continue;   // a deck or a wall: the closing pass's
                    if (best.step < 0f) firstT = new Vector3(t.x, 0f, t.y);
                    if (step > best.step)
                    {
                        best.step = step;
                        best.target = new Vector3(p.x, Mathf.Max(yi, yo), p.y);
                        best.along = new Vector3(t.x, 0f, t.y);
                        best.low = yi > yo ? new Vector3(n.x, 0f, n.y) : new Vector3(-n.x, 0f, -n.y);
                        best.what = what + string.Format(I, "; largest step {0:0.000} m at ({1:0.0},{2:0.0}) lot {3:0.000} past {4:0.000} on {5}", step, p.x, p.y, yi, yo, co != null ? co.name : "-");
                    }
                }
            }
            return best;
        }

        public static void Shots()
        {
            string tag = Env("PSX_DEPTH_TAG") ?? "run";
            var log = new StringBuilder($"DEPTH SHOTS {System.DateTime.Now:yyyy-MM-dd HH:mm} tag {tag} ONEPAVE {(CityMeshes.OnePaveOn ? 1 : 0)} ROADSLAB {(CityMeshes.RoadSlabOn ? 1 : 0)}\n");
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "depth");
            Directory.CreateDirectory(dir);
            int code = 0, shots = 0;
            bool leWas = CityMeshes.LotEdgeOn, pdWas = CityMeshes.PaveDepthOn, cacheWas = CityTileCache.Enabled;
            try
            {
                CityTileCache.Enabled = false;
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var output = Object.FindAnyObjectByType<PSXCameraOutput>();
                if (output != null) output.height = int.TryParse(Env("PSX_DEPTH_H"), out int hh) ? hh : 720;
                var world = Object.FindAnyObjectByType<CityWorld>();
                var map = CityMap.Get();
                if (world == null || map == null) throw new System.Exception("no CityWorld / city data");
                var sun = NightLookShots.FindSun();
                var car = player.GetComponent<CarController>();
                var trims = CityMeshes.ComputeTrims(map);
                var picks = PickPlaces(map, log);
                // (ROADS-3B) PSX_DEPTH_SPOTS: a laps tsv (the audit's) - its rows the places instead
                string spotsFile = Env("PSX_DEPTH_SPOTS");
                var spotRows = new Dictionary<string, Place>();
                if (spotsFile != null)
                {
                    picks.Clear();
                    foreach (var line in File.ReadAllLines(spotsFile))
                    {
                        var f = line.Split('\t');
                        if (f.Length < 9 || f[0] == "name") continue;
                        var P = new Vector3(float.Parse(f[1], I), float.Parse(f[2], I), float.Parse(f[3], I));
                        var pl0 = new Place { id = f[0], what = f[8] + " " + (f.Length > 9 ? f[9] : "") + " m", target = P, along = new Vector3(float.Parse(f[4], I), 0f, float.Parse(f[5], I)), low = new Vector3(float.Parse(f[6], I), 0f, float.Parse(f[7], I)), step = 0.005f };
                        spotRows[f[0]] = pl0;
                        picks.Add((f[0], pl0.what, new Vector2(P.x, P.z), -3, -1));
                    }
                }
                // the owner's 11-11 seam (North Graham Street)
                foreach (var sp in CitySeamPlaces.Find(map, trims, null))
                    if (sp.id == "owner_graham") picks.Add(("graham1111", "the owner's 11-11 seam, N Graham St (CitySeamPlaces owner_graham)", new Vector2(sp.seam.x, sp.seam.z), -2, sp.node));
                var graham = CitySeamPlaces.Find(map, trims, null).Find(p => p.id == "owner_graham");
                string only = Env("PSX_DEPTH_ONLY");
                var modes = (Env("PSX_DEPTH_MODES") ?? "0,1").Split(',');
                var placeOf = new Dictionary<string, Place>();
                foreach (var mode in modes)
                {
                    { int mb = int.Parse(mode, I); CityMeshes.PaveDepthOn = (mb & 1) != 0; CityMeshes.LotEdgeOn = (mb & 2) != 0; }
                    foreach (var pk in picks)
                    {
                        if (only != null && System.Array.IndexOf(only.Split(','), pk.id) < 0) continue;
                        world.DropAll();
                        world.EnsureRing(new Vector3(pk.c.x, 0f, pk.c.y), 1);
                        Physics.SyncTransforms();
                        if (!placeOf.TryGetValue(pk.id, out var pl))
                        {
                            if (pk.lot == -3) pl = spotRows[pk.id];
                            else                             if (pk.lot >= 0) pl = LotPlace(map, pk.lot, pk.id, pk.what);
                            else if (pk.lot == -2)
                                pl = new Place { id = pk.id, what = pk.what, target = graham.seam + graham.right * (graham.oneway ? 0f : graham.width * 0.25f), along = graham.fwd, low = -graham.fwd, step = 0.012f };
                            else
                            {
                                // the junction's first arm: its mouth (the trim point), looking in along it
                                var e = map.edges[map.nodeEdges[pk.node][0]];
                                float tr = trims.TrimAt(e, pk.node);
                                float s = e.a == pk.node ? tr : e.length - tr;
                                var p = e.PointAt(s); var t = e.TangentAt(s); var f = e.a == pk.node ? -t : t;
                                var fw = new Vector3(f.x, 0f, f.y).normalized;
                                pl = new Place { id = pk.id, what = pk.what + $" arm e{e.index} '{e.name}'", target = new Vector3(p.x, e.YAt(s), p.y) + Vector3.Cross(Vector3.up, fw) * (e.oneway ? 0f : e.width * 0.25f), along = fw, low = -fw, step = 0f };
                            }
                            if (pl.step < 0f) { log.AppendLine($"{pk.id}: no paved step found ({pk.what})"); continue; }
                            float gy = GroundY(pl.target, pl.target.y, out _);
                            if (!float.IsNaN(gy) && Mathf.Abs(gy - pl.target.y) < 0.5f) pl.target.y = gy;
                            placeOf[pk.id] = pl;
                            log.AppendLine(string.Format(I, "PLACE {0}: {1}; target ({2:0.00},{3:0.000},{4:0.00}) along ({5:0.00},{6:0.00}) low side ({7:0.00},{8:0.00})", pl.id, pl.what, pl.target.x, pl.target.y, pl.target.z, pl.along.x, pl.along.z, pl.low.x, pl.low.z));
                        }
                        // the car out of the way
                        var carAt = pl.target + pl.low * 70f + Vector3.up * 2f;
                        if (car != null) car.TeleportTo(carAt, Quaternion.identity); else player.transform.position = carAt;
                        // the poses: along the edge from the low side at 1.6 and 1.1 m, across it at 1.6 m
                        var poses = new List<(string name, Vector3 eye)>();
                        bool jn = pk.lot < 0;
                        bool spot = pk.lot == -3;
                        Vector3 Eye(Vector3 off, float h)
                        {
                            var e = pl.target + off;
                            float y = GroundY(e, pl.target.y, out _);
                            e.y = (float.IsNaN(y) || Mathf.Abs(y - pl.target.y) > 3f ? pl.target.y : y) + h;
                            return e;
                        }
                        if (spot)
                        {
                            poses.Add(("drv", Eye(-pl.along * 8f + pl.low * 0.6f, 1.1f)));
                            poses.Add(("drv+0.5", Eye(-pl.along * 7.5f + pl.low * 0.6f, 1.1f)));
                            poses.Add(("walk", Eye(-pl.along * 5f + pl.low * 0.8f, 1.6f)));
                            poses.Add(("out4", Eye(pl.low * 4f - pl.along * 2f, 1.1f)));      // (ROADS-3C) from the low side, at the edge
                            poses.Add(("out3walk", Eye(pl.low * 3f + pl.along * 1.5f, 1.6f)));
                        }
                        else                         if (jn)
                        {
                            poses.Add(("drv15", Eye(-pl.along * 15f, 1.1f)));
                            poses.Add(("std6", Eye(-pl.along * 6f + Vector3.Cross(Vector3.up, pl.along) * 2f, 1.6f)));
                            poses.Add(("drv40", Eye(-pl.along * 40f, 1.1f)));
                        }
                        else
                        {
                            poses.Add(("along16", Eye(-pl.along * 10f + pl.low * 1.2f, 1.6f)));
                            poses.Add(("along11", Eye(-pl.along * 14f + pl.low * 1.5f, 1.1f)));
                            poses.Add(("across16", Eye(pl.low * 6f + pl.along * 0.5f, 1.6f)));
                            if (pl.target2 != Vector3.zero) { var e2 = pl.target2 - pl.along2 * 9f + pl.low2 * 1.5f; float y2 = GroundY(e2, pl.target2.y, out _); e2.y = (float.IsNaN(y2) ? pl.target2.y : y2) + 1.6f; poses.Add(("edge16", e2)); }
                        }
                        foreach (var h in new[] { "noon", "sunset" })
                        {
                            int hour = h == "noon" ? TimeOfDay.Noon : TimeOfDay.Sunset;
                            RaceHandoff.CalendarDay = 0; RaceHandoff.WeatherOverride = 0;
                            TimeOfDay.Apply(hour, sun);
                            var globals = Object.FindAnyObjectByType<PSXGlobals>();
                            if (globals != null) globals.Apply();
                            NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn);
                            foreach (var p in poses)
                            {
                                if (h == "sunset" && p.name != "along11" && p.name != "drv15" && p.name != "drv") continue;
                                CarLights.PushGlobals();
                                var look = p.name == "edge16" ? pl.target2 : pl.target;
                                var rot = Quaternion.LookRotation(look - p.eye, Vector3.up);
                                PSXScreenshotTool.ShotAs(cam, $"depth/{tag}_{pl.id}_{p.name}_{h}_pd{mode}", p.eye, rot);
                                shots++;
                                log.AppendLine(string.Format(I, "  {0} pd{1} {2} {3}: eye ({4:0.00},{5:0.00},{6:0.00}) {7:0.0} m from the target", pl.id, mode, p.name, h, p.eye.x, p.eye.y, p.eye.z, Vector3.Distance(p.eye, pl.target)));
                            }
                        }
                    }
                }
                world.DropAll();
                log.AppendLine($"{shots} frames to {dir}\nDEPTH SHOTS OK");
            }
            catch (System.Exception ex) { log.AppendLine("DEPTH SHOTS FAILED: " + ex); Debug.LogException(ex); code = 1; }
            finally
            {
                RaceHandoff.WeatherOverride = -1;
                CityMeshes.PaveDepthOn = pdWas; CityMeshes.LotEdgeOn = leWas; CityTileCache.Enabled = cacheWas;
                File.WriteAllText(Path.Combine(dir, $"depth_log_{tag}.txt"), log.ToString());
                Debug.Log("[DepthShots]\n" + log);
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        // ----------------------------------------------------------------- audit
        static readonly string[] Kinds = { "ribbon", "fan/one-surface", "lot", "aisle", "apron", "concrete" };
        static readonly string[] Cols = { "flush (c)", "proud, face to the land", "proud, face short", "proud, no face", "SEE-UNDER (a)", "paper (b)", "solid edge (d)", "LAP 2-15 mm on pavement" };
        /// <summary>(ROADS-3B) every open edge with a lap (2-15 mm over pavement past) along it: metres, where, which way, the pair.</summary>
        static readonly List<(float m, Vector3 P, Vector3 dir, Vector3 nrm, string pair, float dy)> laps = new List<(float, Vector3, Vector3, Vector3, string, float)>();
        static readonly List<(float m, Vector3 P, Vector3 dir, Vector3 nrm, string pair, float dy)> seeU = new List<(float, Vector3, Vector3, Vector3, string, float)>();

        public static void Audit()
        {
            string tag = Env("PSX_DEPTH_TAG") ?? "run";
            string file = Path.Combine(Directory.GetParent(Application.dataPath).FullName, $"city_depth_audit_{tag}.txt");
            var sb = new StringBuilder();
            int code = 0;
            bool leWas = CityMeshes.LotEdgeOn, pdWas = CityMeshes.PaveDepthOn;
            if (CityMeshes.slabProbeAt.x > -1e8f) CityMeshes.slabProbeLog = new List<string>();
            try
            {
                var map = CityMap.Get();
                if (map == null) throw new System.Exception("no city data");
                PSXRacingBuilder.EnsureCityTextures();
                var trims = CityMeshes.ComputeTrims(map);
                var noBld = new Dictionary<long, List<CityBuildings.B>>();
                float T = CityMeshes.TileSize;
                var tiles = new List<(int, int)>();
                string spec = Env("PSX_DEPTH_TILES") ?? "places";
                if (spec.StartsWith("quarter:"))
                {
                    // the census's quarters: stripes of four tile rows, stripe % n == k, over every road tile
                    var q = spec.Substring(8).Split(':'); var kn = q[0].Split('/');
                    int k = int.Parse(kn[0], I), n = int.Parse(kn[1], I), stride = q.Length > 1 ? int.Parse(q[1], I) : 1;
                    var all = new SortedSet<long>();
                    foreach (var e in map.edges) { if (e == null || e.pts == null) continue; foreach (var p in e.pts) all.Add(((long)Mathf.FloorToInt(p.y / T) << 32) ^ (uint)Mathf.FloorToInt(p.x / T)); }
                    int tzMin = int.MaxValue; foreach (var key in all) tzMin = Mathf.Min(tzMin, (int)(key >> 32));
                    int i = 0;
                    foreach (var key in all)
                    {
                        int tz = (int)(key >> 32), tx = (int)(uint)(key & 0xFFFFFFFF);
                        if (((tz - tzMin) / 4) % n != k) continue;
                        if (i++ % stride == 0) tiles.Add((tx, tz));
                    }
                    sb.AppendLine($"TILES census quarter {k}/{n}, every {stride}th road tile of it: {tiles.Count}");
                }
                else if (spec == "places")
                {
                    var pl = PickPlaces(map, sb);
                    foreach (var p in pl) { var t = (Mathf.FloorToInt(p.c.x / T), Mathf.FloorToInt(p.c.y / T)); if (!tiles.Contains(t)) tiles.Add(t); }
                    foreach (var sp in CitySeamPlaces.Find(map, trims, null)) { var t = (Mathf.FloorToInt(sp.seam.x / T), Mathf.FloorToInt(sp.seam.z / T)); if (!tiles.Contains(t)) tiles.Add(t); }
                    sb.AppendLine($"TILES the 14 places' tiles + the six seam places' (11-11): {tiles.Count}");
                }
                else foreach (var s in spec.Split(';')) { var f = s.Split(','); tiles.Add((int.Parse(f[0], I), int.Parse(f[1], I))); }
                sb.AppendLine($"DEPTH AUDIT {System.DateTime.Now:yyyy-MM-dd HH:mm} tag {tag}; ONEPAVE {(CityMeshes.OnePaveOn ? 1 : 0)}; ROADSLAB {(CityMeshes.RoadSlabOn ? 1 : 0)}; open edges of the Roads mesh's lying sheets (0.5 mm weld), every 0.5 m; eyes 1.1 / 1.6 m at 5 / 15 / 40 m");
                foreach (var mode in (Env("PSX_DEPTH_MODES") ?? "0,1").Split(','))
                {
                    { int mb = int.Parse(mode, I); CityMeshes.PaveDepthOn = (mb & 1) != 0; CityMeshes.LotEdgeOn = (mb & 2) != 0; }
                    var m = new float[Kinds.Length, Cols.Length];
                    hist.Clear();
                    laps.Clear();
                    seeU.Clear();
                    var worst = new List<(float, string)>();
                    long lapE = 0, lapV = 0, kerbN = 0, lipN = 0;
                    double buildMs = 0; long tris = 0; int nt = 0; int lotsSeen = 0;
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    foreach (var (tx, tz) in tiles)
                    {
                        var c = System.Diagnostics.Stopwatch.StartNew();
                        var tm = CityMeshes.Build(map, trims, noBld, tx, tz);
                        buildMs += c.Elapsed.TotalMilliseconds;
                        if (tm == null || tm.roads == null) continue;
                        nt++; tris += tm.roads.triangles.Length / 3;
                        var ll = CityMeshes.LotsInTile(map, tx, tz); if (ll != null) lotsSeen += ll.Count;
                        lapE += CityMeshes.lapEdges; lapV += CityMeshes.lapVerts; kerbN += CityMeshes.lotKerbM; lipN += CityMeshes.lotLipM; CityMeshes.lotKerbM = CityMeshes.lotLipM = 0;
                        AuditTile(map, tm, tx, tz, m, worst);
                    }
                    sb.AppendLine($"=== PSX_CITY_PAVEDEPTH={mode}: {nt} tiles in {clock.Elapsed.TotalSeconds:0} s; lots meeting them {lotsSeen}; road triangles {(nt > 0 ? tris / nt : 0)} a tile; build {(nt > 0 ? buildMs / nt : 0):0} ms a tile; laps welded: {lapE} edges, {lapV} vertices; lot kerb pieces {kerbN}, lip pieces {lipN}");
                    sb.Append("  metres            ");
                    foreach (var col in Cols) sb.Append($"| {col,-24}");
                    sb.AppendLine();
                    var tot = new float[Cols.Length];
                    for (int k = 0; k < Kinds.Length; k++)
                    {
                        sb.Append($"  {Kinds[k],-18}");
                        for (int j = 0; j < Cols.Length; j++) { sb.Append($"| {m[k, j],-24:0}"); tot[j] += m[k, j]; }
                        sb.AppendLine();
                    }
                    sb.Append($"  {"ALL",-18}");
                    foreach (var v in tot) sb.Append($"| {v,-24:0}");
                    sb.AppendLine();
                    var hl = new List<KeyValuePair<string, float>>(hist); hl.Sort((a, b) => b.Value.CompareTo(a.Value));
                    sb.AppendLine("  PROUD edges by sheet, what lies past and the step (metres):");
                    for (int i = 0; i < hl.Count && i < 30; i++) sb.AppendLine($"    {hl[i].Key,-40} {hl[i].Value:0}");
                    laps.Sort((a, b) => b.m.CompareTo(a.m));
                    seeU.Sort((a, b) => b.m.CompareTo(a.m));
                    { var st = new StringBuilder("name\tx\ty\tz\tdx\tdz\tnx\tnz\tpair\tm\tdy_mm\n"); var nk = new Dictionary<string, int>();
                      foreach (var l in seeU) { nk.TryGetValue(l.pair, out int c); if (c >= 20) continue; nk[l.pair] = c + 1; st.Append(string.Format(I, "su_{8}_{0}\t{1:0.00}\t{2:0.000}\t{3:0.00}\t{4:0.000}\t{5:0.000}\t{6:0.000}\t{7:0.000}\t{8}\t{9:0.0}\t{10:0.0}\n", c, l.P.x, l.P.y, l.P.z, l.dir.x, l.dir.z, l.nrm.x, l.nrm.z, l.pair.Replace("/", "-"), l.m, l.dy * 1000f)); }
                      File.WriteAllText(Path.Combine(Directory.GetParent(Application.dataPath).FullName, $"city_depth_seeunder_{tag}_pd{mode}.tsv"), st.ToString()); }
                    { var lp = new Dictionary<string, float>(); foreach (var l in laps) { lp.TryGetValue(l.pair, out float x); lp[l.pair] = x + l.m; } sb.AppendLine("  LAPS by pair (metres): " + string.Join(", ", System.Linq.Enumerable.Select(System.Linq.Enumerable.OrderByDescending(lp, q => q.Value), q => $"{q.Key} {q.Value:0}"))); }
                    var lt = new StringBuilder("name\tx\ty\tz\tdx\tdz\tnx\tnz\tpair\tm\tdy_mm\n");
                    int nLot = 0, nRib = 0;
                    for (int i = 0; i < laps.Count; i++) { var l = laps[i]; bool lotty = l.pair.Contains("lot") || l.pair.Contains("aisle") || l.pair.Contains("apron"); if (lotty ? nLot++ >= 40 : nRib++ >= 40) continue; lt.Append(string.Format(I, "lap{0}\t{1:0.00}\t{2:0.000}\t{3:0.00}\t{4:0.000}\t{5:0.000}\t{6:0.000}\t{7:0.000}\t{8}\t{9:0.0}\t{10:0.0}\n", i, l.P.x, l.P.y, l.P.z, l.dir.x, l.dir.z, l.nrm.x, l.nrm.z, l.pair.Replace(" ", "_"), l.m, l.dy * 1000f)); }
                    File.WriteAllText(Path.Combine(Directory.GetParent(Application.dataPath).FullName, $"city_depth_laps_{tag}_pd{mode}.tsv"), lt.ToString());
                    worst.Sort((a, b) => b.Item1.CompareTo(a.Item1));
                    if (CityMeshes.slabProbeLog != null) { foreach (var l in CityMeshes.slabProbeLog) sb.AppendLine("  " + l); CityMeshes.slabProbeLog.Clear(); }
                    for (int i = 0; i < worst.Count && i < 25; i++) sb.AppendLine("    " + worst[i].Item2);
                    { int nl = 0; foreach (var w in worst) if ((w.Item2.StartsWith("SEE-UNDER lot") || w.Item2.StartsWith("SEE-UNDER aisle")) && nl++ < 20) sb.AppendLine("    [lot] " + w.Item2); }
                }
            }
            catch (System.Exception ex) { sb.AppendLine("DEPTH AUDIT FAILED: " + ex); Debug.LogException(ex); code = 1; }
            finally
            {
                CityMeshes.PaveDepthOn = pdWas; CityMeshes.LotEdgeOn = leWas;
                File.WriteAllText(file, sb.ToString());
                Debug.Log("[DepthAudit]\n" + sb);
            }
            if (Application.isBatchMode && !noExit) EditorApplication.Exit(code);
        }

        static readonly Dictionary<string, float> hist = new Dictionary<string, float>();
        static void AuditTile(CityMap map, CityMeshes.TileMeshes tm, int tx, int tz, float[,] M, List<(float, string)> worst)
        {
            float T = CityMeshes.TileSize;
            var go = new GameObject($"~depth_{tx}_{tz}");
            try
            {
                go.transform.position = tm.origin;
                CityWorld.Attach(go, tm, null);
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null || mf.GetComponent<Collider>() != null) continue;
                    string nm = mf.gameObject.name;
                    if (nm != "Kerbs" && nm != "Banks" && nm != "Structure" && nm != "Water") continue;
                    mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                }
                Physics.SyncTransforms();
                var mesh = tm.roads; var v = mesh.vertices; var o = tm.origin;
                const float W = 0.0005f;
                var ids = new int[v.Length];
                var weld = new Dictionary<(long, long, long), int>(v.Length);
                for (int i = 0; i < v.Length; i++)
                {
                    var q = ((long)((v[i].x + 16f) / W + 0.5f), (long)((v[i].y + 200f) / W + 0.5f), (long)((v[i].z + 16f) / W + 0.5f));
                    if (!weld.TryGetValue(q, out int id)) weld[q] = id = i;
                    ids[i] = id;
                }
                var count = new Dictionary<long, int>(); var third = new Dictionary<long, int>(); var subOf = new Dictionary<long, int>();
                for (int sm = 0; sm < mesh.subMeshCount; sm++)
                {
                    var t = mesh.GetTriangles(sm);
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                        var n = Vector3.Cross(b - a, c - a); float mag = n.magnitude;
                        if (mag < 1e-7f || n.y < 0.9f * mag) continue;   // the lying sheets
                        for (int k = 0; k < 3; k++)
                        {
                            int ia = ids[t[i + k]], ib = ids[t[i + (k + 1) % 3]];
                            if (ia == ib) continue;
                            long ek = ia < ib ? ((long)ia << 32) | (uint)ib : ((long)ib << 32) | (uint)ia;
                            count.TryGetValue(ek, out int cn); count[ek] = cn + 1;
                            third[ek] = t[i + (k + 2) % 3]; subOf[ek] = sm;
                        }
                    }
                }
                var subStart = new int[mesh.subMeshCount + 1];
                for (int sm = 0; sm < mesh.subMeshCount; sm++) subStart[sm] = (int)(mesh.GetSubMesh(sm).indexStart / 3);
                subStart[mesh.subMeshCount] = int.MaxValue;
                int KindOf(int slotI, Vector2 at)
                {
                    if (slotI < 0 || !CityMeshes.RoadSlot(slotI, out int pf, out int sf)) return 5;
                    if (sf >= (int)CityMeshes.Surface.ConcreteNew) return 5;
                    if (pf != CityMeshes.JunctionProfile) return 0;
                    int lj = CityMeshes.LotPavedForTools(map, at);
                    return lj >= 0 ? (map.lots[lj].aisleOnly ? 3 : 2) : CityMeshes.ApronAtForTools(map, at.x, at.y) ? 4 : 1;
                }
                int mask = Physics.DefaultRaycastLayers;
                bool wasBack = Physics.queriesHitBackfaces;
                Physics.queriesHitBackfaces = false;
                var dists = new[] { 5f, 15f, 40f }; var hs = new[] { 1.1f, 1.6f };
                foreach (var kv in count)
                {
                    if (kv.Value != 1) continue;
                    Vector3 A = v[(int)(kv.Key >> 32)], B = v[(int)(kv.Key & 0xFFFFFFFF)], C = v[third[kv.Key]];
                    var d2 = new Vector2(B.x - A.x, B.z - A.z); float len = d2.magnitude;
                    if (len < 0.02f) continue;
                    var nrm = new Vector2(-d2.y, d2.x) / len;
                    var mid = new Vector2((A.x + B.x) * 0.5f, (A.z + B.z) * 0.5f);
                    if (Vector2.Dot(new Vector2(C.x, C.z) - mid, nrm) > 0f) nrm = -nrm;
                    var n3 = new Vector3(nrm.x, 0f, nrm.y);
                    // the sheet's kind
                    int kind = 0;
                    var slot = tm.roadSlots != null && subOf[kv.Key] < tm.roadSlots.Length ? (int)tm.roadSlots[subOf[kv.Key]] : -1;
                    if (slot >= 0 && CityMeshes.RoadSlot(slot, out int prof, out int surf))
                    {
                        if (surf >= (int)CityMeshes.Surface.ConcreteNew) kind = 5;
                        else if (prof == CityMeshes.JunctionProfile)
                        {
                            var inner = new Vector2(mid.x + o.x - nrm.x * 0.3f, mid.y + o.z - nrm.y * 0.3f);
                            int li = CityMeshes.LotPavedForTools(map, inner);
                            kind = li >= 0 ? (map.lots[li].aisleOnly ? 3 : 2) : CityMeshes.ApronAtForTools(map, inner.x, inner.y) ? 4 : 1;
                        }
                    }
                    else kind = 5;
                    int steps = Mathf.Max(1, Mathf.RoundToInt(len / 0.5f)); float segM = len / steps;
                    float lapM = 0f, lapDy = 0f; string lapPair = null; Vector3 lapP = default;
                    float suM = 0f, suDy = 0f; Vector3 suP = default;
                    for (int s = 0; s < steps; s++)
                    {
                        var pl = Vector3.Lerp(A, B, (s + 0.5f) / steps);
                        if (pl.x < 0.4f || pl.z < 0.4f || pl.x > T - 0.4f || pl.z > T - 0.4f) continue;
                        var P = o + pl;
                        if (!Physics.Raycast(P + n3 * 0.05f + Vector3.up * 0.5f, Vector3.down, out var hit, 3f, mask, QueryTriggerInteraction.Ignore)) continue;
                        float dy = P.y - hit.point.y;   // > 0: the sheet stands proud of what lies past
                        if (dy < -0.002f) continue;    // the low side of a step: the higher sheet's edge is walked itself
                        if (dy > 0.6f) continue;       // a deck's or a retaining edge: the closing pass's fascias (not this audit's)
                        if (dy <= 0.002f && hit.collider.name != "Roads") { M[kind, 0] += segM; string fk = $"{Kinds[kind]} FLUSH with {hit.collider.name}"; hist.TryGetValue(fk, out float fm); hist[fk] = fm + segM; continue; }   // flush with the ground
                        // see-under: eyes on the side the edge faces
                        bool seeUnder = false; string seen = "";
                        foreach (float D in dists)
                        {
                            foreach (float h in hs)
                            {
                                var E = P + n3 * D;
                                if (!Physics.Raycast(new Vector3(E.x, P.y + 6f, E.z), Vector3.down, out var gh, 12f, mask, QueryTriggerInteraction.Ignore)) continue;
                                E.y = gh.point.y + h;
                                foreach (float down in new[] { 0.001f, Mathf.Max(0.0015f, dy * 0.5f) })
                                {
                                    var Q = P - n3 * 0.002f + Vector3.down * down;
                                    var dir = Q - E; float L = dir.magnitude; dir /= L;
                                    bool any = Physics.Raycast(E, dir, out var rh, L + 30f, mask, QueryTriggerInteraction.Ignore);
                                    if (any && rh.distance < L - 0.01f) continue;   // something stands before it: not seen
                                    if (!any || rh.distance > L + 0.02f) { seeUnder = true; seen = any ? $"{rh.collider.name} {rh.distance - L:0.00} m on" : "the sky"; break; }
                                }
                                if (seeUnder) break;
                            }
                            if (seeUnder) { seen += $" (eye {D:0} m)"; break; }
                        }
                        if (dy <= 0.002f)
                        {
                            // level with pavement past: a crack
                            M[kind, 0] += segM;
                            if (seeUnder) { M[kind, 4] += segM; worst.Add((segM, $"SEE-UNDER crack {Kinds[kind]} tile {tx},{tz} at ({P.x:0.0},{P.y:0.000},{P.z:0.0}) facing ({nrm.x:+0.00;-0.00},{nrm.y:+0.00;-0.00}) ray met {seen}")); }
                            continue;
                        }
                        { string bin = dy < 0.006f ? "2-6 mm" : dy < 0.015f ? "6-15 mm" : dy < 0.05f ? "15-50 mm" : dy < 0.15f ? "50-150 mm" : "150-600 mm"; string key = $"{Kinds[kind]} over {hit.collider.name} {bin}"; hist.TryGetValue(key, out float hm); hist[key] = hm + segM; }
                        // proud: is there a face, and does it reach what lies past?
                        float depth = Mathf.Min(dy, 0.3f);
                        bool face = Physics.Raycast(P + n3 * 0.004f + Vector3.down * (depth * 0.5f), -n3, out var f1, 0.015f, mask, QueryTriggerInteraction.Ignore) && Vector3.Dot(f1.normal, n3) > 0.3f;
                        bool reach = face && (depth < 0.006f || (Physics.Raycast(P + n3 * 0.004f + Vector3.down * (depth - 0.003f), -n3, out var f2, 0.015f, mask, QueryTriggerInteraction.Ignore) && Vector3.Dot(f2.normal, n3) > 0.3f));
                        M[kind, face ? (reach ? 1 : 2) : 3] += segM;
                        if (hit.collider.name == "Roads" && dy <= 0.015f)
                        {
                            M[kind, 7] += segM; lapM += segM; lapDy = Mathf.Max(lapDy, dy);
                            if (lapPair == null)
                            {
                                int psm = 0; while (psm + 1 < subStart.Length && subStart[psm + 1] <= hit.triangleIndex) psm++;
                                int pslot = tm.roadSlots != null && psm < tm.roadSlots.Length ? (int)tm.roadSlots[psm] : -1;
                                lapPair = Kinds[kind] + " on " + Kinds[KindOf(pslot, new Vector2(hit.point.x, hit.point.z))]; lapP = P;
                            }
                        }
                        if (seeUnder) M[kind, 4] += segM;
                        if (seeUnder) { if (suM == 0f) suP = P; suM += segM; suDy = Mathf.Max(suDy, dy); }
                        else if (!face || dy <= 0.015f) M[kind, 5] += segM;
                        else M[kind, 6] += segM;
                        if (seeUnder) worst.Add((segM + dy, $"SEE-UNDER {Kinds[kind]} tile {tx},{tz} at ({P.x:0.0},{P.y:0.000},{P.z:0.0}) proud {dy * 1000f:0} mm over {hit.collider.name}, face {(face ? reach ? "to the land" : "short" : "none")}, facing ({nrm.x:+0.00;-0.00},{nrm.y:+0.00;-0.00}) ray met {seen}"));
                    }
                    if (suM >= 0.5f) seeU.Add((suM, suP, new Vector3(d2.x, 0f, d2.y) / len, n3, Kinds[kind], suDy));
                    if (lapM >= 0.5f) laps.Add((lapM, lapP, new Vector3(d2.x, 0f, d2.y) / len, n3, lapPair, lapDy));
                }
                Physics.queriesHitBackfaces = wasBack;
            }
            finally
            {
                Object.DestroyImmediate(go);
                foreach (var mm in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts })
                    if (mm != null) Object.DestroyImmediate(mm);
            }
        }
    }
}
