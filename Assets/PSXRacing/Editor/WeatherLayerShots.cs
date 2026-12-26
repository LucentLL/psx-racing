using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (weatherlayers-1223) THE FIVE LAYERS IN PLAY MODE, one silent Unity run (-batchmode -psx-mute, no -quit): each venue loaded
    /// through the game's own handoff, the car stood on the road, and one picture from the game's own chase camera (and one
    /// from the driver's eye) a weather state, through the game's own display pass, at 1920 x 1080.
    ///   PSX_WLSHOTS = "BlowingRock,Charlotte"      PSX_WLSHOTS_AT = "0.5"  (along the stage)   PSX_WLSHOTS_CITY = "dilworth,tryon"
    ///   PSX_WLSHOTS_STATES = "fall,snow,..."       (ids of <see cref="States"/>; "+old" after one = PC138's reading of it too)
    ///                        ("strip" = a drive through one shower, from the driver's seat; "far" = showers seen from a way off)
    ///                        ("clouds" = the clouds over a while, standing, driving, paused: WeatherLayerShots.Clouds.cs)
    ///   PSX_WLSHOTS_STATES_<venue> = a list of its own for one venue
    ///   PSX_WLSHOTS_HOUR = 2                       PSX_WLSHOTS_VIEWS = "chase,driver"
    ///   PSX_WLSHOTS_DROPS = "0.5,0.7"              after a state with rain: the same place with these shares of the downpour's
    ///                        drops in the lightest rain, from the driver's eye and from the game's own cockpit view
    ///   -executeMethod PSXRacing.EditorTools.WeatherLayerShots.RunAll
    /// Report PSXRacing_wlshots.txt beside Assets, frames Screenshots\wl_*.png.
    /// </summary>
    public static class WeatherLayerShots
    {
        internal static readonly (string id, string words, WeatherPicks picks)[] States =
        {
            // the owner's own two
            ("fall", "FALL, PARTLY CLOUDY, LIGHT RAIN, ROAD DAMP, GROUND WET", new WeatherPicks(3, 1, 2, 1, 1)),
            // (the same light over a dry road and a wet one: what DAMP is, is between them)
            ("falldry", "FALL, PARTLY CLOUDY, LIGHT RAIN, ROAD DRY, GROUND DRY", new WeatherPicks(3, 1, 2, 0, 0)),
            ("fallwet", "FALL, PARTLY CLOUDY, LIGHT RAIN, ROAD WET, GROUND WET", new WeatherPicks(3, 1, 2, 2, 1)),
            ("snow", "WINTER, CLEAR, CLEAR, ROAD DRY, GROUND SNOW", new WeatherPicks(0, 0, 0, 0, 3)),
            // four crossed ones
            ("summer", "SUMMER, PARTLY CLOUDY, HEAVY RAIN, ROAD WET, GROUND WET", new WeatherPicks(2, 1, 4, 2, 1)),
            ("patchy", "FALL, OVERCAST, CLEAR AIR, ROAD DAMP, GROUND PATCHY SNOW", new WeatherPicks(3, 2, 0, 1, 2)),
            ("after", "SPRING, CLEAR, CLEAR AIR, ROAD WET, GROUND WET", new WeatherPicks(1, 0, 0, 2, 1)),
            ("octsnow", "FALL, CLEAR, LIGHT SNOW, ROAD WET, GROUND SNOW", new WeatherPicks(3, 0, 5, 2, 3)),
            ("dry", "FALL, CLEAR, CLEAR AIR, ROAD DRY, GROUND DRY", new WeatherPicks(3, 0, 0, 0, 0)),
            // (winter145: the career's February; and July, where the winter row may change nothing)
            ("winter", "WINTER, CLEAR, CLEAR AIR, ROAD DRY, GROUND DRY", new WeatherPicks(0, 0, 0, 0, 0)),
            ("winterpatchy", "WINTER, CLEAR, CLEAR AIR, ROAD WET, GROUND PATCHY SNOW", new WeatherPicks(0, 0, 0, 2, 2)),
            ("wintersnow", "WINTER, CLEAR, CLEAR AIR, ROAD WET, GROUND SNOW", new WeatherPicks(0, 0, 0, 2, 3)),
            ("july", "SUMMER, CLEAR, CLEAR AIR, ROAD DRY, GROUND DRY", new WeatherPicks(2, 0, 0, 0, 0)),
        };

        internal static bool done;
        static double hardUntil;
        internal static Material[] cityMaterials;   // made before the play
        internal static string Env(string k, string d) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        /// <summary>PSX_WLSHOTS_OUT: where the report and the pictures go (the project's own folder without it).</summary>
        internal static string OutDir => Env("PSX_WLSHOTS_OUT", Path.GetDirectoryName(Application.dataPath));
        static string OutFile => Path.Combine(OutDir, "PSXRacing_wlshots.txt");
        internal static void Say(string s) { File.AppendAllText(OutFile, s + "\n"); Debug.Log("[WLShots] " + s); }
        internal static string[] Ids => Env("PSX_WLSHOTS", "BlowingRock,Charlotte").Split(',');

        public static void RunAll()
        {
            if (File.Exists(OutFile)) File.Delete(OutFile);
            Say($"WEATHER LAYERS {DateTime.Now:yyyy-MM-dd HH:mm:ss}; muted {(Environment.CommandLine.Contains("-psx-mute") ? "yes" : "NO")}; PC profile {PlatformProfile.PC}; {SystemInfo.graphicsDeviceName}");
            TexturePrefs.Enhanced = true; Showers.On = Env("PSX_SHOWERS", "1") != "0";
            done = false;
            Light();
            hardUntil = EditorApplication.timeSinceStartup + 60.0 * float.Parse(Env("PSX_WLSHOTS_MAXMIN", "40"), CultureInfo.InvariantCulture);
            EditorApplication.update += Watchdog;
            try
            {
                if (!WeatherLayersCheck.Run(out string five)) Say(five);
                if (!ShowersCheck.Run(out string show)) Say(show);
                // (a still of a rain that passes is taken a minute into it)
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PSX_SHOWER_FIRST"))) Environment.SetEnvironmentVariable("PSX_SHOWER_FIRST", "-70");
                // (no PSX_SHOWER_SEED here: the game takes it before the seed a state or the strip asks for, and every state kept the
                // shower that was laid at the start line when the scene loaded)
                ListScenes();
                // (before the play: it imports, and an import takes the shaders' global textures away)
                // (the city's materials too: made while playing in the run of 12-24, 19:33, and the sky read a grey stand-in for its clouds)
                if (Array.Exists(Ids, x => x.Trim() == "Charlotte")) { PSXRacingBuilder.EnsureCityTextures(); cityMaterials = PSXRacingBuilder.CityMaterials(); }
                if (!Handoff(Ids[0].Trim(), out int scene)) { Finish(1); return; }
                if (!Linked()) { Finish(9); return; }
                EditorSceneManager.OpenScene(EditorBuildSettings.scenes[scene].path);
                Say($"scene open {DateTime.Now:HH:mm:ss}");
                Hold();
                hardUntil = EditorApplication.timeSinceStartup + 60.0 * float.Parse(Env("PSX_WLSHOTS_MAXMIN", "40"), CultureInfo.InvariantCulture);
                EditorSettings.enterPlayModeOptionsEnabled = true;
                EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
                EditorApplication.playModeStateChanged += OnState;
                EditorApplication.EnterPlaymode();
            }
            catch (Exception e) { Say("FAILED before play: " + e); Finish(1); }
        }

        /// <summary>A sandbox lost the link from every script to its class (12-25): scenes open without their scripts and every picture lies.
        /// Counted before the scene opens; none linked: the folder is imported anew and the run ends with 9, to be started once more.</summary>
        static bool Linked()
        {
            int all = 0, with = 0;
            foreach (var g in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets/PSXRacing/Scripts" }))
            { all++; var m = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(g)); if (m != null && m.GetClass() != null) with++; }
            Say($"LinkCount: {with} of {all} scripts have their class"); if (with > all / 2) return true;
            AssetDatabase.ImportAsset("Assets/PSXRacing/Scripts", ImportAssetOptions.ForceUpdate | ImportAssetOptions.ImportRecursive); Say("LinkCount: imported anew, start again"); return false;
        }

        /// <summary>For a picture run beside others, about the sky only. PSX_WLSHOTS_TILES=folder: the city out of that bake, whatever
        /// code it was made with (a live build of the tiles in view takes minutes). PSX_WLSHOTS_NOWARM=1: no warm-up of every
        /// variant one after the other (what is in view compiles side by side, Warm()). PSX_WLSHOTS_MIPS=1: half textures.</summary>
        static void Light()
        {
            string bake = Env("PSX_WLSHOTS_TILES", "");
            if (bake != "" && CityTileCache.Manifest.Load(bake) is CityTileCache.Manifest m)
            {
                Environment.SetEnvironmentVariable("PSX_TILECACHE_DIR", bake); CityTileCache.EditorFingerprint = () => m.fingerprint;
                Say($"the city's tiles from {bake}: {m.tiles.Count}, {m.note}");
            }
            if (Env("PSX_WLSHOTS_NOWARM", "") == "1") { CityShaderWarm.Enabled = false; ShaderUtil.allowAsyncCompilation = true; }   // (from the first frame on)
            if (NoCars) CityTraffic.Forced = false;
            Mips();
        }

        /// <summary>The part of a city run that imports, without the graphics card and ahead of its turn (-nographics).</summary>
        public static void Prepare()
        {
            try { PSXRacingBuilder.EnsureCityTextures(); PSXRacingBuilder.CityMaterials(); AssetDatabase.SaveAssets(); Debug.Log("[WLShots] PREPARED"); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogError("[WLShots] PREPARE FAILED: " + e); EditorApplication.Exit(1); }
        }

        /// <summary>PSX_WLSHOTS_HOLD=file|pattern: the editor stands ready, its scene open, and draws nothing until the file's first line says so.</summary>
        static void Hold()
        {
            string hold = Env("PSX_WLSHOTS_HOLD", "");
            if (hold.Contains("|"))
            {
                string file = hold.Substring(0, hold.IndexOf('|')), want = hold.Substring(hold.IndexOf('|') + 1); double t0 = EditorApplication.timeSinceStartup;
                while (true)
                {
                    string l = ""; try { using (var r = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))) l = r.ReadLine() ?? ""; } catch (IOException) { }
                    if (System.Text.RegularExpressions.Regex.IsMatch(l, want)) { Say($"held {EditorApplication.timeSinceStartup - t0:0} s, then: {l}"); break; }
                    System.Threading.Thread.Sleep(500);
                }
            }
        }
        /// <summary>PSX_WLSHOTS_WARMONLY=1: a run without the card (software drawing) that only gets the shaders in view compiled.</summary>
        /// <summary>PSX_WLSHOTS_NOCARS=1: no traffic and the player's car unseen (the car paint is the slowest shader to compile).</summary>
        internal static bool NoCars => Env("PSX_WLSHOTS_NOCARS", "") == "1";
        internal static void HideCars()
        {
            if (!NoCars) return;
            foreach (var c in UnityEngine.Object.FindObjectsByType<CarController>(FindObjectsInactive.Include))
                foreach (var r in c.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true;
        }
        internal static bool WarmOnly => Env("PSX_WLSHOTS_WARMONLY", "") == "1";
        static int mipsWere = -1;
        internal static void Mips()
        {
            int n = int.Parse(Env("PSX_WLSHOTS_MIPS", "0"), CultureInfo.InvariantCulture); if (n == 0) return;
            if (mipsWere < 0) mipsWere = QualitySettings.globalTextureMipmapLimit;
            QualitySettings.globalTextureMipmapLimit = n;
        }

        /// <summary>The run's venues in the project's own build list (a sandbox's may hold a few of its scenes), for this run.</summary>
        static void ListScenes()
        {
            scenesWere = EditorBuildSettings.scenes;
            var all = new List<EditorBuildSettingsScene>(scenesWere);
            foreach (var id in Ids)
            {
                int ti = TrackCatalog.IndexOf(id.Trim());
                string path = "Assets/PSXRacing/Scenes/" + (ti >= 0 ? TrackCatalog.SceneIdOf(ti) : id.Trim()) + ".unity";
                if (File.Exists(path) && !all.Exists(x => x.path == path)) { all.Add(new EditorBuildSettingsScene(path, true)); Say("listed " + path); }
            }
            EditorBuildSettings.scenes = all.ToArray();
        }
        static EditorBuildSettingsScene[] scenesWere;

        internal static bool Handoff(string id, out int scene)
        {
            int ti = TrackCatalog.IndexOf(id);
            scene = ti >= 0 ? TrackCatalog.SceneIndex(ti) : -1;
            var scenes = EditorBuildSettings.scenes;
            if (scene < 0 || scene >= scenes.Length || !File.Exists(scenes[scene].path)) { Say("no built scene for " + id); return false; }
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.FreeRoam = id == "Charlotte";
            RaceHandoff.TrackIndex = ti;
            RaceHandoff.Solo = true;
            RaceHandoff.TrafficLevel = TrafficLevels.None;
            RaceHandoff.TimeOfDayIndex = int.Parse(Env("PSX_WLSHOTS_HOUR", TimeOfDay.Afternoon.ToString()), CultureInfo.InvariantCulture);
            RaceHandoff.StartFuelPct = 100f;
            RaceHandoff.CarSpecId = CarCatalog.Get("sileighty__98") != null ? "sileighty__98" : CarCatalog.All[20].id;
            RaceHandoff.ClimateDay = WeatherLayers.DayIn(Season.Fall); RaceHandoff.ShowerSeed = 1223;
            RaceHandoff.Picks = States[0].picks;
            Seasons.VenueOverride = id; Seasons.Forced = null; Seasons.Invalidate();
            Say("\n== " + id);
            return true;
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.EnteredPlayMode) new GameObject("WeatherLayerShotsRunner").AddComponent<WeatherLayerShotsRunner>();
            else if (s == PlayModeStateChange.EnteredEditMode) { EditorApplication.playModeStateChanged -= OnState; Finish(done ? 0 : 2); }
        }

        static void Watchdog()
        {
            if (EditorApplication.timeSinceStartup < hardUntil) return;
            Say("HARD TIME LIMIT: ended by the watchdog");
            Finish(3);
        }

        static void Finish(int code)
        {
            EditorApplication.update -= Watchdog;
            if (scenesWere != null) EditorBuildSettings.scenes = scenesWere;
            if (mipsWere >= 0) QualitySettings.globalTextureMipmapLimit = mipsWere;
            Say("DONE " + DateTime.Now.ToString("HH:mm:ss") + " code " + code);
            EditorApplication.Exit(code);
        }
    }

    [DefaultExecutionOrder(20000)]
    public partial class WeatherLayerShotsRunner : MonoBehaviour
    {
        static void Say(string s) => WeatherLayerShots.Say(s);
        static readonly CultureInfo I = CultureInfo.InvariantCulture;
        SnowPlayRig rig;
        Action late; int lateWait;
        string shots;
        CarController car;

        void LateUpdate()
        {
            if (late == null) return;
            if (lateWait > 0) { lateWait--; return; }
            var j = late; late = null;
            try { j(); } catch (Exception e) { Say("THREW " + e); }
        }

        IEnumerator At(Vector3 pos, Quaternion rot, float fov, bool hold, Action job, int settle)
        {
            rig.pos = pos; rig.rot = rot; rig.fov = fov; rig.on = hold;
            lateWait = settle; late = job;
            while (late != null) yield return null;
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            QualitySettings.vSyncCount = 0; Time.captureFramerate = 30;
            rig = gameObject.AddComponent<SnowPlayRig>();
            shots = Path.Combine(WeatherLayerShots.OutDir, "Screenshots"); Directory.CreateDirectory(shots);
            CarDotsShots.PlayerAO.Set(true);
            // the owner plays under the DYNAMIC sky; and an indirect draw (the forest) is left out while its shader compiles
            SkyModePrefs.ToolSky = WeatherLayerShots.Env("PSX_WLSHOTS_SKY", "dynamic") == "photo" ? 0 : 1;
            // (while a city loads and stands for the first time, every compiler works at once: after a change to a shared include one
            // alone needs a quarter of an hour; Warm() waits for the last of them and turns it off before the first picture)
            bool async0 = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = WeatherLayerShots.Ids[0].Trim() == "Charlotte" || WeatherLayerShots.Env("PSX_WLSHOTS_WARM", "") == "1";
            var ids = WeatherLayerShots.Ids; WeatherLayerShots.HideCars();
            for (int k = 0; k < ids.Length; k++)
            {
                string id = ids[k].Trim();
                if (k > 0)
                {
                    if (!WeatherLayerShots.Handoff(id, out int scene)) continue;
                    rig.on = false; car = null;
                    SceneManager.LoadScene(scene);
                    yield return null; yield return null;
                }
                IEnumerator b = Venue(id);
                while (true)
                {
                    object cur = null; bool more;
                    try { more = b.MoveNext(); if (more) cur = b.Current; }
                    catch (Exception e) { more = false; Say(id + " THREW " + e); }
                    if (!more) break;
                    yield return cur;
                }
            }
            WeatherLayerShots.done = true;
            CarDotsShots.PlayerAO.Restore();
            SkyModePrefs.ToolSky = -1; ShaderUtil.allowAsyncCompilation = async0;
            Time.captureFramerate = 0;
            EditorApplication.ExitPlaymode();
        }

        IEnumerator Venue(string id)
        {
            bool city = id == "Charlotte";
            float until = Time.realtimeSinceStartup + 180f;
            while (Time.realtimeSinceStartup < until)
            {
                car = city ? (CityMode.Instance != null ? CityMode.Instance.player : null) : (RaceManager.Instance != null ? RaceManager.Instance.playerCar : null);
                if (car != null && Camera.main != null && (!city || (CityMode.Instance.world != null && CityMode.Instance.world.Map != null))) break;
                yield return null;
            }
            if (car == null || Camera.main == null) { Say(id + ": no car or camera after 180 s"); yield break; }
            var input = car.GetComponent<PlayerCarInput>();
            if (input != null) { input.inputEnabled = false; input.enabled = false; }
            foreach (var cv in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) cv.enabled = false;
            ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            if (!city)
            {
                until = Time.realtimeSinceStartup + 30f;
                while (RaceManager.Instance.State == RaceManager.RaceState.Countdown && Time.realtimeSinceStartup < until) yield return null;
            }
            for (int i = 0; i < 20; i++) yield return null;
            PSXTexDecode.StampAll();
            Say($"{id}: ready {DateTime.Now:HH:mm:ss}, HD textures {(TextureHD.Want ? "ON" : "OFF (!)")} live on {TextureHD.Applied}, snow ground {(SnowHD.Built ?? "STAGED")}, mesh trees {MeshForest.MeshTreesOn}");
            if (!city)
            {
                var path = RaceManager.Instance.path;
                WetRoads(id);
                foreach (var f in WeatherLayerShots.Env("PSX_WLSHOTS_AT_" + id, WeatherLayerShots.Env("PSX_WLSHOTS_AT", "0.5")).Split(','))
                {
                    // ("0.5" = half way; "x246.4z-2980.2h344" = where a frame of a drive was taken, world metres and the car's heading)
                    int i = 0; Vector3 face;
                    if (Place(f, out var px, out float head))
                    {
                        float best = float.MaxValue;
                        for (int k = 0; k < path.Count; k++) { var q = path.GetPoint(k); float d = (new Vector2(q.x, q.z) - px).sqrMagnitude; if (d < best) { best = d; i = k; } }
                        face = path.GetTangent(i); if (Vector3.Dot(face, Quaternion.Euler(0f, head, 0f) * Vector3.forward) < 0f) face = -face;
                        Say($"  {f}: waypoint {i} of {path.Count}, {Mathf.Sqrt(best):0.0} m from the point asked for");
                    }
                    else { i = path.Wrap(Mathf.RoundToInt(float.Parse(f, I) * path.Count)); face = path.GetTangent(i); }
                    yield return Stand(path.GetPoint(i), face, path.roadWidth * 0.25f);
                    // (PSX_WLSHOTS_WARM=1: after a change to the big shader every compiler works at once here too, not one alone)
                    if (WeatherLayerShots.Env("PSX_WLSHOTS_WARM", "") == "1")
                    {
                        RaceHandoff.Picks = WeatherLayerShots.States[Array.FindIndex(WeatherLayerShots.States, x => x.id == "winter")].picks; RaceHandoffApplier.RefreshWorld();
                        foreach (bool on in new[] { false, true }) { WinterLook.On = on; ShaderUtil.allowAsyncCompilation = true; yield return null; yield return null; PSXTexDecode.StampAll(); yield return Warm(); }
                        WinterLook.On = false;
                    }
                    yield return States(id + "_" + f.Replace(".", ""));
                }
                yield break;
            }
            var world = CityMode.Instance.world; var map = world.Map;
            WeatherLayerShots.Mips();
            var ct = typeof(VolumetricClouds).GetField("weather", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)?.GetValue(null) as Texture2D;
            Say($"  tiles: {CityTileCache.Why}; textures cut by {QualitySettings.globalTextureMipmapLimit} levels, the clouds' own map {(ct == null ? "not there yet" : ct.ignoreMipmapLimit ? "left whole" : "CUT TOO (!)")}");
            try
            {
                world.materials = WeatherLayerShots.cityMaterials != null && WeatherLayerShots.cityMaterials[0] != null ? WeatherLayerShots.cityMaterials : PSXRacingBuilder.CityMaterials();
                if (FindFirstObjectByType<SeasonDress>() == null)
                {
                    // a sandbox's older scene has no wardrobe: the one the ship's scene carries
                    var go = new GameObject("Season"); go.SetActive(false);
                    go.AddComponent<SeasonDress>().entries = PSXRacingBuilder.CitySeasonEntries();
                    go.SetActive(true);
                    Say("  the scene has no SeasonDress: given the builder's, " + go.GetComponent<SeasonDress>().entries.Length + " entries");
                }
                world.DropAll();
            }
            catch (Exception e) { Say("  city materials: " + e.Message); }
            TerrainDetail.ApplyGlobals();
            foreach (var raw in WeatherLayerShots.Env("PSX_WLSHOTS_CITY", "dilworth").Split(','))
            {
                string n = raw.Trim();
                Vector2 at = n == "myers" ? CityRefSpots.LL(35.19280, -80.83678) : n == "dilworth" ? CityRefSpots.LL(35.205589, -80.858297) : n == "uptown" ? CityRefSpots.LL(35.2271, -80.8431) : n == "i77" ? CityRefSpots.LL(35.2790, -80.8482) : n == "i77b" ? CityRefSpots.LL(35.2470, -80.8500) : CityRefSpots.LL(35.244547, -80.800925);
                int ei; float s;
                if (n.StartsWith("i77"))
                {
                    // the motorway itself: the nearest road to the point was Madison Avenue beside it (the pictures of 12-24, 19:57)
                    ei = -1; s = 0f; float best = 1500f;
                    foreach (var c in map.edges)
                    {
                        if (c.name != "I-77" || c.link || !c.oneway || c.length < 60f) continue;
                        for (float u = 20f; u < c.length - 20f; u += 20f)
                        {
                            float d = Vector2.Distance(c.PointAt(u), at);
                            if (d < best && !c.ElevatedAt(u)) { best = d; ei = c.index; s = u; }
                        }
                    }
                    if (ei < 0) { Say("  " + n + ": no carriageway of I-77 within 1500 m"); continue; }
                    Vector2 w = map.edges[ei].TangentAt(s).normalized;
                    Say($"  {n}: I-77, {best:0} m from the point asked for, heading {(Mathf.Atan2(w.x, w.y) * Mathf.Rad2Deg + 360f) % 360f:0} degrees");
                }
                else if (!map.NearestRoadPoint(Place(n, out var px, out float head) ? px : at, 120f, true, out ei, out s, out _)) { Say("  " + n + ": no road"); continue; }
                var e = map.edges[ei]; Vector2 q = e.PointAt(s), t = e.TangentAt(s).normalized;
                if (Place(n, out _, out float h1) && Vector2.Dot(t, new Vector2(Mathf.Sin(h1 * Mathf.Deg2Rad), Mathf.Cos(h1 * Mathf.Deg2Rad))) < 0f) t = -t;
                var fwd = new Vector3(t.x, 0f, t.y); var pos = new Vector3(q.x, e.YAt(s), q.y) + Vector3.Cross(Vector3.up, fwd) * (e.oneway ? 0f : e.width * 0.25f);
                float t0 = Time.realtimeSinceStartup;
                car.TeleportTo(pos + Vector3.up * 0.6f, Quaternion.LookRotation(fwd));
                world.EnsureRing(pos, 2);
                yield return Stand(pos, fwd, 0f);
                float trees = float.Parse(WeatherLayerShots.Env("PSX_WLSHOTS_TREES", "150"), I);   // how long the trees are waited for at most
                while (Time.realtimeSinceStartup - t0 < trees && (CityMeshTrees.Instance == null || CityMeshTrees.Instance.JobsPending > 0)) yield return null;
                PSXTexDecode.StampAll();
                yield return Stand(pos, fwd, 0f);
                if (WeatherLayerShots.WarmOnly) { yield return WarmAll(n); yield break; }
                yield return Warm();
                Say($"  {n}: {e.name}, ready after {Time.realtimeSinceStartup - t0:0} s");
                yield return States("Charlotte_" + n);
            }
        }

        static bool Place(string f, out Vector2 at, out float heading)
        {
            at = default; heading = 0f;
            var m = System.Text.RegularExpressions.Regex.Match(f, @"^x(-?[\d.]+)z(-?[\d.]+)h([\d.]+)$"); if (!m.Success) return false;
            at = new Vector2(float.Parse(m.Groups[1].Value, I), float.Parse(m.Groups[2].Value, I)); heading = float.Parse(m.Groups[3].Value, I);
            return true;
        }

        /// <summary>A sandbox may carry a stage's road materials as they lie in the repository, written before the builder gave
        /// them their wet mask: a road that cannot be wet in any weather. They get the builder's (PSXRacingBuilder, WetAsphalt).</summary>
        void WetRoads(string id)
        {
            var given = new SortedSet<string>();
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !m.HasProperty("_Wet") || !m.name.StartsWith(id + "_")) continue;
                    string n = m.name.Substring(id.Length + 1);
                    if (n != "Road" && n != "RoadDeck" && n != "Deck" && n != "Joint" && n != "Kerb" && n != "SideAsphalt" && n != "SidePaint") continue;
                    if (m.GetFloat("_Wet") <= 0f) { m.SetFloat("_Wet", n == "Kerb" ? 0.8f : 1f); given.Add(n); }
                    r.renderingLayerMask |= WetReflections.WetRenderingLayer;
                }
            if (given.Count > 0) Say("  this sandbox's " + string.Join(", ", given) + " had no wet mask: given the builder's");
        }

        IEnumerator WarmAll(string n)
        {
            int w0 = CarDotsShots.W, h0 = CarDotsShots.H; CarDotsShots.W = 320; CarDotsShots.H = 180;
            foreach (var (hour, sky, road) in new[] { (TimeOfDay.Sunset, 1, 0), (TimeOfDay.Noon, 2, 0), (TimeOfDay.Night, 1, 0), (TimeOfDay.Noon, 3, 0), (TimeOfDay.Sunset, 1, 2) })
            {
                RaceHandoff.TimeOfDayIndex = hour; RaceHandoff.Picks = new WeatherPicks(2, sky, 0, road, road > 0 ? 1 : 0); RaceHandoffApplier.RefreshWorld();
                yield return null; PSXTexDecode.StampAll(); ShaderUtil.allowAsyncCompilation = true;
                yield return Warm(); Say($"  {n}, hour {hour}, sky {sky}, road {road}: compiled {DateTime.Now:HH:mm:ss}");
            }
            CarDotsShots.W = w0; CarDotsShots.H = h0;
        }

        /// <summary>Everything in view asked for once, and compiled, before the first picture.</summary>
        IEnumerator Warm()
        {
            if (!ShaderUtil.allowAsyncCompilation) yield break;
            float t0 = Time.realtimeSinceStartup; int calm = 0;
            while (calm < 20 && Time.realtimeSinceStartup - t0 < 600f)
            {
                CarDotsShots.BeforeRender = QueueTrees;
                var t = CarDotsShots.Render(Camera.main, FindAnyObjectByType<PSXCameraOutput>(), true); CarDotsShots.BeforeRender = null;
                if (t != null) Destroy(t);
                yield return null;
                calm = ShaderUtil.anythingCompiling ? 0 : calm + 1;
            }
            Say($"  shaders ready after {Time.realtimeSinceStartup - t0:0} s");
            ShaderUtil.allowAsyncCompilation = false;
        }

        IEnumerator Stand(Vector3 p, Vector3 f, float lateral)
        {
            rig.on = false;
            f.y = 0f; f.Normalize();
            Vector3 pos = p + Vector3.Cross(Vector3.up, f) * lateral;
            if (Physics.Raycast(pos + Vector3.up * 4f, Vector3.down, out var hit, 12f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.attachedRigidbody == null) pos = hit.point;
            pos += Vector3.up * 0.6f;
            for (int k = 0; k < 75; k++)
            {
                if (k < 20) car.TeleportTo(pos, Quaternion.LookRotation(f));
                yield return null;
            }
        }

        IEnumerator States(string place)
        {
            string every0 = WeatherLayerShots.Env("PSX_WLSHOTS_STATES", "fall,snow,summer,patchy,after,octsnow"), venue = place.Split('_')[0];
            foreach (var raw in WeatherLayerShots.Env("PSX_WLSHOTS_STATES_" + venue, every0).Split(','))
            {
                string id = raw.Trim(); bool old = id.EndsWith("+old"); if (old) id = id.Substring(0, id.Length - 4);
                // (winter145: "+rows" = the state with the LAB row winterlook off, then turned on live, as he will; the four numbers are
                // the forests' share of the main thread, ms a frame, and what is drawn)
                if (id.EndsWith("+rows")) { id = id.Substring(0, id.Length - 5); yield return WinterRows(place, id); continue; }
                if (id == "strip") { yield return Strip(place); continue; }
                if (id == "far") { yield return Far(place); continue; }
                if (id == "clouds") { yield return Clouds(place); continue; }
                int si = Array.FindIndex(WeatherLayerShots.States, x => x.id == id);
                if (si < 0) { Say("no state " + id); continue; }
                foreach (bool sep in old ? new[] { false, true } : new[] { true })
                {
                    WeatherLayers.Separate = sep;
                    RaceHandoff.Picks = WeatherLayerShots.States[si].picks;
                    // (a state with a shower is pictured in it: its edge came over here 70 s ago)
                    string first0 = Environment.GetEnvironmentVariable("PSX_SHOWER_FIRST");
                    if (string.IsNullOrEmpty(first0)) Environment.SetEnvironmentVariable("PSX_SHOWER_FIRST", "-70");
                    // (the camera stands at the car first: what is asked of the rain below is asked at the camera)
                    rig.pos = car.transform.position + Vector3.up * 1.0f; rig.rot = car.transform.rotation; rig.fov = 62f; rig.on = true;
                    yield return null; yield return null;
                    RaceHandoff.ShowerSeed = 1224;   // (not the scene's own: the same showers would keep their first one's hour)
                    RaceHandoffApplier.RefreshWorld();
                    yield return null; yield return null;
                    Environment.SetEnvironmentVariable("PSX_SHOWER_FIRST", first0);
                    // the clouds are marched a sixteenth a frame and the rain has to fall down to the road: 4 s of the game
                    for (int k = 0; k < 130; k++) yield return null;
                    PSXTexDecode.StampAll();
                    var w = Seasons.Now;
                    if (ShowersDriver.Active)
                    {
                        var pl = ShowersDriver.Plan; Vector3 c0 = car.transform.position;
                        Say($"  the first shower: {(pl.first ? "laid" : "NONE")} {(pl.firstAt - new Vector2(c0.x, c0.z)).magnitude:0} m from the car for T {pl.firstT:0}, the camera {(Camera.main.transform.position - c0).magnitude:0.0} m from it; rain at the car {ShowersDriver.RainAt(c0):0.00}, covered {ShowersDriver.CoveredAt(c0 + Vector3.up)}");
                    }
                    { Vector3 sl = Shader.GetGlobalVector("_PSXLightDir"), sf = car.transform.forward; Say($"     the road's way against the sun's: {Vector3.Angle(new Vector3(sl.x, 0f, sl.z), new Vector3(sf.x, 0f, sf.z)):0} degrees (0 = driving into the light), sun {Mathf.Asin(Mathf.Clamp(sl.normalized.y, -1f, 1f)) * Mathf.Rad2Deg:0} up"); }
                    string tag = place + "_" + id + (sep ? "" : "_OLD");
                    Say($"  {tag}: chosen {WeatherLayerShots.States[si].words}");
                    Say($"     drawn {Seasons.FiveLine(w, Seasons.Current)}; {Seasons.TempLine(w)}; dress {Seasons.DressNames[SeasonDress.AppliedDress]}, ground {Seasons.DressNames[SeasonDress.AppliedGround]}{(SeasonDress.AppliedPatchy ? " + PATCHES (" + PatchySnow.Count + " copies)" : "")}; " +
                        $"light word {Seasons.CurrentWeather}; grip road {car.SurfaceGripAhead:0.00}, off it {RoadSurface.OffRoad(w).grip:0.00}; rain falling {Rain2.RainNow:0.00}, pools {Rain2.PoolLevel:0.00}" + Shower());
                    foreach (var v in WeatherLayerShots.Env("PSX_WLSHOTS_VIEWS", "chase,driver").Split(','))
                    {
                        bool chase = v.Trim() == "chase";
                        Vector3 f = car.transform.forward; f.y = 0f; f.Normalize(); if (v.Trim() == "back") f = -f; Vector3 r = Vector3.Cross(Vector3.up, f);
                        Vector3 eye = car.transform.position + Vector3.up * 1.0f - r * 0.37f + f * 0.2f;
                        var hidden = new List<Renderer>();
                        yield return At(eye, Quaternion.LookRotation(f * 20f + r * 3f - Vector3.up * 1.0f), chase ? 0f : 62f, !chase, () =>
                        {
                            if (!chase) foreach (var x in car.GetComponentsInChildren<Renderer>()) if (x.enabled) { x.enabled = false; hidden.Add(x); }
                            Shot(tag + "_" + v.Trim());
                            if (chase && sep) Picks();
                            foreach (var x in hidden) if (x != null) x.enabled = true;
                        }, 6);
                    }
                    if (sep && WeatherLayerShots.Env("PSX_WLSHOTS_DROPS", "").Length > 0 && Rain2.RainNow > 0f) yield return Drops(tag);
                }
            }
            WeatherLayers.Separate = true;
            rig.on = false;
        }

        IEnumerator WinterRows(string place, string id)
        {
            int si = Array.FindIndex(WeatherLayerShots.States, x => x.id == id); if (si < 0) { Say("no state " + id); yield break; }
            bool was = WinterLook.On; WinterLook.On = false; WeatherLayers.Separate = true;
            RaceHandoff.Picks = WeatherLayerShots.States[si].picks; RaceHandoff.ShowerSeed = 1224; RaceHandoffApplier.RefreshWorld();
            for (int k = 0; k < 130; k++) yield return null;
            // (OFF twice with nothing touched between: what moves by itself, water, wind and grain, is the measure for the third OFF)
            int turn = -1; string[] names = { "_OLD", "_OLD_CONTROL", "_NEW", "_OLD_AGAIN" };
            foreach (bool on in new[] { false, false, true, false })
            {
                turn++;
                float t0 = Time.realtimeSinceStartup;
                WinterLook.On = on;
                float flip = (Time.realtimeSinceStartup - t0) * 1000f;
                yield return null; yield return null;
                PSXTexDecode.StampAll();
                for (int k = 0; k < 30; k++) yield return null;
                var w = Seasons.Now; string tag = place + "_" + id + names[turn];
                var watch = System.Diagnostics.Stopwatch.StartNew(); int n = 0;
                while (n < 60) { n++; yield return null; }
                Say($"  {tag}: {WeatherLayerShots.States[si].words}; drawn {Seasons.FiveLine(w, Seasons.Current)}; dress {Seasons.DressNames[SeasonDress.AppliedDress]}, ground {Seasons.DressNames[SeasonDress.AppliedGround]}{(SeasonDress.AppliedPatchy ? " + PATCHES" : "")}; " +
                    $"the flip itself {flip:0.00} ms, {WinterLook.Built ?? "far twigs in"}; 60 frames {watch.Elapsed.TotalMilliseconds / 60.0:0.00} ms each (editor)");
                foreach (var v in WeatherLayerShots.Env("PSX_WLSHOTS_VIEWS", "chase,driver").Split(','))
                {
                    // (a third time OFF: the picture has to come back as it was)
                    string file = tag + "_" + v.Trim();
                    bool chase = v.Trim() == "chase";
                    Vector3 f = car.transform.forward; f.y = 0f; f.Normalize(); if (v.Trim() == "back") f = -f; Vector3 r = Vector3.Cross(Vector3.up, f);
                    Vector3 eye = car.transform.position + Vector3.up * 1.0f - r * 0.37f + f * 0.2f, look = f * 20f + r * 3f - Vector3.up * 1.0f;
                    if (v.Trim() == "verge") { eye = car.transform.position + Vector3.up * 1.0f + r * 1.0f; look = f * 8f + r * 7f - Vector3.up * 1.6f; }
                    if (v.Trim() == "wood") { eye = car.transform.position + Vector3.up * 1.6f; look = f * 10f + r * 14f + Vector3.up * 3f; }
                    var hidden = new List<Renderer>();
                    yield return At(eye, Quaternion.LookRotation(look), chase ? 0f : 62f, !chase, () =>
                    {
                        if (!chase) foreach (var x in car.GetComponentsInChildren<Renderer>()) if (x.enabled) { x.enabled = false; hidden.Add(x); }
                        Shot(file);
                        foreach (var x in hidden) if (x != null) x.enabled = true;
                    }, 6);
                }
            }
            if (WeatherLayerShots.Env("PSX_WLSHOTS_TREE", "") == "1") yield return WinterTree(place + "_" + id);
            if (int.TryParse(WeatherLayerShots.Env("PSX_WLSHOTS_DRIVE", ""), out int frames) && frames > 2) yield return WinterDrive(place + "_" + id, frames);
            if (WeatherLayerShots.Env("PSX_WLSHOTS_COST", "") == "1") yield return WinterCost(place + "_" + id);
            WinterLook.On = was; rig.on = false;
        }

        /// <summary>One beech of the wood from 15, 60 and 200 ft and from both sides of its change to the far card, row off and on: the
        /// nearest whose trunk the road's own height sees free at 60 ft (the near wood hides most).</summary>
        IEnumerator WinterTree(string tag)
        {
            Vector3 c = car.transform.position, best = Vector3.zero, from = Vector3.zero; float bestD = 1e9f, high = 0f; string what = null; MeshForest wood = null;
            foreach (var f in FindObjectsByType<MeshForest>(FindObjectsSortMode.None))
            {
                if (f.inst == null || f.instScaleVar == null || f.variants == null) continue;
                for (int i = 0; i < f.inst.Length; i++)
                {
                    var v = f.variants[(int)f.instScaleVar[i].y];
                    if (v == null || v.matchLod == null || v.leafDress == null || v.leafDress.Length == 0 || v.leafDress[0] == null || !v.leafDress[0].name.StartsWith("NM_beech")) continue;
                    var p = f.transform.TransformPoint(new Vector3(f.inst[i].x, f.inst[i].y, f.inst[i].z)); float d = (p - c).magnitude;
                    if (d > bestD || d < 12f || d > 120f || v.height * f.instScaleVar[i].x < 9f) continue;
                    var way = c - p; way.y = 0f; way.Normalize();
                    if (Physics.Linecast(p + Vector3.up * 2f + way * 1.5f, p + Vector3.up * 1.7f + way * 18f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    best = p; bestD = d; high = v.height * f.instScaleVar[i].x; from = way; what = v.matchLod.name; wood = f;
                }
            }
            if (what == null) { Say("  no beech to look at here"); yield break; }
            float change = wood.meshRange;
            Say($"  TREE {tag}: {what}, {high:0.0} m high, {bestD:0} m from the car; far card from {change:0} m on");
            foreach (var (name, dist) in new[] { ("t015ft", 4.6f), ("t060ft", 18.3f), ("t200ft", 61f), ("tbefore", change - 12f), ("tafter", change + 12f) })
                foreach (bool on in new[] { false, true })
                {
                    WinterLook.On = on; yield return null; yield return null; PSXTexDecode.StampAll();
                    // (from 15 ft the crown's own twigs, over the eye's height; far off the lens is a long one, the levels follow the eye)
                    bool close = dist < 10f; Vector3 at = best + Vector3.up * high * (close ? 0.62f : 0.55f), eye = best + from * (dist + (close ? high * 0.22f : 0f)); eye.y = close ? at.y - 0.6f : best.y + 2.2f;
                    if (dist > 30f) eye.y = Mathf.Max(eye.y, at.y);
                    float fov = close ? 50f : Mathf.Clamp(2f * Mathf.Atan(high * 0.62f / dist) * Mathf.Rad2Deg, 4f, 62f);
                    yield return At(eye, Quaternion.LookRotation(at - eye), fov, true, () => Shot(tag + (on ? "_NEW_" : "_OLD_") + name), 8);
                }
        }

        /// <summary>The road ahead driven at 60 mph, 60 frames a second, row off and on over the same metres: every frame a picture
        /// (wldrive_*), for the flicker of the twigs and the change to the far cards.</summary>
        IEnumerator WinterDrive(string tag, int frames)
        {
            Vector3 f = car.transform.forward; f.y = 0f; f.Normalize(); Vector3 at = car.transform.position + Vector3.up * 1.6f;
            var hidden = new List<Renderer>(); foreach (var x in car.GetComponentsInChildren<Renderer>()) if (x.enabled) { x.enabled = false; hidden.Add(x); }
            foreach (bool on in new[] { false, true })
            {
                WinterLook.On = on; yield return null; yield return null; PSXTexDecode.StampAll();
                float y = at.y;
                for (int k = 0; k < frames; k++)
                {
                    Vector3 p = at + f * (k * 26.82f / 60f);
                    if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var hit, 12f, ~0, QueryTriggerInteraction.Ignore)) y = k == 0 ? hit.point.y + 1.3f : Mathf.Lerp(y, hit.point.y + 1.3f, 0.2f);
                    p.y = y;
                    yield return At(p, Quaternion.LookRotation(f * 20f + Vector3.up * 0.6f), 62f, true, () => Shot("drive_" + tag + (on ? "_NEW_" : "_OLD_") + k.ToString("000")), k == 0 ? 8 : 1);
                }
            }
            foreach (var x in hidden) if (x != null) x.enabled = true;
        }

        /// <summary>What the row costs. Two measures of the chase view, off and on by turns, 40 pairs each, at 1080 and at 2160 lines:
        /// THE CARD'S OWN CLOCK round the view (its time stamps: other programs' processors do not count), one view a frame; and the
        /// whole time of twelve views until the card has finished the last. The middle of the pairs' differences, and the same between
        /// two halves of OFF (what the measure itself scatters by).</summary>
        IEnumerator WinterCost(string tag)
        {
            const int Views = 12, Pairs = 40, Settle = 6, Clocked = 8;
            rig.on = false; for (int k = 0; k < 10; k++) yield return null;
            var cam = Camera.main;
            double Q(List<double> l, double q) { var a = new List<double>(l); a.Sort(); return a.Count == 0 ? double.NaN : a[(int)(q * (a.Count - 1))]; }
            string Three(List<double> l) => l.Count == 0 ? "none" : $"{Q(l, 0.5):+0.000;-0.000} ms (half of them {Q(l, 0.25):+0.000;-0.000} to {Q(l, 0.75):+0.000;-0.000}, {l.Count} pairs)";
            var clock = UnityEngine.Profiling.CustomSampler.Create("WinterCostView", true); var rec = clock.GetRecorder(); rec.enabled = true;
            bool timed = false;
            Action<UnityEngine.Rendering.ScriptableRenderContext, Camera> open = (c, x) =>
            {
                if (!timed || x != cam) return;
                var cb = new UnityEngine.Rendering.CommandBuffer { name = "WinterCostOpen" }; cb.BeginSample(clock); c.ExecuteCommandBuffer(cb); cb.Release();
            }, shut = (c, x) =>
            {
                if (!timed || x != cam) return;
                var cb = new UnityEngine.Rendering.CommandBuffer { name = "WinterCostShut" }; cb.EndSample(clock); c.ExecuteCommandBuffer(cb); cb.Release(); c.Submit();
            };
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += open; UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += shut;
            Say($"  COST {tag}: {SystemInfo.graphicsDeviceType}, card's clock {(SystemInfo.supportsGpuRecorder ? "there" : "NOT there")}, begun {DateTime.Now:HH:mm:ss}");
            foreach (int lines in new[] { 1080, 2160 })
            {
                var rt = new RenderTexture(lines * 16 / 9, lines, 32, RenderTextureFormat.ARGB32); rt.Create();
                var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
                void View() { QueueTrees(cam); UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req); }
                double Whole(int views)
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    for (int v = 0; v < views; v++) View();
                    UnityEngine.Rendering.AsyncGPUReadback.Request(rt, 0, 0, 1, 0, 1, 0, 1).WaitForCompletion();
                    return watch.Elapsed.TotalMilliseconds / views;
                }
                var ms = new[] { new List<double>(), new List<double>() }; var gpu = new[] { new List<double>(), new List<double>() };
                var diff = new List<double>(); var gdiff = new List<double>(); var gself = new List<double>(); int seen = 0;
                for (int pair = -2; pair < Pairs; pair++)
                {
                    var one = new double[2]; var g = new[] { new List<double>(), new List<double>() };
                    for (int h = 0; h < 2; h++)
                    {
                        int on = (h + Mathf.Abs(pair)) % 2;   // (which of the two goes first changes from pair to pair)
                        WinterLook.On = on == 1; for (int k = 0; k < 3; k++) yield return null;
                        // (the recorder tells of a frame some frames back: the first ones after the flip are not counted)
                        timed = true;
                        for (int k = 0; k < Settle + Clocked; k++)
                        {
                            View(); yield return null;
                            if (k >= Settle && rec.gpuSampleBlockCount > 0) { g[on].Add(rec.gpuElapsedNanoseconds / 1e6 / rec.gpuSampleBlockCount); seen++; }
                        }
                        timed = false;
                        Whole(2); one[on] = Whole(Views);
                    }
                    if (pair < 0) continue;
                    ms[0].Add(one[0]); ms[1].Add(one[1]); diff.Add(one[1] - one[0]);
                    if (g[0].Count < 4 || g[1].Count < 4) continue;
                    gpu[0].Add(Q(g[0], 0.5)); gpu[1].Add(Q(g[1], 0.5)); gdiff.Add(Q(g[1], 0.5) - Q(g[0], 0.5));
                    int half = g[0].Count / 2; gself.Add(Q(g[0].GetRange(half, half), 0.5) - Q(g[0].GetRange(0, half), 0.5));
                }
                rt.Release(); Destroy(rt);
                Say($"  COST {tag} {lines} lines, THE CARD'S CLOCK: OFF {Q(gpu[0], 0.5):0.000} ms, ON {Q(gpu[1], 0.5):0.000} ms; ON less OFF {Three(gdiff)}; OFF against itself {Three(gself)}; {seen} readings");
                Say($"  COST {tag} {lines} lines, WHOLE TIME of a view: OFF {Q(ms[0], 0.5):0.00} ms (quickest tenth {Q(ms[0], 0.1):0.00}), ON {Q(ms[1], 0.5):0.00} ms ({Q(ms[1], 0.1):0.00}); ON less OFF {Three(diff)}");
            }
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= open; UnityEngine.Rendering.RenderPipelineManager.endCameraRendering -= shut;
            Say($"  COST {tag}: done {DateTime.Now:HH:mm:ss}");
        }

        /// <summary>The same place in the same light rain with more or fewer drops: from the driver's eye, and as the game's own
        /// cockpit view shows it, glass and wipers with it.</summary>
        IEnumerator Drops(string tag)
        {
            var fx = FindAnyObjectByType<WeatherFx>(); var ps = fx != null ? fx.GetComponent<ParticleSystem>() : null;
            if (ps == null) { Say("     drops: no rain here"); yield break; }
            var view = ChaseCamera.Current;
            foreach (var raw in WeatherLayerShots.Env("PSX_WLSHOTS_DROPS", "").Split(','))
            {
                WeatherFx.LightShare = float.Parse(raw, I);
                string t = tag + "_drops" + Mathf.RoundToInt(WeatherFx.LightShare * 100f);
                Vector3 f = car.transform.forward; f.y = 0f; f.Normalize(); Vector3 r = Vector3.Cross(Vector3.up, f), eye = car.transform.position + Vector3.up * 1.0f - r * 0.37f + f * 0.2f;
                var hidden = new List<Renderer>(); int alive = 0;
                // (a drop lives 1.3 s: after two seconds every one of them fell under this number)
                yield return At(eye, Quaternion.LookRotation(f * 20f + r * 3f - Vector3.up * 1.0f), 62f, true, () =>
                {
                    alive = ps.particleCount;
                    foreach (var x in car.GetComponentsInChildren<Renderer>()) if (x.enabled) { x.enabled = false; hidden.Add(x); }
                    Shot(t + "_driver");
                    foreach (var x in hidden) if (x != null) x.enabled = true;
                }, 60);
                rig.on = false; ChaseCamera.PreviewView(ChaseCamera.View.Cockpit);
                late = () => Shot(t + "_cockpit"); lateWait = 60;
                while (late != null) yield return null;
                ChaseCamera.PreviewView(view);
                Say($"     drops {WeatherFx.LightShare:0.00}: {ps.emission.rateOverTime.constant:0} a second, {alive} in the air; rain here {(ShowersDriver.Active ? ShowersDriver.RainHere : Rain2.RainNow):0.00}");
            }
            WeatherFx.LightShare = WeatherFx.LightShareDefault;
        }

        static string Shower() => !ShowersDriver.Active ? "" :
            $"; {w0(Seasons.Now.showers)} T {ShowersDriver.T:0}: rain here {ShowersDriver.RainHere:0.00}, sun {ShowersDriver.SunHere:0.00}, road water {ShowersDriver.WaterHere:0.00}, wettest {ShowersDriver.Wettest:0.00}, lens {WeatherFx.LensRain:0.00}, cells {ShowersDriver.Cells}, drawn {ShowersDriver.DrawnCells}";
        static string w0(ShowerKind k) => k.ToString().ToUpperInvariant();

        /// <summary>A seed with which the first half minute of the way is dry and in the sun: the shower that comes is the first.</summary>
        uint DrySeed(TrackPath path)
        {
            var cells = new Showers.Cell[256]; var p = ShowersDriver.Plan; uint seed = 1; float best = 1e9f, t0 = ShowersDriver.T;
            int i = path.NearestIndex(car.transform.position); float pace = 29f / path.spacing;
            for (uint s = 2; s < 3000 && best > 0.01f; s++)
            {
                p.seed = s; float bad = 0f; var here = car.transform.position; var at = new Vector2(here.x, here.z);
                int n = Showers.Gather(p, at, 7000f, t0 - p.groundDry, t0 + 60f, cells);
                for (int k = 0; k <= 3; k++)
                {
                    var q = path.GetPoint(i + Mathf.RoundToInt(pace * 10f * k)); var o = new Vector2(q.x, q.z); float t = t0 + 10f * k;
                    Showers.WetAt(p, cells, n, o, t, out float road, out _); bad += road;
                    for (int c = 0; c < n && k < 2; c++)
                        bad += Showers.CloudEnv(cells[c], t) * Mathf.Clamp01(1.3f - (cells[c].at + p.v * (t - cells[c].t0) - o - p.shadow).magnitude / Showers.CloudRadius(cells[c].r)) * 2f;
                }
                // (the first shower wets the road it comes over on its way here, too; and out of it the road is to be dry again)
                {
                    var q = path.GetPoint(i + Mathf.RoundToInt(pace * 200f)); float t = t0 + 200f;
                    n = Showers.Gather(p, new Vector2(q.x, q.z), 4000f, t - p.groundDry, t + 5f, cells);
                    Showers.WetAt(p, cells, n, new Vector2(q.x, q.z), t, out float road, out _); bad += 0.5f * road;
                }
                if (bad < best) { best = bad; seed = s; }
            }
            Say($"  strip: seed {seed}, how wet and shaded its start is {best:0.00}");
            return seed;
        }

        /// <summary>ONE SHOWER FROM THE DRIVER'S SEAT: the player's car on the autopilot, the shower's edge due in 25 s, a picture
        /// every PSX_WLSTRIP_EVERY seconds of the game's own cockpit view for PSX_WLSTRIP_FOR of them.</summary>
        IEnumerator Strip(string place)
        {
            var rm = RaceManager.Instance;
            if (rm == null || rm.path == null) { Say("  strip: no path here"); yield break; }
            string first0 = Environment.GetEnvironmentVariable("PSX_SHOWER_FIRST");
            Environment.SetEnvironmentVariable("PSX_SHOWER_FIRST", WeatherLayerShots.Env("PSX_WLSTRIP_FIRST", "25"));
            WeatherLayers.Separate = true;
            RaceHandoff.Picks = WeatherPicks.Unpack(int.Parse(WeatherLayerShots.Env("PSX_WLSTRIP_PICKS", new WeatherPicks(2, 1, 3, -1, -1).Pack().ToString(I)), I));
            RaceHandoff.ShowerSeed = 1;
            RaceHandoffApplier.RefreshWorld(); yield return null; yield return null;
            // (PSX_WLSTRIP_SEED: any drive's showers, not the driest start of three thousand)
            RaceHandoff.ShowerSeed = uint.TryParse(WeatherLayerShots.Env("PSX_WLSTRIP_SEED", ""), out uint any) ? any : DrySeed(rm.path);
            Say($"  strip: showers of seed {RaceHandoff.ShowerSeed}");
            RaceHandoffApplier.RefreshWorld();
            var auto = car.gameObject.AddComponent<AIDriver>();
            auto.path = rm.path; auto.skill = float.Parse(WeatherLayerShots.Env("PSX_WLSTRIP_SKILL", "0.55"), I);
            var view = ChaseCamera.Current; ChaseCamera.PreviewView(ChaseCamera.View.Cockpit);
            rig.on = false;
            yield return null;
            float every = float.Parse(WeatherLayerShots.Env("PSX_WLSTRIP_EVERY", "10"), I), span = float.Parse(WeatherLayerShots.Env("PSX_WLSTRIP_FOR", "230"), I), t0 = Time.time, next = 5f;
            ShowersDriver.Measure = true; ShowersDriver.Ticks = 0; ShowersDriver.Frames = 0;
            int cap = Time.captureFramerate; Time.captureFramerate = 20;
            Say($"  strip: ambient {ShowersDriver.ShadeSky.maxColorComponent:0.00} under the cloud");
            var body = car.GetComponent<Rigidbody>();
            while (Time.time - t0 < span)
            {
                if (Time.time - t0 >= next)
                {
                    int s = Mathf.RoundToInt(next); next += every;
                    late = () => Shot(place + "_strip_" + s.ToString("000")); lateWait = 0;
                    while (late != null) yield return null;
                    Say($"  strip {s} s: {body.linearVelocity.magnitude * 2.237f:0} mph, grip {car.SurfaceGripAhead:0.00}" + Shower());
                }
                yield return null;
            }
            Say($"  strip: the showers cost {ShowersDriver.Ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency / Mathf.Max(1, ShowersDriver.Frames):0.000} ms a frame on the CPU over {ShowersDriver.Frames} frames");
            ShowersDriver.Measure = false; Time.captureFramerate = cap;
            Destroy(auto); ChaseCamera.PreviewView(view);
            Environment.SetEnvironmentVariable("PSX_SHOWER_FIRST", first0);
        }

        /// <summary>A shower from a way off: the look down the road in the sun, with one raining ahead at two to five kilometres (a
        /// seed that has one there is looked for; the sky over a mountain road is the gap over it).</summary>
        IEnumerator Far(string place)
        {
            WeatherLayers.Separate = true;
            var path = RaceManager.Instance != null ? RaceManager.Instance.path : null;
            if (path == null) { Say("  far: no path here"); yield break; }
            string first0 = Environment.GetEnvironmentVariable("PSX_SHOWER_FIRST"), seed0 = Environment.GetEnvironmentVariable("PSX_SHOWER_SEED");
            Environment.SetEnvironmentVariable("PSX_SHOWER_FIRST", "9000");
            var cells = new Showers.Cell[256]; int shot = 0;
            foreach (var raw in WeatherLayerShots.Env("PSX_WLFAR_AT", "0.5,0.2,0.8").Split(','))
            {
                int at = path.Wrap(Mathf.RoundToInt(float.Parse(raw, I) * path.Count));
                Environment.SetEnvironmentVariable("PSX_SHOWER_SEED", "1");
                RaceHandoff.Picks = new WeatherPicks(2, 1, 3, -1, -1);
                RaceHandoffApplier.RefreshWorld();
                yield return Stand(path.GetPoint(at), path.GetTangent(at), path.roadWidth * 0.25f);
                Vector3 eye = car.transform.position + Vector3.up * float.Parse(WeatherLayerShots.Env("PSX_WLFAR_UP", "1.6"), I), f = path.GetTangent(at); f.y = 0f; f.Normalize();
                var p = ShowersDriver.Plan; p.first = false; var here = new Vector2(eye.x, eye.z); float t = ShowersDriver.T + 6f, best = 0f; uint seed = 0; string what = "";
                for (uint s = 1; s < 6000; s++)
                {
                    p.seed = s; int n = Showers.Gather(p, here, 7000f, t - 120f, t + 120f, cells);
                    if (Showers.RainAt(p, cells, n, here, t) > 0f) continue;
                    float near = 1e9f, good = 0f; string w = "";
                    for (int k = 0; k < n; k++)
                    {
                        var to = cells[k].at + p.v * (t - cells[k].t0) - here; float d = to.magnitude, on = Showers.CloudEnv(cells[k], t);
                        if (on <= 0f) continue;
                        near = Mathf.Min(near, d - Showers.CloudRadius(cells[k].r) * 1.4f);
                        float along = Vector2.Dot(to / d, new Vector2(f.x, f.z)), rain = Showers.RainEnv(cells[k], t) * cells[k].peak;
                        if (d > 2600f && d < 5200f && along > 0.985f && rain * along > good) { good = rain * along; w = $"{d:0} m off, radius {cells[k].r:0} m, strength {rain:0.00}"; }
                    }
                    if (near > 0f && good > best) { best = good; seed = s; what = w; }
                }
                if (seed == 0) { Say("  far: no shower down the road at " + raw); continue; }
                Environment.SetEnvironmentVariable("PSX_SHOWER_SEED", seed.ToString());
                RaceHandoffApplier.RefreshWorld();
                for (int k = 0; k < 130; k++) yield return null;
                Say($"  far {++shot} (at {raw}, seed {seed}): {what}" + Shower());
                string name = place + "_far_" + shot;
                yield return At(eye, Quaternion.LookRotation(f + Vector3.up * 0.10f), 62f, true, () =>
                {
                    var hidden = new List<Renderer>();
                    foreach (var x in car.GetComponentsInChildren<Renderer>()) if (x.enabled) { x.enabled = false; hidden.Add(x); }
                    Shot(name);
                    foreach (var x in hidden) if (x != null) x.enabled = true;
                }, 40);
            }
            Environment.SetEnvironmentVariable("PSX_SHOWER_FIRST", first0); Environment.SetEnvironmentVariable("PSX_SHOWER_SEED", seed0);
            rig.on = false;
        }

        /// <summary>PSX_WLPICK "x,y;x,y" (pixels of a 1920 x 1080 picture, y down): the name of what stands there - the ground's
        /// mesh, material and texture, and the plants along the look.</summary>
        void Picks()
        {
            string raw = WeatherLayerShots.Env("PSX_WLPICK", ""); if (raw.Length == 0) return;
            string M(Material m) => m == null ? "null" : m.name + " [" + m.shader.name + (m.mainTexture != null ? ", " + m.mainTexture.name + " " + m.mainTexture.width : ", no texture") + "]";
            foreach (var one in raw.Split(';'))
            {
                var xy = one.Split(','); var ray = Camera.main.ViewportPointToRay(new Vector3(float.Parse(xy[0], I) / 1920f, 1f - float.Parse(xy[1], I) / 1080f, 0f));
                float to = 400f; string ground = "nothing";
                if (Physics.Raycast(ray, out var hit, 400f, ~0, QueryTriggerInteraction.Ignore))
                {
                    to = hit.distance; var r = hit.collider.GetComponent<MeshRenderer>();
                    var mf = hit.collider.GetComponent<MeshFilter>();
                    ground = hit.collider.name + " at " + to.ToString("0") + " m" + (r != null ? ": " + string.Join(" | ", Array.ConvertAll(r.sharedMaterials, M)) : "") + (mf != null && mf.sharedMesh != null ? ", mesh " + mf.sharedMesh.name : "");
                }
                Say("  pick " + one + ": " + ground);
                foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                    if (r.enabled && to < 399f && r.bounds.Contains(hit.point) && r.bounds.size.magnitude < 900f) Say("     there too: " + r.name + ": " + string.Join(" | ", Array.ConvertAll(r.sharedMaterials, M)));
                var near = new List<(float d, string s)>();
                foreach (var f in FindObjectsByType<MeshForest>(FindObjectsInactive.Exclude))
                    for (int i = 0; i < f.inst.Length; i++)
                    {
                        Vector3 p = f.transform.TransformPoint(f.inst[i]), a = p - ray.origin; var h = new Vector2(ray.direction.x, ray.direction.z); float hl = h.magnitude; h /= hl;
                        float along = a.x * h.x + a.z * h.y, side = Mathf.Abs(a.x * h.y - a.z * h.x);
                        if (along < 1f || along > to + 6f || side > 0.7f) continue;
                        var v = f.variants[(int)f.instScaleVar[i].y];
                        if (v.height * f.instScaleVar[i].x < 3f) continue;
                        near.Add((along, $"{f.name} plant {i} {along:0.0} m off, {side:0.00} m aside, {v.height * f.instScaleVar[i].x:0.0} m tall, lods {string.Join("/", Array.ConvertAll(v.lods, m => m != null ? m.name : "-"))}: {string.Join(" | ", Array.ConvertAll(v.mats, M))}"));
                    }
                near.Sort((a, b) => a.d.CompareTo(b.d));
                for (int i = 0; i < Mathf.Min(near.Count, 4); i++) Say("     " + near[i].s);
            }
        }

        /// <summary>(winter145) Every forest's trees for the next render: the city's streamed one too, a DontSave object that FindObjectsByType
        /// never finds - the picture kept (the second request) had no tree in all of Charlotte.</summary>
        static void QueueTrees(Camera c)
        {
            LightLookShots.QueueForest(c);
            var ct = CityMeshTrees.Instance;
            if (ct != null && ct.Forest != null) ct.Forest.DrawNow(c, true);
        }

        /// <summary>As the PC player's window shows it: full size, eight bits, FXAA, the film grade and the halation.</summary>
        int tall = 1080;   // the picture's lines (the tune list's tall=; the glow is another at another size)
        internal void Shot(string name)
        {
            int w0 = CarDotsShots.W, h0 = CarDotsShots.H; CarDotsShots.W = Mathf.RoundToInt(tall * 16f / 9f); CarDotsShots.H = tall;
            CarDotsShots.BeforeRender = QueueTrees;
            var tex = CarDotsShots.Render(Camera.main, FindAnyObjectByType<PSXCameraOutput>(), true);
            CarDotsShots.W = w0; CarDotsShots.H = h0; CarDotsShots.BeforeRender = null;
            if (tex == null) { Say("  no picture " + name); return; }
            File.WriteAllBytes(Path.Combine(shots, "wl_" + name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
        }
    }
}
