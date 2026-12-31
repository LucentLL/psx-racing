using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;

namespace PSXRacing
{
    /// <summary>
    /// Race flow: countdown, per-car lap/progress tracking, positions, results.
    /// </summary>
    public class RaceManager : MonoBehaviour
    {
        public static RaceManager Instance { get; private set; }

        public TrackPath path;
        public int totalLaps = 3;
        public CarController playerCar;
        public List<CarController> allCars = new List<CarController>();

        public enum RaceState { Countdown, Racing, Finished }
        public RaceState State { get; private set; } = RaceState.Countdown;
        public float CountdownRemaining { get; private set; } = 4f;

        /// <summary>
        /// Waypoint index a SPRINT on a loop circuit finishes at, or -1 for a
        /// lap race. A delivery is a sprint ("pizza delivery routes should be
        /// sprints, not circuit races"): the customer's door is part-way round
        /// the lap, so instead of counting laps the race ends when the car
        /// reaches this station after crossing the line once. Set from
        /// RaceHandoff.DeliveryDropFraction in Start and never baked, so one
        /// scene serves lap races and sprints without a rebuild.
        /// </summary>
        public int sprintFinishIndex = -1;
        /// <summary>A sprint on a circuit is in progress. A route with ENDS is
        /// never one in this sense — its baked finish already is the door.</summary>
        public bool Sprint => sprintFinishIndex > 0 && path != null && !path.HasEnds;
        /// <summary>The grid was put down already moving and the race went
        /// live on frame one: no starter, no lights, no "GO!".</summary>
        public bool RollingStart { get; private set; }

        /// <summary>Earliest station a sprint may finish at: 40 m past the
        /// line at 4 m spacing. The lap detector fires on an ARRIVAL at index
        /// below 5, so a finish at 10 is five stations clear of it and can
        /// never share a frame with a crossing.</summary>
        public const int SprintFinishMinIndex = 10;
        /// <summary>Stations a sprint finish stays short of the line by. The
        /// lap detector arms on a DEPARTURE from index above n-6 — the last
        /// five stations — and eight leaves two clear between the finish and
        /// that window.</summary>
        public const int SprintFinishEndMargin = 8;

        /// <summary>
        /// Where a sprint of <paramref name="fraction"/> of a lap finishes on
        /// a loop of <paramref name="count"/> stations. Pure, so the self-test
        /// can walk every circuit and every fraction without a scene. Clamped
        /// into [SprintFinishMinIndex, count - SprintFinishEndMargin] so no
        /// fraction can put the door inside the lap-crossing window at either
        /// end. A loop too short to hold both margins gets -1: laps, no sprint.
        /// </summary>
        public static int SprintFinishIndexFor(int count, float fraction)
        {
            if (count <= SprintFinishMinIndex + SprintFinishEndMargin) return -1;
            int want = Mathf.RoundToInt(Mathf.Clamp01(fraction) * count);
            return Mathf.Clamp(want, SprintFinishMinIndex, count - SprintFinishEndMargin);
        }

        public class CarProgress
        {
            public CarController car;
            public int nearestIdx;
            /// <summary>The next checkpoint (TrackPath.gates) this car has to
            /// be driven through.</summary>
            public int gate;
            public int lap = 1;
            public bool crossedStartOnce;  // grid sits behind the line; first crossing starts lap 1
            public float progress;         // lap * length + distance along
            public float raceTime;
            public float lastLapTime;
            public float bestLapTime;
            public float lapStartTime;
            public bool finished;
            public float finishTime;
            /// <summary>Out of the race after a serious crash (RetireCar):
            /// never finishes, sorts behind every running car, shown DNF.</summary>
            public bool retired;
            /// <summary>Speed through the traps, km/h. Drag only.</summary>
            public float trapSpeedKmh;
        }

        readonly Dictionary<CarController, CarProgress> progressMap = new Dictionary<CarController, CarProgress>();
        public IReadOnlyDictionary<CarController, CarProgress> Progress => progressMap;

        /// <summary>Seconds the player spent actually sliding. RG2 charges tire,
        /// chassis and paint wear per second of drift; the LifeSim's wear math has
        /// always read this, but until now nothing wrote it, so drift wear was
        /// silently zero on every race.</summary>
        float playerDriftSeconds;
        /// <summary>The leg so far, for a QUIT that banks it (CareerDrive.BankQuitLeg).</summary>
        public float PlayerDriftSeconds => playerDriftSeconds;
        /// <summary>Drift wear should not accrue from the state flag alone — the
        /// machine can read Drifting while the car is nearly stopped.</summary>
        const float DriftWearMinSpeed = 4f;

        void Awake() => Instance = this;

        /// <summary>A CITY CHECKPOINT RACE (owner 2026-11-16: no barricades; any road between ordered gates), or null:
        /// the fixed-line race exactly as before. Set in Start (Checkpoints/CheckpointRace.TryBegin).</summary>
        CheckpointRace checkpoints;
        public CheckpointRace Checkpoints => checkpoints;
        /// <summary>The time trial just finished set this deck's best.</summary>
        public bool DeckNewBest { get; private set; }

