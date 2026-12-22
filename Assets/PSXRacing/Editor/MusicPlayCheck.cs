using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing.LifeSim;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE SOUNDTRACK IN THE RUNNING GAME, WITHOUT A SPEAKER (batch, play mode): the life menu > the loading screen >
    /// the grid > countdown > race > a pause > the flag > the results > the menu again. Every buffer the mixer takes
    /// from the two layers is recorded with the sound card's clock and the wall clock, so the recording shows what
    /// a person would have heard: the layers' places against each other to the sample, any hole over a scene load
    /// (the mixer standing still) and the levels. The run is muted (MasterOut, MusicTap).
    /// tools/music/read_capture.py makes the WAV, the picture and the numbers of it.
    ///
    /// -executeMethod PSXRacing.EditorTools.MusicPlayCheck.Run -psx-mute ; PSX_MC_VENUE = the race's venue,
    /// PSX_MC_OUT = the folder for the recording, PSX_MUSIC_DIR = a folder of tracks to try.
    /// </summary>
    public static class MusicPlayCheck
    {
        internal static string Out;
        internal static int venue;
        internal static readonly StringBuilder log = new StringBuilder();
        internal static int failures;

        internal static void Say(string s) { log.AppendLine(s); Debug.Log("[MusicCheck] " + s); File.WriteAllText(Out + "/report.txt", log.ToString()); }
        internal static void Check(bool ok, string what) { if (!ok) failures++; Say((ok ? "ok    " : "FAIL  ") + what); }

        public static void Run()
        {
            Out = Environment.GetEnvironmentVariable("PSX_MC_OUT");
            if (string.IsNullOrEmpty(Out)) Out = Path.GetFullPath("Screenshots/MusicCheck");
            Directory.CreateDirectory(Out);
            string id = Environment.GetEnvironmentVariable("PSX_MC_VENUE");
            if (string.IsNullOrEmpty(id)) id = "LangstonBridge";
            TitleScreen.Skip = true;
            if (!TrackCatalog.TryIndexOf(id, out venue)) { Check(false, "the venue " + id + " exists"); EditorApplication.Exit(1); return; }
            LifeSimManager.UseScratchSave("musiccheck");
            LifeSimManager.StartNewGame("MUSIC", 25, LifeRules.DefaultJobIndex);
            LifeRules.SeedFallbackCar(LifeSimManager.State);
            LifeSimManager.Save();
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path);
            RaceFlow.ForTools = true;
            MusicCard.ForTools = true;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            Say("music check, race at " + id + ", " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            // (the player made itself with the scene; its sources come with the first track, a few frames from now)
            MusicTap.Begin();
            var go = new GameObject("MusicCheckRunner");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<MusicCheckRunner>();
        }

        internal static void PrimeRace()
        {
            RaceHandoff.ClearAll();
            RaceHandoff.ClearResult();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = venue;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Morning;
            RaceHandoff.CalendarDay = LifeRules.NewGameDay;
            var cars = CarCatalog.All;
            int b = Mathf.Clamp(20, 0, cars.Count - 5);
            RaceHandoff.CarSpecId = cars[b].id;
            RaceHandoff.OpponentSpecIds = cars[b + 1].id + ";" + cars[b + 2].id + ";" + cars[b + 3].id;
            RaceHandoff.OpponentSkills = "1.0;0.95;0.9";
        }
    }

    public sealed class MusicCheckRunner : MonoBehaviour
    {
        readonly StringBuilder csv = new StringBuilder("t,moment,ambVol,topVol,ambAt,topAt,drums,dtMs,scene\n");
        MusicMoment was = (MusicMoment)(-1);
        readonly List<string> order = new List<string>();

        static double T => MusicTap.Now;

        void LateUpdate()
        {
            MusicPlayer.Read(out float a, out float t, out int aa, out int ta);
            var m = MusicPlayer.Moment;
            csv.Append(T.ToString("0.0000")).Append(',').Append(m).Append(',').Append(a.ToString("0.00000")).Append(',').Append(t.ToString("0.00000")).Append(',')
               .Append(aa).Append(',').Append(ta).Append(',').Append(MusicPlayer.Drums.ToString("0.000")).Append(',')
               .Append((Time.unscaledDeltaTime * 1000f).ToString("0.0")).Append(',').Append(SceneManager.GetActiveScene().name).Append('\n');
            if (m == was) return;
            was = m;
            order.Add(m.ToString());
            MusicPlayCheck.Say($"{T,7:0.00} s  {MusicPlayer.Describe()}");
        }

        IEnumerator Until(Func<bool> f, float most, string what)
        {
            float e = Time.realtimeSinceStartup + most;
            while (!f() && Time.realtimeSinceStartup < e) yield return null;
            MusicPlayCheck.Check(f(), what);
        }

        static IEnumerator Secs(float s) { float e = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < e) yield return null; }

        /// <summary>The level the moment asks for is reached.</summary>
        static void Level(string where, float drums, float least = 0f) =>
            MusicPlayCheck.Check(Mathf.Abs(MusicPlayer.Drums - drums) < 0.02f && MusicPlayer.Playing != null, where + ": drums at " + drums.ToString("0") + " (" + MusicPlayer.Describe() + ")");

        IEnumerator Start()
        {
            MusicPlayCheck.Check(MasterOut.Muted && AudioListener.volume == 0f, "the run is silent (muted " + MasterOut.Muted + ", listener " + AudioListener.volume + ")");
            yield return Until(() => MusicPlayer.Playing != null, 60f, "a track plays in the menu");
            MusicPlayCheck.Say("the card: " + (MusicCard.Up(out var r) ? r.ToString() : "not up (yet)"));
            yield return Secs(6f);
            MusicPlayCheck.Check(MusicPlayer.Moment == MusicMoment.Menu, "the life menu is the menu");
            Level("menu", 0f);

            MusicPlayCheck.PrimeRace();
            MusicPlayCheck.Say($"{T,7:0.00} s  the race's scene is asked for");
            SceneManager.LoadScene(TrackCatalog.SceneIndex(MusicPlayCheck.venue));
            yield return Until(() => MusicPlayer.Moment == MusicMoment.Loading, 120f, "the loading screen came");
            yield return Until(() => MusicPlayer.Moment == MusicMoment.Grid || MusicPlayer.Moment == MusicMoment.Countdown, 480f, "the loading screen lifted");
            Level("at the end of the loading screen", 0f);
            yield return Until(() => MusicPlayer.Moment == MusicMoment.Countdown, 60f, "the countdown runs");
            yield return Until(() => MusicPlayer.Moment == MusicMoment.Race, 60f, "GO");
            yield return Secs(5f);
            Level("race", 1f);
            yield return Secs(8f);
            var pm = FindAnyObjectByType<PauseMenu>();
            if (pm != null)
            {
                pm.SendMessage("SetOpen", true); yield return Secs(3f);
                MusicPlayCheck.Check(MusicPlayer.Moment == MusicMoment.Paused && AudioListener.pause, "the pause menu stops the game's own sounds and is seen by the music");
                Level("pause", 0f);
                pm.SendMessage("SetOpen", false); yield return Secs(3f);
                Level("race after the pause", 1f);
            }
            var rm = RaceManager.Instance;
            foreach (var pc in FindObjectsByType<PlayerCarInput>(FindObjectsInactive.Exclude))
            {
                var f = typeof(RaceManager).GetMethod("FinishCar", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                f.Invoke(rm, new object[] { rm.GetProgress(pc.GetComponent<CarController>()) });
                break;
            }
            yield return Until(() => MusicPlayer.Moment == MusicMoment.Results, 10f, "the flag");
            yield return Secs(9f);
            Level("results", 0f);
            RaceHandoff.ClearAll();
            MusicPlayCheck.Say($"{T,7:0.00} s  back to the menu");
            SceneManager.LoadScene(0);
            yield return Until(() => MusicPlayer.Moment == MusicMoment.Menu, 120f, "the menu again");
            yield return Secs(5f);
            Level("menu again", 0f);

            MusicPlayCheck.Say("moments in order: " + string.Join(" > ", order));
            MusicPlayCheck.Check(MusicPlayer.LockChecks > 20 && MusicPlayer.WorstDrift == 0 && MusicPlayer.Relocks == 0,
                $"the layers were together at every look ({MusicPlayer.LockChecks} looks, worst {MusicPlayer.WorstDrift} samples, put together again {MusicPlayer.Relocks} times)");
            File.WriteAllText(MusicPlayCheck.Out + "/volumes.csv", csv.ToString());
            int n = 0;
            foreach (var tap in MusicTap.All)
            {
                if (tap == null || tap.blocks == 0) continue;
                tap.Worst(out double hole, out double late);
                MusicPlayCheck.Say($"{tap.name}: {tap.blocks} buffers, longest step of the mixer's clock {hole * 1000:0.0} ms, longest wait between two buffers {late * 1000:0} ms");
                tap.Save(MusicPlayCheck.Out + "/tap" + n++ + ".f32");
            }
            MusicTap.End();
            MusicCard.ForTools = null;
            RaceFlow.ForTools = null;
            MusicPlayCheck.Say(MusicPlayCheck.failures == 0 ? "MUSIC CHECK OK" : "MUSIC CHECK FAILED (" + MusicPlayCheck.failures + ")");
            EditorApplication.Exit(MusicPlayCheck.failures == 0 ? 0 : 1);
        }
    }
}
