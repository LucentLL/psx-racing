using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (desktop-1224) THE COMPUTER'S PICTURE OF EACH ROAD (Resources/TrackPics): the venue loaded through the game's own
    /// handoff in play mode, one silent run (-batchmode -psx-mute, no -quit), and candidates from a tripod over the lane at
    /// several places along the road, both ways, through the game's own display pass. Nobody's car is in them. The best one of
    /// each road is picked by eye, cut to 640 x 360 and committed as a JPEG.
    ///   PSX_TRACKPICS = "BlueRidge,LakeLure"   PSX_TRACKPICS_AT = "0.1,0.3,0.5,0.7,0.9"   PSX_TRACKPICS_OUT = folder
    ///   -executeMethod PSXRacing.EditorTools.TrackPicShots.RunAll
    /// </summary>
    public static class TrackPicShots
    {
        internal static bool done;
        static double hardUntil;
        internal static string Env(string k, string d) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        internal static string OutDir => Env("PSX_TRACKPICS_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "trackpics"));
        internal static string[] Ids => Env("PSX_TRACKPICS", "BlueRidge").Split(',');
        internal static void Say(string s) { File.AppendAllText(Path.Combine(OutDir, "trackpics.txt"), s + "\n"); Debug.Log("[TrackPics] " + s); }
        static EditorBuildSettingsScene[] scenesWere;

        public static void RunAll()
        {
            Directory.CreateDirectory(OutDir);
            Say($"TRACK PICTURES {DateTime.Now:yyyy-MM-dd HH:mm:ss}; muted {(Environment.CommandLine.Contains("-psx-mute") ? "yes" : "NO")}; PC profile {PlatformProfile.PC}; {SystemInfo.graphicsDeviceName}");
            LifeSim.LifeSimManager.UseScratchSave("TrackPics");   // the player's career is never read or written
            TexturePrefs.Enhanced = true;
            done = false;
            hardUntil = EditorApplication.timeSinceStartup + 60.0 * float.Parse(Env("PSX_TRACKPICS_MAXMIN", "22"), CultureInfo.InvariantCulture);
            EditorApplication.update += Watchdog;
            try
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
                if (!Handoff(Ids[0].Trim(), out int scene)) { Finish(1); return; }
                EditorSceneManager.OpenScene(EditorBuildSettings.scenes[scene].path);
                EditorSettings.enterPlayModeOptionsEnabled = true;
                EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
                EditorApplication.playModeStateChanged += OnState;
                EditorApplication.EnterPlaymode();
            }
            catch (Exception e) { Say("FAILED before play: " + e); Finish(1); }
        }

        internal static bool Handoff(string id, out int scene)
        {
            int ti = TrackCatalog.IndexOf(id);
            scene = ti >= 0 ? TrackCatalog.SceneIndex(ti) : -1;
            var scenes = EditorBuildSettings.scenes;
            if (scene < 0 || scene >= scenes.Length || !File.Exists(scenes[scene].path)) { Say("no built scene for " + id); return false; }
            var def = TrackCatalog.At(ti);
            bool summer = def.city || id == "EmeraldIsle" || id.EndsWith("Bridge");
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = ti;
            RaceHandoff.Solo = true;
            RaceHandoff.TrafficLevel = TrafficLevels.None;
            RaceHandoff.TimeOfDayIndex = int.Parse(Env("PSX_TRACKPICS_HOUR", TimeOfDay.Afternoon.ToString()), CultureInfo.InvariantCulture);
            RaceHandoff.StartFuelPct = 100f;
            RaceHandoff.CarSpecId = CarCatalog.All[20].id;
            RaceHandoff.ClimateDay = WeatherLayers.DayIn(summer ? Season.Summer : Season.Fall);
            RaceHandoff.Picks = new WeatherPicks(summer ? 2 : 3, 1, 0, 0, 0);
            Seasons.VenueOverride = id; Seasons.Forced = null; Seasons.Invalidate();
            return true;
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.EnteredPlayMode) new GameObject("TrackPicShotsRunner").AddComponent<TrackPicShotsRunner>();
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
            Say("DONE " + DateTime.Now.ToString("HH:mm:ss") + " code " + code);
            EditorApplication.Exit(code);
        }
    }

    [DefaultExecutionOrder(20000)]
    public class TrackPicShotsRunner : MonoBehaviour
    {
        static void Say(string s) => TrackPicShots.Say(s);
        SnowPlayRig rig;
        Action late; int lateWait;
        CarController car;

        void LateUpdate()
        {
            if (late == null) return;
            if (lateWait > 0) { lateWait--; return; }
            var j = late; late = null;
            try { j(); } catch (Exception e) { Say("THREW " + e); }
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            QualitySettings.vSyncCount = 0; Time.captureFramerate = 30;
            rig = gameObject.AddComponent<SnowPlayRig>();
            CarDotsShots.PlayerAO.Set(true);
            SkyModePrefs.ToolSky = 1;
            bool async0 = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
            var ids = TrackPicShots.Ids;
            for (int k = 0; k < ids.Length; k++)
            {
                string id = ids[k].Trim();
                if (k > 0)
                {
                    if (!TrackPicShots.Handoff(id, out int scene)) continue;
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
            TrackPicShots.done = true;
            CarDotsShots.PlayerAO.Restore();
            SkyModePrefs.ToolSky = -1; ShaderUtil.allowAsyncCompilation = async0;
            Time.captureFramerate = 0;
            EditorApplication.ExitPlaymode();
        }

        IEnumerator Venue(string id)
        {
            float until = Time.realtimeSinceStartup + 180f;
            while (Time.realtimeSinceStartup < until)
            {
                car = RaceManager.Instance != null ? RaceManager.Instance.playerCar : null;
                if (car != null && Camera.main != null && RaceManager.Instance.path != null) break;
                yield return null;
            }
            if (car == null || Camera.main == null) { Say(id + ": no car or camera after 180 s"); yield break; }
            var input = car.GetComponent<PlayerCarInput>();
            if (input != null) { input.inputEnabled = false; input.enabled = false; }
            foreach (var cv in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) cv.enabled = false;
            ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            PSXTexDecode.StampAll();
            var path = RaceManager.Instance.path;
            Say($"{id}: ready {DateTime.Now:HH:mm:ss}, {path.Count} points, HD {(TextureHD.Want ? "ON" : "OFF (!)")} on {TextureHD.Applied}, mesh trees {MeshForest.MeshTreesOn}");
            int n = 0;
            foreach (var f in TrackPicShots.Env("PSX_TRACKPICS_AT_" + id, TrackPicShots.Env("PSX_TRACKPICS_AT", "0.12,0.32,0.52,0.72,0.9")).Split(','))
            {
                int i = path.Wrap(Mathf.RoundToInt(float.Parse(f, CultureInfo.InvariantCulture) * path.Count));
                Vector3 fwd = path.GetTangent(i); fwd.y = 0f; fwd.Normalize();
                Vector3 p = Ground(path.GetPoint(i) + Vector3.Cross(Vector3.up, fwd) * (path.roadWidth * 0.25f));
                for (int k = 0; k < (n == 0 ? 120 : 45); k++)   // the clouds are marched over many frames; the streets round the car stand up
                {
                    if (k < 20) car.TeleportTo(p + Vector3.up * 0.6f, Quaternion.LookRotation(fwd));
                    yield return null;
                }
                PSXTexDecode.StampAll();
                foreach (int way in new[] { 1, -1 })
                {
                    Vector3 d = fwd * way, side = Vector3.Cross(Vector3.up, d);
                    // over the lane's outer edge, above a car's roof, looking at where the road goes 45 m on
                    Vector3 eye = Ground(path.GetPoint(i) + side * (path.roadWidth * 0.42f)) + Vector3.up * 2.5f;
                    int step = Mathf.Max(1, Mathf.RoundToInt(45f / Mathf.Max(0.5f, path.spacing)));
                    int ahead = !path.pointToPoint && !path.drag ? path.Wrap(i + way * step) : Mathf.Clamp(i + way * step, 0, path.Count - 1);
                    Vector3 look = path.GetPoint(ahead) + Vector3.up * 2.4f;
                    if ((look - eye).sqrMagnitude < 25f) continue;
                    rig.pos = eye; rig.rot = Quaternion.LookRotation(look - eye); rig.fov = 52f; rig.on = true;
                    string name = id + "_" + f.Replace("0.", "").PadRight(2, '0') + (way > 0 ? "f" : "b");
                    lateWait = 8;
                    late = () => Shot(name);
                    while (late != null) yield return null;
                }
                rig.on = false;
                n++;
            }
        }

        static Vector3 Ground(Vector3 p)
        {
            foreach (var hit in Physics.RaycastAll(p + Vector3.up * 4f, Vector3.down, 14f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.attachedRigidbody == null) return hit.point;
            return p;
        }

        void Shot(string name)
        {
            var hidden = new List<Renderer>();
            foreach (var x in car.GetComponentsInChildren<Renderer>()) if (x.enabled) { x.enabled = false; hidden.Add(x); }
            int w0 = CarDotsShots.W, h0 = CarDotsShots.H; CarDotsShots.W = 1280; CarDotsShots.H = 720;
            CarDotsShots.BeforeRender = LightLookShots.QueueForest;
            var tex = CarDotsShots.Render(Camera.main, FindAnyObjectByType<PSXCameraOutput>(), true);
            CarDotsShots.W = w0; CarDotsShots.H = h0; CarDotsShots.BeforeRender = null;
            foreach (var x in hidden) if (x != null) x.enabled = true;
            if (tex == null) { Say("  no picture " + name); return; }
            File.WriteAllBytes(Path.Combine(TrackPicShots.OutDir, name + ".png"), tex.EncodeToPNG());
            Say("  " + name);
            Destroy(tex);
        }
    }
}