        void Start()
        {
            // The handoff can RETIRE cars (a blacklist challenge is 1v1 on a grid
            // built for four), so the field has to settle before the progress
            // table is built from it.
            GetComponent<RaceHandoffApplier>()?.Apply(allCars);
            DriveTally.Begin();

            // The replay recorder, on the SETTLED field: Apply can retire
            // cars, and a recording of a car that is not racing is a car
            // parked on the grid for the whole replay.
            var replay = GetComponent<RaceReplay>();
            if (replay == null) replay = gameObject.AddComponent<RaceReplay>();
            replay.BeginRecording(allCars);

            // A delivery on a loop circuit is a SPRINT to a door part-way round
            // the lap. Decided after Apply because a reverse twin has just
            // turned the list round — the count is the same either way (the
            // self-test says so), but the decision belongs after the last
            // thing that touches the path.
            // A SPRINT ON A LOOP'S ROAD (TrackDef.sprintOf): the applier has
            // just rotated the list to its start and set where it finishes.
            if (path != null && !path.HasEnds && path.sprintFinish > 0)
                sprintFinishIndex = Mathf.Clamp(path.sprintFinish, SprintFinishMinIndex, path.Count - SprintFinishEndMargin);
            if (RaceHandoff.Delivery && path != null && !path.HasEnds)
                sprintFinishIndex = SprintFinishIndexFor(path.Count, RaceHandoff.DeliveryDropFraction);

            // A CITY CHECKPOINT RACE when the venue's route has a checkpoint file (PSX_CP_RACES): after the handoff
            // (a reverse twin is turned round), before the traffic. Null = the fixed-line race as before.
            checkpoints = CheckpointRace.TryBegin(this);
            // A SOLO RUN for the track boards: watched from the green (SoloRun; nothing for any other race).
            SoloRun.Attach(this);

            // Moving traffic, races and deliveries alike, on the final path
            // (the reverse twin has been turned round by now). It waits for
            // the green before anything moves.
            TrafficSystem.Begin(this);

            // ROLLING START: "it would be nice if pizza delivery race tracks
            // started with the car driving the speed limit, not turning on
            // ignition." The handoff says what speed; a DRAG-PRESENTATION
            // venue never rolls whatever it says, because it stages the field
            // abreast ON the line and the tree is the event. That is path.drag,
            // which the builder sets from TrackDef.IsDragEvent — so it covers
            // the two synthetic strips (out of the delivery pool anyway) AND
            // the Bogue bridge runs, which are real road with a drag start.
            bool rolling = RaceHandoff.RollingStartKmh > 0f && path != null && !path.drag;
            float rollingMps = RaceHandoff.RollingStartKmh / 3.6f;

            // Stagger the starters across the countdown so the grid does not fire
            // as one voice, and so the tach and the audio agree at lights-out.
            float startDelay = 0.25f;
            foreach (var car in allCars)
            {
                progressMap[car] = new CarProgress
                {
                    car = car,
                    nearestIdx = path.NearestIndex(car.transform.position)
                };
                if (rolling)
                {
                    // AFTER Apply: StageReversedGrid zeroes every car's velocity
                    // and reseats it, so the speed is written off the restaged
                    // transform.forward or a twin starts stopped, or backwards.
                    // BEFORE the first FixedUpdate: PizzaCargo seeds its
                    // velocity memory on its first tick, so a speed the car
                    // already has when the cargo wakes is not read as a 4.5 g
                    // shove across the seat — one written on the Racing
                    // transition a few frames later would be. Written for every
                    // car, not just the player's, so an AI grid rolls too if a
                    // delivery ever gets traffic; today deliveries are Solo.
                    car.SetRolling(rollingMps);
                    SetCarInputEnabled(car, true);
                    continue;   // no starter: the engine is already running
                }
                SetCarInputEnabled(car, false);

                var engine = car.GetComponent<EngineAudio>();
                // (race-flow 2, 12-13) behind the loading screen nobody hears a starter: RaceFlow cranks the
                // field when its screen lifts, on this same stagger (RaceFlow.StartEngines)
                if (engine != null && !RaceFlow.WillStartEngines(rolling)) engine.PlayStartup(startDelay);
                // Inside the countdown whatever the field: 0.3 s apart for
                // four, closer for eight (the last cranked at 2.35 s of 3).
                startDelay += Mathf.Min(0.3f, 1.8f / Mathf.Max(1, allCars.Count));
            }

            if (rolling)
            {
                // Live on frame one. Zero countdown rather than a short one:
                // the car is doing the limit, and every second of Countdown is
                // a second of PlayerCarInput's no-driver branch holding 30%
                // brake on a car that is supposed to be moving. The engine
                // loops are already running (EngineAudio.MakeLoop) — "already
                // started" is nothing more than not playing the starter clip.
                RollingStart = true;
                State = RaceState.Racing;
                CountdownRemaining = 0f;
                foreach (var p in progressMap.Values) p.lapStartTime = Time.time;
                PizzaCargo.Instance?.ForgetMotion();
            }

            // THE TITLE SCREEN takes the race over (a cold boot only).
            TitleScreen.Attach(this);
            // NEW GAME's drive out of the tunnel (NewGameIntro.Launch only).
            NewGameIntro.Attach(this);
            // A TAPE on the VCR at home takes the race over; a career race
            // gets SAVE TO TAPE (TapePlayback, 2026-11-16).
            TapePlayback.Attach(this);
            // THE OPENING (2026-12-13): a loading screen until the world is whole, the grid's overview,
            // then the countdown (RaceFlow; LAB row "raceflow"). Last: it reads what the three above set.
            RaceFlow.Attach(this);
        }

        /// <summary>While this answers true the countdown waits where it is:
        /// a city race's course still being built (CityWorld.PreloadCourse).
        /// Cleared with the race.</summary>
        public static System.Func<bool> HoldCountdown;

        void OnDestroy() { HoldCountdown = null; LaunchGrid.Drop(this); }

