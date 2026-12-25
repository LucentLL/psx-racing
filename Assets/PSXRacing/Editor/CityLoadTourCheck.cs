using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing.City;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CHARLOTTE LOADED MORE THAN ONCE IN A RUN (skyline 12-24), headless: free roam, the menu, a mountain stage, a Charlotte
    /// race, the menu, free roam again and the race straight after it. What the loading screen makes ahead (the skyline's
    /// mesh, the far city's tables, the city traffic's tables) must be the next city's own: taken once, by the load it was
    /// made for, nothing asleep or left behind in the menu or on the stage, no second copy, and with
    /// PSX_ROADHEIGHTS=verify equal to what each scene makes itself.
    ///   Unity -batchmode -nographics -projectPath P -executeMethod PSXRacing.EditorTools.CityLoadTourCheck.Run   (no -quit)
    /// -> PSXRacing_loadtour_check.txt
    /// </summary>
    public static class CityLoadTourCheck
    {
        internal static StringBuilder log; internal static int failures;
        static EditorBuildSettingsScene[] scenesWere;
        internal const string RaceScene = "UptownLoop", Mountain = "BlueRidge";
        static string ReportFile => Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_loadtour_check.txt");

        public static void Run()
        {
            log = new StringBuilder(); failures = 0;
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);
            CityMeshes.PlayerViewForTools = true;
            LifeSimManager.UseScratchSave("loadtour");
            LifeSimManager.StartNewGame("Load Check", 24, LifeRules.DefaultJobIndex);
            RaceHandoff.ClearAll();
            // the race's scene, where the project's own list leaves it out (put back in Finish)
            scenesWere = EditorBuildSettings.scenes;
            var all = new List<EditorBuildSettingsScene>(scenesWere); string race = "Assets/PSXRacing/Scenes/" + RaceScene + ".unity";
            if (!all.Exists(s => s.path == race)) { all.Add(new EditorBuildSettingsScene(race, true)); EditorBuildSettings.scenes = all.ToArray(); }
            EditorSceneManager.OpenScene(all[0].path);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            var go = new GameObject("LoadTourRunner");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<CityLoadTourRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            log.AppendLine((ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }

        internal static void Finish()
        {
            string s = (failures == 0 ? "OK every city is given its own tables, once" : "FAIL " + failures) + "\n" + log;
            File.WriteAllText(ReportFile, s);
            Debug.Log("[LOADTOUR] " + s);
            EditorBuildSettings.scenes = scenesWere;
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }

    public class CityLoadTourRunner : MonoBehaviour
    {
        int thrown, equal, different; readonly HashSet<EntityId> used = new HashSet<EntityId>();

        void OnEnable()
        {
            Application.logMessageReceived += Heard;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += Blind;
        }
        void OnDisable() { Application.logMessageReceived -= Heard; UnityEngine.Rendering.RenderPipelineManager.beginContextRendering -= Blind; }
        static void Blind(UnityEngine.Rendering.ScriptableRenderContext ctx, List<Camera> cams) { foreach (var c in cams) if (c != null) c.cullingMask = 0; }
        void Heard(string what, string stack, LogType type)
        {
            if (what.StartsWith("[CitySkyline] verify") || what.StartsWith("[CityFar] verify") || what.StartsWith("[CityTraffic] verify"))
            {
                if (what.EndsWith("EQUAL")) equal++;
                else { different++; CityLoadTourCheck.log.AppendLine("  " + what); }
            }
            if (type != LogType.Exception || thrown++ >= 5) return;
            CityLoadTourCheck.log.AppendLine("  thrown: " + what + " " + (stack ?? "").Split('\n')[0]);
        }

        /// <summary>Every one there is in any scene, asleep or awake.</summary>
        static List<T> Every<T>() where T : Component
        {
            var l = new List<T>(); foreach (var c in Resources.FindObjectsOfTypeAll<T>()) if (c.gameObject.scene.IsValid()) l.Add(c); return l;
        }
        static bool Waits(Type t) { var m = t.GetField("made", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null); return m is UnityEngine.Object o ? o != null : m != null; }

        IEnumerator Go(string stop, string scene, int idx, bool city, bool traffic)
        {
            equal = different = 0;
            float t0 = Time.realtimeSinceStartup;
            if (idx == 0) { RaceHandoff.ClearAll(); SceneManager.LoadScene(0); }
            else if (!TrackCatalog.TryLoadScene(idx, stop)) { CityLoadTourCheck.Check(false, stop + ": the door opened"); yield break; }
            int after = 0;
            while (after < 25 && Time.realtimeSinceStartup - t0 < 420f)
            {
                yield return null;
                if (SceneManager.GetActiveScene().name == scene && !SceneGate.Waiting) after++;
            }
            string at = SceneManager.GetActiveScene().name;
            CityLoadTourCheck.log.AppendLine($"{stop}: {at} after {Time.realtimeSinceStartup - t0:0.0} s");
            CityLoadTourCheck.Check(after >= 25, stop + ": the scene stands", at);
            var far = Every<CityFar>(); var sky = Every<CitySkyline>(); var cars = Every<CityTraffic>();
            CityLoadTourCheck.Check(far.Count == (city ? 1 : 0) && sky.Count == (city ? 1 : 0) && cars.Count == (traffic ? 1 : 0), stop + ": one of each where it belongs, none elsewhere",
                $"{sky.Count} skylines, {far.Count} far cities, {cars.Count} city traffics");
            CityLoadTourCheck.Check(!Waits(typeof(CitySkyline)) && !Waits(typeof(CityFar)) && !Waits(typeof(CityTraffic)), stop + ": nothing made ahead is still waiting");
            foreach (var c in new Component[] { far.Count > 0 ? far[0] : null, sky.Count > 0 ? sky[0] : null, cars.Count > 0 ? cars[0] : null })
            {
                if (c == null) continue;
                CityLoadTourCheck.Check(c.gameObject.activeInHierarchy && c.gameObject.scene == SceneManager.GetActiveScene(), $"{stop}: {c.GetType().Name} is awake in this scene", c.gameObject.scene.name);
                CityLoadTourCheck.Check(used.Add(c.GetEntityId()), $"{stop}: {c.GetType().Name} is this load's own");
            }
            if (city)
            {
                int meshes = 0; foreach (var f in sky[0].GetComponentsInChildren<MeshFilter>(true)) if (f.sharedMesh != null && f.sharedMesh.vertexCount > 0 && used.Add(f.sharedMesh.GetEntityId())) meshes++;
                CityLoadTourCheck.Check(meshes > 0, stop + ": the skyline has a mesh of its own", meshes);
                bool early = CitySkyline.EarlyOn, verify = CityHeights.Verifying; int want = !early || !verify ? 0 : traffic ? 3 : 2;
                CityLoadTourCheck.Check(different == 0 && equal == want, stop + ": made ahead = made here", $"{equal} equal of {want}, {different} different");
            }
        }

        IEnumerator Start()
        {
            for (int i = 0; i < 20; i++) yield return null;
            string car = CarCatalog.All[0].id; int Track(string id) { for (int i = 0; i < TrackCatalog.Count; i++) if (TrackCatalog.All[i].id == id) return i; return -1; }
            CityLoadTourCheck.log.AppendLine($"PSX_ROADHEIGHTS={Environment.GetEnvironmentVariable("PSX_ROADHEIGHTS")} PSX_SKYLINE_EARLY={Environment.GetEnvironmentVariable("PSX_SKYLINE_EARLY")} PSX_GATE_ASYNC={Environment.GetEnvironmentVariable("PSX_GATE_ASYNC")}");
            int Roam() { CityLoadTourCheck.Check(CityFrontEnd.FillFreeRoam(car, 14, 0, out int s), "free roam can be asked for"); return s; }
            int Race() { CityLoadTourCheck.Check(CityFrontEnd.FillRace(Track(CityLoadTourCheck.RaceScene), car, 14, 0, out int s), "the city race can be asked for"); return s; }
            yield return Go("1 free roam", "Charlotte", Roam(), true, true);
            yield return Go("2 menu", "LifeHome", 0, false, false);
            RaceHandoff.ClearAll(); RaceHandoff.TrackIndex = Track(CityLoadTourCheck.Mountain);
            yield return Go("3 mountain stage", CityLoadTourCheck.Mountain, TrackCatalog.SceneIndex(RaceHandoff.TrackIndex), false, false);
            yield return Go("4 city race", CityLoadTourCheck.RaceScene, Race(), true, false);
            yield return Go("5 menu", "LifeHome", 0, false, false);
            yield return Go("6 free roam again", "Charlotte", Roam(), true, true);
            yield return Go("7 city race straight after", CityLoadTourCheck.RaceScene, Race(), true, false);
            CityLoadTourCheck.Check(thrown == 0, "nothing thrown", thrown);
            CityLoadTourCheck.Finish();
        }
    }
}
