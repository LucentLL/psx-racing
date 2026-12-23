using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing.LifeSim;
using Debug = UnityEngine.Debug;

namespace PSXRacing
{
    /// <summary>
    /// THE SOUNDTRACK IN THE RUNNING GAME, WITHOUT A SPEAKER: the life menu > the loading screen > the grid >
    /// countdown > race > a pause > the flag > the results > the menu again, then a folder of tracks. Every buffer
    /// the mixer takes from the two layers is recorded with the sound card's clock and the wall clock, so the
    /// recording shows what a person would have heard: the layers' places against each other to the sample, any
    /// hole over a scene load (the mixer standing still) and the levels.
    /// tools/music/read_capture.py makes the WAV, the picture and the numbers of it.
    ///
    /// In the built game: PSXRacing.exe -batchmode -psx-music-check OUTFOLDER [-psx-music-venues A;B] [-psx-music-folder TRACKS].
    /// With -psx-music-clock nothing is recorded, only how long the music stood still is measured. The recorder is a
    /// filter written in C# (OnAudioFilterRead), and from the first call of one such filter on, a clean-up of the
    /// game's memory (GC) stops the sound card's mixer thread for as long as it takes - also when the filter is
    /// switched off or gone again. Measured apart on 12-22: 0.42 to 0.54 s clean-ups, the mixer went on through all
    /// of them before the first C# filter and through none after it. AudioToneChain on the scene's listener is one:
    /// that is the hole of 1.0 s in PC137's Uptown load. Without any C# filter the music would play on.
    /// In the editor: Editor/MusicPlayCheck.cs. INERT without the argument, and in any run that is not muted (MasterOut).
    /// </summary>
    public sealed partial class MusicRun : MonoBehaviour
    {
        public static string Out, TracksDir;
        public static readonly List<int> venues = new List<int>();
        static readonly StringBuilder log = new StringBuilder();
        static int venue, failures;

        public static void Say(string s) { log.AppendLine(s); Debug.Log("[MusicCheck] " + s); File.WriteAllText(Out + "/report.txt", log.ToString()); }
        public static void Check(bool ok, string what) { if (!ok) failures++; Say((ok ? "ok    " : "FAIL  ") + what); }

        static string Arg(string name)
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < a.Length; i++) if (a[i] == name) return a[i + 1];
            return null;
        }

#if UNITY_STANDALONE && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            string o = Arg("-psx-music-check");
            if (string.IsNullOrEmpty(o) || !MasterOut.Muted) return;
            TitleScreen.Skip = true;
            LifeSimManager.UseScratchSave("musiccheck");
            if (Prepare(o, Arg("-psx-music-venues"), Arg("-psx-music-folder"))) Begin(true);
            else Quit(1);
        }