        void Update()
        {
            // A tape is not a race: no countdown, no laps, no continue keys.
            if (TapePlayback.Active) return;
            if (State == RaceState.Countdown && HoldCountdown != null && HoldCountdown()) return;
            if (State == RaceState.Countdown && LaunchGrid.Tick(this)) return;   // staging: the pedals are alive, the count waits
            CountdownRemaining -= Time.deltaTime;
            StepHeldReset();
            if (State == RaceState.Countdown)
            {
                if (CountdownRemaining <= 1f) // race goes live; "GO!" shows for ~1 more second
                {
                    State = RaceState.Racing;
                    foreach (var car in allCars) SetCarInputEnabled(car, true);
                    LaunchGrid.Go(this);
                    foreach (var p in progressMap.Values) p.lapStartTime = Time.time;
                    PlanIncident();
                }
                return;
            }

            // While a replay plays the cars are the replay's: no laps counted,
            // no standings moved, and the continue keys stand down — for the
            // frame after it ends as well, because the touch CONTINUE that
            // exits the replay reports pressed for two frames and would
            // otherwise also send the player home.
            if (RaceReplay.Playing || Time.frameCount <= RaceReplay.EndedFrame + 1) return;

            if (State == RaceState.Racing && playerCar != null && playerCar.Drifting &&
                Mathf.Abs(playerCar.forwardSpeed) > DriftWearMinSpeed)
                playerDriftSeconds += Time.deltaTime;

            foreach (var p in progressMap.Values)
            {
                if (p.finished || p.retired) continue;
                p.raceTime += Time.deltaTime;
                // A checkpoint race: its own gates, laps, finish and ruler (progress = total - remaining)
                if (checkpoints != null) { checkpoints.Step(p); continue; }

                int prev = p.nearestIdx;
                p.nearestIdx = path.NearestIndex(p.car.transform.position, prev);

                // A strip — or a point-to-point stage — is decided by a
                // DISTANCE, not a lap count. There is no line to cross twice
                // and no rolling start to detect: the clock runs from the
                // green and stops at the traps (or the stage finish).
                if (path.HasEnds)
                {
                    int at = p.nearestIdx;
                    if (path.gates != null && p.car == playerCar) at = GateClamp(p);
                    p.progress = at * path.spacing;
                    if (path.finishIndex > 0 && at >= path.finishIndex)
                    {
                        p.finished = true;
                        p.finishTime = p.raceTime;
                        p.trapSpeedKmh = Mathf.Abs(p.car.speedKmh);
                        OnCarFinished(p);
                    }
                    continue;
                }

                // Lap line crossing: jump from the last few waypoints to the first few
                int n = path.Count;
                if (prev > n - 6 && p.nearestIdx < 5)
                {
                    if (!p.crossedStartOnce)
                    {
                        p.crossedStartOnce = true;      // rolling start from the grid
                        p.lapStartTime = Time.time;
                    }
                    else
                    {
                        p.lastLapTime = Time.time - p.lapStartTime;
                        if (p.bestLapTime <= 0f || p.lastLapTime < p.bestLapTime) p.bestLapTime = p.lastLapTime;
                        p.lapStartTime = Time.time;
                        p.lap++;
                        if (p.lap > totalLaps)
                        {
                            p.finished = true;
                            p.finishTime = p.raceTime;
                            OnCarFinished(p);
                        }
                    }
                }
                else if (p.nearestIdx > n - 6 && prev < 5 && p.crossedStartOnce)
                {
                    // Crossed the line backwards. Back over it on lap 1 is back
                    // on the grid side of it, and the first crossing is owed
                    // again — otherwise a car could cross, reverse twenty
                    // metres, and stand at index n-3, past a finish clamped to
                    // n-8, having driven nowhere.
                    //
                    // That used to be a SPRINT-only rule, and the lap race got
                    // the lap floor instead — which does nothing on lap 1,
                    // because the floor IS 1. So a car spun round early and
                    // driven back over the line kept `crossedStartOnce`, and
                    // the next honest forward crossing was spent on the lap
                    // counter rather than on re-arming the first one: a whole
                    // lap in hand, gone. "Even though I turned around, I was a
                    // lap behind." A car that undoes its first crossing owes it
                    // again whatever kind of race this is.
                    if (p.lap <= 1) { p.crossedStartOnce = false; p.lapStartTime = Time.time; }
                    else p.lap = Mathf.Max(1, p.lap - 1);
                }

                // THE DOOR. A sprint ends at a station rather than a lap count:
                // past the finish index, having crossed the line once — the
                // grid sits at n-7, which is "past" every index, and must not
                // finish on frame one. After the crossing block, so the frame
                // that crosses (index below 5) can never also be the frame
                // that finishes (index 10 or more).
                if (Sprint && p.crossedStartOnce && p.nearestIdx >= sprintFinishIndex)
                {
                    p.finished = true;
                    p.finishTime = p.raceTime;
                    OnCarFinished(p);
                }

                p.progress = (p.lap - (p.crossedStartOnce ? 0 : 1)) * path.TotalLength
                             + p.nearestIdx * path.spacing;
            }

            RecomputePositions();
            if (State == RaceState.Racing) DriveTally.Speed(playerCar);

            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool touchContinue = TouchControls.Instance != null &&
                                 TouchControls.Instance.ContinuePressed;

            // A pad had no way off the results screen at all: R and the touch
            // RESET button were the only two continues, so a controller player
            // who finished a race was simply stranded there.
            // Not Start: that is the pause toggle, and having it also advance
            // the results screen would mean one press did two things.
            bool padContinue = pad != null && pad.buttonSouth.wasPressedThisFrame &&
                               !PauseMenu.IsOpen;
            // The results' own page (RaceResults): its button, and the keys a page is left with.
            bool pageOn = RaceResults.TakePress() || RaceResults.Open && kb != null && !PauseMenu.IsOpen &&
                          (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame);
            if (State == RaceState.Finished &&
                ((kb != null && kb.rKey.wasPressedThisFrame) || touchContinue || padContinue || pageOn))
            {
                if (RaceResults.Holds(this)) return;
                // From the LifeSim, R returns home with the result in the
                // mailbox; standalone it just restarts the race as before.
                if (RaceHandoff.FromLifeSim)
                    SceneManager.LoadScene(0);
                else
                    SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            }
        }

