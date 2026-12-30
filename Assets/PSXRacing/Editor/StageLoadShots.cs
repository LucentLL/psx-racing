using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE SAME PICTURE AFTER EACH LOAD OF A STAGE (12-30: a saved tape showed no sun shadow under the cars, the live replay did).
    /// PSX_SL_ORDER = what is loaded one after the other in one session: race, clear (a race under a sky chosen clear), restart
    /// (the pause menu's own), tape. PSX_SL_TAPE = the tape; its first moment says where the player's car stands in every picture.
    /// Pictures and numbers into PSX_CB_OUT. It asks only for what PC149 has too.
    /// </summary>
    public static class StageLoadShots
    {
        internal static StringBuilder log;
        internal static string[] order;
        internal static Tapes.Header tape;
        internal static Vector3 at; internal static Quaternion rot;
        internal static string Out => System.Environment.GetEnvironmentVariable("PSX_CB_OUT");

        public static void Run()
        {
            log = new StringBuilder();
            TitleScreen.Skip = true;
            order = (System.Environment.GetEnvironmentVariable("PSX_SL_ORDER") ?? "race,race").Split(',');
            string work = Path.Combine(Path.GetDirectoryName(Application.dataPath), "TapeCheck", "Shots");
            Directory.CreateDirectory(work); Directory.CreateDirectory(Out);
            Tapes.DirOverride = work;
            string copy = Path.Combine(work, "shot.tape");
            File.Copy(System.Environment.GetEnvironmentVariable("PSX_SL_TAPE"), copy, true);
            tape = Tapes.Load(copy, out _, out var frames, out string why);
            if (tape == null) { Debug.LogError("[StageLoad] no tape: " + why); EditorApplication.Exit(1); return; }
            tape.path = copy;
            at = frames[tape.playerIndex][0].pos; rot = frames[tape.playerIndex][0].rot;
            LifeSimManager.UseScratchSave("stageload");
            if (!TapePlayback.Prime(tape, out int scene, out why)) { Debug.LogError("[StageLoad] " + why); EditorApplication.Exit(1); return; }
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes[scene].path);
            Ready(order[0]);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        /// <summary>The request of this load: the tape's own, or a race with the same field, day and hour.</summary>
        internal static int Ready(string what)
        {
            TapePlayback.Prime(tape, out int scene, out _);
            if (what == "tape") return scene;
            TapePlayback.PendingPath = null;
            RaceHandoff.Picks = default;
            RaceHandoff.WeatherOverride = what == "clear" ? (int)Weather.Clear : -1;
            return scene;
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("StageLoadShotsRunner").AddComponent<StageLoadShotsRunner>();
        }

        internal static void Say(string s) { log?.AppendLine(s); Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", "[StageLoad] " + s); }
    }

    public class StageLoadShotsRunner : MonoBehaviour
    {
        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            for (int i = 0; i < StageLoadShots.order.Length; i++)
            {
                string what = StageLoadShots.order[i];
                var old = RaceManager.Instance;
                if (i > 0)
                {
                    if (what == "restart") FindFirstObjectByType<PauseMenu>(FindObjectsInactive.Include).RestartForLab();
                    else SceneManager.LoadScene(StageLoadShots.Ready(what));
                    yield return null; yield return null;
                }
                float until = Time.realtimeSinceStartup + 600f;
                bool tape = what == "tape";
                while (Time.realtimeSinceStartup < until)
                {
                    yield return null;
                    var m = RaceManager.Instance;
                    if (m == null || (i > 0 && ReferenceEquals(m, old)) || m.playerCar == null || RaceFlow.Covering || SceneGate.Waiting) continue;
                    if (!tape || (TapePlayback.Active && RaceReplay.Playing)) break;
                }
                var rm = RaceManager.Instance; var car = rm.playerCar;
                var rp = tape ? RaceReplay.Instance : null;
                if (tape) car = rp.TrackCar(StageLoadShots.tape.playerIndex);
                foreach (var a in FindObjectsByType<AIDriver>(FindObjectsSortMode.None)) a.enabled = false;
                var eye = new GameObject("StageLoadEye").AddComponent<Camera>();
                var main = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(c => c.CompareTag("MainCamera"));
                if (main != null) eye.CopyFrom(main);
                eye.enabled = false; eye.nearClipPlane = 0.05f; eye.fieldOfView = 44f;
                foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None)) c.enabled = false;
                PCLook.On(null);
                for (int k = 0; k < 40; k++)
                {
                    if (tape && k < 20) { rp.Hold = true; rp.Seek(0f, hard: true); }      // (the deck sets its own clock in its first frames)
                    if (!tape && k < 20) car.TeleportTo(StageLoadShots.at, StageLoadShots.rot);
                    if (!tape) { var rb = car.GetComponent<Rigidbody>(); if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; } }
                    yield return null;
                }
                StageLoadShots.Say($"load {i + 1} = {what}: the car {Vector3.Distance(car.transform.position, StageLoadShots.at):0.00} m from its place" + (tape ? $", the tape at {rp.ReplayTime:0.00} s" : ""));
                Numbers($"load {i + 1} = {what}, before the picture", main);
                Vector3 P(Vector3 l) => StageLoadShots.at + StageLoadShots.rot * l;
                Vector3 p = P(new Vector3(-3.0f, 1.45f, 4.7f));
                eye.transform.SetPositionAndRotation(p, Quaternion.LookRotation(P(new Vector3(0f, 0.55f, 0.6f)) - p, Vector3.up));
                PCLook.Trees(eye);
                var tex = PCLook.Shot(eye, 1600, 900);
                File.WriteAllBytes(Path.Combine(StageLoadShots.Out, $"{i + 1}_{what}.png"), tex.EncodeToPNG());
                DestroyImmediate(tex);
                Numbers($"load {i + 1} = {what}, after it", main);
                Destroy(eye.gameObject);
            }
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_crash_stageload.txt"), StageLoadShots.log.ToString());
            Tapes.DirOverride = null; RaceHandoff.ClearAll();
            EditorApplication.Exit(0);
        }

        internal static void Numbers(string say, Camera main)
        {
            var g = FindFirstObjectByType<PSXGlobals>();
            var now = Seasons.Now;
            StageLoadShots.Say(say + $": day {RaceHandoff.CalendarDay}, hour {TimeOfDay.Current}, sky {now.sky}, light of {Seasons.CurrentWeather}, {Seasons.FiveLine(now, Seasons.Current)}"
                + $" | sun {(g == null ? "NO GLOBALS" : g.sun == null ? "NONE" : g.sun.intensity.ToString("0.00") + " toward " + (-g.sun.transform.forward).ToString("0.00"))}, asked {(g == null ? 0f : g.sunShadow):0.00} sky {(g == null ? 0f : g.skyShade):0.00}, player's option {SunShadowPrefs.Amount:0.00}"
                + $" | strength {SunShadows.Strength:0.00} sky {SunShadows.SkyStrength:0.00}, level {SunShadows.Level}, known {SunShadows.Known}, drawn {SunShadows.DrawnLast} sky {SunShadows.SkyDrawnLast}, map {(SunShadows.Map == null ? "none" : SunShadows.Map.width + (SunShadows.Map.IsCreated() ? "" : " NOT CREATED"))}"
                + $", params {Shader.GetGlobalVector("_PSXShadowParams")} skyparams {Shader.GetGlobalVector("_PSXSkyParams")}"
                + $" | forests {FindObjectsByType<MeshForest>(FindObjectsSortMode.None).Length}, trees as models {MeshForest.MeshTreesOn}, cameras {Camera.allCamerasCount}, the player's {(Camera.main == null ? "NONE" : Camera.main.name + (Camera.main.isActiveAndEnabled ? "" : " OFF") + " at " + Camera.main.transform.position.ToString("0"))}, textures cut {QualitySettings.globalTextureMipmapLimit}, quality {QualitySettings.GetQualityLevel()}, frame {Time.frameCount}, picks {RaceHandoff.Picks.Pack()} word {RaceHandoff.WeatherOverride}");
        }
    }
}
