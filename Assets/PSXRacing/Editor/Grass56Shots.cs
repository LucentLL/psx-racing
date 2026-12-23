using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing.City;
using Object = UnityEngine.Object;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// GRASS 5.6: one Unity run that answers every open grass question, ON THE PC'S OWN TIERS (PSX_PROFILE=PC, PSX_HD=1,
    /// PSX_PC_CONTENT=1, Enhanced textures, the PC quality level, 1920 x 1080; the log proves each: without PSX_PROFILE=PC the
    /// editor draws the web build - card trees, no 3D grass at all - which is why 12-21's median test saw no change).
    ///   edit mode, pictures: the city (planted medians, the lawn on the yard that falls away, open lawns), then the stages
    ///     (PSX_G56_STAGES), summer and spring, both sides of the road, OLD | NEW from the same scene and the same code;
    ///   play mode, cost: the first stage and the city, OLD against NEW, passes interleaved;
    ///   last, if PSX_G56_BUILD names a stage: that scene built again, for the plants the 128-kind limit refused.
    /// Each step writes as it goes: a run cut short keeps what it had. Silent (-psx-mute); run WITHOUT -quit.
    ///   -executeMethod PSXRacing.EditorTools.Grass56.Run
    /// Output: Screenshots/grass56/*.jpg, PSXRacing_grass56.txt
    /// </summary>
    [InitializeOnLoad]
    public static class Grass56
    {
        const string KeyOn = "grass56.on", KeyK = "grass56.k", KeyDone = "grass56.measured";
        static int frames;
        internal static string Root => Path.GetDirectoryName(Application.dataPath);
        internal static string OutFile => Path.Combine(Root, "PSXRacing_grass56.txt");
        internal static void Say(string s) { File.AppendAllText(OutFile, DateTime.Now.ToString("HH:mm:ss ") + s + "\n"); Debug.Log("[Grass56] " + s); }
        static string Env(string k, string d) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        internal static string[] Stages => Env("PSX_G56_STAGES", "BlowingRock,LittleSwitzerland").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        static string[] PlayIds => Env("PSX_G56_PLAY", Stages[0] + ",Charlotte").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

        static Grass56()
        {
            if (!SessionState.GetBool(KeyOn, false)) return;
            EditorApplication.update += Tick;
        }

        public static void Run()
        {
            if (File.Exists(OutFile)) File.Delete(OutFile);
            Directory.CreateDirectory(Path.Combine(Root, "Screenshots", "grass56"));
            int pc = Array.IndexOf(QualitySettings.names, "PC");
            if (pc >= 0) QualitySettings.SetQualityLevel(pc, true);
            TexturePrefs.Enhanced = true;
            Say($"PC profile {PlatformProfile.PC}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, aniso {QualitySettings.anisotropicFiltering}, HD wanted {TextureHD.Want}");
            void Step(string name, Action a)
            {
                var t = DateTime.Now;
                try { a(); Say($"{name}: {(DateTime.Now - t).TotalMinutes:0.0} min"); }
                catch (Exception e) { Say(name + " THREW " + e); Debug.LogException(e); }
            }
            if (Env("PSX_G56_HD", "1") != "0")
                Step("HD sets", () =>
                {
                    if (AssetDatabase.LoadAssetAtPath<TextureHDMap>(TextureHDTool.MapAsset) == null) { string err = TextureHDTool.Import(out int n); Say("HD sets imported: " + n + " " + err); TextureHD.ResetMap(); }
                    PSXTexDecode.StampAll();
                    Say($"HD tier: {TextureHD.SetCount} PBR sets + {TextureHD.RoadCount} road textures; no grass, lawn or ground texture is among them, so the grass is the same in every tier");
                });
            Step("city lawn", () =>
            {
                typeof(PSXRacingBuilder).GetMethod("CityLawnHD", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
                Say($"city lawn asset: {(Resources.Load<CityLawnSet>("CityLawnSet") != null)}");
            });
            if (Env("PSX_G56_CITY", "1") != "0") Step("city pictures", CityRefSpots.Grass56City);
            foreach (var id in Stages) if (Env("PSX_G56_STAGE", "1") != "0") Step(id + " pictures", () => CityRefSpots.Grass56Stage(id.Trim(), ""));
            if (Env("PSX_G56_PLAYON", "1") == "0") { Last(); return; }
            SessionState.SetInt(KeyK, 0);
            Begin();
        }

        static void Last()
        {
            SessionState.SetBool(KeyOn, false);
            string b = Env("PSX_G56_BUILD", "");
            if (b != "")
            {
                try
                {
                    var t0 = DateTime.Now;
                    TrackCatalog.TrackDef sd = null; foreach (var d in TrackCatalog.Scened) if (d.id == b) sd = d;
                    typeof(PSXRacingBuilder).GetMethod("ConfigureTextureImporters", BindingFlags.NonPublic | BindingFlags.Static)?.Invoke(null, null);
                    Say("build of " + b + " started");
                    PSXRacingBuilder.BuildOneForLab(sd);
                    Say($"{b} built in {(DateTime.Now - t0).TotalMinutes:0.0} min");
                    string bl = Path.Combine(Root, "PSXRacing_lab_build_log.txt");
                    if (File.Exists(bl)) foreach (var l in File.ReadAllLines(bl)) if (l.Contains("no room") || l.Contains("Stage plants") || l.Contains("Mesh forest kit") || l.Contains("fringe")) Say("  build: " + l.Trim());
                    CityRefSpots.Grass56Stage(b, "_built");
                }
                catch (Exception e) { Say("build THREW " + e); Debug.LogException(e); }
            }
            Say("DONE");
            EditorApplication.Exit(0);
        }

        // ---- play mode: the cost ----
        static void Begin()
        {
            int k = SessionState.GetInt(KeyK, 0);
            if (k >= PlayIds.Length) { Last(); return; }
            var def = Array.Find(TrackCatalog.All, d => d.id == PlayIds[k].Trim());
            if (def == null || !PSXScreenshotTool.Open(def, out _, out _)) { Say("no " + PlayIds[k] + " scene"); SessionState.SetInt(KeyK, k + 1); Begin(); return; }
            Say("play: " + PlayIds[k] + " opened");
            SessionState.SetBool(KeyOn, true); SessionState.SetBool(KeyDone, false);
            frames = 0;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying)
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && SessionState.GetBool(KeyDone, false))
                {
                    SessionState.SetBool(KeyDone, false);
                    SessionState.SetInt(KeyK, SessionState.GetInt(KeyK, 0) + 1);
                    EditorApplication.update -= Tick;
                    Begin();
                }
                return;
            }
            frames++;
            if (frames < 150 || SessionState.GetBool(KeyDone, false)) return;
            string id = PlayIds[SessionState.GetInt(KeyK, 0)].Trim();
            try { Measure(id); } catch (Exception e) { Say("play THREW " + e); }
            SessionState.SetBool(KeyDone, true);
            EditorApplication.ExitPlaymode();
        }

        static void Measure(string id)
        {
            var cam = Camera.main; var car = Object.FindAnyObjectByType<CarController>();
            var path = Object.FindAnyObjectByType<TrackPath>();
            var world = Object.FindAnyObjectByType<CityWorld>();
            if (cam == null || car == null) { Say("play: no camera or car"); return; }
            foreach (var cm in cam.GetComponents<MonoBehaviour>()) if (cm is ChaseCamera) cm.enabled = false;
            var sd = Object.FindAnyObjectByType<SeasonDress>(); if (sd != null) sd.Apply((int)Season.Summer);
            var sun = GameObject.Find("Sun")?.GetComponent<Light>(); if (sun != null) TimeOfDay.Apply(TimeOfDay.Noon, sun);
            var poses = new List<(Vector3, Quaternion)>();
            MeshForest forest; CityMeshTrees mt = null;
            var configs = new List<(string name, Action set)>();
            if (world != null)
            {
                // a planted median beside the car: the car stood there, its tiles up
                if (!CityRefSpots.Grass56MedianEye(world.Map, CityRefSpots.Grass56Medians[0], out var eye0, out var rot0, out _, out _)) { Say("play: no road at the median"); return; }
                car.TeleportTo(eye0 - Vector3.up * 0.6f, Quaternion.LookRotation(Vector3.ProjectOnPlane(rot0 * Vector3.forward, Vector3.up)));
                world.EnsureRing(eye0, 2);
                mt = CityMeshTrees.Instance;
                Say($"play city: 3D plants stand: {mt != null}, his grass in the kit: {CityMeshTrees.RealVergeBuilt}, baked tiles {CityTileCache.On}");
                if (mt != null) mt.Flush();
                forest = mt != null ? mt.Forest : null;
                for (int a = 0; a < 12; a++) poses.Add((eye0, Quaternion.Euler(0f, a * 30f, 0f) * rot0));
                configs.Add(("OLD", () => { CityMeshTrees.VergeMedians = false; CityLawnSet.Low = false; }));
                configs.Add(("NEW medians", () => { CityMeshTrees.VergeMedians = true; CityLawnSet.Low = false; }));
                configs.Add(("NEW medians + low lawn", () => { CityMeshTrees.VergeMedians = true; CityLawnSet.Low = true; }));
            }
            else
            {
                forest = Object.FindAnyObjectByType<MeshForest>();
                for (int i = 20; path != null && i < path.Count - 12 && poses.Count < 24; i += Mathf.Max(8, (path.Count - 32) / 24))
                {
                    Vector3 p0 = path.GetPoint(i), f = path.GetPoint(i + 4) - p0; f.y = 0f; f.Normalize();
                    var r = Vector3.Cross(Vector3.up, f);
                    poses.Add((p0 + r * path.roadWidth * 0.25f + Vector3.up * 1.2f, Quaternion.LookRotation(f + r * 0.12f + Vector3.down * 0.03f)));
                }
                configs.Add(("OLD", () => { StageGrass.Real = false; CityLawnSet.Low = false; }));
                configs.Add(("NEW", () => { StageGrass.Real = true; CityLawnSet.Low = false; }));
                configs.Add(("NEW + low lawn", () => { StageGrass.Real = true; CityLawnSet.Low = true; }));
            }
            var rt = new RenderTexture(1920, 1080, 32, RenderTextureFormat.ARGB32); rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var sw = new System.Diagnostics.Stopwatch();
            double Time1(Vector3 eye, Quaternion rot)
            {
                cam.transform.SetPositionAndRotation(eye, rot);
                StreetLights.Push(eye, rot * Vector3.forward);
                var best = new double[3];
                for (int k = 0; k < 3; k++)
                {
                    sw.Restart();
                    if (forest != null) forest.DrawNow(cam, true);
                    RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                    var prev = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = prev;
                    best[k] = sw.Elapsed.TotalMilliseconds;
                }
                Array.Sort(best); return best[1];
            }
            var sums = new Dictionary<string, List<double>>(); var plants = new long[4]; var tris = new long[4];
            foreach (var c in configs)
            {
                sums[c.name] = new List<double>();
                var t = System.Diagnostics.Stopwatch.StartNew(); c.set(); if (mt != null) mt.Flush();
                double flip = t.Elapsed.TotalMilliseconds;
                long tp = 0, tt = 0;
                foreach (var p in poses)
                {
                    Time1(p.Item1, p.Item2);   // (warm)
                    if (forest != null) { forest.DebugTally(plants, tris); foreach (var v in plants) tp += v; foreach (var v in tris) tt += v; }
                }
                Say($"  {id} {c.name}: switch {flip:0} ms; a view draws {tp / Mathf.Max(1, poses.Count):N0} plants, {tt / 1e6 / Mathf.Max(1, poses.Count):0.00} M plant triangles; forest buffers {(forest != null ? forest.GpuBytes / 1048576f : 0f):0} MB{(forest != null && forest.StageGrassReport != null ? "; " + forest.StageGrassReport : "")}{(mt != null ? "; his grass planted since start " + mt.VergePlants : "")}");
            }
            for (int pass = 0; pass < 4; pass++)
                foreach (var c in configs)
                {
                    c.set(); if (mt != null) mt.Flush();
                    Time1(poses[0].Item1, poses[0].Item2);
                    foreach (var p in poses) sums[c.name].Add(Time1(p.Item1, p.Item2));
                }
            double Mean(List<double> l) { double m = 0; foreach (var v in l) m += v; return m / Math.Max(1, l.Count); }
            double old = Mean(sums["OLD"]);
            Say($"COST {id}, play mode, PC tiers, summer noon, 1920 x 1080, {poses.Count} views x 4 passes (submit + one-pixel read back, median of 3):");
            foreach (var c in configs) { var l = sums[c.name]; l.Sort(); Say($"  {c.name,-24} mean {Mean(l):0.00} ms  p50 {l[l.Count / 2]:0.00}  p90 {l[(int)(l.Count * 0.9)]:0.00}   against OLD {Mean(l) - old:+0.00;-0.00}"); }
            Object.Destroy(rt);
        }
    }

    public static partial class CityRefSpots
    {
        /// <summary>Tiles of the baked city with the most ornamental grass in their medians (counted from PC135's tiles, 12-21), a clump in each.</summary>
        internal static readonly Vector3[] Grass56Medians = { new Vector3(-2815.6f, 102.2f, -3583.2f), new Vector3(4866.8f, 110.3f, -8474.1f), new Vector3(-3700.6f, 92.7f, -9204.9f), new Vector3(7937.4f, 131.4f, 1993.9f) };

        const BindingFlags G56NP = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        /// <summary>Edit mode wakes nothing: the scene's wardrobe is registered here, or Apply swaps no material (12-21's "summer" frames wore the fall ground).</summary>
        static void G56Dress(SeasonDress d, int dress)
        {
            if (d == null) return;
            typeof(SeasonDress).GetField("current", G56NP).SetValue(null, d);
            typeof(SeasonDress).GetMethod("Register", G56NP).Invoke(d, null);
            d.Apply(dress);
        }

        static void G56Clean()
        {
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) c.enabled = false;   // (the ground is what is judged)
        }

        static void G56Shot(Camera cam, string name, Vector3 eye, Quaternion rot, float fov, Action<Camera> plants)
        {
            float f0 = cam.fieldOfView; cam.fieldOfView = fov;
            cam.transform.SetPositionAndRotation(eye, rot);
            SunShadows.RenderFor(cam);
            plants?.Invoke(cam);
            // (the player's picture, not the screenshot tool's: 8 bits, FXAA, grade, his occlusion; 1916 x 1027)
            int w0 = CarDotsShots.W, h0 = CarDotsShots.H; CarDotsShots.W = 1916; CarDotsShots.H = 1027; CarDotsShots.PlayerAO.Set(true);
            var ta = cam.targetTexture; string file = Path.Combine(Grass56.Root, "Screenshots", "grass56", name + ".png");
            try { var t = CarDotsShots.Render(cam, Object.FindAnyObjectByType<PSXCameraOutput>(FindObjectsInactive.Include), true); File.WriteAllBytes(file, t.EncodeToPNG()); Object.DestroyImmediate(t); }
            finally { CarDotsShots.PlayerAO.Restore(); CarDotsShots.W = w0; CarDotsShots.H = h0; cam.targetTexture = ta; }
            ToJpg(file);
            cam.fieldOfView = f0;
        }

        /// <summary>The driver's eye on the carriageway beside a median's grass clump, 11 m before it, looking at it along the median.</summary>
        internal static bool Grass56MedianEye(CityMap map, Vector3 clump, out Vector3 eye, out Quaternion rot, out Vector3 fwd, out string road)
        {
            eye = default; rot = Quaternion.identity; fwd = Vector3.forward; road = "";
            if (!map.NearestRoadPoint(new Vector2(clump.x, clump.z), 60f, false, out int ei, out float es, out _)) return false;
            var e = map.edges[ei]; road = e.name;
            float s = Mathf.Max(0.5f, es - 11f);
            var p = e.PointAt(s); var t = e.TangentAt(s);
            fwd = new Vector3(t.x, 0f, t.y).normalized; var right = Vector3.Cross(Vector3.up, fwd);
            var c = new Vector3(p.x, e.YAt(s), p.y);
            float side = Mathf.Sign(Vector3.Dot(clump - c, right));
            eye = c + right * side * Mathf.Max(0f, e.width * 0.5f - 1.9f); eye.y += 1.2f;
            rot = Quaternion.LookRotation(clump + fwd * 8f + Vector3.up * 0.2f - eye);
            return true;
        }

        internal static void Grass56City()
        {
            var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
            if (!PSXScreenshotTool.Open(def, out var cam, out _)) throw new Exception("Charlotte did not open");
            G56Clean();
            var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get();
            var sun = NightLookShots.FindSun(); var dressing = Object.FindAnyObjectByType<SeasonDress>(); var globals = Object.FindAnyObjectByType<PSXGlobals>();
            CityMeshTrees.ModelsForCards = true; CityMeshTrees.RealVerge = true; CityMeshTrees.VergeMedians = false;
            var mt = CityMeshTrees.EnsureFor(world);
            Grass56.Say($"city: 3D plants stand: {mt != null}; his grass in the kit: {CityMeshTrees.RealVergeBuilt}; HD table {TextureHD.SetCount} sets");
            if (mt == null) throw new Exception("CityMeshTrees did not start: this is not the PC's picture");
            void Day(int dress)
            {
                RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(TimeOfDay.Noon, sun); if (globals != null) globals.Apply(); NightGlow.PreviewAll(false);
                G56Dress(dressing, dress); SetDress(null, world, dress); world.Redress(); mt.Flush(); MeshForest.MeshTreesOn = true;
            }
            void Plants(Camera c) => mt.Forest.DrawNow(c);
            Day((int)Season.Summer);
            CityLawnSet.HD = true;

            // 1) PLANTED MEDIANS: cards | his grass, summer; the first in winter too
            int k = 0;
            foreach (var clump in Grass56Medians)
            {
                if (!Grass56MedianEye(map, clump, out var eye, out var rot, out var fwd, out var road)) { Grass56.Say("no road at median " + clump); continue; }
                world.EnsureRing(eye, 2); mt.Flush(); Day((int)Season.Summer);
                var post = clump + fwd * 1.0f; post.y = G21Ground(post); G21Marker(post, fwd);
                foreach (bool now in new[] { false, true })
                {
                    CityMeshTrees.VergeMedians = now; mt.Flush();
                    G56Shot(cam, $"median{k}_eye_{(now ? "new" : "old")}", eye, rot, 55f, Plants);
                    // and nearer, a car stopped beside it
                    var near = Vector3.Lerp(eye, clump, 0.55f); near = Vector3.Lerp(near, eye + fwd * 6f, 0.5f); near.y = eye.y;
                    G56Shot(cam, $"median{k}_near_{(now ? "new" : "old")}", near, Quaternion.LookRotation(clump + fwd * 2f + Vector3.up * 0.35f - near), 55f, Plants);
                }
                Grass56.Say($"  median{k}: {road}, eye {eye}; his grass planted {mt.VergePlants}");
                if (k == 0)
                {
                    Day((int)Season.Winter);
                    foreach (bool now in new[] { false, true }) { CityMeshTrees.VergeMedians = now; mt.Flush(); G56Shot(cam, $"median{k}_winter_{(now ? "new" : "old")}", eye, rot, 55f, Plants); }
                    Day((int)Season.Summer);
                }
                k++;
            }
            CityMeshTrees.VergeMedians = false;

            // 2) THE LAWN THAT FALLS AWAY (Lombardy Circle: 12-21's own two eyes), and open lawns from the lane: today's lawn | seen low
            var lawns = new List<(string tag, Vector3 eye, Quaternion rot, float fov, Vector3 post, Vector3 along)>
            {
                ("lombardy_eye", new Vector3(-2029.19104f, 96.872795f, 1341.509399f), Quaternion.Euler(8.557762f, 116.644196f, 0f), 55f, Vector3.zero, Vector3.forward),
                ("lombardy_low", new Vector3(-2027.414307f, 96.301659f, 1339.526245f), Quaternion.Euler(8.284425f, 101.353317f, 0f), 60f, Vector3.zero, Vector3.forward),
            };
            foreach (var (tag, rd, lat, lon, side) in new[] { ("kings", "Kings", 35.2050, -80.8370, 1), ("archdale", "Park Road", 35.1450, -80.8470, -1), ("queens", "Queens", 35.1966, -80.8400, -1), ("sharon", "Sharon", 35.1690, -80.8270, 1), ("wilkinson", "Wilkinson", 35.2215, -80.9300, 1) })
            {
                if (!Snap(map, LL(lat, lon), rd, out var e, out var s, out _)) continue;
                var p = e.PointAt(s); var t = e.TangentAt(s); var fwd = new Vector3(t.x, 0f, t.y).normalized; var right = Vector3.Cross(Vector3.up, fwd);
                var c = new Vector3(p.x, e.YAt(s), p.y);
                var eye = c + right * side * Mathf.Max(0f, e.width * 0.5f - 1.8f); eye.y += 1.2f;
                var post = c + fwd * 9f + right * side * (e.width * 0.5f + 3.2f);
                lawns.Add((tag, eye, Quaternion.LookRotation(Quaternion.AngleAxis(side * 38f, Vector3.up) * fwd + Vector3.down * 0.09f), 55f, post, fwd));
                Grass56.Say($"  lawn {tag}: {e.name}");
            }
            if (WdSnapFreeway(map, LL(35.1650, -80.9720), out var fe, out var fs, out _))
            {
                var p = fe.PointAt(fs); var t = fe.TangentAt(fs); var fwd = new Vector3(t.x, 0f, t.y).normalized; var right = Vector3.Cross(Vector3.up, fwd);
                var c = new Vector3(p.x, fe.YAt(fs), p.y); var eye = c + right * Mathf.Max(0f, fe.width * 0.5f - 1.8f); eye.y += 1.2f;
                lawns.Add(("i485", eye, Quaternion.LookRotation(Quaternion.AngleAxis(24f, Vector3.up) * fwd + Vector3.down * 0.06f), 55f, c + fwd * 9f + right * (fe.width * 0.5f + 3f), fwd));
            }
            foreach (var L in lawns)
            {
                world.EnsureRing(L.eye, 2); mt.Flush(); Day((int)Season.Summer);
                if (L.post != Vector3.zero) { var q = L.post; q.y = G21Ground(q); G21Marker(q, L.along); } else if (g21marker != null) g21marker.SetActive(false);
                foreach (string mode in new[] { "sheet24", "old", "new" })
                {
                    if (mode == "sheet24" && !L.tag.StartsWith("lombardy")) continue;   // (PC135's lawn: for reference at the owner's yard only)
                    CityLawnSet.HD = mode != "sheet24"; CityLawnSet.Low = mode == "new";
                    PSXTexDecode.StampAll();
                    G56Shot(cam, $"lawn_{L.tag}_{mode}", L.eye, L.rot, L.fov, Plants);
                }
                CityLawnSet.HD = true; CityLawnSet.Low = false;
            }
            if (g21marker != null) Object.DestroyImmediate(g21marker);
            world.DropAll();
        }

        internal static void Grass56Stage(string id, string suffix)
        {
            TrackCatalog.TrackDef sd = null; foreach (var d in TrackCatalog.Scened) if (d.id == id) sd = d;
            StageGrass.Real = false; CityLawnSet.Low = false;
            if (sd == null || !PSXScreenshotTool.Open(sd, out var cam, out _)) throw new Exception("no scene " + id);
            G56Clean();
            var sun = GameObject.Find("Sun")?.GetComponent<Light>(); var dressing = Object.FindAnyObjectByType<SeasonDress>(); var globals = Object.FindAnyObjectByType<PSXGlobals>();
            var mf = Object.FindAnyObjectByType<MeshForest>(); var path = Object.FindAnyObjectByType<TrackPath>();
            if (mf == null || path == null || path.Count < 20) throw new Exception("no forest or path in " + id);
            int tufts = 0, big = 0; float sMax = 0f;
            for (int i = 0; i < mf.instScaleVar.Length; i++)
            {
                var v = mf.variants[(int)mf.instScaleVar[i].y];
                if (v == null || v.lods[0] == null || !v.lods[0].name.StartsWith("grass_beech")) continue;
                tufts++; if (mf.instScaleVar[i].x > 1.45f) big++; sMax = Mathf.Max(sMax, mf.instScaleVar[i].x);
            }
            var kinds = new HashSet<string>();
            foreach (var v in mf.variants) if (v != null && v.lods[0] != null && (v.lods[0].name.StartsWith("PavementFringe") || v.lods[0].name.StartsWith("ChristmasFern") || v.lods[0].name.StartsWith("HayScentedFern") || v.lods[0].name.StartsWith("Blackberry"))) kinds.Add(v.lods[0].name.Replace("_LOD0", ""));
            Grass56.Say($"stage {id}{suffix}: {mf.inst.Length} plants of {mf.variants.Length} kinds, {tufts} forest grass tufts, {big} over 1.45x (largest {sMax:0.00}x); fringe, Codex's ferns, brambles in the scene: {(kinds.Count == 0 ? "NONE" : string.Join(" ", kinds))}");
            void Plants(Camera c) => mf.DrawNow(c);
            var st = new List<(int i, int side)>();
            foreach (float f in new[] { 0.10f, 0.24f, 0.38f, 0.52f, 0.66f, 0.80f, 0.93f }) { int i = Mathf.Clamp(Mathf.RoundToInt(f * path.Count), 2, path.Count - 6); st.Add((i, 1)); st.Add((i, -1)); }
            foreach (string mode in new[] { "old", "new", "newlow" })
            {
                StageGrass.Real = mode != "old"; CityLawnSet.Low = mode == "newlow";
                foreach (var (dress, dn) in new[] { ((int)Season.Summer, "summer"), ((int)Season.Spring, "spring"), ((int)Season.Fall, "fall") })
                {
                    if (dn == "fall" && mode == "newlow") continue;
                    RaceHandoff.CalendarDay = 0; if (sun != null) TimeOfDay.Apply(TimeOfDay.Noon, sun); if (globals != null) globals.Apply();
                    G56Dress(dressing, dress);
                    int k = 0;
                    foreach (var (i, side) in st)
                    {
                        if (dn == "fall" && k >= 4) break;
                        Vector3 at = path.GetPoint(i), fwd = path.GetPoint(i + 1) - path.GetPoint(i - 1); fwd.y = 0f; fwd.Normalize();
                        var right = Vector3.Cross(Vector3.up, fwd).normalized; float half = path.roadWidth * 0.5f;
                        var eye = at + right * side * (half * 0.5f); eye.y = G21Ground(eye) + 1.2f;
                        var foot = at + fwd * 6.5f + right * side * (half + 1.6f); foot.y = G21Ground(foot); G21Marker(foot, fwd);
                        var look = at + fwd * 11f + right * side * (half + 2.4f); look.y = G21Ground(look) + 0.35f;
                        string nm = $"{id}{suffix}_{dn}_{k / 2}{(side > 0 ? "R" : "L")}";
                        G56Shot(cam, nm + "_" + mode, eye, Quaternion.LookRotation(look - eye), 55f, Plants);
                        // the shoulder from its own edge, 1 m up: the size of a blade
                        if (k < 6 && dn != "fall" && mode != "newlow")
                        {
                            var e2 = at + right * side * (half - 0.2f) + fwd * 3.6f; e2.y = G21Ground(e2) + 1.0f;
                            G56Shot(cam, nm + "_close_" + mode, e2, Quaternion.LookRotation(foot + Vector3.up * 0.1f + right * side * 0.4f - e2), 50f, Plants);
                        }
                        k++;
                    }
                }
                Grass56.Say($"  {id}{suffix} {mode}: shot; {mf.inst.Length} plants; {mf.StageGrassReport}; mown-verge materials {StageGrass.VergeMats}");
            }
            StageGrass.Real = false; CityLawnSet.Low = false;
            if (g21marker != null) Object.DestroyImmediate(g21marker);
        }
    }
}