        /// <summary>CHECKPOINTS (a deck run's TrackPath.gates): recorded, never
        /// a brake on the standings. A checkpoint counts when the car's TRACKED
        /// index reaches it while the car is on that checkpoint's floor (within
        /// <see cref="GateRiseM"/> in height) - no distance across, because a
        /// driver cuts the inside of every end turn and the line is the
        /// autopilot's, not the player's. The ranked progress is the tracked
        /// index, the same reckoning as the rivals'. Nothing can be skipped by
        /// it: the tracker only ever searches a short window round where the car
        /// was, so it cannot hop to another floor or to the way down.
        /// (2026-10-06, owner: "first to the top" and still shown 4th - a
        /// capped progress at a checkpoint judged 8 m off the line held him
        /// there; before that, a checkpoint judged on one frame did the same.)</summary>
        int GateClamp(CarProgress p)
        {
            var g = path.gates;
            float y = p.car.transform.position.y;
            while (p.gate < g.Length && p.nearestIdx >= g[p.gate] && Mathf.Abs(y - path.GetPoint(g[p.gate]).y) < GateRiseM) p.gate++;
            return p.nearestIdx;
        }
        const float GateRiseM = 2.5f;

        /// <summary>The checkpoint race's finish (its gates, not this path's index).</summary>
        internal void FinishCar(CarProgress p) => OnCarFinished(p);

        void OnCarFinished(CarProgress p)
        {
            if (p.car == playerCar)
            {
                State = RaceState.Finished;

                // THE FLAG DOES NOT TAKE THE WHEEL.
                //
                // It used to: the line was SetCarInputEnabled(playerCar, false),
                // which drops into PlayerCarInput's no-driver branch — steering
                // unwound to centre, throttle cut, 30% of brake held, the lever
                // on once it was under walking pace. That branch is right for
                // the cases it was written for (the driver has got OUT: a pump,
                // a drive-thru, a venue, the town edge), and wrong for this one,
                // because here the player is still in the car, still looking at
                // the road, and still doing whatever they crossed the line
                // doing. A stage flag comes up at 200 km/h with a hairpin
                // behind it; a drag finish is the traps, with the bridge still
                // to run out. Handing those back to nobody is the game driving
                // the car into the scenery while the player watches the sheet.
                //
                // So the shutdown is the PLAYER'S. Wheel, pedals, lever, gears,
                // all of it, until they press continue. Nothing is scored past
                // this point — every figure the LifeSim banks is stamped in the
                // lines below, on this frame — so the road past the flag costs
                // nothing and belongs to the driver. The car still parks itself
                // when it stops: CarController's park hold latches half a
                // second after it comes to rest with no pedal on it.
                //
                // What DOES stand down is the pair of keys that now mean two
                // things at once — R and pad X are the results screen's
                // continue and replay (see PlayerCarInput and RaceReplay), so
                // the respawn they also carry yields here rather than firing
                // alongside them.

                // Stamp the result for the LifeSim. Harmless standalone.
                RaceHandoff.ResultReady = true;
                RaceHandoff.FinishPos = GetPosition(playerCar);
                if (TeamRace.On) RaceHandoff.ClubPlaces = TeamRace.Places(this);
                RaceHandoff.FieldSize = allCars.Count;
                RaceHandoff.RaceTimeSeconds = p.finishTime;
                SoloRun.Stamp(p);
                // A deck run alone is a TIME TRIAL: its best, per deck.
                var deckVenue = TrackCatalog.At(RaceHandoff.TrackIndex);
                if (deckVenue != null && deckVenue.IsDeckRun && RaceHandoff.Solo)
                    DeckNewBest = PSXRacing.City.DeckRun.OfferBest(deckVenue.deckWay, deckVenue.deckLeg, p.finishTime);
                // On a strip the ET IS the lap: there is one run and its time is
                // the whole result, so it goes in the field the LifeSim already
                // reports as the headline number rather than staying blank.
                // A sprint is one run too: its ET is the headline and its
                // distance is the door's station, not the lap count — a 0.7-lap
                // drop that banked three laps of odometer, wear and fuel
                // fallback would be paying for a race that never happened.
                bool oneRun = path.HasEnds || Sprint;
                RaceHandoff.BestLapSeconds = oneRun ? p.finishTime : p.bestLapTime;
                RaceHandoff.TrapSpeedKmh = p.trapSpeedKmh;
                RaceHandoff.MetersDriven = path.HasEnds
                    ? path.finishIndex * path.spacing
                    : Sprint ? sprintFinishIndex * path.spacing
                             : totalLaps * path.TotalLength;
                // A checkpoint race: what was actually driven (any road), not the suggested route (PSX_CP_ODOMETER)
                if (checkpoints != null && CheckpointFile.On("PSX_CP_ODOMETER"))
                    RaceHandoff.MetersDriven = checkpoints.Odometer(playerCar);
                RaceHandoff.DriftSeconds = playerDriftSeconds;
                RaceHandoff.BurnoutSeconds = playerCar != null ? playerCar.GridBurnSeconds : 0f;
                // DamageScore, HardHits, the bump stops and (R0a) the located
                // hardest hit and what was rolled at it - one writer for both exits.
                CrashStopGap.StampHandoff(playerCar.GetComponent<CollisionResponder>());

                // What the customer is about to open. Stamped like the tank is
                // stamped, and for the same reason: the cargo is the only thing
                // that actually knows, and re-deriving it from the impact tally
                // back in the menu would be answering a question the simulation
                // already answered.
                // BoxCount, not just the instance. A cargo whose prefabs
                // failed to load is a component with no boxes in it, and its
                // Condition is a truthful 1.0 about nothing — stamping that
                // would override the damage model with "perfect" and make every
                // delivery in a broken build pay full whack.
                if (PizzaCargo.Instance != null && PizzaCargo.Instance.BoxCount > 0)
                {
                    // What is still edible, and what THAT looks like (2026-10-02).
                    RaceHandoff.CargoConsumable = PizzaCargo.Instance.Consumable;
                    RaceHandoff.CargoBoxes = PizzaCargo.Instance.BoxCount;
                    RaceHandoff.CargoCondition = PizzaCargo.Instance.EdibleCondition;
                    RaceHandoff.CargoImpacts = PizzaCargo.Instance.Impacts;
                    RaceHandoff.CargoReported = true;
                }

                // The tank is MEASURED, not re-derived. A car that pulled into
                // the forecourt on lap two covered the same distance as one that
                // did not and is carrying a completely different amount of fuel,
                // so the odometer is no longer able to answer this question.
                var tank = playerCar.GetComponent<FuelTank>();
                if (tank != null)
                {
                    RaceHandoff.EndFuelPct = tank.percent;
                    RaceHandoff.FuelReported = true;
                }
                // And what it cost to run it that hard. Measured, never
                // re-derived: there is no honest "average overheat per km".
                EngineTemp.StampResult(playerCar);
                // FuelSpent is accumulated by the pumps as the money is taken,
                // not stamped here. Reading a static counter at the flag meant a
                // strip — which has no pumps, so no pump ever ran to clear
                // it — reported the previous circuit's fuel bill as its own.
            }
            else
            {
                // And the field shuts down along its own road rather than
                // stopping dead where it happens to be. `driving = false` is
                // the GRID pose — no steering, 40% of brake — which is right
                // for a car being held on the line and wrong for one doing
                // 180 km/h past the flag: it goes straight on at the first
                // corner and parks across it. That never showed before because
                // the player was being braked to a halt by the same event;
                // now they are still driving, and what they drive into is
                // this.
                var ai = p.car.GetComponent<AIDriver>();
                if (ai != null) ai.ShutDown();
            }
        }

