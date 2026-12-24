using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ALL FOUR WHEELS OF EVERY TRAFFIC CAR ON THE ROAD, AT EVERY DISTANCE (TrafficStance, 2026-12-23; the owner on PC138B:
    /// "I keep seeing traffic cars driving on two wheels, then the drop on four wheels as I approach").
    ///
    /// A race with its traffic on each venue, everybody on autopilot, and the drawn wheels measured once a frame
    /// (TrafficWheelProbe). An arm is "new" (the stance) or "old" (the level body of PC138B, PSX_TRAFFIC_STANCE=0): the
    /// check passes on the new one and FAILS on the old one, which is what it is for. Hidden and silent in batch mode.
    ///   PSX_TWC_VENUES   ids, comma separated (default GillespieGap)      PSX_TWC_ARMS     old,new (default new)
    ///   PSX_TWC_SECONDS  of the race, game time (default 60)              PSX_TWC_TRAFFIC  0..4 (default: the hour's own)
    ///   PSX_TWC_OUT      folder for the rows (a row a car ten times a second, and every jump) and the before / after pictures
    /// Report: PSXRacing_traffic_wheels.txt at the project root, each line written as it is found.
    /// Menu: PSX Racing/Check Traffic Wheels (play mode); tools\traffic-wheel-check.ps1.
    /// </summary>
    public static class TrafficWheelCheck
    {
        internal static StringBuilder log; internal static int failures;
        internal static readonly List<int> venues = new List<int>(); internal static readonly List<bool> arms = new List<bool>();
        internal static string outDir;

        static string Env(string n) => System.Environment.GetEnvironmentVariable(n);

        [MenuItem("PSX Racing/Check Traffic Wheels (play mode)")]
        public static void Run()
        {
            log = new StringBuilder(); failures = 0; venues.Clear(); arms.Clear();
            foreach (string id in (string.IsNullOrEmpty(Env("PSX_TWC_VENUES")) ? "GillespieGap" : Env("PSX_TWC_VENUES")).Split(','))
            {
                if (TrackCatalog.TryIndexOf(id.Trim(), out int at) && File.Exists(ScenePath(at))) venues.Add(at);
                else Check(false, "the venue " + id + " is built");
            }
            foreach (string a in (string.IsNullOrEmpty(Env("PSX_TWC_ARMS")) ? "new" : Env("PSX_TWC_ARMS")).Split(',')) arms.Add(a.Trim() != "old");
            outDir = Env("PSX_TWC_OUT"); if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
            if (venues.Count == 0) { Finish(); if (Application.isBatchMode) EditorApplication.Exit(1); return; }
            EditorSceneManager.OpenScene(ScenePath(venues[0]));
            Prime(venues[0], arms[0]);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        internal static string ScenePath(int venue)
        {
            var scenes = EditorBuildSettings.scenes; int s = TrackCatalog.SceneIndex(venue);
            return s >= 0 && s < scenes.Length ? scenes[s].path : "Assets/PSXRacing/Scenes/" + TrackCatalog.SceneIdOf(venue) + ".unity";
        }

        internal static void Prime(int venue, bool stance)
        {
            RaceHandoff.ClearAll();
            if (Application.isBatchMode) Camcorder.MicOn = false;
            TrafficStance.On = stance;
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = venue;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Morning;
            if (int.TryParse(Env("PSX_TWC_TRAFFIC") ?? "", out int lvl)) RaceHandoff.TrafficLevel = lvl;
            var cars = CarCatalog.All;
            if (cars.Count > 6)
            {
                RaceHandoff.CarSpecId = cars[0].id;
                RaceHandoff.OpponentSpecIds = cars[1].id + ";" + cars[2].id + ";" + cars[3].id + ";" + cars[4].id + ";" + cars[5].id;
                RaceHandoff.OpponentSkills = "1.0;0.97;0.95;0.9;0.88";
            }
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("TrafficWheelCheckRunner").AddComponent<TrafficWheelCheckRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            Line("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }
        internal static void Line(string l)
        {
            log.AppendLine(l);
            try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_traffic_wheels.txt"), log.ToString()); } catch (IOException) { }
        }
        internal static void Finish()
        {
            Line(failures == 0 ? "FOUR WHEELS ON THE ROAD." : failures + " FAILURE(S).");
            Debug.Log(log.ToString());
        }
    }

    /// <summary>Last of all the LateUpdates: the cars are where this frame draws them.</summary>
    [DefaultExecutionOrder(32000)]
    public class TrafficWheelCheckRunner : MonoBehaviour
    {
        TrafficWheelProbe probe;
        void LateUpdate() { if (probe != null) probe.Frame(); }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            float secs = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_TWC_SECONDS") ?? "", out float q) ? q : 60f;
            bool first = true;
            foreach (int venue in TrafficWheelCheck.venues)
                foreach (bool stance in TrafficWheelCheck.arms)
                {
                    if (!first)
                    {
                        TrafficWheelCheck.Prime(venue, stance);
                        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(TrafficWheelCheck.ScenePath(venue), new LoadSceneParameters(LoadSceneMode.Single));
                    }
                    first = false;
                    TrafficStance.On = stance;
                    yield return One(TrackCatalog.At(venue).id, stance, secs);
                }
            Time.captureDeltaTime = 0f;
            TrafficWheelCheck.Finish();
            EditorApplication.ExitPlaymode();
            if (Application.isBatchMode) EditorApplication.Exit(TrafficWheelCheck.failures == 0 ? 0 : 1);
        }

        IEnumerator One(string id, bool stance, float secs)
        {
            yield return null; yield return new WaitForFixedUpdate();
            var rm = RaceManager.Instance; var car = rm != null ? rm.playerCar : null;
            TrafficWheelCheck.Line(id + (stance ? ", the stance on:" : ", the stance off (PC138B's level body):"));
            TrafficWheelCheck.Check(car != null && rm.path != null, "a race, a player and a path");
            if (car == null || rm.path == null) yield break;
            float until = Time.realtimeSinceStartup + 60f;
            while (rm.State == RaceManager.RaceState.Countdown && Time.realtimeSinceStartup < until) yield return null;
            var ts = TrafficSystem.Instance;
            TrafficWheelCheck.Check(rm.State == RaceManager.RaceState.Racing && ts != null && ts.PoolCount > 0, "the race goes live with traffic on the road", ts != null ? ts.PoolCount + " cars in the pool" : "none");
            if (ts == null || ts.PoolCount == 0) yield break;
            var input = car.GetComponent<PlayerCarInput>(); if (input != null) input.inputEnabled = false;
            var auto = car.gameObject.AddComponent<AIDriver>(); auto.path = rm.path; auto.skill = 0.9f;
            // the game's own frames, sixty a second of its clock however long the editor takes over one
            Time.captureDeltaTime = 1f / 60f;
            TrafficSystem.StepMs.Clear(); long rays0 = TrafficStance.Rays; int wrecks0 = ts.WreckLog.Count, soft0 = ts.SoftKnockLog.Count;
            probe = new TrafficWheelProbe();
            float t0 = Time.time;
            while (Time.time - t0 < secs) yield return null;
            var p = probe; probe = null;
            Time.captureDeltaTime = 0f;
            var ms = new List<float>(TrafficSystem.StepMs); ms.Sort(); float sum = 0f; foreach (float m in ms) sum += m;
            foreach (string l in p.Summary().Split('\n')) if (l.Length > 0) TrafficWheelCheck.Line("  " + l);
            TrafficWheelCheck.Line($"  the traffic's step: {(ms.Count > 0 ? sum / ms.Count : 0f):0.000} ms mean, {(ms.Count > 0 ? ms[(int)(ms.Count * 0.99f)] : 0f):0.000} ms at 99 %, {ms.Count} steps, rays {(ms.Count > 0 ? (TrafficStance.Rays - rays0) / (float)ms.Count : 0f):0.0} a step; wrecks {ts.WreckLog.Count - wrecks0}, soft knocks {ts.SoftKnockLog.Count - soft0}");
            for (int i = wrecks0; i < ts.WreckLog.Count && i < wrecks0 + 12; i++) TrafficWheelCheck.Line("    wreck: " + ts.WreckLog[i]);
            string tag = id + (stance ? "_new" : "_old"), dir = TrafficWheelCheck.outDir;
            if (!string.IsNullOrEmpty(dir)) { File.WriteAllText(Path.Combine(dir, tag + "_rows.csv"), p.Rows); File.WriteAllText(Path.Combine(dir, tag + "_jumps.csv"), p.JumpRows); }
            TrafficWheelCheck.Check(p.Samples > 500 && p.Cars >= 3, "enough of the traffic was seen", p.Cars + " cars, " + p.Samples + " car-frames");
            TrafficWheelCheck.Check(p.GapAt(0.99f) < 0.025f, "99 of 100 wheels stand within 2.5 cm of the road under them, at any distance", (p.GapAt(0.99f) * 100f).ToString("0.0") + " cm");
            TrafficWheelCheck.Check(p.TiltAt(0.99f) < 1f, "and the car stands square to the road (99 of 100 within 1 degree)", p.TiltAt(0.99f).ToString("0.00") + " deg");
            TrafficWheelCheck.Check(p.AllJumps <= p.Samples / 2000, "no wheel jumps more than 2 cm from one frame to the next (at most one in 2,000 car-frames: a kerb, a joint)", p.AllJumps + " jumps, worst " + (p.WorstJump * 100f).ToString("0.0") + " cm");
            if (!string.IsNullOrEmpty(dir) && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null && stance) yield return Pictures(id, ts, rm.path, dir);
        }

        /// <summary>One car on the stage's steepest banked bend, the clock held, as PC138B stood it and as it stands now.</summary>
        IEnumerator Pictures(string id, TrafficSystem ts, TrackPath path, string dir)
        {
            int at = -1; float best = 0f;
            for (int i = 20; i < path.Count - 20; i++)
            {
                Vector3 a = path.GetTangent(i - 3), b = path.GetTangent(i + 3); float climb = Mathf.Abs(path.GetTangent(i).y);
                a.y = b.y = 0f;
                float score = (path.HasBank ? Mathf.Abs(path.CrossSlopeRight(i, 1.5f)) : 0f) + (Vector3.Angle(a, b) > 16f ? climb : 0f);
                if (score > best) { best = score; at = i; }
            }
            if (at < 0) yield break;
            int car = -1; for (int j = 0; j < ts.PoolCount; j++) if (ts.PoolDriven(j)) { car = j; break; }
            if (car < 0) yield break;
            Time.timeScale = 0f;
            var go = new GameObject("TwcCam"); var cam = go.AddComponent<Camera>(); var main = Camera.main;
            if (main != null) cam.CopyFrom(main); cam.depth = -50; cam.fieldOfView = 34f; cam.nearClipPlane = 0.1f;
            var rt = new RenderTexture(1920, 1080, 24); cam.targetTexture = rt;
            foreach (bool on in new[] { false, true })
            {
                TrafficStance.On = on; ts.DebugStandAt(car, at * path.spacing);
                var c = ts.PoolCar(car);
                Vector3 f = c.forward; f.y = 0f; f.Normalize(); var r = new Vector3(f.z, 0f, -f.x);
                Vector3 from = c.position - f * 7.5f + r * 1.2f; if (Physics.Raycast(from + Vector3.up * 3f, Vector3.down, out var h, 8f, 1 << 8 | 1)) from = h.point;
                cam.transform.position = from + Vector3.up * 0.7f; cam.transform.LookAt(c.position + Vector3.up * 0.45f);
                for (int k = 0; k < 12; k++) yield return null;
                cam.Render();
                var was = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(1920, 1080, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); t.Apply(); RenderTexture.active = was;
                File.WriteAllBytes(Path.Combine(dir, id + (on ? "_2_new.png" : "_1_old.png")), t.EncodeToPNG()); Destroy(t);
            }
            TrafficWheelCheck.Line($"  pictures: {id}_1_old.png and {id}_2_new.png, waypoint {at}, bank {(path.HasBank ? path.CrossSlopeRight(at, 1.5f) * 100f : 0f):0.0} %, climb {path.GetTangent(at).y * 100f:0.0} %");
            Destroy(go); Time.timeScale = 1f; TrafficStance.On = true;
        }
    }
}
