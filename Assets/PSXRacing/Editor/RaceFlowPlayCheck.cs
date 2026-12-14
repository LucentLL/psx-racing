using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing;
using PSXRacing.City;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// race-flow (2026-12-13): WHAT IS ON SCREEN WHEN, at a race's start and a
    /// tape's start, OLD (RaceFlow off) and NEW (tools\raceflow-play-check.ps1).
    ///
    ///   PSX_RF_PLAN=all   (default) four legs in one play session: the race
    ///                     with the old start, the race with the new start (then
    ///                     nine seconds of it are put on a tape), that tape with
    ///                     the new start, the same tape with the old start
    ///   PSX_RF_PLAN=old   the first leg alone;  =new  the other three
    ///   PSX_RF_VENUE      the venue's id (UptownLoop)
    ///
    /// Every leg is timed from its scene's first frame. A frame is saved at
    /// 0, 1, 2, 4, 8, 12, 16, 24, 32, 48 s and at each event (the loading
    /// screen lifts, the overview ends, the countdown starts to run, GO, a
    /// tape starts to play), with a line saying what the streaming code still
    /// had to build at that moment. A FRAME is the game camera rendered to a
    /// texture with every screen canvas put on that camera for the render (a
    /// batch-mode editor has no game view to capture): it shows the world, the
    /// HUD and RaceFlow's screens, but NOT anything drawn with IMGUI - the old
    /// start's white "LOADING COURSE n%" line is not in its frames. The report's SUMMARY lines carry the
    /// numbers the hand-back quotes: seconds the scene was in view with the
    /// world still building, tiles that arrived in view, when the countdown ran.
    /// Report: PSXRacing_raceflow_check_&lt;plan&gt;.txt; frames: RaceFlowShots\.
    /// </summary>
    public static class RaceFlowPlayCheck
    {
        internal static StringBuilder log;
        internal static int failures;
        internal static string plan, venueId;
        internal static int venue;
        static string Root => Directory.GetParent(Application.dataPath).FullName;
        internal static string ShotDir => Path.Combine(Root, "RaceFlowShots");
        internal static string TapeDir => Path.Combine(Root, "RaceFlowTapes");
        static string ReportPath => Path.Combine(Root, "PSXRacing_raceflow_check_" + plan + ".txt");

        internal static void Note(string s) { log.AppendLine("  " + s); Debug.Log("[RaceFlowCheck] " + s); }
        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            string l = (ok ? "  ok   " : "  FAIL ") + what + (got != null ? "  (got " + got + ")" : "");
            log.AppendLine(l);
            Debug.Log("[RaceFlowCheck]" + l);
        }

        public static void Run()
        {
            log = new StringBuilder();
            failures = 0;
            plan = (System.Environment.GetEnvironmentVariable("PSX_RF_PLAN") ?? "").ToLowerInvariant();
            // race: the new start's race leg alone. r2 (round 2, 12-13 evening): the flow as PC113 had it
            // (PSX_RACEFLOW2=0) then with round 2, both under the probe (RaceFlowProbe), then the first leg's
            // tape - recorded with the wait at its head - played with round 2
            if (plan != "old" && plan != "new" && plan != "race" && plan != "r2") plan = "all";
            if (plan == "r2")
            {
                RaceFlow.ProbeDir = Path.Combine(Root, "RaceFlowProbe");
                if (Directory.Exists(RaceFlow.ProbeDir)) Directory.Delete(RaceFlow.ProbeDir, true);
                Directory.CreateDirectory(RaceFlow.ProbeDir);
                RaceFlow.Round2 = false;
            }
            venueId = System.Environment.GetEnvironmentVariable("PSX_RF_VENUE");
            if (string.IsNullOrEmpty(venueId)) venueId = "UptownLoop";
            TitleScreen.Skip = true;
            if (File.Exists(ReportPath)) File.Delete(ReportPath);
            Directory.CreateDirectory(ShotDir);
            Directory.CreateDirectory(TapeDir);
            Tapes.DirOverride = TapeDir;
            log.AppendLine("race-flow play check, plan " + plan + ", venue " + venueId + ", " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            if (!TrackCatalog.TryIndexOf(venueId, out venue)) { Check(false, "the venue " + venueId + " exists"); Finish(); return; }
            // A sandbox whose scene list is the repo's short one (a city-scenes-only build leaves the list
            // alone): the venue's scene, built on disk, joins this sandbox's list so play mode can load it.
            string scenePath = TrackCatalog.ScenePathOf(TrackCatalog.SceneIdOf(venue));
            if (TrackCatalog.SceneIndex(venue) < 0 && File.Exists(scenePath))
            {
                var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes) { new EditorBuildSettingsScene(scenePath, true) };
                EditorBuildSettings.scenes = list.ToArray();
                log.AppendLine("  (added " + scenePath + " to this sandbox's scene list)");
            }
            var scenes = EditorBuildSettings.scenes;
            int s = TrackCatalog.SceneIndex(venue);
            if (s < 0 || s >= scenes.Length || !File.Exists(scenes[s].path)) { Check(false, "the venue " + venueId + " is built in this sandbox", scenePath); Finish(); return; }

            LifeSimManager.UseScratchSave("raceflowcheck");
            LifeSimManager.StartNewGame("FLOW", 25, LifeRules.DefaultJobIndex);
            LifeRules.SeedFallbackCar(LifeSimManager.State);
            LifeSimManager.Save();

            EditorSceneManager.OpenScene(scenes[s].path);
            PrimeRace();
            SetFlow(plan == "new" || plan == "race" || plan == "r2");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        /// <summary>The new start on or off, as the LAB row and the tools' switch would set it.</summary>
        internal static void SetFlow(bool on) => RaceFlow.ForTools = on;   // (not RaceFlow.On: the LAB writes its row back at every load)

        /// <summary>A booked race's handoff, RacePlayCheck's way: the player's car and three rivals, morning.</summary>
        internal static void PrimeRace()
        {
            RaceHandoff.ClearAll();
            RaceHandoff.ClearResult();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = venue;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Morning;
            RaceHandoff.CalendarDay = LifeRules.NewGameDay;
            RaceHandoff.TrafficLevel = TrafficLevels.Medium;
            var cars = CarCatalog.All;
            int b = Mathf.Clamp(20, 0, cars.Count - 5);
            RaceHandoff.CarSpecId = cars[b].id;
            RaceHandoff.OpponentSpecIds = cars[b + 1].id + ";" + cars[b + 2].id + ";" + cars[b + 3].id;
            RaceHandoff.OpponentSkills = "1.0;0.95;0.9";
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            var go = new GameObject("RaceFlowCheckRunner");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<RaceFlowCheckRunner>();
        }

        /// <summary>The report so far, on disk: a leg that outlives the job's time limit keeps the legs before it.</summary>
        internal static void Flush() => File.WriteAllText(ReportPath, log.ToString() + "(still running)\n");

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "RACE-FLOW CHECK OK" : "RACE-FLOW CHECK FAILED (" + failures + ")");
            File.WriteAllText(ReportPath, log.ToString());
            Tapes.DirOverride = null;
            RaceFlow.ForTools = null;
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }

    public sealed class RaceFlowCheckRunner : MonoBehaviour
    {
        static readonly float[] Marks = { 0f, 1f, 2f, 4f, 8f, 12f, 16f, 24f, 32f, 48f, 64f, 96f, 128f, 192f, 256f, 384f };

        string leg;
        bool tapeLeg, flowOn;
        float t0;
        int mark, pendingShots;
        Tapes.Header tape;

        // what the leg saw
        float revealAt, overviewEndAt, countdownAt, goAt, playingAt, viewBuildS;
        int tilesAtReveal, tilesArrived, lastTiles, pendingAtReveal, worstPendingInView;
        bool wasCovering, sawLoadCanvas, sawGridCanvas, hudBack = true;
        int canvasesBefore = -1;
        ChaseCamera.View viewBefore;

        IEnumerator Start()
        {
            string plan = RaceFlowPlayCheck.plan;
            bool old = plan == "old";
            if (plan == "race") { yield return RunLeg("race_new", false, true, saveTape: false); RaceFlowPlayCheck.Finish(); yield break; }
            if (plan == "r2")
            {
                yield return RunLeg("race_r1", false, true, saveTape: true);
                var oldTape = tape;
                RaceFlowPlayCheck.PrimeRace();
                RaceFlow.Round2 = true;
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
                yield return null;
                yield return RunLeg("race_r2", false, true, saveTape: false);
                tape = oldTape;
                if (tape == null) RaceFlowPlayCheck.Check(false, "a tape with the wait at its head to play");
                else { RaceFlow.ProbeDir = null; yield return LoadTape(); yield return RunLeg("tape_r2", true, true, false); }
                RaceFlow.ProbeDir = null;
                RaceFlowPlayCheck.Finish();
                yield break;
            }
            if (plan != "new") yield return RunLeg("race_old", false, false, saveTape: false);
            if (plan == "all")
            {
                // the same race again, the new start: the scene reloaded off the same handoff (RESTART RACE's way)
                RaceFlowPlayCheck.PrimeRace();
                RaceFlowPlayCheck.SetFlow(true);
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
                yield return null;
            }
            if (!old) yield return RunLeg("race_new", false, true, saveTape: true);
            if (!old)
            {
                if (tape == null) RaceFlowPlayCheck.Check(false, "a tape of the race to play");
                else
                {
                    RaceFlowPlayCheck.SetFlow(true);
                    yield return LoadTape();
                    yield return RunLeg("tape_new", true, true, false);
                    RaceFlowPlayCheck.SetFlow(false);
                    yield return LoadTape();
                    yield return RunLeg("tape_old", true, false, false);
                }
            }
            RaceFlowPlayCheck.Finish();
        }

        IEnumerator LoadTape()
        {
            RaceFlowPlayCheck.Check(TapePlayback.Play(tape, out string why), "the tape goes in the VCR", why);
            yield return null;   // the scene loads at the end of this frame
        }

        float T => Time.realtimeSinceStartup - t0;

        IEnumerator RunLeg(string name, bool isTape, bool flow, bool saveTape)
        {
            leg = name; tapeLeg = isTape; flowOn = flow;
            t0 = Time.realtimeSinceStartup;
            mark = 0;
            revealAt = overviewEndAt = countdownAt = goAt = playingAt = -1f;
            viewBuildS = 0f; tilesArrived = 0; lastTiles = -1; worstPendingInView = 0; pendingAtReveal = -1; tilesAtReveal = -1;
            wasCovering = false; sawLoadCanvas = sawGridCanvas = false; hudBack = true; canvasesBefore = -1;
            RaceFlowPlayCheck.log.AppendLine(name + (flow ? "  (NEW: RaceFlow on)" : "  (OLD: RaceFlow off)") + ":");
            viewBefore = ChaseCamera.Current;

            float endAt = -1f;
            Phase last = Phase.None;
            while (true)
            {
                var rm = RaceManager.Instance;
                var w = CityWorld.Active;
                float t = T;
                bool covering = RaceFlow.Covering;
                var flowNow = RaceFlow.Active;
                if (GameObject.Find("RaceFlowLoad") != null) sawLoadCanvas = true;
                if (GameObject.Find("RaceFlowGrid") != null) sawGridCanvas = true;
                int pend = RaceFlow.WorldLoad.Pending(w);
                int tiles = w != null ? w.LiveTiles : 0;
                bool held = RaceManager.HoldCountdown != null && RaceManager.HoldCountdown();

                // the scene in view: not under the loading screen
                if (!covering)
                {
                    if (revealAt < 0f) { revealAt = t; tilesAtReveal = tiles; pendingAtReveal = pend; if (flow) Shot("reveal"); }
                    bool before = isTape ? playingAt < 0f : goAt < 0f;
                    if (before && pend > 0) { viewBuildS += Time.unscaledDeltaTime; if (pend > worstPendingInView) worstPendingInView = pend; }
                    if (lastTiles >= 0 && tiles > lastTiles && before) tilesArrived += tiles - lastTiles;
                }
                lastTiles = tiles;

                Phase ph = covering ? Phase.Loading : flowNow != null && flowNow.Now == RaceFlow.Phase.Overview ? Phase.Overview : Phase.Scene;
                if (ph != last)
                {
                    if (last == Phase.Overview) { overviewEndAt = t; Shot("overview_end"); }
                    if (ph == Phase.Overview && canvasesBefore < 0) { /* the HUD is hidden now */ }
                    last = ph;
                }
                if (ph == Phase.Overview && flowNow != null && t - revealAt > 1.2f && t - revealAt < 1.4f && mid == 0) { mid = 1; Shot("overview_front"); }
                if (ph == Phase.Overview && flowNow != null && t - revealAt > 3.6f && mid == 1) { mid = 2; Shot("overview_rear"); }

                if (rm != null && !isTape)
                {
                    if (countdownAt < 0f && !held && rm.State == RaceManager.RaceState.Countdown && rm.CountdownRemaining < 3.95f) { countdownAt = t; Shot("countdown"); }
                    if (goAt < 0f && rm.State == RaceManager.RaceState.Racing) { goAt = t; Shot("go"); endAt = t + (saveTape ? 9f : 3f); if (countdownAt < 0f) countdownAt = t; }
                }
                if (isTape && playingAt < 0f && RaceReplay.Playing) { playingAt = t; Shot("playing"); endAt = t + 5f; }

                if (mark < Marks.Length && t >= Marks[mark])
                {
                    string state = covering ? "LOADING SCREEN" : ph == Phase.Overview ? "GRID OVERVIEW" :
                                   isTape ? (RaceReplay.Playing ? "TAPE PLAYING" : "cars parked, tape not started") :
                                   rm == null ? "no race" : rm.State == RaceManager.RaceState.Racing ? "RACING" :
                                   held ? "cars on the grid, countdown HELD" : "COUNTDOWN " + rm.CountdownRemaining.ToString("0.0");
                    if (mark % 3 == 0) RaceFlowPlayCheck.Flush();
                    RaceFlowPlayCheck.Note($"t {Marks[mark],4:0} s: {state}; world: {(w == null ? "no city" : $"{tiles} tiles live, course {RaceFlow.WorldLoad.CourseDone(w)}/{RaceFlow.WorldLoad.CourseTotal(w)}, {pend} still to build, {RaceFlow.WorldLoad.Fading} fading, far buildings {(RaceFlow.WorldLoad.FarBusy(w) ? "arriving" : "idle")}")}");
                    Shot("t" + Marks[mark].ToString("00"));
                    mark++;
                }
                if (endAt > 0f && t >= endAt) break;
                if (t > 480f) { RaceFlowPlayCheck.Check(false, name + " reached its end inside 480 s"); break; }
                yield return null;
            }
            while (pendingShots > 0) yield return null;

            // ---- the leg's summary and its checks ----
            var world = CityWorld.Active;
            string sum = isTape
                ? $"SUMMARY {name}: tape playing at {playingAt:0.0} s; scene first in view at {revealAt:0.0} s with {pendingAtReveal} still to build; in view while building {viewBuildS:0.0} s (worst {worstPendingInView}); tiles that arrived in view before it played {tilesArrived}"
                : $"SUMMARY {name}: scene first in view at {revealAt:0.0} s with {pendingAtReveal} still to build; in view while building {viewBuildS:0.0} s (worst {worstPendingInView} pending); tiles that arrived in view before GO {tilesArrived}; overview {(overviewEndAt >= 0f ? (overviewEndAt - revealAt).ToString("0.0") + " s" : "none")}; countdown runs from {countdownAt:0.0} s; GO at {goAt:0.0} s";
            RaceFlowPlayCheck.Note(sum);
            if (flow)
            {
                RaceFlowPlayCheck.Check(sawLoadCanvas, name + ": the loading screen was up");
                RaceFlowPlayCheck.Check(revealAt > 0f && pendingAtReveal == 0, name + ": the scene came into view with nothing left to build round the cars", pendingAtReveal + " pending at " + revealAt.ToString("0.0") + " s");
                RaceFlowPlayCheck.Check(tilesArrived == 0 && viewBuildS < 0.25f, name + ": nothing was built in view before the start", tilesArrived + " tiles, " + viewBuildS.ToString("0.00") + " s");
                RaceFlowPlayCheck.Check(!RaceFlow.EndReason.StartsWith("TIMEOUT"), name + ": the load ended loaded, not on its timeout", RaceFlow.EndReason + ", " + RaceFlow.LoadSeconds.ToString("0.0") + " s");
                if (!isTape)
                {
                    RaceFlowPlayCheck.Check(sawGridCanvas && overviewEndAt > revealAt, name + ": the overview of the grid ran", (overviewEndAt - revealAt).ToString("0.0") + " s");
                    RaceFlowPlayCheck.Check(RaceFlow.Probing || Mathf.Abs(overviewEndAt - revealAt - RaceFlow.OverviewSeconds) < 0.6f, name + ": for its five seconds (nobody pressed a button)", (overviewEndAt - revealAt).ToString("0.00"));
                    RaceFlowPlayCheck.Check(countdownAt >= overviewEndAt - 0.05f, name + ": the countdown ran only after the overview", countdownAt.ToString("0.0") + " vs " + overviewEndAt.ToString("0.0"));
                    RaceFlowPlayCheck.Check(goAt > countdownAt && goAt - overviewEndAt > 2.5f && goAt - overviewEndAt < 3.6f, name + ": GO three seconds after the racing camera", (goAt - overviewEndAt).ToString("0.0") + " s");
                    RaceFlowPlayCheck.Check(ChaseCamera.Current == viewBefore, name + ": the player's camera view is back", ChaseCamera.Current);
                    RaceFlowPlayCheck.Check(RaceFlow.Active == null && GameObject.Find("RaceFlowGrid") == null && GameObject.Find("RaceFlowLoad") == null, name + ": the flow has cleared itself away");
                    int hiddenLeft = 0;
                    foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
                        if (c != null && c.isRootCanvas && !c.enabled && c.renderMode != RenderMode.WorldSpace && c.gameObject.name != "PauseCanvas") hiddenLeft++;
                    RaceFlowPlayCheck.Note(name + ": root screen canvases left disabled after the overview: " + hiddenLeft + " (the HUD's own choices; the flow re-enables every one it hid)");
                }
                else RaceFlowPlayCheck.Check(playingAt >= revealAt - 0.2f, name + ": the tape was playing when the screen lifted", "playing " + playingAt.ToString("0.0") + ", in view " + revealAt.ToString("0.0"));
            }
            else if (!isTape) RaceFlowPlayCheck.Check(goAt > 0f, name + ": the old start still reaches GO", goAt.ToString("0.0"));
            else RaceFlowPlayCheck.Check(playingAt > 0f, name + ": the old tape start still plays", playingAt.ToString("0.0"));

            // ---- round 2: what was heard behind the screen, the trees at the lift, the replay's head ----
            if (flow && !isTape)
            {
                var rp2 = RaceReplay.Instance;
                float firstMove = -1f;
                if (rp2 != null && rp2.TrackCount > 0)
                {
                    var all = new List<List<RaceReplay.Frame>>();
                    for (int i = 0; i < rp2.TrackCount; i++) all.Add(new List<RaceReplay.Frame>(rp2.TrackFrames(i)));
                    int k = RaceReplay.FirstMovement(all);
                    if (k >= 0 && k < rp2.SampleTimes.Count) firstMove = rp2.SampleTimes[k];
                }
                bool r2 = RaceFlow.Round2;
                RaceFlowPlayCheck.Note($"ROUND2 {name} ({(r2 ? "round 2 ON" : "round 2 OFF = PC113")}): master level behind the loading screen at most {RaceFlow.SoundMaxWhileUp:0.000}, {RaceFlow.SourcesBehind} sources playing behind it; " +
                                       $"{RaceFlow.TreesAtLift} tiles' trees still cards at the lift; the replay's first car moves {firstMove:0.0} s into the recording ({RaceReplay.WaitSamplesSkipped} samples of the wait not kept)");
                if (r2)
                {
                    RaceFlowPlayCheck.Check(RaceFlow.SoundMaxWhileUp <= 0.001f, name + ": nothing of the scene was heard behind the loading screen (master level 0)", RaceFlow.SoundMaxWhileUp.ToString("0.000"));
                    RaceFlowPlayCheck.Check(MasterOut.Level > 0.5f * AudioPrefs.Master, name + ": the sound is back after the lift", MasterOut.Level.ToString("0.00"));
                    RaceFlowPlayCheck.Check(RaceFlow.TreesAtLift == 0, name + ": no tile's trees were still cards when the screen lifted", RaceFlow.TreesAtLift);
                    RaceFlowPlayCheck.Check(firstMove >= 2.4f && firstMove <= 4.6f, name + ": the replay opens on the countdown (its first car moves about 3 s in, on GO)", firstMove.ToString("0.0") + " s");
                }
            }
            if (isTape && flow && RaceFlow.Round2)
            {
                var rp3 = RaceReplay.Instance;
                float firstMove = -1f;
                if (rp3 != null && rp3.TrackCount > 0)
                {
                    var all = new List<List<RaceReplay.Frame>>();
                    for (int i = 0; i < rp3.TrackCount; i++) all.Add(new List<RaceReplay.Frame>(rp3.TrackFrames(i)));
                    int k = RaceReplay.FirstMovement(all);
                    if (k >= 0 && k < rp3.SampleTimes.Count) firstMove = rp3.SampleTimes[k] - rp3.SampleTimes[0];
                }
                RaceFlowPlayCheck.Check(firstMove >= 2.4f && firstMove <= 3.6f, name + ": a tape recorded with the wait at its head opens on its countdown (first movement 3 s in)", firstMove.ToString("0.0") + " s");
            }

            if (saveTape)
            {
                var rm = RaceManager.Instance;
                var rp = RaceReplay.Instance;
                if (rm != null && rp != null)
                {
                    typeof(RaceReplay).GetField("recording", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(rp, false);
                    tape = Tapes.SaveFromReplay(rp, rm, out string why);
                    RaceFlowPlayCheck.Check(tape != null, "the first seconds of the race are on a tape", why);
                }
            }
            mid = 0;
            RaceFlowPlayCheck.Flush();
        }

        enum Phase { None, Loading, Overview, Scene }
        int mid;

        /// <summary>The frame, now: the game camera into a texture, every enabled screen canvas put on
        /// that camera for the render and put back (WaitForEndOfFrame never comes in a batch-mode editor).</summary>
        void Shot(string tag)
        {
            string name = leg + "_" + tag;
            float t = T;
            var cam = Camera.main;
            if (cam == null) { RaceFlowPlayCheck.Note("no camera for " + name); return; }
            int sw = Mathf.Max(320, Screen.width), sh = Mathf.Max(180, Screen.height);
            int w = 1280, h = Mathf.Clamp(Mathf.RoundToInt(1280f * sh / sw), 360, 1280);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            var moved = new List<(Canvas c, Camera wc, float pd)>();
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
            {
                if (c == null || !c.isRootCanvas || !c.enabled || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                moved.Add((c, c.worldCamera, c.planeDistance));
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = cam;
                c.planeDistance = cam.nearClipPlane + 0.05f;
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
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(RaceFlowPlayCheck.ShotDir, name + ".jpg"), tex.EncodeToJPG(88));
                RaceFlowPlayCheck.Note($"shot {name}.jpg at {t:0.00} s ({w}x{h}, screen {Screen.width}x{Screen.height}, {moved.Count} screen canvases)");
                Destroy(tex);
            }
            else RaceFlowPlayCheck.Note("no render request on this camera for " + name);
            foreach (var m in moved)
            {
                if (m.c == null) continue;
                m.c.renderMode = RenderMode.ScreenSpaceOverlay;
                m.c.worldCamera = m.wc;
                m.c.planeDistance = m.pd;
            }
            Canvas.ForceUpdateCanvases();
            rt.Release();
            Destroy(rt);
        }
    }
}