        void SetCarInputEnabled(CarController car, bool enabled)
        {
            var player = car.GetComponent<PlayerCarInput>();
            if (player != null) player.inputEnabled = enabled;
            var ai = car.GetComponent<AIDriver>();
            if (ai != null) ai.driving = enabled;
        }

        // Positions are recomputed once per frame into a cache. The HUD asks for
        // them every frame, and a LINQ OrderBy per call allocated an enumerator,
        // a sorted buffer and a list each time.
        readonly List<CarProgress> sortBuffer = new List<CarProgress>();
        readonly Dictionary<CarController, int> positionCache = new Dictionary<CarController, int>();
        // Compared in three stages rather than with a single blended key. The
        // obvious "float.MaxValue - finishTime" trick silently collapses: at that
        // magnitude a float cannot represent the subtraction, so every finisher
        // compares exactly equal and the final standings come out arbitrary.
        static readonly Comparison<CarProgress> ByProgress = (a, b) =>
        {
            if (a.retired != b.retired) return a.retired ? 1 : -1;
            if (a.retired) return b.progress.CompareTo(a.progress);
            if (a.finished != b.finished) return a.finished ? -1 : 1;
            if (a.finished) return a.finishTime.CompareTo(b.finishTime);
            return b.progress.CompareTo(a.progress);
        };

        void RecomputePositions()
        {
            sortBuffer.Clear();
            foreach (var p in progressMap.Values) sortBuffer.Add(p);
            sortBuffer.Sort(ByProgress);
            // a checkpoint race holds two cars within 4 m in their order unless the swap lasts 0.4 s
            if (checkpoints != null) checkpoints.StabilizeOrder(sortBuffer);
            for (int i = 0; i < sortBuffer.Count; i++) positionCache[sortBuffer[i].car] = i + 1;
        }

        /// <summary>1-based race position of a car, from this frame's cache.</summary>
        public int GetPosition(CarController car) =>
            positionCache.TryGetValue(car, out int pos) ? pos : GridPlace(car);

        /// <summary>The car is out of the race.</summary>
        public bool IsRetired(CarController car) => car != null && progressMap.TryGetValue(car, out var p) && p.retired;

        /// <summary>Before GO nothing has been counted yet, and everybody read POS 1: a place on the grid is the cars standing ahead.</summary>
        int GridPlace(CarController car)
        {
            int n = 1;
            if (car != null)
                foreach (var c in allCars)
                    if (c != null && c != car && c.isActiveAndEnabled && Vector3.Dot(c.transform.position - car.transform.position, car.transform.forward) > 0.3f) n++;
            return n;
        }

        /// <summary>
        /// A racer out of the race: "one serious crash can take a car out of
        /// racing condition" (owner, 2026-09-26). AI only - the player's damage
        /// is the LifeSim's business after the flag. The car coasts to a stop
        /// on its own line (AIDriver.ShutDown's roll), is never respawned, and
        /// drops behind every running car in the order.
        /// </summary>
        public void RetireCar(CarController car)
        {
            if (car == null || car == playerCar || State != RaceState.Racing) return;
            if (!progressMap.TryGetValue(car, out var p) || p.finished || p.retired) return;
            p.retired = true;
            var ai = car.GetComponent<AIDriver>();
            if (ai != null) ai.Retire();
            RetiredCount++;
            LastRetired = car;
            // where, and whether it was the race's planned incident: an exe test run can tell a planned retirement
            // from a car that ran off by itself (stage round 3, the Little Switzerland crash spots)
            int wpAt = path != null && path.Count > 0 ? path.NearestIndex(car.transform.position) : -1;
            var resp = car.GetComponent<CollisionResponder>();
            // (traffic faults 11-30) and on what: the hardest hit (speed, into what) and the damage total, at race time
            Debug.Log("[Race] " + car.name + " retired after a serious crash at wp " + wpAt + (ai != null && ai.MistakeRecent ? " (its planned mistake)" : " (not planned)") +
                      (resp != null ? $" | worst hit {resp.WorstHit:0.0} m/s into {resp.WorstHitWhat ?? "-"}, damage {resp.DamageScore:0.0}, race time {p.raceTime:0.0} s" +
                                        (resp.Hits != null ? $", really lost at most {resp.Hits.LostMost:0.0} m/s at once" : "") +
                                        (CollisionResponder.TraceStayOn ? " | scrape damage from " + resp.StayDamageTop() : "") : ""));
        }

