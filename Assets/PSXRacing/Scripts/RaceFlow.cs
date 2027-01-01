using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// THE RACE'S OPENING (owner, 2026-12-13: "I don't like that races show the
    /// cars on road while city is still loading. There should be a loading
    /// screen until all things are loaded. Then overview of cars, then racing
    /// camera view. This issue carries over into replays where cars just sit
    /// still until world loads, then countdown, then race start.").
    ///
    /// BEFORE (LAB row OLD): the scene opens on the chase camera behind the
    /// player's car on the grid with the HUD up; a city course builds round
    /// the cars in view under a white "LOADING COURSE n%" line while the
    /// countdown is held (CityWorld.PreloadCourse + CheckpointRace's fields);
    /// when the hold lets go the ring's off-course tiles, the trees' frames and
    /// the far buildings are still arriving through the 3-2-1. A tape (the VCR)
    /// waits on the same hold with its cars parked on the half-built road.
    ///
    /// NOW (LAB row NEW, the default):
    ///   1 LOADING  a plain screen in the menu's look (the venue's name, a bar
    ///              and a line that say what is being built, from the streaming
    ///              code's own counts) covers the scene from its first frame.
    ///              LOADED is read, never timed: the holds already on the
    ///              countdown are off (the course's tiles, the rivals' route
    ///              fields) AND the city's own queues are empty (WorldLoad: no
    ///              ring tile wanted round the player or a rival, no tile job
    ///              open, no tree frame waiting, no filling station queued) for
    ///              LoadedFrames frames running; then, for at most SoftSeconds
    ///              more, the tile fades run out and the far buildings' open
    ///              chunk is built. The queues are CityWorld's private state,
    ///              READ BY REFLECTION: nothing under Scripts/City is edited,
    ///              because every file there is in the baked city's fingerprint
    ///              (CityTileBake.CodeDirs) and a touched one makes the shipped
    ///              bake STALE - a 6.5 GB re-bake for a loading screen. A
    ///              mountain stage streams nothing: its screen stands for the
    ///              first MinFrames frames only.
    ///              TIMEOUT: StallSeconds with no count moving, or MaxSeconds in
    ///              all, and the screen lifts with every hold released - a stuck
    ///              load cannot hang the race (it logs what was still pending).
    ///   2 OVERVIEW the cars on the grid (a race only): the HUD off, the lens
    ///              in front of the pole car looking back down the grid, then
    ///              behind the last car looking up the road, OverviewSeconds in
    ///              all, the starting order beside it; any key, button, click
    ///              or tap skips it. None existed before; this one is new.
    ///              A delivery from a standing start has no grid: none shown.
    ///   3 the racing camera, the countdown, the start - untouched.
    /// A TAPE gets 1 and then plays (TapePlayback waits on the same hold).
    ///
    /// NOT COVERED (as before): a rolling start (a delivery leaves at speed, no
    /// countdown to hold), free roam, the title screen's drive and NEW GAME's
    /// opening. A tool's batch run keeps the old start unless PSX_RACEFLOW=1,
    /// like NewGameIntro: their shots are timed from the scene's first frame.
    /// </summary>
    [DefaultExecutionOrder(10000)]   // its LateUpdate after the chase rig's: the overview takes the lens it placed
    public sealed class RaceFlow : MonoBehaviour
    {
        static string Env(string k) => System.Environment.GetEnvironmentVariable(k);
        /// <summary>LAB row "raceflow" (next load). PSX_RACEFLOW=0: the old start; =1: the new one in a tool's batch run too.</summary>
        public static bool On = Env("PSX_RACEFLOW") != "0";
        public static bool Enabled =>
            ForTools ?? (On && (Env("PSX_RACEFLOW") == "1" || !(Application.isBatchMode || PerfTour.Active || DoorTour.Active || ShotLink.Active)));
        /// <summary>A tool's own choice for its run (the play check's OLD and NEW legs in one session): it
        /// overrides the row and the batch rule. The LAB keeps a NEXT LOAD row's choice and writes it back
        /// into <see cref="On"/> at every level load, so a tool cannot simply set On. Null in the game.</summary>
        public static bool? ForTools;

        public enum Phase { Loading, Overview, Done }
        public static RaceFlow Active { get; private set; }
        public Phase Now { get; private set; } = Phase.Loading;
        /// <summary>The loading screen is up: CityWorld's own "LOADING COURSE" line stands down.</summary>
        public static bool Covering => Active != null && Active.loadCanvas != null;

        // ---- ROUND 2 (owner, 2026-12-13 18:55, PC113: "Replay still shows cars sitting as city loads, instead of
        // starting when the race countdown starts. I also hear cars starting while game is loading. There was still
        // texture pop-in as trees switched from low-res to higher LOD as race was starting.") ----
        /// <summary>The three fixes of round 2, together: PSX_RACEFLOW2=0 = the start as PC113 had it (the
        /// built game's own OLD | NEW of this round, from one exe). Under the LAB row raceflow, never a row itself.</summary>
        public static bool Round2 = Env("PSX_RACEFLOW2") != "0";
        /// <summary>The replay keeps nothing from before the countdown (RaceReplay's recording, a tape's head).</summary>
        public static bool TrimReplay => Enabled && Round2;
        /// <summary>The flow will take this race: it cranks the engines itself when its screen lifts, so
        /// RaceManager.Start does not (the same test Attach makes, asked before the field is staged).</summary>
        public static bool WillStartEngines(bool rolling) =>
            Round2 && Enabled && Active == null && !rolling && !RaceHandoff.TitleScreen && NewGameIntro.Instance == null && !NewGameIntro.Pending;
        /// <summary>The mesh trees' fit and fills a frame while the loading screen is up (CityMeshTrees.SliceMs
        /// is 2.5 ms a frame in a race: a 220-tile course's cards were still handing over to trees a minute
        /// after the screen had lifted - the pop the owner saw).</summary>
        public const float CoverTreeSliceMs = 50f;
        public const int CoverTreeFills = 64;
        /// <summary>Frames each view is held settled before the next, and the most one view waits (seconds).</summary>
        public const int WarmFrames = 4;
        public const float WarmViewSeconds = 3f;
        /// <summary>A measuring run (PSX_RACEFLOW_PROBE=folder; RaceFlowProbe): the overview's lens stands still
        /// and the countdown waits <see cref="ProbeHoldSeconds"/> on the racing camera, so frames a moment apart
        /// can be compared. Never set in the game.</summary>
        public static string ProbeDir = Env("PSX_RACEFLOW_PROBE");
        public const float ProbeHoldSeconds = 4.6f;
        public static bool Probing => !string.IsNullOrEmpty(ProbeDir);
        /// <summary>The play check's and the probe's record of the last start.</summary>
        public static float SoundMaxWhileUp { get; private set; }
        public static int SourcesBehind { get; private set; }
        public static int TreesAtLift { get; private set; }
        public static float LiftAt { get; private set; } = -1f;
        public static float RacingCameraAt { get; private set; } = -1f;

        /// <summary>No count moved for this long: the load is stuck. And the most the screen ever stands.</summary>
        public const float StallSeconds = 60f, MaxSeconds = 300f;
        /// <summary>The most the fades and the far buildings are waited for once the world round the cars is whole.</summary>
        public const float SoftSeconds = 8f;
        public const float OverviewSeconds = 5f, SkipAfter = 0.5f, CutAt = 0.52f;
        public const int MinFrames = 3, LoadedFrames = 3;
        public const int SortOrder = 190;   // over every HUD canvas (150 and under), under the pause menu (200)

        // ---- the play check's record ----
        public static float LoadSeconds { get; private set; } = -1f;
        public static float OverviewEndedAt { get; private set; } = -1f;
        public static string EndReason { get; private set; } = "";
        public static int MaxPendingSeen { get; private set; }

        RaceManager rm;
        bool tape;
        System.Func<bool> prevHold;
        float t0, lastMoveT, hardAt = -1f, overviewT, tapeWaitT = -1f;
        int frames, okFrames, startPending, coverFrames, pendTrees, pendCourse;
        float startWork;
        long lastSig = -1;
        /// <summary>The stall detector's reading of the two counts: it changes when either does (pure).</summary>
        public static long Progress(int hard, int soft) => (long)hard * 1000003L + soft;
        bool released;
        Canvas loadCanvas, gridCanvas;
        Image fill;
        Text status;
        float shown;
        readonly List<Canvas> hidden = new List<Canvas>();
        Camera cam;
        ChaseCamera.View savedView;
        bool viewTaken;
        Vector3 front, rear, fwd, right;
        bool gridKnown;

        /// <summary>RaceManager.Start, last: the field is settled, the course is queued, a tape is on or not.</summary>
        public static void Attach(RaceManager race)
        {
            if (race == null || !Enabled || Active != null) return;   // (WillStartEngines makes the same test)
            if (RaceHandoff.TitleScreen || NewGameIntro.Instance != null || NewGameIntro.Pending) return;
            if (race.RollingStart || race.State != RaceManager.RaceState.Countdown) return;
            var f = race.gameObject.AddComponent<RaceFlow>();
            f.rm = race;
            f.tape = TapePlayback.Active;
            f.Begin();
        }

        void Begin()
        {
            Active = this;
            LoadSeconds = OverviewEndedAt = -1f;
            EndReason = "";
            MaxPendingSeen = 0;
            t0 = lastMoveT = Time.realtimeSinceStartup;
            // the countdown (and a tape's start) waits for this, chained onto whatever already holds it
            prevHold = RaceManager.HoldCountdown;
            RaceManager.HoldCountdown = () => !released;
            var venue = TrackCatalog.At(RaceHandoff.TrackIndex);
            string title = venue != null && !string.IsNullOrEmpty(venue.name) ? venue.name.ToUpperInvariant() : "RACE";
            int field = 0;
            foreach (var c in rm.allCars) if (c != null && c.gameObject.activeInHierarchy) field++;
            string sub = tape ? (LifeSim.RaceFootage.Up ? "FOOTAGE" : "TAPE") : RaceHandoff.Delivery ? "DELIVERY" : field > 1 ? field + " CARS" : "TIME ATTACK";
            loadCanvas = BuildLoadScreen(transform, title, sub, out fill, out status);
            SoundMaxWhileUp = 0f; SourcesBehind = 0; TreesAtLift = 0; LiftAt = RacingCameraAt = -1f;
            if (Round2)
            {
                // NOTHING OF THE SCENE IS HEARD behind the loading screen: the one hand on the master (AudioFader)
                // holds it at nothing until the lift; the starters are cranked then (StartEngines)
                muted = true;
                AudioFader.Mute(true);
                MasterOut.Level = 0f;
            }
            if (Probing) gameObject.AddComponent<RaceFlowProbe>();
            Debug.Log($"[RaceFlow] loading screen up: {title} ({sub}), holds chained: {(prevHold != null ? "yes" : "none")}, round 2 {(Round2 ? "on" : "OFF")}, clock {LabSwitches.Clock()}");
        }

        void OnDestroy()
        {
            if (Active == this) Active = null;
            ShowHud();
            ChaseOn(true);
            Unmute();
            RestoreTrees();
            HoldFades(false);
        }

        bool muted;
        void Unmute()
        {
            if (!muted) return;
            muted = false;
            if (Application.isPlaying) AudioFader.Mute(false);
        }

        /// <summary>The field's starters, as RaceManager.Start staggers them (0.25 s, then 0.3 s apart or
        /// closer for a big field), from the moment the screen lifts: heard over the grid's overview.</summary>
        int StartEngines()
        {
            if (!Round2 || tape || rm == null) return 0;
            float delay = 0.25f;
            int n = 0;
            foreach (var car in rm.allCars)
            {
                if (car == null || !car.gameObject.activeInHierarchy) continue;
                var engine = car.GetComponent<EngineAudio>();
                if (engine != null) { engine.PlayStartup(delay); n++; }
                delay += Mathf.Min(0.3f, 1.8f / Mathf.Max(1, rm.allCars.Count));
            }
            return n;
        }

        // ---- the mesh trees' fit, hurried while nobody is driving ----
        float treeSliceWas = -1f;
        int treeFillsWas = -1;
        /// <summary>ONLY ONCE EVERY TILE STANDS: a tree is fitted against the colliders standing round it (lamp
        /// posts, sign posts, walls - no foliage through solids), a neighbour tile's among them, so while the
        /// course is still being built the fit keeps its own slow pace, a long way behind the tiles.</summary>
        void HurryTrees(bool worldStands)
        {
            if (!worldStands) { RestoreTrees(); return; }
            if (!Round2 || City.CityMeshTrees.Instance == null) return;
            if (treeSliceWas < 0f) { treeSliceWas = City.CityMeshTrees.SliceMs; treeFillsWas = City.CityMeshTrees.FillsPerFrame; }
            // (0 is "a whole tile in its frame", another path: left alone)
            if (City.CityMeshTrees.SliceMs > 0f && City.CityMeshTrees.SliceMs < CoverTreeSliceMs) City.CityMeshTrees.SliceMs = CoverTreeSliceMs;
            if (City.CityMeshTrees.FillsPerFrame < CoverTreeFills) City.CityMeshTrees.FillsPerFrame = CoverTreeFills;
        }
        void RestoreTrees()
        {
            if (treeSliceWas < 0f) return;
            City.CityMeshTrees.SliceMs = treeSliceWas;
            City.CityMeshTrees.FillsPerFrame = treeFillsWas;
            treeSliceWas = -1f;
        }

        // =================== loading ===================

        bool fadesHeld, farLeft;
        float courseTo, treesTo, farTo, loadWorst;   // (the log) until when each was waited for
        /// <summary>No tile, tree frame or far building fades in while nobody can see it.</summary>
        void HoldFades(bool hold)
        {
            var w = City.CityWorld.Active;
            if (hold == fadesHeld || hold && !(RaceStart.FinishFar && Round2 && City.CityTileFade.On && w != null && w.Proxies != null)) return;
            fadesHeld = hold;
            City.CityTileFade.On = !hold;
        }

        /// <summary>The far buildings round the lens, a big share a frame, once every tile stands (<see cref="RaceStart.FinishFar"/>).
        /// True: nothing of them is left to come for this lens.</summary>
        bool HurryFar(City.CityWorld w)
        {
            if (!RaceStart.FinishFar || !Round2) return !WorldLoad.FarBusy(w);
            var p = w != null ? w.Proxies : null;
            if (p == null || City.CityProxies.Suppress || !WorldLoad.FarEye(p)) return true;   // none, or not drawn (fog)
            if (WorldLoad.Pending(w) > 0) return false;
            farClock.Restart();
            while (farClock.Elapsed.TotalMilliseconds < RaceStart.FarMs)
            {
                int was = p.EmittedFootprints + p.EmittedLots, swaps = p.Rebuilds;
                bool open = WorldLoad.FarBusy(w);
                p.Step(RaceStart.FarMs * 0.25f);
                if (open || p.EmittedFootprints + p.EmittedLots != was || p.Rebuilds != swaps || WorldLoad.FarBusy(w)) continue;
                // every chunk in range is built: what is not in the drawn mesh yet goes in now (the second between two swaps is for play)
                p.FillNow();
                return true;
            }
            return false;
        }
        static readonly System.Diagnostics.Stopwatch farClock = new System.Diagnostics.Stopwatch();

        /// <summary>What is still to come, counted from the code that builds it, and the line that says so.
        /// <paramref name="hard"/>: the world round the cars; soft: fades and far buildings.</summary>
        int Pending(out int hard, out string line)
        {
            hard = 0;
            line = "";
            var w = City.CityWorld.Active;
            if (w != null)
            {
                if (w.CourseLoading)
                {
                    hard += WorldLoad.CourseLeft(w);
                    line = "BUILDING THE COURSE   " + WorldLoad.CourseDone(w) + " / " + WorldLoad.CourseTotal(w) + " TILES";
                }
                int rest = WorldLoad.Pending(w) - WorldLoad.CourseLeft(w);
                if (rest > 0)
                {
                    hard += rest;
                    if (line.Length == 0) line = "ROADSIDE, TREES AND STATIONS   " + rest + " TO GO";
                }
            }
            // (round 2) the tiles whose cards have not handed over to their trees yet: fits queued, slots to fill
            int trees = Round2 ? WorldLoad.MeshTrees : 0;
            pendTrees = trees;
            pendCourse = WorldLoad.CourseLeft(w);
            if (trees > 0)
            {
                hard += trees;
                if (line.Length == 0) line = "FITTING THE TREES   " + trees + " TILES TO GO";
            }
            if (prevHold != null && prevHold())
            {
                // CheckpointRace's fields (and the course, counted above)
                if (w == null || !w.CourseLoading) { hard += 1; if (line.Length == 0) line = "PLANNING THE RIVALS' ROUTE"; }
            }
            if (frames < MinFrames) { hard += 1; if (line.Length == 0) line = "SETTING THE GRID"; }
            int soft = 0;
            if (w != null)
            {
                soft += WorldLoad.Fading;
                if (farLeft) soft += 1;
                if (soft > 0 && line.Length == 0) line = "FAR BUILDINGS";
            }
            return hard + soft;
        }

        void Update()
        {
            if (Now == Phase.Loading) StepLoading();
            else if (Now == Phase.Overview) { StepOverview(); PlaceLens(false); }
        }

        void StepLoading()
        {
            frames++;
            float now = Time.realtimeSinceStartup;
            if (MasterOut.Level > SoundMaxWhileUp) SoundMaxWhileUp = MasterOut.Level;
            HurryTrees(WorldLoad.Pending(City.CityWorld.Active) == 0 && (prevHold == null || !prevHold()));
            HoldFades(true);
            farLeft = !HurryFar(City.CityWorld.Active);
            if (tapeWaitT >= 0f)
            {
                // the tape is told to play: the screen stays until its first frame is on (or 2 s)
                if (RaceReplay.Playing || now - tapeWaitT > 2f)
                {
                    DropCover();
                    Finish("tape");
                }
                return;
            }
            int pending = Pending(out int hard, out string line);
            if (pending > MaxPendingSeen) MaxPendingSeen = pending;
            if (pendCourse > 0) courseTo = now - t0;
            if (pendTrees > 0) treesTo = now - t0;
            if (farLeft) farTo = now - t0;
            if (frames > 1) loadWorst = Mathf.Max(loadWorst, Time.unscaledDeltaTime);
            // (round 2) the bar's work: a tile to build counts one, a tile's trees to fit half - a tile built puts
            // its trees on the list, so the plain sum stands still through a course
            float work = (hard - pendTrees) + 0.5f * pendTrees;
            if (startWork < work) startWork = work;
            if (startPending < hard) startPending = hard;
            // MOVED = either count changed. Never their sum: while a course builds the tile fades do not
            // tick, so every tile built takes one off the queue and puts one on the fades - the sum stood
            // still for the whole course and the first play check timed out at 60 s with 104 of 220 built.
            long sig = Progress(hard, pending - hard) ^ ((long)pendTrees << 44) ^ ((long)pendCourse << 24);
            if (sig != lastSig) { lastSig = sig; lastMoveT = now; }
            okFrames = hard == 0 ? okFrames + 1 : 0;
            if (hard == 0 && okFrames >= LoadedFrames && hardAt < 0f) hardAt = now;
            if (hard > 0) hardAt = -1f;

            // the bar: the share of the most ever waiting round the cars (the hard count) that is done; it
            // never runs back. The fades and far buildings after it are the line's "FAR BUILDINGS", bar full.
            float frac = startWork > 0f ? 1f - work / startWork : 1f;
            shown = Mathf.Max(shown, Mathf.Clamp01(frac));
            if (fill != null) fill.rectTransform.anchorMax = new Vector2(Mathf.Max(0.004f, shown), 1f);
            if (status != null) status.text = line.Length > 0 ? line : "READY";

            string why = null;
            if (hardAt >= 0f && (pending == 0 || now - hardAt >= SoftSeconds)) why = pending == 0 ? "loaded" : "loaded (far buildings still arriving after " + SoftSeconds.ToString("0") + " s)";
            else if (now - lastMoveT >= StallSeconds) why = "TIMEOUT: nothing moved for " + StallSeconds.ToString("0") + " s, " + pending + " pending (" + line + ")";
            else if (now - t0 >= MaxSeconds) why = "TIMEOUT: " + MaxSeconds.ToString("0") + " s, " + pending + " pending (" + line + ")";
            if (why == null) return;
            EndLoading(why, now);
        }

        void EndLoading(string why, float now)
        {
            LoadSeconds = now - t0;
            EndReason = why;
            if (why.StartsWith("TIMEOUT")) Debug.LogWarning("[RaceFlow] " + why + " - the screen lifts and every hold is released");
            Debug.Log($"[RaceFlow] {why} in {LoadSeconds:0.0} s ({frames} frames, most pending {MaxPendingSeen}; the course until {courseTo:0.0} s, trees fitted until {treesTo:0.0}, far buildings until {farTo:0.0}, the longest frame {loadWorst:0.00} s)");
            if (tape)
            {
                // a tape plays from here: TapePlayback.Start is waiting on the hold
                released = true;
                RaceManager.HoldCountdown = null;
                tapeWaitT = now;
                if (status != null) status.text = "READY";
                return;
            }
            // a delivery from a standing start is not a race: no grid to show, straight to the countdown
            if (RaceHandoff.Delivery || !FindGrid()) { DropCover(); Finish(RaceHandoff.Delivery ? "delivery" : "no grid"); return; }
            Now = Phase.Overview;
            overviewT = 0f;
            // THE CUT: the loading screen stays for the overview's first two frames, so the HUD is off and the
            // lens is on the grid (its LateUpdate) before anything of the scene is seen
            coverFrames = 2;
            // ROUND 2: and before that the three views the start will show are each stood in and left to
            // settle under the screen (StepWarm): behind the last car, the racing camera, in front of the pole car
            warmView = 0; warmFrames = warmOk = 0; warmT = now;
            HideHud();
            gridCanvas = BuildGridCard(transform, GridTitle(), GridRows());
            var chase = FindAnyObjectByType<ChaseCamera>();
            chaseRig = chase;
            cam = chase != null ? chase.GetComponent<Camera>() : Camera.main;
            Debug.Log("[RaceFlow] overview of the grid begins");
            if (Round2) LogView();
        }

        /// <summary>(12-23, the freeze under the loading screen) which hidden view comes next, and the clock: Windows logs
        /// the time a graphics card stopped, the player log had none to hold it against.</summary>
        void LogView() => Debug.Log($"[RaceFlow] loading: hidden view {warmView + 1} of 3 begins ({(warmView == 0 ? "behind the last car" : warmView == 1 ? "the racing camera" : "in front of the pole car")}) at {Time.realtimeSinceStartup - t0:0.0} s, clock {LabSwitches.Clock()}");

        void Finish(string why)
        {
            released = true;
            RaceManager.HoldCountdown = null;   // every hold is done with (or timed out): the countdown runs
            Now = Phase.Done;
            OverviewEndedAt = Time.realtimeSinceStartup - t0;
            if (gridCanvas != null) { gridCanvas.enabled = false; Destroy(gridCanvas.gameObject); }
            gridCanvas = null;
            DropCover();
            ShowHud();
            ChaseOn(true);
            if (viewTaken && savedView != ChaseCamera.Current) ChaseCamera.PreviewView(savedView);
            viewTaken = false;
            Debug.Log($"[RaceFlow] done ({why}) at {OverviewEndedAt:0.0} s: the racing camera, the countdown");
            if (Active == this) Active = null;
            Destroy(this);
        }

        // =================== the overview ===================

        bool FindGrid()
        {
            var lead = rm.playerCar;
            if (lead == null) return false;
            fwd = lead.transform.forward;
            right = lead.transform.right;
            float best = float.MinValue, worst = float.MaxValue;
            int n = 0;
            foreach (var c in rm.allCars)
            {
                if (c == null || !c.gameObject.activeInHierarchy) continue;
                float d = Vector3.Dot(c.transform.position, fwd);
                if (d > best) { best = d; front = c.transform.position; }
                if (d < worst) { worst = d; rear = c.transform.position; }
                n++;
            }
            // the grid's own centre line: both ends moved onto the player's lateral mean
            gridKnown = n > 0;
            return gridKnown;
        }

        List<CarController> GridOrder()
        {
            var list = new List<CarController>();
            foreach (var c in rm.allCars) if (c != null && c.gameObject.activeInHierarchy) list.Add(c);
            Vector3 f = rm.playerCar != null ? rm.playerCar.transform.forward : Vector3.forward;
            list.Sort((a, b) => Vector3.Dot(b.transform.position, f).CompareTo(Vector3.Dot(a.transform.position, f)));
            return list;
        }

        string GridTitle()
        {
            var venue = TrackCatalog.At(RaceHandoff.TrackIndex);
            return venue != null && !string.IsNullOrEmpty(venue.name) ? venue.name.ToUpperInvariant() : "RACE";
        }

        List<(string text, bool you)> GridRows()
        {
            var rows = new List<(string, bool)>();
            var order = GridOrder();
            for (int i = 0; i < order.Count && i < MaxRows; i++)
            {
                var c = order[i];
                bool you = c == rm.playerCar;
                rows.Add(((i + 1) + "   " + (you ? "YOU - " : TeamRace.Tag(c)) + CarName(c), you));   // YOU first: a long name is what gets cut
            }
            return rows;
        }

        /// <summary>The car as the grid's list and the results name it.</summary>
        internal static string NameOfCar(CarController c) => c != null ? CarName(c) : "";
        static string CarName(CarController c)
        {
            var spec = c.activeSpec;
            if (spec != null && !string.IsNullOrEmpty(spec.name)) return spec.name.ToUpperInvariant();
            var body = c.GetComponent<CarBody>();
            var def = body != null ? body.Def : null;
            return def != null && !string.IsNullOrEmpty(def.displayName) ? def.displayName.ToUpperInvariant() : "CAR";
        }

        void DropCover()
        {
            if (loadCanvas == null) return;
            loadCanvas.enabled = false;
            Destroy(loadCanvas.gameObject);
            loadCanvas = null;
            // THE LIFT: what was behind the screen (for the log, the play check and the probe), the sound
            // back, the starters, the trees' own pace again
            int playing = 0;
            foreach (var a in FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude)) if (a != null && a.isPlaying) playing++;
            SourcesBehind = playing;
            TreesAtLift = WorldLoad.MeshTrees;
            LiftAt = Time.realtimeSinceStartup - t0;
            Unmute();
            int cranked = StartEngines();
            RestoreTrees();
            HoldFades(false);
            Debug.Log($"[RaceFlow] the screen lifts at {LiftAt:0.0} s, clock {LabSwitches.Clock()}. Sound: master level behind it at most {SoundMaxWhileUp:0.000}, {SourcesBehind} sources playing behind it, {cranked} starters cranked now. Trees: {TreesAtLift} tiles still cards");
        }

        int warmView, warmFrames, warmOk;
        int warmTiles, warmTrees, warmFades, warmFar;   // (the log) what this view's frames waited for
        float warmWorst;
        float warmT, probeHoldT = -1f;

        /// <summary>
        /// UNDER THE SCREEN, the views the start is about to show (round 2): the lens stands behind the last
        /// car, then in the racing camera, then in front of the pole car (the one seen first), each until
        /// nothing is left to build, fit, fade or arrive for <see cref="WarmFrames"/> frames running - the
        /// far buildings are kept round the lens, the trees' levels and the tile fades are read from it -
        /// or <see cref="WarmViewSeconds"/> at the most. Then the old two frames, and the screen lifts.
        /// </summary>
        void StepWarm()
        {
            HurryTrees(WorldLoad.Pending(City.CityWorld.Active) == 0);
            if (MasterOut.Level > SoundMaxWhileUp) SoundMaxWhileUp = MasterOut.Level;
            if (Round2 && warmView < 3)
            {
                float now = Time.realtimeSinceStartup;
                var w = City.CityWorld.Active;
                farLeft = !HurryFar(w);
                int tiles = WorldLoad.Pending(w), trees = WorldLoad.MeshTrees, fades = WorldLoad.Fading;
                int left = tiles + trees + fades + (farLeft ? 1 : 0);
                if (tiles > 0) warmTiles++; if (trees > 0) warmTrees++; if (fades > 0) warmFades++; if (farLeft) warmFar++;
                if (warmFrames > 0) warmWorst = Mathf.Max(warmWorst, Time.unscaledDeltaTime);
                if (Time.unscaledDeltaTime > 1f && warmFrames > 0)
                    Debug.LogWarning($"[RaceFlow] hidden view {warmView + 1}: one frame took {Time.unscaledDeltaTime:0.0} s, clock {LabSwitches.Clock()}");
                warmFrames++;
                warmOk = left == 0 ? warmOk + 1 : 0;
                if (status != null) status.text = left > 0 ? "SETTLING THE VIEW   " + left + " TO GO" : "READY";
                bool late = now - warmT > WarmViewSeconds;
                if ((warmFrames >= WarmFrames && warmOk >= WarmFrames) || late)
                {
                    if (late) Debug.LogWarning($"[RaceFlow] view {warmView + 1} of 3 did not settle in {WarmViewSeconds:0} s ({left} left): on to the next");
                    Debug.Log($"[RaceFlow] view {warmView + 1}: {now - warmT:0.00} s, {warmFrames} frames, the longest {warmWorst * 1000f:0} ms; frames that waited for tiles {warmTiles}, trees {warmTrees}, fades {warmFades}, far buildings {warmFar}");
                    warmTiles = warmTrees = warmFades = warmFar = 0; warmWorst = 0f;
                    warmView++; warmFrames = warmOk = 0; warmT = now;
                    if (warmView < 3) LogView();
                }
                if (warmView < 3) return;
                Debug.Log($"[RaceFlow] the three views settled under the screen at {now - t0:0.0} s");
            }
            if (--coverFrames > 0) return;
            // (damage148: the player's car and the grid are ready to bend, or the first dent of the race comes seconds late; 1.5 s at most)
            if (CrashWarm.Hold(out int carsLeft)) { if (status != null) status.text = "READYING THE CARS   " + carsLeft + " TO GO"; return; }
            DropCover();   // THE LIFT
        }

        void StepOverview()
        {
            if (!viewTaken)
            {
                // from outside, a mounted view draws the car cut away for the seat: the chase rig for the overview
                viewTaken = true;
                savedView = ChaseCamera.Current;
                if (savedView != ChaseCamera.View.Chase && savedView != ChaseCamera.View.Close) ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            }
            if (loadCanvas != null) { StepWarm(); return; }
            if (probeHoldT >= 0f)
            {
                // (a measuring run) the racing camera stands on the parked grid a few seconds before the countdown
                probeHoldT += Time.unscaledDeltaTime;
                if (probeHoldT >= ProbeHoldSeconds) Finish("overview ran, probe hold over");
                return;
            }
            if (!PauseMenu.IsOpen) overviewT += Time.unscaledDeltaTime;
            bool over = overviewT >= OverviewSeconds, skipped = !over && overviewT >= SkipAfter && !PauseMenu.IsOpen && AnyPress();
            if (!over && !skipped) return;
            if (Probing)
            {
                // the lens back to the racing camera, the HUD back, the countdown still held
                probeHoldT = 0f;
                ChaseOn(true);
                RacingCameraAt = Time.realtimeSinceStartup - t0;
                if (gridCanvas != null) { gridCanvas.enabled = false; Destroy(gridCanvas.gameObject); gridCanvas = null; }
                ShowHud();
                if (viewTaken && savedView != ChaseCamera.Current) ChaseCamera.PreviewView(savedView);
                viewTaken = false;
                return;
            }
            Finish(over ? "overview ran" : "overview skipped");
        }

        /// <summary>Any key, any pad button, a click or a tap, this frame.</summary>
        public static bool AnyPress()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame && !kb.escapeKey.wasPressedThisFrame) return true;
            var pad = Gamepad.current;
            if (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame ||
                                pad.buttonWest.wasPressedThisFrame || pad.buttonNorth.wasPressedThisFrame ||
                                pad.leftShoulder.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame ||
                                pad.leftTrigger.wasPressedThisFrame || pad.rightTrigger.wasPressedThisFrame ||
                                pad.selectButton.wasPressedThisFrame)) return true;
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) return true;
            var touch = Touchscreen.current;
            return touch != null && touch.primaryTouch.press.wasPressedThisFrame;
        }

        /// <summary>The lens at <paramref name="t"/> (0..1) of the overview: in front of the pole car looking
        /// back down the grid, then (a cut) behind the last car looking up the road. On the grid's own line,
        /// over the road the cars stand on, never under it (pure but for the ground probe).</summary>
        public static void OverviewPose(float t, Vector3 front, Vector3 rear, Vector3 fwd, out Vector3 pos, out Vector3 look)
        {
            Vector3 mid = Vector3.Lerp(front, rear, 0.5f);
            // both shots on the line through the grid's middle, along the cars' own heading (it carries the grade)
            Vector3 f0 = mid + fwd * Vector3.Dot(front - mid, fwd), r0 = mid + fwd * Vector3.Dot(rear - mid, fwd);
            if (t < CutAt)
            {
                float u = Mathf.SmoothStep(0f, 1f, t / CutAt);
                pos = f0 + fwd * Mathf.Lerp(7.5f, 11f, u) + Vector3.up * Mathf.Lerp(1.0f, 2.3f, u);
                look = Vector3.Lerp(f0, r0, 0.35f) + Vector3.up * 0.55f;
            }
            else
            {
                float u = Mathf.SmoothStep(0f, 1f, (t - CutAt) / (1f - CutAt));
                pos = r0 - fwd * Mathf.Lerp(6.5f, 9.5f, u) + Vector3.up * Mathf.Lerp(1.7f, 3.1f, u);
                look = f0 + fwd * 18f + Vector3.up * 0.4f;
            }
        }

        /// <summary>
        /// WHERE THE LENS IS PLACED (round 2). Round 1 placed it in LateUpdate after the chase rig - and after
        /// the forest (MeshForest, order 1500, and the city's mesh trees) had already picked this frame's
        /// trees, levels and cards FOR THE CHASE RIG'S POSE: the overview's first shot looks back down the
        /// grid, outside that pose's cone, so everything behind the cars was drawn as cards from the wrong
        /// eye, and changed to trees at the cut - "trees switched from low-res to higher LOD as race was
        /// starting". Now the chase rig is switched off for the overview (as RaceReplay does for a replay)
        /// and the lens is placed in Update: every LateUpdate of the frame reads the pose the frame is
        /// drawn from. PSX_RACEFLOW2=0: as round 1.
        /// </summary>
        void PlaceLens(bool late)
        {
            if (Now != Phase.Overview || cam == null || !gridKnown) return;
            if (Round2 == late) return;                                    // round 2 places it in Update, round 1 in LateUpdate
            if (probeHoldT >= 0f) { ChaseOn(true); return; }               // (a measuring run) the racing camera's own
            float at = Mathf.Clamp01(overviewT / OverviewSeconds);
            if (loadCanvas != null && Round2 && warmView < 3)
            {
                if (warmView == 1) { ChaseOn(true); return; }              // the racing camera: the chase rig's own pose
                at = warmView == 0 ? CutAt + 0.001f : 0f;                  // behind the last car, then in front of the pole car
            }
            else if (Probing) at = 0f;                                     // (a measuring run) the lens stands still
            if (Round2) ChaseOn(false);
            OverviewPose(at, front, rear, fwd, out Vector3 pos, out Vector3 look);
            // never under the road: the ground under the lens, from well above it
            if (Physics.Raycast(pos + Vector3.up * 1.5f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore) &&
                hit.collider != null && hit.collider.GetComponentInParent<CarController>() == null)
                pos.y = Mathf.Max(pos.y, hit.point.y + 0.6f);
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation((look - pos).normalized, Vector3.up));
        }

        void LateUpdate() => PlaceLens(true);

        ChaseCamera chaseRig;
        bool chaseOff;
        /// <summary>The chase rig, off while the overview's lens stands (it would put the camera back in its
        /// LateUpdate) and back on for the racing camera; a rig something else switched off is left alone.</summary>
        void ChaseOn(bool on)
        {
            if (chaseRig == null) return;
            if (!on && chaseRig.enabled) { chaseRig.enabled = false; chaseOff = true; }
            else if (on && chaseOff) { chaseRig.enabled = true; chaseOff = false; }
        }

        void HideHud()
        {
            hidden.Clear();
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
            {
                if (c == null || !c.isRootCanvas || !c.enabled || c.renderMode == RenderMode.WorldSpace) continue;
                string n = c.gameObject.name;
                if (n == "DisplayCanvas" || n == "PauseCanvas" || n == "RaceFlowLoad" || n == "RaceFlowGrid" || c.sortingOrder >= 200) continue;
                c.enabled = false;
                hidden.Add(c);
            }
        }

        void ShowHud()
        {
            foreach (var c in hidden) if (c != null) c.enabled = true;
            hidden.Clear();
        }

        /// <summary>CityWorld draws its own white "LOADING COURSE n%" with IMGUI, which lies over every
        /// canvas: while the loading screen is up its band (62-70% down the screen, kept empty by the
        /// layout below) is painted over in the screen's own charcoal, from a nearer GUI depth.</summary>
        void OnGUI()
        {
            if (loadCanvas == null) return;
            GUI.depth = -500;
            var old = GUI.color;
            GUI.color = MenuKit.Bg;
            GUI.DrawTexture(new Rect(0f, Screen.height * 0.615f, Screen.width, Screen.height * 0.09f), Texture2D.whiteTexture);
            GUI.color = old;
        }

        /// <summary>
        /// THE CITY'S LOAD STATE, read off the streaming code's own queues. They are private to
        /// CityWorld / CityProxies / CityTileFade and stay so (see the class note: a file under
        /// Scripts/City may not be edited for this), so they are read by reflection, bound once.
        /// A field that is ever renamed reads as "nothing pending" and logs once; the self-test
        /// pins every name (<see cref="Bound"/>), so a rename fails there, not in a race.
        /// </summary>
        public static class WorldLoad
        {
            const System.Reflection.BindingFlags Inst = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            const System.Reflection.BindingFlags Stat = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            static readonly System.Reflection.FieldInfo courseQueue = typeof(City.CityWorld).GetField("courseQueue", Inst);
            static readonly System.Reflection.FieldInfo courseTotal = typeof(City.CityWorld).GetField("courseTotal", Inst);
            static readonly System.Reflection.FieldInfo courseDone = typeof(City.CityWorld).GetField("courseDone", Inst);
            static readonly System.Reflection.FieldInfo wanted = typeof(City.CityWorld).GetField("wanted", Inst);
            static readonly System.Reflection.FieldInfo job = typeof(City.CityWorld).GetField("job", Inst);
            static readonly System.Reflection.FieldInfo farNext = typeof(City.CityProxies).GetField("next", Inst);
            static readonly System.Reflection.FieldInfo farJobOpen = typeof(City.CityProxies).GetField("jobOpen", Inst);
            static readonly System.Reflection.FieldInfo farEye = typeof(City.CityProxies).GetField("eyeValid", Inst);
            static readonly System.Reflection.FieldInfo ramps = typeof(City.CityTileFade).GetField("ramps", Stat);
            static bool warned;

            /// <summary>Every queue this reads was found by name (the self-test's pin).</summary>
            public static bool Bound =>
                courseQueue != null && courseTotal != null && courseDone != null && wanted != null && job != null &&
                farNext != null && farJobOpen != null && farEye != null && ramps != null;
            public static string Missing()
            {
                string m = "";
                void Add(object f, string n) { if (f == null) m += (m.Length > 0 ? ", " : "") + n; }
                Add(courseQueue, "CityWorld.courseQueue"); Add(courseTotal, "CityWorld.courseTotal"); Add(courseDone, "CityWorld.courseDone");
                Add(wanted, "CityWorld.wanted"); Add(job, "CityWorld.job"); Add(farNext, "CityProxies.next");
                Add(farJobOpen, "CityProxies.jobOpen"); Add(farEye, "CityProxies.eyeValid"); Add(ramps, "CityTileFade.ramps");
                return m;
            }

            static int Count(System.Reflection.FieldInfo f, object o)
            {
                if (f == null) { if (!warned) { warned = true; Debug.LogWarning("[RaceFlow] the city's load state could not be read: " + Missing()); } return 0; }
                var c = f.GetValue(o) as System.Collections.ICollection;
                return c != null ? c.Count : 0;
            }
            static int Int(System.Reflection.FieldInfo f, object o) => f != null ? (int)f.GetValue(o) : 0;

            public static int CourseLeft(City.CityWorld w) => w != null ? Count(courseQueue, w) : 0;
            public static int CourseTotal(City.CityWorld w) => w != null ? Int(courseTotal, w) : 0;
            public static int CourseDone(City.CityWorld w) => w != null ? Int(courseDone, w) : 0;
            /// <summary>Tiles the ring round the player and the rivals wanted and did not have at the
            /// world's last full Update (its list is refilled every frame it streams).</summary>
            public static int RingWanted(City.CityWorld w) => w != null ? Count(wanted, w) : 0;
            public static bool JobOpen(City.CityWorld w) => w != null && job != null && job.GetValue(w) != null;
            /// <summary>Everything the world still has to build or stand up round the cars: course tiles
            /// queued, ring tiles wanted, a tile job open, tree frames waiting or open, stations queued.</summary>
            public static int Pending(City.CityWorld w)
            {
                if (w == null) return 0;
                return CourseLeft(w) + RingWanted(w) + (JobOpen(w) ? 1 : 0) + w.TreesPending + (w.TreeJobOpen ? 1 : 0) + w.StationsPending;
            }
            /// <summary>The far buildings have a chunk open or an upload under way.</summary>
            public static bool FarBusy(City.CityWorld w)
            {
                var p = w != null ? w.Proxies : null;
                if (p == null || farNext == null || farJobOpen == null) return false;
                return farNext.GetValue(p) != null || (bool)farJobOpen.GetValue(p);
            }
            /// <summary>The far buildings have a lens to stand round (not before the first frame, nor in fog).</summary>
            public static bool FarEye(City.CityProxies p) => p != null && farEye != null && (bool)farEye.GetValue(p);
            /// <summary>Tile, tree-frame and proxy shares still fading in.</summary>
            public static int Fading => Count(ramps, null);
            /// <summary>(round 2) Tiles whose trees are still cards: fits queued or under way, slots still to
            /// fill (CityMeshTrees; 0 where the city draws cards only).</summary>
            public static int MeshTrees
            {
                get
                {
                    var m = City.CityMeshTrees.Enabled ? City.CityMeshTrees.Instance : null;
                    return m != null ? m.JobsPending + m.FillsPending : 0;
                }
            }
        }

        // =================== the two screens (also built by the preview tool, in edit mode) ===================

        public const int MaxRows = 8;

        /// <summary>The loading screen: the menu's charcoal, the venue in amber, a bar, one line under it.</summary>
        public static Canvas BuildLoadScreen(Transform parent, string title, string sub, out Image fill, out Text status)
        {
            var canvas = MenuKit.Canvas(parent, "RaceFlowLoad", SortOrder);
            var bg = MenuKit.Stretch(canvas.transform, "Bg", Vector2.zero, Vector2.one, 0f, 0f, 0f, 0f, MenuKit.Bg);
            float W = MenuKit.HalfWidth * 2f;
            float colW = Mathf.Min(W - 96f, 860f);
            MenuKit.Label(bg, "NOW LOADING", MenuKit.Small, new Vector2(0.5f, 0.5f), new Vector2(0f, 158f),
                TextAnchor.MiddleCenter, MenuKit.Dim, colW, 30f);
            // the venue in the title size when it fits, a size down when it is a long one (never cut short of 49 letters)
            bool big = title != null && title.Length <= Mathf.FloorToInt(colW / 29f);
            MenuKit.Label(bg, Clip(title, Mathf.FloorToInt(colW / (big ? 29f : 17.6f))), big ? MenuKit.Title : MenuKit.Body, new Vector2(0.5f, 0.5f), new Vector2(0f, 110f),
                TextAnchor.MiddleCenter, MenuKit.Accent, colW, 56f, bold: true);
            MenuKit.Label(bg, Clip(sub, Mathf.FloorToInt(colW / 15f)), MenuKit.Small, new Vector2(0.5f, 0.5f), new Vector2(0f, 46f),
                TextAnchor.MiddleCenter, Color.white, colW, 30f);
            // the bar: a track and its fill (anchorMax.x = the share done)
            var track = MenuKit.Stretch(bg, "Bar", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), -colW * 0.5f, -colW * 0.5f, -14f, 0f, MenuKit.BtnBg);   // (MenuKit.Stretch: right is inward-positive)
            var f = MenuKit.Stretch(track, "Fill", Vector2.zero, new Vector2(0.004f, 1f), 0f, 0f, 0f, 0f, MenuKit.Accent);
            fill = f.GetComponent<Image>();
            status = MenuKit.Label(bg, "", MenuKit.Tiny, new Vector2(0.5f, 0.5f), new Vector2(0f, -36f),
                TextAnchor.MiddleCenter, MenuKit.Dim, colW, 28f);
            return canvas;
        }

        /// <summary>The overview's card: the venue, STARTING GRID, the order, the skip line. TOP RIGHT: the pause
        /// button keeps the top left corner (it stays up, over this), and the HUD that lives top right is off.</summary>
        public static Canvas BuildGridCard(Transform parent, string title, List<(string text, bool you)> rows)
        {
            var canvas = MenuKit.Canvas(parent, "RaceFlowGrid", SortOrder);
            float W = MenuKit.HalfWidth * 2f;
            float cardW = Mathf.Min(520f, W * 0.5f);
            int fit = Mathf.Max(10, Mathf.FloorToInt((cardW - 28f) / 12.6f));
            int n = Mathf.Min(rows != null ? rows.Count : 0, MaxRows);
            float cardH = 78f + n * 27f + 40f;
            var card = MenuKit.Stretch(canvas.transform, "Card", new Vector2(1f, 1f), new Vector2(1f, 1f), -(24f + cardW), 24f, -(20f + cardH), -20f, MenuKit.PanelBg);
            // a long venue name: the part before its " - " (the loading screen has just said it whole)
            int titleFit = Mathf.FloorToInt((cardW - 28f) / 15.5f);
            if (title != null && title.Length > titleFit)
            {
                int cut = title.IndexOf(" - ", System.StringComparison.Ordinal);
                if (cut < 0) cut = title.IndexOf(" \u2014 ", System.StringComparison.Ordinal);
                if (cut > 0) title = title.Substring(0, cut);
            }
            MenuKit.Label(card, Clip(title, titleFit), MenuKit.Small, new Vector2(0f, 1f), new Vector2(14f, -8f),
                TextAnchor.MiddleLeft, MenuKit.Accent, cardW - 28f, 30f, bold: true);
            MenuKit.Label(card, "STARTING GRID", MenuKit.Tiny, new Vector2(0f, 1f), new Vector2(14f, -40f),
                TextAnchor.MiddleLeft, MenuKit.Dim, cardW - 28f, 26f);
            for (int i = 0; i < n; i++)
                MenuKit.Label(card, Clip(rows[i].text, fit), MenuKit.Tiny, new Vector2(0f, 1f), new Vector2(14f, -72f - i * 27f),
                    TextAnchor.MiddleLeft, rows[i].you ? MenuKit.Accent : Color.white, cardW - 28f, 26f);   // the player's row: amber, same weight (bold cut its name)
            // the skip line, the card's last row (a strip of its own at the screen's foot sat on the debug line)
            MenuKit.Label(card, "ANY BUTTON:  SKIP", MenuKit.Tiny, new Vector2(0f, 1f), new Vector2(14f, -78f - n * 27f),
                TextAnchor.MiddleLeft, MenuKit.Dim, cardW - 28f, 26f);
            return canvas;
        }

        static string Clip(string s, int max)
        {
            if (string.IsNullOrEmpty(s) || max < 4 || s.Length <= max) return s ?? "";
            return s.Substring(0, max - 3).TrimEnd() + "...";
        }
    }
}
