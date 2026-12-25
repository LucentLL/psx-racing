using System.Collections;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE NEW GAUGES PRINT NOTHING WHILE HE DRIVES, in the RUNNING game (PSX_PROFILE=PC, no graphics needed):
    ///   -executeMethod PSXRacing.EditorTools.GaugePrintPlayCheck.Run   (no -quit: it leaves play mode and exits itself)
    /// A face costs milliseconds of the main thread. All of them must be printed before the first picture of the race; then every
    /// view, the first switch to the cockpit (with its mirrors), the other gearbox, another bulb and a replay may print none.
    /// Writes PSXRacing_gaugeprint.txt.
    /// </summary>
    public static class GaugePrintPlayCheck
    {
        internal static StringBuilder log;
        internal static int failures;

        public static void Run()
        {
            log = new StringBuilder(); failures = 0;
            var scenes = EditorBuildSettings.scenes;
            int venue = TrackCatalog.CheckVenue;
            string only = System.Environment.GetEnvironmentVariable("PSX_SHOT_VENUE");
            for (int i = 0; i < TrackCatalog.All.Length && !string.IsNullOrEmpty(only); i++) if (TrackCatalog.All[i].id == only) venue = i;
            int s = TrackCatalog.SceneIndex(venue);
            string scene = s >= 0 && s < scenes.Length ? scenes[s].path : "Assets/PSXRacing/Scenes/" + TrackCatalog.At(venue).id + ".unity";
            if (!File.Exists(scene)) { Check(false, "the venue is built", scene); Finish(); return; }
            EditorSceneManager.OpenScene(scene);
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = venue;
            RaceHandoff.CalendarDay = 0;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            RaceHandoff.Solo = true;
            if (CarCatalog.All.Count > 0) RaceHandoff.CarSpecId = CarCatalog.All[0].id;
            ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            GaugeLook.On = true;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("GaugePrintRunner").AddComponent<GaugePrintRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            log.AppendLine("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "GAUGE PRINT OK" : "GAUGE PRINT FAILED (" + failures + ")");
            File.WriteAllText(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "PSXRacing_gaugeprint.txt"), log.ToString());
            Debug.Log(log.ToString());
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }

    public class GaugePrintRunner : MonoBehaviour
    {
        int had;

        void None(string when)
        {
            int n = GaugeLook.Printed - had;
            GaugePrintPlayCheck.Check(n == 0, when + ": no face is printed", n + (n > 0 ? ", the last " + GaugeLook.LastPrint : ""));
            had = GaugeLook.Printed;
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            yield return null; yield return null;
            var cluster = FindFirstObjectByType<GaugeCluster>();
            var car = cluster != null ? cluster.car : null;
            GaugePrintPlayCheck.Check(car != null, "there is a cluster with a car");
            if (car == null) { GaugePrintPlayCheck.Finish(); yield break; }
            had = GaugeLook.Printed;
            GaugePrintPlayCheck.Check(had > 0, "the faces are printed in the race's first two frames", had + " faces, " + GaugeLook.PrintedMs.ToString("0") + " ms of the main thread, " + Screen.width + "x" + Screen.height);
            yield return new WaitForSecondsRealtime(4f); None("four seconds in the chase view (the cabin is built meanwhile)");
            foreach (ChaseCamera.View v in System.Enum.GetValues(typeof(ChaseCamera.View)))
            {
                ChaseCamera.PreviewView(v);
                yield return new WaitForSecondsRealtime(v == ChaseCamera.View.Cockpit ? 4f : 1f);
                if (v == ChaseCamera.View.Cockpit)
                {
                    GaugePrintPlayCheck.Check(CockpitInterior.GaugesShowing, "the 3D cockpit shows its own gauges");
                    None("first switch to the cockpit, with its mirrors");
                }
                else None("view " + v);
            }
            ChaseCamera.PreviewView(ChaseCamera.View.Chase); yield return new WaitForSecondsRealtime(1f);
            car.manualMode = !car.manualMode; yield return new WaitForSecondsRealtime(1f); None("the other gearbox");
            var bulb = ClusterBulbs.Current; ClusterBulbs.Current = ClusterBulb.Green; yield return new WaitForSecondsRealtime(1f); None("another bulb");
            ClusterBulbs.Current = bulb; yield return new WaitForSecondsRealtime(1f); None("the first bulb again");
            var replay = FindFirstObjectByType<RaceReplay>();
            if (replay != null)
            {
                bool ran = true;
                try { replay.Begin(); } catch (System.Exception e) { ran = false; GaugePrintPlayCheck.log.AppendLine("  note: the replay did not start here: " + e.Message); }
                if (!RaceReplay.Playing) GaugePrintPlayCheck.Check(false, "the replay plays (so its gauges can be checked)");
                if (ran && RaceReplay.Playing)
                {
                    yield return new WaitForSecondsRealtime(3f); None("a replay");
                    ChaseCamera.PreviewView(ChaseCamera.View.Cockpit); yield return new WaitForSecondsRealtime(2f); None("the cockpit in the replay");
                    replay.End(); yield return new WaitForSecondsRealtime(1f); None("back from the replay");
                }
            }
            else GaugePrintPlayCheck.log.AppendLine("  note: no replay in this scene, not checked");
            double ms = GaugeLook.PrintedMs;
            SpeedUnits.Mph = !SpeedUnits.Mph; yield return new WaitForSecondsRealtime(1f);
            GaugePrintPlayCheck.log.AppendLine("  note: other units (a menu): " + (GaugeLook.Printed - had) + " faces, " + (GaugeLook.PrintedMs - ms).ToString("0") + " ms");
            SpeedUnits.Mph = !SpeedUnits.Mph;
            GaugePrintPlayCheck.Finish();
        }
    }
}