        /// <summary>R1a part 2 (DamageRules): the player's car cannot go on. A
        /// DNF while the race goes on: it sorts behind every running car, its
        /// clock stops, and the leave row is the tow.</summary>
        public void RetirePlayer()
        {
            if (playerCar == null || State != RaceState.Racing) return;
            if (!progressMap.TryGetValue(playerCar, out var p) || p.finished || p.retired) return;
            p.retired = true;
            PlayerOut = true;
            Debug.Log("[Race] the player's car cannot go on: DNF");
            // THE ARCADE (ArcadeDamage, FULL): no tow and no career to carry
            // it - the race is over for the player, stamped DNF, and continue
            // goes back to the front end's RESULT. A career race goes on.
            if (ArcadeDamage.DnfEndsRace)
            {
                State = RaceState.Finished;
                CrashStopGap.StampHandoff(playerCar.GetComponent<CollisionResponder>());
                RaceHandoff.ResultReady = true;
                RaceHandoff.FinishPos = 0;
                RaceHandoff.FieldSize = allCars.Count;
                RaceHandoff.RaceTimeSeconds = 0f;
                RaceHandoff.BestLapSeconds = 0f;
                ArcadeDamage.Dnf = true;
                Debug.Log("[Race] arcade: the DNF ends the player's race");
            }
        }
        public bool PlayerOut { get; private set; }

        /// <summary>Fix pass 1 (the debug bench put a FAIL right mid-race): the
        /// player's car is back in the race.</summary>
        public void ReinstatePlayer()
        {
            if (playerCar == null || !PlayerOut) return;
            if (progressMap.TryGetValue(playerCar, out var p) && !p.finished) p.retired = false;
            PlayerOut = false;
            Debug.Log("[Race] the debug bench put the player's car right: back in the race");
        }

        /// <summary>How many rivals are out this race, and the latest - for
        /// the HUD's notice.</summary>
        public int RetiredCount { get; private set; }

        /// <summary>
        /// THE RACE'S INCIDENT (owner, 2026-09-27): "Maybe 50% of races a racer
        /// gets damaged to the point of exiting ... more tension if it happens
        /// later." Rolled once at the green: in IncidentChance of races one
        /// rival is handed a driver error (AIDriver.PlanMistake) at a point
        /// between 20% and 88% of the distance, drawn toward the end (the square
        /// root of a uniform draw). Whether it ends the car's race is the
        /// physics': a mistake into open run-off only costs it time.
        /// </summary>
        void PlanIncident()
        {
            var rivals = new List<AIDriver>();
            foreach (var c in allCars)
            {
                if (c == null || c == playerCar) continue;
                var ai = c.GetComponent<AIDriver>();
                if (ai != null && !TeamRace.Mate(c)) rivals.Add(ai);   // (clubs152: not one of his own club)
            }
            // No planned error in a parking deck: running wide in an aisle is
            // the down lane, with the leaders in it.
            if (path != null && path.gates != null) return;
            if (rivals.Count == 0 || UnityEngine.Random.value >= IncidentChance) return;
            var who = rivals[UnityEngine.Random.Range(0, rivals.Count)];
            float at = Mathf.Lerp(0.2f, 0.88f, Mathf.Sqrt(UnityEngine.Random.value));
            who.PlanMistake(at);
            Debug.Log($"[Race] {who.name} will make a mistake {at * 100f:0}% of the way in");
        }
        // 0.65, not the owner's 0.5: about a third of planned mistakes are saved
        // (a car that runs wide onto open run-off and rejoins), so this lands
        // near half of races with a rival out.
        public const float IncidentChance = 0.65f;

        /// <summary>How far through its race a car is, 0 to 1: a stage's or a
        /// sprint's distance to the finish, a circuit's laps.</summary>
        public float RaceFraction(CarController car)
        {
            var p = GetProgress(car);
            if (p == null || path == null) return 0f;
            if (checkpoints != null) return checkpoints.RaceFraction(car);
            // PSX_RACEFRACTION_FIX=1: a fixed-line LOOP counts the lap the grid starts behind (progress is a lap
            // ahead after the first crossing), so mistakes and the retire grace fired a lap early (lane B)
            if (!path.HasEnds && !Sprint && RaceFractionFix)
            {
                float t2 = totalLaps * path.TotalLength;
                return t2 > 1f ? Mathf.Clamp01((p.progress - path.TotalLength) / t2) : 0f;
            }
            float total = path.HasEnds ? (path.finishIndex > 0 ? path.finishIndex : path.Count) * path.spacing
                        : Sprint ? sprintFinishIndex * path.spacing
                        : totalLaps * path.TotalLength;
            return total > 1f ? Mathf.Clamp01(p.progress / total) : 0f;
        }
        public CarController LastRetired { get; private set; }
        /// <summary>PSX_RACEFRACTION_FIX: default OFF until a watched loop race shows the mistakes at their share.</summary>
        static readonly bool RaceFractionFix = System.Environment.GetEnvironmentVariable("PSX_RACEFRACTION_FIX") == "1";

        public CarProgress GetProgress(CarController car) =>
            progressMap.TryGetValue(car, out var p) ? p : null;

        /// <summary>
        /// Metres between a car and its finish, for the HUD's "DROP 640 m":
        /// the baked finish on a route with ends, the door on a circuit
        /// sprint, and -1 on a lap race, which has no one line to measure to.
        ///
        /// Off the same progress the standings sort by, so the number on the
        /// HUD falls exactly as fast as the position table thinks it does.
        /// That progress is NOT zero at the line: on the grid it is a lap less
        /// the stations back to the grid (index n-7 on the lap before the
        /// crossing), after the crossing it is a lap plus the index — so the
        /// lap term carries the difference and one expression covers both
        /// sides of the line.
        /// </summary>
        public float RemainingToFinishM(CarProgress p)
        {
            if (p == null || path == null) return -1f;
            if (checkpoints != null) return checkpoints.RemainingToFinish(p.car);
            if (path.HasEnds)
                return path.finishIndex > 0 ? path.finishIndex * path.spacing - p.progress : -1f;
            if (Sprint)
                return path.TotalLength + sprintFinishIndex * path.spacing - p.progress;
            return -1f;
        }

