using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// GROUND (12-24, the owner's slide 6: "Sections off road still regularly have sharp angles and random patches"): the wood's
    /// floor beside the road, found and shown from the road as the PC draws it (PCLook), OLD | NEW in one run.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunFloor   (no -nographics; PSX_PROFILE=PC PSX_HD=1 PSX_TEX=enhanced)
    ///   PSX_FL_DIR, PSX_FL_TAG
    ///   PSX_FL_FIND   "i485west,h6": two-way streets near those race routes with a wood's edge beside them, the best first (fl_find_TAG.tsv)
    ///   PSX_FL_TOP    how many of those are photographed
    ///   PSX_FL_PLACES a tsv: id, x, z, yaw, eye height over the road, pitch, hour (TimeOfDay), dress (0 winter .. 4 snow, 5 patchy)
    ///   PSX_FL_STATES "old,new"
    ///   PSX_FL_KIT=1  the tree kit made again first (half an hour on one core: never with the card lock held)
    ///   PSX_FL_SHIPPED  a build's CityTiles folder: its tiles are read, none is built
    /// </summary>
    public static partial class CityRefSpots
    {
        sealed class FlSpot { public string id, note; public float x, z, yaw, up = 1.6f, pitch = -2f, y = float.NaN; public int hour = -1, dress = -1; public float score; }

        public static void RunFloor()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder("WOOD FLOOR " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            string dir = RaEnv("PSX_FL_DIR", "fl"), tag = RaEnv("PSX_FL_TAG", "run");
            Directory.CreateDirectory(dir);
            void Save() => File.WriteAllText(Path.Combine(dir, "fl_" + tag + ".txt"), log.ToString());
            try
            {
                Environment.SetEnvironmentVariable("PSX_PC_CONTENT", "1");
                var clock = System.Diagnostics.Stopwatch.StartNew();
                if (RaEnv("PSX_FL_KIT") == "1") { var k = PSXRacingBuilder.EnsureCityTreeKit(true); log.AppendLine($"tree kit made: {(k != null ? k.variants.Length + " species" : "NONE")} in {clock.Elapsed.TotalSeconds:0} s"); Save(); }
                FlPrepare(log);
                // the tiles a build has shipped, read and not built again (the woods floor is made at run time: it needs no tile of its own)
                string shipped = RaEnv("PSX_FL_SHIPPED");
                if (shipped != null)
                {
                    var mf = File.ReadLines(Path.Combine(shipped, CityTileCache.ManifestName)).FirstOrDefault(l => l.StartsWith("fingerprint="));
                    if (mf != null) { string fp = mf.Substring(12).Trim(); CityTileCache.EditorFingerprint = () => fp; }
                    Environment.SetEnvironmentVariable("PSX_TILECACHE_DIR", shipped); CityTileCache.Force = true; CityTileCache.Enabled = true; CityTileCache.Reset();
                    log.AppendLine($"tiles: {(CityTileCache.On ? "read, " : "BUILT LIVE, ")}{CityTileCache.Why}");
                }
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new Exception("Charlotte.unity did not open");
                var world = UnityEngine.Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get();
                if (world == null || map == null) throw new Exception("no CityWorld / city data");
                var sun = NightLookShots.FindSun(); var dressing = UnityEngine.Object.FindAnyObjectByType<SeasonDress>(FindObjectsInactive.Include);
                if (dressing == null || dressing.entries == null || dressing.entries.Length == 0)
                {
                    log.AppendLine("the scene has no dresser: made as the city's build does");
                    dressing = new GameObject("~floorDress").AddComponent<SeasonDress>(); dressing.entries = PSXRacingBuilder.CitySeasonEntries();
                    typeof(SeasonDress).GetMethod("Register", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.Invoke(dressing, null);
                }
                player.SetActive(false);
                foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (c.renderMode != RenderMode.WorldSpace) c.enabled = false;
                cam.nearClipPlane = Mathf.Min(cam.nearClipPlane, 0.2f);
                log.AppendLine($"scene open after {clock.Elapsed.TotalSeconds:0} s"); Save();
                var spots = new List<FlSpot>();
                string find = RaEnv("PSX_FL_FIND");
                if (find != null)
                {
                    var found = FlFind(map, world, find.Split(','), log);
                    var tsv = new StringBuilder("id\tx\tz\tyaw\tup\tpitch\thour\tdress\tscore\tnote\n");
                    foreach (var f in found) tsv.AppendLine(string.Format(inv, "{0}\t{1:0.0}\t{2:0.0}\t{3:0}\t{4:0.0}\t{5:0}\t{6}\t{7}\t{8:0.0}\t{9}", f.id, f.x, f.z, f.yaw, f.up, f.pitch, TimeOfDay.Sunset, 2, f.score, f.note));
                    File.WriteAllText(Path.Combine(dir, "fl_find_" + tag + ".tsv"), tsv.ToString());
                    log.AppendLine($"{found.Count} places found after {clock.Elapsed.TotalSeconds:0} s"); Save();
                    spots.AddRange(found.Take(int.Parse(RaEnv("PSX_FL_TOP", "0"), inv)));
                }
                string places = RaEnv("PSX_FL_PLACES");
                if (places != null)
                    foreach (var ln in File.ReadAllLines(places))
                    {
                        var q = ln.Split('\t'); if (q.Length < 4 || q[0] == "id" || q[0].StartsWith("#")) continue;
                        float F(int i, float d) => q.Length > i && float.TryParse(q[i], NumberStyles.Float, inv, out float v) ? v : d;
                        // "@route", metres along it, the look off the way ahead (deg): the lane of a race route (+ side metres to the right in column 9)
                        if (q[1].StartsWith("@"))
                        {
                            float left = F(2, 0); var edges = map.routes.Where(r => r.id == q[1].Substring(1)).Select(r => r.edges).FirstOrDefault() ?? CityTracks.Files.Where(t => t.route.id == q[1].Substring(1)).Select(t => t.route.edges).FirstOrDefault();
                            if (edges == null) { log.AppendLine("no route " + q[1]); continue; }
                            for (int k = 0; k < edges.Length; k++)
                            {
                                var e = map.edges[edges[k]]; if (left > e.length && k + 1 < edges.Length) { left -= e.length; continue; }
                                var nx = map.edges[edges[Mathf.Min(k + 1, edges.Length - 1)]]; bool fwd = k + 1 >= edges.Length || e.b == nx.a || e.b == nx.b; if (e.oneway) fwd = true;
                                float s0 = Mathf.Clamp(fwd ? left : e.length - left, 0f, e.length); var pt = e.PointAt(s0); var tg = e.TangentAt(s0) * (fwd ? 1f : -1f); var rg = new Vector2(tg.y, -tg.x); pt += rg * F(8, 0);
                                spots.Add(new FlSpot { id = q[0], x = pt.x, z = pt.y, yaw = Mathf.Atan2(tg.x, tg.y) * Mathf.Rad2Deg + F(3, 0), up = F(4, 1.6f), pitch = F(5, -2f), hour = (int)F(6, -1), dress = (int)F(7, -1), note = $"{q[1]} {F(2, 0):0} m: e{e.index} '{e.name}' at ({pt.x:0.0},{pt.y:0.0})" });
                                break;
                            }
                            continue;
                        }
                        // "!x": the place looked at; the eye stands on the nearest road, column 4 metres back along it
                        if (q[1].StartsWith("!"))
                        {
                            var at = new Vector2(float.Parse(q[1].Substring(1), inv), F(2, 0)); if (!map.NearestRoadPoint(at, 90f, false, out int en, out float sn, out _)) { log.AppendLine(q[0] + ": no road near"); continue; }
                            var e = map.edges[en]; float back = F(3, 14f); var ea = e.PointAt(Mathf.Clamp(sn - back, 0f, e.length)); var eb = e.PointAt(Mathf.Clamp(sn + back, 0f, e.length)); var ey = (ea - at).sqrMagnitude > (eb - at).sqrMagnitude ? ea : eb; var to = at - ey;
                            spots.Add(new FlSpot { id = q[0], x = ey.x, z = ey.y, yaw = Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg, up = F(4, 2f), pitch = F(5, -6f), hour = (int)F(6, -1), dress = (int)F(7, -1), note = $"looks at {at} from '{e.name}', {to.magnitude:0} m" });
                            continue;
                        }
                        spots.Add(new FlSpot { id = q[0], x = F(1, 0), z = F(2, 0), yaw = F(3, 0), up = F(4, 1.6f), pitch = F(5, -2f), hour = (int)F(6, -1), dress = (int)F(7, -1) });
                    }
                bool first = true, asked = false;
                foreach (var s in spots)
                {
                    var p = new Vector2(s.x, s.z);
                    float y = map.NearestRoadPoint(p, 60f, false, out int e0, out float s0, out _) ? map.edges[e0].YAt(s0) : 0f;
                    var eye = new Vector3(s.x, y + s.up, s.z);
                    var rot = Quaternion.Euler(-s.pitch, s.yaw, 0f);
                    int dress = s.dress < 0 ? (int)Season.Summer : s.dress; bool patchy = dress == 5;
                    // (the calendar says the season to everything that asks; a clear day)
                    RaceHandoff.CalendarDay = new[] { 15, 110, 191, 288, 15, 15 }[Mathf.Clamp(dress, 0, 5)]; RaceHandoff.WeatherOverride = (int)Weather.Clear;
                    TimeOfDay.Apply(s.hour < 0 ? TimeOfDay.Sunset : s.hour, sun);
                    var globals = UnityEngine.Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                    // (the forest listens first: a tile that stands up before it has its trees as cards for good)
                    if (first) { Environment.SetEnvironmentVariable("PSX_HD", "1"); Environment.SetEnvironmentVariable("PSX_CAR_HD", "1"); Environment.SetEnvironmentVariable("PSX_TEX", "enhanced"); PCLook.HookTrees(world, eye); }
                    world.EnsureRing(eye, 2); flWorld = world;
                    if (first) { first = false; if (!PCLook.On(log)) log.AppendLine("  NOT THE PC PICTURE: read the line above"); }
                    if (patchy && dressing != null) dressing.Apply((int)Season.Winter, (int)Season.Winter, true); else SetDress(dressing, world, dress);
                    NightGlow.PreviewAll(false); CarLights.PushGlobals();
                    if (!asked)
                    {
                        asked = true; if (RaEnv("PSX_FL_SLICE", "1") == "1" && CityMeshTrees.Instance != null) { CityMeshTrees.Instance.Flush(); for (int i = 0; i < 3; i++) log.AppendLine(CityMeshTrees.Instance.FloorSliceTest()); Save(); }
                        FlGate(dir, tag, log); Save();
                    }
                    if (("," + RaEnv("PSX_FL_COST", "") + ",").Contains("," + s.id + ","))
                    {
                        FlCost(s.id, cam, world, eye, rot, log); Save();
                    }
                    foreach (string state in RaEnv("PSX_FL_STATES", "old,new").Split(','))
                    {
                        FlState(state);
                        cam.fieldOfView = 60f; cam.transform.SetPositionAndRotation(eye, rot);
                        PCLook.Trees(cam, world, eye, 2);
                        SunShadows.RenderFor(cam);
                        var tex = PCLook.Shot(cam, 1916, 1027);
                        File.WriteAllBytes(Path.Combine(dir, $"{s.id}_{tag}_{state}.png"), tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
                        // from above, the trees left out: the floor's outline
                        if (RaEnv("PSX_FL_TOPS", "1") == "1")
                        {
                            int mask = cam.cullingMask; float near = cam.nearClipPlane, fov = cam.fieldOfView;
                            FlShowFloorsOnly(true);
                            var at = eye + rot * Vector3.forward * 20f;
                            cam.orthographic = true; cam.orthographicSize = 32f;
                            cam.transform.SetPositionAndRotation(new Vector3(at.x, y + 60f, at.z), Quaternion.Euler(90f, 0f, 0f));
                            PCLook.NoTrees();
                            tex = PCLook.Shot(cam, 1200, 1200, false);
                            File.WriteAllBytes(Path.Combine(dir, $"{s.id}_{tag}_{state}_top.png"), tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
                            FlShowFloorsOnly(false);
                            cam.orthographic = false; cam.fieldOfView = fov; cam.cullingMask = mask; cam.nearClipPlane = near;
                        }
                        log.AppendLine($"{s.id} {state} {DateTime.Now:HH:mm:ss}: {FlCount()}; worn: plants {SeasonDress.AppliedDress}, ground {SeasonDress.AppliedGround}{(SeasonDress.AppliedPatchy ? " patchy" : "")} {s.note}"); Save();
                    }
                }
            }
            catch (Exception ex) { log.AppendLine("FAILED " + ex); Debug.LogException(ex); code = 1; }
            FlState("new"); Save(); Debug.Log(log.ToString());
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        /// <summary>PSX_FL_GATE=1: everything is prepared; say so (ready_TAG) and wait for the graphics card to be ours (go_TAG).</summary>
        static void FlGate(string dir, string tag, StringBuilder log)
        {
            if (RaEnv("PSX_FL_GATE") != "1") return;
            string go = Path.Combine(dir, "go_" + tag); File.WriteAllText(Path.Combine(dir, "ready_" + tag), DateTime.Now.ToString("HH:mm:ss"));
            var w = System.Diagnostics.Stopwatch.StartNew(); while (!File.Exists(go) && w.Elapsed.TotalMinutes < 40) System.Threading.Thread.Sleep(500);
            log.AppendLine($"ready for the card at {DateTime.Now:HH:mm:ss}, waited {w.Elapsed.TotalSeconds:0} s");
        }

        /// <summary>What the live tiles' wood floors cost: renderers, triangles, vertices, and the ground they cover.</summary>
        static CityWorld flWorld;
        static string FlCount()
        {
            int n = 0; long tris = 0, verts = 0; double m2 = 0;
            // (objects that are not saved are not found by type: ask the city)
            if (flWorld == null) return "no city to count in";
            foreach (var mf in flWorld.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.name != CityMeshTrees.FloorName || mf.sharedMesh == null) continue;
                var m = mf.sharedMesh; n++; tris += m.GetIndexCount(0) / 3; verts += m.vertexCount;
                var v = m.vertices; var t = m.triangles;
                for (int i = 0; i < t.Length; i += 3) { var a = v[t[i + 1]] - v[t[i]]; var b = v[t[i + 2]] - v[t[i]]; m2 += Math.Abs(a.x * (double)b.z - a.z * (double)b.x) * 0.5; }
            }
            return $"{n} floors, {tris} triangles, {verts} vertices, {m2:0} m2 drawn; {WoodFloor.Built} built so far, {WoodFloor.BuildMs / Math.Max(1, WoodFloor.Built):0.00} ms each";
        }

        static readonly List<Renderer> flHidden = new List<Renderer>();
        static void FlShowFloorsOnly(bool only)
        {
            if (!only) { foreach (var r in flHidden) if (r != null) r.enabled = true; flHidden.Clear(); return; }
            foreach (var r in flWorld.GetComponentsInChildren<Renderer>())
                if (r.enabled && r.gameObject.layer == CityTrees.FoliageLayer && r.name != CityMeshTrees.FloorName) { r.enabled = false; flHidden.Add(r); }
        }

        /// <summary>Two-way streets (a double yellow line) near the routes with a wood's edge close beside them.</summary>
        static List<FlSpot> FlFind(CityMap map, CityWorld world, string[] routes, StringBuilder log)
        {
            world.EnsureRing(new Vector3(map.uptown.x, 0f, map.uptown.y), 0);   // (the trims and the building table)
            var tiles = new HashSet<(int, int)>();
            float T = CityMeshes.TileSize;
            void Near(Vector2 p, int r) { int cx = Mathf.FloorToInt(p.x / T), cz = Mathf.FloorToInt(p.y / T); for (int dz = -r; dz <= r; dz++) for (int dx = -r; dx <= r; dx++) tiles.Add((cx + dx, cz + dz)); }
            log.AppendLine("  routes known: " + string.Join(" ", map.routes.Select(r => r.id)));
            foreach (var r in map.routes)
            {
                if (!routes.Any(q => string.Equals(q.Trim(), r.id, StringComparison.OrdinalIgnoreCase))) continue;
                foreach (int ei in r.edges) { var e = map.edges[ei]; for (float s = 0f; s <= e.length; s += 60f) Near(e.PointAt(s), 1); }
                log.AppendLine($"  route {r.id}: {r.lengthM:0} m, {tiles.Count} tiles so far");
            }
            foreach (var f in CityTracks.Files)
            {
                if (map.routes.Any(r => r.id == f.route.id) || !routes.Any(q => string.Equals(q.Trim(), f.route.id, StringComparison.OrdinalIgnoreCase))) continue;
                foreach (int ei in f.route.edges) { var e = map.edges[ei]; for (float s = 0f; s <= e.length; s += 60f) Near(e.PointAt(s), 1); }
                log.AppendLine($"  track file {f.route.id}: {tiles.Count} tiles so far");
            }
            foreach (var q in routes) if (q.StartsWith("tile:")) { var c = q.Substring(5).Split('_'); Near(new Vector2((int.Parse(c[0]) + 0.5f) * T, (int.Parse(c[1]) + 0.5f) * T), 2); }
            var skirt = new List<Vector2>(); var boards = new List<(Vector2 p, string what)>();
            int built = 0;
            foreach (var (tx, tz) in tiles)
            {
                CityTrees.TreeTile tt; try { tt = CityTrees.Build(map, world.NodeTrims, world.Buildings, null, tx, tz); } catch (Exception ex) { log.AppendLine($"  tile {tx},{tz}: {ex.Message}"); continue; }
                built++;
                foreach (var t in tt.trees) if (t.stem == CityTrees.StemSkirt || t.stem == CityTrees.StemWallRow || t.stem == CityTrees.StemPineRow || t.stem == CityTrees.StemBackRow) skirt.Add(new Vector2(t.foot.x, t.foot.z));
                if (tt.signs != null) foreach (var sg in tt.signs.signs) if (sg.kind == CitySigns.Kind.Bulletin) boards.Add((sg.owner, sg.kind.ToString()));
            }
            log.AppendLine($"  {built} tiles planted, {skirt.Count} edge trees, {boards.Count} boards");
            var grid = new Dictionary<(int, int), List<Vector2>>();
            foreach (var p in skirt) { var k = (Mathf.FloorToInt(p.x / 32f), Mathf.FloorToInt(p.y / 32f)); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<Vector2>(); l.Add(p); }
            var res = new List<FlSpot>();
            foreach (var e in map.edges)
            {
                if (e.oneway || e.cls >= 5 || e.tunnel || e.length < 12f) continue;
                for (float s = 6f; s < e.length; s += 12f)
                {
                    var p = e.PointAt(s); var tk = (Mathf.FloorToInt(p.x / T), Mathf.FloorToInt(p.y / T)); if (!tiles.Contains(tk)) continue;
                    var t = e.TangentAt(s); var right = new Vector2(t.y, -t.x);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var n = right * side; int c = 0, near = 0;
                        for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                            if (grid.TryGetValue((Mathf.FloorToInt(p.x / 32f) + dx, Mathf.FloorToInt(p.y / 32f) + dz), out var l))
                                foreach (var q in l) { var d = q - p; float f = Vector2.Dot(d, n), a = Mathf.Abs(Vector2.Dot(d, t)); if (f > 4f && f < 34f && a < 20f) { c++; if (f < 16f) near++; } }
                        if (near < 5) continue;
                        float bd = 999f; string side2 = "";
                        foreach (var b in boards) { var d = b.p - p; float f = Vector2.Dot(d, n); if (f < 5f) continue; float m = d.magnitude; if (m < bd) { bd = m; side2 = Vector2.Dot(d, new Vector2(-n.y, n.x)) > 0f ? "left" : "right"; } }
                        float yaw = Mathf.Atan2(n.x, n.y) * Mathf.Rad2Deg;
                        // (his picture: no walk and no kerb, a yellow line, a billboard off to the left, a freeway close by)
                        bool bare = CityMeshes.PlannedWalkW(map, e, side < 0 ? 1 : -1, s) <= 0f && !CityMeshes.WalkEdge(map, e);
                        float fw = 999f; for (int q = 0; q < 8; q++) { var fp = p + (Vector2)(Quaternion.Euler(0, 0, q * 45f) * Vector2.right) * 60f; if (map.NearestRoadPoint(fp, 60f, false, out int fe, out float fs, out _) && fe >= 0 && map.edges[fe].cls >= 5) fw = Mathf.Min(fw, (map.edges[fe].PointAt(fs) - p).magnitude); }
                        float score = near + 0.3f * c + (bare ? 14f : 0f) + (bd > 40f && bd < 190f && side2 == "left" ? 12f : bd < 190f ? 4f : 0f) + (fw < 130f ? 6f : 0f) + (e.cls >= 1 ? 4f : 0f);
                        res.Add(new FlSpot { x = p.x, z = p.y, yaw = yaw, up = 2.0f, pitch = -4f, score = score, note = $"e{e.index} '{e.name}' cls {e.cls} lanes {e.lanes} {(bare ? "bare edge" : "walk or kerb")}, {near} edge trees within 16 m, {c} in the frame, nearest board {bd:0} m {side2}, freeway {fw:0} m" });
                    }
                }
            }
            res = res.OrderByDescending(r => r.score).ToList();
            // (one a place: 60 m apart)
            var keep = new List<FlSpot>();
            foreach (var r in res) { if (keep.Any(k => (new Vector2(k.x, k.z) - new Vector2(r.x, r.z)).sqrMagnitude < 3600f)) continue; r.id = "f" + keep.Count.ToString("00"); keep.Add(r); if (keep.Count >= 60) break; }
            return keep;
        }

        /// <summary>What the floors add to a frame at this eye. A tenth of a millisecond cannot be read out of a whole frame on a busy machine, so the
        /// floors in view are drawn FlCostN times over the finished picture's own depth (1920 x 1080, no image effects) and the time divided by it.</summary>
        const int FlCostN = 60;
        static void FlCost(string id, Camera cam, CityWorld world, Vector3 eye, Quaternion rot, StringBuilder log)
        {
            var inv = CultureInfo.InvariantCulture; var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32); var px = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var go = new GameObject("~floorCost") { hideFlags = HideFlags.HideAndDontSave }; var bare = go.AddComponent<Camera>(); bare.CopyFrom(cam); bare.enabled = false; bare.targetTexture = rt; bare.allowHDR = false; bare.allowMSAA = false; bare.fieldOfView = 60f;
            bare.transform.SetPositionAndRotation(eye, rot);
            void Sync() { RenderTexture.active = rt; px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); px.Apply(); RenderTexture.active = null; }
            foreach (var st in new[] { "old", "new", "old", "new" })
            {
                FlState(st); PCLook.Trees(bare, world, eye, 2); CityMeshTrees.Instance.Forest.DrawNow(bare); bare.Render(); Sync();
                var pl = GeometryUtility.CalculateFrustumPlanes(bare); int tris = 0;
                var floors = world.GetComponentsInChildren<MeshRenderer>(true).Where(q => q.name == CityMeshTrees.FloorName && q.enabled && GeometryUtility.TestPlanesAABB(pl, q.bounds)).ToArray();
                foreach (var f in floors) tris += (int)f.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3;
                UnityEngine.Rendering.CommandBuffer Many(int n)
                {
                    var c = new UnityEngine.Rendering.CommandBuffer { name = "floorCost" }; c.SetRenderTarget(rt); c.SetViewProjectionMatrices(bare.worldToCameraMatrix, bare.projectionMatrix);
                    for (int k = 0; k < n; k++) foreach (var f in floors) c.DrawRenderer(f, f.sharedMaterial, 0, 0); return c;
                }
                var none = Many(0); var many = Many(FlCostN); var t0 = new List<double>(); var t1 = new List<double>(); var sw = new System.Diagnostics.Stopwatch();
                for (int i = 0; i < 64; i++) { bool on = (i & 1) == 1; sw.Restart(); Graphics.ExecuteCommandBuffer(on ? many : none); Sync(); if (i >= 4) (on ? t1 : t0).Add(sw.Elapsed.TotalMilliseconds); }
                none.Release(); many.Release(); t0.Sort(); t1.Sort();
                log.AppendLine(string.Format(inv, "{0} COST {1}: {2} floors in view, {3} triangles: {4:0.000} ms a frame (the quickest of 30: {5:0.000}); {6} times over the picture took {7:0.0} ms, nothing {8:0.00} ms", id, st, floors.Length, tris,
                    (t1[t1.Count / 2] - t0[t0.Count / 2]) / FlCostN, (t1[0] - t0[0]) / FlCostN, FlCostN, t1[t1.Count / 2], t0[t0.Count / 2]));
            }
            UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(px);
        }

        static void FlPrepare(StringBuilder log) { var s = PSXRacingBuilder.EnsureWoodFloor(); log.AppendLine("floor set: " + (s != null ? s.tex[2].name : "mulch")); WoodFloor.BuildMs = 0; WoodFloor.Built = 0; }
        static void FlState(string state) { WoodFloor.On = state != "old"; }
    }
}
