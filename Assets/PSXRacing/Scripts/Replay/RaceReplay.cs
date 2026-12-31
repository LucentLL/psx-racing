using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PSXRacing
{
    /// <summary>
    /// THE REPLAY. Records every car on the grid from the countdown to the
    /// flag, and plays the race back through trackside cameras the way Gran
    /// Turismo did — the car sweeping past a fixed lens that pans and zooms
    /// to hold it, cut to the next lens as it goes by.
    ///
    /// RECORDING is a sample of each car's pose and the handful of visual
    /// states nothing could re-derive from a pose — steer angle, wheel roll,
    /// revs, gear, brake, the body lean — thirty times a second. That is a
    /// few megabytes for a long race and nothing for a short one, and it is
    /// taken in FixedUpdate off the same physics step the pose came from.
    /// Nothing about the recording touches the race.
    ///
    /// PLAYBACK puts every car's rigidbody in kinematic mode and moves it
    /// with MovePosition/MoveRotation on the physics step, which keeps the
    /// interpolation the cars already run (see CarController.TeleportTo for
    /// why a bare transform write is not an option on these bodies) and
    /// gives the audio sources a velocity to doppler with. The car's own
    /// controller, driver, watchdog, tank and thermostat are switched off
    /// for the duration; the components that READ the car — engine audio,
    /// tyre audio, wind, lights, smoke — keep running off fields this class
    /// writes from the recording, so the replay sounds like the race did.
    /// Everything is put back exactly when the replay ends, including the
    /// poses the cars were in when it began.
    ///
    /// A DELIVERY'S LOAD IS RECORDED TOO — the seat, every box, bottle,
    /// pizza and lid, on the same clock as the cars — and played back into
    /// the Pizza Cam. See <see cref="CargoTrack"/>.
    ///
    /// SO IS THE TRAFFIC — every car in TrafficSystem's pool, on the same
    /// clock. See <see cref="TrafficTrack"/>.
    ///
    /// Created at runtime by RaceManager rather than baked into the scenes:
    /// a replay is a property of a race, not of a circuit, and adding it
    /// here is one line that reaches every venue without a rebake.
    /// </summary>
    public class RaceReplay : MonoBehaviour
    {
        public static RaceReplay Instance { get; private set; }
        /// <summary>A replay is on screen.</summary>
        public static bool Playing => Instance != null && Instance.playing;
        /// <summary>Frame on which a replay was last ended, so whatever
        /// button ended it is not ALSO read by the results screen in the
        /// same frame — RaceManager and this component both poll the same
        /// press and their Update order is undefined.</summary>
        public static int EndedFrame { get; private set; } = -1;

        /// <summary>Samples per second. Half the physics rate: a pose every
        /// other step is indistinguishable at 60 fps once interpolated, and
        /// half the memory.</summary>
        public const float SampleHz = 30f;
        /// <summary>Longest race recorded. Past this the recorder stops and
        /// the replay covers the first quarter hour, which is longer than
        /// any race in the catalog takes at a sane pace.</summary>
        public const float MaxSeconds = 15f * 60f;
        /// <summary>Seconds kept rolling after the player finishes, so the
        /// replay ends on the car crossing the line rather than on the
        /// frame it did.</summary>
        public const float TailSeconds = 4f;
        /// <summary>A recording has to be LONGER than this to be offered;
        /// a countdown-only stub is not a replay.</summary>
        public const float MinSeconds = 2f;
        public const float SkipSeconds = 10f;

        // ------------------------------------------------------------------
        //  What is recorded
        // ------------------------------------------------------------------
        public struct Frame
        {
            public Vector3 pos;
            public Quaternion rot;
            /// <summary>The body shell's lean, as CarBodyLean left it: the lean and, under it, the turn that points THAT shell's
            /// model forward (CarModelDef.bodyYaw, 0 or 180). Whose turn it is stands with the track (CarTrack.turn).</summary>
            public Quaternion lean;
            /// <summary>Where the shell stood and each drawn hub's height, as
            /// CarBodyLean seated them on the tyres (2026-10-20: a replay that
            /// kept only the lean drew every bump-stop clip the race did not).
            /// Valid with <see cref="FlagSeat"/>.</summary>
            public Vector3 bodyPos;
            public float hub0, hub1, hub2, hub3;
            public float steerDeg;
            public float rpm, speedKmh, forwardSpeed, throttle, brake;
            /// <summary>Wheel roll, degrees, in CarController's own sign.</summary>
            public float roll0, roll1, roll2, roll3;
            /// <summary>Each axle's slip angle, radians - what the tyre audio
            /// keys off. PER AXLE since 2026-10-12: one number played back on
            /// the rear put a front-drive car's wheelspin behind it (owner:
            /// "my FWD Accord ... chirp/smoke the rear tires").</summary>
            public float slipF, slipR;
            /// <summary>Peak contact slide on each axle, m/s (the smoke and
            /// the marks).</summary>
            public float slideF, slideR;
            public sbyte gear;
            public byte lap, place;
            public byte flags;
        }
        public const byte FlagHandbrake = 1, FlagDrifting = 2, FlagGrounded = 4, FlagOnRoad = 8, FlagSeat = 16;

        class CarTrack
        {
            public CarController car;
            public CarBody body;
            public Transform bodyRoot;
            public List<Frame> frames = new List<Frame>(4096);
            /// <summary>The model's turn inside its car that is in the frames' lean (TurnOf).</summary>
            public float turn;
            // Restored on End.
            public Vector3 savedPos; public Quaternion savedRot;
            public bool savedKinematic;
            public RigidbodyInterpolation savedInterp;
            public Behaviour[] paused;
            public string name;
        }

        readonly List<CarTrack> tracks = new List<CarTrack>();

        /// <summary>
        /// THE LOAD ON THE PASSENGER SEAT, per sample.
        ///
        /// Reported as "the replay of a delivery does not track where items
        /// were in the seat at the time, but where they were at the end".
        /// Playback switched PizzaCargo off and recorded nothing of it, so the
        /// Pizza Cam spent the whole replay looking at the load as it lay at
        /// the flag. Now every part of the island (PizzaCargo.ReplayParts) is
        /// sampled on the cars' step, in world space, and written back on the
        /// replay clock with every body on the island kinematic — the same
        /// shape as the cars, with transforms rather than MovePosition because
        /// half the parts (a shut box's pizza and lid) are not bodies at all.
        ///
        /// Its own FIRST sample index, because a load is not guaranteed to
        /// exist on the recorder's first step; before it, the first frame
        /// holds. The condition rides along so the Pizza Cam's caption goes
        /// amber at the moment in the replay it went amber in the race.
        /// </summary>
        class CargoTrack
        {
            public PizzaCargo cargo;
            public Transform[] parts;
            /// <summary>Index into <c>times</c> of this track's first sample.</summary>
            public int first;
            /// <summary>parts.Length entries per sample, parts in order.</summary>
            public readonly List<Vector3> pos = new List<Vector3>(8192);
            public readonly List<Quaternion> rot = new List<Quaternion>(8192);
            public readonly List<float> condition = new List<float>(1024);
            public int Samples => condition.Count;
            // Restored on End.
            public Vector3[] savedPos; public Quaternion[] savedRot;
            public Rigidbody[] bodies;
            public bool[] savedKinematic;
            public RigidbodyInterpolation[] savedInterp;
            public CollisionDetectionMode[] savedCcd;
            public Vector3[] savedVel, savedSpin;
        }
        CargoTrack cargoTrack;

        /// <summary>
        /// THE TRAFFIC, per sample (owner, 2026-09-26: "traffic cars are not
        /// visible in the replays" — the recorder took the field only, and
        /// the traffic hid while a replay played). The pool is a fixed set of
        /// cars built before the race, so one sample is PoolCount poses in
        /// pool order and pool car j is the same body all race: a car that
        /// is recycled and reborn a kilometre on is the same index with a
        /// jump in it, which playback places outright instead of sliding it
        /// down the road. Its own first sample, like the load's.
        /// </summary>
        class TrafficTrack
        {
            public TrafficSystem traffic;
            public int n;
            public int first;
            public readonly List<TrafficSystem.Pose> poses = new List<TrafficSystem.Pose>(16 * 4096);
            public int Samples => n > 0 ? poses.Count / n : 0;
        }
        TrafficTrack trafficTrack;
        /// <summary>Farther than this between two 30 Hz samples is a jump, not
        /// driving (1800 km/h).</summary>
        const float TrafficJumpM = 15f;
        /// <summary>Race clock per sample, seconds since the recording
        /// began. Frames are evenly spaced so this is index / SampleHz, but
        /// stored anyway: a dropped fixed step must not silently stretch the
        /// replay.</summary>
        readonly List<float> times = new List<float>(4096);

        bool recording;
        bool playing;
        bool paused;
        float recordT0 = -1f;
        int stepCounter;
        float tailLeft = -1f;

        // ------------------------------------------------------------------
        //  Playback state
        // ------------------------------------------------------------------
        /// <summary>Replay time, seconds from the first sample.</summary>
        public float Time01 => Duration > 0f ? Mathf.Clamp01(replayTime / Duration) : 0f;
        public float ReplayTime => replayTime;
        public float Duration => times.Count > 1 ? times[times.Count - 1] : 0f;
        public bool Paused => paused;
        /// <summary>The car the cameras follow and the HUD reads.</summary>
        public CarController Focus => focus < tracks.Count ? tracks[focus].car : null;
        public string FocusName => focus < tracks.Count ? tracks[focus].name : "";
        public int FocusIndex => focus;
        public int CarCount => tracks.Count;
        /// <summary>Frame data of the focus car at the replay time, for the HUD.</summary>
        public Frame FocusFrame => focus < tracks.Count ? Sample(tracks[focus], replayTime) : default;

        float replayTime;
        int focus;
        ReplayCamera replayCam;
        ChaseCamera chase;
        Camera cam;
        GameObject cluster;
        SpeedBlur speedBlur;
        bool clusterWasActive;
        ChaseCamera.View savedView;

        /// <summary>Camera choices on the replay: the trackside director,
        /// then the car's own views. Cycled with the camera control.</summary>
        /// CAMCORDER (2026-11-16, <see cref="Camcorder"/>) is the default when
        /// its switch is on: bystanders' handheld camcorders at the roadside.
        public enum CamMode { Trackside = 0, Chase = 1, Hood = 2, Bumper = 3, Cockpit = 4, Camcorder = 5 }
        public static readonly string[] CamNames = { "TRACKSIDE", "CHASE", "HOOD CAM", "BUMPER CAM", "COCKPIT", "CAMCORDER" };
        public CamMode Mode { get; private set; }
        /// <summary>When the camera mode last changed, for the HUD flash.</summary>
        public float ModeChangedAt { get; private set; } = -99f;

        /// <summary>A recording long enough to watch exists and no replay is running.</summary>
        public bool Available => !playing && times.Count > 1 && Duration > MinSeconds;

        /// <summary>THE VCR's transport (2026-11-16, a tape at home): play
        /// speed in x real time, signed. 1 = play; +/- several = cue / review
        /// with the picture moving. Pause is <see cref="Paused"/>.</summary>
        public float Rate { get; private set; } = 1f;
        /// <summary>The cue / review speed of the VCR's scan.</summary>
        public const float ScanRate = 6f;
        /// <summary>Left / right SCAN the tape (VCR) instead of skipping ten
        /// seconds, and the end of the tape stops instead of looping.</summary>
        public bool VcrControls;
        /// <summary>Asked before the replay's EXIT press is acted on; answers
        /// true when it took the press itself (a tape at home ejects to the
        /// house rather than to the results screen).</summary>
        public static System.Func<bool> ExitHook;
        /// <summary>The camcorder's cut between two clips: the tape stands
        /// still (a burst of static) while the next point's camera is found.
        /// Not a pause: nothing says PAUSED.</summary>
        public bool Hold;
        bool CamcorderUsable => Camcorder.Enabled && camcorderCam != null && camcorderCam.Usable;
        /// <summary>Samples per second of the recording on screen: 30 for a
        /// race just run, the tape's own rate for a tape.</summary>
        float indexHz = SampleHz;
        CamcorderCam camcorderCam;

        void Awake() => Instance = this;
        void OnDestroy()
        {
            HoldClock(false);   // (never leave the next scene a stopped clock)
            if (Instance == this) Instance = null;
            if (playing) End();
        }

        /// <summary>Start recording the field. Called by RaceManager once the
        /// grid is settled; safe to call once only.</summary>
        public void BeginRecording(List<CarController> cars)
        {
            if (recording || cars == null) return;
            tracks.Clear(); times.Clear();
            foreach (var c in cars)
            {
                if (c == null) continue;
                var body = c.GetComponent<CarBody>();
                tracks.Add(new CarTrack
                {
                    car = c, body = body,
                    bodyRoot = body != null ? body.bodyRoot : null,
                    turn = TurnOf(body),
                    name = NameOf(c),
                });
            }
            recording = tracks.Count > 0;
            WaitSamplesSkipped = 0;
            recordT0 = -1f;
            stepCounter = 0;
            tailLeft = -1f;
            cargoTrack = null;
            trafficTrack = null;
        }

        /// <summary>Samples of this recording that were not kept because the countdown was held (the wait
        /// for the world, the loading screen, the overview). 0 with the old start.</summary>
        public static int WaitSamplesSkipped { get; private set; }
        /// <summary>Seconds of the countdown before GO (RaceManager: 4 to 1), the lead a tape keeps.</summary>
        public const float CountdownLead = 3f;

        /// <summary>The first sample at which any car has left the place it stood at sample 0 by half a
        /// metre over the ground (not in height: a car settles on its springs on the grid). Pure. -1:
        /// nothing ever moves.</summary>
        public static int FirstMovement(List<List<Frame>> frames)
        {
            if (frames == null || frames.Count == 0) return -1;
            int n = int.MaxValue;
            foreach (var f in frames) if (f != null && f.Count < n) n = f.Count;
            if (n == int.MaxValue) return -1;
            for (int k = 1; k < n; k++)
                foreach (var f in frames)
                    if (f != null && f.Count > 0)
                    {
                        float dx = f[k].pos.x - f[0].pos.x, dz = f[k].pos.z - f[0].pos.z;
                        if (dx * dx + dz * dz > 0.25f) return k;
                    }
            return -1;
        }

        /// <summary>
        /// A TAPE RECORDED BEFORE 12-13 carries the wait for the world at its head (cars parked on the
        /// grid while the city loaded). It has no countdown marker (format 2), so the first frame worth
        /// showing is found from the recording itself: the first movement of any car, less the
        /// countdown's own <paramref name="lead"/> seconds - the countdown's first moment when the field
        /// left on GO. Samples before it are dropped and the times re-based to 0 (in place; pure).
        /// Nothing is cut when that would drop a second or less - a tape recorded since opens on the
        /// countdown already. Returns the samples dropped.
        /// </summary>
        public static int TrimLead(List<float> t, List<List<Frame>> frames, float lead = CountdownLead)
        {
            if (t == null || frames == null || t.Count < 3) return 0;
            int first = FirstMovement(frames);
            if (first <= 0 || first >= t.Count) return 0;
            float startAt = t[first] - Mathf.Max(0f, lead);
            int cut = 0;
            while (cut < first && t[cut] < startAt) cut++;
            if (cut <= 0 || t[cut] - t[0] <= 1f) return 0;
            float t0 = t[cut];
            t.RemoveRange(0, cut);
            for (int i = 0; i < t.Count; i++) t[i] -= t0;
            foreach (var f in frames) if (f != null && f.Count >= cut) f.RemoveRange(0, cut);
            return cut;
        }

        /// <summary>The car's catalog name, or the built-in car's.</summary>
        static string NameOf(CarController c)
        {
            var spec = c.activeSpec;
            if (spec != null && !string.IsNullOrEmpty(spec.name)) return spec.name.ToUpperInvariant();
            var body = c.GetComponent<CarBody>();
            var def = body != null ? body.Def : null;
            if (def != null && !string.IsNullOrEmpty(def.displayName)) return def.displayName.ToUpperInvariant();
            return "RX-7";
        }

        void FixedUpdate()
        {
            if (playing) { StepPlayback(); return; }
            if (!recording) return;

            // Every other physics step. Counted, not timed: a step is a step.
            stepCounter++;
            if (stepCounter % Mathf.Max(1, Mathf.RoundToInt(1f / (SampleHz * Time.fixedDeltaTime))) != 0) return;

            var rm = RaceManager.Instance;
            // THE REPLAY STARTS AT THE COUNTDOWN (owner, 2026-12-13, PC113: "Replay still shows cars sitting
            // as city loads, instead of starting when the race countdown starts"). Nothing is kept while the
            // countdown is HELD - the world loading, the loading screen, the grid's overview: the first sample
            // is the countdown's first moment, so the replay after the race and a tape saved from it open there.
            if (recordT0 < 0f && RaceFlow.TrimReplay && rm != null && rm.State == RaceManager.RaceState.Countdown &&
                RaceManager.HoldCountdown != null && RaceManager.HoldCountdown())
            { WaitSamplesSkipped++; return; }
            float now = Time.fixedTime;
            if (recordT0 < 0f)
            {
                recordT0 = now;
                if (WaitSamplesSkipped > 0) Debug.Log($"[Replay] recording from the countdown: {WaitSamplesSkipped} samples ({WaitSamplesSkipped / SampleHz:0.0} s) of the wait before it not kept");
            }
            float t = now - recordT0;
            if (t > MaxSeconds) { recording = false; return; }

            // Roll a few seconds past the flag, then stop: the replay should
            // end on the line, and the field parking behind it is nobody's
            // highlight.
            if (rm != null && rm.State == RaceManager.RaceState.Finished)
            {
                if (tailLeft < 0f) tailLeft = TailSeconds;
                tailLeft -= 1f / SampleHz;
                if (tailLeft <= 0f) { recording = false; return; }
            }

            times.Add(t);
            foreach (var tr in tracks)
                tr.frames.Add(Capture(tr, rm));
            CaptureCargo();
            CaptureTraffic();
            // The camcorders' bystanders are found as the field reaches each
            // race point (a streamed city has ground only round the cars).
            if ((Camcorder.Enabled || Tapes.Enabled || FilmSpots.On) && times.Count % 15 == 3) RacePlan.Scout(rm, this);
        }

        void CaptureTraffic()
        {
            var ts = TrafficSystem.Instance;
            if (trafficTrack == null)
            {
                if (ts == null || ts.PoolCount == 0) return;
                trafficTrack = new TrafficTrack { traffic = ts, n = ts.PoolCount, first = times.Count - 1 };
            }
            var tt = trafficTrack;
            if (tt.traffic == null || tt.traffic != ts || ts.PoolCount != tt.n) return;
            ts.Capture(tt.poses);
        }

        /// <summary>One sample of the load, taken on the same step as the
        /// cars'. Attaches to the load the first time one exists; a load that
        /// has since been destroyed simply stops adding samples and the replay
        /// holds its last one.</summary>
        void CaptureCargo()
        {
            var cargo = PizzaCargo.Instance;
            if (cargoTrack == null)
            {
                if (cargo == null || cargo.BoxCount == 0) return;
                cargoTrack = new CargoTrack
                {
                    cargo = cargo,
                    parts = cargo.ReplayParts().ToArray(),
                    first = times.Count - 1,
                };
            }
            var ct = cargoTrack;
            if (ct.cargo == null || ct.cargo != cargo) return;
            foreach (var p in ct.parts)
            {
                ct.pos.Add(p != null ? p.position : Vector3.zero);
                ct.rot.Add(p != null ? p.rotation : Quaternion.identity);
            }
            ct.condition.Add(cargo.Condition);
        }

        static Frame Capture(CarTrack tr, RaceManager rm)
        {
            var c = tr.car;
            var f = new Frame
            {
                pos = c.transform.position,
                rot = c.transform.rotation,
                lean = tr.bodyRoot != null ? Turned(tr.bodyRoot.localRotation, TurnOf(tr.body), tr.turn) : Quaternion.identity,
                rpm = c.currentRPM,
                speedKmh = c.speedKmh,
                forwardSpeed = c.forwardSpeed,
                throttle = c.throttleInput,
                brake = c.brakeInput,
                gear = (sbyte)Mathf.Clamp(c.currentGear, -1, 8),
                slipF = c.frontSlipAngle,
                slipR = c.rearSlipAngle,
            };
            // The front hubs carry the steer angle as a yaw; either one
            // reads the same number (toe aside) so take the left.
            if (c.wheelHubs != null && c.wheelHubs.Length > 0 && c.wheelHubs[0] != null)
                f.steerDeg = Mathf.DeltaAngle(0f, c.wheelHubs[0].localEulerAngles.y);
            if (c.wheelMeshes != null && c.wheelMeshes.Length >= 4)
            {
                if (CarController.WheelTurn136)
                {
                    f.roll0 = RollOf(c.wheelMeshes[0]); f.roll1 = RollOf(c.wheelMeshes[1]);
                    f.roll2 = RollOf(c.wheelMeshes[2]); f.roll3 = RollOf(c.wheelMeshes[3]);
                }
                else   // the step's own angle: the mesh stands wherever the last picture drew it (CarController.Update)
                {
                    f.roll0 = c.WheelMeshDeg(0); f.roll1 = c.WheelMeshDeg(1);
                    f.roll2 = c.WheelMeshDeg(2); f.roll3 = c.WheelMeshDeg(3);
                }
            }
            float slideF = 0f, slideR = 0f; bool grounded = false, onRoad = false;
            if (c.wheelContacts != null)
                for (int i = 0; i < c.wheelContacts.Length; i++)
                {
                    var wc = c.wheelContacts[i];
                    if (wc.grounded) { grounded = true; onRoad |= wc.onRoad; }
                    if (i < 2) slideF = Mathf.Max(slideF, wc.slide);
                    else slideR = Mathf.Max(slideR, wc.slide);
                }
            f.slideF = slideF; f.slideR = slideR;
            if (c.handbrakeInput) f.flags |= FlagHandbrake;
            if (c.Drifting) f.flags |= FlagDrifting;
            if (grounded) f.flags |= FlagGrounded;
            if (onRoad) f.flags |= FlagOnRoad;
            if (tr.bodyRoot != null && c.wheelHubs != null && c.wheelHubs.Length >= 4 &&
                c.wheelHubs[0] != null && c.wheelHubs[1] != null && c.wheelHubs[2] != null && c.wheelHubs[3] != null)
            {
                f.bodyPos = tr.bodyRoot.localPosition;
                f.hub0 = c.wheelHubs[0].localPosition.y; f.hub1 = c.wheelHubs[1].localPosition.y;
                f.hub2 = c.wheelHubs[2].localPosition.y; f.hub3 = c.wheelHubs[3].localPosition.y;
                f.flags |= FlagSeat;
            }
            if (rm != null)
            {
                var p = rm.GetProgress(c);
                f.lap = (byte)Mathf.Clamp(p != null ? Mathf.Min(p.lap, rm.totalLaps) : 1, 0, 255);
                f.place = (byte)Mathf.Clamp(rm.GetPosition(c), 0, 255);
            }
            return f;
        }

        /// <summary>The wheel's turn, -180..180. Read off the quaternion: the
        /// euler x folds at 90 degrees (Euler(120, 0, 0) reads back as 60 with
        /// the other two at 180), so every replay's wheels rocked to and fro
        /// instead of turning (12-22).</summary>
        public static float RollOf(Transform mesh)
        {
            if (mesh == null) return 0f;
            var q = mesh.localRotation;
            return Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(q.x, q.w) * Mathf.Rad2Deg);
        }

        /// <summary>
        /// Between two samples a wheel has turned the way the CAR went, not the
        /// shorter way round: from about 65 mph it does more than half a turn in
        /// 1/30 s, and the shorter way is backwards. The whole turns come from
        /// the road speed; a standing wheel (locked) stays the nearer way.
        /// </summary>
        static float RollBetween(float a, float b, float u, float mps, float seconds, bool left) =>
            a + RollStep(a, b, mps, seconds, left) * u;
        static float RollStep(float a, float b, float mps, float seconds, bool left)
        {
            float d = Mathf.DeltaAngle(a, b);
            float road = mps * seconds / 0.32f * Mathf.Rad2Deg * (left ? -1f : 1f);
            if (Mathf.Abs(d) > 0.02f) d += 360f * Mathf.Round((road - d) / 360f);
            return d;
        }

        // ------------------------------------------------------------------
        //  A RECORDING OUTLIVES THE CARS IT WAS MADE WITH (owner, 2026-12-26, PC144: "I just tried to watch a saved replay
        //  and some of the cars are driving backwards. This issue has happened before when view saved replays."). The lean of
        //  a frame is the shell's whole rotation in the car, and the turn that points its model forward is part of it: 0 for
        //  one export, 180 for another. A shell replaced since by a model that faces the other way was drawn the way the OLD
        //  one needed: nose to the rear, on a path that was right. So the turn found in a recording comes out of its lean and
        //  the present shell's goes in, when it is drawn. The file keeps its format; every recording, old or new, is read so.
        // ------------------------------------------------------------------
        /// <summary>PSX_REPLAYFACE=0: the recorded rotation as it is, as PC144.</summary>
        public static bool FaceShell = System.Environment.GetEnvironmentVariable("PSX_REPLAYFACE") != "0";

        /// <summary>The turn of the model this car wears (CarBodyLean.PoseShell's).</summary>
        static float TurnOf(CarBody body) => body != null && body.Def != null ? body.Def.bodyYaw : 0f;

        /// <summary>A shell's rotation with one model's turn in it, for a model that is turned another way: lean * from, to
        /// lean * to. The turn stands under the lean, so the lean stays about the car's own axes.</summary>
        public static Quaternion Turned(Quaternion lean, float from, float to)
        {
            float d = Mathf.DeltaAngle(from, to);
            return Mathf.Abs(d) < 0.5f ? lean : lean * Quaternion.Euler(0f, d, 0f);
        }

        /// <summary>The model's turn in these frames, from..to: the quarter turn most of them are nearest to (a shell leans a
        /// few degrees, never a quarter turn). Not frame by frame.</summary>
        public static float RecordedTurn(List<Frame> f, int from, int to)
        {
            int a = 0, b = 0, c = 0, d = 0;
            for (int k = Mathf.Max(0, from); k < Mathf.Min(to, f.Count); k++)
            {
                var q = f[k].lean;
                float yaw = Mathf.Atan2(2f * (q.x * q.z + q.w * q.y), 1f - 2f * (q.x * q.x + q.y * q.y)) * Mathf.Rad2Deg;
                switch (Mathf.RoundToInt(yaw / 90f) & 3) { case 0: a++; break; case 1: b++; break; case 2: c++; break; default: d++; break; }
            }
            int most = Mathf.Max(Mathf.Max(a, b), Mathf.Max(c, d));
            return most == a ? 0f : most == c ? 180f : most == b ? 90f : 270f;
        }

        /// <summary>One turn for a whole recording. A montage is cut from several, and the shell may have been replaced between
        /// them: each part is read by itself and written over to the first one's turn. Returns that turn.</summary>
        public static float OneTurn(List<Frame> f, List<float> t, List<float> cuts)
        {
            if (f == null || f.Count == 0) return 0f;
            float first = 0f; bool have = false;
            int from = 0, cut = 0;
            while (from < f.Count)
            {
                int to = f.Count;
                // (the sample that stands on the cut's own time ends the clip before it; the next one opens the new clip)
                while (cuts != null && cut < cuts.Count)
                {
                    float at = cuts[cut++];
                    int k = from;
                    while (k < f.Count && k < t.Count && t[k] <= at + 1e-4f) k++;
                    if (k > from + 1) { to = Mathf.Max(from + 1, k - 1); break; }
                }
                float turn = RecordedTurn(f, from, to);
                if (!have) { first = turn; have = true; }
                else if (Mathf.Abs(Mathf.DeltaAngle(turn, first)) > 0.5f)
                    for (int k = from; k < to; k++) { var x = f[k]; x.lean = Turned(x.lean, turn, first); f[k] = x; }
                from = to;
            }
            return first;
        }

        /// <summary>
        /// THE WHEELS OF A RECORDING FROM BEFORE 12-22 (RollOf): the angle was read off an euler that folds at 90 degrees, so the
        /// file holds a wheel that rocks to and fro. A folded angle r stands for r or for 180 - r: the one the road rolls to from
        /// the sample before is taken; one that did not change is a locked wheel and stays. False: nothing here is folded.
        /// </summary>
        public static bool UnfoldWheels(List<Frame> f, List<float> t, float radius)
        {
            if (f == null || t == null || f.Count < 3) return false;
            float way = 0f; int n = Mathf.Min(f.Count, t.Count);
            for (int k = 0; k < n; k++)
            {
                var x = f[k];
                if (Mathf.Max(Mathf.Max(Mathf.Abs(x.roll0), Mathf.Abs(x.roll1)), Mathf.Max(Mathf.Abs(x.roll2), Mathf.Abs(x.roll3))) > 90.1f) return false;
                if (k > 0) way += Mathf.Abs(x.forwardSpeed) * (t[k] - t[k - 1]);
            }
            if (way < 20f) return false;      // (it hardly rolled: nothing to tell by)
            if (radius < 0.1f) radius = 0.32f;
            Frame before = f[0], raw = f[0];
            for (int k = 1; k < n; k++)
            {
                Frame x = f[k], was = x;
                float road = (raw.forwardSpeed + x.forwardSpeed) * 0.5f * (t[k] - t[k - 1]) / radius * Mathf.Rad2Deg;
                x.roll0 = Unfold(before.roll0, raw.roll0, x.roll0, -road); x.roll1 = Unfold(before.roll1, raw.roll1, x.roll1, road);
                x.roll2 = Unfold(before.roll2, raw.roll2, x.roll2, -road); x.roll3 = Unfold(before.roll3, raw.roll3, x.roll3, road);
                f[k] = x; before = x; raw = was;
            }
            return true;
        }
        static float Unfold(float before, float rawBefore, float r, float road)
        {
            if (Mathf.Abs(r - rawBefore) < 0.02f) return before;
            float other = Mathf.DeltaAngle(0f, 180f - r), want = before + road;
            return Mathf.Abs(Mathf.DeltaAngle(want, r)) <= Mathf.Abs(Mathf.DeltaAngle(want, other)) ? r : other;
        }

        // ------------------------------------------------------------------
        //  Playback
        // ------------------------------------------------------------------
        /// <summary>Start the replay from the grid. No-op without a recording.</summary>
        public void Begin()
        {
            if (playing || !Available) return;
            recording = false;
            playing = true;
            paused = false;
            replayTime = 0f;
            focus = 0;
            var rm = RaceManager.Instance;
            if (rm != null && rm.playerCar != null)
                for (int i = 0; i < tracks.Count; i++)
                    if (tracks[i].car == rm.playerCar) { focus = i; break; }

            foreach (var tr in tracks)
            {
                var c = tr.car;
                if (c == null) continue;
                tr.savedPos = c.transform.position; tr.savedRot = c.transform.rotation;
                // Everything that DRIVES or JUDGES the car goes to sleep; what
                // merely reads it stays awake and reads the recording.
                tr.paused = PauseList(c);
                foreach (var b in tr.paused) if (b != null) b.enabled = false;
                if (c.Body != null)
                {
                    tr.savedKinematic = c.Body.isKinematic;
                    tr.savedInterp = c.Body.interpolation;
                    c.Body.linearVelocity = Vector3.zero;
                    c.Body.angularVelocity = Vector3.zero;
                    c.Body.isKinematic = true;
                    c.Body.interpolation = RigidbodyInterpolation.Interpolate;
                }
                c.throttleInput = 0f; c.brakeInput = 0f; c.handbrakeInput = false;
            }
            BeginCargo();
            if (trafficTrack != null && trafficTrack.traffic != null) trafficTrack.traffic.BeginReplay();

            // The lens. The chase rig stands down; the director takes the
            // same camera and the same AudioListener.
            cam = Camera.main;
            if (cam == null) cam = Object.FindFirstObjectByType<Camera>();
            if (cam != null)
            {
                chase = cam.GetComponent<ChaseCamera>();
                replayCam = cam.GetComponent<ReplayCamera>();
                if (replayCam == null) replayCam = cam.gameObject.AddComponent<ReplayCamera>();
                var venue = RaceHUD.VenueDef();
                var path = rm != null ? rm.path : Object.FindFirstObjectByType<TrackPath>();
                float spacing = path != null ? path.spacing : 4f;
                replayCam.Setup(path, cam, path != null ? path.roadWidth : 12f,
                                idx => TrackCatalog.InTunnel(venue, idx * spacing));
            }
            savedView = ChaseCamera.Current;
            // The camcorder's date stamp: the career's day and the race's hour
            // (a tape at home has already set its own).
            if (!Camcorder.Vcr)
            {
                Camcorder.StampDay = RaceHandoff.CalendarDay;
                Camcorder.StampClock = TimeOfDay.ClockHours(TimeOfDay.Current);
            }
            if (cam != null && Camcorder.Enabled)
            {
                camcorderCam = cam.GetComponent<CamcorderCam>();
                if (camcorderCam == null) camcorderCam = cam.gameObject.AddComponent<CamcorderCam>();
                // The race's points (start, checkpoints, finish) and the
                // bystanders at them: RacePlan.
                camcorderCam.Setup(this, cam);
                camcorderCam.enabled = false;
            }
            Rate = 1f;
            Hold = false;
            SetMode(CamcorderUsable ? CamMode.Camcorder : CamMode.Trackside, flash: false);

            // The cabin is the driver's; a spectator gets the race data only.
            var hud = Object.FindFirstObjectByType<RaceHUD>();
            if (hud != null && hud.cluster != null)
            {
                cluster = hud.cluster.gameObject;
                clusterWasActive = cluster.activeSelf;
                cluster.SetActive(false);
            }
            // The blur is the speed of the lens: none beside the road, the car's where the lens rides on it.
            speedBlur = Object.FindFirstObjectByType<SpeedBlur>();
            BlurOfLens();
            TouchControls.Instance?.SetReplayMode(true);

            Seek(0f, hard: true);
            CrashReplay.Step();
        }

        static Behaviour[] PauseList(CarController c)
        {
            var list = new List<Behaviour>();
            void Add<T>() where T : Behaviour { var b = c.GetComponent<T>(); if (b != null && b.enabled) list.Add(b); }
            Add<CarController>(); Add<AIDriver>(); Add<PlayerCarInput>(); Add<StuckRecovery>();
            Add<CollisionResponder>(); Add<FuelTank>(); Add<EngineTemp>(); Add<CarBodyLean>();
            Add<AIRoutePlanner>();   // a checkpoint race's per-car plan
            // VIEW-1220: the kerb reader feeds the ledger from its own FixedUpdate; a replayed car on a kerb
            // must not bank new rash (it read the parked CarController's last wheel contacts).
            if (DamageLook.ReplayInTime) Add<WheelScuff>();
            return list.ToArray();
        }

        /// <summary>Stop the replay and put the race back the way it was.</summary>
        public void End()
        {
            if (!playing) return;
            playing = false;
            HoldClock(false);
            EndedFrame = Time.frameCount;
            foreach (var tr in tracks)
            {
                var c = tr.car;
                if (c == null) continue;
                if (c.Body != null)
                {
                    c.Body.isKinematic = tr.savedKinematic;
                    c.Body.interpolation = tr.savedInterp;
                }
                // Through the teleport: the body is interpolated, and a bare
                // transform write is painted over on the next step.
                c.TeleportTo(tr.savedPos, tr.savedRot);
                if (tr.paused != null) foreach (var b in tr.paused) if (b != null) b.enabled = true;
                c.throttleInput = 0f; c.brakeInput = 0f; c.handbrakeInput = false;
            }
            EndCargo();
            if (trafficTrack != null && trafficTrack.traffic != null) trafficTrack.traffic.EndReplay();

            if (replayCam != null) replayCam.enabled = false;
            if (camcorderCam != null) camcorderCam.enabled = false;
            Rate = 1f;
            Hold = false;
            if (chase != null)
            {
                chase.enabled = true;
                var rm = RaceManager.Instance;
                if (rm != null && rm.playerCar != null) { chase.target = rm.playerCar.transform; chase.targetCar = rm.playerCar; }
                ChaseCamera.PreviewView(savedView);
            }
            if (cluster != null) cluster.SetActive(clusterWasActive);
            if (speedBlur != null) speedBlur.ReplayLeft();
            speedBlur = null;
            TouchControls.Instance?.SetReplayMode(false);
            CrashReplay.Step();
        }

        void Update()
        {
            var rm = RaceManager.Instance;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            var touch = TouchControls.Instance;

            if (!playing)
            {
                // Offered on the results screen only.
                if (rm == null || rm.State != RaceManager.RaceState.Finished || !Available) return;
                if (PauseMenu.IsOpen || RaceResults.Open) return;
                bool want = (kb != null && kb.vKey.wasPressedThisFrame) ||
                            (pad != null && pad.buttonWest.wasPressedThisFrame) ||
                            (touch != null && touch.ActionPressed);
                if (want) Begin();
                return;
            }

            // ---- replay controls ----
            bool exit = (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.rKey.wasPressedThisFrame)) ||
                        (pad != null && (pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame)) ||
                        (touch != null && touch.ContinuePressed);
            if (exit)
            {
                paused = false; HoldClock(false);
                if (ExitHook != null && ExitHook()) return;
                End(); return;
            }

            bool playPause = (kb != null && kb.spaceKey.wasPressedThisFrame) ||
                             (pad != null && pad.buttonSouth.wasPressedThisFrame) ||
                             (touch != null && touch.ReplayPressed(TouchControls.ReplayKey.PlayPause));
            // THE VCR: PLAY out of a scan plays; PLAY while playing pauses.
            if (playPause)
            {
                if (VcrControls && Rate != 1f) { Rate = 1f; paused = false; }
                else paused = !paused;
            }

            bool back = (kb != null && kb.leftArrowKey.wasPressedThisFrame) ||
                        (pad != null && (pad.dpad.left.wasPressedThisFrame || pad.leftShoulder.wasPressedThisFrame)) ||
                        (touch != null && touch.ReplayPressed(TouchControls.ReplayKey.Back));
            bool fwd = (kb != null && kb.rightArrowKey.wasPressedThisFrame) ||
                       (pad != null && (pad.dpad.right.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame)) ||
                       (touch != null && touch.ReplayPressed(TouchControls.ReplayKey.Forward));
            if (VcrControls)
            {
                // REW / FF: a press starts the scan, the same press again (or
                // PLAY) drops back to play. The picture keeps moving.
                if (back) { Rate = Rate < 0f ? 1f : -ScanRate; paused = false; }
                if (fwd) { Rate = Rate > 1f ? 1f : ScanRate; paused = false; }
            }
            else
            {
                if (back) Seek(replayTime - SkipSeconds, hard: true);
                if (fwd) Seek(replayTime + SkipSeconds, hard: true);
            }

            bool nextCar = (kb != null && kb.upArrowKey.wasPressedThisFrame) ||
                           (pad != null && pad.dpad.up.wasPressedThisFrame) ||
                           (touch != null && touch.ReplayPressed(TouchControls.ReplayKey.Car));
            bool prevCar = (kb != null && kb.downArrowKey.wasPressedThisFrame) ||
                           (pad != null && pad.dpad.down.wasPressedThisFrame);
            if (nextCar) SetFocus(focus + 1);
            if (prevCar) SetFocus(focus - 1);

            bool camKey = (kb != null && kb.cKey.wasPressedThisFrame) ||
                          (pad != null && pad.buttonNorth.wasPressedThisFrame) ||
                          (touch != null && touch.ReplayPressed(TouchControls.ReplayKey.Camera));
            if (camKey)
            {
                var next = (CamMode)(((int)Mode + 1) % CamNames.Length);
                if (next == CamMode.Camcorder && !CamcorderUsable) next = CamMode.Trackside;
                SetMode(next, flash: true);
            }

            // The readers run in Update too, in no defined order against this
            // one, so the fields are written here as well as on the step.
            HoldClock(paused && PictureClock.On);
            ApplyVisuals(PictureClock.On ? DrawnReplayTime() : replayTime);
            CrashReplay.Step();
        }

        // ------------------------------------------------------------------
        //  A PAUSED REPLAY IS A PAUSE (2026-12-23; owner, PC137: "I feel like replays are the same way, rather than
        //  being recordings."). Pausing one stopped the tape and nothing else: the game's clock ran on under it, so
        //  the rain fell, the water and the clouds went by, the signals changed, the held slide kept smoking and the
        //  lens shook at the speed the car was held at. The pause takes the game's clock with it now, as the pause
        //  menu does; what is still drawn is PictureClock's business.
        // ------------------------------------------------------------------
        bool clockHeld;
        /// <summary>A paused replay has the game's clock stopped (FocusGuard: do not start it again).</summary>
        public static bool HoldsClock => Instance != null && Instance.clockHeld;

        void HoldClock(bool want)
        {
            if (want)
            {
                clockHeld = true;
                if (Time.timeScale != 0f) Time.timeScale = 0f;
                if (!AudioListener.pause) AudioListener.pause = true;
            }
            else if (clockHeld)
            {
                clockHeld = false;
                if (FocusGuard.Frozen) return;   // (its thaw starts both)
                Time.timeScale = 1f;
                AudioListener.pause = false;
            }
        }

        /// <summary>THE RACE'S CLOCK for what the world does by itself (the signals, the gates' beacons, the wind that
        /// carries the clouds, the road under the lens): the game's own time, and while a replay plays the time it was
        /// when the moment on the screen was driven. A signal that was red when the car went by is red in the replay,
        /// and is red there every time it is played. A tape at home counts from its first frame.</summary>
        public static double SceneTime
        {
            get
            {
                var r = Instance;
                if (!PictureClock.On || r == null || !r.playing) return Time.timeAsDouble;
                return (TapePlayback.Active || r.recordT0 < 0f ? 0.0 : r.recordT0) + r.DrawnReplayTime();
            }
        }
        /// <summary>The replay time the picture shows (between the physics steps).</summary>
        public float DrawnTime => DrawnReplayTime();

        /// <summary>The road's grade where car <paramref name="i"/> is at replay time t, off its own recorded track,
        /// degrees; 0 where it hardly moves. The chase rig's, after a seek.</summary>
        float GradeAt(int i, float t)
        {
            if (i < 0 || i >= tracks.Count || tracks[i].frames.Count == 0) return 0f;
            Vector3 a = Sample(tracks[i], Mathf.Max(0f, t - 0.25f)).pos, b = Sample(tracks[i], Mathf.Min(Duration, t + 0.25f)).pos;
            float h = new Vector2(b.x - a.x, b.z - a.z).magnitude;
            return h < 1f ? 0f : Mathf.Atan2(b.y - a.y, h) * Mathf.Rad2Deg;
        }

        /// <summary>The picture was put somewhere else (a seek, another car, another lens): the chase rig goes straight
        /// there, and in a pause the eases get a moment to arrive.</summary>
        void Placed()
        {
            if (!PictureClock.On) return;
            if (chase != null && chase.enabled) chase.SnapRig(GradeAt(focus, replayTime));
            if (paused) PictureClock.Settle(1.5f, "the replay");
        }

        /// <summary>PSX_REPLAYBLUR=0: no blur in a replay at all, as PC138.</summary>
        public static bool BlurInReplay = System.Environment.GetEnvironmentVariable("PSX_REPLAYBLUR") != "0";

        /// <summary>The lens is another one now, or on another car, or at another moment (SpeedBlur.ReplayLens).</summary>
        void BlurOfLens()
        {
            if (speedBlur == null || !playing) return;
            bool stands = Mode == CamMode.Trackside || Mode == CamMode.Camcorder;
            speedBlur.ReplayLens(BlurInReplay && !stands ? Focus : null);
        }

        /// <summary>Where the watched car was going and how fast, m/s, off its own recording.</summary>
        public Vector3 FocusVelocity()
        {
            if (focus >= tracks.Count || tracks[focus].frames.Count < 2) return Vector3.zero;
            float t = DrawnReplayTime(), a = Mathf.Max(0f, t - 0.05f), b = Mathf.Min(Duration, t + 0.05f);
            return b - a < 0.01f ? Vector3.zero : (Sample(tracks[focus], b).pos - Sample(tracks[focus], a).pos) / (b - a);
        }

        void SetFocus(int i)
        {
            if (tracks.Count == 0) return;
            focus = ((i % tracks.Count) + tracks.Count) % tracks.Count;
            if (replayCam != null) replayCam.Retarget();
            if (camcorderCam != null) camcorderCam.Retarget();
            if (chase != null && Mode != CamMode.Trackside && Mode != CamMode.Camcorder)
            {
                chase.target = Focus.transform; chase.targetCar = Focus;
            }
            BlurOfLens();
            if (paused) Placed();
        }

        void SetMode(CamMode m, bool flash)
        {
            Mode = m;
            if (flash) ModeChangedAt = Time.unscaledTime;
            // CAMCORDER is a trackside mode as far as the chase rig is
            // concerned: the rig stands down and another lens drives.
            bool camcorder = m == CamMode.Camcorder && camcorderCam != null;
            bool trackside = m == CamMode.Trackside || m == CamMode.Camcorder;
            if (replayCam != null) replayCam.enabled = trackside && !camcorder;
            if (camcorderCam != null) camcorderCam.enabled = camcorder;
            if (chase != null)
            {
                chase.enabled = !trackside;
                if (!trackside && Focus != null)
                {
                    chase.target = Focus.transform; chase.targetCar = Focus;
                    // The chase rig is told its view without the preference
                    // being saved: a replay camera is not a driving choice.
                    ChaseCamera.PreviewView(
                        m == CamMode.Chase ? ChaseCamera.View.Chase :
                        m == CamMode.Hood ? ChaseCamera.View.Hood :
                        m == CamMode.Bumper ? ChaseCamera.View.Bumper : ChaseCamera.View.Cockpit);
                }
                else if (trackside) ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            }
            BlurOfLens();
            if (paused) Placed();
        }

        /// <summary>Jump the clock. A hard seek drops the interpolation
        /// history so the cars do not smear across the track.</summary>
        public void Seek(float t, bool hard)
        {
            replayTime = Mathf.Clamp(t, 0f, Mathf.Max(0f, Duration));
            foreach (var tr in tracks)
            {
                if (tr.car == null || tr.frames.Count == 0) continue;
                var f = Sample(tr, replayTime);
                if (hard) tr.car.TeleportTo(f.pos, f.rot);
                else if (tr.car.Body != null) { tr.car.Body.MovePosition(f.pos); tr.car.Body.MoveRotation(f.rot); }
            }
            if (replayCam != null) replayCam.Retarget();
            if (camcorderCam != null && hard) camcorderCam.Retarget();
            if (hard) { seated = true; Placed(); BlurOfLens(); }
            ApplyVisuals(replayTime);
            ApplyCargo(replayTime);
            ApplyTraffic(replayTime, hard);
        }

        void StepPlayback()
        {
            if (!paused && !Hold)
            {
                replayTime += Time.fixedDeltaTime * Rate;
                if (VcrControls)
                {
                    // A tape stops at its end and at its start, as a deck does.
                    if (replayTime > Duration) { replayTime = Duration; paused = true; Rate = 1f; }
                    if (replayTime < 0f) { replayTime = 0f; Rate = 1f; }
                }
                // Round again from the grid, the way the reference loops.
                else if (replayTime > Duration) { Seek(0f, hard: true); return; }
            }
            foreach (var tr in tracks)
            {
                if (tr.car == null || tr.car.Body == null || tr.frames.Count == 0) continue;
                var f = Sample(tr, replayTime);
                tr.car.Body.MovePosition(f.pos);
                tr.car.Body.MoveRotation(f.rot);
            }
            seated = false;
            ApplyTraffic(replayTime, hard: false);
            ApplyVisuals(replayTime);
        }

        /// <summary>Pose the traffic pool at replay time t: moved on the step
        /// like the racers, placed outright on a seek, a jump, or the sample
        /// it appears on. Before the traffic's first sample the road is empty
        /// (it drives only once the race is on).</summary>
        void ApplyTraffic(float t, bool hard)
        {
            var tt = trafficTrack;
            if (tt == null || tt.traffic == null || tt.Samples == 0 || times.Count == 0) return;
            int i; float u;
            if (times.Count == 1 || t <= times[0]) { i = 0; u = 0f; }
            else if (t >= times[times.Count - 1]) { i = times.Count - 1; u = 0f; }
            else
            {
                i = IndexAt(t);
                float t0 = times[i], t1 = times[i + 1];
                u = t1 > t0 ? Mathf.Clamp01((t - t0) / (t1 - t0)) : 0f;
            }
            int k0 = i - tt.first, k1 = i + 1 - tt.first;
            int last = tt.Samples - 1;
            float gap = i + 1 < times.Count ? Mathf.Max(1e-3f, times[i + 1] - times[i]) : 1f / SampleHz;
            for (int j = 0; j < tt.n; j++)
            {
                if (k0 < 0 && k1 < 0) { tt.traffic.ShowReplay(j, false, default, Quaternion.identity, 0f, true); continue; }
                var a = tt.poses[Mathf.Clamp(k0, 0, last) * tt.n + j];
                var b = tt.poses[Mathf.Clamp(k1, 0, last) * tt.n + j];
                if (k0 < 0) a = b;
                if (a.on && b.on && (a.pos - b.pos).sqrMagnitude < TrafficJumpM * TrafficJumpM)
                {
                    // (the whole turns off the road it covered: the shorter way round ran backwards from about 65 mph)
                    float turn = RollStep(a.spin, b.spin, Vector3.Dot(b.pos - a.pos, a.rot * Vector3.forward) / gap, gap, false);
                    tt.traffic.ShowReplay(j, true, Vector3.Lerp(a.pos, b.pos, u), Quaternion.Slerp(a.rot, b.rot, u),
                                          a.spin + turn * u, hard);
                }
                else
                {
                    var near = u < 0.5f ? a : b;
                    tt.traffic.ShowReplay(j, near.on, near.pos, near.rot, near.spin, true);
                }
            }
        }

        /// <summary>Write the recorded state into the things that read the
        /// car: hubs, wheel meshes, body lean, and the controller fields the
        /// audio, lights and smoke look at.</summary>
        /// <param name="t">The replay time the picture shows: on the step the step's own, between two steps
        /// <see cref="DrawnReplayTime"/> (the bodies are drawn a step behind; the gauges, the brake lamps, the wheels
        /// and the body's lean led them by one).</param>
        void ApplyVisuals(float t)
        {
            foreach (var tr in tracks)
            {
                var c = tr.car;
                if (c == null || tr.frames.Count == 0) continue;
                var f = Sample(tr, t);
                c.currentRPM = f.rpm;
                c.currentGear = f.gear;
                c.speedKmh = f.speedKmh;
                c.forwardSpeed = f.forwardSpeed;
                c.throttleInput = f.throttle;
                c.brakeInput = f.brake;
                c.handbrakeInput = (f.flags & FlagHandbrake) != 0;
                c.rearSlipAngle = f.slipR;
                c.frontSlipAngle = f.slipF;
                c.anyWheelGrounded = (f.flags & FlagGrounded) != 0;
                c.onRoad = (f.flags & FlagOnRoad) != 0;
                if (tr.bodyRoot != null) tr.bodyRoot.localRotation = FaceShell ? Turned(f.lean, tr.turn, TurnOf(tr.body)) : f.lean;
                if ((f.flags & FlagSeat) != 0 && c.wheelHubs != null && c.wheelHubs.Length >= 4)
                {
                    if (tr.bodyRoot != null) tr.bodyRoot.localPosition = f.bodyPos;
                    SetHubY(c.wheelHubs[0], f.hub0); SetHubY(c.wheelHubs[1], f.hub1);
                    SetHubY(c.wheelHubs[2], f.hub2); SetHubY(c.wheelHubs[3], f.hub3);
                }
                if (c.wheelHubs != null)
                    for (int i = 0; i < Mathf.Min(2, c.wheelHubs.Length); i++)
                        if (c.wheelHubs[i] != null)
                            c.wheelHubs[i].localRotation = Quaternion.Euler(0f, f.steerDeg, 0f);
                if (c.wheelMeshes != null && c.wheelMeshes.Length >= 4)
                {
                    SetRoll(c.wheelMeshes[0], f.roll0); SetRoll(c.wheelMeshes[1], f.roll1);
                    SetRoll(c.wheelMeshes[2], f.roll2); SetRoll(c.wheelMeshes[3], f.roll3);
                }
                // The contacts feed the smoke and the marks: each axle at its
                // own recorded slide, seated at the wheel.
                // WheelContact is a struct: read, edit, WRITE BACK.
                if (c.wheelContacts != null && c.wheelHubs != null)
                    for (int i = 0; i < Mathf.Min(4, c.wheelContacts.Length, c.wheelHubs.Length); i++)
                    {
                        var wc = c.wheelContacts[i];
                        wc.grounded = (f.flags & FlagGrounded) != 0;
                        wc.onRoad = (f.flags & FlagOnRoad) != 0;
                        wc.slide = i >= 2 ? f.slideR : f.slideF;
                        wc.load = c.massKg * 9.81f * 0.25f;
                        wc.normal = Vector3.up;
                        wc.forward = c.transform.forward;
                        if (c.wheelHubs[i] != null)
                            wc.point = c.wheelHubs[i].position - Vector3.up * c.wheelRadius;
                        c.wheelContacts[i] = wc;
                    }
            }
        }

        static void SetHubY(Transform hub, float y)
        {
            if (hub == null) return;
            var lp = hub.localPosition;
            lp.y = y;
            hub.localPosition = lp;
        }

        static void SetRoll(Transform mesh, float deg)
        {
            if (mesh != null) mesh.localRotation = Quaternion.Euler(deg, 0f, 0f);
        }

        // ------------------------------------------------------------------
        //  The load
        // ------------------------------------------------------------------
        /// <summary>
        /// Freeze the island for playback. The component that drives it goes
        /// to sleep, as it always did; what is new is that every body on the
        /// island goes KINEMATIC, because a dynamic box the replay writes a
        /// pose into is a box gravity and the solver immediately take back.
        /// Interpolation off so a transform write is what gets drawn, and
        /// speculative contacts first because PhysX refuses swept CCD on a
        /// kinematic body and says so on every step.
        /// </summary>
        void BeginCargo()
        {
            var live = PizzaCargo.Instance;
            if (live != null) live.enabled = false;
            var ct = cargoTrack;
            if (ct == null || ct.cargo == null || ct.Samples == 0) return;

            int n = ct.parts.Length;
            ct.savedPos = new Vector3[n];
            ct.savedRot = new Quaternion[n];
            for (int j = 0; j < n; j++)
                if (ct.parts[j] != null)
                { ct.savedPos[j] = ct.parts[j].position; ct.savedRot[j] = ct.parts[j].rotation; }

            // Asked for NOW, not at attach: opening a box adds the bodies of
            // its pizza and lid, and those have to stand still too.
            ct.bodies = ct.cargo.GetComponentsInChildren<Rigidbody>(true);
            int m = ct.bodies.Length;
            ct.savedKinematic = new bool[m];
            ct.savedInterp = new RigidbodyInterpolation[m];
            ct.savedCcd = new CollisionDetectionMode[m];
            ct.savedVel = new Vector3[m];
            ct.savedSpin = new Vector3[m];
            for (int i = 0; i < m; i++)
            {
                var b = ct.bodies[i];
                if (b == null) continue;
                ct.savedKinematic[i] = b.isKinematic;
                ct.savedInterp[i] = b.interpolation;
                ct.savedCcd[i] = b.collisionDetectionMode;
                if (!b.isKinematic) { ct.savedVel[i] = b.linearVelocity; ct.savedSpin[i] = b.angularVelocity; }
                b.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                b.isKinematic = true;
                b.interpolation = RigidbodyInterpolation.None;
            }
        }

        /// <summary>Put the load back exactly as the replay found it — poses,
        /// body flags and the velocities it had — and wake its driver with
        /// its motion memory wiped, because the car it rides in has just been
        /// teleported back from wherever the replay left it.</summary>
        void EndCargo()
        {
            var ct = cargoTrack;
            if (ct != null && ct.cargo != null && ct.bodies != null && ct.savedPos != null)
            {
                // Poses FIRST, while every body is still kinematic and nothing
                // can argue with the write.
                for (int j = 0; j < ct.parts.Length; j++)
                    if (ct.parts[j] != null)
                        ct.parts[j].SetPositionAndRotation(ct.savedPos[j], ct.savedRot[j]);
                for (int i = 0; i < ct.bodies.Length; i++)
                {
                    var b = ct.bodies[i];
                    if (b == null) continue;
                    b.position = b.transform.position;
                    b.rotation = b.transform.rotation;
                    b.isKinematic = ct.savedKinematic[i];
                    b.collisionDetectionMode = ct.savedCcd[i];
                    b.interpolation = ct.savedInterp[i];
                    if (!b.isKinematic) { b.linearVelocity = ct.savedVel[i]; b.angularVelocity = ct.savedSpin[i]; }
                }
                ct.bodies = null;
                ct.savedPos = null;
            }
            var live = PizzaCargo.Instance;
            if (live != null)
            {
                live.ForgetMotion();
                live.enabled = true;
            }
        }

        /// <summary>The clock the cars are DRAWN at. They are moved on the
        /// physics step and interpolated, which shows the pose one step behind
        /// the step's own and slides toward it over the frames between — so
        /// the load, which is written directly, samples the same moment or it
        /// leads the car by a step.</summary>
        bool seated;
        float DrawnReplayTime()
        {
            if (!PictureClock.On && paused) return replayTime;
            // placed outright (a seek) and not stepped since: no interpolation, the pose is this moment's
            if (PictureClock.On && seated) return replayTime;
            float dt = Time.fixedDeltaTime;
            float into = Mathf.Clamp(Time.time - Time.fixedTime, 0f, dt);
            float rate = PictureClock.On ? (Hold ? 0f : Rate) : 1f;   // (a deck scanning steps by its rate)
            return Mathf.Clamp(replayTime + (into - dt) * rate, 0f, Mathf.Max(0f, Duration));
        }

        void LateUpdate()
        {
            if (playing) ApplyCargo(DrawnReplayTime());
        }

        /// <summary>Write the load's recorded pose at replay time
        /// <paramref name="t"/>, parents before children.</summary>
        void ApplyCargo(float t)
        {
            var ct = cargoTrack;
            if (ct == null || ct.cargo == null || ct.bodies == null) return;
            if (!CargoSampleAt(ct, t, out int k0, out int k1, out float u)) return;
            int n = ct.parts.Length;
            for (int j = 0; j < n; j++)
            {
                var p = ct.parts[j];
                if (p == null) continue;
                int a = k0 * n + j, b = k1 * n + j;
                p.SetPositionAndRotation(Vector3.Lerp(ct.pos[a], ct.pos[b], u),
                                         Quaternion.Slerp(ct.rot[a], ct.rot[b], u));
            }
        }

        /// <summary>The two cargo samples either side of replay time t, as
        /// indices into the track's own lists, and how far between them.</summary>
        bool CargoSampleAt(CargoTrack ct, float t, out int k0, out int k1, out float u)
        {
            k0 = k1 = 0; u = 0f;
            int samples = ct.Samples;
            if (samples == 0 || ct.parts.Length == 0 || times.Count == 0) return false;
            int i;
            if (times.Count == 1 || t <= times[0]) { i = 0; u = 0f; }
            else if (t >= times[times.Count - 1]) { i = times.Count - 1; u = 0f; }
            else
            {
                i = IndexAt(t);
                float t0 = times[i], t1 = times[i + 1];
                u = t1 > t0 ? Mathf.Clamp01((t - t0) / (t1 - t0)) : 0f;
            }
            k0 = Mathf.Clamp(i - ct.first, 0, samples - 1);
            k1 = Mathf.Clamp(i + 1 - ct.first, 0, samples - 1);
            if (k0 == k1) u = 0f;
            return true;
        }

        /// <summary>The load's condition at the replay clock, when a replay
        /// with a recorded load is on screen — what the Pizza Cam's caption
        /// reads instead of the load's condition at the flag.</summary>
        public bool TryCargoCondition(out float condition)
        {
            condition = 1f;
            var ct = cargoTrack;
            if (!playing || ct == null || !CargoSampleAt(ct, replayTime, out int k0, out int k1, out float u))
                return false;
            condition = Mathf.Lerp(ct.condition[k0], ct.condition[k1], u);
            return true;
        }

        /// <summary>The car's state at a replay time, interpolated between
        /// the two samples either side of it.</summary>
        Frame Sample(CarTrack tr, float t)
        {
            int n = tr.frames.Count;
            if (n == 0) return default;
            if (n == 1 || t <= times[0]) return tr.frames[0];
            if (t >= times[n - 1]) return tr.frames[n - 1];
            int i = IndexAt(t);
            float t0 = times[i], t1 = times[i + 1];
            float u = t1 > t0 ? Mathf.Clamp01((t - t0) / (t1 - t0)) : 0f;
            return Lerp(tr.frames[i], tr.frames[i + 1], u, t1 - t0);
        }

        /// <summary>Largest sample index whose time is not past t. Evenly
        /// spaced samples make the guess exact almost always; the walk
        /// covers a dropped step either side.</summary>
        int IndexAt(float t)
        {
            int n = times.Count;
            int i = Mathf.Clamp(Mathf.FloorToInt(t * indexHz), 0, n - 2);
            while (i > 0 && times[i] > t) i--;
            while (i < n - 2 && times[i + 1] <= t) i++;
            return i;
        }

        public static Frame Lerp(Frame a, Frame b, float u, float gap = 1f / SampleHz)
        {
            float mps = (a.forwardSpeed + b.forwardSpeed) * 0.5f;
            return new Frame
            {
                pos = Vector3.Lerp(a.pos, b.pos, u),
                rot = Quaternion.Slerp(a.rot, b.rot, u),
                lean = Quaternion.Slerp(a.lean, b.lean, u),
                bodyPos = Vector3.Lerp(a.bodyPos, b.bodyPos, u),
                hub0 = Mathf.Lerp(a.hub0, b.hub0, u), hub1 = Mathf.Lerp(a.hub1, b.hub1, u),
                hub2 = Mathf.Lerp(a.hub2, b.hub2, u), hub3 = Mathf.Lerp(a.hub3, b.hub3, u),
                steerDeg = Mathf.Lerp(a.steerDeg, b.steerDeg, u),
                rpm = Mathf.Lerp(a.rpm, b.rpm, u),
                speedKmh = Mathf.Lerp(a.speedKmh, b.speedKmh, u),
                forwardSpeed = Mathf.Lerp(a.forwardSpeed, b.forwardSpeed, u),
                throttle = Mathf.Lerp(a.throttle, b.throttle, u),
                brake = Mathf.Lerp(a.brake, b.brake, u),
                roll0 = RollBetween(a.roll0, b.roll0, u, mps, gap, true), roll1 = RollBetween(a.roll1, b.roll1, u, mps, gap, false),
                roll2 = RollBetween(a.roll2, b.roll2, u, mps, gap, true), roll3 = RollBetween(a.roll3, b.roll3, u, mps, gap, false),
                slipF = Mathf.Lerp(a.slipF, b.slipF, u), slipR = Mathf.Lerp(a.slipR, b.slipR, u),
                slideF = Mathf.Lerp(a.slideF, b.slideF, u), slideR = Mathf.Lerp(a.slideR, b.slideR, u),
                gear = u < 0.5f ? a.gear : b.gear,
                lap = u < 0.5f ? a.lap : b.lap,
                place = u < 0.5f ? a.place : b.place,
                flags = u < 0.5f ? a.flags : b.flags,
            };
        }

        // ------------------------------------------------------------------
        //  For the self-test: the pure parts, without a scene.
        // ------------------------------------------------------------------
        // ------------------------------------------------------------------
        //  THE TAPE (2026-11-16): what a tape copies out, and what it loads
        // ------------------------------------------------------------------
        /// <summary>The recorded field, in recording order.</summary>
        public int TrackCount => tracks.Count;
        public CarController TrackCar(int i) => i >= 0 && i < tracks.Count ? tracks[i].car : null;
        public string TrackName(int i) => i >= 0 && i < tracks.Count ? tracks[i].name : "";
        public IReadOnlyList<Frame> TrackFrames(int i) => tracks[i].frames;
        public IReadOnlyList<float> SampleTimes => times;
        /// <summary>The recording is over (the flag and its tail, or a replay
        /// has been watched): it will not grow any more.</summary>
        public bool RecordingDone => !recording && times.Count > 1;
        /// <summary>The traffic pool's live cars at sample k, for the tape's
        /// value (near misses). False before the traffic's first sample or
        /// with none.</summary>
        public bool TrafficAt(int k, List<Vector3> into)
        {
            into.Clear();
            var tt = trafficTrack;
            if (tt == null || tt.n <= 0 || k < tt.first || k - tt.first >= tt.Samples) return false;
            int b = (k - tt.first) * tt.n;
            for (int j = 0; j < tt.n; j++)
            {
                var pz = tt.poses[b + j];
                if (pz.on) into.Add(pz.pos);
            }
            return true;
        }

        /// <summary>
        /// Load a TAPE in place of the race just run: these cars, these
        /// samples (one list of frames per car, each as long as
        /// <paramref name="t"/>). The recorder stops; nothing of a load or of
        /// the traffic rides on a tape. Call before <see cref="Begin"/>. The frames are put right in place for the shells
        /// and the wheels of today (OneTurn, UnfoldWheels). <paramref name="cuts"/>: a montage's joins.
        /// </summary>
        public bool LoadTape(List<CarController> cars, List<float> t, List<List<Frame>> frames, List<string> names, List<float> cuts = null)
        {
            if (playing || cars == null || t == null || frames == null || t.Count < 2) return false;
            tracks.Clear(); times.Clear();
            times.AddRange(t);
            for (int i = 0; i < cars.Count && i < frames.Count; i++)
            {
                var c = cars[i];
                if (c == null || frames[i] == null || frames[i].Count != t.Count) continue;
                var body = c.GetComponent<CarBody>();
                float turn = 0f;
                if (FaceShell)
                {
                    turn = OneTurn(frames[i], times, cuts);
                    bool wheels = UnfoldWheels(frames[i], times, c.wheelRadius);
                    if (Mathf.Abs(Mathf.DeltaAngle(turn, TurnOf(body))) > 0.5f || wheels)
                        Debug.Log($"[Replay] car {i} ({NameOf(c)}): recorded with its shell turned {turn:0}, this shell needs {TurnOf(body):0}{(wheels ? "; its wheels' angles unfolded" : "")}");
                }
                tracks.Add(new CarTrack
                {
                    car = c, body = body,
                    bodyRoot = body != null ? body.bodyRoot : null,
                    frames = frames[i],
                    turn = turn,
                    name = names != null && i < names.Count && !string.IsNullOrEmpty(names[i]) ? names[i] : NameOf(c),
                });
            }
            recording = false;
            cargoTrack = null;
            trafficTrack = null;
            float dur = times[times.Count - 1] - times[0];
            indexHz = dur > 0f ? (times.Count - 1) / dur : SampleHz;
            return tracks.Count > 0;
        }

        /// <summary>Watch this car (a tape opens on the player's own).</summary>
        public void Watch(int i) => SetFocus(i);
        /// <summary>The measuring run (PerfTour.Still.cs): its keys.</summary>
        public void ToolPause(bool v) => paused = v;
        public void ToolLens(CamMode m) => SetMode(m, flash: false);

        /// <summary>Feed synthetic frames straight in. Test only.</summary>
        public void InjectForTest(CarController car, List<float> t, List<Frame> frames)
        {
            tracks.Clear(); times.Clear();
            times.AddRange(t);
            tracks.Add(new CarTrack { car = car, frames = frames, name = "TEST" });
            recording = false;
            cargoTrack = null;
            trafficTrack = null;
        }
        public Frame SampleForTest(float t) => tracks.Count > 0 ? Sample(tracks[0], t) : default;
        public int FrameCount => times.Count;
        /// <summary>For the play-mode check: the Time.fixedTime of the first
        /// sample, so a trace taken on the same steps can be lined up with
        /// the replay clock; and the clock of sample k.</summary>
        public float RecordStartFixedTime => recordT0;

        /// <summary>VIEW-1220 (owner, PC133: "cars start the replay with the damage that the car finished the
        /// race with"): the game clock the replay's picture stands at, on the clock the damage ledger stamps
        /// its incidents with (Time.time in the physics step = Time.fixedTime, the recorder's own). On a tape that
        /// brought its hits along (TapeHits): the tape's own clock, which they are timed by. False with neither: nothing
        /// plays, or a tape from before.</summary>
        public static bool DriveClock(out float gameTime)
        {
            gameTime = 0f;
            var r = Instance;
            if (r == null || !r.playing) return false;
            if (TapePlayback.Active) { gameTime = r.replayTime; return TapePlayback.Current.hits != null; }
            if (r.recordT0 < 0f) return false;
            gameTime = r.recordT0 + r.replayTime;
            return true;
        }
        public float SampleClock(int k) => times[Mathf.Clamp(k, 0, times.Count - 1)];
        /// <summary>How many samples of a load were recorded (0 = none), and
        /// the recorder sample index the first of them was taken on.</summary>
        public int CargoSamples => cargoTrack != null ? cargoTrack.Samples : 0;
        public int CargoFirstSample => cargoTrack != null ? cargoTrack.first : -1;
        /// <summary>How many samples of the traffic were recorded, and from
        /// which recorder sample.</summary>
        public int TrafficSamples => trafficTrack != null ? trafficTrack.Samples : 0;
        public int TrafficFirstSample => trafficTrack != null ? trafficTrack.first : -1;
    }
}