        /// <summary>
        /// Put a car back in the middle of the road, facing the way the road
        /// goes — and somewhere it can actually drive away from.
        ///
        /// The nearest waypoint IS the centre of the road, so that part was
        /// always right. What was missing is that the nearest waypoint is also
        /// the nearest waypoint to whatever the car got stuck ON: a pier, a
        /// barrier end, another car, a block of concrete beside the line. The
        /// old version dropped the car there regardless, so recovering from
        /// those spots handed the car straight back into them, and the player
        /// experienced the unstick as doing nothing. It now walks FORWARD along
        /// the line until it finds a clear station, which is also the direction
        /// the player wants to be pointed in.
        /// </summary>
        /// <summary>Every recovery, for the race harness: the car, the stations
        /// walked forward before a clear one (-1: none was, seated on the
        /// centreline anyway) and the lane offset asked for.</summary>
        public static event System.Action<CarController, int, float> Respawned;
        readonly Dictionary<CarController, Vector3> lastRespawnAt = new Dictionary<CarController, Vector3>();
        readonly Dictionary<CarController, (int idx, float time, int repeats)> lastRespawn =
            new Dictionary<CarController, (int idx, float time, int repeats)>();

        const float RespawnRacerClearM = 9f;

        /// <summary>THE PLAYER'S OWN RESET MAY WAIT FOR A GAP (airace2): up to this long (s), then he goes back whatever comes. 0, no
        /// wait at all, since 12-26: what comes passes through him (<see cref="ResetPass"/>), which was as safe (40 resets in front of
        /// the field, nobody hit him) and costs him no standing time. The wait was 2.5 s: put that here and it is back, with its
        /// line on the screen (the race check's arm J1 drives with it).</summary>
        public static float PlayerRejoinHoldS = 0f;
        CarController rejoinCar; float rejoinUntil;
        /// <summary>The race's line further from him than this (m) is not the road he goes back on (a checkpoint race: he drives where
        /// he likes, and goes back on the street under him): nothing to wait for there.</summary>
        const float RejoinOffLineM = 40f;
        /// <summary>For the harness: how often his reset waited, and the longest wait (s).</summary>
        public static int ResetWaitCount { get; private set; }
        public static float ResetWaitLongestS { get; private set; }
        /// <summary>The reset was asked for and waits for a gap: the HUD says so. With a free road it is done at once, as before.</summary>
        public bool ResetWaits => rejoinCar != null;

        /// <summary>DriveSession.Respawn asks before it moves the player: true = not yet, it is done as soon as the road is free.</summary>
        internal bool HoldsReset(CarController car)
        {
            if (!AIDriver.PlayerRejoinOn || PlayerRejoinHoldS <= 0f || car == null || car != playerCar || path == null || path.Count == 0 || State != RaceState.Racing) return false;
            if (!SomebodyComing(car)) return false;
            if (rejoinCar != car) { rejoinCar = car; rejoinUntil = Time.time + PlayerRejoinHoldS; ResetWaitCount++; ResetPass.Waiting(car); }
            return true;
        }

        bool SomebodyComing(CarController car)
        {
            int idx = path.NearestIndex(car.transform.position, progressMap.TryGetValue(car, out var p) ? p.nearestIdx : -1);
            Vector3 at = path.GetPoint(idx), off = at - car.transform.position; off.y = 0f;
            if (off.sqrMagnitude > RejoinOffLineM * RejoinOffLineM) return false;
            AIDriver.RejoinLook(car, path);
            return AIDriver.RejoinDanger(car, path, idx, at) > 0;
        }

        void StepHeldReset()
        {
            if (rejoinCar == null) return;
            if (State == RaceState.Racing && Time.time < rejoinUntil && SomebodyComing(rejoinCar)) return;
            var c = rejoinCar; rejoinCar = null;
            float waited = PlayerRejoinHoldS - (rejoinUntil - Time.time);
            if (waited > ResetWaitLongestS) ResetWaitLongestS = waited;
            if (State == RaceState.Racing && !CarOut.Is(c)) DriveSession.RespawnNow(c, waited);   // (wrecked while it waited: it stays, CarOut)
        }

        bool RacerNear(CarController car, Vector3 at, float r)
        {
            foreach (var o in allCars)
                if (o != null && o != car && (o.transform.position - at).sqrMagnitude < r * r) return true;
            return false;
        }

        int putBackLines;
        /// <summary>A line per car put back (the first 80 of a race), with the nearest other racer and its speed: the logs of 12-24
        /// show two rivals into each other at 95 mph 4 m apart, and could not say whether one had just been set down there.</summary>
        void SayPutBack(CarController car, int wp, string why)
        {
            if (++putBackLines > 80) return;
            float best = float.MaxValue, v = 0f; string who = "-";
            foreach (var o in allCars)
            {
                if (o == null || o == car || o.Body == null) continue;
                float d = (o.transform.position - car.transform.position).magnitude;
                if (d < best) { best = d; who = o.name; v = o.Body.linearVelocity.magnitude * 3.6f; }
            }
            Debug.Log($"[Race] {car.name} put back on the road at wp {wp} ({why}); nearest racer {who} {(best < 1e6f ? best : 0f):0} m away at {v:0} km/h");
        }

        /// <summary>For CheckpointRace's own respawns: the harness hears of every one.</summary>
        internal void RaiseRespawned(CarController car, int step, float lat) => Respawned?.Invoke(car, step, lat);

        /// <param name="byKey">The player's own reset (DriveSession): the walk as he gets it, also where an autopilot sits in his car
        /// (a test drive).</param>
        public void RespawnCar(CarController car, bool byKey = false)
        {
            if (car == null || path == null || path.Count == 0) return;
            // A checkpoint race: the car's own road (an AI) or the graph under it (the player)
            if (checkpoints != null && checkpoints.HandlesRespawn)
            {
                if (car == playerCar) Debug.Log("[Race] " + car.name + " put back on the road (" + DriveSession.Why + ")");
                checkpoints.Respawn(car);
                return;
            }
            int start = path.NearestIndex(car.transform.position,
                progressMap.TryGetValue(car, out var p0) ? p0.nearestIdx : -1);
            RespawnOn(car, path, start, byKey);
        }

