using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PSXRacing.City;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CHARLOTTE'S LOADING SCREEN, WATCHED FRAME BY FRAME (loadheights, 2026-12-24), headless: from the home scene through
    /// the front end's own door into free roam. The screen must be up on the frame after the press, stay up over every
    /// long frame until the city has drawn, its bar must never run back, and nothing of the home scene may be left
    /// behind it. PSX_ROADHEIGHTS=1: the heights from the file; without it the solve (the fallback's screen).
    ///   Unity -batchmode -nographics -projectPath P -executeMethod PSXRacing.EditorTools.CityLoadScreenCheck.Run   (no -quit)
    /// -> PSXRacing_loadscreen_check.txt
    /// </summary>
    public static class CityLoadScreenCheck
    {
        internal static StringBuilder log;
        internal static int failures;
        static string ReportFile => Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_loadscreen_check.txt");

        public static void Run()
        {
            log = new StringBuilder(); failures = 0;
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);
            CityMeshes.PlayerViewForTools = true;
            LifeSimManager.UseScratchSave("loadscreen");
            LifeSimManager.StartNewGame("Load Check", 24, LifeRules.DefaultJobIndex);
            RaceHandoff.ClearAll();
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            var go = new GameObject("LoadScreenRunner");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<CityLoadScreenRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            log.AppendLine((ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }

        internal static void Finish()
        {
            string s = (failures == 0 ? "OK the loading screen covers the whole load" : "FAIL " + failures) + "\n" + log;
            File.WriteAllText(ReportFile, s);
            Debug.Log("[LOADSCREEN] " + s);
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }

    public class CityLoadScreenRunner : MonoBehaviour
    {
        struct Seen { public float at, dt, bar; public bool screen; public string line, scene; }
        readonly List<Seen> frames = new List<Seen>();
        float t0 = -1f;
        int thrown;

        void OnEnable()
        {
            Application.logMessageReceived += Heard;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += Blind;
        }
        void OnDisable() { Application.logMessageReceived -= Heard; UnityEngine.Rendering.RenderPipelineManager.beginContextRendering -= Blind; }
        /// <summary>The null device cannot draw a particle's billboards (TrackRecordsPlayCheck, 12-24): no card, nothing to draw.</summary>
        static void Blind(UnityEngine.Rendering.ScriptableRenderContext ctx, List<Camera> cams) { foreach (var c in cams) if (c != null) c.cullingMask = 0; }
        void Heard(string what, string stack, LogType type)
        {
            if (type != LogType.Exception || t0 < 0f || thrown++ >= 5) return;
            CityLoadScreenCheck.log.AppendLine("  thrown: " + what + " " + (stack ?? "").Split('\n')[0]);
        }

        static bool Screen(out float bar, out string line)
        {
            bar = 0f; line = "";
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
            {
                if (c.name != "RaceFlowLoad" || !c.enabled) continue;
                foreach (var i in c.GetComponentsInChildren<Image>()) if (i.name == "Fill") bar = i.rectTransform.anchorMax.x;
                var texts = c.GetComponentsInChildren<Text>();
                if (texts.Length > 0) line = texts[texts.Length - 1].text;
                return true;
            }
            return false;
        }

        IEnumerator Start()
        {
            for (int i = 0; i < 20; i++) yield return null;   // the home scene stands
            string car = CarCatalog.All[0].id;
            if (!CityFrontEnd.FillFreeRoam(car, 14, 0, out int scene)) { CityLoadScreenCheck.Check(false, "free roam is in this project"); CityLoadScreenCheck.Finish(); yield break; }
            var home = SceneManager.GetActiveScene().name;
            CityLoadScreenCheck.log.AppendLine($"from {home}; the heights: PSX_ROADHEIGHTS={Environment.GetEnvironmentVariable("PSX_ROADHEIGHTS")}");
            t0 = Time.realtimeSinceStartup;
            bool gone = TrackCatalog.TryLoadScene(scene, "Charlotte");
            float last = Time.realtimeSinceStartup;
            CityLoadScreenCheck.Check(gone, "the door opened");
            int after = 0;
            while (after < 30 && last - t0 < 400f)
            {
                yield return null;
                float now = Time.realtimeSinceStartup;
                bool up = Screen(out float bar, out string line);
                string sc = SceneManager.GetActiveScene().name;
                frames.Add(new Seen { at = now - t0, dt = now - last, bar = bar, screen = up, line = line, scene = sc });
                last = now;
                if (sc == "Charlotte" && !SceneGate.Waiting && !RaceFlow.Covering) after++;
            }
            // ---- what it saw ----
            float worst = 0f, worstBare = 0f, back = 0f, bar0 = 0f; int firstUp = -1, lastUp = -1; string worstLine = "";
            string shown = null; var lines = new StringBuilder();
            for (int i = 0; i < frames.Count; i++)
            {
                var f = frames[i];
                if (f.screen) { if (firstUp < 0) firstUp = i; lastUp = i; back = Mathf.Max(back, bar0 - f.bar); bar0 = Mathf.Max(bar0, f.bar); }
                // a frame's length was spent with what the frame BEFORE it showed still on the glass
                bool covered = i > 0 && frames[i - 1].screen;
                if (covered) { if (f.dt > worst) { worst = f.dt; worstLine = frames[i - 1].line; } } else if (i > 0) worstBare = Mathf.Max(worstBare, f.dt);
                if (f.screen && f.line != shown) { shown = f.line; lines.AppendLine($"  {f.at,6:0.00} s  bar {f.bar * 100f,5:0.0} %  {f.scene,-16} {f.line}"); }
            }
            CityLoadScreenCheck.Check(firstUp == 0, "the loading screen is up on the first frame after the press", firstUp < 0 ? "never" : $"frame {firstUp}, {frames[firstUp].at:0.00} s");
            bool gap = false; for (int i = Mathf.Max(0, firstUp); i <= lastUp; i++) if (!frames[i].screen) gap = true;
            CityLoadScreenCheck.Check(!gap, "it never went away in between");
            CityLoadScreenCheck.Check(back < 1e-4f || RaceFlow.Active != null, "the bar never ran back", back);
            CityLoadScreenCheck.Check(worstBare < 1.5f, "no long frame without the screen", $"{worstBare:0.00} s");
            CityLoadScreenCheck.Check(SceneManager.GetActiveScene().name == "Charlotte", "Charlotte is loaded", SceneManager.GetActiveScene().name);
            bool leftHome = false; for (int i = 0; i < SceneManager.sceneCount; i++) if (SceneManager.GetSceneAt(i).name == home || SceneManager.GetSceneAt(i).name == "CharlotteLoading") leftHome = true;
            CityLoadScreenCheck.Check(!leftHome, "nothing of the home scene or the empty one is left");
            CityLoadScreenCheck.Check(GameObject.Find("CharlotteGate") == null && !SceneGate.Waiting, "the gate is gone");
            CityLoadScreenCheck.Check(FindFirstObjectByType<CityWorld>() != null && CityMap.Loaded != null, "the city stands");
            CityLoadScreenCheck.Check(thrown == 0, "nothing thrown", thrown);
            CityLoadScreenCheck.log.AppendLine($"the city at {(lastUp >= 0 ? frames[lastUp].at : 0f):0.0} s after the press, {frames.Count} frames; the longest frame under the screen {worst:0.0} s ({worstLine}); the heights {(CityHeights.FromFile ? "from the file" : "worked out: " + CityHeights.Why)}");
            CityLoadScreenCheck.log.Append(lines);
            CityLoadScreenCheck.Finish();
        }
    }
}
