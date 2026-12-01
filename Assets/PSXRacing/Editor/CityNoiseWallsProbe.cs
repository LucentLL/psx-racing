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
    /// <summary>
    /// NOISE WALLS (2026-12-01): the proof of CityNoiseWalls in edit mode.
    ///   -executeMethod PSXRacing.EditorTools.CityNoiseWallsProbe.Run   (no -nographics)
    ///   PSX_NW_WALLS=id,id,...   the OSM walls to stand beside (default: the I-77 walls); each gets a pose on the
    ///                            nearest motorway carriageway at its middle drawn post, heading with the traffic
    ///   PSX_NW_POSES=file        extra rows "id x z heading" (tab separated)
    /// Writes (sandbox root): nw_probe.txt (the census of every wall, the poses, the tile identity check: five
    /// tiles with no wall built OLD and NEW, every mesh's vertex and triangle count and a position hash; the
    /// brightness of the wall against the city's concrete barrier in the same frame), and
    /// Screenshots/nw/&lt;id&gt;_&lt;view&gt;_&lt;OLD|NEW&gt;.png: cockpit at noon, dusk and night (headlamps), chase at noon, a plan.
    /// </summary>
    public static class CityNoiseWallsProbe
    {
        static readonly CultureInfo inv = CultureInfo.InvariantCulture;

        static void Dress()
        {
            var sd = Object.FindAnyObjectByType<SeasonDress>();
            if (sd == null) return;
            var reg = typeof(SeasonDress).GetMethod("Register", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            reg?.Invoke(sd, null);
            sd.Apply(Seasons.CurrentDress);
        }

        static string MeshSig(Mesh m)
        {
            if (m == null) return "null";
            var v = m.vertices;
            long h = 17;
            foreach (var p in v) h = h * 31 + Mathf.RoundToInt(p.x * 1000f) * 7 + Mathf.RoundToInt(p.y * 1000f) * 13 + Mathf.RoundToInt(p.z * 1000f);
            int tris = 0;
            for (int s = 0; s < m.subMeshCount; s++) tris += (int)m.GetIndexCount(s) / 3;
            return $"{v.Length}v {tris}t #{h & 0xFFFFFFFF:X8}";
        }

        static readonly string[] MeshNames = { "ground", "roads", "barriers", "kerbs", "water", "banks", "buildings", "buildingCollider", "lampPosts", "guardrails", "structure", "medianPlants", "noiseWalls" };
        static Mesh M(CityMeshes.TileMeshes tm, int i)
        {
            switch (i)
            {
                case 0: return tm.ground; case 1: return tm.roads; case 2: return tm.barriers; case 3: return tm.kerbs;
                case 4: return tm.water; case 5: return tm.banks; case 6: return tm.buildings; case 7: return tm.buildingCollider;
                case 8: return tm.lampPosts; case 9: return tm.guardrails; case 10: return tm.structure; case 11: return tm.medianPlants;
                default: return tm.noiseWalls;
            }
        }

        public static void Run()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string dir = Path.Combine(root, "Screenshots", "nw");
            Directory.CreateDirectory(dir);
            var log = new StringBuilder($"NOISE WALLS PROBE {System.DateTime.Now:yyyy-MM-dd HH:mm}\n");
            PSXScreenshotTool.HeightOverride = 1080;
            int code = 0;
            try
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var world = Object.FindAnyObjectByType<CityWorld>();
                var map = CityMap.Get();
                if (world == null || map == null) throw new System.Exception("no CityWorld / city data");
                log.Append($"tile cache {(CityTileCache.Enabled ? "ON" : "off")}\n");
                log.Append(CityNoiseWalls.Census(map));

                // ---- the tile identity check: OLD and NEW builds of tiles with no wall, and of wall tiles
                var wallTiles = new HashSet<(int, int)>();
                foreach (var w in CityNoiseWalls.Walls)
                    for (int k = 0; k < w.panels; k++)
                        if (w.clear[k]) wallTiles.Add((Mathf.FloorToInt(w.post[k].x / CityMeshes.TileSize), Mathf.FloorToInt(w.post[k].y / CityMeshes.TileSize)));
                // (the world's trims and building table are made on its first tile)
                {
                    var f = wallTiles.First();
                    world.EnsureRing(new Vector3((f.Item1 + 0.5f) * CityMeshes.TileSize, 0f, (f.Item2 + 0.5f) * CityMeshes.TileSize), 0);
                    world.DropAll();
                    if (world.NodeTrims == null) throw new System.Exception("no trims after a tile");
                }
                var plain = new List<(int, int)>();
                foreach (var t in wallTiles.OrderBy(t => t.Item1 * 1000 + t.Item2))
                    foreach (var n in new[] { (t.Item1 + 1, t.Item2), (t.Item1 - 1, t.Item2), (t.Item1, t.Item2 + 1), (t.Item1, t.Item2 - 1) })
                        if (!wallTiles.Contains(n) && !plain.Contains(n) && plain.Count < 5) plain.Add(n);
                var withWall = wallTiles.OrderBy(t => t.Item1 * 1000 + t.Item2).Take(2).ToList();
                log.Append("TILE IDENTITY (OLD = PSX_CITY_NOISEWALLS=0, NEW = on; every mesh: vertices, triangles, position hash)\n");
                int same = 0, diff = 0;
                foreach (var (tx, tz) in plain.Concat(withWall))
                {
                    bool hasWall = wallTiles.Contains((tx, tz));
                    CityNoiseWalls.On = false;
                    var a = CityMeshes.Build(map, world.NodeTrims, world.Buildings, tx, tz);
                    var sa = Enumerable.Range(0, MeshNames.Length).Select(i => MeshSig(M(a, i))).ToArray();
                    CityNoiseWalls.On = true;
                    int statTris0 = CityNoiseWalls.StatTris; double ms0 = CityNoiseWalls.StatMs;
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var b = CityMeshes.Build(map, world.NodeTrims, world.Buildings, tx, tz);
                    double buildMs = clock.Elapsed.TotalMilliseconds;
                    var sb2 = Enumerable.Range(0, MeshNames.Length).Select(i => MeshSig(M(b, i))).ToArray();
                    log.Append($"  tile {tx} {tz} ({(hasWall ? "HAS WALL" : "no wall")}), whole build {buildMs:0} ms, walls {CityNoiseWalls.StatMs - ms0:0.00} ms {CityNoiseWalls.StatTris - statTris0} tris\n");
                    for (int i = 0; i < MeshNames.Length; i++)
                    {
                        bool eq = sa[i] == sb2[i];
                        if (i < MeshNames.Length - 1) { if (eq) same++; else diff++; }
                        log.Append($"    {MeshNames[i],-16} OLD {sa[i],-28} NEW {sb2[i],-28} {(eq ? "same" : "DIFFERENT")}\n");
                    }
                }
                log.Append($"  existing meshes identical OLD | NEW: {same}, different: {diff}\n");

                // (follow-up) the freeway lamp posts standing behind a shoulder wall (within 6 m of its line, on its back side)
                if (System.Environment.GetEnvironmentVariable("PSX_NW_LAMPS") != "0")
                {
                    CityNoiseWalls.On = true;
                    int behind = 0, lampsNear = 0, seatedPosts = 0;
                    foreach (var w in CityNoiseWalls.Walls) seatedPosts += w.seated;
                    foreach (var (tx, tz) in wallTiles)
                    {
                        var tm = CityMeshes.Build(map, world.NodeTrims, world.Buildings, tx, tz);
                        foreach (var l in tm.lamps)
                        {
                            var f = new Vector2(l.foot.x + tm.origin.x, l.foot.z + tm.origin.z);
                            if (Mathf.FloorToInt(f.x / CityMeshes.TileSize) != tx || Mathf.FloorToInt(f.y / CityMeshes.TileSize) != tz) continue;
                            bool isBehind = false, isNear = false;
                            foreach (var w in CityNoiseWalls.Walls)
                            {
                                if (w.kind != CityNoiseWalls.KindShoulder || f.x < w.min.x - 20f || f.x > w.max.x + 20f || f.y < w.min.y - 20f || f.y > w.max.y + 20f) continue;
                                for (int k = 0; k < w.panels && !isBehind; k++)
                                {
                                    if (!w.clear[k]) continue;
                                    Vector2 a = w.post[k], d = w.post[k + 1] - a;
                                    float t = Mathf.Clamp01(Vector2.Dot(f - a, d) / Mathf.Max(d.sqrMagnitude, 1e-6f));
                                    var q = a + d * t;
                                    if ((f - q).magnitude > 6f) continue;
                                    isNear = true;
                                    var front = new Vector2(-d.y, d.x).normalized * w.side;
                                    if (Vector2.Dot(f - q, front) < 0f) isBehind = true;
                                }
                            }
                            if (isNear) lampsNear++;
                            if (isBehind) behind++;
                        }
                    }
                    log.Append($"LAMPS: {lampsNear} street lamp posts within 6 m of a shoulder wall, {behind} of them BEHIND it (not moved); shoulder posts seated on the drawn edge: {seatedPosts}\n");
                }

                // ---- the poses
                var poses = new List<(string id, Vector2 p, float hdg)>();
                var ends = new Dictionary<string, (Vector2 at, Vector2 u, Vector2 front)>();
                string ids = System.Environment.GetEnvironmentVariable("PSX_NW_WALLS");
                if (string.IsNullOrWhiteSpace(ids)) ids = "837691867,839701959,837691825,839701960";
                foreach (var tok in ids.Split(','))
                {
                    if (!long.TryParse(tok.Trim(), out long id)) continue;
                    var w = CityNoiseWalls.Walls.FirstOrDefault(q => q.id == id);
                    if (w == null) { log.Append($"  wall {id}: not in the data\n"); continue; }
                    var drawn = Enumerable.Range(0, w.panels).Where(k => w.clear[k]).ToList();
                    if (drawn.Count == 0) { log.Append($"  wall {id}: nothing drawn\n"); continue; }
                    int kk = drawn[drawn.Count / 2];
                    var at = w.post[kk];
                    // the nearest motorway carriageway (not a ramp), with the traffic, standing back so the wall runs ahead
                    int best = -1; float bd = 1e9f, bs = 0f;
                    for (int e = 0; e < map.edges.Length; e++)
                    {
                        var E = map.edges[e];
                        if (E.cls < 5 || E.link) continue;
                        for (int s = 0; s + 1 < E.pts.Length; s++)
                        {
                            Vector2 a0 = E.pts[s], d = E.pts[s + 1] - a0;
                            float t = Mathf.Clamp01(Vector2.Dot(at - a0, d) / Mathf.Max(d.sqrMagnitude, 1e-6f));
                            float dd = (a0 + d * t - at).magnitude;
                            if (dd < bd) { bd = dd; best = e; bs = E.s[s] + t * d.magnitude; }
                        }
                    }
                    if (best < 0 || bd > 80f) { log.Append($"  wall {id}: no motorway within 80 m\n"); continue; }
                    var Ed = map.edges[best];
                    float s0 = Mathf.Max(0f, bs - 60f);
                    var tan = Ed.TangentAt(s0);
                    var p0 = Ed.PointAt(s0);
                    // the right-hand lane: the outer lane, toward the wall's side
                    var right = new Vector2(tan.y, -tan.x);
                    float side = Mathf.Sign(Vector2.Dot(at - Ed.PointAt(bs), right));
                    p0 += right * side * Mathf.Max(0f, Ed.width * 0.5f - 5f);
                    float hdg = Mathf.Atan2(tan.x, tan.y) * Mathf.Rad2Deg;
                    poses.Add(("w" + id, p0, hdg));
                    log.Append(string.Format(inv, "  pose w{0}: car ({1:0.0}, {2:0.0}) heading {3:0} on e{4} '{5}' ({6} lanes, {7:0.0} m), the wall's post {8} at ({9:0.0}, {10:0.0}) {11:0.0} m off its line, {12}\n",
                        id, p0.x, p0.y, hdg, best, Ed.name, Ed.lanes, Ed.width, kk, at.x, at.y, bd, w.kind == CityNoiseWalls.KindShoulder ? "SHOULDER" : "SET-BACK"));
                }
                // THE RUN ENDS: where a wall breaks (a road, a ramp, a deck), each seen from the front
                string endIds = System.Environment.GetEnvironmentVariable("PSX_NW_ENDS") ?? "837691867,836960250,836960218,1486202849";
                foreach (var tok in endIds.Split(','))
                {
                    if (!long.TryParse(tok.Trim(), out long id)) continue;
                    var w = CityNoiseWalls.Walls.FirstOrDefault(q => q.id == id);
                    if (w == null) continue;
                    int got = 0;
                    for (int k = 0; k < w.panels && got < 2; k++)
                    {
                        bool endHere = w.clear[k] && (k + 1 >= w.panels || !w.clear[k + 1]);
                        bool startHere = w.clear[k] && (k == 0 || !w.clear[k - 1]);
                        if (!endHere && !startHere) continue;
                        if (k == 0 || k + 1 >= w.panels) continue;   // only the breaks the generator made, not the mapped ends
                        var at = endHere ? w.post[k + 1] : w.post[k];
                        var u = (w.post[k + 1] - w.post[k]).normalized * (endHere ? 1f : -1f);   // out of the run
                        var front = new Vector2(-(w.post[k + 1] - w.post[k]).normalized.y, (w.post[k + 1] - w.post[k]).normalized.x) * w.side;
                        string pid = $"w{id}_end{got}";
                        poses.Add((pid, at + front * 14f - u * 25f, Mathf.Atan2(u.x, u.y) * Mathf.Rad2Deg));
                        ends[pid] = (at, u, front);
                        log.Append(string.Format(inv, "  end pose {0}: the run {1} at post ({2:0.0}, {3:0.0})\n", pid, endHere ? "ends" : "starts", at.x, at.y));
                        got++;
                    }
                }
                string pf = System.Environment.GetEnvironmentVariable("PSX_NW_POSES");
                if (!string.IsNullOrWhiteSpace(pf) && File.Exists(pf))
                    foreach (var r in File.ReadAllLines(pf).Where(r => r.Length > 0 && !r.StartsWith("#")).Select(r => r.Split('\t')).Where(c => c.Length >= 4))
                        poses.Add((r[0], new Vector2(float.Parse(r[1], inv), float.Parse(r[2], inv)), float.Parse(r[3], inv)));

                var sun = NightLookShots.FindSun();
                var car = player.GetComponent<CarController>();
                var globals = Object.FindAnyObjectByType<PSXGlobals>();
                var path = Object.FindAnyObjectByType<TrackPath>();
                string[] views = { "driver_noon", "driver_dusk", "driver_night", "chase_noon", "plan" };
                string[] endViews = { "end_noon", "plan" };
                foreach (var (id, p2, hdg) in poses)
                {
                    float y = 0f;
                    if (map.NearestRoadPoint(p2, 40f, false, out int ei0, out float es0, out _)) y = map.edges[ei0].YAt(es0);
                    var fwd = new Vector3(Mathf.Sin(hdg * Mathf.Deg2Rad), 0f, Mathf.Cos(hdg * Mathf.Deg2Rad));
                    var rot = Quaternion.LookRotation(fwd, Vector3.up);
                    var pos = new Vector3(p2.x, y + 0.35f, p2.y);
                    foreach (bool on in new[] { false, true })
                    {
                        string tag = on ? "NEW" : "OLD";
                        CityNoiseWalls.On = on;
                        RaceHandoff.CalendarDay = ColourSpots.DayIn(Season.Fall);
                        RaceHandoff.WeatherOverride = (int)Weather.Clear;
                        Dress();
                        if (car != null) car.TeleportTo(pos, rot); else player.transform.SetPositionAndRotation(pos, rot);
                        world.DropAll();
                        world.EnsureRing(pos, 1);
                        world.EnsureRing(pos + fwd * 120f, 1);
                        Dress();
                        foreach (var view in ends.ContainsKey(id) ? endViews : views)
                        {
                            if (ends.TryGetValue(id, out var en)) { endAt = en.at; endU = en.u; endFront = en.front; }
                            int hour = view.EndsWith("_night") ? TimeOfDay.Night : view.EndsWith("_dusk") ? TimeOfDay.Dusk : TimeOfDay.Noon;
                            Shoot(cam, player, sun, globals, path, def, id, view, tag, hour, p2, y, fwd, dir, on, log);
                        }
                    }
                }
                log.Append("NOISE WALLS PROBE OK\n");
            }
            catch (System.Exception ex) { log.Append("NOISE WALLS PROBE FAILED: " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally
            {
                RaceHandoff.WeatherOverride = -1;
                log.Append("tiles built with walls this run:\n  " + string.Join("\n  ", CityNoiseWalls.TileLog) + "\n");
                File.WriteAllText(Path.Combine(root, "nw_probe.txt"), log.ToString());
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static Vector2 endAt, endU, endFront;

        static void Shoot(Camera cam, GameObject player, Light sun, PSXGlobals globals, TrackPath path, TrackCatalog.TrackDef def,
                          string id, string view, string tag, int hour, Vector2 p2, float y, Vector3 fwd, string dir, bool on, StringBuilder log)
        {
            TimeOfDay.Apply(hour, sun);
            if (globals != null) globals.Apply();
            var hd = TimeOfDay.At(hour);
            NightGlow.PreviewAll(hd.lightsOn);
            foreach (var l in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) l.PreviewBuild(hd.lightsOn, false);
            PSXTexDecode.StampAll();
            float nearWas = cam.nearClipPlane;
            cam.ResetProjectionMatrix();
            cam.orthographic = false;
            Vector3 eye; Quaternion look; float shift = 0f;
            if (view == "plan")
            {
                eye = new Vector3(p2.x, y + 45f, p2.y) + fwd * 60f;
                look = Quaternion.LookRotation(Vector3.down, fwd);
                cam.orthographic = true;
                cam.orthographicSize = 50f;
                cam.nearClipPlane = 30f;
            }
            else if (view.StartsWith("end"))
            {
                // from the traffic side, 9 m out and 7 m back along the run, at 2 m: the end post, the barrier's cap, the return
                float gy = CityMeshes.LatticeAt(CityMap.Get(), endAt.x, endAt.y);
                var e2 = endAt + endFront * 9f - endU * 7f;
                eye = new Vector3(e2.x, Mathf.Max(gy, y) + 2f, e2.y);
                look = Quaternion.LookRotation(new Vector3(endAt.x, Mathf.Max(gy, y) + 1.8f, endAt.y) - eye, Vector3.up);
                cam.fieldOfView = 60f;
            }
            else if (view.StartsWith("driver"))
            {
                // the driver's eye: 1.15 m up, 0.37 m left of the car's middle, the photos' 60 degrees
                var right = Vector3.Cross(Vector3.up, fwd).normalized;
                eye = player.transform.position + Vector3.up * 1.15f - right * 0.37f + fwd * 0.3f;
                look = Quaternion.LookRotation(fwd + Vector3.down * 0.03f, Vector3.up);
                cam.fieldOfView = 60f;
            }
            else
            {
                var v = view.StartsWith("cockpit") ? ChaseCamera.View.Cockpit : ChaseCamera.View.Chase;
                ChaseCamera.SteadyPose(v, 16f / 9f, 0f, ChaseCamera.DefaultSpeedFullMps, player.transform,
                                       ChaseCamera.FrameOf(player), default, out eye, out look, out float fov, out shift);
                cam.fieldOfView = fov;
            }
            cam.transform.SetPositionAndRotation(eye, look);
            if (globals != null && view != "plan")
            {
                globals.adapt = ExposureAdapt.SteadyFor(eye, player.transform, sun != null ? -sun.transform.forward : Vector3.up,
                                                        globals.night, path, def, globals.dayFill);
                globals.Apply();
            }
            CarLights.PushGlobals();
            StreetLights.Push(eye, look * Vector3.forward);
            var shadowsWas = sun != null ? sun.shadows : LightShadows.None;
            if (view == "plan" && sun != null) sun.shadows = LightShadows.None;
            SunShadows.RenderFor(cam);
            cam.aspect = 16f / 9f;
            if (Mathf.Abs(shift) > 1e-5f) cam.projectionMatrix = ChaseCamera.ShiftedProjection(cam.fieldOfView, cam.aspect, cam.nearClipPlane, cam.farClipPlane, shift);
            string name = $"nw/{id}_{view}_{tag}";
            // the driver's and the end views: no car body in the way (its cabin is not drawn from inside)
            var carR = view.StartsWith("driver") || view.StartsWith("end") ? player.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToList() : new List<Renderer>();
            foreach (var r in carR) r.enabled = false;
            PSXScreenshotTool.ShotAs(cam, name, eye, look);
            // THE LIGHT: in the NEW frames, the wall's pixels (the frame minus the frame without the walls)
            // against the city barrier's pixels (the frame minus the frame without the barriers)
            if (on && view != "plan")
            {
                var walls = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Where(r => r.name == "NoiseWalls").ToList();
                var bars = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Where(r => r.name == "Barriers").ToList();
                foreach (var r in walls) r.enabled = false;
                PSXScreenshotTool.ShotAs(cam, name + "_nowall", eye, look);
                foreach (var r in walls) r.enabled = true;
                foreach (var r in bars) r.enabled = false;
                PSXScreenshotTool.ShotAs(cam, name + "_nobar", eye, look);
                foreach (var r in bars) r.enabled = true;
                Measure(Path.Combine(dir, $"{id}_{view}_{tag}"), log, $"{id} {view}");
            }
            foreach (var r in carR) r.enabled = true;
            cam.ResetProjectionMatrix(); cam.ResetAspect(); cam.orthographic = false;
            if (sun != null) sun.shadows = shadowsWas;
            cam.nearClipPlane = nearWas;
        }

        static Color32[] Load(string f, out int w, out int h)
        {
            var t = new Texture2D(2, 2);
            t.LoadImage(File.ReadAllBytes(f));
            w = t.width; h = t.height;
            var px = t.GetPixels32();
            Object.DestroyImmediate(t);
            return px;
        }

        static float Lum(Color32 c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        /// <summary>Mean luminance (0-255, sRGB as written) of the wall's and of the barrier's pixels, by
        /// difference masks; the mask files are deleted after.</summary>
        static void Measure(string stem, StringBuilder log, string label)
        {
            string fN = stem + ".png", fW = stem + "_nowall.png", fB = stem + "_nobar.png";
            if (!File.Exists(fN) || !File.Exists(fW) || !File.Exists(fB)) { log.Append($"  LIGHT {label}: frames missing\n"); return; }
            var n = Load(fN, out int w, out int h); var nw = Load(fW, out _, out _); var nb = Load(fB, out _, out _);
            double sw = 0, sb = 0, swr = 0, swg = 0, swb = 0, sbr = 0, sbg = 0, sbb = 0; int cw = 0, cb = 0;
            for (int i = 0; i < n.Length && i < nw.Length && i < nb.Length; i++)
            {
                bool isWall = Mathf.Abs(Lum(n[i]) - Lum(nw[i])) > 6f || Mathf.Abs(n[i].r - nw[i].r) + Mathf.Abs(n[i].g - nw[i].g) + Mathf.Abs(n[i].b - nw[i].b) > 24;
                bool isBar = !isWall && (Mathf.Abs(n[i].r - nb[i].r) + Mathf.Abs(n[i].g - nb[i].g) + Mathf.Abs(n[i].b - nb[i].b) > 24);
                if (isWall) { sw += Lum(n[i]); swr += n[i].r; swg += n[i].g; swb += n[i].b; cw++; }
                else if (isBar) { sb += Lum(n[i]); sbr += n[i].r; sbg += n[i].g; sbb += n[i].b; cb++; }
            }
            string W = cw > 0 ? string.Format(inv, "{0:0.0} (rgb {1:0} {2:0} {3:0}, {4} px)", sw / cw, swr / cw, swg / cw, swb / cw, cw) : "none";
            string B = cb > 0 ? string.Format(inv, "{0:0.0} (rgb {1:0} {2:0} {3:0}, {4} px)", sb / cb, sbr / cb, sbg / cb, sbb / cb, cb) : "none";
            string ratio = cw > 0 && cb > 0 && sb > 0 ? string.Format(inv, "{0:0.00}", (sw / cw) / (sb / cb)) : "-";
            log.Append($"  LIGHT {label}: wall {W}; city barrier {B}; wall / barrier {ratio}\n");
            try { File.Delete(fW); File.Delete(fB); } catch { }
        }
    }
}