        /// <summary>The forward walk for a clear station (RespawnCar's), on any path: the race's, or in a checkpoint
        /// race an AI's own routed road.</summary>
        /// <returns>False: nothing was moved, the rival waits for a gap in what is coming (AIDriver.Rejoin).</returns>
        internal bool RespawnOn(CarController car, TrackPath path, int start, bool byKey = false)
        {
            if (car == null || path == null || path.Count == 0) return false;
            progressMap.TryGetValue(car, out var p);
            bool own = path == this.path;

            // Roughly 60 m of line at 4 m stations, then give up and take the
            // nearest one anyway: a car left where it is would be worse than a
            // car put back somewhere imperfect.
            // A rival on a two-way road goes back in ITS LANE, and looks
            // further for room: put back on the centreline it sat half in the
            // oncoming lane, boxed in by traffic queued both ways, and crawled
            // there until the next recovery put it back in the same spot.
            var ai = byKey ? null : car.GetComponent<AIDriver>();
            float lat = ai != null ? ai.RecoveryLateral : 0f;
            int Search = lat != 0f ? 25 : 15;
            int n = path.Count;
            // Recovered HERE again, and soon: the clear station it got last
            // time is not one it can drive away from (Mount Mitchell: put back
            // on the same waypoint nineteen times, every four seconds, to the
            // end of the race). Each repeat starts the walk three stations on.
            int skip = 0;
            // (a checkpoint race swaps an AI's routed road, so there the same spot is judged by position: 24 m)
            bool samePlace = false;
            int repeats = 0;
            if (ai != null && lastRespawn.TryGetValue(car, out var last) && Time.time - last.time < 20f)
            {
                repeats = last.repeats;
                samePlace = own ? Mathf.Abs(path.Wrap(start - last.idx + n / 2) - n / 2) <= 6
                                : lastRespawnAt.TryGetValue(car, out var lp) && (lp - path.GetPoint(start)).sqrMagnitude < 24f * 24f;
            }
            if (samePlace) skip = Mathf.Min(repeats + 1, 8) * 3;
            // (cityai round 6) a car held behind a standing one: from past that car (AIDriver.RecoveryAheadM)
            if (ai != null && ai.RecoveryAheadM > 0f) skip = Mathf.Max(skip, Mathf.CeilToInt(ai.RecoveryAheadM / Mathf.Max(path.spacing, 0.5f)));
            // (airace2) A RIVAL GOES BACK WHERE NOBODY IS COMING (AIDriver.Rejoin): round 0 wants a station every racer and
            // every traffic car behind it could still stop for, round 1 only the racers, round 2 is the walk as it was. While
            // round 0 finds none, the rival waits where it is for a few seconds and asks again.
            bool look = ai != null && AIDriver.RejoinOn;
            if (look) AIDriver.RejoinLook(car, path);
            bool heldBefore = lastRespawn.TryGetValue(car, out var before);
            lastRespawnAt.TryGetValue(car, out var beforeAt);
            lastRespawn[car] = (start, Time.time, skip / 3);
            lastRespawnAt[car] = path.GetPoint(start);
            for (int round = look ? 0 : 2; round <= 2; round++)
            {
            if (look && round > 0 && ai.RejoinWait(round == 1))
            {
                if (heldBefore) { lastRespawn[car] = before; lastRespawnAt[car] = beforeAt; }
                else { lastRespawn.Remove(car); lastRespawnAt.Remove(car); }
                return false;
            }
            for (int step = skip; step <= Search + skip; step++)
            {
                int raw = start + step;
                int idx = path.Wrap(raw);
                Vector3 at = path.GetPoint(idx) + Vector3.Cross(Vector3.up, path.GetTangent(idx)).normalized * lat;
                if (round < 2 && AIDriver.RejoinDanger(car, path, idx, at) > round) continue;
                if (!DriveSession.TryPlace(car, at, path.GetRotation(idx))) continue;
                // Nor on top of another racer: the clearance box is shrunk for
                // kerbs, and two cars recovered together landed 4 m apart,
                // touching, and were recovered again.
                if (RacerNear(car, at, RespawnRacerClearM)) continue;
                if (p != null)
                {
                    // The walk went THROUGH waypoint 0, which is a line
                    // crossing the detector in Update can never see: it
                    // compares this frame's index with last frame's, and this
                    // overwrites last frame's. A car unstuck off the grid onto
                    // the far side of the line would otherwise owe a first
                    // crossing it can no longer make — and a sprint, which
                    // finishes only after that crossing, could never end.
                    if (own && checkpoints == null && !path.HasEnds && raw >= n && !p.crossedStartOnce)
                    {
                        p.crossedStartOnce = true;
                        p.lapStartTime = Time.time;
                    }
                    if (own) p.nearestIdx = idx;
                }
                bool coming = look && round == 2 && AIDriver.RejoinDanger(car, path, idx, at) > 0;
                if (look) ai.Rejoined(coming);
                SayPutBack(car, idx, (ai != null ? ai.LastRecoveryWhy : DriveSession.Why) + (look && ai.RejoinLastS > 0.05f ? $", waited {ai.RejoinLastS:0.0} s" : "") + (coming ? ", no gap" : ""));
                Respawned?.Invoke(car, step, lat);
                return true;
            }
            }
            if (look) ai.Rejoined(false);

            // Seated on the waypoint itself — the road datum, RoadLift under the
            // tarmac, so the car lands 0.28 m over it. ResetTo's own probe from
            // six metres up would take the first surface under that: a deck
            // crossing overhead, or the hillside over a tunnel.
            car.ResetTo(path.GetPoint(start), path.GetRotation(start), seated: true);
            if (p != null && own) p.nearestIdx = start;
            SayPutBack(car, start, (ai != null ? ai.LastRecoveryWhy : DriveSession.Why) + ", no room anywhere near");
            Respawned?.Invoke(car, -1, lat);
            return true;
        }
    }
}