#endif

        /// <summary>The folder of the recording, the races, the folder of tracks (each may be null).</summary>
        public static bool Prepare(string to, string races, string tracks)
        {
            Out = to; TracksDir = tracks;
            log.Clear(); failures = 0; venues.Clear();
            Directory.CreateDirectory(Out);
            if (string.IsNullOrEmpty(races)) races = "LangstonBridge";
            foreach (var one in races.Split(';'))
            {
                if (!TrackCatalog.TryIndexOf(one, out int v) || TrackCatalog.SceneIndex(v) < 0) { Check(false, "the venue " + one + " is here"); return false; }
                venues.Add(v);
            }
            RaceFlow.ForTools = true;
            MusicCard.ForTools = true;
            Say("music check, race at " + races + ", " + (Application.isEditor ? "editor" : "built game " + Application.version) + ", " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            return true;
        }

        /// <summary>A new game for the check, always under its own save key: the player's career is never read or written.</summary>
        public static void Career()
        {
            LifeSimManager.UseScratchSave("musiccheck");
            LifeSimManager.StartNewGame("MUSIC", 25, LifeRules.DefaultJobIndex);
            LifeRules.SeedFallbackCar(LifeSimManager.State);
            LifeSimManager.Save();
        }

        static bool fresh;

        /// <summary>From here on every source the player makes is recorded.</summary>
        public static void Begin(bool newCareer)
        {
            fresh = newCareer;
            clockOnly = Array.IndexOf(System.Environment.GetCommandLineArgs(), "-psx-music-clock") >= 0;
            if (clockOnly) TracksDir = null;
            else { MusicTap.Seconds = 900; MusicTap.Begin(); }
            var go = new GameObject("MusicCheckRunner");
            DontDestroyOnLoad(go);
            go.AddComponent<MusicRun>();
        }

        static void Quit(int code)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(code);
#else
            Application.Quit(code);
#endif
        }

        static void PrimeRace()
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

        readonly StringBuilder csv = new StringBuilder("t,moment,ambVol,topVol,ambAt,topAt,drums,dtMs,scene\n");
        MusicMoment was = (MusicMoment)(-1);
        readonly List<string> order = new List<string>();

        static bool clockOnly;
        static double T => clockOnly ? Time.realtimeSinceStartupAsDouble : MusicTap.Now;

        // how long the music stood still: its place in the file against the wall clock, from look to look
        double seenAt; int seenPos; MusicTrack seen; double stood, stoodMost;
        void Stood()
        {
            MusicPlayer.Read(out _, out _, out int pos, out _);
            double at = Time.realtimeSinceStartupAsDouble;
            var tr = MusicPlayer.Playing; var clip = MusicPlayer.Clip;
            if (tr != null && tr == seen && clip != null)
            {
                double loop = clip.length, went = (pos - seenPos) / (double)clip.frequency, real = at - seenAt;
                went += System.Math.Round((real - went) / loop) * loop;     // (a long frame may hold whole loops)
                double held = real - went;
                stood += held;                                              // the places come in buffers: the sum is what counts
                if (held > 0.085) { stoodMost = System.Math.Max(stoodMost, held); Say($"{T,7:0.00} s  the music stood still for about {held * 1000:0} ms, {MusicPlayer.Moment}, {SceneManager.GetActiveScene().name}, a frame of {real * 1000:0} ms"); }
            }
            seen = tr; seenPos = pos; seenAt = at;
        }

        // somebody listens in every frame, and only one (counted, not heard: nothing goes to a speaker for it)
        int deaf, two, frames, spareFrames;
        void Listeners()
        {
            int n = 0; bool spare = false;
            foreach (var l in FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude))
                if (l.isActiveAndEnabled) { n++; spare |= l.gameObject.name == "Spare listener"; }
            frames++;
            if (n == 0) { deaf++; if (deaf < 6) Say($"{T,7:0.00} s  nobody listens, {SceneManager.GetActiveScene().name}"); }
            if (n > 1) { two++; if (two < 6) Say($"{T,7:0.00} s  {n} listeners, {SceneManager.GetActiveScene().name}"); }
            if (spare) spareFrames++;
        }

        void LateUpdate()
        {
            Listeners();
            Stood();
            MusicPlayer.Read(out float a, out float t, out int aa, out int ta);
            var m = MusicPlayer.Moment;
            csv.Append(T.ToString("0.0000")).Append(',').Append(m).Append(',').Append(a.ToString("0.00000")).Append(',').Append(t.ToString("0.00000")).Append(',')
               .Append(aa).Append(',').Append(ta).Append(',').Append(MusicPlayer.Drums.ToString("0.000")).Append(',')
               .Append((Time.unscaledDeltaTime * 1000f).ToString("0.0")).Append(',').Append(SceneManager.GetActiveScene().name).Append('\n');
            if (m == was) return;
            was = m;
            order.Add(m.ToString());
            Say($"{T,7:0.00} s  {MusicPlayer.Describe()}");
        }

        IEnumerator Until(Func<bool> f, float most, string what)
        {
            float e = Time.realtimeSinceStartup + most;
            while (!f() && Time.realtimeSinceStartup < e) yield return null;
            Check(f(), what);
        }

        static IEnumerator Secs(float s) { float e = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < e) yield return null; }

        /// <summary>The level the moment asks for is reached.</summary>
        static void Level(string where, float drums, float least = 0f) =>
            Check(Mathf.Abs(MusicPlayer.Drums - drums) < 0.02f && MusicPlayer.Playing != null, where + ": drums at " + drums.ToString("0") + " (" + MusicPlayer.Describe() + ")");

        IEnumerator Start()
        {
            Check(MasterOut.Muted && AudioListener.volume == 0f, "the run is silent (muted " + MasterOut.Muted + ", listener " + AudioListener.volume + ")");
            if (fresh)
            {
                for (int i = 0; i < 30; i++) yield return null;
                Career();
                SceneManager.LoadScene(0);
                yield return null;
            }
            yield return Until(() => MusicPlayer.Playing != null, 60f, "a track plays in the menu");
            yield return Secs(2.5f);
            Card("menu");
            yield return Secs(4f);
            Check(MusicPlayer.Moment == MusicMoment.Menu, "the life menu is the menu");
            Level("menu", 0f);

            foreach (var v in venues)
            {
                venue = v;
                yield return Race();
            }

            Say("moments in order: " + string.Join(" > ", order));
            Check(MusicPlayer.LockChecks > 20 && MusicPlayer.WorstDrift == 0 && MusicPlayer.Relocks == 0,
                $"the layers were together at every look ({MusicPlayer.LockChecks} looks, worst {MusicPlayer.WorstDrift} samples, put together again {MusicPlayer.Relocks} times)");
            Say($"the music stood still for {stood * 1000:0} ms in all, {stoodMost * 1000:0} ms at most at once{(clockOnly ? "" : " (with the recorder in the path)")}");
            Save("");
            if (!string.IsNullOrEmpty(TracksDir)) yield return Folder(TracksDir);
            Check(deaf == 0 && two == 0, $"exactly one listener in every frame ({frames} frames, {deaf} with none, {two} with two; the spare one stood in for {spareFrames})");
            MusicTap.End();
            MusicCard.ForTools = null;
            RaceFlow.ForTools = null;
            Say(failures == 0 ? "MUSIC CHECK OK" : "MUSIC CHECK FAILED (" + failures + ")");
            Quit(failures == 0 ? 0 : 1);
        }

        /// <summary>The recording so far, into Out/<paramref name="sub"/>.</summary>
        void Save(string sub)
        {
            string to = Path.Combine(Out, sub);
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(to, "tap*")) File.Delete(f);
            File.WriteAllText(to + "/volumes.csv", csv.ToString());
            int n = 0;
            foreach (var tap in MusicTap.All)
            {
                if (tap == null || tap.blocks == 0) continue;
                tap.Worst(out double hole, out double late);
                Say($"{tap.name}: {tap.blocks} buffers, longest step of the mixer's clock {hole * 1000:0.0} ms, longest wait between two buffers {late * 1000:0} ms");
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
            Say("--- the folder " + dir + ": " + MusicLibrary.All.Count + " tracks");
            float worst = 0f, e = Time.realtimeSinceStartup + 30f;
            yield return null;
            while (MusicPlayer.Playing == null && Time.realtimeSinceStartup < e) { yield return null; worst = Mathf.Max(worst, Time.unscaledDeltaTime); }
            Check(MusicPlayer.Playing != null, $"a track of the folder plays (longest frame while it loaded {worst * 1000f:0} ms)");
            yield return Secs(4f);
            for (int i = 0; i < 2; i++)
            {
                var was = MusicPlayer.Playing;
                MusicPlayer.Skip();
                yield return Until(() => MusicPlayer.Playing != was, 20f, $"{T:0.00} s  NEXT TRACK brings another");
                yield return Secs(4f);
                Say($"{T,7:0.00} s  {MusicPlayer.Describe()}");
            }
            if (MusicPlayer.Playing.loopEnd <= 0.0) { var was = MusicPlayer.Playing; MusicPlayer.Skip(); yield return Until(() => MusicPlayer.Playing != was, 20f, "the one with a loop inside"); }
            Say($"{T,7:0.00} s  its loop turns  {MusicPlayer.Describe()}");
            yield return Secs(26f);
            AudioListener.pause = true;
            Say($"{T,7:0.00} s  the listener stops  {MusicPlayer.Describe()}");
            yield return Secs(13f);
            AudioListener.pause = false;
            Say($"{T,7:0.00} s  and goes on  {MusicPlayer.Describe()}");
            yield return Secs(13f);
            AudioListener.pause = true;
            yield return Secs(2f);
            {
                var was = MusicPlayer.Playing;
                MusicPlayer.Skip();
                Say($"{T,7:0.00} s  NEXT TRACK while stopped");
                yield return Until(() => MusicPlayer.Playing != was, 20f, "NEXT TRACK while the game's sounds are stopped brings another");
                yield return Secs(4f);
                Say($"{T,7:0.00} s  {MusicPlayer.Describe()}");
            }
            AudioListener.pause = false;
            yield return Secs(3f);
            MusicPrefs.On = false; yield return Secs(1.5f);
            Check(MusicPlayer.Playing == null, "SOUNDTRACK OFF: nothing is held or played");
            MusicPrefs.On = true;
            yield return Until(() => MusicPlayer.Playing != null, 20f, "SOUNDTRACK ON again");
            yield return Secs(2f);
            Check(MusicPlayer.WorstDrift == 0 && MusicPlayer.Relocks == 0, $"together at every look ({MusicPlayer.LockChecks} looks, worst {MusicPlayer.WorstDrift}, {MusicPlayer.Relocks} times put together again)");
            Save("folder");
            Environment.SetEnvironmentVariable("PSX_MUSIC_DIR", null);
        }

        IEnumerator Race()
        {
            PrimeRace();
            Say($"{T,7:0.00} s  the race's scene is asked for");
            SceneManager.LoadScene(TrackCatalog.SceneIndex(venue));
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
                Check(MusicPlayer.Moment == MusicMoment.Paused && AudioListener.pause, "the pause menu stops the game's own sounds and is seen by the music");
                Level("pause", 0f);
                foreach (var z in new[] { new Vector2Int(3840, 2160), new Vector2Int(1920, 1080), new Vector2Int(2400, 1080) })
                {
                    foreach (var sp in FindObjectsByType<SettingsPanel>(FindObjectsInactive.Exclude)) if (sp.IsOpen) sp.Close();
                    MenuKit.ScreenSizeOverride = z;     // (a page is laid out for the size it opens at)
                    pm.OpenSettings(SettingsTab.Audio);
                    yield return null; yield return null;
                    Shot("audio_" + z.x + "x" + z.y, z.x, z.y);
                }
                MenuKit.ScreenSizeOverride = Vector2.zero;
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
            Say($"{T,7:0.00} s  back to the menu");
            SceneManager.LoadScene(0);
            yield return Until(() => MusicPlayer.Moment == MusicMoment.Menu, 120f, "the menu again");
            yield return Secs(5f);
            Level("menu again", 0f);
        }

        /// <summary>The now-playing card: where it stands, and that it stands on nothing.</summary>
        void Card(string where)
        {
            bool up = MusicCard.Up(out var r);
            Say($"the card, {where}: " + (up ? $"{r.x:0},{r.y:0} {r.width:0}x{r.height:0} of {Screen.width}x{Screen.height}" : "stayed away (no free place)"));
            Shot(where);
        }

        void Shot(string name, int w = 1920, int h = 0)
        {
            var cam = Camera.main;
            if (cam == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            if (h == 0) h = Mathf.Clamp(Mathf.RoundToInt(1920f * Screen.height / Mathf.Max(1, Screen.width)), 540, 1920);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var target = cam.targetTexture;
            cam.targetTexture = rt;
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
                File.WriteAllBytes(Out + "/" + SceneManager.GetActiveScene().name + "_" + name + ".jpg", tex.EncodeToJPG(90));
                Destroy(tex);
            }
            cam.targetTexture = target;
            foreach (var m in moved) if (m.c != null) { m.c.renderMode = RenderMode.ScreenSpaceOverlay; m.c.worldCamera = m.wc; m.c.planeDistance = m.pd; }
            rt.Release();
            Destroy(rt);
        }
    }
}
