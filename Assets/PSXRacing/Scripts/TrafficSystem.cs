using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// HOW MUCH TRAFFIC A RACE HAS - the owner, 2026-09-30: "there needs to be
    /// a toggle to determine traffic amount for each race (none, light,
    /// medium, heavy, rush hour)". Chosen on the pre-race page and the
    /// planner, written into the booking (RaceBooking.trafficPick), carried to
    /// the race in <see cref="RaceHandoff.TrafficLevel"/>.
    ///
    /// Each level is a DENSITY (cars per km, per direction - split across the
    /// lanes when a direction has more than one) and a FLOW (how fast it
    /// cruises against the posted limit, and how much of it runs in platoons,
    /// nose to tail behind a slower car). RUSH HOUR is the dense, slow,
    /// bunched one, both directions. NONE puts nothing on the road.
    ///
    /// A race with no level asked for (a delivery, a test drive, a call-out
    /// from the RIVALS page, an old booking) gets the level nearest to what
    /// its HOUR used to put on the road: the old per-hour table, mapped.
    /// </summary>
    public static class TrafficLevels
    {
        public const int None = 0, Light = 1, Medium = 2, Heavy = 3, RushHour = 4, Count = 5;
        public static readonly string[] Names = { "NONE", "LIGHT", "MEDIUM", "HEAVY", "RUSH HOUR" };
        /// <summary>Cars per km, per LANE (owner, 2026-11-02: "the 'Rush
        /// Hour' traffic [in Charlotte] feels like normal/light traffic"). It
        /// was per direction, split across the lanes: a three-lane arterial at
        /// RUSH HOUR had a car every 230 m in each lane. A two-lane mountain
        /// road (a lane each way) is as it was.</summary>
        public static readonly float[] PerKm = { 0f, 1.5f, 4.5f, 8f, 13f };
        /// <summary>Cruising speed as a share of the posted limit, the slowest
        /// and the fastest driver.</summary>
        public static readonly float[] CruiseMin = { 0.82f, 0.82f, 0.82f, 0.78f, 0.50f };
        public static readonly float[] CruiseMax = { 1.05f, 1.05f, 1.05f, 1.00f, 0.72f };
        /// <summary>Share of cars born close behind the one before (a
        /// platoon), rather than at the level's random spacing.</summary>
        public static readonly float[] PlatoonShare = { 0f, 0f, 0.10f, 0.25f, 0.60f };
        /// <summary>What each HOUR put on the road before the setting existed
        /// (cars per km per lane: Dawn, Morning, Noon, Afternoon, Sunset, Dusk,
        /// Night) - kept only to map an hour to its nearest level.</summary>
        static readonly float[] HourPerKm = { 2.5f, 6f, 4.5f, 6f, 4.5f, 2f, 0.8f };

        public static bool Valid(int level) => level >= 0 && level < Count;
        public static string Name(int level) => Valid(level) ? Names[level] : "BY THE HOUR";

        /// <summary>The level nearest to what this hour used to put on the
        /// road: dawn, dusk and night LIGHT, the day MEDIUM.</summary>
        public static int ForHour(int hour) => ForClock(-1, hour);

        /// <summary>
        /// The level the clock puts on the road when nobody picked one - a
        /// meet challenge, a delivery, a test drive, a rival's call-out, a
        /// booking left to the hour. Owner 2026-11-15: "Whenever I challenge
        /// an NPC at a car meet to race, the traffic always seems to be set on
        /// Rush Hour, despite it being midnight on a weekend. Traffic during
        /// these times should be Light, Extremely Light, or None." The PC
        /// profile used to answer RUSH HOUR at every hour (PlatformProfile.
        /// MaxTraffic); now the clock decides on every platform. The NIGHT is
        /// NONE or LIGHT by calendar day (alternating, so the pre-race page and
        /// the race agree); with no day known it is LIGHT, as before.
        /// PSX_TRAFFIC_CLOCK=0: the old PC RUSH HOUR.
        /// </summary>
        public static int ForClock(int day, int hour)
        {
            if (!ClockOn && PlatformProfile.MaxTraffic) return RushHour;
            if (hour == TimeOfDay.Night && day >= 0) return (day & 1) == 0 ? None : Light;
            float d = HourPerKm[Mathf.Clamp(hour, 0, HourPerKm.Length - 1)];
            int best = Light;
            for (int i = 0; i < Count; i++)
                if (Mathf.Abs(PerKm[i] - d) < Mathf.Abs(PerKm[best] - d)) best = i;
            return best;
        }

        public static bool ClockOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_CLOCK") != "0";

        /// <summary>The level a race runs: the one asked for, or the clock's.</summary>
        public static int Resolve(int pick, int hour, int day = -1) => Valid(pick) ? pick : ForClock(day, hour);

        /// <summary>The next level on the button: NONE .. RUSH HOUR, round.</summary>
        public static int Step(int level) => Valid(level) ? (level + 1) % Count : Light;

        /// <summary>Whether a venue has traffic to set at all. A drag strip -
        /// and a real road closed for a drag (Bogue Banks) - has none: two
        /// cars and a tree (TrafficSystem.Begin).</summary>
        public static bool VenueHasTraffic(TrackCatalog.TrackDef def) =>
            def != null && !def.IsDragEvent && !def.IsRoam &&
            !def.IsDeckRun;   // traffic runs ON the race path: never up a deck's aisles or its driveway
    }

    /// <summary>
    /// Moving traffic on the race tracks, during races AND deliveries.
    ///
    /// The owner, 2026-09-25: "Cars should drive on the right side of the road.
    /// This is North America." Asked to pin it down: traffic in both modes,
    /// TWO-WAY (same-direction cars in the right lane, oncoming in the left),
    /// density set by the HOUR ("less at night. Random, not every x meters"),
    /// and REAL PHYSICS - a traffic car is a solid rigidbody, a hit damages the
    /// player's car and counts as a HIT for the pizza like a wall does.
    ///
    /// HOW A TRAFFIC CAR DRIVES. Not the racers' tyre model: a traffic car is a
    /// rigidbody whose VELOCITY is servoed along its lane every physics step,
    /// floating on the road surface (gravity off, the box's own ground
    /// clearance keeps it off the tarmac, so no seam can snag it). Because the
    /// velocity is real, the contact solver sees a 1.4-tonne car moving at that
    /// speed and a collision exchanges momentum honestly. The moment anything
    /// hits it hard enough, the servo lets go for good: gravity on, friction
    /// on, and it becomes a WRECK that stays where physics leaves it.
    ///
    /// LANES come from the road the builder painted: one lane each way on
    /// every two-way venue (lane centres half a US lane, 1.83 m, either side of
    /// the centreline), more where the road is wide enough, and all lanes one
    /// way on a one-way road (TrackDef.oneWay). Right of the direction of
    /// travel, always.
    ///
    /// WHERE THEY ARE: a window round the player, 200 m behind to 700 m ahead
    /// along the road. Cars are born at the far edge ahead - the same-direction
    /// ones to be caught, the oncoming ones to come at you - with RANDOM gaps
    /// (exponential, mean set by the hour), and are recycled once they fall
    /// out of the window. A small pool, built up front: the cost stays flat
    /// however long the track is.
    ///
    /// THE REPLAY RECORDS IT (owner, 2026-09-26: "traffic cars are not
    /// visible in the replays" - it used to hide while one played). Every pool
    /// car's pose and wheel roll is sampled on the recorder's step
    /// (<see cref="Capture"/>); for playback the pool is frozen kinematic
    /// (<see cref="BeginReplay"/>), posed from the recording
    /// (<see cref="ShowReplay"/>) and put back exactly on the way out.
    /// </summary>
    public partial class TrafficSystem : MonoBehaviour
    {
        public static TrafficSystem Instance { get; private set; }

        // ---- the knobs -------------------------------------------------------
        // How MANY and how FAST come from the race's level (TrafficLevels).
        const float Behind = 200f, Ahead = 700f;
        /// <summary>RUSH HOUR's window ahead: the pool it would take to fill
        /// 700 m of both lanes at its density is a pool a phone pays for in
        /// draw calls on every straight.</summary>
        const float AheadRush = 560f;
        /// <summary>No closer than this to any car in the lane, at birth.</summary>
        const float MinGap = 22f;
        /// <summary>...and inside a platoon: nose to tail, which the
        /// following model then opens out to its time gap.</summary>
        const float PlatoonGapMin = 14f, PlatoonGapMean = 8f;
        /// <summary>The pool: enough for the window at the level's density
        /// with a margin, within these bounds.</summary>
        const int PoolMin = 8, PoolMax = 30;
        /// <summary>...on a PC: per-lane density on a city route's six lanes
        /// wants twice the phone's thirty.</summary>
        const int PoolMaxDesktop = 64;
        /// <summary>How far past the tarmac edge a yielding driver puts its
        /// outer side: onto the 0.9 m paved verge strip, 5 cm short of its
        /// edge (a stage's guard wall stands 1.1 m out).</summary>
        public const float VergeUseM = 0.85f;
        /// <summary>A racer sitting this close behind (m), for this long (s),
        /// and even a driver who was not going to move over pulls onto the
        /// verge and lifts - the courtesy of a mountain road.</summary>
        const float TailedNearM = 38f, TailedYieldS = 3.5f;
        const float LaneM = City.RoadProfiles.LaneM;
        /// <summary>Lateral grip a traffic driver is willing to use in a bend.</summary>
        public const float CornerAccel = 2.6f;
        /// <summary>Following distance at a stop, and the time gap above it.</summary>
        const float StopGap = 9f, TimeGap = 1.4f;
        /// <summary>A soaked road's share of the cruise and the bend's grip,
        /// and its stretch of the time gap (Seasons.WetT scales them in).</summary>
        const float WetCruise = 0.90f, WetCornerAccel = 0.80f, WetTimeGap = 1.35f;
        /// <summary>A hit that changes the car's speed by this much (m/s) ends
        /// the drive.</summary>
        const float WreckSpeed = 1.5f;

        // ---- cityai round 3 (11-26): the traffic side of the city races' junction block and head-ons ----------
        /// <summary>A KNOCK IS NOT A WRECK (PSX_TRAFFIC_SOFTKNOCK, LAB row TRAFFIC SHRUGS OFF KNOCKS). A hit that changes
        /// the car's speed by less than <see cref="SoftKnockMps"/> stops it for <see cref="SoftKnockHoldS"/> and it
        /// drives on. The wreck logs of the editor tours (CltC7, C1, H6, I-485 West): every touch in a junction box, by a
        /// rival or by another traffic car, was 1.5-5.0 m/s; every real crash was 7.8 m/s or more (barriers, rails,
        /// a 18.9 m/s nose-in). 6 m/s splits the two.</summary>
        public static bool SoftKnockOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_SOFTKNOCK") != "0";
        const float SoftKnockMps = 6f, SoftKnockHoldS = 1.5f;
        /// <summary>Soft knocks this race, for the harness (time, what, speed).</summary>
        public readonly List<string> SoftKnockLog = new List<string>();
        /// <summary>A WRECK IS PASSED, NOT QUEUED BEHIND (PSX_TRAFFIC_ROUND_WRECK, LAB row TRAFFIC GOES ROUND WRECKS): a
        /// wreck ahead in the lane is met like a racer standing there: the car eases out to the outside at a crawl and
        /// goes by where the lane and the verge have the room; else it waits behind it.</summary>
        public static bool RoundWreckOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_ROUND_WRECK") != "0";
        /// <summary>A CAR STANDING IN THE LANE IS SEEN BY ITS FOOTPRINT (PSX_TRAFFIC_SEE_STANDING, LAB row TRAFFIC STOPS FOR
        /// STANDING CARS). The lane test was centre to centre within 1.9 m: a racer standing slewed in the oncoming lane,
        /// its centre 2.2 m off the traffic car's line, was not "in the lane" and the car drove into it at 30 km/h (the
        /// Tryon head-ons, three of three). Now: its half width across the lane at its heading, this car's, and 0.3 m;
        /// and one coming the other way closes the gap by its own speed.</summary>
        public static bool SeeStandingOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_SEE_STANDING") != "0";
        /// <summary>LANES ROUND A SHARP CORNER (PSX_TRAFFIC_LANE_CORNERS, LAB row TRAFFIC LANES ON CORNERS). The race
        /// path turns a junction's corner within two 4 m waypoints, and a lane 5.5 m off the line turned faster than the
        /// line could carry it: at CltC7's 118 deg University City -> N Tryon corner the outer lane's car swept back
        /// across the inner one (traffic into traffic, 2-4 a race). The lane's heading is now the line's averaged over a
        /// window wide enough for the widest lane, so every lane turns on a radius larger than its offset.</summary>
        public static bool LaneCornersOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_LANE_CORNERS") != "0";
        /// <summary>The traffic's own update, ms a physics step (the harness: mean, p99 over the run).</summary>
        public static readonly List<float> StepMs = new List<float>(65536);
        // (cityai round 5) the lane fit's own share of each step (ms), and how many cars looked a step at most
        public static readonly List<float> FitMs = new List<float>(65536);
        public static int FitLooksMax;
        // (cityai round 5) the step's parts, ms summed: measure field, recycle, spawn, drive; steps; live cars summed
        public static readonly double[] PartMs = new double[4]; public static long PartN, LiveSum;
        public static readonly List<string> SlowSteps = new List<string>(); static int lastGc;   // steps over 2 ms
        // the main thread's own CPU cycles (QueryThreadCycleTime), turned into ms by the cycles a ms of the ordinary steps
        // took: a slow step the thread did not spend running was taken from it by the machine (other processes), not
        // spent in the traffic code. Dev tour only (WreckTrace).
        static double cycSum, cycMs, cycPerMs;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern System.IntPtr GetCurrentThread();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(System.IntPtr h, out ulong cycles);
        internal static ulong ThreadCycles() { return QueryThreadCycleTime(GetCurrentThread(), out ulong c) ? c : 0; }
#else
        internal static ulong ThreadCycles() => 0;
#endif
        /// <summary>Thread cycles to ms by the ordinary traffic steps' own rate (-1 before any is measured).</summary>
        internal static double CyclesToMs(ulong c) => cycPerMs > 0 ? c / cycPerMs : -1;
        static readonly System.Diagnostics.Stopwatch fitSw = new System.Diagnostics.Stopwatch();
        static int fitLooksStep;
        /// <summary>Gap between the collision box and the road, driving.</summary>
        const float RideClear = 0.22f;
        /// <summary>...and once it is a wreck.</summary>
        const float WreckFloor = 0.01f;

        /// <summary>The owner's traffic cars twice (the taxi and the two
        /// police liveries once), then the pack's everyday shells for variety.
        /// THE LIST WITHOUT THE OWNER'S VEHICLE PACK: with the kit in the
        /// build (TrafficKit, 2026-11-15) the pools are dealt by
        /// <see cref="TrafficModels"/>, where the placeholder here
        /// (ford_transit) is replaced by the pack's vehicles. camry_2001 left
        /// for his sedan_98 on 2026-12-24 (TrafficModels.Current).</summary>
        internal static readonly string[] Keys =
        {
            "crown_victoria", "sedan_98", "ford_transit", "volvo_estate",
            "crown_victoria", "sedan_98", "ford_transit", "bmw_e30",
            "fullsize_taxi", "fullsize_police", "fullsize_trooper",
            "sedan_98", "audi_saloon", "euro_hatch", "sedan_98",
            "citroen_cx", "jdm_pickup", "landrover", "classic_van",
        };

        // ---- state -------------------------------------------------------------
        RaceManager rm;
        TrackPath path;
        float total;
        /// <summary>Cars per km per direction this race (the level's).</summary>
        float perKm;
        /// <summary>The level this race runs (TrafficLevels), resolved from
        /// the handoff and the hour.</summary>
        public int Level { get; private set; }
        int poolSize;
        /// <summary>Lateral lane centres, metres right of the centreline, per
        /// direction: +1 is the race direction, -1 against it.</summary>
        readonly List<float> lanesFwd = new List<float>(), lanesBack = new List<float>();
        /// <summary>Is there ONCOMING traffic on this road - and so a lane the
        /// racers must keep out of except to pass (AIDriver)?</summary>
        public bool TwoWay => lanesBack.Count > 0;
        /// <summary>The middle of the race direction's lanes, metres right of
        /// the centreline (0 when there are none).</summary>
        public float RaceLanesCentre
        {
            get
            {
                if (lanesFwd.Count == 0) return 0f;
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (float l in lanesFwd) { lo = Mathf.Min(lo, l); hi = Mathf.Max(hi, l); }
                return (lo + hi) * 0.5f;
            }
        }
        readonly List<Car> pool = new List<Car>();
        readonly List<Car> live = new List<Car>();
        int playerHint = -1;
        bool started, replaying;
        int roadMask;
        /// <summary>The window, shrunk on a loop too short for it: at most
        /// 0.45 of the lap ahead and 0.25 behind, or a car born "ahead" is born
        /// behind the player.</summary>
        float ahead, behind;
        /// <summary>The field (player and racers): where each is along the road
        /// this step, measured ONCE per step - NearestIndex without a hint scans
        /// the whole path.</summary>
        readonly List<(Vector3 pos, float s, Vector3 vel)> field = new List<(Vector3, float, Vector3)>();
        /// <summary>(round 3) Each field car's heading (flat), parallel to <see cref="field"/>.</summary>
        readonly List<Vector3> fieldFwd = new List<Vector3>();
        int[] fieldHints = new int[0];

        /// <summary>The traffic bodies now on the road, for the racers'
        /// avoidance (AIDriver).</summary>
        public readonly List<Rigidbody> Obstacles = new List<Rigidbody>();
        /// <summary>Half the width of each of <see cref="Obstacles"/>, same
        /// order: a pass is planned round the car that is there, not round a
        /// 2.4 m allowance that fits a Transit and wastes a lane on a Golf.</summary>
        public readonly List<float> ObstacleHalfW = new List<float>();
        /// <summary>...and which stream each is in: +1 with the race, -1 the
        /// oncoming one - a car queued in the other lane is still in it.</summary>
        public readonly List<int> ObstacleDir = new List<int>();
        /// <summary>...and where each is ALONG the road (metres, the path's
        /// own measure: waypoint index x spacing). The racers' oncoming guard
        /// measures up the road with it: in a straight line a car on the leg
        /// below a switchback is "ahead", and a whole field held its lane
        /// behind a slow car for it (AI at the limit, 2026-10-07).</summary>
        public readonly List<float> ObstacleS = new List<float>();

        /// <summary>
        /// HOW A DRIVER TAKES A RACER COMING (owner, 2026-09-26: "traffic
        /// should have variance; sometimes move to side of road, brake, be
        /// oblivious"). Rolled per car at birth (TemperOdds). A racer is
        /// COMING when one closes from behind in this car's direction, or one
        /// is on its way toward it from ahead.
        ///   Normal    - keeps its lane and its speed; minds only what is ahead.
        ///   Yielder   - eases onto the shoulder and lifts to three-quarters.
        ///   Braker    - stays in lane and brakes to under half its speed.
        ///   Oblivious - does nothing about it, and wanders a little in its lane.
        /// </summary>
        public enum Temper { Normal, Yielder, Braker, Oblivious }

        /// <summary>Normal, Yielder, Braker, Oblivious - shares at birth.</summary>
        static readonly float[] TemperOdds = { 0.40f, 0.30f, 0.15f, 0.15f };
        /// <summary>How far behind (m) a racer is noticed, and how far ahead
        /// an oncoming one is.</summary>
        const float NoticeBehindM = 70f, NoticeAheadM = 110f;
        /// <summary>How fast (m/s) a driver moves across its lane.</summary>
        const float LaneShiftMps = 1.8f;
        /// <summary>
        /// STEERED, NOT SLID (owner, 2026-11-02: "traffic cars move sideways to
        /// avoid racers... they just slide sideways"). A move across the road
        /// was the car's position slewed at a constant rate with the body held
        /// along the lane, wheels straight. Now the move has a speed profile -
        /// LaneShiftAccel (m/s^2) up and down, never past the rate it stops in
        /// - the body faces where the car is going, and the front wheels turn
        /// for the yaw it makes, in a bend as well. A car can only go across
        /// as fast as its heading takes it: no more than MaxCrabTan of its
        /// speed (12 degrees), so a car at a standstill does not move over.
        /// </summary>
        const float LaneShiftAccel = 1.5f, MaxCrabTan = 0.21f;
        /// <summary>Going round a stopped racer: noticed this far ahead (m),
        /// passed at this crawl (m/s) with this much air (m); a racer's half
        /// width, about.</summary>
        const float EdgeLookM = 30f, EdgeCreepMps = 2.5f, EdgeAirM = 0.35f, RacerHalfM = 0.95f;
        /// <summary>...held out to a car's length past it (m), at no more than
        /// this (m/s) while beside it.</summary>
        const float EdgePastM = 5f, EdgePassMps = 6f;
        /// <summary>Most the front wheels turn (degrees), and how quickly the
        /// drawn angle follows the one the yaw asks for (1/s).</summary>
        const float MaxSteerDeg = 32f, SteerFollow = 8f;

        /// <summary>FEEL-1220: peak |drawn roll| of any traffic car since load (for checks).</summary>
        public static float PeakTrafficRoll;

        class Car
        {
            /// <summary>The drawn body's lean, by its class and size (BodyRoll, 2026-12-22).</summary>
            public BodyRoll.TrafficLean lean;
            public GameObject go;
            public Rigidbody rb;
            public Transform[] wheels;
            public float wheelR;
            public bool active, wrecked;
            public int dir;          // +1 with the race, -1 against
            public float lat;        // lane centre, m right of the centreline
            /// <summary>Where it actually is across the road, slewing toward
            /// the lane centre or, for a Yielder with a racer coming, toward
            /// the shoulder. Place puts the car here.</summary>
            public float latNow;
            /// <summary>How fast latNow is moving (m/s, + right).</summary>
            public float latVel;
            /// <summary>Going round a stopped racer: the line it holds (NaN
            /// when it is not), until it is at edgeEndS.</summary>
            public float edgeLat = float.NaN, edgeEndS;
            /// <summary>The body's heading last step (degrees), for its yaw
            /// rate; the front wheels' drawn angle; which wheels are the
            /// fronts, and the wheelbase between the axles.</summary>
            public float yawWas, steer;
            public bool haveYaw;
            public bool[] front;
            public float wheelBase;
            /// <summary>The drawn body and its rest pose: it is the SHELL that
            /// turns toward a move across the road, not the box.</summary>
            public Transform shell;
            public Quaternion shellRest;
            /// <summary>Its four tyres on the road (2026-12-23); null for a shell without four wheels.</summary>
            public TrafficStance stance;
            public Temper temper;
            public float wanderPhase;
            public float s;          // metres along the path
            public float speed, cruise;
            /// <summary>Half the collision box's width.</summary>
            public float halfW;
            /// <summary>Seconds a racer has sat close behind this car
            /// (TailedNearM), leaking away once it has gone.</summary>
            public float tailed;
            /// <summary>A street racer behind it flashed its lamps (AIDriver.StreetHeld): until then it makes what room it can.</summary>
            public float flashedUntil = -1f;
            public float spin;
            public int hint = -1;
            public float wreckedAt;
            /// <summary>The velocity this step handed the body. If it comes
            /// back different, a contact changed it: that is a HIT.</summary>
            public Vector3 commanded;
            public bool hasCommand;
            public string lastContact;
            /// <summary>The box as driven (lifted clear of the road) and as the
            /// bake measured it (down to the ground).</summary>
            public BoxCollider box;
            public Vector3 rideCenter, rideSize, fullCenter, fullSize;
            /// <summary>(round 3) Held still after a soft knock until this time.</summary>
            public float knockHoldUntil;
            public float knockWindowAt; public int knocks;
            public float lastRacerAt = -100f;
            public float fitNext, fitLane, fitRoomM = float.PositiveInfinity;
            public string lastContactPath; public Vector3 lastContactPt;   // (cityai round 5) what it hit, where
            public Vector3[] trail; public int trailN; public float trailNext;  // (cityai round 5) last 3 s, WreckTrace only
            public string why; public float vWant, dbgGap, dbgLeaderV;   // (cityai round 6) dev trace: the rule that set its speed
            public float mergeWait;   // (cityai round 6) seconds waited under 2 m/s for a gap to change lane into
            public float blockedS;   // (HISROWS 12-21) seconds stood behind a stopped car with no way round on the pavement
            public TrafficContact contact;   // (cityai round 6) the racer touching it now
            public float stagedUntil;   // (cityai round 6) dev harness: a staged wreck is kept until then
            public float pushedUntil;   // (cityai round 6) a push from behind counts as one knock until then
            public Vector3 lastTarget; public bool haveTarget;   // (traffic faults 11-30) the lane point it was sent to last step
            public Vector3 laneVel; public float bornAt; public float standAt = -1f; public bool standLogged;   // (traffic faults 11-30) dev: the velocity its lane gives it; when born
        }

        /// <summary>The traffic's own dice (12-25). It drew from Unity's one stream, which the tyre smoke, the spray and the sounds
        /// draw from as well, by the clock of the machine: the same race run twice was the same to the centimetre for 17 s and then
        /// another one, and a rule could not be compared with its twin.</summary>
        static System.Random dice = new System.Random(1999);
        static float Die => (float)dice.NextDouble();
        static float DieIn(float lo, float hi) => lo + (hi - lo) * Die;

        /// <summary>Called by RaceManager.Start once the path is final (a
        /// reverse twin has been turned round by then).</summary>
        public static void Begin(RaceManager race)
        {
            if (race == null || race.path == null || race.path.Count < 10) return;
            // A drag strip is two cars and a tree; a car wandering across it is
            // not traffic, it is a fault.
            if (race.path.drag) return;
            // A DECK RUN has no traffic and no lanes: the path is already the
            // aisle's right-hand lane, and lanes laid on it would push every
            // racer a lane further right - into the columns.
            if (!TrafficLevels.VenueHasTraffic(TrackCatalog.At(RaceHandoff.TrackIndex)) &&
                TrackCatalog.At(RaceHandoff.TrackIndex).IsDeckRun) return;
            if (Instance != null) return;
            dice = new System.Random(Random.Range(1, int.MaxValue));
            var go = new GameObject("Traffic");
            Instance = go.AddComponent<TrafficSystem>();
            Instance.Init(race);
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void Init(RaceManager race)
        {
            rm = race;
            path = race.path;
            total = path.TotalLength;
            roadMask = 1 << 8;

            // THE RACE'S LEVEL: the one the player set, or the hour's own.
            Level = TrafficLevels.Resolve(RaceHandoff.TrafficLevel, TimeOfDay.Current,
                RaceHandoff.FromLifeSim ? RaceHandoff.CalendarDay : -1);
            perKm = TrafficLevels.PerKm[Level];

            float want = Level == TrafficLevels.RushHour ? AheadRush : Ahead;
            ahead = path.HasEnds ? want : Mathf.Min(want, total * 0.45f);
            behind = path.HasEnds ? Behind : Mathf.Min(Behind, total * 0.25f);

            var def = TrackCatalog.At(RaceHandoff.TrackIndex);
            bool oneWay = def != null && def.oneWay;
            // The lanes are laid whatever the level: an EMPTY road is still a
            // two-way road, and the racers keep to their side of it (AIDriver's
            // lane discipline hangs off TwoWay) - NONE means no cars, not a
            // closed circuit.
            BuildLanes(path.roadWidth, oneWay);
            if (!oneWay) MapOneWay(def);
            MapPavement(def);
            lineDef = def; if (SmoothBendOn) MapLine();
            laidOnLine = OnLine;

            // Enough cars for the window at this density, both ways, with a
            // quarter over for the random gaps; none at all for NONE.
            int lanesAll = Mathf.Max(1, lanesFwd.Count + lanesBack.Count);
            float expected = (ahead + behind) / 1000f * perKm * lanesAll;
            int poolMax = Application.isMobilePlatform ? PoolMax : PoolMaxDesktop;
            poolSize = Level == TrafficLevels.None ? 0
                     : Mathf.Clamp(Mathf.CeilToInt(expected * 1.25f) + 3, PoolMin, poolMax);
            for (int i = 0; i < poolSize; i++) pool.Add(Build(TrafficModels.RaceKey(i)));
        }

        /// <summary>
        /// ONE-WAY STREETS UNDER A CITY RACE (aipass 11-17): the strip lays its lanes both ways along the whole route,
        /// so on a stretch of one-way street the oncoming stream drove the wrong way down it - and a rival's own map
        /// (its routed road) said one-way there, so it kept no guard against it (CltC2 at MEDIUM: 12 meets in a race).
        /// Per waypoint of a city race's path, the route's own edge under it (the route's edges in order, nearest);
        /// no oncoming car is born on a one-way waypoint, and one about to drive onto one turns off out of the
        /// camera's view (Recycle). PSX_TRAFFIC_ONEWAY=0: both ways everywhere, as before. Null on other venues.
        /// </summary>
        bool[] oneWayWp;
        /// <summary>A stage's wide stretch in a reverse race: no car going with the race is born here (null: anywhere).</summary>
        bool[] noWithWp;
        public int OneWayWaypoints { get; private set; }
        static readonly bool OneWayOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_ONEWAY") != "0";
        void MapOneWay(TrackCatalog.TrackDef def)
        {
            oneWayWp = null; OneWayWaypoints = 0;
            if (path.HasWide)
            {
                // a stage's divided stretch (TrackPath.wideFlag): where no oncoming car can be, none is born and none drives on
                var no = new bool[path.Count];
                for (int i = 0; i < no.Length; i++) if ((path.WideFlags(i) & 2) != 0) { no[i] = true; OneWayWaypoints++; }
                if (OneWayWaypoints > 0) oneWayWp = no;
                // turned round, the lane with the race has no way of its own across the stretch's end (flag 8): no car is born in the 600 m
                // before it, the racers have passed the others by then
                noWithWp = null; int before = Mathf.RoundToInt(600f / path.spacing);
                for (int i = 0; i < no.Length; i++)
                    if ((path.WideFlags(i) & 8) != 0) { if (noWithWp == null) noWithWp = new bool[path.Count]; for (int q = 0; q <= before; q++) noWithWp[path.Wrap(i - q)] = true; }
                return;
            }
            if (!OneWayOn || def == null || !def.IsCityRace) return;
            var map = City.CityMap.Get();
            var route = map != null ? map.RouteById(def.cityRoute) : null;
            if (route == null || route.edges == null || route.edges.Length == 0) return;
            int len = route.edges.Length, n = path.Count;
            var flags = new bool[n];
            int k = -1;
            for (int i = 0; i < n; i++)
            {
                Vector3 w = path.GetPoint(i);
                var p = new Vector2(w.x, w.z);
                int best = 0; float bestD = float.MaxValue;
                // the first waypoint against every edge of the route; then the route's edges in order round the last
                int from = k < 0 ? 0 : k - 1, to = k < 0 ? len - 1 : k + 3;
                for (int kk = from; kk <= to; kk++)
                {
                    int e = route.loop ? ((kk % len) + len) % len : kk;
                    if (e < 0 || e >= len) continue;
                    float d = PolylineDist(map.edges[route.edges[e]].pts, p);
                    if (d < bestD) { bestD = d; best = e; }
                }
                k = best;
                flags[i] = map.edges[route.edges[k]].oneway;
                if (flags[i]) OneWayWaypoints++;
            }
            if (OneWayWaypoints > 0) oneWayWp = flags;
        }
        /// <summary>
        /// (cityai round 4) THE PAVEMENT UNDER EACH LANE (PSX_TRAFFIC_LANES_FIT, LAB row TRAFFIC KEEPS TO PAVEMENT). The strip
        /// lays its lanes at one width the whole race; where the route's own road is narrower (a ramp, a merge, a
        /// narrowing) the outer lanes ran into the barriers and rails: every static-object wreck of the H6 and I-485 West
        /// runs was a car in a +-5.5 m lane, with no racer near (s 788-3185 on H6, a cluster at s 1724 on I-485 West).
        /// Per waypoint of a city race's path: metres from the line to the drawn pavement edge either side (the route's
        /// own edge under it, LineModel's extents); a car whose lane does not fit ahead moves to the nearest lane of its
        /// direction that does, and slows to a crawl where none does. Null elsewhere (stages): no change.
        /// </summary>
        float[] pave0R, pave0L;   // measured from the race line
        float[] pave1R, pave1L;   // measured from the traffic's own line where a step was evened out (MapLine); null: no such line
        float[] paveR => SmoothBendOn && pave1R != null ? pave1R : pave0R;
        float[] paveL => SmoothBendOn && pave1L != null ? pave1L : pave0L;
        /// <summary>(cityai round 5) the mapped pavement either side of the strip's line at s (NaN: no map).</summary>
        public float PaveAt(float s, bool right) { if (paveR == null) return float.NaN; int i = Mathf.RoundToInt(Wrap(s) / path.spacing); i = path.HasEnds ? Mathf.Clamp(i, 0, paveR.Length - 1) : ((i % paveR.Length) + paveR.Length) % paveR.Length; return right ? paveR[i] : paveL[i]; }
        public float RoadHalf => path != null ? path.roadWidth * 0.5f : 0f;
        public System.Collections.Generic.IReadOnlyList<float> LanesFwd => lanesFwd; public System.Collections.Generic.IReadOnlyList<float> LanesBack => lanesBack;
        public static bool LanesFitOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_LANES_FIT") != "0";
        const float LaneFitAirM = 0.35f;
        /// <summary>(cityai round 5) PSX_TRAFFIC_GAP_STANDING: a lane change or a move out round a stopped racer needs the
        /// strip it moves across clear of every other traffic car, standing ones included, by where each car physically is.
        /// Off = round 4.</summary>
        /// <summary>(cityai round 5) PSX_TRAFFIC_LANE_DROP: the lane look reaches 70 m+ (merge before a narrowing), a car
        /// with no gap stops short of where its lane ends, and none is born in a lane that ends within 70 m. Off = round 4.</summary>
        public static bool LaneDropOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_LANE_DROP") != "0";
        public static bool GapCountsStandingOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_GAP_STANDING") != "0";
        /// <summary>(cityai round 6) PSX_TRAFFIC_LANE_END_NOSE (LAB row TRAFFIC NOSES IN, LANE END; 0 = round 5). Round 5's car
        /// with no gap stops short of where its lane ends and waits for a hole of 22 m plus 1.5 s of every faster car's
        /// closing: beside a flowing lane that hole may never come, and the car stands in a live lane. Now (1) the longer
        /// it has waited under 2 m/s the shorter the gap it takes (to 14 m plus 0.8 s of closing after <see cref="NoseInS"/>;
        /// the car behind in that lane sees it as its leader the moment it starts across); (2) a lane change starts only
        /// with the road ahead in its own lane to finish the move in; (3) a car caught part way across by a leader that
        /// stopped creeps on at <see cref="NoseCreepMps"/> while there is a metre of road, so it does not rest across
        /// the lane line.</summary>
        public static bool LaneEndNoseOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_LANE_END_NOSE") != "0";
        /// <summary>(cityai round 6) PSX_TRAFFIC_KNOCK_BY_TOUCH (LAB row TRAFFIC KNOCK: WHO TOUCHES; 0 = round 5). A hit
        /// is named by the car's last contact EVENT, and a touch that goes on has no new event: a rival riding a traffic
        /// car's tail from a queue (touching for seconds) knocked it 2.0-2.9 m/s where the lane turns into the West 3rd
        /// Street junction (Tryon s 1460), the name on record was the Ground it had brushed 4 s earlier, and a touch by a
        /// car that TRAFFIC SHRUGS OFF KNOCKS stops for 1.5 s became a wreck in the only lane (PC79 exe seed 0, and the
        /// editor: the same spot, the same 10.2 m/s). Now a knock while a racer is pressing on the car is that
        /// racer's.</summary>
        public static bool KnockByTouchOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_KNOCK_BY_TOUCH") != "0";
        /// <summary>(traffic faults 11-30) SERVO SPEED IS THE CAR'S SPEED (PSX_TRAFFIC_SERVO_CAP, LAB row TRAFFIC SERVO: REAL
        /// SPEED). The body is handed its lane's own motion plus a pull back onto the lane of at most
        /// <see cref="ServoPullMps"/>, not (target - position) / step whatever the distance (Place).</summary>
        public static bool ServoCapOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_SERVO_CAP") != "0";
        const float ServoPullMps = 4f, ServoRacerM = 14f;
        bool RacerWithin(Vector3 p, float m)
        {
            foreach (var f in field) { float dx = f.pos.x - p.x, dz = f.pos.z - p.z; if (dx * dx + dz * dz < m * m) return true; }
            return false;
        }
        /// <summary>For the harness: knocks renamed to the racer touching the car.</summary>
        public static int KnocksRenamed, PushedOn;
        const float NoseInS = 4f, NoseCreepMps = 1.2f;
        /// <summary>For the harness: lane changes begun after a wait at a lane end, and car-steps that crept a move out.</summary>
        public static int NoseIns; public static long NoseCreeps;
        bool SideClear(Car c, float fromLat, float toLat, float back, float ahead)
        {
            float lo = Mathf.Min(fromLat, toLat) - c.halfW - 0.3f, hi = Mathf.Max(fromLat, toLat) + c.halfW + 0.3f;
            foreach (var o in live)
            {
                if (o == c) continue;
                float ds = Delta(c.s, o.s) * c.dir;
                if (ds < back || ds > ahead) continue;
                if (o.latNow + o.halfW < lo || o.latNow - o.halfW > hi) continue;
                return false;
            }
            return true;
        }

        void MapPavement(TrackCatalog.TrackDef def)
        {
            pave0R = pave0L = pave1R = pave1L = null;
            if (!LanesFitOn || def == null || !def.IsCityRace) return;
            var map = City.CityMap.Get();
            var route = map != null ? map.RouteById(def.cityRoute) : null;
            if (route == null || route.edges == null || route.edges.Length == 0) return;
            pave0R = new float[path.Count]; pave0L = new float[path.Count];
            Pavement(path, map, route, path.GetPoint, path.GetTangent, null, pave0R, pave0L);
        }

        /// <summary>The pavement either side of a line that runs with the race path, waypoint for waypoint
        /// (<paramref name="only"/>: those marked 2, the evened steps; null: all).</summary>
        public static void Pavement(TrackPath path, City.CityMap map, City.CityMap.Route route, System.Func<int, Vector3> at, System.Func<int, Vector3> along, byte[] only, float[] pr, float[] pl)
        {
            int len = route.edges.Length, n = path.Count;
            int k = -1;
            for (int i = 0; i < n; i++)
            {
                Vector3 w = at(i);
                var p = new Vector2(w.x, w.z);
                int best = 0; float bestD = float.MaxValue;
                int from = k < 0 ? 0 : k - 1, to = k < 0 ? len - 1 : k + 3;
                for (int kk = from; kk <= to; kk++)
                {
                    int e = route.loop ? ((kk % len) + len) % len : kk;
                    if (e < 0 || e >= len) continue;
                    float d = PolylineDist(map.edges[route.edges[e]].pts, p);
                    if (d < bestD) { bestD = d; best = e; }
                }
                k = best;
                if (only != null && only[i] != 2) continue;
                var ed = map.edges[route.edges[k]];
                // the edge's point nearest the waypoint, and its arc
                float sAt = 0f; float bd = float.MaxValue; Vector2 o = p;
                for (int q = 0; q + 1 < ed.pts.Length; q++)
                {
                    var a = ed.pts[q]; var ab = ed.pts[q + 1] - a;
                    float L2 = ab.sqrMagnitude; if (L2 < 1e-8f) continue;
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / L2);
                    var c = a + ab * t; float dd = (p - c).sqrMagnitude;
                    if (dd < bd) { bd = dd; sAt = ed.s[q] + t * (ed.s[q + 1] - ed.s[q]); o = c; }
                }
                Vector3 t3 = along(i); var tp = new Vector2(t3.x, t3.z).normalized;
                var right = new Vector2(tp.y, -tp.x);
                int sgn = Vector2.Dot(ed.TangentAt(sAt), tp) >= 0f ? 1 : -1;
                float latO = Vector2.Dot(o - p, right);
                pr[i] = Mathf.Max(2f, latO + ed.PaveEdgeM(sAt, sgn));
                pl[i] = Mathf.Max(2f, -latO + ed.PaveEdgeM(sAt, -sgn));
            }
        }

        /// <summary>(HISROWS 12-21, <see cref="SmoothBendOn"/>) THE TRAFFIC'S OWN LINE on a city race: the race line with its
        /// junction corners laid as bends and its sideways steps evened out (<see cref="TrafficLine"/>), both within the
        /// drawn pavement. Null on every other venue: a stage's or a circuit's road was built along its own line, so the
        /// row changes nothing there.</summary>
        TrafficLine line;
        /// <summary>The line the lanes were last laid on (the row flips live: Relay).</summary>
        bool laidOnLine;
        bool OnLine => SmoothBendOn && line != null;
        /// <summary>The traffic's own line while the row is on (dev traces, checks).</summary>
        public TrafficLine Line => OnLine ? line : null;
        /// <summary>(REVIEW136 12-21) laid the first time the row is on, at race load or as it is switched on: with the row off a race
        /// neither waits for it (up to half a second on c7 and c2, in Mono on a busy machine) nor can fail in it.</summary>
        TrackCatalog.TrackDef lineDef; bool lineTried;
        void MapLine()
        {
            line = null; lineTried = true; var def = lineDef;
            if (def == null || !def.IsCityRace) return;
            var map = City.CityMap.Get();
            var route = map != null ? map.RouteById(def.cityRoute) : null;
            if (route == null || route.edges == null || route.edges.Length == 0) return;
            try
            {
                var own = TrafficLine.Build(path, map, lanesFwd, lanesBack, pave0R, pave0L, CornerAccel);
                if (own == null) return;
                float[] pr = null, pl = null;
                if (pave0R != null)
                {
                    pr = (float[])pave0R.Clone(); pl = (float[])pave0L.Clone();
                    Pavement(path, map, route, i => own.p[path.Wrap(i)], i => own.t[path.Wrap(i)], own.kind, pr, pl);
                }
                pave1R = pr; pave1L = pl; line = own;
            }
            catch (System.Exception e) { Debug.LogError("[Traffic] its own line failed, the race line instead: " + e); line = null; pave1R = pave1L = null; return; }
            Debug.Log("[Traffic] " + line.Describe());
        }
        /// <summary>The row flipped with cars on the road: each is put on its lane's new point outright (a servo would
        /// throw a car in a corner some metres in one step).</summary>
        void Relay()
        {
            if (SmoothBendOn && !lineTried) MapLine();
            if (laidOnLine == OnLine) return;
            laidOnLine = OnLine;
            foreach (var c in live) if (!c.wrecked) { Place(c, true); c.hasCommand = false; }
        }

        /// <summary>Does a car of half width hw at lane lat fit the pavement at s?</summary>
        bool LaneFits(float s, float lat, float hw)
        {
            if (paveR == null) return true;
            int i = Mathf.RoundToInt(Wrap(s) / path.spacing);
            i = path.HasEnds ? Mathf.Clamp(i, 0, paveR.Length - 1) : ((i % paveR.Length) + paveR.Length) % paveR.Length;
            return lat + hw + LaneFitAirM <= paveR[i] && -lat + hw + LaneFitAirM <= paveL[i];
        }

        /// <summary>The lane this car keeps over the next stretch: its own, or the nearest of its direction that fits
        /// the pavement all the way (NaN: none does).</summary>
        float FittingLane(Car c)
        {
            // (round 5) THE LANE DROP: the strip lays four lanes where a bridge carries three (S Tryon over I-277, s 746-910:
            // parapets 5.4-5.6 m either side of the line, the outer lanes need 6.75 m). The look reaches far enough to merge
            // before the taper (it looked 30-45 m and merged in the taper, into standing cars), and the distance the own
            // lane still fits is kept, to stop short of the drop when the merge has no gap.
            float look = LaneDropOn ? Mathf.Max(70f, c.speed * 4f + 20f) : Mathf.Max(30f, c.speed * 2.5f + 10f);
            c.fitRoomM = float.PositiveInfinity;
            float FitsFor(float lat) { for (float d = 0f; d <= look; d += path.spacing) if (!LaneFits(c.s + c.dir * d, lat, c.halfW)) return d; return float.PositiveInfinity; }
            float own = FitsFor(c.lat);
            if (float.IsPositiveInfinity(own)) return c.lat;
            c.fitRoomM = own;
            var lanes = c.dir > 0 ? lanesFwd : lanesBack;
            float best = float.NaN, bestD = float.MaxValue;
            foreach (float l in lanes)
            {
                if (Mathf.Abs(l - c.lat) < 0.05f || !float.IsPositiveInfinity(FitsFor(l))) continue;
                float d = Mathf.Abs(l - c.lat);
                if (d < bestD) { bestD = d; best = l; }
            }
            return best;
        }

        static float PolylineDist(Vector2[] pts, Vector2 p)
        {
            float best = float.MaxValue;
            if (pts == null) return best;
            for (int j = 0; j + 1 < pts.Length; j++)
            {
                Vector2 a = pts[j], ab = pts[j + 1] - a;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                float d = (a + ab * t - p).sqrMagnitude;
                if (d < best) best = d;
            }
            return best;
        }
        /// <summary>
        /// HELD SHORT OF A ONE-WAY STREET (tier1 11-23): an oncoming car the camera can see could not turn off where its
        /// road becomes one-way (Recycle only takes it out of view), so it drove on down the one-way street against
        /// the traffic. Now it slows to a stop OneWayHoldM short of where the one-way starts - a driver waiting to turn
        /// off - and goes out of the race (Recycle) once no camera sees it; the cars behind queue behind it as behind
        /// any stopped car. And an oncoming car out of view is taken off anywhere within OneWayLookM of a one-way
        /// stretch, not only in its last 20 m. PSX_TRAFFIC_ONEWAY_HOLD=0: as aipass left it.
        /// </summary>
        static bool OneWayHoldOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_ONEWAY_HOLD") != "0";
        const float OneWayHoldM = 12f, OneWayLookM = 120f;
        /// <summary>Metres from s, driving dir, to the first one-way waypoint within look (+inf if none).</summary>
        float OneWayAheadM(float s, int dir, float look)
        {
            if (oneWayWp == null) return float.PositiveInfinity;
            for (float d = 0f; d <= look; d += path.spacing)
            {
                float at = s + dir * d;
                if (path.HasEnds && (at < 0f || at > total)) break;
                if (OneWayAt(at)) return d;
            }
            return float.PositiveInfinity;
        }

        /// <summary>Is the race path one-way (by the city's map) at this many metres along it?</summary>
        bool OneWayAt(float s)
        {
            if (oneWayWp == null) return false;
            int i = Mathf.RoundToInt(Wrap(s) / path.spacing);
            i = path.HasEnds ? Mathf.Clamp(i, 0, oneWayWp.Length - 1) : ((i % oneWayWp.Length) + oneWayWp.Length) % oneWayWp.Length;
            return oneWayWp[i];
        }

        /// <summary>Lane centres as the painter lays them out: US lanes packed
        /// from the centre line out, as many as fit with a 0.4 m shoulder.</summary>
        void BuildLanes(float width, bool oneWay) => LaneCentres(width, oneWay, lanesFwd, lanesBack);
        /// <summary>The strip's lanes for a road this wide (the traffic line's check lays the same).</summary>
        public static void LaneCentres(float width, bool oneWay, List<float> lanesFwd, List<float> lanesBack)
        {
            lanesFwd.Clear(); lanesBack.Clear();
            // A lane is a US lane where there is room for one, and otherwise
            // the road's own share: a mountain road is two 10 ft (3.05 m)
            // lanes, and 3.66 m lanes on it put the cars' centres 0.2 m off
            // where its lanes are.
            if (oneWay)
            {
                int n = Mathf.Max(1, Mathf.FloorToInt((width - 0.8f) / LaneM));
                float lw = Mathf.Min(LaneM, width / n);
                for (int k = 0; k < n; k++) lanesFwd.Add((k - (n - 1) * 0.5f) * lw);
                return;
            }
            int per = Mathf.Max(1, Mathf.FloorToInt((width - 0.8f) / (2f * LaneM)));
            float laneW = Mathf.Min(LaneM, width / (2f * per));
            for (int k = 0; k < per; k++)
            {
                lanesFwd.Add((k + 0.5f) * laneW);      // right of the race direction
                lanesBack.Add(-(k + 0.5f) * laneW);    // right of the oncoming direction
            }
        }

        Car Build(string key)
        {
            var def = TrafficModels.Load(key);
            var go = new GameObject("Traffic_" + key);
            go.transform.SetParent(transform, false);
            // Layer 2 like every car: the player's suspension rays skip it, so
            // a car alongside is a car to hit, not a ramp to climb.
            var shell = OnFoot.CarShell.Spawn(go.transform, def,
                TrafficModels.NextPaint(def), out _, solid: false);
            TrafficModels.Dress(shell, def);   // the owner's pack: its far level (nothing on any other shell)
            // The box stops RideClear above the ground, whatever the bake says:
            // the car floats on its lane point, and a box that reaches the
            // tarmac grazes it on every crest and dip (the first play check
            // wrecked three cars in thirty seconds "hit by Road at 19 m/s").
            var box = go.AddComponent<BoxCollider>();
            // As wide as the shell CarShell just scaled to its reference car.
            float boxW = def.colliderSize.x * CarModelLibrary.WidthScale(def, 0);
            float top = def.colliderCenter.y + def.colliderSize.y * 0.5f;
            float bottom = Mathf.Max(def.colliderCenter.y - def.colliderSize.y * 0.5f, RideClear);
            box.center = new Vector3(0f, (top + bottom) * 0.5f, 0f);
            box.size = new Vector3(boxW, Mathf.Max(0.3f, top - bottom), def.colliderSize.z);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 1400f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CarController.TrafficSweep;   // (CarController.Sweep.cs says why)
            rb.useGravity = false;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
            // The shell's own measured lamps, slid as CarShell slid the body -
            // the lifted, shrunk box buried them inside the car.
            var lights = go.AddComponent<CarLights>();
            lights.box = box;
            lights.shellDef = def;
            lights.shellZ = -def.colliderCenter.z;
            var contact = go.AddComponent<TrafficContact>();

            var wheels = new List<Transform>();
            if (shell != null)
                for (int i = 0; i < 4; i++)
                {
                    var w = shell.Find("Wheel" + i);
                    if (w != null) wheels.Add(w);
                }
            // The fronts: the wheels ahead of the middle of the four (the shell
            // faces +Z), and the wheelbase between the two axles.
            var front = new bool[wheels.Count];
            float wheelBase = 2.6f;
            if (wheels.Count >= 2)
            {
                float mid = 0f;
                foreach (var w in wheels) mid += w.localPosition.z;
                mid /= wheels.Count;
                float zf = 0f, zr = 0f; int nf = 0, nr = 0;
                for (int i = 0; i < wheels.Count; i++)
                {
                    float z = wheels[i].localPosition.z;
                    front[i] = z > mid;
                    if (front[i]) { zf += z; nf++; } else { zr += z; nr++; }
                }
                if (nf > 0 && nr > 0) wheelBase = Mathf.Max(1.5f, zf / nf - zr / nr);
            }
            go.SetActive(false);
            return new Car
            {
                go = go, rb = rb, contact = contact, wheels = wheels.ToArray(), wheelR = Mathf.Max(0.2f, def.wheelRadius),
                front = front, wheelBase = wheelBase,
                shell = shell, shellRest = shell != null ? shell.localRotation : Quaternion.identity, stance = TrafficStance.For(shell),
                lean = new BodyRoll.TrafficLean { degPerG = BodyRoll.TrafficDegPerG(TrafficModels.KindOf(key), boxW, top) },
                halfW = boxW * 0.5f,
                box = box, rideCenter = box.center, rideSize = box.size,
                // A WRECK has no suspension to stand on, so its box reaches
                // down to the tyres' contact. The baked box stops at the sills,
                // like a driven car's: a wreck resting on that sat 35 cm into
                // the road.
                fullCenter = new Vector3(0f, (top + WreckFloor) * 0.5f, 0f),
                fullSize = new Vector3(boxW, top - WreckFloor, def.colliderSize.z),
            };
        }

        // ---- the road ---------------------------------------------------------
        float Wrap(float s) => path.HasEnds ? s : Mathf.Repeat(s, total);

        /// <summary>Signed along-road distance from a to b, the short way round
        /// on a loop.</summary>
        float Delta(float a, float b)
        {
            float d = b - a;
            if (!path.HasEnds)
            {
                if (d > total * 0.5f) d -= total;
                else if (d < -total * 0.5f) d += total;
            }
            return d;
        }

        void Sample(float s, out Vector3 pos, out Vector3 tan)
        {
            if (OnLine) { line.Sample(s, out pos, out tan); return; }
            float f = s / path.spacing;
            int i = Mathf.FloorToInt(f);
            float t = f - i;
            pos = Vector3.Lerp(path.GetPoint(i), path.GetPoint(i + 1), t);
            tan = Vector3.Slerp(path.GetTangent(i), path.GetTangent(i + 1), t).normalized;
        }

        /// <summary>Metres of road from car c to race metre so, + the way it drives: along its own lane where the traffic
        /// has its own line (on the inside of a corner ten race metres are five of road, and two cars at the race
        /// line's gap would touch), else along the race line as it always was.</summary>
        float AheadM(Car c, float so)
        {
            float d = Delta(c.s, so) * c.dir;
            if (!OnLine || d <= 0f || d > 160f) return d;
            return Mathf.Max(0.01f, line.Metres(line.LaneOf(c.lat, c.dir), c.s, so) * c.dir);
        }

        /// <summary>
        /// The player's metres along the race path, the traffic window's centre. In a CHECKPOINT race he may leave the
        /// suggested route for any street: while he is more than 40 m off it the window holds where he left it, and
        /// when he comes back an unhinted scan finds him wherever he rejoined (no ghost window dragged along a road
        /// he is not on).
        /// </summary>
        float PlayerS()
        {
            var pos = rm.playerCar.transform.position;
            if (rm.Checkpoints == null) return SOf(pos, ref playerHint);
            int h = path.NearestIndex(pos, playerHint);
            var w = path.GetPoint(h);
            bool off = new Vector2(pos.x - w.x, pos.z - w.z).sqrMagnitude > 40f * 40f;
            if (off)
            {
                if (!playerOff) { playerOff = true; heldS = playerHint * path.spacing; }
                if (Time.frameCount % 25 == 0)
                {
                    int full = path.NearestIndex(pos);
                    var fw = path.GetPoint(full);
                    if (new Vector2(pos.x - fw.x, pos.z - fw.z).sqrMagnitude <= 40f * 40f) { playerOff = false; playerHint = full; return full * path.spacing; }
                }
                return heldS;
            }
            playerOff = false;
            playerHint = h;
            return h * path.spacing;
        }
        bool playerOff; float heldS;

        float SOf(Vector3 p, ref int hint)
        {
            hint = path.NearestIndex(p, hint);
            return hint * path.spacing;
        }

        /// <summary>1/radius of the road around s, looking a few points either
        /// way - enough for a driver to slow before a bend, not only in it.</summary>
        float Curvature(float s, int dir)
        {
            int i = Mathf.FloorToInt(s / path.spacing);
            float k = 0f;
            for (int j = 0; j <= 10; j++)
            {
                int w = i + j * dir;
                if (path.HasEnds && (w < 0 || w >= path.Count)) break;
                if (path.curvatures != null && path.curvatures.Length == path.Count)
                    k = Mathf.Max(k, Mathf.Abs(path.curvatures[path.Wrap(w)]));
                else
                {
                    Vector3 a = path.GetTangent(w), b = path.GetTangent(w + dir);
                    k = Mathf.Max(k, Vector3.Angle(a, b) * Mathf.Deg2Rad / path.spacing);
                }
            }
            return k;
        }

        // ---- the loop ---------------------------------------------------------
        void FixedUpdate()
        {
            if (rm == null || rm.playerCar == null) return;

            // A replay is posing the pool from its recording: nothing drives.
            if (replaying || RaceReplay.Playing) { Obstacles.Clear(); ObstacleHalfW.Clear(); ObstacleDir.Clear(); ObstacleS.Clear(); return; }

            // Nothing moves on the road until the race is on: a car arriving
            // at a grid of four stationary racers would be a pile-up the
            // player did not cause.
            if (!started)
            {
                if (rm.State != RaceManager.RaceState.Racing) return;
                started = true;
                Populate();
            }

            var swStep = System.Diagnostics.Stopwatch.StartNew();
            fitSw.Reset(); fitLooksStep = 0;
            ulong cyc0 = WreckTrace ? ThreadCycles() : 0;
            Relay();   // (the row flipped: every car onto its lane's new line)
            float ps = PlayerS();
            double p0 = swStep.Elapsed.TotalMilliseconds;
            MeasureField();
            double p1 = swStep.Elapsed.TotalMilliseconds;
            Recycle(ps);
            double p2 = swStep.Elapsed.TotalMilliseconds;
            SpawnAtEdge(ps);
            double p3 = swStep.Elapsed.TotalMilliseconds;
            float dt = Time.fixedDeltaTime;
            foreach (var c in live) Drive(c, dt);
            double p4 = swStep.Elapsed.TotalMilliseconds;
            int gcNow = System.GC.CollectionCount(0);
            if (p4 > 2.0 && SlowSteps.Count < 40)
                SlowSteps.Add($"{Time.time:0.0} s: {p4:0.00} ms (this thread ran {(WreckTrace && cycPerMs > 0 ? (ThreadCycles() - cyc0) / cycPerMs : -1):0.00} ms of it) - field {p1 - p0:0.00} recycle {p2 - p1:0.00} spawn {p3 - p2:0.00} drive {p4 - p3:0.00} (lane fit {fitSw.Elapsed.TotalMilliseconds:0.00}), {live.Count} cars, {fitLooksStep} lane looks, gc {(gcNow != lastGc ? "YES" : "no")}, frame {Time.frameCount}");
            lastGc = gcNow;
            if (WreckTrace && p4 < 1.0 && p4 > 0.05) { ulong dc = ThreadCycles() - cyc0; cycSum += dc; cycMs += p4; cycPerMs = cycSum / cycMs; }
            PartMs[0] += p1 - p0; PartMs[1] += p2 - p1; PartMs[2] += p3 - p2; PartMs[3] += p4 - p3; PartN++; LiveSum += live.Count;
            Obstacles.Clear();
            ObstacleHalfW.Clear();
            ObstacleDir.Clear();
            ObstacleS.Clear();
            foreach (var c in live) { Obstacles.Add(c.rb); ObstacleHalfW.Add(c.halfW); ObstacleDir.Add(c.dir); ObstacleS.Add(c.s); }
            if (StepMs.Count < 200000) { StepMs.Add((float)swStep.Elapsed.TotalMilliseconds); if (paveR != null) FitMs.Add((float)fitSw.Elapsed.TotalMilliseconds); }
            if (fitLooksStep > FitLooksMax) FitLooksMax = fitLooksStep;
        }

        void MeasureField()
        {
            field.Clear(); fieldFwd.Clear();
            var cars = rm.allCars;
            if (fieldHints.Length != cars.Count)
            {
                fieldHints = new int[cars.Count];
                for (int i = 0; i < fieldHints.Length; i++) fieldHints[i] = -1;
            }
            for (int i = 0; i < cars.Count; i++)
            {
                var car = cars[i];
                if (car == null || !car.gameObject.activeInHierarchy) continue;
                var body = car.GetComponent<Rigidbody>();
                Vector3 pos = car.transform.position;
                float so = SOf(pos, ref fieldHints[i]);
                field.Add((pos, so, body != null ? body.linearVelocity : Vector3.zero));
                var ff = car.transform.forward; ff.y = 0f; fieldFwd.Add(ff.sqrMagnitude > 1e-4f ? ff.normalized : Vector3.forward);
            }
        }

        void Populate()
        {
            float ps = PlayerS();
            foreach (int dir in Dirs())
                foreach (float lat in LanesFor(dir))
                {
                    // Random gaps from just ahead of the grid to the far edge -
                    // ONCOMING cars from further off: the grid stands across both
                    // lanes, and at 90 m one met a rival still merging into its
                    // own lane 7.5 s in (NC 226A). At 400 m the field is in single
                    // file before the first one arrives.
                    float d = (dir < 0 ? OncomingStartM : 90f) + Gap(dir);
                    while (d < ahead && live.Count < poolSize)
                    {
                        TrySpawn(Wrap(ps + d), dir, lat);
                        d += Gap(dir);
                    }
                }
        }

        /// <summary>Nearest an ONCOMING car is placed ahead of the grid at the
        /// green (Populate).</summary>
        const float OncomingStartM = 400f;
        /// <summary>No car born where a racer would meet or close on it within this many seconds, plus these metres
        /// (TrySpawn). PSX_TRAFFIC_BIRTH_CLEAR=0: born anywhere 22 m clear of a racer, as before.</summary>
        const float BirthClearS = 6f, BirthClearM = 40f;
        static readonly bool BirthClearOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_BIRTH_CLEAR") != "0";

        IEnumerable<int> Dirs()
        {
            yield return 1;
            if (lanesBack.Count > 0) yield return -1;
        }

        List<float> LanesFor(int dir) => dir > 0 ? lanesFwd : lanesBack;

        /// <summary>
        /// The gap to the next car born in a lane: RANDOM (exponential) with
        /// the level's mean spacing in this lane. At a level with platoons, that share of cars is
        /// born nose to tail behind the one before instead, and the rest are
        /// spaced wider so the density comes out the same: bunches with road
        /// between them, the way a slow car gathers a queue.
        /// </summary>
        float Gap(int dir)
        {
            // Per lane (TrafficLevels.PerKm): the lane's own mean spacing.
            float mean = 1000f / Mathf.Max(0.05f, perKm);
            float p = TrafficLevels.PlatoonShare[Level];
            if (p > 0f && Die < p)
                return PlatoonGapMin + -Mathf.Log(1f - Die * 0.999f) * PlatoonGapMean;
            // The loose share: what is left of the mean once the platoon gaps
            // have taken theirs.
            float loose = p > 0f ? (mean - p * (PlatoonGapMin + PlatoonGapMean)) / (1f - p) : mean;
            loose = Mathf.Max(loose - MinGap, 10f);
            return MinGap + -Mathf.Log(1f - Die * 0.999f) * loose;
        }

        /// <summary>No car is born nearer than this to another in its lane.</summary>
        float BirthGap => TrafficLevels.PlatoonShare[Level] > 0f ? PlatoonGapMin : MinGap;

        float nextEdgeCheck;
        readonly Dictionary<float, float> laneNextGap = new Dictionary<float, float>();
        /// <summary>
        /// A GAP LONGER THAN THE WINDOW (12-26): the next gap in a lane is drawn from the whole random tail, but the empty road
        /// before the far edge was never measured longer than the window (<see cref="ahead"/>, 700 m). A gap drawn longer than that
        /// was never reached: the lane got no car again for the rest of the race (at MEDIUM 4 % of the draws, at LIGHT a third).
        /// While a lane has no car in the window, the stream that has passed the far edge since is counted on top; the density stays
        /// the level's own. PSX_TRAFFIC_LONG_GAPS=0: as before.
        /// </summary>
        static bool LongGapsOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_LONG_GAPS") != "0";
        readonly Dictionary<float, float> laneEmpty = new Dictionary<float, float>();
        float lastEdge = float.NaN, lastEdgeAt;

        void SpawnAtEdge(float ps)
        {
            if (Time.time < nextEdgeCheck) return;
            nextEdgeCheck = Time.time + 0.25f;
            var defE = TrackCatalog.At(RaceHandoff.TrackIndex);
            float edgeNow = Wrap(ps + ahead), edgeRan = float.IsNaN(lastEdge) ? 0f : Delta(lastEdge, edgeNow), since = float.IsNaN(lastEdge) ? 0f : Time.time - lastEdgeAt;
            float flow = (defE != null ? defE.speedLimitKmh : 80f) / 3.6f * 0.5f * (TrafficLevels.CruiseMin[Level] + TrafficLevels.CruiseMax[Level]) * since;
            lastEdge = edgeNow; lastEdgeAt = Time.time;
            foreach (int dir in Dirs())
                foreach (float lat in LanesFor(dir))
                {
                    // Distance from the far edge back to the nearest car in
                    // this lane; a new car is born when that stretch is longer
                    // than this lane's next random gap.
                    float edge = Wrap(ps + ahead);
                    float nearest = ahead;
                    foreach (var c in live)
                    {
                        if (c.dir != dir || Mathf.Abs(c.lat - lat) > 0.1f) continue;
                        float d = -Delta(edge, c.s);           // how far behind the edge
                        if (d >= 0f && d < nearest) nearest = d;
                    }
                    float key = dir * 100f + lat;
                    if (LongGapsOn)
                    {
                        // the stream's own way past the edge since the last look: the edge moves with the player, the stream along or against
                        laneEmpty.TryGetValue(key, out float empty);
                        laneEmpty[key] = empty = nearest >= ahead ? empty + Mathf.Abs(edgeRan - dir * flow) : 0f;
                        nearest += empty;
                    }
                    if (!laneNextGap.TryGetValue(key, out float want)) want = laneNextGap[key] = Gap(dir);
                    if (nearest >= want && TrySpawn(edge, dir, lat)) laneNextGap[key] = Gap(dir);
                }
        }

        bool TrySpawn(float s, int dir, float lat)
        {
            if (path.HasEnds && (s < 8f || s > total - 8f)) return false;
            // no oncoming car on a one-way street (MapOneWay)
            if (dir < 0 && OneWayAt(s)) return false;
            if (dir > 0 && noWithWp != null && noWithWp[path.Wrap(Mathf.RoundToInt(Wrap(s) / path.spacing))]) return false;
            // (round 4) never born in a lane the pavement does not hold there (a ramp's narrow end)
            if (!LaneFits(s, lat, 1.0f)) return false;
            // (round 5) nor in one that ends within 70 m ahead (it was born in the outer lane short of the bridge and had to merge)
            if (LaneDropOn) for (float d = 0f; d <= 70f; d += path.spacing) if (!LaneFits(s + dir * d, lat, 1.0f)) return false;
            // Never on top of anything: another traffic car in the lane, or a
            // racer (they use the whole road).
            foreach (var c in live)
                if (Mathf.Abs(Delta(s, c.s)) < BirthGap && Mathf.Abs(c.lat - lat) < 1.5f) return false;
            Sample(s, out Vector3 p0, out Vector3 t0);
            Vector3 at = p0 + Vector3.Cross(Vector3.up, t0).normalized * (lat + path.LaneShift(s, dir));
            foreach (var f in field)
                if ((f.pos - at).sqrMagnitude < MinGap * MinGap) return false;
            // NOT BORN IN FRONT OF A RACER (aipass 11-17): the window's far edge is 700 m ahead of the PLAYER, and a rival
            // running near it saw a car appear 22 m up the road - in the oncoming lane, closing at 50 m/s, out of a pass
            // that had nothing coming. A car is born only where every racer coming up to it is further off than it
            // would meet (oncoming) or close on (going its way) in BirthClearS, plus BirthClearM.
            if (BirthClearOn)
            {
                var defB = TrackCatalog.At(RaceHandoff.TrackIndex);
                float limitB = (defB != null ? defB.speedLimitKmh : 80f) / 3.6f;
                foreach (var f in field)
                {
                    float d = Delta(f.s, s);                          // the birth point, metres up the road from the racer
                    if (d < -10f) continue;                            // behind it: never met
                    Sample(f.s, out _, out Vector3 tanF);
                    float vf = Mathf.Max(0f, Vector3.Dot(f.vel, tanF));
                    float closing = dir < 0 ? vf + limitB * TrafficLevels.CruiseMax[Level] : vf - limitB * TrafficLevels.CruiseMin[Level];
                    if (d < Mathf.Max(closing, 0f) * BirthClearS + BirthClearM) return false;
                }
            }

            var free = pool.Find(x => !x.active);
            if (free == null) return false;
            free.active = true; free.wrecked = false; free.hasCommand = false; free.lastContact = null;
            free.box.center = free.rideCenter; free.box.size = free.rideSize;
            free.mergeWait = 0f; free.blockedS = 0f; free.stagedUntil = 0f;
            free.dir = dir; free.lat = lat; free.latNow = lat; free.fitNext = 0f; free.fitLane = lat;   // (round 5) a recycled car kept its last life's lane look: it steered for that lane 2 s after spawning (PC77 Tryon s 727)
            free.latVel = 0f; free.s = s; free.hint = -1;
            free.haveYaw = false; free.steer = 0f; free.edgeLat = float.NaN;
            free.temper = RollTemper();
            TempersSeen[(int)free.temper]++;
            free.wanderPhase = DieIn(0f, 6.2832f);
            free.tailed = 0f;
            free.haveTarget = false; free.bornAt = Time.time; free.standAt = -1f; free.standLogged = false;
            var def = TrackCatalog.At(RaceHandoff.TrackIndex);
            float limit = (def != null ? def.speedLimitKmh : 80f) / 3.6f;
            // The level's flow: RUSH HOUR crawls at half to three-quarters of
            // the limit, the rest drive it.
            free.cruise = limit * DieIn(TrafficLevels.CruiseMin[Level], TrafficLevels.CruiseMax[Level]);
            free.speed = free.cruise;
            free.rb.useGravity = false;
            Place(free, true);
            free.go.SetActive(true);
            free.rb.linearVelocity = free.go.transform.forward * free.speed;
            free.rb.angularVelocity = Vector3.zero;
            live.Add(free);
            return true;
        }

        /// <summary>Seconds a wreck stays at least; past it, it goes the
        /// moment no camera can see it (Recycle).</summary>
        const float WreckClearS = 20f;
        static readonly Plane[] frustum = new Plane[6];

        /// <summary>Is a point inside the main camera's view (within 250 m)?
        /// No camera: nothing is in view.</summary>
        static bool InView(Vector3 p)
        {
            var cam = Camera.main;
            if (cam == null || (p - cam.transform.position).sqrMagnitude > 250f * 250f) return false;
            GeometryUtility.CalculateFrustumPlanes(cam, frustum);
            return GeometryUtility.TestPlanesAABB(frustum, new Bounds(p, new Vector3(5f, 3f, 5f)));
        }

        void Recycle(float ps)
        {
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var c = live[i];
                float d = Delta(ps, c.wrecked ? SOf(c.go.transform.position, ref c.hint) : c.s);
                bool outOfWindow = d < -behind || d > ahead + 60f
                                   || (!c.wrecked && path.HasEnds && (c.s < 2f || c.s > total - 2f))
                                   || c.go.transform.position.y < -500f;
                // A wreck stays where physics left it: until it is out of the
                // window, or a minute old and behind the player (out of sight).
                // Or twenty seconds old and out of the camera's view, wherever it
                // is: on a 6 m mountain road a wreck AHEAD of the player stood in
                // its lane for the rest of the race, the traffic behind it queued
                // for good, and the rivals racing past it gridlocked (NC 226A,
                // Mount Mitchell and Gillespie Gap, all in one afternoon).
                bool keep = c.wrecked
                    ? !outOfWindow && !(Time.time - c.wreckedAt > 60f && d < -40f)
                      && !(Time.time - c.wreckedAt > WreckClearS && !InView(c.go.transform.position))
                    : !outOfWindow;
                // an oncoming car about to drive onto a one-way street turns off there, out of the camera's view
                if (keep && !c.wrecked && c.dir < 0 && oneWayWp != null && !InView(c.go.transform.position) &&
                    (OneWayHoldOn ? OneWayAheadM(c.s, c.dir, OneWayLookM) < OneWayLookM : OneWayAt(c.s - 20f))) keep = false;
                if (keep || (c.wrecked && Time.time < c.stagedUntil)) continue;
                c.active = false;
                c.go.SetActive(false);
                live.RemoveAt(i);
            }
        }

        /// <summary>The open road's grip a second and a half ahead of a
        /// traffic car (1 on a dry day).</summary>
        static float GripAhead(Car c)
        {
            var w = Seasons.Now;
            if (w.road.water <= 0f && w.road.slush <= 0f && w.road.snow <= 0f && !w.road.frost && ShowersDriver.Wettest <= 0f) return 1f;
            Vector3 p = c.go.transform.position + c.rb.linearVelocity * 1.5f;
            return RoadSurface.DeckAt(w.road, p, Vector3.up).grip;
        }

        void Drive(Car c, float dt)
        {
            if (WreckTrace && !c.wrecked && Time.time >= c.trailNext)
            {
                if (c.trail == null) c.trail = new Vector3[30];
                c.trail[c.trailN++ % 30] = c.rb.position; c.trailNext = Time.time + 0.1f;
            }
            if (c.wrecked)
            {
                WaterBodies.ApplyLoose(c.rb, c.halfW, c.fullSize.z * 0.5f, dt);   // (water-1221) knocked into a lake or a river: it wades and sinks like any car
                SpinWheels(c, Vector3.Dot(c.rb.linearVelocity, c.go.transform.forward), dt);
                return;
            }

            // WAS IT HIT? Nothing but a contact changes this body's velocity
            // between steps (no gravity, no ground contact, no drag), so the
            // difference from what it was given IS the knock. Measured here
            // rather than from OnCollisionEnter's impulse, which with
            // speculative contacts arrives spread over several steps and read
            // a 12 m/s rear-end as nothing.
            if (c.hasCommand && (c.rb.linearVelocity - c.commanded).magnitude > WreckSpeed)
            {
                float knock = (c.rb.linearVelocity - c.commanded).magnitude;
                // (round 4, PC76) one contact is one knock: while the hold runs the car is still being pushed apart, and
                // three steps of it spent the whole allowance (Tryon MEDIUM seed 0: 94.0, 94.0, 94.1 s, the Civic)
                bool holding = SoftKnockOn && Time.time < c.knockHoldUntil && knock < SoftKnockMps;
                // only a touch by a car (a racer or traffic) is shrugged off: a kerb, rail or the ground is a crash as
                // before, and a car knocked again and again (pinned) is a wreck after its third in 10 s
                string by = c.lastContact ?? "";
                // (round 6) a racer pressing on it NOW knocked it, whatever it last ran into
                if (KnockByTouchOn && c.contact != null && Time.time - c.contact.RacerTouchAt < 0.1f && c.contact.RacerName != null &&
                    !(by.Contains(" AI") || by.Contains("Player")))
                {
                    by = c.contact.RacerName; c.lastContact = by; c.lastRacerAt = Time.time; KnocksRenamed++;
                }
                // ...and PUSHED FROM BEHIND while it drives (the racer on its tail): it drives on. The 1.5 s stop is for a
                // touch in a junction box; in front of the car that touched it at 11 m/s it was a standing car to run
                // into (Tryon s 418, seed 0: touched, stopped, hit at 7.4 m/s 2.9 s later, a wreck).
                bool pushedOn = KnockByTouchOn && c.speed > 2f && c.contact != null && c.contact.RacerRb != null && Time.time - c.contact.RacerTouchAt < 0.1f &&
                                Vector3.Dot(c.contact.RacerRb.position - c.rb.position, c.go.transform.forward) < -1.5f;
                bool byCar = by.Contains(" AI") || by.Contains("Player") || by.StartsWith("Traffic");
                if (Time.time - c.knockWindowAt > 10f) { c.knockWindowAt = Time.time; c.knocks = 0; }
                if (holding) { c.speed = 0f; }
                else if (pushedOn && SoftKnockOn && knock < SoftKnockMps && Time.time < c.pushedUntil) { }   // the same push, still on: one knock
                else if (SoftKnockOn && knock < SoftKnockMps && byCar && ++c.knocks <= 3)
                {
                    // a touch: it stops where it is and, after a moment, drives on along its lane
                    if (pushedOn) { PushedOn++; c.pushedUntil = Time.time + 1f; }
                    else { c.speed = 0f; c.knockHoldUntil = Time.time + SoftKnockHoldS; }
                    if (SoftKnockLog.Count < 2000) SoftKnockLog.Add(Time.time.ToString("0.0") + " s: " + (c.dir > 0 ? "with" : "oncoming") + " touched by " + (c.lastContact ?? "?") + ", " + knock.ToString("0.0") + " m/s");
                }
                else
                {
                    Wreck(c.go, (by.Length > 0 ? by : "?") + ", knocked " + knock.ToString("0.0") + " m/s");
                    return;
                }
            }

            // Target speed: cruise, slowed for the bend, then for whatever is
            // ahead in the lane - traffic, a wreck, a racer, the player.
            // WET TARMAC (2026-10-06): in the rain a driver goes a little
            // slower, takes the bends gentler, leaves a longer gap and brakes
            // on the road's grip - all off the same number the tyres get.
            // The emergency 9 stays: the pile-up it stops is worse than a
            // servo braking harder than wet rubber would.
            // The road ahead of THIS car (weather layers: RoadSurface's patches).
            float roadGrip = GripAhead(c);
            float wet = Seasons.WetT(roadGrip);
            float v = c.cruise * Mathf.Lerp(1f, WetCruise, wet);
            // (cityai round 6) dev trace: the rule that last lowered the target speed
            string why = "cruise"; float vT = v;
            void T(string w) { if (v < vT - 0.01f) { why = w; vT = v; } }
            if (OnLine)
                // the bend this lane really makes, braked for in time (TrafficLine.Speed)
                v = Mathf.Min(v, line.Speed(line.LaneOf(c.lat, c.dir), c.s) * Mathf.Sqrt(Mathf.Lerp(1f, WetCornerAccel, wet)));
            else
            {
                float k = Curvature(c.s, c.dir);
                if (k > 1e-4f) v = Mathf.Min(v, Mathf.Sqrt(CornerAccel * Mathf.Lerp(1f, WetCornerAccel, wet) / k));
            }
            T("bend");
            float gap = LeaderGap(c, out float leaderV, out float leaderRacerLat);
            if (Time.time < c.knockHoldUntil) v = 0f;
            T("knock-hold");
            float timeGap = TimeGap * Mathf.Lerp(1f, WetTimeGap, wet);
            if (gap < 120f)
                v = Mathf.Min(v, Mathf.Max(0f, leaderV + (gap - StopGap - leaderV * timeGap) * 0.5f));
            T(float.IsNaN(leaderRacerLat) ? "leader" : "racer-or-wreck-ahead");
            // A driver, not a servo: 2.5 m/s^2 up, 6 down - and a full 9 when
            // what is ahead is closer than a 6 m/s^2 stop needs (a car ahead
            // just wrecked by a racer: at 6 the ones behind piled into it).
            float firm = 6f * roadGrip;
            float decel = gap < c.speed * c.speed / (2f * firm) + StopGap ? 9f : firm;

            // (round 4) its lane on the pavement ahead: another lane of its direction, or a crawl where none fits
            if (paveR != null)
            {
                fitSw.Start();
                // looked at twice a second (the look is ~20 lane tests); a lane change only into a clear gap
                // each car's look on its own phase of the half second (not every car in one step)
                if (c.fitNext <= 0f) { c.fitNext = Time.time + ((c.GetHashCode() & 31) / 64f); c.fitLane = c.lat; }
                if (Time.time >= c.fitNext) { c.fitNext = Time.time + 0.5f; c.fitLane = FittingLane(c); fitLooksStep++; }
                float fit = c.fitLane;
                if (float.IsNaN(fit)) { v = Mathf.Min(v, 4f); T("no-lane-fits"); }
                else if (Mathf.Abs(fit - c.lat) > 0.05f)
                {
                    bool clear = true;
                    // (round 6) the gap it takes, shorter the longer it has waited; and the road to finish the move in
                    float waited = LaneEndNoseOn ? Mathf.Clamp01(c.mergeWait / NoseInS) : 0f;
                    float backM = Mathf.Lerp(10f, 6f, waited), backS = Mathf.Lerp(1.5f, 0.8f, waited), aheadM = Mathf.Lerp(12f, 8f, waited);
                    if (LaneEndNoseOn && gap < Mathf.Abs(fit - c.latNow) / MaxCrabTan + 2f && gap < c.fitRoomM - 6f) clear = false;
                    if (clear) foreach (var o in live)
                    {
                        // (round 5) a car standing in the target lane counts wherever its lane says it is: by where it IS too,
                        // whatever its direction once stopped (Tryon s 720-743: lane changes into standing cars)
                        bool inLane = Mathf.Abs(o.lat - fit) <= 1.5f || (GapCountsStandingOn && Mathf.Abs(o.latNow - fit) <= 1.5f);
                        if (o == c || (o.dir != c.dir && !(GapCountsStandingOn && o.speed < 1f && Mathf.Abs(o.latNow - fit) <= 1.5f)) || !inLane) continue;
                        float gapS = Delta(c.s, o.s) * c.dir;
                        if (gapS > -backM - Mathf.Max(0f, o.speed - c.speed) * backS && gapS < aheadM + Mathf.Max(0f, c.speed - o.speed) * 1.5f) { clear = false; break; }
                    }
                    if (clear) { if (c.mergeWait > 1f) NoseIns++; c.mergeWait = 0f; c.lat = fit; c.edgeLat = float.NaN; c.fitRoomM = float.PositiveInfinity; }
                    else
                    {
                        v = Mathf.Min(v, Mathf.Max(4f, c.speed - 3f));   // ease off and merge behind it
                        T("merge-wait");
                        // (round 5) and never past where its own lane ends: a stop 6 m short, waiting for the gap
                        if (LaneDropOn && !float.IsPositiveInfinity(c.fitRoomM))
                        {
                            float left = c.fitRoomM - (Time.time - (c.fitNext - 0.5f)) * c.speed - 6f;
                            v = Mathf.Min(v, Mathf.Sqrt(2f * 3f * Mathf.Max(0f, left)));
                            T("lane-end-stop");
                        }
                        if (c.speed < 2f) c.mergeWait += dt;
                    }
                }
                fitSw.Stop();
            }
            // A RACER COMING, and what this driver does about it (Temper).
            float latTarget = c.lat;
            bool coming = RacerComing(c, dt, out float racerLat, out bool sat);
            // PULLING OVER (2026-09-30, "AI really struggles to pass when there
            // is heavy traffic"): a Yielder with a racer coming, and ANY
            // ordinary driver with one sat on its bumper for a few seconds,
            // moves onto the paved verge and lifts - on a 6.4 m mountain road
            // that is the room a racer needs to get by without crossing the
            // centreline into the oncoming queue.
            bool letBy = (coming || sat) && c.temper == Temper.Yielder
                      || c.tailed > TailedYieldS && c.temper == Temper.Normal;
            // Only where the road is NARROW: with a racer's width of tarmac
            // beside it on the right already (a 12 m street), a driver moving
            // over only closes the side the racer was going to use (Sunset
            // City, rush hour: yielders and racers both went right, six hits).
            // There it holds its lane and eases off. And only where pulling
            // over makes the room (PullOverMakesRoom).
            bool narrow = path.roadWidth * 0.5f - (Mathf.Abs(c.lat) + c.halfW) < RoomToPassM;
            bool pullOver = letBy && narrow && (PullOverMakesRoom(c) || Time.time < c.flashedUntil);
            if (letBy && !narrow) v = Mathf.Min(v, c.cruise * 0.8f);
            T("let-by");
            switch (pullOver ? Temper.Yielder : c.temper)
            {
                case Temper.Yielder:
                    if (pullOver)
                    {
                        latTarget = PullOverLat(c, racerLat);
                        // Lifting: to three-quarters for one coming, to
                        // six-tenths for one already sat behind - it goes by
                        // sooner, and at less closing speed.
                        v = Mathf.Min(v, c.cruise * (sat ? 0.6f : 0.75f));
                    }
                    break;
                case Temper.Braker:
                    // A firm brake, not an emergency stop: at 7 m/s^2 it was a
                    // brake-check a racer closing at 22 m/s ran straight into.
                    if (coming) { v = Mathf.Min(v, c.cruise * 0.4f); decel = Mathf.Max(decel, 5f); }
                    break;
                case Temper.Oblivious:
                    latTarget = c.lat + Mathf.Sin(Time.time * 0.35f + c.wanderPhase) * 0.35f;
                    break;
            }
            // ROUND A RACER STOPPED IN ITS WAY (owner, 2026-11-02: cars "just
            // stop... park and wait"): a rival or the player standing with its
            // nose in this lane - stuck behind a wreck, pulled half out to
            // pass - held this car still, and this car held IT (a racer
            // will not pull out round a stopped car with one stopped in the
            // other lane). Where the rest of the lane and the verge have the
            // room, it eases over to the outside at a crawl and goes by.
            if (!float.IsNaN(leaderRacerLat) && leaderV < 1.5f && gap < EdgeLookM)
            {
                float side = c.lat >= 0f ? 1f : -1f;
                float edge = leaderRacerLat + side * (RacerHalfM + c.halfW + EdgeAirM);
                float outer = SideEdge(c, side) - c.halfW;
                float across = (edge - c.latNow) * side;
                // (HISROWS 12-21, TRAFFIC OFF THE KERB) NO WAY ROUND ON THE PAVEMENT, ONE OVER THE KERB: the clamp alone held the
                // stream behind a stopped car for the rest of the race. Now a driver waits, far enough back to pull out, and
                // after KerbWaitS takes the kerb at a crawl, as he does at a wreck; nobody drives or rests on it otherwise.
                if (KerbClampOn && paveR != null && side * edge > outer && side * edge <= VergeEdge - c.halfW)
                {
                    if (c.blockedS >= KerbWaitS) outer = VergeEdge - c.halfW;
                    else
                    {
                        v = Mathf.Min(v, Mathf.Sqrt(2f * 3f * Mathf.Max(0f, gap - (Mathf.Max(across, 0f) / MaxCrabTan + 2.5f))));
                        T("kerb-wait");
                        if (c.speed < 1f) c.blockedS += dt;
                    }
                }
                // Only outward, only as far as the verge, and only with the
                // road to make the move in before the racer is reached.
                if (side * leaderRacerLat < side * c.latNow + 0.5f && side * edge <= outer &&
                    gap > Mathf.Max(across, 0f) / MaxCrabTan + 1f &&
                    (!GapCountsStandingOn || SideClear(c, c.latNow, edge, -6f, gap + 4.5f + EdgePastM)))
                {
                    // Held out there until it is past the racer: once it is
                    // over far enough the racer is not "ahead" any more, and
                    // the lane centre would bring it straight back across.
                    c.edgeLat = edge;
                    c.edgeEndS = Wrap(c.s + c.dir * (gap + 4.5f + EdgePastM));
                    v = Mathf.Max(v, EdgeCreepMps);
                    why = "edge-round"; vT = v;
                }
            }
            else c.blockedS = Mathf.Max(0f, c.blockedS - dt * 0.5f);
            if (!float.IsNaN(c.edgeLat))
            {
                if (Delta(c.s, c.edgeEndS) * c.dir > 0f)
                {
                    float side = c.lat >= 0f ? 1f : -1f;
                    latTarget = side * Mathf.Max(side * latTarget, side * c.edgeLat);
                    v = Mathf.Min(v, EdgePassMps);
                    T("edge-pass");
                }
                else c.edgeLat = float.NaN;
            }
            // held short of a one-way street (OneWayHoldOn)
            if (OneWayHoldOn && c.dir < 0 && oneWayWp != null)
            {
                float ow = OneWayAheadM(c.s, c.dir, OneWayLookM);
                if (ow < OneWayLookM)
                {
                    float room = Mathf.Max(0f, ow - OneWayHoldM);
                    v = Mathf.Min(v, Mathf.Sqrt(2f * 4f * room));
                    if (room < c.speed * c.speed / (2f * 6f) + 1f) decel = Mathf.Max(decel, 7f);
                    T("oneway-hold");
                }
            }
            T("temper");
            if (LaneEndNoseOn && v < NoseCreepMps && Mathf.Abs(latTarget - c.latNow) > 0.3f && float.IsNaN(c.edgeLat) && gap > 1f && gap < 120f &&
                Time.time >= c.knockHoldUntil && float.IsNaN(leaderRacerLat))
            {
                v = NoseCreepMps; why = "creep-across"; NoseCreeps++;
            }
            c.why = why; c.vWant = v; c.dbgGap = gap; c.dbgLeaderV = leaderV;
            // (traffic faults 11-30) editor runs only: a car standing 20 s says where and why, once a stand
            if (Application.isEditor)
            {
                if (c.speed < 0.3f) { if (c.standAt < 0f) c.standAt = Time.time; else if (!c.standLogged && Time.time - c.standAt > 20f) { c.standLogged = true; Debug.Log($"[Traffic] STANDING 20 s: {c.go.name} dir {c.dir} s {c.s:0.0} lane {c.lat:+0.0;-0.0} now {c.latNow:+0.00;-0.00} why {why} want {v:0.0} gap {gap:0.0} leaderV {leaderV:0.0} racerLat {leaderRacerLat:0.0} edgeLat {c.edgeLat:0.0} fit {c.fitLane:0.0} room {c.fitRoomM:0.0} mergeWait {c.mergeWait:0.0} knockHold {Mathf.Max(0f, c.knockHoldUntil - Time.time):0.0} pave R {PaveAt(c.s, true):0.0} L {PaveAt(c.s, false):0.0} at ({c.rb.position.x:0.0},{c.rb.position.z:0.0}) t {Time.time:0.0}"); } }
                else { c.standAt = -1f; c.standLogged = false; }
            }
            MoveAcross(c, latTarget, dt);
            c.speed = Mathf.MoveTowards(c.speed, v, (v > c.speed ? 2.5f : decel) * dt);

            // (on its own line: as many race metres as its lane is long there, so the speed it shows is its speed)
            c.s = Wrap(c.s + c.speed * dt * c.dir / (OnLine ? line.Rate(c.s, c.latNow) : path.HasWide ? WideRate(c) : 1f));
            Place(c, false);
            SpinWheels(c, c.speed, dt);
        }

        /// <summary>Move the car across the road toward <paramref name="latTarget"/>
        /// the way a driver steers there: its sideways speed ramps up at
        /// LaneShiftAccel and comes down in time to stop on the mark, capped at
        /// LaneShiftMps and at what its heading allows at its speed.</summary>
        static void MoveAcross(Car c, float latTarget, float dt)
        {
            float d = latTarget - c.latNow;
            float stopIn = Mathf.Sqrt(2f * LaneShiftAccel * 0.8f * Mathf.Abs(d));
            float want = Mathf.Sign(d) * Mathf.Min(LaneShiftMps, stopIn, Mathf.Max(c.speed, 0f) * MaxCrabTan);
            c.latVel = Mathf.MoveTowards(c.latVel, want, LaneShiftAccel * dt);
            if (Mathf.Abs(d) < 0.005f && Mathf.Abs(c.latVel) < LaneShiftAccel * dt) { c.latVel = 0f; c.latNow = latTarget; return; }
            c.latNow += c.latVel * dt;
        }

        /// <summary>Put the car at its lane point: the velocity that reaches it
        /// this step (so the solver sees a real moving body), facing where it
        /// is going - along the lane, turned by any move across it - sitting
        /// on the road surface.</summary>
        /// <summary>(round 3, <see cref="LaneCornersOn"/>) The line's heading at s averaged over a window wide enough that
        /// the widest lane turns on a radius larger than its offset (no lane sweeps back across another at a corner).</summary>
        Vector3 LaneTangent(float s, Vector3 tan)
        {
            Vector3 ta = path.GetTangent(Mathf.FloorToInt((s - 12f) / path.spacing)), tb = path.GetTangent(Mathf.FloorToInt((s + 12f) / path.spacing));
            ta.y = 0f; tb.y = 0f;
            float th = Vector3.Angle(ta, tb) * Mathf.Deg2Rad;
            if (th < 0.25f) return tan;
            float w = Mathf.Clamp(th * (path.roadWidth * 0.5f + 3f) * 0.5f, path.spacing, 24f);
            Vector3 sum = Vector3.zero;
            for (float o = -w; o <= w + 1e-3f; o += 2f)
            {
                Sample(s + o, out _, out Vector3 t);
                // a window's end inside the junction weighs as much as its middle: the heading eases evenly
                sum += t;
            }
            // The heading is the window's, the climb the road's own here: the sum is some twenty unit vectors long, so the
            // slope has to be laid on its length. As it stood (since 11-25) one unit's rise on twenty units' run drew a car
            // in a bend all but level on a 9 % climb: one axle 7 to 10 cm in the air (the owner's two wheels, PC138B).
            sum.y = tan.y;
            if (TrafficStance.On) sum.y *= new Vector2(sum.x, sum.z).magnitude / Mathf.Max(1e-3f, new Vector2(tan.x, tan.z).magnitude);
            return sum.sqrMagnitude > 1e-6f ? sum.normalized : tan;
        }

        /// <summary>Metres a car's own way is long for a metre of the line, where its lane lies far beside it (a corner of a wide
        /// stretch): the speed it shows is its speed.</summary>
        float WideRate(Car c, float lat = float.NaN)
        {
            if (path.WideFlags(Mathf.RoundToInt(c.s / path.spacing)) == 0) return 1f;
            float l = path.LaneShift(c.s, c.dir) + (float.IsNaN(lat) ? c.latNow : lat);
            Sample(c.s - 3f, out Vector3 a, out Vector3 ta); Sample(c.s + 3f, out Vector3 b, out Vector3 tb); Sample(c.s, out _, out Vector3 tm);
            Vector3 d = b + Vector3.Cross(Vector3.up, tb).normalized * l - a - Vector3.Cross(Vector3.up, ta).normalized * l;
            return Mathf.Clamp(Vector3.Dot(d, tm) / 6f, 0.3f, 2.5f);
        }

        /// <summary>The spin a touch left goes out of a driving car this long after the last touch (TrafficStance).</summary>
        const float SpinKeptS = 0.25f;
        void Place(Car c, bool teleport)
        {
            Sample(c.s, out Vector3 p, out Vector3 tan);
            if (LaneCornersOn && !OnLine && Mathf.Abs(c.latNow) > 0.5f) tan = LaneTangent(c.s, tan);
            Vector3 right = Vector3.Cross(Vector3.up, tan).normalized;
            if (path.HasWide)
            {
                // the lane's own way where it leaves the line's (a median opens, a turn lane): the car points along it
                float off = path.LaneShift(c.s, c.dir), k = (path.LaneShift(c.s + 3f, c.dir) - path.LaneShift(c.s - 3f, c.dir)) / 6f;
                p += right * off;
                if (Mathf.Abs(k) > 1e-4f) { float rate = WideRate(c, 0f); Vector3 q = tan * rate + right * k; if (q.sqrMagnitude > 1e-4f) tan = q.normalized; }
            }
            Vector3 fwd = tan * c.dir;
            Vector3 target = p + right * c.latNow;
            bool stands = TrafficStance.On && c.stance != null;
            if (!stands && c.stance != null) c.stance.Release();
            // The tarmac, where there is a Road collider; the datum plus the
            // builder's road lift where there is not.
            float y = p.y + 0.12f;
            // Pulled onto the verge, the strip it is on: a stage's gravel
            // shoulder is not on the Road layer (it does not grip like tarmac).
            int mask = Mathf.Abs(c.latNow) > path.roadWidth * 0.5f ? roadMask | 1 : roadMask;
            if (!stands && Physics.Raycast(target + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 5f, mask,
                                QueryTriggerInteraction.Ignore))
                y = hit.point.y;
            target.y = stands ? p.y : y;
            // Its heading: along the lane, turned toward the side it is moving
            // to by as much as the move takes at this speed. The DRAWN body
            // turns; the box stays square to the lane. A turned box swings a
            // corner toward the centreline (0.3 m at 7 degrees on a 4.8 m car),
            // and a racer passing an oncoming car at its planned air met that
            // corner head-on (the first runs with it: head-ons 0.25 -> 0.9 a
            // race, every one on a straight, 2.0-2.2 m between centres).
            Vector3 head = fwd * Mathf.Max(c.speed, 0.5f) + right * c.latVel;
            var rot = Quaternion.LookRotation(head, Vector3.up);
            var laneRot = Quaternion.LookRotation(fwd, Vector3.up);
            // The front wheels: the angle that makes this yaw rate at this
            // speed (tan = wheelbase x yaw rate / speed), eased.
            float yaw = rot.eulerAngles.y;
            // Traffic is not a CarController: its body leans out of a turn by
            // the players' own rule on what it is (BodyRoll.TrafficDegPerG;
            // one 5.5 deg/g for all of them up to PC136).
            float roll = CarBodyLean.Weight ? c.lean.Step(c.speed, yaw, Time.fixedDeltaTime, teleport) : 0f;
            PeakTrafficRoll = Mathf.Max(PeakTrafficRoll, Mathf.Abs(roll));
            if (stands)
            {
                // FOUR WHEELS ON THE ROAD (2026-12-23, TrafficStance): the box, and all of the car with it, stands on the
                // road under its own tyres, banked and climbing as that is, and only the body leans out of a turn.
                Vector3 h2 = new Vector3(head.x, 0f, head.z).normalized, l2 = new Vector3(fwd.x, 0f, fwd.z).normalized;
                Vector3 pc = rm.playerCar != null ? rm.playerCar.transform.position - target : Vector3.zero;
                float grade = new Vector2(tan.x, tan.z).magnitude > 1e-3f ? tan.y / new Vector2(tan.x, tan.z).magnitude * Vector3.Dot(new Vector3(tan.x, 0f, tan.z).normalized, h2) : 0f;
                target.y = c.stance.Stand(target, h2, l2, grade, 0f, 0.12f, path.roadWidth * 0.5f, c.latNow * c.dir, Time.fixedDeltaTime, teleport,
                                          TrafficStance.Every(pc.sqrMagnitude), out laneRot);
                c.stance.Body(Vector3.SignedAngle(l2, h2, Vector3.up), roll);
            }
            else if (c.shell != null)
                c.shell.localRotation = Quaternion.Euler(0f, Mathf.DeltaAngle(laneRot.eulerAngles.y, rot.eulerAngles.y), 0f) *
                                        Quaternion.Euler(0f, 0f, roll) * c.shellRest;
            if (c.haveYaw && !teleport && c.speed > 0.5f)
            {
                float rate = Mathf.DeltaAngle(c.yawWas, yaw) * Mathf.Deg2Rad / Time.fixedDeltaTime;
                float want = Mathf.Clamp(Mathf.Atan(c.wheelBase * rate / c.speed) * Mathf.Rad2Deg, -MaxSteerDeg, MaxSteerDeg);
                c.steer = Mathf.Lerp(c.steer, want, 1f - Mathf.Exp(-SteerFollow * Time.fixedDeltaTime));
            }
            c.yawWas = yaw; c.haveYaw = true;
            if (teleport)
            {
                c.rb.position = target; c.rb.rotation = laneRot;
                c.go.transform.SetPositionAndRotation(target, laneRot);
                c.lastTarget = target; c.haveTarget = true;
                return;
            }
            Vector3 cmd = (target - c.rb.position) / Time.fixedDeltaTime;
            // (traffic faults 11-30, SERVO SPEED IS THE CAR'S SPEED) the step's velocity is the lane's own motion (from the
            // last lane point to this one, no faster than the car drives) plus a pull back onto the lane of at most
            // ServoPullMps: a body a racer has pushed 0.6 m off its point was sent back at 30 m/s, a speed it never had,
            // which the racer's contact read as a 100 km/h hit (and the solver used to shove the racer)
            // ...with a racer within ServoRacerM: away from the racers two traffic cars that touch are still sent back
            // at once (pulled apart at 4 m/s, a touch in a stopped queue went on for seconds and became a pair of wrecks)
            if (ServoCapOn && c.haveTarget && RacerWithin(c.rb.position, ServoRacerM))
            {
                float dt = Time.fixedDeltaTime;
                Vector3 lane = (target - c.lastTarget) / dt;
                float laneMax = Mathf.Max(c.speed, 0f) + Mathf.Abs(c.latVel) + 1.5f;
                if (lane.sqrMagnitude > laneMax * laneMax) lane = lane.normalized * laneMax;
                Vector3 pull = (c.lastTarget - c.rb.position) / dt;
                if (pull.sqrMagnitude > ServoPullMps * ServoPullMps) pull = pull.normalized * ServoPullMps;
                cmd = lane + pull;
                c.laneVel = lane;
            }
            else c.laneVel = c.haveTarget ? (target - c.lastTarget) / Time.fixedDeltaTime : cmd;
            c.lastTarget = target; c.haveTarget = true;
            c.rb.linearVelocity = c.commanded = cmd;
            c.hasCommand = true;
            // A driven car's attitude is given to it, never spun to: what a touch (a racer, a kerb, the road under an
            // untilted box) left in the body stayed there for minutes (damping 0.05), and every step ended turned off
            // the pose it was given by a step of that spin, one side up, however far the car had driven since.
            // Not while something touches it: a hit arrives spread over several steps, and stays what it was.
            if (stands && (c.contact == null || Time.time - c.contact.TouchAt > SpinKeptS)) c.rb.angularVelocity = Vector3.zero;
            c.rb.MoveRotation(laneRot);
        }

        /// <summary>Distance to the nearest thing ahead in this car's lane, and
        /// its speed along the lane.</summary>
        float LeaderGap(Car c, out float leaderV, out float racerLat)
        {
            float best = float.MaxValue; leaderV = 0f; racerLat = float.NaN;
            foreach (var o in live)
            {
                if (o == c) continue;
                if (o.wrecked)
                {
                    float sw = SOf(o.go.transform.position, ref o.hint);
                    float dw = AheadM(c, sw);
                    if (dw > 0f && dw < best && LateralNear(o.go.transform.position, sw, c.latNow + path.LaneShift(sw, c.dir)))
                    {
                        best = dw; leaderV = 0f;
                        // (round 3) met like a racer standing there: the edge-round below may take the car past it
                        if (RoundWreckOn)
                        {
                            Sample(sw, out Vector3 wp, out Vector3 wt);
                            racerLat = Vector3.Dot(o.go.transform.position - wp, Vector3.Cross(Vector3.up, wt).normalized) - path.LaneShift(sw, c.dir);
                        }
                        else racerLat = float.NaN;
                    }
                    continue;
                }
                // (round 4) in its lane, or where it physically is: a car changing lane (TRAFFIC KEEPS TO PAVEMENT) still
                // sees the car ahead in the lane it is leaving (two rear-ended one in seven runs, Tryon)
                if (o.dir != c.dir || (Mathf.Abs(o.lat - c.lat) > 1.5f && !(LanesFitOn && Mathf.Abs(o.latNow - c.latNow) < 1.9f))) continue;
                float d = AheadM(c, o.s);
                if (d > 0f && d < best) { best = d; leaderV = o.speed; }
            }
            for (int fi = 0; fi < field.Count; fi++)
            {
                var f = field[fi];
                float d = AheadM(c, f.s);
                if (d <= 0f || d >= best || d > 120f) continue;
                // Where this car IS across the road: pulled onto the verge, a
                // rival parked there is ahead of it and one going by in the lane
                // is not.
                Sample(f.s, out Vector3 fp, out Vector3 ft);
                Vector3 fr = Vector3.Cross(Vector3.up, ft).normalized;
                float along = Vector3.Dot(f.vel, ft * c.dir);
                if (SeeStandingOn && fi < fieldFwd.Count)
                {
                    // (round 3) its footprint across the lane at its heading (2.3 m half length, 0.95 m half width)
                    float l = Vector3.Dot(f.pos - fp, fr) - path.LaneShift(f.s, c.dir);
                    float sinA = Mathf.Abs(Vector3.Dot(fieldFwd[fi], fr));
                    float half = 0.95f * Mathf.Sqrt(Mathf.Max(0f, 1f - sinA * sinA)) + 2.3f * sinA;
                    if (Mathf.Abs(l - c.latNow) > half + c.halfW + 0.3f) continue;
                    // coming this way: the gap closes at its speed too (a second of it)
                    if (along < -0.5f) d = Mathf.Max(0.5f, d + along * 1f);
                }
                else if (!LateralNear(f.pos, f.s, c.latNow + path.LaneShift(f.s, c.dir))) continue;
                if (d >= best) continue;
                best = d;
                racerLat = Vector3.Dot(f.pos - fp, fr) - path.LaneShift(f.s, c.dir);
                leaderV = Mathf.Max(0f, along);
            }
            // Bumper to bumper, roughly.
            return best - 4.5f;
        }

        /// <summary>
        /// A STREET RACER HELD BEHIND THIS CAR FLASHES (airace2, 2026-12-25). An ordinary driver takes it as he takes a
        /// racer sat on his bumper (TailedYieldS), at once; one who moves over anyway does so even where the road is so
        /// narrow that a racer still needs a little of the other lane to get by (PullOverMakesRoom says no there, so on a
        /// 6.4 m mountain road nobody ever moved over). A braker and an oblivious driver do as they always do.
        /// </summary>
        public void FlashFrom(Rigidbody rb)
        {
            if (rb == null) return;
            foreach (var c in live)
            {
                if (c.rb != rb) continue;
                if (c.wrecked || c.temper == Temper.Braker || c.temper == Temper.Oblivious) return;
                c.flashedUntil = Time.time + 6f;
                c.tailed = Mathf.Max(c.tailed, TailedYieldS + 1f);
                return;
            }
        }

        static Temper RollTemper()
        {
            float r = Die;
            for (int i = 0; i < TemperOdds.Length; i++)
            {
                if (r < TemperOdds[i]) return (Temper)i;
                r -= TemperOdds[i];
            }
            return Temper.Normal;
        }

        /// <summary>Is a racer (or the player) coming at this car: closing
        /// from behind in its direction, or on its way toward it from ahead?
        /// <paramref name="sat"/>: one is SITTING behind it in its lane (it
        /// closed, and is held up - it has not stopped wanting by). Also runs
        /// the car's <c>tailed</c> clock, and says where across the road the
        /// nearest racer behind it is.</summary>
        bool RacerComing(Car c, float dt, out float racerLat, out bool sat)
        {
            racerLat = float.NaN;
            sat = false;
            Sample(c.s, out Vector3 p0, out Vector3 tan);
            Vector3 fwd = tan * c.dir;
            Vector3 right = Vector3.Cross(Vector3.up, tan).normalized;
            bool coming = false;
            float nearest = float.MaxValue;
            foreach (var f in field)
            {
                float d = Delta(c.s, f.s) * c.dir;
                float vAlong = Vector3.Dot(f.vel, fwd);
                if (d < -2f && d > -NoticeBehindM)
                {
                    bool closing = vAlong > c.speed + 4f;
                    // Behind in this car's own lane at its speed: a racer that
                    // has caught it and cannot get by.
                    bool behindClose = d > -TailedNearM && vAlong > 3f &&
                                       Mathf.Abs(Vector3.Dot(f.pos - p0, right) - path.LaneShift(c.s, c.dir) - c.latNow) < 2.2f;
                    if (closing || behindClose)
                    {
                        if (closing) coming = true;
                        if (behindClose) sat = true;
                        if (-d < nearest) { nearest = -d; racerLat = Vector3.Dot(f.pos - p0, right) - path.LaneShift(c.s, c.dir); }
                    }
                }
                if (d > 2f && d < NoticeAheadM && vAlong < -3f) coming = true;
            }
            c.tailed = sat ? c.tailed + dt : Mathf.Max(0f, c.tailed - dt * 0.5f);
            return coming;
        }

        /// <summary>
        /// Where a driver letting a racer by puts itself across the road: onto
        /// its own verge - outer side <see cref="VergeUseM"/> past the tarmac
        /// edge - UNLESS the racer behind is already out on that side, going
        /// round it on the shoulder; then it holds its lane and eases a little
        /// toward the centreline instead of shutting the gap on it.
        /// </summary>
        float PullOverLat(Car c, float racerLat)
        {
            float side = c.lat >= 0f ? 1f : -1f;
            float outer = SideEdge(c, side) - c.halfW;
            if (!float.IsNaN(racerLat) && (racerLat - c.latNow) * side > 0.6f)
            {
                float inner = c.halfW + 0.25f;
                return side * Mathf.Max(inner, Mathf.Abs(c.lat) - 0.4f);
            }
            // A lane's width over at most: on a 12 m street the verge is the
            // kerb four metres away, and a car does not cross a whole lane to
            // let someone by.
            return side * Mathf.Max(Mathf.Abs(c.lat), Mathf.Min(outer, Mathf.Abs(c.lat) + PullOverMaxM));
        }
        /// <summary>The most a driver moves across to let a racer by.</summary>
        const float PullOverMaxM = 1.6f;

        /// <summary>Room a racer needs between the centreline and a car pulled
        /// over, to go by inside its own lane: the racers' own-lane rule
        /// (centre 1.0 m right of the line), a half-width, and air.</summary>
        const float RoomToPassM = 1.0f + 0.9f + 0.35f;

        /// <summary>
        /// Does pulling over leave a racer room to get by inside its lane? A
        /// Crown Vic on the verge of a 6.4 m road still leaves 2.05 m, not
        /// the 2.25 a racer needs - and a car that had pulled over AND slowed
        /// to six-tenths without making the room was only a slower car to be
        /// stuck behind (and one a racer tried to squeeze past anyway, at 20
        /// m/s: Blue Ridge, rush hour). Such a driver keeps its lane and its
        /// speed; the racer passes it in the other lane when that is clear.
        /// </summary>
        bool PullOverMakesRoom(Car c)
        {
            float outer = Mathf.Min(SideEdge(c, c.lat >= 0f ? 1f : -1f) - c.halfW, Mathf.Abs(c.lat) + PullOverMaxM);
            // (HISROWS 12-21) held inside the pavement, a car in the outer lane has nowhere to go: it stayed in its lane and slowed to
            // six-tenths all the same, and the next one ran into it (Tryon s 1658, only ever with the clamp on)
            if (KerbClampOn && paveR != null && outer < Mathf.Abs(c.lat) + 0.4f) return false;
            return outer - c.halfW >= RoomToPassM;
        }

        /// <summary>(traffic faults 11-30) TRAFFIC KEEPS OFF THE KERB (PSX_TRAFFIC_KERB_CLAMP, LAB row TRAFFIC OFF THE KERB).
        /// How far out (m from the strip's line, on <paramref name="side"/>) a car's outer side may go when it pulls over or
        /// edges round a stopped car: the strip's half width plus the paved verge, as before - and, with the pavement
        /// mapped, no further than the drawn pavement edge less <see cref="KerbAirM"/> over the next metres. On South Tryon's
        /// two-lane block (way 1183425775, s 1147-1464: 7.9 m, the pavement 3.96 m either side) the strip's 7.75 m half
        /// width let cars rest 4.3-4.6 m off the line, half on the kerb.</summary>
        float SideEdge(Car c, float side)
        {
            float e = VergeEdge;
            if (!KerbClampOn || paveR == null) return e;
            for (float d = -KerbBackM; d <= KerbAheadM; d += path.spacing)
                e = Mathf.Min(e, PaveAt(c.s + d * c.dir, side > 0f) - KerbAirM);
            return e;
        }
        /// <summary>LAB row TRAFFIC BENDS, NOT KINKS (PSX_TRAFFIC_SMOOTH_BEND=1). Its first version (11-30) read every bend over 24 m of
        /// line: right for the race line's sideways steps, wrong at a real corner, which the cars then pivoted round at twice the
        /// speed (the owner, PC90, 12-01: "Traffic drives worse. They take turns at 90 degree angles."). Since HISROWS 12-21 it is
        /// the traffic's own line, <see cref="TrafficLine"/>: corners laid as bends inside the kerbs, steps evened out, each lane at
        /// the speed its own bend allows. City races only; every other road is its own line.</summary>
        public static bool SmoothBendOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_SMOOTH_BEND") == "1";
        /// <summary>LAB row TRAFFIC OFF THE KERB (PSX_TRAFFIC_KERB_CLAMP=1). OFF until HISROWS 12-21 for two faults, both closed: a car
        /// stopped on a two-lane block held the stream behind it for good (it now waits KerbWaitS and goes round over the kerb),
        /// and a driver letting a racer by in the outer lane slowed down without moving over (PullOverMakesRoom).</summary>
        public static bool KerbClampOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_KERB_CLAMP") == "1";
        const float KerbWaitS = 4f;
        /// <summary>The strip's half width and the paved verge beside it: how far out a car's outer side goes with no clamp.</summary>
        float VergeEdge => path.roadWidth * 0.5f + VergeUseM;
        const float KerbAirM = 0.15f, KerbBackM = 3f, KerbAheadM = 12f;

        bool LateralNear(Vector3 pos, float s, float lat)
        {
            Sample(s, out Vector3 p, out Vector3 tan);
            Vector3 right = Vector3.Cross(Vector3.up, tan).normalized;
            float l = Vector3.Dot(pos - p, right);
            return Mathf.Abs(l - lat) < 1.9f;
        }

        void SpinWheels(Car c, float v, float dt)
        {
            if (c.wheels.Length == 0) return;
            c.spin = Mathf.Repeat(c.spin + v / c.wheelR * Mathf.Rad2Deg * dt, 360f);
            PoseWheels(c);
        }

        static void PoseWheels(Car c)
        {
            for (int i = 0; i < c.wheels.Length; i++)
            {
                bool left = c.wheels[i].name.EndsWith("0") || c.wheels[i].name.EndsWith("2");
                float steer = c.front != null && i < c.front.Length && c.front[i] ? c.steer : 0f;
                c.wheels[i].localRotation = Quaternion.Euler(0f, steer + (left ? 180f : 0f), 0f)
                                          * Quaternion.Euler(left ? -c.spin : c.spin, 0f, 0f);
            }
        }

        /// <summary>A traffic car was hit (TrafficContact). It stops driving for
        /// good and becomes a physics object: whatever the hit did, it keeps.</summary>
        /// <summary>What each wreck hit, for the play check.</summary>
        public readonly List<string> WreckLog = new List<string>();
        /// <summary>How many cars of each Temper have been born this race
        /// (for TrafficPlayCheck).</summary>
        public readonly int[] TempersSeen = new int[4];

        /// <summary>(cityai round 5) a wreck on something that is not a car: the object's path, the contact point, the
        /// strip's lane offsets there, and the city road nearest the contact (its OSM way, width, ramp / bridge).</summary>
        string WhatItHit(Car c, string by)
        {
            if (by == null || by.StartsWith("Traffic_") || by.Contains(" AI") || by.Contains("Player") || c.lastContactPath == null) return "";
            var pt = c.lastContactPt;
            Vector3 o = path.GetPoint(path.Wrap(Mathf.RoundToInt(Wrap(c.s) / path.spacing)));
            Vector3 tg = path.GetTangent(path.Wrap(Mathf.RoundToInt(Wrap(c.s) / path.spacing)));
            Vector3 rt = Vector3.Cross(Vector3.up, tg).normalized;
            float latPt = Vector3.Dot(pt - o, rt);
            var lanes = new System.Text.StringBuilder();
            foreach (float l in lanesFwd) lanes.Append(l.ToString("+0.0;-0.0")).Append(' ');
            lanes.Append("| back ");
            foreach (float l in lanesBack) lanes.Append(l.ToString("+0.0;-0.0")).Append(' ');
            string road = "";
            var map = City.CityMap.Loaded;   // (12-27) never Get(): on a mountain stage a traffic car against a tree read all of Charlotte in for this line, 4.6 s of standstill
            if (map != null && map.NearestRoadPoint(new Vector2(pt.x, pt.z), 40f, false, out int ei, out float es, out float ed) && ei >= 0)
            {
                var e = map.edges[ei];
                road = $" | nearest road '{e.name}' way {e.wayId} cls {e.cls}{(e.link ? " ramp" : "")}{(e.bridge ? " bridge" : "")} width {e.width:0.0} m, contact {ed:0.0} m from its line";
            }
            string pave = "";
            if (paveR != null) { int i = Mathf.RoundToInt(Wrap(c.s) / path.spacing); i = path.HasEnds ? Mathf.Clamp(i, 0, paveR.Length - 1) : ((i % paveR.Length) + paveR.Length) % paveR.Length; pave = $" pavement R {paveR[i]:0.0} L {paveL[i]:0.0}"; }
            return $" | object {c.lastContactPath} at ({pt.x:0.0},{pt.y:0.0},{pt.z:0.0}), {latPt:+0.0;-0.0} m off the strip's line | strip lanes {lanes}{pave}{road}";
        }

        /// <summary>(cityai round 5) the dev tour's trace turns this on: each traffic car keeps its last 3 s, and a wreck on
        /// something not a car writes a SPOT block (the car's trail, the strip's lane lines and pavement 40 m either side,
        /// every solid within 25 m with its bounds) for the top-down plan.</summary>
        public static bool WreckTrace;
        public readonly List<string> WreckSpots = new List<string>();
        void SpotBlock(Car c, string by)
        {
            var sb = new System.Text.StringBuilder();
            var pt = c.lastContactPt;
            sb.Append($"SPOT t {Time.time:0.0} s {c.s:0} by {by} | {c.lastContactPath} | contact {pt.x:0.00} {pt.z:0.00} | lane {c.lat:0.00} now {c.latNow:0.00} halfW {c.halfW:0.00} dir {c.dir}\n");
            sb.Append("trail");
            if (c.trail != null) for (int k = Mathf.Max(0, c.trailN - 30); k < c.trailN; k++) { var p = c.trail[k % 30]; sb.Append($" {p.x:0.00},{p.z:0.00}"); }
            sb.Append("\nlanes");
            foreach (float l in lanesFwd) sb.Append($" {l:0.00}");
            foreach (float l in lanesBack) sb.Append($" {l:0.00}");
            sb.Append($"\nroadhalf {path.roadWidth * 0.5f:0.00}\n");
            for (float d = -40f; d <= 40f; d += 2f)
            {
                int i = path.Wrap(Mathf.RoundToInt(Wrap(c.s + d) / path.spacing));
                var o = path.GetPoint(i); var tg = path.GetTangent(i);
                float pr = paveR != null ? paveR[Mathf.Clamp(i, 0, paveR.Length - 1)] : float.NaN, pl = paveL != null ? paveL[Mathf.Clamp(i, 0, paveL.Length - 1)] : float.NaN;
                sb.Append($"strip {o.x:0.00} {o.z:0.00} {tg.x:0.000} {tg.z:0.000} {pr:0.00} {pl:0.00}\n");
            }
            foreach (var k in Physics.OverlapSphere(pt, 25f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (k.attachedRigidbody != null && !k.attachedRigidbody.isKinematic) continue;   // cars
                string p = k.name; var t = k.transform.parent;
                for (int q = 0; q < 4 && t != null; q++, t = t.parent) p = t.name + "/" + p;
                var b = k.bounds;
                string shape = "";
                if (k is BoxCollider bc)
                {
                    var tr = bc.transform; var h = bc.size * 0.5f;
                    Vector3 c0 = tr.TransformPoint(bc.center + new Vector3(-h.x, 0, -h.z)), c1 = tr.TransformPoint(bc.center + new Vector3(h.x, 0, -h.z)),
                            c2 = tr.TransformPoint(bc.center + new Vector3(h.x, 0, h.z)), c3 = tr.TransformPoint(bc.center + new Vector3(-h.x, 0, h.z));
                    shape = $" box {c0.x:0.00},{c0.z:0.00} {c1.x:0.00},{c1.z:0.00} {c2.x:0.00},{c2.z:0.00} {c3.x:0.00},{c3.z:0.00}";
                }
                else if (k is MeshCollider mc && mc.sharedMesh != null && mc.sharedMesh.vertexCount < 4000)
                {
                    // the mesh's vertices within 12 m of the contact, in plan (the barrier line itself)
                    var vs = mc.sharedMesh.vertices; var tr = mc.transform; int n = 0;
                    shape = " verts";
                    for (int v = 0; v < vs.Length && n < 300; v++) { var w = tr.TransformPoint(vs[v]); if ((w - pt).sqrMagnitude < 144f) { shape += $" {w.x:0.00},{w.z:0.00}"; n++; } }
                }
                sb.Append($"solid {p} layer {LayerMask.LayerToName(k.gameObject.layer)} {k.GetType().Name} bounds {b.min.x:0.0} {b.min.z:0.0} {b.max.x:0.0} {b.max.z:0.0} y {b.min.y:0.0}..{b.max.y:0.0}{shape}\n");
            }
            WreckSpots.Add(sb.ToString());
        }

        internal void Wreck(GameObject go, string by = null)
        {
            var c = live.Find(x => x.go == go);
            if (c == null || c.wrecked) return;
            c.wrecked = true;
            c.wreckedAt = Time.time;
            // THE BOX DOWN TO THE TYRES. Driving, it stops 22 cm above the
            // road so no crest can graze it; a wreck landed on that and settled
            // INTO the road - wheels buried to the hubs (owner, 2026-09-25:
            // "traffic gets stuck in the road (literally)"). The body is at
            // ride height when it is hit, so this box starts just above the
            // tarmac, not in it.
            c.box.center = c.fullCenter; c.box.size = c.fullSize;
            // (round 4) where, in which lane, and whether a racer touched it in the 5 s before (the barrier wrecks)
            var wp = c.go.transform.position;
            WreckLog.Add((c.dir > 0 ? "with" : "oncoming") + " hit by " + (by ?? "?") +
                         $" | at ({wp.x:0.0},{wp.z:0.0}) s {c.s:0} lane {c.lat:+0.0;-0.0} now {c.latNow:+0.0;-0.0} road half {path.roadWidth * 0.5f:0.0} v {c.speed:0.0}" +
                         (Time.time - c.lastRacerAt < 5f ? $" | racer touched {Time.time - c.lastRacerAt:0.0} s before" : " | no racer within 5 s") +
                         WhatItHit(c, by));
            if (WreckTrace && by != null && !by.StartsWith("Traffic_") && !by.Contains(" AI") && !by.Contains("Player") && c.lastContactPath != null && Time.time - c.lastRacerAt >= 5f && WreckSpots.Count < 40)
                SpotBlock(c, by);
            c.rb.useGravity = true;
        }

        internal void NoteContact(GameObject go, string what, Transform obj = null, Vector3 at = default)
        {
            var c = live.Find(x => x.go == go);
            if (c != null)
            {
                c.lastContact = what;
                if (obj != null)
                {
                    string p = obj.name; var t = obj.parent;
                    for (int k = 0; k < 4 && t != null; k++, t = t.parent) p = t.name + "/" + p;
                    c.lastContactPath = p; c.lastContactPt = at;
                }
                if (what != null && (what.Contains(" AI") || what.Contains("Player"))) c.lastRacerAt = Time.time;
            }
        }

        /// <summary>(cityai round 6) dev probe: a driving traffic box (half width hw, half length hl, its floor RideClear over
        /// the road, posed exactly as Place poses a car at s in lane lat) against the world: the least height of its floor
        /// over the road-layer surface at nine points (NaN: no road under any), and the static colliders its volume
        /// overlaps (names; cars skipped).</summary>
        static readonly Collider[] probeCols = new Collider[16];
        public float DebugBoxClear(float s, int dir, float lat, float hw, float hl, out Vector3 at, out string touching)
        {
            Sample(s, out Vector3 p, out Vector3 tan);
            if (LaneCornersOn && !OnLine && Mathf.Abs(lat) > 0.5f) tan = LaneTangent(s, tan);
            Vector3 fwd = tan * dir;
            Vector3 right = Vector3.Cross(Vector3.up, tan).normalized;
            Vector3 target = p + right * lat;
            float y = p.y + 0.12f;
            if (Physics.Raycast(target + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 5f, roadMask, QueryTriggerInteraction.Ignore)) y = hit.point.y;
            target.y = y; at = target; touching = "";
            var rot = Quaternion.LookRotation(fwd, Vector3.up);
            if (TrafficStance.On)
            {
                // (as Place stands a car: on the plane of the road under its corners)
                Vector3 Under(float ox, float oz)
                {
                    var w = target + rot * new Vector3(ox, 0f, oz);
                    return Physics.Raycast(w + Vector3.up * 2f, Vector3.down, out RaycastHit u, 5f, roadMask, QueryTriggerInteraction.Ignore) ? u.point : w;
                }
                Vector3 fl = Under(-hw * 0.8f, hl * 0.6f), fr = Under(hw * 0.8f, hl * 0.6f), rl = Under(-hw * 0.8f, -hl * 0.6f), rr = Under(hw * 0.8f, -hl * 0.6f);
                Vector3 along = fl + fr - rl - rr, across = fr + rr - fl - rl;
                rot = Quaternion.LookRotation(along, Vector3.Cross(along, across));
                target.y = (fl.y + fr.y + rl.y + rr.y) * 0.25f; at = target;
            }
            float min = float.NaN;
            for (int ix = -1; ix <= 1; ix++)
                for (int iz = -1; iz <= 1; iz++)
                {
                    Vector3 w = target + rot * new Vector3(ix * hw, RideClear, iz * hl);
                    if (!Physics.Raycast(w + Vector3.up * 1.5f, Vector3.down, out RaycastHit h2, 4f, roadMask, QueryTriggerInteraction.Ignore)) continue;
                    float c = w.y - h2.point.y;
                    if (float.IsNaN(min) || c < min) min = c;
                }
            int n = Physics.OverlapBoxNonAlloc(target + rot * new Vector3(0f, RideClear + 0.55f, 0f), new Vector3(hw, 0.55f, hl), probeCols, rot, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var k = probeCols[i];
                if (k == null || k.attachedRigidbody != null) continue;
                touching += (touching.Length > 0 ? "+" : "") + (k.transform.parent != null ? k.transform.parent.name + "/" : "") + k.name + "(" + LayerMask.LayerToName(k.gameObject.layer) + ")";
            }
            return min;
        }

        /// <summary>(cityai round 6) dev harness (the perf tour's &amp;wreck=S): a pool car stood as a wreck in the lane at
        /// route metre s, lat m right of the line. False when the pool has no free car.</summary>
        public bool StageWreck(float s, float lat)
        {
            var free = pool.Find(x => !x.active);
            if (free == null) return false;
            free.active = true; free.wrecked = false; free.hasCommand = false; free.lastContact = null;
            free.box.center = free.rideCenter; free.box.size = free.rideSize;
            free.dir = 1; free.lat = lat; free.latNow = lat; free.fitNext = 0f; free.fitLane = lat;
            free.latVel = 0f; free.s = s; free.hint = -1; free.haveYaw = false; free.steer = 0f; free.edgeLat = float.NaN;
            free.temper = Temper.Normal; free.tailed = 0f; free.cruise = 10f; free.speed = 0f;
            free.rb.useGravity = false;
            Place(free, true);
            free.go.SetActive(true);
            free.rb.linearVelocity = Vector3.zero; free.rb.angularVelocity = Vector3.zero;
            live.Add(free);
            Wreck(free.go, "staged (dev harness)");
            free.stagedUntil = Time.time + 60f;   // whatever the player's window: the field under study is ahead of him
            return true;
        }

        /// <summary>(cityai round 6) dev trace: every live traffic car with the rule that set its speed this step.</summary>
        /// <summary>(traffic faults 11-30) dev hits log: a traffic body's state when a racer reports a hit on it - the
        /// velocity the servo handed it this step, the velocity its lane gives it, its lane speed, wrecked, age.</summary>
        public bool DebugServo(Rigidbody rb, out Vector3 commanded, out Vector3 laneVel, out float speed, out bool wrecked, out float age, out float s, out float latNow, out int dir)
        {
            commanded = laneVel = Vector3.zero; speed = 0f; wrecked = false; age = -1f; s = 0f; latNow = 0f; dir = 0;
            foreach (var c in live)
            {
                if (c.rb != rb) continue;
                commanded = c.commanded; laneVel = c.laneVel; speed = c.speed; wrecked = c.wrecked; age = Time.time - c.bornAt; s = c.s; latNow = c.latNow; dir = c.dir;
                return true;
            }
            return false;
        }
        public struct DebugCar { public Rigidbody rb; public float s, lat, latNow, speed, vWant, gap, leaderV, halfW; public int dir; public bool wrecked; public string why, temper; }
        public void DebugCars(List<DebugCar> into)
        {
            into.Clear();
            foreach (var c in live)
                into.Add(new DebugCar { rb = c.rb, s = c.s, lat = c.lat, latNow = c.latNow, speed = c.speed, vWant = c.vWant, gap = c.dbgGap, leaderV = c.dbgLeaderV, halfW = c.halfW,
                                        dir = c.dir, wrecked = c.wrecked, why = c.wrecked ? "WRECK" : (c.why ?? ""), temper = c.temper.ToString() });
        }

        // ---- the replay ---------------------------------------------------------
        /// <summary>One pool car on one recorder step.</summary>
        public struct Pose
        {
            public Vector3 pos;
            public Quaternion rot;
            public float spin;
            public bool on;
        }

        /// <summary>The pool is built up front and never grows, so pool index
        /// j is the same car for the whole race.</summary>
        public int PoolCount => pool.Count;
        /// <summary>How far its wheels have turned, degrees 0..360 (for ReplayCheck).</summary>
        public float PoolSpin(int j) => pool[j].spin;
        public Transform PoolCar(int j) => pool[j].go.transform;
        public bool PoolOn(int j) => pool[j].go.activeSelf;
        /// <summary>On the road and driving (not a wreck); a car stood at a race metre in its lane, for a picture (TrafficWheelCheck).</summary>
        public bool PoolDriven(int j) => pool[j].active && !pool[j].wrecked && pool[j].go.activeSelf;
        /// <summary>(TrafficWheelCheck) This one pool car alone on the road, driving at race metre s in the first lane of dir; no
        /// more are born until j is -1.</summary>
        public void DebugAlone(int j, float s, int dir)
        {
            nextEdgeCheck = j >= 0 ? float.PositiveInfinity : 0f; DebugRefind();
            for (int i = live.Count - 1; i >= 0; i--) { live[i].active = false; live[i].go.SetActive(false); live.RemoveAt(i); }
            if (j < 0) return;
            float lat = float.NaN; foreach (float l in LanesFor(dir)) if (float.IsNaN(lat)) lat = l;
            var c = pool[j];
            c.active = true; c.wrecked = false; c.hasCommand = false; c.lastContact = null; c.box.center = c.rideCenter; c.box.size = c.rideSize;
            c.mergeWait = 0f; c.blockedS = 0f; c.stagedUntil = 0f; c.dir = dir; c.lat = c.latNow = c.fitLane = lat; c.fitNext = 0f; c.latVel = 0f; c.s = Wrap(s); c.hint = -1;
            c.haveYaw = false; c.steer = 0f; c.edgeLat = float.NaN; c.tailed = 0f; c.haveTarget = false; c.bornAt = Time.time; c.standAt = -1f; c.standLogged = false; c.knocks = 0; c.knockHoldUntil = 0f;
            var def = TrackCatalog.At(RaceHandoff.TrackIndex);
            c.speed = c.cruise = (def != null ? def.speedLimitKmh : 80f) / 3.6f * 0.9f;
            c.rb.useGravity = false; Place(c, true); c.go.SetActive(true);
            c.rb.linearVelocity = c.go.transform.forward * c.speed; c.rb.angularVelocity = Vector3.zero;
            live.Add(c);
        }
        /// <summary>A racer was set down far from where it was: look for it on the whole track again.</summary>
        public void DebugRefind() { playerHint = -1; playerOff = false; for (int i = 0; i < fieldHints.Length; i++) fieldHints[i] = -1; }
        public void DebugStandAt(int j, float s) { var c = pool[j]; c.s = Wrap(s); c.latNow = c.lat; c.latVel = 0f; Place(c, true); }

        /// <summary>Every pool car's pose, in pool order, off the physics step
        /// the recorder is sampling (the body's pose, not the interpolated
        /// transform).</summary>
        public void Capture(List<Pose> into)
        {
            foreach (var c in pool)
                into.Add(c.active
                    ? new Pose { pos = c.rb.position, rot = c.rb.rotation, spin = c.spin, on = true }
                    : new Pose { rot = Quaternion.identity });
        }

        struct Saved
        {
            public bool on, kinematic;
            public Vector3 pos, vel, angVel;
            public Quaternion rot;
            public float spin;
        }
        Saved[] saved;

        /// <summary>Freeze the pool for a replay: every body kinematic (a
        /// dynamic body the replay writes a pose into is one the solver takes
        /// back, and a wreck's gravity would pull it through its recording),
        /// its state kept to be put back.</summary>
        public void BeginReplay()
        {
            if (replaying) return;
            replaying = true;
            Obstacles.Clear();
            saved = new Saved[pool.Count];
            for (int j = 0; j < pool.Count; j++)
            {
                var c = pool[j];
                saved[j] = new Saved
                {
                    on = c.go.activeSelf, kinematic = c.rb.isKinematic,
                    pos = c.rb.position, rot = c.rb.rotation, spin = c.spin,
                    vel = c.rb.isKinematic ? Vector3.zero : c.rb.linearVelocity,
                    angVel = c.rb.isKinematic ? Vector3.zero : c.rb.angularVelocity,
                };
                if (!c.rb.isKinematic) { c.rb.linearVelocity = Vector3.zero; c.rb.angularVelocity = Vector3.zero; }
                c.rb.isKinematic = true;
                if (TrafficStance.On && c.stance != null && !c.wrecked) c.stance.Rest();   // its springs and its lean as built: the recording has the road's slope in the pose
            }
        }

        /// <summary>Pose pool car j as the recording has it. A car appearing,
        /// or one the replay jumps (a seek, a recycled car reborn elsewhere),
        /// is placed outright; otherwise it is moved on the step so the
        /// interpolation the racers are drawn with draws it too.</summary>
        public void ShowReplay(int j, bool on, Vector3 pos, Quaternion rot, float spin, bool teleport)
        {
            if (!replaying || j < 0 || j >= pool.Count) return;
            var c = pool[j];
            if (!on) { if (c.go.activeSelf) c.go.SetActive(false); return; }
            if (!c.go.activeSelf) { c.go.SetActive(true); teleport = true; }
            if (teleport) Put(c, pos, rot);
            else { c.rb.MovePosition(pos); c.rb.MoveRotation(rot); }
            c.spin = spin;
            PoseWheels(c);
        }

        /// <summary>Put the pool back exactly as the replay found it.</summary>
        public void EndReplay()
        {
            if (!replaying) return;
            for (int j = 0; j < pool.Count && saved != null; j++)
            {
                var c = pool[j];
                var s = saved[j];
                c.go.SetActive(s.on);
                Put(c, s.pos, s.rot);
                c.rb.isKinematic = s.kinematic;
                if (!s.kinematic) { c.rb.linearVelocity = s.vel; c.rb.angularVelocity = s.angVel; }
                c.spin = s.spin;
                PoseWheels(c);
                // The first step back must not read the put-back as a HIT.
                c.hasCommand = false;
            }
            saved = null;
            replaying = false;
        }

        /// <summary>Place a body outright, dropping its interpolation history
        /// (a bare transform write is painted over by an interpolated body;
        /// see CarController.TeleportTo).</summary>
        static void Put(Car c, Vector3 pos, Quaternion rot)
        {
            var interp = c.rb.interpolation;
            c.rb.interpolation = RigidbodyInterpolation.None;
            c.rb.position = pos;
            c.rb.rotation = rot;
            c.go.transform.SetPositionAndRotation(pos, rot);
            c.rb.interpolation = interp;
        }
    }

    /// <summary>On each traffic car: a real hit ends its drive. Scrapes along
    /// the side of the player's car below WreckSpeed do not.</summary>
    public class TrafficContact : MonoBehaviour
    {
        /// <summary>(cityai round 6) When a racer (a car with a CarController) last touched this car, and its name as the
        /// wreck log writes it: kept up while the touch lasts (a touch that goes on has no new contact event).</summary>
        [System.NonSerialized] public float RacerTouchAt = -100f;
        /// <summary>When any other body (a racer, another traffic car, a thrown thing) last touched this car.</summary>
        [System.NonSerialized] public float TouchAt = -100f;
        [System.NonSerialized] public string RacerName;
        [System.NonSerialized] public Rigidbody RacerRb;
        Rigidbody lastRb; bool lastRacer;
        void Touch(Collision col)
        {
            var rb = col.rigidbody;
            if (rb == null) return;
            TouchAt = Time.time;
            if (rb != lastRb)
            {
                lastRb = rb; lastRacer = rb.GetComponent<CarController>() != null;
                if (lastRacer) { RacerRb = rb; RacerName = rb.gameObject.name + " (" + LayerMask.LayerToName(rb.gameObject.layer) + ")"; }
            }
            if (lastRacer) RacerTouchAt = Time.time;
        }
        void OnCollisionStay(Collision col) { if (TrafficSystem.KnockByTouchOn) Touch(col); }
        void OnCollisionEnter(Collision col)
        {
            if (TrafficSystem.KnockByTouchOn) Touch(col);
            // Only NAMES the contact for the wreck log; whether it was a hit
            // is decided by the velocity it left behind (TrafficSystem.Drive).
            if (col.gameObject.layer == 8) return;
            TrafficSystem.Instance?.NoteContact(gameObject,
                col.gameObject.name + " (" + LayerMask.LayerToName(col.gameObject.layer) + ")",
                col.collider != null ? col.collider.transform : col.transform, col.contactCount > 0 ? col.GetContact(0).point : col.transform.position);
        }
    }
}
