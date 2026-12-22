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
    /// -executeMethod PSXRacing.EditorTools.MusicPlayCheck.Run -psx-mute ; PSX_MC_VENUE = the race's venue (several with ; between: one race after the other),
    /// PSX_MC_OUT = the folder for the recording, PSX_MC_FOLDER = a folder of tracks to try after the races.
    /// </summary>
    public static class MusicPlayCheck
    {
        internal static string Out;
        internal static int venue;
        internal static readonly List<int> venues = new List<int>();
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
            venues.Clear();
            foreach (var one in id.Split(';'))
            {
                if (!TrackCatalog.TryIndexOf(one, out int v) || TrackCatalog.SceneIndex(v) < 0) { Check(false, "the venue " + one + " is here"); EditorApplication.Exit(1); return; }
                venues.Add(v);
            }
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
            MusicTap.Seconds = 900;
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
            yield return Secs(2.5f);
            Card("menu");
            yield return Secs(4f);
            MusicPlayCheck.Check(MusicPlayer.Moment == MusicMoment.Menu, "the life menu is the menu");
            Level("menu", 0f);

            foreach (var v in MusicPlayCheck.venues)
            {
                MusicPlayCheck.venue = v;
                yield return Race();
            }

            MusicPlayCheck.Say("moments in order: " + string.Join(" > ", order));
            MusicPlayCheck.Check(MusicPlayer.LockChecks > 20 && MusicPlayer.WorstDrift == 0 && MusicPlayer.Relocks == 0,
                $"the layers were together at every look ({MusicPlayer.LockChecks} looks, worst {MusicPlayer.WorstDrift} samples, put together again {MusicPlayer.Relocks} times)");
            Save("");
            string dir = Environment.GetEnvironmentVariable("PSX_MC_FOLDER");
            if (!string.IsNullOrEmpty(dir)) yield return Folder(dir);
            MusicTap.End();
            MusicCard.ForTools = null;
            RaceFlow.ForTools = null;
            MusicPlayCheck.Say(MusicPlayCheck.failures == 0 ? "MUSIC CHECK OK" : "MUSIC CHECK FAILED (" + MusicPlayCheck.failures + ")");
            EditorApplication.Exit(MusicPlayCheck.failures == 0 ? 0 : 1);
        }

        /// <summary>The recording so far, into Out/<paramref name="sub"/>.</summary>
        void Save(string sub)
        {
            string to = Path.Combine(MusicPlayCheck.Out, sub);
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(to, "tap*")) File.Delete(f);
            File.WriteAllText(to + "/volumes.csv", csv.ToString());
            int n = 0;
            foreach (var tap in MusicTap.All)
            {
                if (tap == null || tap.blocks == 0) continue;
                tap.Worst(out double hole, out double late);
                MusicPlayCheck.Say($"{tap.name}: {tap.blocks} buffers, longest step of the mixer's clock {hole * 1000:0.0} ms, longest wait between two buffers {late * 1000:0} ms");
                tap.Save(to + "/tap" + n++ + ".f32");
            }
        }

        /// <summary>A folder of tracks as beside the exe, in the menu: loading WAV files, skipping, a loop inside the
        /// file over its turns, and all of it again with every game sound stopped (the pause menu's way).</summary>
        IEnumerator Folder(string dir)
        {
            MusicTap.End();
            Destroy(MusicPlayer.Instance.gameObject);
            yield return null;
            foreach (var t in MusicTap.All) if (t != null) Destroy(t);
            yield return null;
            Environment.SetEnvironmentVariable("PSX_MUSIC_DIR", dir);
            csv.Length = csv.ToString().IndexOf('\n') + 1;
            MusicTap.Seconds = 200;       // several decks this time
            MusicTap.Begin();
            var go = new GameObject("~Music");
            DontDestroyOnLoad(go);
            go.AddComponent<MusicPlayer>();
            MusicPlayCheck.Say("--- the folder " + dir + ": " + MusicLibrary.All.Count + " tracks");
            float worst = 0f, e = Time.realtimeSinceStartup + 30f;
            yield return null;
            while (MusicPlayer.Playing == null && Time.realtimeSinceStartup < e) { yield return null; worst = Mathf.Max(worst, Time.unscaledDeltaTime); }
            MusicPlayCheck.Check(MusicPlayer.Playing != null, $"a track of the folder plays (longest frame while it loaded {worst * 1000f:0} ms)");
            yield return Secs(4f);
            for (int i = 0; i < 2; i++)
            {
                var was = MusicPlayer.Playing;
                MusicPlayer.Skip();
                yield return Until(() => MusicPlayer.Playing != was, 20f, $"{T:0.00} s  NEXT TRACK brings another");
                yield return Secs(4f);
                MusicPlayCheck.Say($"{T,7:0.00} s  {MusicPlayer.Describe()}");
            }
            if (MusicPlayer.Playing.loopEnd <= 0.0) { var was = MusicPlayer.Playing; MusicPlayer.Skip(); yield return Until(() => MusicPlayer.Playing != was, 20f, "the one with a loop inside"); }
            MusicPlayCheck.Say($"{T,7:0.00} s  its loop turns  {MusicPlayer.Describe()}");
            yield return Secs(26f);
            AudioListener.pause = true;
            MusicPlayCheck.Say($"{T,7:0.00} s  the listener stops  {MusicPlayer.Describe()}");
            yield return Secs(13f);
            AudioListener.pause = false;
            MusicPlayCheck.Say($"{T,7:0.00} s  and goes on  {MusicPlayer.Describe()}");
            yield return Secs(13f);
            AudioListener.pause = true;
            yield return Secs(2f);
            {
                var was = MusicPlayer.Playing;
                MusicPlayer.Skip();
                MusicPlayCheck.Say($"{T,7:0.00} s  NEXT TRACK while stopped");
                yield return Until(() => MusicPlayer.Playing != was, 20f, "NEXT TRACK while the game's sounds are stopped brings another");
                yield return Secs(4f);
                MusicPlayCheck.Say($"{T,7:0.00} s  {MusicPlayer.Describe()}");
            }
            AudioListener.pause = false;
            yield return Secs(3f);
            yield return Ears();
            MusicPrefs.On = false; yield return Secs(1.5f);
            MusicPlayCheck.Check(MusicPlayer.Playing == null, "SOUNDTRACK OFF: nothing is held or played");
            MusicPrefs.On = true;
            yield return Until(() => MusicPlayer.Playing != null, 20f, "SOUNDTRACK ON again");
            yield return Secs(2f);
            MusicPlayCheck.Check(MusicPlayer.WorstDrift == 0 && MusicPlayer.Relocks == 0, $"together at every look ({MusicPlayer.LockChecks} looks, worst {MusicPlayer.WorstDrift}, {MusicPlayer.Relocks} times put together again)");
            Save("folder");
            Environment.SetEnvironmentVariable("PSX_MUSIC_DIR", null);
        }

        /// <summary>Is the music still played when the scene's listener is gone? Read at the end of the chain.</summary>
        IEnumerator Ears()
        {
            var ear = FindAnyObjectByType<AudioListener>();
            if (ear == null) { MusicPlayCheck.Say("no listener in this scene"); yield break; }
            MusicTap.Through = true;
            yield return Secs(0.4f);
            float with = 0f, without = 0f, spare = 0f;
            yield return Peak(1f, v => with = v);
            MusicEar.Off = true; ear.enabled = false; yield return Secs(0.5f);
            yield return Peak(1f, v => without = v);
            MusicEar.Off = false; yield return Secs(0.5f);
            yield return Peak(1f, v => spare = v);
            ear.enabled = true; yield return Secs(0.3f);
            MusicTap.Through = false;
            MusicPlayCheck.Say($"at the end of the chain, peak x 10000: with the scene's listener {with * 10000f:0.000}, with none {without * 10000f:0.000}, with the spare one {spare * 10000f:0.000}");
            MusicPlayCheck.Check(with > 0f && spare > with * 0.2f, "with the scene's listener gone the music is still played");
        }

        static IEnumerator Peak(float secs, Action<float> got)
        {
            var b = new float[2048];
            float m = 0f, e = Time.realtimeSinceStartup + secs;
            while (Time.realtimeSinceStartup < e)
            {
                for (int c = 0; c < 2; c++) { AudioListener.GetOutputData(b, c); foreach (var v in b) m = Mathf.Max(m, Mathf.Abs(v)); }
                yield return null;
            }
            got(m);
        }

        IEnumerator Race()
        {
            MusicPlayCheck.PrimeRace();
            MusicPlayCheck.Say($"{T,7:0.00} s  the race's scene is asked for");
            SceneManager.LoadScene(TrackCatalog.SceneIndex(MusicPlayCheck.venue));
            yield return Until(() => MusicPlayer.Moment == MusicMoment.Loading, 120f, "the loading screen came");
            yield return Until(() => MusicPlayer.Moment == MusicMoment.Grid || MusicPlayer.Moment == MusicMoment.Countdown, 480f, "the loading screen lifted");
            Level("at the end of the loading screen", 0f);
            yield return Until(() => MusicPlayer.Moment == MusicMoment.Countdown, 60f, "the countdown runs");
            yield return Until(() => MusicPlayer.Moment == MusicMoment.Race, 60f, "GO");
            MusicCard.Show(MusicPlayer.Playing);
            yield return Secs(2f);
            Card("race");
            yield return Secs(3f);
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
            yield return Secs(2f);
            MusicCard.Show(MusicPlayer.Playing);
            yield return Secs(2f);
            Card("results");
            yield return Secs(5f);
            Level("results", 0f);
            Shot("results");
            RaceHandoff.ClearAll();
            MusicPlayCheck.Say($"{T,7:0.00} s  back to the menu");
            SceneManager.LoadScene(0);
            yield return Until(() => MusicPlayer.Moment == MusicMoment.Menu, 120f, "the menu again");
            yield return Secs(5f);
            Level("menu again", 0f);
        }

        /// <summary>The now-playing card: where it stands, and that it stands on nothing.</summary>
        void Card(string where)
        {
            bool up = MusicCard.Up(out var r);
            MusicPlayCheck.Say($"the card, {where}: " + (up ? $"{r.x:0},{r.y:0} {r.width:0}x{r.height:0} of {Screen.width}x{Screen.height}" : "stayed away (no free place)"));
            Shot(where);
        }

        void Shot(string name)
        {
            var cam = Camera.main;
            if (cam == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            int w = 1920, h = Mathf.Clamp(Mathf.RoundToInt(1920f * Screen.height / Mathf.Max(1, Screen.width)), 540, 1920);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var moved = new List<(Canvas c, Camera wc, float pd)>();
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
            {
                if (c == null || !c.isRootCanvas || !c.enabled || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                moved.Add((c, c.worldCamera, c.planeDistance));
                c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.05f;
            }
            Canvas.ForceUpdateCanvases();
            var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest();
            if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, req))
            {
                req.destination = rt;
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                RenderTexture.active = prev;
                File.WriteAllBytes(MusicPlayCheck.Out + "/" + SceneManager.GetActiveScene().name + "_" + name + ".jpg", tex.EncodeToJPG(90));
                Destroy(tex);
            }
            foreach (var m in moved) if (m.c != null) { m.c.renderMode = RenderMode.ScreenSpaceOverlay; m.c.worldCamera = m.wc; m.c.planeDistance = m.pd; }
            rt.Release();
            Destroy(rt);
        }
    }
}
