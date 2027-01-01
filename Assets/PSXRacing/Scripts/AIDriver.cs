using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Waypoint-following opponent: steers toward a speed-scaled lookahead point,
    /// sets corner speed from baked curvature, brakes ahead of slow corners, and
    /// gives way to cars it is about to drive through.
    ///
    /// Runs on FixedUpdate. It writes CarController's input fields, which
    /// CarController consumes on the physics step, and it reads physics state
    /// (forwardSpeed, rearSlipAngle) that only changes there. On Update the AI
    /// re-read the same tick's state twice at high frame rates and skipped ticks
    /// entirely at low ones, so how hard the field drove depended on the
    /// player's frame rate.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public partial class AIDriver : MonoBehaviour
    {
        public TrackPath path;
        [Range(0.8f, 1.05f)] public float skill = 0.95f;
        public float lateralOffset = 0f;   // keeps AI cars off each other's line
        /// <summary>A hard ceiling on the target speed (m/s): the editor's
        /// drive-over checks hold a junction's movement at a set speed. Unset
        /// (infinity) in the game.</summary>
        [System.NonSerialized] public float speedCapMps = float.PositiveInfinity;

        CarController car;
        CollisionResponder responder;
        int nearestIdx;
        /// <summary>The waypoint this driver steers from (read by the deck-run play check).</summary>
        public int PathIndex => nearestIdx;
        float stuckTimer;
        float wrongWayTimer;
        float avoidBias;                   // smoothed metres of give-way
        public bool driving = true;

        /// <summary>
        /// Past its own flag, rolling to a stop. Distinct from plain
        /// `!driving`, which is the GRID: a car waiting on the line wants no
        /// steering and a firm brake, and a car that has just crossed at speed
        /// wants the opposite — the road it is on, and enough brake to be
        /// stopped soon without standing the field on its nose.
        /// </summary>
        public bool ShuttingDown { get; private set; }

        /// <summary>Brake a finisher carries until it is nearly stopped. Under
        /// the grid's 0.4 on purpose: this is a slowing-down lap, not a panic
        /// stop, and a car that hauls up in its own length is a car the player
        /// — who still has their own throttle past the flag — drives into.</summary>
        const float ShutdownBrake = 0.22f;
        /// <summary>(cityai round 2) A finisher brakes for its run-out's bends and end (PSX_AI_FINISH_RUNOUT=0: the
        /// 0.22 coast alone). LAB row FINISHERS BRAKE FOR ROAD.</summary>
        /// <summary>(cityai round 2) Standing behind a car in a city junction's zone, wait: no back-up unless pinned
        /// (PSX_AI_JUNCTION_WAIT=0: as before). LAB row RIVALS WAIT IN JUNCTIONS.</summary>
        float junctionStand;
        /// <summary>(cityai round 4) With oncoming traffic within the guard, a rival whose body edge comes within
        /// <see cref="FileInAirM"/> of the centre line lifts and brakes back into line behind the car squeezing it
        /// (PSX_AI_PACK_FILEIN=0: as before). LAB row RIVALS FILE IN, NO SQUEEZE.</summary>
        public static bool PackFileInOn = System.Environment.GetEnvironmentVariable("PSX_AI_PACK_FILEIN") != "0";
        const float FileInAirM = 0.25f;
        /// <summary>For the harness: filing in this tick.</summary>
        public bool FilingIn { get; private set; }
        const float FileInMinMps = 4f;
        // (cityai round 5) cost: rival ticks the file-in looked (guard on, moving), ticks inside the band (the allCars loop), ms in all
        public static long FileInLooks, FileInBand; public static double FileInMs;
        static readonly System.Diagnostics.Stopwatch fileInSw = new System.Diagnostics.Stopwatch();
        public static bool JunctionWaitOn = System.Environment.GetEnvironmentVariable("PSX_AI_JUNCTION_WAIT") != "0";
        /// <summary>
        /// (cityai round 3) A FINISHER CLEARS THE LANE: past the flag it drives on at <see cref="FinishCruiseMps"/> in its
        /// own lane, behind whatever is ahead of it (traffic, another finisher), and only where its run-out ends does it
        /// pull onto the verge and stop. Parked in the lane a few hundred metres past the line, a finisher was hit by the
        /// next one at 16 m/s (Tryon) and by three at 12-14 m/s (CltC7, round 1).
        /// PSX_AI_FINISH_DRIVEON=0: as before. LAB row FINISHERS CLEAR THE LANE.
        /// </summary>
        public static bool FinishDriveOnOn = System.Environment.GetEnvironmentVariable("PSX_AI_FINISH_DRIVEON") != "0";
        const float FinishCruiseMps = 12f, FinishEndM = 70f;

        void FinisherDriveOn(float rolling, float dt)
        {
            if (FinishGone) { car.throttleInput = car.steerInput = 0f; car.brakeInput = 0.4f; return; }
            float dEnd = path.HasEnds ? (path.Count - 1 - nearestIdx) * path.spacing : 1e6f;
            bool endNear = dEnd < FinishEndM;
            float want = endNear ? 0f : FinishCruiseMps;
            float parkBias = 0f; bool parks = FinishParkOn && path.HasEnds && FinisherParks(rolling, out want, out parkBias);
            if (FinishGone) return;
            bool leaves = parks && FinishPlace < 0 && dEnd < ParkLeaveM;
            float plan = PlanSpeed(Mathf.Max(rolling, 1f), out _, out float dec, out _, out _);
            want = Mathf.Min(want, plan);
            if (path.HasEnds && !leaves) want = Mathf.Min(want, Mathf.Sqrt(2f * Mathf.Max(3f, dec * 0.8f) * Mathf.Max(0f, dEnd - (parks && FinishPlace >= 0 ? 7f : 15f))));
            if (leaves) want = Mathf.Max(want, ParkSwingMps);
            want = Mathf.Min(want, TrafficCap());
            // anything in its own swept lane ahead (a slower finisher, a rival, traffic): no closer than 8 m
            Vector3 fwd = transform.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            var rmF = RaceManager.Instance;
            if (rmF != null && rmF.allCars != null)
                foreach (var o in rmF.allCars)
                {
                    if (o == null || o == car || !o.gameObject.activeInHierarchy) continue;
                    Vector3 d = o.transform.position - transform.position; d.y = 0f;
                    float f = Vector3.Dot(d, fwd);
                    var oai = FinishParkOn && path.HasEnds ? o.GetComponent<AIDriver>() : null; bool atRest = oai != null && oai.FinishParked;
                    if (f < 1f || f > 40f || Mathf.Abs(Vector3.Dot(d, right)) > (atRest ? MyHalfW + oai.MyHalfW + 0.25f : 2.6f)) continue;
                    float theirs = o.Body != null ? Mathf.Max(0f, Vector3.Dot(o.Body.linearVelocity, fwd)) : 0f;
                    want = Mathf.Min(want, theirs + Mathf.Sqrt(2f * 4f * Mathf.Max(0f, f - (atRest ? 6.5f : 8f))));
                }
            // its own lane while it drives on; onto the verge where the run-out ends
            float biasTo = parks ? parkBias : endNear ? RoadHalfHere(1) + RetiredVergeM - lineOffset : 0f;
            avoidBias = Mathf.MoveTowards(avoidBias, biasTo, 2.5f * dt);
            car.steerInput = rolling > 0.5f || want > 0.5f ? SteerToLine(Mathf.Max(rolling, 3f)) : 0f;
            car.allowReverse = false;
            backPhase = BackPhase.Off;
            float thr = 0f, brk = 0f;
            if (want < 0.5f && rolling < ShutdownRestMps) brk = 0.4f;
            else if (rolling < want - 0.8f) thr = Mathf.Clamp01(0.25f + (want - rolling) * 0.1f);
            else if (rolling > want + 0.5f) brk = Mathf.Clamp01((rolling - want) / 6f + 0.2f);
            else thr = 0.12f;
            car.throttleInput = thr;
            car.brakeInput = brk;
        }

        // ---- (finishclear 12-29) A FINISHER PARKS OFF THE ROAD ------------------------------------------------------------
        // Where the last 70 m began it braked at once, from 12 m/s to a stand in 8 m, and its swing onto the verge (2.5 m/s across) had
        // hardly begun: on Gillespie Gap seven of seven stood in the lane, 20 to 50 m past the line. Traffic ran into the back of them or
        // stood behind them, and the later rivals behind that (64 s in one race). Now it looks for a PLACE beside the road - ground under all four
        // wheels, nothing solid on it or on the way to it, the whole car off the pavement, nobody else's - and goes there at a walk. The
        // first one home takes the place nearest the end of the road, the next the one before it, so nobody has to pass a parked car. No
        // place on the right (a rail, a wall, a bridge, a drop): on the left, when nobody is coming. None at all: on to the end of the road.
        /// <summary>PSX_AI_FINISH_PARK=0: as before.</summary>
        public static bool FinishParkOn = System.Environment.GetEnvironmentVariable("PSX_AI_FINISH_PARK") != "0";
        /// <summary>Its place: a waypoint (-1 none) and metres right of the path; and it stands there.</summary>
        public int FinishPlace { get; private set; } = -1;
        public float FinishPlaceLat { get; private set; }
        public bool FinishParked { get; private set; }
        /// <summary>For the check: no place was found on this road, it went to the end of it.</summary>
        public bool FinishNoPlace { get; private set; }
        float finishLookAt, finishHeld; bool finishSeenAgain; int finishScan, finishScanSide = 1;
        const float ParkAirM = 0.25f, ParkGapM = 8f, ParkTailM = 12f, ParkPastLineM = 16f, ParkSwingM = 24f, ParkSwingLeftM = 36f, ParkSwingMps = 5f, ParkWalkMps = 1.8f;
        static readonly RaycastHit[] parkHits = new RaycastHit[1];
        static readonly Collider[] parkCols = new Collider[16];

        /// <summary>Drives a finisher to its place. False: it has none (yet), the caller drives on as before.</summary>
        bool FinisherParks(float rolling, out float want, out float bias)
        {
            float sp = path.spacing; Vector3 tan = path.GetTangent(nearestIdx), rgt = Vector3.Cross(Vector3.up, tan).normalized, off = transform.position - path.GetPoint(nearestIdx);
            float myS = nearestIdx * sp + Vector3.Dot(off, tan), lat = Vector3.Dot(off, rgt), dEnd = (path.Count - 1) * sp - myS;
            want = FinishCruiseMps; bias = 0f;
            if (FinishParked) { want = 0f; bias = FinishPlaceLat - lineOffset; return true; }
            if (FinishPlace >= 0)
            {
                float go = FinishPlace * sp - myS;
                // looked at once more on the way: another car may stand there by now, and far from the player the ground was not loaded yet
                if (!finishSeenAgain && go < 45f && go > 10f) { finishSeenAgain = true; if (!ParkRoom(FinishPlace, Mathf.Sign(FinishPlaceLat), out _)) FinishPlace = -1; }
                if (go < -10f) FinishPlace = -1;
            }
            if (FinishPlace < 0)
            {
                if (Time.time >= finishLookAt) FindPlace(rolling, myS);
                if (FinishPlace < 0)
                {
                    // none (a rail on one side and rock on the other: Beech Gap's last 220 m): on in its lane at the finishers' pace, and
                    // out at the end of the road as the traffic goes; earlier when nobody can see it. Stood there it closed the lane for all behind.
                    if (dEnd < ParkLeaveM) { FinishNoPlace = true; if (dEnd < 5f || !SeenNow()) LeaveRoad(); }
                    return true;
                }
            }
            float left = FinishPlace * sp - myS, swingM = FinishPlaceLat < 0f ? ParkSwingLeftM : ParkSwingM; bool swing = left < swingM, across = Mathf.Abs(FinishPlaceLat - lat) < 0.3f;
            if (swing && FinishPlaceLat < 0f && lat > FinishPlaceLat * 0.5f && !NobodyComes()) { want = Mathf.Min(ParkSwingMps, Mathf.Sqrt(2f * 2f * Mathf.Max(0f, left - 10f))); return true; }
            // it stands on its way in and is not there (somebody in front of it): the place is given up, it drives on and looks again
            if (swing && rolling < 0.5f && !(across && left < 0.6f)) { finishHeld += Time.fixedDeltaTime; if (finishHeld > 6f) { finishHeld = 0f; FinishPlace = -1; finishLookAt = Time.time + 3f; return true; } } else finishHeld = 0f;
            if (swing)
            {
                bias = FinishPlaceLat - lineOffset;
                want = Mathf.Min(ParkSwingMps, Mathf.Sqrt(2f * 1.5f * Mathf.Max(0f, left)));
                if (!across) want = Mathf.Max(want, ParkWalkMps);      // never at rest before it is off the road
                else if (left < 0.6f) { want = 0f; if (rolling < 0.5f) FinishParked = true; }
            }
            else want = Mathf.Min(FinishCruiseMps, Mathf.Sqrt(ParkSwingMps * ParkSwingMps + 2f * 2.5f * (left - swingM)));
            return true;
        }

        void FindPlace(float rolling, float myS)
        {
            float sp = path.spacing; int to = path.Count - 1 - Mathf.CeilToInt(ParkTailM / sp);
            int from = Mathf.CeilToInt((myS + rolling * rolling / (2f * 2.5f) + 10f) / sp);
            if (path.finishIndex > 0) from = Mathf.Max(from, path.finishIndex + Mathf.CeilToInt(ParkPastLineM / sp));
            finishSeenAgain = false; if (finishScan <= 0 || finishScan > to) { finishScan = to; finishScanSide = 1; }
            // from the end of the road backwards, eight places a tick; the right side first, then the left; then a new look half a second later
            for (int n = 0; n < 8; n++)
            {
                if (finishScan < from) { finishScan = to; if (finishScanSide > 0) finishScanSide = -1; else { finishScan = 0; finishLookAt = Time.time + 0.5f; return; } }
                int i = finishScan--, side = finishScanSide; if (i < from) continue;
                if (!PlaceTaken(i, side) && ParkRoom(i, side, out float lat)) { FinishPlace = i; FinishPlaceLat = lat; finishScan = 0; PlacesInOrder(side); return; }
            }
        }

        static readonly System.Collections.Generic.List<AIDriver> parkRow = new System.Collections.Generic.List<AIDriver>();
        static readonly System.Collections.Generic.List<int> parkAt = new System.Collections.Generic.List<int>();

        /// <summary>The places of one side go in the order the cars drive, the front one the farthest: two came home in one second, the rear one held
        /// the far place and stood behind the front one, half in the lane. Those already on their way in keep theirs.</summary>
        void PlacesInOrder(int side)
        {
            var rmF = RaceManager.Instance; if (rmF == null || rmF.allCars == null) return; float sp = path.spacing; parkRow.Clear(); parkAt.Clear();
            foreach (var o in rmF.allCars)
            {
                var ai = o != null && o.gameObject.activeInHierarchy ? o.GetComponent<AIDriver>() : null;
                if (ai == null || !ai.ShuttingDown || ai.FinishParked || ai.path != path || ai.FinishPlace < 0 || ai.FinishPlaceLat * side <= 0f || (ai.FinishPlace - ai.nearestIdx) * sp < ParkSwingLeftM + 14f) continue;
                parkRow.Add(ai); parkAt.Add(ai.FinishPlace);
            }
            if (parkRow.Count < 2) return;
            parkRow.Sort((a, b) => b.nearestIdx != a.nearestIdx ? b.nearestIdx.CompareTo(a.nearestIdx) : Vector3.Dot(b.transform.position - a.transform.position, path.GetTangent(a.nearestIdx)) > 0f ? 1 : -1); parkAt.Sort((a, b) => b.CompareTo(a));
            for (int k = 0; k < parkRow.Count; k++)
            {
                var ai = parkRow[k]; if (ai.FinishPlace == parkAt[k]) continue; bool room = ai.ParkRoom(parkAt[k], side, out float lat);
                ai.FinishPlace = room ? parkAt[k] : -1; if (room) ai.FinishPlaceLat = lat; ai.finishSeenAgain = false;
            }
        }

        bool PlaceTaken(int i, int side)
        {
            var rmF = RaceManager.Instance; if (rmF == null || rmF.allCars == null) return false;
            Vector3 p = path.GetPoint(i);
            foreach (var o in rmF.allCars)
            {
                if (o == null || o == car || !o.gameObject.activeInHierarchy) continue;
                var ai = o.GetComponent<AIDriver>();
                if (ai != null && ai.ShuttingDown && ai.path == path && ai.FinishPlace >= 0) { if (ai.FinishPlaceLat * side > 0f && Mathf.Abs(ai.FinishPlace - i) * path.spacing < ParkGapM - 0.1f) return true; continue; }
                Vector3 d = o.transform.position - p; d.y = 0f; float a = Vector3.Dot(d, path.GetTangent(i));
                if (Mathf.Abs(a) < 6f && (o.Body == null || o.Body.linearVelocity.sqrMagnitude < 1f) && Vector3.Dot(d, Vector3.Cross(Vector3.up, path.GetTangent(i))) * side > path.HalfAt(i, side) - 0.5f && d.sqrMagnitude < 900f) return true;
            }
            return false;
        }

        /// <summary>Room for the whole car beside the pavement at a waypoint, and over the last 16 m it comes in (24 on the left): ground under the four wheels and
        /// the middle, no more than a verge's fall across it, and nothing solid from the road's edge to its far side.</summary>
        bool ParkRoom(int i, float side, out float lat)
        {
            float hw = MyHalfW, half = path.Routed ? (side > 0f ? path.halfR[path.Wrap(i)] : path.halfL[path.Wrap(i)]) : path.HalfAt(i, side); lat = side * (half + hw + ParkAirM);
            for (int k = 0, m = Mathf.CeilToInt((side > 0f ? 16f : 24f) / path.spacing); k <= m; k++)
            {
                int j = Mathf.Clamp(i - k, 0, path.Count - 1); Vector3 t = path.GetTangent(j), r = Vector3.Cross(Vector3.up, t).normalized, p = path.GetPoint(j); float lo = 1e9f, hi = -1e9f;
                for (int q = 0; q < 5; q++)
                {
                    float a = q == 4 ? 0f : q < 2 ? 1.4f : -1.4f, b = q == 4 ? 0f : (q & 1) == 0 ? hw - 0.1f : 0.1f - hw;
                    if (Physics.RaycastNonAlloc(p + r * (lat + b) + t * a + Vector3.up * 2.5f, Vector3.down, parkHits, 4f, car.SuspensionMask, QueryTriggerInteraction.Ignore) == 0) return false;
                    if (parkHits[0].normal.y < 0.88f) return false; lo = Mathf.Min(lo, parkHits[0].point.y); hi = Mathf.Max(hi, parkHits[0].point.y);
                }
                if (hi - lo > 0.6f || hi - p.y > 0.8f || p.y - lo > 0.8f) return false;
                Quaternion rot = Quaternion.LookRotation(t, Vector3.up); float a0 = half - 0.4f, a1 = half + ParkAirM + 2f * hw + 0.15f; float y = Mathf.Max(hi, p.y) + 0.65f;
                Vector3 c = p + r * (side * (a0 + a1) * 0.5f); c.y = y;
                if (Physics.CheckBox(c, new Vector3((a1 - a0) * 0.5f, 0.4f, 2.4f), rot, SolidMask, QueryTriggerInteraction.Ignore)) return false;
                // whatever else stands on the place itself (a parked car, a sign): anything with a body of its own, this car left out
                c = p + r * lat; c.y = y; int n = Physics.OverlapBoxNonAlloc(c, new Vector3(hw, 0.4f, 2.4f), parkCols, rot, ~car.SuspensionMask, QueryTriggerInteraction.Ignore);
                for (int q = 0; q < n; q++) if (!parkCols[q].transform.IsChildOf(transform)) return false;
            }
            return true;
        }

        /// <summary>It drove off by the end of the road: its body rests far below and beside it, out of every other car's sums. Not switched
        /// off, because the replay moves the same car.</summary>
        public bool FinishGone { get; private set; }
        const float ParkLeaveM = 40f;
        static readonly Plane[] parkView = new Plane[6];

        /// <summary>In the player's picture, within 250 m (the traffic's own question before it takes a car away).</summary>
        bool SeenNow()
        {
            var cam = Camera.main; if (cam == null || (transform.position - cam.transform.position).sqrMagnitude > 250f * 250f) return false;
            GeometryUtility.CalculateFrustumPlanes(cam, parkView); return GeometryUtility.TestPlanesAABB(parkView, new Bounds(transform.position, new Vector3(5f, 3f, 5f)));
        }

        void LeaveRoad()
        {
            FinishGone = FinishParked = true; Vector3 r = Vector3.Cross(Vector3.up, path.GetTangent(path.Count - 1)).normalized;
            car.TeleportTo(path.GetPoint(path.Count - 1) + r * 1000f + Vector3.down * 200f, transform.rotation); if (car.Body != null) car.Body.isKinematic = true;
        }

        /// <summary>Nobody comes the other way within the time it takes to cross his lane.</summary>
        bool NobodyComes()
        {
            var ts = TrafficSystem.Instance; if (ts == null) return true; float myS = nearestIdx * path.spacing;
            for (int i = 0; i < ts.Obstacles.Count && i < ts.ObstacleS.Count && i < ts.ObstacleDir.Count; i++)
            {
                if (ts.ObstacleDir[i] > 0 || ts.Obstacles[i] == null) continue; float a = AheadOnRoad(ts, i, myS);
                if (a > -6f && a < 110f) return false;
            }
            return true;
        }

        public static bool FinishRunOutOn = System.Environment.GetEnvironmentVariable("PSX_AI_FINISH_RUNOUT") != "0";
        /// <summary>A retired car's brake: out of the race, it stops.</summary>
        const float RetiredBrake = 0.6f;
        /// <summary>How far past the tarmac edge a retired car parks its
        /// centre: over the verge strip, clear of the lane.</summary>
        const float RetiredVergeM = 0.8f;
        /// <summary>Below this the shutdown hands over to the grid pose and the
        /// car is simply held where it stopped.</summary>
        const float ShutdownRestMps = 1.5f;

        /// <summary>Take the car off the race and roll it to a stop down the
        /// road. Called by <see cref="RaceManager"/> when this car finishes.</summary>
        // ---------------------------------------------------------------- CHECKPOINT RACES (DESIGN_v2 4.2)
        // A routed per-car road (Checkpoints/RoutedPath) carries its lane facts PER WAYPOINT. Every read of the
        // race-wide TrafficSystem.TwoWay / RaceLanesCentre / path.roadWidth goes through these three, which give the
        // race-wide answer exactly as before on any other path (fixed-line races are unchanged).
        bool TwoWayHere(TrafficSystem ts) => path != null && path.Routed ? !path.oneWayAt[path.Wrap(nearestIdx)] : ts != null && ts.TwoWay;
        float LaneCentreHere(TrafficSystem ts) => path != null && path.Routed ? path.ownLaneOff[path.Wrap(nearestIdx)] : ts != null ? ts.RaceLanesCentre + path.OwnShift(nearestIdx) : 0f;
        /// <summary>The pavement either side of the line (side +1 right), symmetric (the narrower) when asked with 0.</summary>
        float RoadHalfHere(int side = 0)
        {
            if (path == null) return 6f;
            if (!path.Routed) return !path.HasWide ? path.roadWidth * 0.5f : side != 0 ? path.HalfAt(nearestIdx, side) : Mathf.Min(path.HalfAt(nearestIdx, -1f), path.HalfAt(nearestIdx, 1f));
            int i = path.Wrap(nearestIdx);
            return side > 0 ? path.halfR[i] : side < 0 ? path.halfL[i] : Mathf.Min(path.halfL[i], path.halfR[i]);
        }
        bool InJunctionZone => path != null && path.Routed && path.junction[path.Wrap(nearestIdx)];
        /// <summary>A traffic obstacle's metres along THIS car's road: on a routed road, projected onto it (a local
        /// search round the car), with a lateral and a height gate so a car on a parallel street or a deck is not on
        /// it (1e6 = not on this road); on any other path the traffic's own path metres, as before.</summary>
        float AheadOnRoad(TrafficSystem ts, int i, float myS)
        {
            if (path != null && path.Routed)
            {
                var rb = ts.Obstacles[i];
                if (rb == null) return 1e6f;
                Vector3 pos = rb.position;
                // (PASS WINDOW: searched round where it is up the road, not only 240 m round this car - a car 300 m
                // off, closing at 50 m/s, was nobody's oncoming car)
                int oi = PassWindowOn ? RoadIndexNear(pos) : path.NearestIndex(pos, nearestIdx, 60);
                Vector3 wp = path.GetPoint(oi), tan = path.GetTangent(oi), d = pos - wp;
                if (Mathf.Abs(d.y) > 4f) return 1e6f;
                float lat = Vector3.Dot(d, Vector3.Cross(Vector3.up, tan).normalized);
                if (lat > path.halfR[oi] + 2f || lat < -path.halfL[oi] - 2f) return 1e6f;
                return oi * path.spacing + Vector3.Dot(d, tan) - myS;
            }
            return ts.ObstacleS[i] - myS;
        }
        /// <summary>A checkpoint race swaps this car onto a fresh routed road (AIRoutePlanner): the index and the
        /// index-keyed state start again on it.</summary>
        public void SetPath(TrackPath p)
        {
            if (p == null) return;
            path = p;
            ReseedPath();
            crawlIdx = nearestIdx; crawlTimer = 0f;
            laneInt = 0f;
            openLine = 0f;
        }

        public void ShutDown()
        {
            driving = false;
            ShuttingDown = true;
        }

        /// <summary>Back in the race after <see cref="ShutDown"/>: the title
        /// screen sends a finished racer round the viaduct again.</summary>
        public void Resume()
        {
            driving = true;
            ShuttingDown = false; FinishPlace = -1; FinishParked = false; FinishNoPlace = false;
            if (FinishGone) { FinishGone = false; if (car != null && car.Body != null) car.Body.isKinematic = false; }
            ReseedPath();
        }

        /// <summary>
        /// Lock on the road: the steer input that chases a speed-scaled
        /// lookahead point on the path, offset onto this car's own line.
        ///
        /// Its own method so the shutdown steers exactly as the race does
        /// rather than with a second, nearly-identical copy of it — the thing
        /// that eventually disagrees.
        /// </summary>
        float SteerToLine(float speed)
        {
            float lookDist = 7f + speed * 0.45f;
            // NOT PAST A HAIRPIN'S OWN RADIUS: a point further round a tight
            // bend than its radius is across its inside, and chasing it cut
            // the corner from the turn-in - on Chimney Rock's downhill hairpin
            // the racers were 1-1.5 m inside their lane at the entry, on a 4.5 m
            // radius their lock could not hold, and ploughed across the road.
            // On a two-way road only: a free line (a circuit, a city route, a
            // deck) straightens a tight corner, and a nearer point dragged
            // the deck racers onto the inside kerb of its tightest turn.
            var tsLook = TrafficSystem.Instance;
            if (tsLook != null && TwoWayHere(tsLook) && path.curvatures != null && path.curvatures.Length == path.Count)
            {
                float kNear = path.MaxCurvatureAhead(nearestIdx, Mathf.CeilToInt(lookDist / path.spacing) + 1);
                if (kNear > 1e-4f) lookDist = Mathf.Min(lookDist, Mathf.Max(LookMinM, LookPerRadius / kNear));
            }
            int lookIdx = nearestIdx + Mathf.Max(2, Mathf.RoundToInt(lookDist / path.spacing));
            Vector3 target = path.GetPoint(lookIdx);
            Vector3 right = Vector3.Cross(Vector3.up, path.GetTangent(lookIdx));
            // THE CHORD CUTS THE CORNER. Chasing a point this far up the road
            // runs a line inside the bend by about lookDist x turn / 8 - on a
            // mountain left-hander, 1.3-2.7 m: out of this car's lane and over
            // the centreline into oncoming traffic. On a two-way road the
            // point moves out by that much on a LEFT-hander (a right-hander's
            // inside is the shoulder, which the edge already holds).
            float cutBack = 0f;
            var ts = TrafficSystem.Instance;
            if (ts != null && TwoWayHere(ts))
            {
                float turn = Vector3.SignedAngle(path.GetTangent(nearestIdx), path.GetTangent(lookIdx), Vector3.up) * Mathf.Deg2Rad;
                // Only for the circuits' steering law below: pure pursuit, which
                // two-way roads use now, holds a steady bend with no offset.
                if (turn < 0f && !PurePursuit) cutBack = Mathf.Min(MaxCutBackM, lookDist * -turn / 8f);
            }
            // HOLDING THE MARK: the point-chase settles off it on a long bend
            // (NC 226A: aimed at +1.7, sat at +0.6..+1.0 for three seconds on
            // a left-hander, into an oncoming Audi), and a car that PULLS - a
            // bad-alignment fault is up to 0.25 of lock - sits off it on a
            // straight (Gillespie: +0.17 of steer held for three seconds just
            // to go straight, half a metre over, into an oncoming Crown Vic).
            // What error lasts, the wheel takes up: steer, not aim, because a
            // pull is a steer offset at every speed. Slowly, leaking, and only
            // near the mark, so a pass's own swing across the lane never winds
            // it up.
            float trim = 0f, laneErr = 0f;
            if (ts != null && TwoWayHere(ts))
            {
                Vector3 pr = Vector3.Cross(Vector3.up, path.GetTangent(nearestIdx)).normalized;
                float err = laneErr = lineOffset + avoidBias - Vector3.Dot(transform.position - path.GetPoint(nearestIdx), pr);
                float dt = Time.deltaTime;
                laneInt *= 1f - LaneLeak * dt;
                if (Mathf.Abs(err) < LaneIntBandM && speed > 5f) laneInt += err * dt;
                laneInt = Mathf.Clamp(laneInt, -LaneIntMax, LaneIntMax);
                trim = LaneKi * laneInt;
            }
            else
            {
                laneInt = 0f;
                // The error the fast damping below aims the drift by.
                laneErr = lineOffset + avoidBias - Vector3.Dot(transform.position - path.GetPoint(nearestIdx),
                                                               Vector3.Cross(Vector3.up, path.GetTangent(nearestIdx)).normalized);
            }
            target += right * (lineOffset + avoidBias + cutBack);
            DebugAim = target;

            Vector3 local = transform.InverseTransformPoint(target);
            float steerCmd;
            if (ts != null && TwoWayHere(ts) && PurePursuit)
            {
                // PURE PURSUIT: the wheel angle that arcs the car through the
                // aim point, atan(2 wb sin(a) / L), in units of the lock this
                // speed allows. The old law (1.4 x the angle, in units of lock)
                // turned the wheel 1.8-2x that at 60-110 km/h because the lock
                // shrinks with speed: the car arced INSIDE every bend - over the
                // centreline on a left-hander, which the cut-back only patched.
                // Pure pursuit on a steady bend settles ON the line.
                float ld = Mathf.Max(new Vector2(local.x, local.z).magnitude, 1f);
                float alpha = Mathf.Atan2(local.x, Mathf.Max(local.z, 0.5f));
                float wheelDeg = Mathf.Atan(2f * car.wheelbase * Mathf.Sin(alpha) / ld) * Mathf.Rad2Deg;
                steerCmd = PursuitGain * wheelDeg / Mathf.Max(car.CurrentMaxSteerDeg, 1f) + trim;
            }
            else steerCmd = Mathf.Atan2(local.x, Mathf.Max(local.z, 0.5f)) * 1.4f + trim;
            // LANE DISCIPLINE on a two-way road: damp the drift across it. The
            // point-chase alone let a car weave +-1 m round its line for
            // seconds after a knock (Mount Mitchell: +0.8, -0.6, +1.6 m in two
            // seconds with the line held at +1.1) - in a 3 m lane, across the
            // centre line into an oncoming Camry. Off on closed circuits,
            // whose racing line this would change - except FAST (2026-10-07):
            // on the limit, city routes saw racers drift two metres off their
            // line at 150-170 km/h on a gentle bend, onto the median (Uptown
            // Loop: three spins a race). Damping the drift and the yaw does not
            // move the line; it holds the car on it.
            bool twoWayRoad = ts != null && TwoWayHere(ts);
            if ((twoWayRoad && speed > 5f) || speed > FastDampMps)
            {
                var rb = car.Body;
                if (rb != null)
                {
                    Vector3 pr = Vector3.Cross(Vector3.up, path.GetTangent(nearestIdx)).normalized;
                    float vLat = Vector3.Dot(rb.linearVelocity, pr);
                    // Damped toward the drift the mark ASKS for, not toward none:
                    // against all drift it fought the car's own passes, and the
                    // autopilot crossed a lane at 0.5 m/s into the Transit it
                    // was going round (Mount Mitchell).
                    // Toward the centreline with something coming (the
                    // leftLimit is live): no faster than LeftDriftOncomingMps.
                    // At the full 3 m/s a racer moving over for a pass under
                    // hard braking overshot its mark by a metre, over the
                    // line into an oncoming Land Rover (Gillespie Gap, heavy).
                    float leftCap = float.IsNegativeInfinity(DebugLeftLimit) ? LaneMaxDriftMps : LeftDriftOncomingMps;
                    float vWant = Mathf.Clamp(laneErr * LaneCloseRate, -leftCap, LaneMaxDriftMps);
                    steerCmd -= LaneDamp * (vLat - vWant) / speed;
                    // YAW DAMPING: turning faster or slower than the road
                    // does is steered against. The point-chase fixes WHERE
                    // the car is, not which way it is rotating, so a loose car
                    // (Charger, Blue Ridge, 110 km/h on a straight) sawed the
                    // wheel +-0.8 into a 17 deg tank-slapper, off the verge
                    // and back across its lane into traffic.
                    int ahead = Mathf.Max(1, Mathf.RoundToInt(8f / path.spacing));
                    float roadYaw = Vector3.SignedAngle(path.GetTangent(nearestIdx), path.GetTangent(nearestIdx + ahead), Vector3.up)
                                    * Mathf.Deg2Rad / (ahead * path.spacing) * speed;
                    steerCmd -= YawDamp * (rb.angularVelocity.y - roadYaw);
                }
            }
            return Mathf.Clamp(steerCmd, -1f, 1f);
        }

        // ---- proximity (P2) ----
        /// <summary>How far up the road the AI looks for a car to avoid. Beyond
        /// this it is not closing on anyone, it is just racing.</summary>
        const float AvoidLookM = 14f;
        /// <summary>Lateral half-window. Wider than the cars are (1.72 m) so the
        /// AI starts easing over before the panels actually line up.</summary>
        const float AvoidWidthM = 2.6f;
        /// <summary>Metres of lane the AI will give up. Deliberately under half
        /// the 12 m road: this is "don't drive through the player", not an
        /// overtaking line, and a bigger number walks the AI into the barrier.
        /// </summary>
        const float AvoidMaxM = 2.4f;
        const float AvoidSlew = 4.0f;      // metres/s of give-way movement
        /// <summary>...and round TRAFFIC, which is met at a closing speed a
        /// racer is not: a 5 m move at 4 m/s takes 30 m at 25 m/s closing.</summary>
        const float TrafficSlew = 6.5f;
        /// <summary>Centre-to-centre gap wanted beside a traffic car: two
        /// half-widths and a little air. What the racer loop and the oncoming
        /// keep-away still use; a PASS is planned round the widths that are
        /// actually there (<see cref="PassAir"/>).</summary>
        const float TrafficClearM = 2.4f;
        /// <summary>
        /// PASSING IN TRAFFIC (owner, 2026-09-30: "AI really struggles to pass
        /// when there is heavy traffic (partially because they refuse to drive
        /// around the right side of the car using the shoulder)"). The pass
        /// lines were a fixed 2.9 m either side of the car being passed and
        /// had to keep the racer's centre 1.15 m inside the tarmac: on a 10.5 m
        /// circuit that refused the right-hand side with 2.5 m of tarmac beside
        /// the traffic car, and on a 6.4 m mountain road it refused the room a
        /// car pulled onto the verge had just made. Now: this car's half-width,
        /// the other's, and this much air between the two sides - more the
        /// faster it goes by.
        /// </summary>
        const float PassAirMinM = 0.3f, PassAirPerMps = 0.012f, PassAirMaxM = 0.8f;
        /// <summary>Closing speed (m/s) a pass may be made at with
        /// PassRoomTightM between the sides, rising to PassCloseMaxMps with
        /// PassRoomEasyM (see UpdateAvoidance).</summary>
        const float PassCloseMinMps = 12f, PassCloseMaxMps = 30f, PassRoomTightM = 0.4f, PassRoomEasyM = 1.6f;
        static float PassAir(float closing) =>
            Mathf.Clamp(PassAirMinM + PassAirPerMps * Mathf.Max(closing, 0f), PassAirMinM, PassAirMaxM);
        /// <summary>A car counts as in this one's corridor when their sides are
        /// nearer than this - the pass air and the lane-holding error both
        /// (0.35 let a racer back on its line from a pass run on at 115 km/h
        /// into a Crown Vic pulled onto the verge 0.27 m clear of that line,
        /// having not seen it as in the way at all: Blue Ridge, rush hour).</summary>
        const float CorridorAirM = 0.7f;
        /// <summary>Out past a pass line already (coming back from the last
        /// car, or out in the other lane), a racer holds where it is rather
        /// than swinging back onto the line beside the car being passed - by
        /// at most this much further out than the line. The swing back at
        /// 118 km/h overshot the line by 0.6 m into the car's rear quarter.</summary>
        const float PassHoldOutM = 0.8f;
        /// <summary>Tarmac left between this car's side and the edge of the
        /// road on an ordinary line.</summary>
        const float EdgeAirM = 0.15f;
        /// <summary>How far past the tarmac edge a pass on the RIGHT may put
        /// this car's outer side: onto the paved verge strip, a little short
        /// of its edge (TrafficSystem.VergeUseM is the traffic's own figure).
        /// Never further: past it is grass, a ditch, or a guard wall.</summary>
        const float VergeSideM = 0.8f;
        /// <summary>The SOLID layer (walls, rock faces, trunks, tunnel tubes)
        /// the shoulder is checked against before a pass goes onto it.</summary>
        const int SolidMask = 1 << 9;
        /// <summary>ALONGSIDE (UpdateAvoidance): a car further back than
        /// AlongsideLevelM and nearer this one's line than AlongsideInLineM (two
        /// cars side by side stand a body width apart, 1.7-1.9 m) is behind it
        /// in line, following, and is no reason to hold a line or brake.</summary>
        const float AlongsideLevelM = 1f, AlongsideInLineM = 1.4f;
        /// <summary>Under this speed the throttle is not eased for a slide:
        /// a crawl's slip angle is noise (see the steering loop).</summary>
        const float SlideEaseMinMps = 4f;
        /// <summary>How fast the stuck and crawl clocks run while the car is
        /// waiting on traffic it cannot pass (UpdateRecovery): a fifth, so a
        /// wait of up to 20 s is the car's own.</summary>
        const float WaitingClockRate = 0.2f;
        /// <summary>How long a give-way counts as waiting after its last tick
        /// (the recovery's clocks), and the speed under which a car does not
        /// brake to drop in behind a car alongside - it is not going anywhere
        /// to drop back from.</summary>
        const float WaitHoldSeconds = 1f, DropBehindMinMps = 3f;
        float waitHold;
        /// <summary>How close to the tarmac edge a pass may take the car's
        /// centre: a half-width and a little shoulder.</summary>
        const float EdgeMarginM = 1.15f;
        /// <summary>The nearest any steering target may put the car's centre to
        /// the tarmac edge: a half-width and a little.</summary>
        const float TarmacKeepM = 1.0f;
        /// <summary>Metres behind a traffic car a racer that cannot pass holds
        /// station at, plus this many seconds of its own speed.</summary>
        const float FollowGapM = 7f, FollowTimeS = 0.45f;
        /// <summary>The deceleration a full brake input gives, about - for
        /// turning a stopping distance into a pedal.</summary>
        const float BrakeDecel = 8.5f;
        /// <summary>...on the road ahead: a wet one stops on the same smaller
        /// circle it corners on (CarController.SurfaceGripAhead).</summary>
        float BrakeDecelNow => BrakeDecel * (car != null ? car.SurfaceGripAhead : Seasons.RoadGripMult);
        /// <summary>The share of it a stop behind traffic is planned on.</summary>
        const float PlanBrakeShare = 0.65f;
        /// <summary>...and the share a FOLLOW is braked on: from 0.65 the racer
        /// began braking for a slow car up the road half again as far out as it
        /// needed to, with the line round it not yet clear - and most of the
        /// time it then was (owner, 2026-11-02: "slow down during a race for
        /// no apparent reason"; "follow" while not yet held up behind the car
        /// was the most give in every race measured).</summary>
        const float FollowBrakeShare = 0.8f;
        /// <summary>How far up the road oncoming traffic keeps a racer in its
        /// own lane, and how near the centreline its centre may come then (a
        /// half-width and a little).</summary>
        const float OncomingGuardM = 130f, OwnLaneInnerM = 1.0f;
        /// <summary>For the race harness: the line, the give-way offset and
        /// the limit on it this tick (-infinity when nothing is coming).</summary>
        /// <summary>For the race harness (cityai 11-25): the point the steering chased this tick.</summary>
        public Vector3 DebugAim { get; private set; }
        public float DebugLine => lineOffset;
        public float DebugBias => avoidBias;
        public float DebugLeftLimit { get; private set; } = float.NegativeInfinity;
        /// <summary>This tick's give-way: the throttle lift and the brake
        /// UpdateAvoidance asked for (the race play check's trail).</summary>
        public float DebugLift { get; private set; }
        public float DebugTrafficBrake { get; private set; }
        /// <summary>Which rule asked for the most of this tick's give (null
        /// when nothing did): racer, pass-late, pass-lift, pass-close, follow,
        /// in-way, alongside, abort.</summary>
        public string DebugGiveWhy { get; private set; }

        /// <summary>Steer against sideways drift across the road (per unit of
        /// drift angle), on two-way roads.</summary>
        const float LaneDamp = 2.2f;
        /// <summary>The drift across the road asked for per metre off the
        /// mark, and its most.</summary>
        const float LaneCloseRate = 1.2f, LaneMaxDriftMps = 3f;
        /// <summary>Leftward drift and mark slew (m/s) while oncoming traffic
        /// holds the car to its own lane (see SteerToLine, UpdateAvoidance).</summary>
        const float LeftDriftOncomingMps = 1.5f, LeftSlewOncomingMps = 2.0f;
        /// <summary>Steer per rad/s of yaw the road does not ask for.</summary>
        const float YawDamp = 0.8f;
        /// <summary>Lane-error integral: steer per metre-second of error, its
        /// leak per second, its cap (0.1 x 3.5 = 0.35 of lock, more than the
        /// worst alignment fault), and the error band it grows in.</summary>
        const float LaneKi = 0.1f, LaneLeak = 0.15f, LaneIntMax = 3.5f, LaneIntBandM = 1.5f;
        float laneInt;

        /// <summary>Two-way roads steer by pure pursuit (SteerToLine), a touch
        /// over geometric for the tyres' own slip.</summary>
        const bool PurePursuit = true;
        const float PursuitGain = 1.15f;

        /// <summary>The most the steering point moves out on a left-hander.</summary>
        const float MaxCutBackM = 2.5f;
        /// <summary>The steering point is no further up the road than this
        /// many radii of the tightest bend it spans, nor nearer than
        /// LookMinM (SteerToLine).</summary>
        const float LookPerRadius = 1.0f, LookMinM = 5f;
        /// <summary>Over this speed the lane and yaw damping hold the car on
        /// its line on every road, not only a two-way one.</summary>
        const float FastDampMps = 25f;

        /// <summary>Is an ONCOMING traffic car within <paramref name="reach"/>
        /// metres up the road - or within OncomingGuardS seconds of closing,
        /// if that is further?</summary>
        bool OncomingAhead(TrafficSystem ts, float reach)
        {
            var bodies = ts.Obstacles;
            float mine = Mathf.Max(car.forwardSpeed, 0f);
            // UP THE ROAD, not up the car's nose (2026-10-07; owner: "I
            // watched all four cars get stuck behind a slow NPC traffic car",
            // a mountain two-lane with the oncoming lane empty). This was a
            // slab - every oncoming-stream car anywhere in front of the car's
            // nose and within the reach, however far to the side: on a
            // winding stage that is a car on the leg below a switchback, or
            // across a valley, nearly always, and the field held its lane
            // behind a slow car for minutes. Measured along the road (the
            // traffic's own path metres), the guard sees exactly the cars that
            // can meet a pass.
            bool alongRoad = ts.ObstacleS.Count == bodies.Count && path != null && path.Count > 1;
            float myS = 0f, total = 0f;
            if (alongRoad)
            {
                myS = nearestIdx * path.spacing + Vector3.Dot(transform.position - path.GetPoint(nearestIdx), path.GetTangent(nearestIdx));
                total = path.TotalLength;
            }
            for (int i = 0; i < bodies.Count; i++)
            {
                var rb = bodies[i];
                if (rb == null || rb.useGravity) continue;               // a wreck is not coming
                float theirs = -Vector3.Dot(rb.linearVelocity, transform.forward);
                // A car of the ONCOMING stream counts stopped: a queue in the
                // other lane is a lane that is not free, and it moves off
                // again (Gillespie, rush hour: a pass began beside a queued
                // Transit, the queue moved, 16 m/s head-on; another racer
                // out passing met a stopped Camry at 39 m/s).
                bool otherStream = i < ts.ObstacleDir.Count && ts.ObstacleDir[i] < 0;
                if (theirs < 1f && !otherStream) continue;
                // Coming down the ROAD at us: its whole speed (round a bend it
                // is not pointed at our nose, and still closes at all of it).
                theirs = otherStream ? new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude : Mathf.Max(theirs, 0f);
                float ahead;
                if (alongRoad)
                {
                    ahead = AheadOnRoad(ts, i, myS);
                    if (ahead > 1e5f) continue;
                    if (!path.HasEnds)
                    {
                        if (ahead > total * 0.5f) ahead -= total;
                        else if (ahead < -total * 0.5f) ahead += total;
                    }
                }
                else ahead = transform.InverseTransformPoint(rb.position).z;
                // A STOPPED one only matters as far up as a pass runs: it is
                // not coming, it is where it is (and the pass lines meet it
                // there, Clear's +25 m included). Held to the whole guard, a
                // car stopped 120 m up the other lane kept a racer behind a
                // wreck in its own (owner, 2026-11-02: "they just park and
                // wait to teleport").
                // Only for a racer itself nearly stopped (stood behind a wreck,
                // or a car stopped across its lane): pulling out at speed
                // toward a car standing in the other lane, it had to swerve
                // back across at speed (Blowing Rock: off the road at 47 m/s).
                float guard = otherStream && theirs < 1f && mine < OncomingStoppedMineMps
                    ? Mathf.Max(OncomingStoppedM, mine * OncomingStoppedS)
                    : Mathf.Max(reach, (mine + theirs) * OncomingGuardS);
                if (ahead > -3f && ahead < guard) return true;
            }
            return false;
        }

        /// <summary>A traffic car this far (or more) off where the road says
        /// it is, ahead or behind, is on another leg of it (the far side of a
        /// switchback): not in this car's way, however near in a straight
        /// line. Plus this share of the road distance, for a bend's chord.</summary>
        const float OtherLegM = 25f, OtherLegShare = 0.25f;
        /// <summary>Seconds of closing an oncoming car must be away before a
        /// racer may be over its own lane's inner edge.</summary>
        const float OncomingGuardS = 5f;
        /// <summary>Air (m) between the sides when meeting an oncoming car in
        /// this car's corridor.</summary>
        const float OncomingMeetAirM = 1.1f;
        /// <summary>An oncoming car this many seconds from meeting is NEAR,
        /// and the racer's centre is held this far right of the line (m).</summary>
        const float OncomingNearS = 2.5f, OncomingNearInnerM = 1.5f;

        /// <summary>A moving car of the oncoming stream that meets this one
        /// within <paramref name="seconds"/>, measured along the road.</summary>
        bool OncomingNear(TrafficSystem ts, float seconds)
        {
            var bodies = ts.Obstacles;
            if (ts.ObstacleS.Count != bodies.Count || path == null) return false;
            float mine = Mathf.Max(car.forwardSpeed, 0f);
            float myS = nearestIdx * path.spacing + Vector3.Dot(transform.position - path.GetPoint(nearestIdx), path.GetTangent(nearestIdx));
            float total = path.TotalLength;
            for (int i = 0; i < bodies.Count; i++)
            {
                var rb = bodies[i];
                if (rb == null || rb.useGravity || i >= ts.ObstacleDir.Count || ts.ObstacleDir[i] >= 0) continue;
                float theirs = new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude;
                if (theirs < 1f) continue;
                float ahead = AheadOnRoad(ts, i, myS);
                if (!path.HasEnds) { if (ahead > total * 0.5f) ahead -= total; else if (ahead < -total * 0.5f) ahead += total; }
                if (ahead > -3f && ahead < (mine + theirs) * seconds) return true;
            }
            return false;
        }
        /// <summary>...and for an oncoming-stream car standing still: this far
        /// (m), or this many seconds of this car's speed.</summary>
        const float OncomingStoppedM = 40f, OncomingStoppedS = 3f, OncomingStoppedMineMps = 8f;

        // ---- serious crashes (2026-09-26) ----
        /// <summary>
        /// "One serious crash can take a car out of racing condition." A
        /// single hard hit at this closing speed into what the car hit (m/s,
        /// the normal component: 61 km/h square into a wall or a car), or this
        /// much damage over the race, and an AI car RETIRES: it coasts to the
        /// side, drops to the back of the order as DNF, and is never respawned.
        /// </summary>
        public const float RetireHitMps = 17f;
        public const float RetireDamage = 95f;
        /// <summary>Out of the race (RaceManager.RetireCar).</summary>
        public bool Retired { get; private set; }

        /// <summary>
        /// How much more it takes to retire this car now. The owner, 2026-09-27:
        /// "Maybe 50% of races a racer gets damaged to the point of exiting ...
        /// It can happen early, but there is more tension if it happens later.
        /// Either way, all three opponents getting knocked out in the first half
        /// mile is extremely disappointing." So a car shrugs off more in the
        /// opening part of a race (x1.35 until 15% of the distance, back to x1
        /// by 60%), and every rival already out makes the rest harder to lose
        /// (x1.3 each): one retirement is drama, three are a farce.
        /// </summary>
        float RetireToughness()
        {
            var rm = RaceManager.Instance;
            if (rm == null) return 1f;
            float early = Mathf.Lerp(RetireEarlyGrace, 1f, Mathf.InverseLerp(0.15f, 0.6f, rm.RaceFraction(car)));
            return early * (1f + RetireEachOut * rm.RetiredCount);
        }
        const float RetireEarlyGrace = 1.35f, RetireEachOut = 0.3f;
        /// <summary>The worst hit already judged (see the retire check).</summary>
        float judgedHit;

        // ---- driver error (2026-09-27) ----
        /// <summary>
        /// "Maybe 50% of races a racer gets damaged to the point of exiting" -
        /// once the field stopped running into oncoming traffic, it stopped
        /// crashing at all (0 retirements in six full races). RaceManager rolls
        /// once per race and hands one rival a point in it (later more likely);
        /// from there, at the next real corner, it carries too much speed in
        /// and turns too little for a few seconds. A solid hit in that window
        /// and it is out; if it gets away with it (open run-off), it tries
        /// again a little further on, three times at most.
        /// </summary>
        public void PlanMistake(float atFraction) { mistakeAt = atFraction; mistakeTries = 0; }
        public bool MakingMistake => Time.time < mistakeUntil;
        /// <summary>In its planned mistake or within 3 s of it: a retirement here is the race's own incident
        /// (RaceManager's log line says so, to tell it from a car that left the road on its own).</summary>
        public bool MistakeRecent => mistakeUntil > 0f && Time.time < mistakeUntil + 3f;
        float mistakeAt = -1f, mistakeUntil = -1f, mistakeDamage0;
        int mistakeTries;
        // Near-straight on: the cars hold far more than the AI's own corner
        // estimate, and at 35% steering 14 of 14 forced mistakes still made
        // the corner. A race-ending error is the car that goes straight on.
        const float MistakeSeconds = 3.5f, MistakeSteer = 0.1f;
        /// <summary>A corner worth overcooking: one this car must shed this
        /// much speed (m/s) for - a real braking point, missed.</summary>
        const float MistakeMinShedMps = 5f;
        /// <summary>Damage taken in the window that ends the race: one hard hit
        /// at about 7 m/s (RetireCar), which in a corner is the barrier.</summary>
        const float MistakeRetireDamage = 11f;
        /// <summary>Metres past the tarmac edge that is OFF the road: the kerb
        /// strip, the shoulder and a car's width.</summary>
        const float MistakeOffRoadM = 3f;

        /// <summary>Run the planned mistake: start it at the first real corner
        /// past its point in the race, and retire the car if it ends in a hit.
        /// True while the car is making it.</summary>
        bool UpdateMistake(float speed, float cornerSafeSpeed, float cornerAtM)
        {
            var rm = RaceManager.Instance;
            if (rm == null || responder == null) return false;
            if (MakingMistake || Time.time < mistakeUntil + 1f)
            {
                // The window and a second after it: a car that slid wide hits
                // the wall a moment after the steering came back.
                // Or OFF THE ROAD at speed: past the shoulder, still doing over
                // 54 km/h. A stage's run-off is graded to be recoverable, so a
                // mistake there hit nothing (17 of 17 on Gillespie Gap and NC
                // 226A) - and a car that leaves a mountain road at that speed
                // is out of the race whether it hits a tree or not.
                Vector3 rr = Vector3.Cross(Vector3.up, path.GetTangent(nearestIdx)).normalized;
                float offLat = Mathf.Abs(Vector3.Dot(transform.position - path.GetPoint(nearestIdx), rr));
                bool offRoad = offLat > RoadHalfHere() + MistakeOffRoadM && speed > 15f;
                if ((responder.DamageScore - mistakeDamage0 >= MistakeRetireDamage || offRoad) && !Retired)
                {
                    mistakeAt = -1f;
                    rm.RetireCar(car);
                    return false;
                }
                return MakingMistake;
            }
            if (mistakeAt < 0f || rm.RaceFraction(car) < mistakeAt) return false;
            // never into a city junction's 90-degree corner (a routed road's junction zone): that is a wall
            if (InJunctionZone) return false;
            // ...nor a missed braking point FOR one (cityai 11-25: the 180SX's planned mistake began 200 m short of
            // CltC7's N Tryon / W T Harris turn and arrived at 158 km/h on full throttle; the race retired it there)
            if (RacingTurns.On && path.Routed && path.junction[path.Wrap(nearestIdx + Mathf.RoundToInt(cornerAtM / Mathf.Max(path.spacing, 0.1f)))]) return false;
            if (speed - cornerSafeSpeed < MistakeMinShedMps || speed < 15f) return false;
            // Until the car is AT the corner and a little past: from the start of a
            // 200 m braking zone at 140 km/h, 3.5 s ran out before the bend
            // (6 of 6 on NC 226A made it).
            mistakeUntil = Time.time + Mathf.Clamp(cornerAtM / Mathf.Max(speed, 1f) + 2f, MistakeSeconds, 7f);
            mistakeDamage0 = responder.DamageScore;
            mistakeTries++;
            mistakeAt = mistakeTries >= 3 ? -1f : Mathf.Min(0.97f, rm.RaceFraction(car) + 0.06f);
            return true;
        }

        /// <summary>
        /// The line this car races on, metres right of the centreline. On a
        /// closed road, its grid offset. On a road with ONCOMING traffic, its
        /// own lane - the middle of the race direction's lanes, spread a little
        /// by the grid offset - and the other lane only to pass: the grid's
        /// offsets were measured from the centreline, which put two of the
        /// three rivals on the wrong side of it, and on Gillespie Gap the one at
        /// -0.8 m met an oncoming Volvo head-on at 33 m/s eighteen seconds in.
        /// </summary>
        /// <summary>
        /// A car on ANOTHER FLOOR of a parking deck (a deck run's path has
        /// checkpoints, TrackPath.gates): the levels of a helix stand over each
        /// other, so the car a floor below or above is "dead ahead in my lane"
        /// to every plan-view test here - and two racers a level apart on the
        /// way down each braked for the other, to a standstill, for good.
        /// Only on a deck: on a road a car 30 m up a grade is really ahead.
        /// </summary>
        bool OtherFloor(Vector3 local) => path != null && path.gates != null && Mathf.Abs(local.y) > OtherFloorM;
        const float OtherFloorM = 2.2f;
        bool OnDeck => path != null && path.gates != null;
        /// <summary>A deck aisle's own lane, either side of this car's centre,
        /// and what counts as stopped at deck speed (the roof loop is taken at
        /// a walk).</summary>
        const float DeckLaneM = 1.6f, DeckStoppedMps = 1f;

        float LineOffset()
        {
            var ts = TrafficSystem.Instance;
            if (path != null && path.Routed)
            {
                // a routed road: per waypoint. One-way: the grid's offset as on the fixed line, clamped to the
                // pavement; two-way: its own side (keep right, as the race traffic's lanes). Nothing in a junction.
                int i = path.Wrap(nearestIdx);
                float fade = path.junction[i] ? 0f : 1f;
                if (path.oneWayAt[i])
                    return Mathf.Clamp(lateralOffset * fade, -path.halfL[i] + 1.6f, path.halfR[i] - 1.6f);
                return path.ownLaneOff[i] + (Mathf.Clamp(lateralOffset * 0.3f, -0.5f, 0.5f) + openLine) * fade;
            }
            if (ts == null || !ts.TwoWay) return lateralOffset;
            return ts.RaceLanesCentre + path.OwnShift(nearestIdx) + Mathf.Clamp(lateralOffset * 0.3f, -0.5f, 0.5f) + openLine;
        }
        float lineOffset;

        /// <summary>
        /// THE OPEN LINE (2026-10-07; owner: "the first/last turn of Chimney
        /// Rock, AI basically just stops instead of taking the hairpin"). A
        /// right-hand hairpin in the right-hand lane is a 6 m radius on
        /// Chimney Rock's 7.5 m bend, and every car turns at most ~0.92 rad/s
        /// (AIGrip.YawRateMax): 20 km/h, on full lock, crawling. With nothing
        /// coming up the road (the same 130 m / 5 s guard a pass needs), the
        /// racer takes it from the OTHER lane - the radius of the whole road -
        /// and comes back to its own on the way out. Metres moved, slewed.
        /// </summary>
        float openLine;
        const float OpenLookM = 50f, OpenMaxRadiusM = 25f, OpenFullRadiusM = 12f, OpenSlewMps = 2.5f;
        /// <summary>THE BETTER LINE (PSX_AI_PASS_ONCOMING, owner 2026-11-17): with nothing coming, a right-hander
        /// under OpenWideRadiusM is taken from the other lane (all of it under OpenWideFullM), and a left-hander's
        /// apex (within OpenApexM ahead) is clipped from it; the right lane again on the way out.</summary>
        const float OpenWideRadiusM = 60f, OpenWideFullM = 25f, OpenApexM = 25f;
        /// <summary>For the harness: seconds this car's line has been in the other lane for the better line.</summary>
        public float OpenLineSeconds { get; private set; }
        void UpdateOpenLine(float dt)
        {
            float want = 0f;
            var ts = TrafficSystem.Instance;
            var curv = path.curvatures;
            if (ts != null && TwoWayHere(ts) && curv != null && curv.Length == path.Count && !OncomingAhead(ts, OncomingGuardM))
            {
                int n = Mathf.CeilToInt(OpenLookM / path.spacing);
                float kMax = 0f; int at = 0;
                for (int j = 0; j <= n; j++)
                {
                    float k = curv[path.Wrap(nearestIdx + j)];
                    if (k > kMax) { kMax = k; at = nearestIdx + j; }
                }
                bool rightHand = Vector3.SignedAngle(path.GetTangent(at - 2), path.GetTangent(at + 2), Vector3.up) > 0f;
                // the wide better line only with NO traffic on the road (a sanctioned race, a stage): in street races
                // the hairpin rule as before (C1 at MEDIUM, 11-17: 790 s of better line, 314 s over the centreline,
                // a stay of 30 s, 3 near misses - not "prefer the right lane")
                if (!PassOncoming || ts.Level != TrafficLevels.None)
                {
                    if (kMax > 1f / OpenMaxRadiusM && rightHand)
                        want = -2f * LaneCentreHere(ts) * Mathf.InverseLerp(1f / OpenMaxRadiusM, 1f / OpenFullRadiusM, kMax);
                }
                else if (kMax > 1f / OpenWideRadiusM)
                {
                    float share = Mathf.InverseLerp(1f / OpenWideRadiusM, 1f / OpenWideFullM, kMax);
                    // a right-hander from the other lane the whole way round; a left-hander only at its apex
                    if (rightHand || (at - nearestIdx) * path.spacing <= OpenApexM)
                        want = -2f * LaneCentreHere(ts) * share;
                }
            }
            openLine = Mathf.MoveTowards(openLine, want, OpenSlewMps * dt);
            if (Mathf.Abs(openLine) > 0.5f) OpenLineSeconds += dt;
        }
        /// <summary>Where a recovery should put this car across the road: its
        /// own lane on a two-way road, the centreline otherwise.</summary>
        public float RecoveryLateral
        {
            get
            {
                var ts = TrafficSystem.Instance;
                return ts != null && TwoWayHere(ts) ? LineOffset() : 0f;
            }
        }

        /// <summary>Retire the car: coast to a stop and stay there.</summary>
        public void Retire()
        {
            Retired = true;
            ShutDown();
        }

        // ---- recovery (P2) ----
        /// <summary>Stuck in clear air — probably facing a kerb or in the scenery.
        /// The long timer is deliberate: a car crawling out of a hairpin is not
        /// stuck, and teleporting it would look worse than the crawl.</summary>
        const float StuckSeconds = 4f;
        /// <summary>Stuck WHILE grinding a barrier. A pinned car never recovers on
        /// its own — the wall takes the speed as fast as the engine makes it — so
        /// waiting the full four seconds just leaves a car parked on the racing
        /// line for four seconds.</summary>
        const float PinnedSeconds = 1.5f;
        /// <summary>A car whose up axis points less skyward than this is on
        /// its side or its roof (UpdateRecovery).</summary>
        const float FlippedUpY = 0.3f;
        /// <summary>Facing back down the road. Respawn rather than let the AI
        /// drive a lap the wrong way: the steering chases a lookahead point, so a
        /// car spun past 90 degrees can chase it around in a circle forever.</summary>
        const float WrongWaySeconds = 2f;
        const float WrongWayDot = -0.3f;
        /// <summary>Road a racer must make in CrawlSeconds or be recovered.</summary>
        const float CrawlMinM = 12f, CrawlSeconds = 8f;
        /// <summary>Which clock ran out last time: stuck, pinned, wrong way, crawling.</summary>
        public string LastRecoveryWhy { get; private set; } = "";
        int crawlIdx;
        float crawlTimer;
        const float WrongWayMinSpeed = 3f;

        // ---- top speed (sense of speed) ----
        /// <summary>The AI's own straight-line ceiling: 68 m/s scaled by skill,
        /// 54-71 m/s (196-257 km/h) across the skill range.</summary>
        const float SkillTopSpeedMps = 68f;
        /// <summary>
        /// And never more than this much over the PLAYER'S car. The field is
        /// drawn from a price band up to 1.65x the player's car, so a 204 km/h
        /// Miata could line up against an S15 the AI would run to 245 on the
        /// straight — and a car that walks past you on a straight is the one
        /// thing that kills the sense of speed stone dead (NWR's MW review
        /// names exactly that failure). 5% over lets a faster car still get a
        /// pass done off a bad shift without ever simply driving away.
        /// </summary>
        public const float PlayerVmaxMargin = 1.05f;

        /// <summary>Straight-line target ceiling for a skill against the
        /// player's spec top speed (m/s); no player cap when that is unknown.</summary>
        public static float TargetSpeedCap(float skill, float playerVmaxMps) =>
            Mathf.Min(SkillTopSpeedMps * skill,
                      playerVmaxMps > 1f ? playerVmaxMps * PlayerVmaxMargin : float.MaxValue);

        /// <summary>
        /// FLAT OUT (airace round 3, 12-25; LAB row RIVALS DRIVE FLAT OUT, PSX_AI_FLATOUT). The owner won the Independence Sprint
        /// in a stock Corvette Z06 with the best rival still 750 m short of the line. 68 m/s x skill is 206 to 225 km/h for a
        /// street field whatever it drives: a rival in HIS OWN car, alone on that road, is 23 s and 1.4 km behind (tools'
        /// own simulation), 1 km on the uptown loop, 0.9 on Tryon, next to nothing on a mountain road. A straight takes no
        /// skill: with this on every rival drives what its car goes, still never more than 5 % over the player's car (a drawn
        /// field no longer has a faster one: LifeRules.VmaxCeilingNow). Skill is seen where there is something to do: the
        /// share of the grip in a bend and of the brakes (LimitShare, BrakeShare), the room it wants to go by a car (StreetCap).
        /// </summary>
        public static float FlatOutCap(float skill, float playerVmaxMps, float ownVmaxMps) =>
            ownVmaxMps < 1f ? TargetSpeedCap(skill, playerVmaxMps)
            : Mathf.Min(ownVmaxMps, playerVmaxMps > 1f ? playerVmaxMps * PlayerVmaxMargin : float.MaxValue);
        public static bool FlatOutOn = AIRoadGrip.Switch("PSX_AI_FLATOUT", false);
        /// <summary>The race check's stand-in for the owner: flat out whatever the row says, and the rivals do not count on it to
        /// give way.</summary>
        [System.NonSerialized] public bool AsHim;
        bool FlatOut => AsHim || (FlatOutOn && !OldRules);
        /// <summary>
        /// ...AND THE SKILL IN IT. Alone and flat out in the same car the weakest driver was 0.0 s behind the best on Independence
        /// and 0.7 on Tryon (3.6 on Blue Ridge, 6.8 on Little Switzerland): on a straight only the gearbox and the traffic are
        /// left to be good at. A weak driver is slow with the lever, up to 0.35 s off the gas after each change up, and wants
        /// more room to go by a car: 0.8 of the speed over it that the best one dares.
        /// </summary>
        const float SlowShiftS = 0.35f, ShyPass = 0.8f, BoldPass = 1.05f;
        float SkillShare => Mathf.InverseLerp(0.8f, 1.05f, skill);
        float PassNerve => FlatOut && !PassWide ? Mathf.Lerp(ShyPass, BoldPass, SkillShare) : 1f;
        int leverGear; float leverT;
        float Lever(float dt)
        {
            int g = car.currentGear;
            if (FlatOut && g > leverGear && leverGear >= 1) leverT = SlowShiftS * (1f - SkillShare);
            leverGear = g;
            if (leverT <= 0f) return 1f;
            leverT -= dt; return 0f;
        }

        // ---- AT THE LIMIT (2026-10-07) ----
        // Owner: "I notice the AI is very brake happy, timid, scared to take a
        // corner. Even without traffic like parking decks, they rarely push
        // their cars to the limits, never drift or powerslide."
        /// <summary>Share of the car's measured limit (AIGrip) a driver plans
        /// its corners on, across the skill range 0.8 -> 1.05: the field's
        /// spread is kept, but the best of it is on the limit.</summary>
        const float LimitShareLo = 0.88f, LimitShareHi = 1.0f;
        /// <summary>Share of a full ABS stop (AIGrip.BrakeDecel) the braking
        /// profile is planned on, across the same range.</summary>
        const float BrakeShareLo = 0.82f, BrakeShareHi = 0.96f;
        /// <summary>Seconds of travel the braking point is brought forward by:
        /// the pedal and the tyres take a moment to bite.</summary>
        const float ReactS = 0.12f;
        /// <summary>No bend is planned slower than this (a curvature spike
        /// between two waypoints is not a corner to stop for).</summary>
        const float MinCornerMps = 4.5f;
        /// <summary>The longest look up the road for a bend to brake for.</summary>
        const float PlanScanMaxM = 420f;
        /// <summary>...and at 300 km/h (FlatOutOn).</summary>
        const float PlanScanFlatM = 620f;
        /// <summary>Pedals round the target (see FixedUpdate): brake past this
        /// much over it, the trail band under it while a bend ahead sets it,
        /// brake and throttle per m/s of error, and the throttle on the speed.</summary>
        const float BrakeBandMps = 0.3f, TrailBandMps = 1.5f, BrakeGain = 0.35f;
        const float HoldThrottle = 0.4f, ThrottleGain = 0.4f;
        /// <summary>The least brake a car turning at its limit still gets.</summary>
        const float MinTrailBrake = 0.35f;
        /// <summary>Slides: the rear slip a tidy driver keeps the throttle to,
        /// the slip over its tolerance at which the throttle is fully off, and
        /// the body angle past which it is off whatever the driver.</summary>
        const float GripSlideTolRad = 0.3f, SlideFadeRad = 0.3f, MaxBodySlipRad = 0.75f;
        /// <summary>Up to SlideFreeMps a driver slides as it likes; from
        /// SlideTidyMps on, every driver keeps the rear to FastSlideTolRad and
        /// the body to FastBodySlipRad.</summary>
        const float SlideFreeMps = 14f, SlideTidyMps = 32f, FastSlideTolRad = 0.2f, FastBodySlipRad = 0.3f;
        /// <summary>Front slip the throttle tolerates, and over it the slip at
        /// which it is fully off.</summary>
        const float FrontSlipTolRad = 0.2f, FrontSlipFadeRad = 0.2f;
        /// <summary>Ploughing: steer this near full lock with the fronts this
        /// far past their peak gets up to this much brake.</summary>
        const float PloughSteer = 0.9f, PloughSlipRad = 0.24f, PloughBrake = 0.6f;
        /// <summary>With an oncoming car this near up the road, nobody slides
        /// or flicks: a drift on a two-lane road takes the other lane.</summary>
        const float SlideOncomingM = 150f;
        /// <summary>Counter-steer: body slip ignored, and the share of the
        /// rest the front wheels are turned back along the travel.</summary>
        const float CsDeadzoneRad = 0.07f, CsGain = 0.75f;
        /// <summary>Handbrake flick (drifters): speeds, the tightest radius it
        /// is for, how far up the road the bend must turn FlickMinTurnDeg in,
        /// how long the lever is held, and the wait before the next.</summary>
        const float FlickMinMps = 8f, FlickMaxMps = 24f, FlickMaxRadiusM = 30f;
        const float FlickTurnLookM = 30f, FlickMinTurnDeg = 70f, FlickHoldS = 0.2f, FlickCoolS = 3f;
        /// <summary>Rear-driven (FR, MR, RR) drivers at this skill or over may
        /// be drifters, and this share of them is.</summary>
        const float DrifterMinSkill = 0.88f, DrifterOdds = 0.6f;

        /// <summary>This driver: rolled once, from its car's name and skill
        /// (the slot it races from), so a race replays the same.</summary>
        float limitShare = -1f, brakeShare = 0.9f, slideTol = GripSlideTolRad;
        bool drifter;
        float flickHold, flickCool;
        int flickBend = -100000;
        /// <summary>For the harness: the speed planned this tick, the
        /// driver's shares and whether it drifts.</summary>
        public float DebugTarget { get; private set; }
        /// <summary>For the harness (stage3): the slowest bend the planner saw ahead, how far, its curvature, the
        /// bank it counted and its waypoint.</summary>
        public float DebugBendSpeed { get; private set; }
        public float DebugBendAt { get; private set; }
        public float DebugBendK { get; private set; }
        public float DebugBendBank { get; private set; }
        public int DebugBendWp { get; private set; }
        public float LimitShare => limitShare;
        public float BrakeShare => brakeShare;
        public bool Drifter => drifter;

        /// <summary>
        /// TRAFFIC MANNERS: with a traffic car up the road (TrafficCapLookM,
        /// measured along it, either stream), no more than its speed plus
        /// TrafficCapMarginMps. On the limit everywhere, racers came up on a
        /// car stopped in the other lane at 140 km/h, wandered half a metre
        /// across the centreline under the brakes, and hit it (Gillespie Gap,
        /// medium traffic, twice). In traffic a racer is a driver in traffic;
        /// on an empty road (deck runs, NONE) this never binds.
        /// ONLY A CAR IT COULD MEET (owner, 2026-11-02: "how conservative the
        /// AI racers are, especially around traffic... they slow down for no
        /// apparent reason"). This capped the racer for EVERY traffic car in
        /// the 150 m, wherever it was across the road: an oncoming car in its
        /// own lane (the commonest sight on a two-lane road), a car pulled
        /// onto the verge to let it by, a wreck in the ditch - 72 km/h for a
        /// stopped one. Now only for a car with less than PassRoomEasyM of
        /// side room to where this racer IS (not where the oncoming guard is
        /// taking it: two rivals still on the crown clipped slow oncoming cars
        /// when it was judged from their own side) - and the more room, the
        /// more closing it allows
        /// (TrafficCapMarginMps tight, TrafficCapWideMps at the easy room):
        /// the car stopped in the other lane that this was written for still
        /// gets the old cap while the racer is on the centreline.
        /// </summary>
        float TrafficCap()
        {
            var ts = TrafficSystem.Instance;
            if (ts == null || ts.Obstacles.Count == 0 || ts.ObstacleS.Count != ts.Obstacles.Count) return float.PositiveInfinity;
            float myS = nearestIdx * path.spacing + Vector3.Dot(transform.position - path.GetPoint(nearestIdx), path.GetTangent(nearestIdx));
            float total = path.TotalLength, cap = float.PositiveInfinity;
            Vector3 myRight = Vector3.Cross(Vector3.up, path.GetTangent(nearestIdx)).normalized;
            float myLat = Vector3.Dot(transform.position - path.GetPoint(nearestIdx), myRight);
            float myHalf = MyHalfW;
            for (int i = 0; i < ts.Obstacles.Count; i++)
            {
                var rb = ts.Obstacles[i];
                if (rb == null) continue;
                float ahead = AheadOnRoad(ts, i, myS);
                if (!path.HasEnds)
                {
                    if (ahead > total * 0.5f) ahead -= total;
                    else if (ahead < -total * 0.5f) ahead += total;
                }
                if (ahead < -5f || ahead > (FlatOut ? 420f : TrafficCapLookM)) continue;
                float theirs = new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude;
                // at 300 km/h 150 m is short for a standing car: as far as it takes to be down to its speed and the margin
                if (ahead > TrafficCapLookM)
                {
                    float vNow = Mathf.Max(car.forwardSpeed, 0f), over = Mathf.Max(vNow - theirs - CapTight, 0f);
                    if (ahead > over * over / (1.6f * BrakeDecelNow) + vNow * 0.5f + 8f) continue;
                }
                int oi = path.NearestIndex(rb.position, nearestIdx);
                Vector3 r = Vector3.Cross(Vector3.up, path.GetTangent(oi)).normalized;
                float lat = Vector3.Dot(rb.position - path.GetPoint(oi), r);
                float half = i < ts.ObstacleHalfW.Count ? ts.ObstacleHalfW[i] : 1f;
                float room = i < ts.ObstacleDir.Count && ts.ObstacleDir[i] < 0 ? Mathf.Abs(lat - myLat) - half - myHalf : RoomWhenThere(lat, half, myLat, myHalf, ahead, theirs);
                if (room >= PassRoomEasyM) continue;
                float margin = PassNerve * Mathf.Lerp(CapTight, CapWide, Mathf.InverseLerp(PassRoomTightM, PassRoomEasyM, room));
                cap = Mathf.Min(cap, StreetRace ? StreetCap(theirs, margin, ahead, i < ts.ObstacleDir.Count && ts.ObstacleDir[i] < 0) : theirs + margin);
            }
            return cap;
        }
        const float TrafficCapLookM = 150f, TrafficCapMarginMps = 20f, TrafficCapWideMps = 32f;
        /// <summary>
        /// TRAFFIC IN A JUNCTION, SEEN WHERE IT IS (cityai round 2). On a racing turn's arc the rival is off the corner
        /// line the race traffic turns on, so a car turning ahead of it is not "on its road" (AheadOnRoad's lateral gate
        /// on the arc) until they touch: in the editor's tours of CltC7 the Supra and the Skyline knocked turning
        /// traffic at 2-3 m/s in the University City / N Tryon box, and each wreck stood there for the rest of the race,
        /// with every car after it squeezing past (the PC71 tour's junction block). Inside a junction zone every traffic
        /// car in the car's own swept corridor (its heading, 2.4 m either side, out to a stopping distance) caps the
        /// speed to what stops 5 m short of it, plus its own speed along this car's heading.
        /// PSX_AI_JUNCTION_TRAFFIC=0: as before. (LAB row RIVALS WAIT IN JUNCTIONS, with the back-up rule.)
        /// </summary>
        public static bool JunctionTrafficOn = System.Environment.GetEnvironmentVariable("PSX_AI_JUNCTION_TRAFFIC") != "0";
        float junctionCapHeld;
        float JunctionTrafficCap(float speed)
        {
            var ts = TrafficSystem.Instance;
            if (ts == null || ts.Obstacles.Count == 0) return float.PositiveInfinity;
            // (round 3) NO STAND-OFF: held still by it for 3 s, the cap gives way to the pass logic until the car is moving
            // again (C2 seed 0: a van turning across the box waited for the rivals and they for it, 5-10 s, five cars)
            if (speed > 5f) junctionCapHeld = 0f;
            else if (speed < 1f) junctionCapHeld += Time.fixedDeltaTime;
            if (junctionCapHeld > 3f) return float.PositiveInfinity;
            Vector3 fwd = transform.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) return float.PositiveInfinity;
            fwd.Normalize();
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            // the arc ahead turns: look along the heading the car will have (half the turn over the look)
            float look = Mathf.Max(12f, speed * 1.4f + 8f);
            float cap = float.PositiveInfinity;
            float dec = Mathf.Max(4f, BrakeDecelNow * 0.7f);
            var me = car.Body;
            for (int i = 0; i < ts.Obstacles.Count; i++)
            {
                var rb = ts.Obstacles[i];
                if (rb == null || rb == me) continue;
                Vector3 d = rb.position - transform.position; d.y = 0f;
                float f = Vector3.Dot(d, fwd);
                if (f < 1f || f > look) continue;
                // the corridor widens with the turn the car is making (yaw x time to reach it)
                float yaw = me != null ? me.angularVelocity.y : 0f;
                float tReach = f / Mathf.Max(speed, 3f);
                float bend = 0.5f * yaw * tReach * f;
                float l = Vector3.Dot(d, right) - bend;
                float half = i < ts.ObstacleHalfW.Count ? ts.ObstacleHalfW[i] : 1f;
                if (Mathf.Abs(l) > half + MyHalfW + 0.6f) continue;
                Vector3 v = rb.linearVelocity; v.y = 0f;
                float along = Mathf.Max(0f, Vector3.Dot(v, fwd));
                // a car standing (a wreck, a queue) is the pass logic's: held behind it, the field queued 20 s at C1's
                // 44 deg turn behind a knocked taxi (round 2, first try)
                if (v.magnitude < 1.5f) continue;
                float room = Mathf.Max(0f, f - 5f);
                cap = Mathf.Min(cap, along + Mathf.Sqrt(2f * dec * room));
            }
            return cap;
        }
        /// <summary>For the harness: the traffic cap held this car under the
        /// speed it would otherwise have driven this tick.</summary>
        public bool DebugCapBinds { get; private set; }

        void RollPersona()
        {
            uint h = 2166136261u;
            foreach (char ch in gameObject.name) { h ^= ch; h *= 16777619u; }
            h ^= (uint)Mathf.RoundToInt(skill * 1000f); h *= 16777619u;
            if (h == 0u) h = 1u;
            float U() { h ^= h << 13; h ^= h >> 17; h ^= h << 5; return (h & 0xFFFFFFu) / 16777216f; }
            float sk = Mathf.InverseLerp(0.8f, 1.05f, skill);
            limitShare = Mathf.Min(LimitShareHi, Mathf.Lerp(LimitShareLo, LimitShareHi, sk) + (U() - 0.5f) * 0.02f);
            brakeShare = Mathf.Min(BrakeShareHi, Mathf.Lerp(BrakeShareLo, BrakeShareHi, sk) + (U() - 0.5f) * 0.03f);
            // Rear-driven (FR, MR, RR): the throttle can steer it.
            bool rearDriven = car.frontDriveShare < 0.35f;
            float roll = U();
            drifter = rearDriven && skill >= DrifterMinSkill && roll < DrifterOdds;
            slideTol = drifter ? Mathf.Lerp(0.36f, 0.5f, U()) : Mathf.Lerp(0.27f, 0.33f, U());
        }

        /// <summary>
        /// The speed this car may have NOW - a racing driver's speed profile.
        /// Every point up the road gets its corner speed at this driver's share
        /// of the car's limit (AIGrip: grip, and on a hairpin the steering
        /// lock), on the radius THIS car takes it - where it is across the road
        /// now, blending into the line it is aiming for (a right-hander is
        /// tighter in the right-hand lane). Then, from the far end back to the
        /// car, each point may be no faster than the next one plus what this
        /// driver's brakes take off over the gap - with only the brake the
        /// turn there leaves (the friction circle: braking into a hairpin's
        /// entry while already turning is braking on part of the tyre). The
        /// first runs of this braked in a straight line to the apex's speed
        /// as if the entry were straight, and arrived at Chimney Rock's
        /// downhill hairpin at 47 km/h on full lock and ran across the road.
        /// Also: whether a bend AHEAD sets the speed (the braking zone), the
        /// deceleration planned on, and the slowest bend ahead and how far
        /// (the mistake's corner).
        /// </summary>
        float PlanSpeed(float speed, out bool zone, out float planDecel, out float bendSpeed, out float bendAtM)
        {
            float full = AIGrip.BrakeDecel(car, speed);
            // Downhill the brakes have gravity against them; uphill, with them.
            float slope = Mathf.Clamp(transform.forward.y, -0.2f, 0.2f);
            planDecel = Mathf.Max(full * brakeShare + 9.81f * slope, full * 0.4f);
            zone = false; bendSpeed = float.PositiveInfinity; bendAtM = 0f;
            var curv = path.curvatures;
            if (curv == null || curv.Length != path.Count) return float.PositiveInfinity;
            // THE GRIP EACH POINT HAS (AIRoadGrip, STARTSIDE 12-22), over the grip the car reads now: 1 on a dry day
            var wn = Seasons.Now;
            bool patchy = AIRoadGrip.On && car.onRoad && AIRoadGrip.Matters(wn);
            bool decksDiffer = patchy && RoadSurface.BridgeMatters(wn);
            // looked for as far as a stop on the road's slipperiest patch takes
            float scanDecel = planDecel;
            if (patchy)
            {
                float worst = RoadSurface.OfDeck(wn.road, 1f).grip;
                if (decksDiffer) worst = Mathf.Min(worst, RoadSurface.OfDeck(wn.bridge, 1f).grip);
                if (ShowersDriver.Wettest > 0.05f) worst = Mathf.Min(worst, Climate.WetGrip);   // (weatherlayers-1223)
                float fullW = AIGrip.BrakeDecel(car, speed, worst / Mathf.Max(car.SurfaceGripAhead, 0.05f));
                scanDecel = Mathf.Min(planDecel, Mathf.Max(fullW * brakeShare + 9.81f * slope, fullW * 0.4f));
            }
            var facts = EdgeHere ? FactsOf(path) : null;   // (AIDriver.Street.cs)
            float scan = Mathf.Min(speed * speed / (2f * scanDecel) * (facts != null ? EdgeScan(speed) : 1f) + speed + 25f, FlatOut ? PlanScanFlatM : PlanScanMaxM);
            int n = Mathf.CeilToInt(scan / path.spacing);
            n = path.HasEnds ? Mathf.Min(n, path.Count - 1 - nearestIdx) : Mathf.Min(n, path.Count / 3);
            if (n < 1) return float.PositiveInfinity;
            if (vcBuf.Length < n + 1) { vcBuf = new float[n + 16]; kBuf = new float[n + 16]; decBuf = new float[n + 16]; gripBuf = new float[n + 16]; }
            Vector3 t0 = path.GetTangent(nearestIdx);
            int yawWin = Mathf.Max(1, Mathf.RoundToInt(YawWindowM / path.spacing));
            // The turn-rate ceiling is a steady circle's (AIGrip.YawRateMax),
            // and binds on a lane - a two-way road's hairpin. On a free line
            // the car straightens a tight corner: deck runs went round theirs
            // at 1.5-2x it, clean, and held to it they crawled.
            var tsYaw = TrafficSystem.Instance;
            float yawShare = limitShare * (tsYaw != null && TwoWayHere(tsYaw) ? 1f : FreeLineYawMult);
            yawShareNow = yawShare;
            float along0 = Vector3.Dot(transform.position - path.GetPoint(nearestIdx), t0);
            float latNow = Vector3.Dot(transform.position - path.GetPoint(nearestIdx), Vector3.Cross(Vector3.up, t0).normalized);
            float latAim = lineOffset + avoidBias;
            for (int j = 0; j <= n; j++)
            {
                int wi = path.Wrap(nearestIdx + j);
                float k = facts != null ? Mathf.Max(curv[wi], facts.peak[wi]) : curv[wi];
                float d = j * path.spacing - along0;
                float lat = Mathf.Lerp(latNow, latAim, Mathf.Clamp01(d / LineBlendM));
                if (k > 1f / 400f && Mathf.Abs(lat) > 0.3f)
                {
                    float turn = Vector3.SignedAngle(path.GetTangent(wi - 2), path.GetTangent(wi + 2), Vector3.up);
                    k /= Mathf.Clamp(1f - (turn >= 0f ? 1f : -1f) * k * lat, 0.5f, 1.5f);
                }
                kBuf[j] = k;
                float gripShare = 1f, dec = planDecel;
                if (patchy)
                {
                    gripShare = AIRoadGrip.At(path, wi, wn, decksDiffer, car.SuspensionMask) / Mathf.Max(car.SurfaceGripAhead, 0.05f);
                    float fullHere = AIGrip.BrakeDecel(car, speed, gripShare);
                    dec = Mathf.Max(fullHere * brakeShare + 9.81f * slope, fullHere * 0.4f);
                    // the brake taken off up to here is the brake this patch gives, never more than the plan's first metres
                    if (j == 0) dec = Mathf.Min(dec, planDecel);
                }
                gripBuf[j] = gripShare; decBuf[j] = dec;
                // The turn rate a bend asks for is over the car's length of
                // it, not one waypoint's kink (a deck's aisle corners).
                float kYaw = 0f;
                for (int w = -yawWin; w <= yawWin; w++) kYaw += curv[path.Wrap(wi + w)];
                kYaw = kYaw / (2 * yawWin + 1) * (k / Mathf.Max(curv[wi], 1e-5f));
                // THE BANK under this car's line (TrackPath.bankL/bankR): the
                // cross slope where it will be across the road, + falling
                // toward the inside of the bend. Superelevation leans the car
                // into the turn; a crown's outer lane leans it out.
                float bankIn = 0f;
                if (k >= 1e-4f && BankAware && path.HasBank)
                {
                    float turnB = Vector3.SignedAngle(path.GetTangent(wi - 2), path.GetTangent(wi + 2), Vector3.up);
                    bankIn = -path.CrossSlopeRight(wi, lat) * (turnB >= 0f ? 1f : -1f);
                }
                float vc = k < 1e-4f ? float.PositiveInfinity
                         : Mathf.Min(AIGrip.CornerSpeed(car, k, limitShare * gripShare, 0f, bankIn), AIGrip.YawSpeed(kYaw, yawShare));
                if (PlanAeroCap && k >= 1e-4f) vc = Mathf.Min(vc, CappedCornerSpeed(k, bankIn, gripShare));
                if (facts != null) vc = EdgeCorner(vc, k, facts.brow[wi]);
                if (!float.IsInfinity(vc)) vc = Mathf.Max(vc, MinCornerMps);
                // A CREST is a corner in the vertical: over it at speed the
                // car goes light, and a city route's brow launched racers at
                // 200 km/h into a spin (UptownLoop wp 1122, more than once).
                float ky = -(path.GetPoint(wi + 2).y - 2f * path.GetPoint(wi).y + path.GetPoint(wi - 2).y) / (4f * path.spacing * path.spacing);
                if (ky > 1e-4f) vc = Mathf.Min(vc, Mathf.Max(Mathf.Sqrt(CrestG * 9.81f / ky), MinCornerMps * 3f));
                vcBuf[j] = vc;
                if (vc < bendSpeed) { bendSpeed = vc; bendAtM = Mathf.Max(0f, d); DebugBendK = k; DebugBendBank = bankIn; DebugBendWp = wi; }
            }
            float va = vcBuf[n];
            for (int j = n - 1; j >= 1; j--)
                va = Mathf.Min(vcBuf[j], BrakeBack(va, kBuf[j], path.spacing, decBuf[j], gripBuf[j]));
            float atCar = Mathf.Min(vcBuf[0], BrakeBack(va, kBuf[0], Mathf.Max(0f, path.spacing - along0), decBuf[0], gripBuf[0]));
            zone = atCar < vcBuf[0] - 0.3f;
            // On the braking curve, the speed it must have a moment of travel
            // EARLIER: the pedal and the tyres take that long to bite.
            if (zone && !float.IsInfinity(atCar))
                atCar = Mathf.Sqrt(Mathf.Max(atCar * atCar - 2f * planDecel * speed * ReactS, MinCornerMps * MinCornerMps));
            return atCar;
        }
        float[] vcBuf = new float[0], kBuf = new float[0], decBuf = new float[0], gripBuf = new float[0];
        /// <summary>
        /// (stage3, 2026-11-25) THE PLANNER'S GRIP NO FASTER THAN IT WAS MEASURED. AIGrip's lateral calibration
        /// was taken up to 27 m/s; past it the plan went on adding downforce at v squared, and on Little Switzerland
        /// reversed it planned the 150 m sweeper at wp 1674 for 222 km/h - 2.6 g with the bank - where the cars,
        /// steering for it, ran wide at 215 into the trees (wp 1685); forward it planned wp 368 (56 m, 6 % bank) at
        /// 113 km/h, 1.8 g, and the Supra ran wide off the tarmac into the wall at wp 366. With this on, the plan
        /// counts the downforce of PlanAeroMaxMps at most and the full calibration share, and the bank's credit no
        /// more than PlanBankMax. Every car, the player's autopilot too: the speed the profile allows, not the grip.
        /// One field (PSX_AI_PLANCAP=0 = 77f4abf8).
        /// </summary>
        public static bool PlanAeroCap = System.Environment.GetEnvironmentVariable("PSX_AI_PLANCAP") != "0";
        public const float PlanAeroMaxMps = 27f, PlanBankMax = 0.04f;
        float CappedCornerSpeed(float k, float bank, float gripShare = 1f)
        {
            float muG = AIGrip.NominalMu(car) * limitShare * gripShare * AIGrip.LateralCalHigh * (1f + AIGrip.AeroFrac(car, PlanAeroMaxMps));
            float e = Mathf.Clamp(bank, -0.15f, PlanBankMax);
            float den = 1f - muG * e;
            if (den <= 0.05f) return float.PositiveInfinity;
            return Mathf.Sqrt(Mathf.Max(9.81f * (muG + e) / den, 0.1f) / Mathf.Max(k, 1e-5f));
        }
        /// <summary>The planner reads the road's bank (PlanSpeed). PSX_AI_BANK=0
        /// plans every bend as if flat, to measure what the bank is worth.</summary>
        static readonly bool BankAware = System.Environment.GetEnvironmentVariable("PSX_AI_BANK") != "0";
        /// <summary>Metres over which the planner's line blends from where
        /// the car is across the road to where it is aiming.</summary>
        const float LineBlendM = 20f;
        /// <summary>Half-length of road the turn rate's curvature is averaged
        /// over (PlanSpeed).</summary>
        const float YawWindowM = 10f;
        /// <summary>The turn-rate ceiling on a free line, over a lane's.</summary>
        const float FreeLineYawMult = 1.8f;
        /// <summary>The share of the car's weight a crest may take off it.</summary>
        const float CrestG = 0.6f;
        float yawShareNow = 1f;
        /// <summary>The least share of the brakes a bend at its limit leaves.</summary>
        const float MinBrakeInTurn = 0.3f;

        /// <summary>The fastest a car may be <paramref name="ds"/> metres
        /// before a point it may reach at <paramref name="vNext"/>, braking at
        /// <paramref name="decel"/> less what the bend of curvature
        /// <paramref name="k"/> there takes out of the tyres.</summary>
        float BrakeBack(float vNext, float k, float ds, float decel, float gripShare = 1f)
        {
            if (float.IsInfinity(vNext)) return vNext;
            float latUse = 0f;
            if (k > 1e-4f)
                latUse = Mathf.Clamp01(Mathf.Max(vNext * vNext * k / (9.81f * Mathf.Max(AIGrip.LateralG(car, PlanAeroCap ? Mathf.Min(vNext, PlanAeroMaxMps) : vNext) * limitShare * gripShare, 0.2f)),
                                                 vNext * k / (AIGrip.YawRateMax * yawShareNow)));
            float avail = decel * Mathf.Max(MinBrakeInTurn, Mathf.Sqrt(1f - latUse * latUse));
            if (EdgeHere && k > 1e-4f) avail = EdgeBrakeAvail(Mathf.Sqrt(vNext * vNext + 2f * avail * ds), k, decel, gripShare);
            return Mathf.Sqrt(vNext * vNext + 2f * avail * ds);
        }

        /// <summary>Steer that turns the front wheels back along the car's
        /// travel, for the body slip past a small deadzone: what holds a
        /// powerslide as a slide rather than a spin. The point-chase alone
        /// counter-steers by about a third of the angle.</summary>
        float CounterSteer(float speed)
        {
            if (speed < 5f) return 0f;
            float cs = car.chassisSlipAngle;
            float ex = Mathf.Abs(cs) - CsDeadzoneRad;
            if (ex <= 0f) return 0f;
            return -Mathf.Sign(cs) * ex * Mathf.Rad2Deg / Mathf.Max(car.CurrentMaxSteerDeg, 1f) * CsGain;
        }

        // ---- STARTSIDE 12-22: THE THROTTLE A ROAD CAN TAKE -----------------------------------------------------------
        /// <summary>
        /// A DRIVEN TYRE AT ITS LIMIT HOLDS NOTHING SIDEWAYS (the friction circle, CarController.TireForces: what the
        /// drive takes is gone from the side). Rivals ran flat out wherever they were under their target speed. On slush
        /// a 330 kW car asks its rear tyres for more than they have up to 150 km/h, so its tail had no side grip at all
        /// down a STRAIGHT, and the first bump or line change put it into the bank (the owner's snow races: three cars in
        /// 31 s on Blue Ridge, all on straights and open bends). A driver feeds the power in: the drive may take this
        /// share of the axle's grip, the rest keeps the tail behind the car, and in a bend no more than the bend leaves.
        /// Demand is linear in the pedal, so the pedal that gives the share is known from last step's. Off the line and
        /// at low speed on a dry road nothing changes: the slides out of a hairpin stay. PSX_AI_TRACTION: 1 = this, 0 = as before; not set = AIRoadGrip's default.
        /// </summary>
        public static bool TractionOn = AIRoadGrip.Switch("PSX_AI_TRACTION", AIRoadGrip.DefaultTraction);
        const float TractionSlickShare = 0.8f, TractionDryShare = 0.94f, TractionMinShare = 0.3f, TractionFromMps = 4f;
        float tractionPedal = 1f;
        /// <summary>Seconds this car's throttle has been held to the road's grip (harness).</summary>
        [System.NonSerialized] public float TractionHeldS;

        float TractionPedal(float dt, float speed)
        {
            if (!TractionOn || speed < TractionFromMps || car.currentGear < 1) { tractionPedal = 1f; return 1f; }
            // 0 on a dry road .. 1 on one as slippery as snow
            float slick = Mathf.InverseLerp(0.97f, 0.7f, car.SurfaceGripAhead);
            // a dry road: only at the speeds where a slide is no longer wanted (SlideFreeMps..SlideTidyMps, as the slip rule)
            float fast = Mathf.InverseLerp(SlideFreeMps, SlideTidyMps, speed);
            float gate = Mathf.Max(slick, fast);
            if (gate <= 0f) { tractionPedal = 1f; return 1f; }
            float share = Mathf.Lerp(TractionDryShare, TractionSlickShare, slick);
            if (slick > 0f && car.Body != null)
            {
                float latUse = Mathf.Abs(car.Body.angularVelocity.y * speed) / (9.81f * Mathf.Max(AIGrip.LateralG(car, speed), 0.2f));
                share = Mathf.Min(share, Mathf.Lerp(1f, Mathf.Max(TractionMinShare, Mathf.Sqrt(Mathf.Max(0f, 1f - latUse * latUse))), slick));
            }
            share = Mathf.Lerp(1.6f, share, gate);

            // what the drive asked of the driven tyres last step, as a share of what they have
            float asked = 1f + car.wheelspinRatio;
            if (car.wheelspinRatio <= 0f)
            {
                asked = 0f;
                for (int a = 0; a < 2; a++)
                {
                    if ((a == 0 ? car.frontDriveShare : 1f - car.frontDriveShare) < 0.05f) continue;
                    float has = 0f, takes = 0f;
                    for (int w = a * 2; w < a * 2 + 2; w++)
                    {
                        ref readonly var c = ref car.wheelContacts[w];
                        if (!c.grounded || c.gripCircle < 1f) continue;
                        float lat = c.latForce / c.gripCircle;
                        has += c.gripCircle; takes += c.gripCircle * Mathf.Sqrt(Mathf.Max(0f, c.use * c.use - lat * lat));
                    }
                    if (has > 1f) asked = Mathf.Max(asked, takes / has);
                }
            }
            float was = car.throttleInput;
            if ((was > 0.2f && asked > 0.05f) || (was > 0.04f && asked > 0.5f))   // not while a shift has the drive open, or on a trailing pedal (engine braking)
            {
                float want = Mathf.Clamp01(was * share / asked);
                tractionPedal = Mathf.MoveTowards(tractionPedal, want, dt * (want < tractionPedal ? 12f : 2.5f));
            }
            else if (was <= 0.04f && tractionPedal < 0.3f) tractionPedal = 0.3f;   // never shut: the next step on the pedal has to read something
            if (tractionPedal < 0.98f) TractionHeldS += dt;
            return tractionPedal;
        }

        /// <summary>
        /// THE HAIRPIN FLICK: a drifter (rear-driven, skilled, see RollPersona)
        /// pulls the handbrake for FlickHoldS at the turn-in of a bend that is
        /// tight (under FlickMaxRadiusM) and turns at least FlickMinTurnDeg in
        /// the next FlickTurnLookM - and then STOPS turning (a deck's helix
        /// keeps turning, and is driven) - with the wheels already turned into
        /// it (the car's kick reads the actuator), nobody near, and nothing
        /// coming. The car's own drift layer does the rest (the E-brake kick
        /// and the rear's collapse); the counter-steer and the throttle hold
        /// it. True while the lever is pulled.
        /// </summary>
        bool UpdateFlick(float dt, float speed, float steer, bool oncomingNear, bool allowed, ref float throttle, ref float brake)
        {
            flickCool -= dt;
            if (flickHold > 0f)
            {
                flickHold -= dt;
                if (!allowed) { flickHold = 0f; return false; }
                throttle = 0f; brake = 0f;
                return true;
            }
            if (!allowed || !drifter || oncomingNear || flickCool > 0f || speed < FlickMinMps || speed > FlickMaxMps) return false;
            if (path.curvatures == null || path.curvatures.Length != path.Count ||
                path.curvatures[path.Wrap(nearestIdx + 1)] < 1f / FlickMaxRadiusM) return false;
            int ahead = Mathf.Max(2, Mathf.RoundToInt(FlickTurnLookM / path.spacing));
            if (path.HasEnds && nearestIdx + 2 * ahead >= path.Count) return false;
            float turn = Vector3.SignedAngle(path.GetTangent(nearestIdx), path.GetTangent(nearestIdx + ahead), Vector3.up);
            if (Mathf.Abs(turn) < FlickMinTurnDeg) return false;
            float turn2 = Vector3.SignedAngle(path.GetTangent(nearestIdx + ahead), path.GetTangent(nearestIdx + 2 * ahead), Vector3.up);
            if (Mathf.Sign(turn2) == Mathf.Sign(turn) && Mathf.Abs(turn2) > FlickMinTurnDeg * 0.8f) return false;
            if (Mathf.Sign(steer) != Mathf.Sign(turn) || Mathf.Abs(steer) < 0.3f) return false;
            if (Mathf.Abs(nearestIdx - flickBend) < 2 * ahead) return false;
            // Room: no racer within 15 m, no traffic within 40 m.
            var rm = RaceManager.Instance;
            if (rm != null)
                foreach (var o in rm.allCars)
                    if (o != null && o != car && (o.transform.position - transform.position).sqrMagnitude < 15f * 15f) return false;
            var ts = TrafficSystem.Instance;
            if (ts != null)
                foreach (var rb in ts.Obstacles)
                    if (rb != null && (rb.position - transform.position).sqrMagnitude < 40f * 40f) return false;
            flickBend = nearestIdx;
            flickHold = FlickHoldS;
            flickCool = FlickCoolS;
            throttle = 0f; brake = 0f;
            return true;
        }

        void Awake()
        {
            car = GetComponent<CarController>();
            responder = GetComponent<CollisionResponder>();
        }

        void Start()
        {
            if (path != null) nearestIdx = path.NearestIndex(transform.position);
        }

        /// <summary>
        /// Take the path index again from scratch.
        ///
        /// FixedUpdate only ever REFINES the cached index, searching a window
        /// around it — which is right while a car is driving and wrong the
        /// moment something moves it a long way, or turns the list it is an
        /// index into round underneath it. Both happen on a reverse venue:
        /// RaceHandoffApplier flips the waypoints and restages the grid, and
        /// this component's own Start has no defined order against the one that
        /// does it. A car whose Start won that race is holding an index into
        /// the forward list, and the window is 25 waypoints wide.
        /// </summary>
        public void ReseedPath()
        {
            if (path != null) nearestIdx = path.NearestIndex(transform.position);
        }

        /// <summary>For the harness (CostOn): milliseconds all the drivers' steps took, and how many.</summary>
        public static double DriveMs; public static long DriveSteps;
        /// <summary>...and one count per 2 microseconds a step took: on a busy machine the mean holds the moments the processor was
        /// somewhere else (the same code 0.5 and 1.3 ms); the mean without the slowest twentieth does not.</summary>
        public static readonly int[] DriveHist = new int[2000];
        public static double DriveTrimmedMs()
        {
            long n = 0, k = 0; double sum = 0; foreach (int c in DriveHist) n += c;
            long keep = n * 95 / 100; if (keep <= 0) return 0;
            for (int i = 0; i < DriveHist.Length && k < keep; i++) { long t = System.Math.Min(DriveHist[i], keep - k); sum += t * (i * 2 + 1); k += t; }
            return sum / keep / 1000.0;
        }
        void FixedUpdate()
        {
            if (!CostOn) { DriveStep(); return; }
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            DriveStep();
            double took = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            DriveMs += took; DriveSteps++; DriveHist[Mathf.Clamp((int)(took * 500.0), 0, DriveHist.Length - 1)]++;
        }

        void DriveStep()
        {
            if (path == null || path.Count == 0) return;
            float dt = Time.fixedDeltaTime;
            nearestIdx = path.NearestIndex(transform.position, nearestIdx);
            if ((CarryOn || carried) && driving && !Retired && CarryStep(dt)) return;   // (AIDriver.Carry) no ground there yet
            if (driving) UpdateOpenLine(dt);
            if (flashMask != 0 && (!driving || Retired || !StreetRace)) FlashOff();   // (AIDriver.Street.cs)
            // THE LINE GLIDES (PASS WINDOW, aipass): on a routed road the line is per waypoint - the grid's offset on a
            // one-way, its own lanes' middle on a two-way - and at the join it stepped up to 4.8 m in one tick, with the
            // give-way offset unchanged: a Skyline at 175 km/h swung 5 m/s sideways and over the centreline into a car
            // (Tryon, MEDIUM). Stepped from where it was at LineSlewMps (the first tick snaps).
            float lineNow = LineOffset();
            lineOffset = PassWindowOn && lineSeeded && driving ? Mathf.MoveTowards(lineOffset, lineNow, LineSlewMps * dt) : lineNow;
            lineSeeded = true;
            {
                // for the harness (LaneUseWatch): a two-way road here, and metres right of this car's line
                var tsd = TrafficSystem.Instance;
                DebugTwoWayHere = tsd != null && TwoWayHere(tsd);
                Vector3 rr = Vector3.Cross(Vector3.up, path.GetTangent(nearestIdx)).normalized;
                DebugRoadLat = Vector3.Dot(transform.position - path.GetPoint(nearestIdx), rr);
            }

            if (LaunchGrid.Rival(this, car)) return;   // on its mark: revs, a burnout, and his own reaction to GO
            if (!driving)
            {
                float rolling = Mathf.Abs(car.forwardSpeed);
                if (ShuttingDown && !Retired && FinishDriveOnOn && path != null && path.Count > 2)
                {
                    FinisherDriveOn(rolling, dt);
                    return;
                }
                bool coasting = ShuttingDown && rolling > ShutdownRestMps;
                // A WRECK PULLS OVER: onto the verge past the right-hand edge,
                // not stopped in its lane - on a 6 m mountain road a car
                // parked in one lane is a roadblock the field queues behind.
                // A deck run's finisher pulls over like a wreck does (gently):
                // the flag is a few car lengths off the deck's exit, and a
                // finisher rolling to a stop in the lane parked the next car
                // short of the line. And now on a stage too (2026-10-07):
                // with the field on the limit the finishers come home seconds
                // apart, and the next racer braked to a stop behind one parked
                // in its lane past the flag (Gillespie Gap's last bend).
                if (Retired || ShuttingDown)
                    avoidBias = Mathf.MoveTowards(avoidBias,
                        RoadHalfHere(1) + RetiredVergeM - lineOffset, 2.5f * dt);
                car.steerInput = coasting ? SteerToLine(rolling) : 0f;
                car.throttleInput = 0f;
                // Never into reverse on the brake it is held on.
                car.allowReverse = false;
                backPhase = BackPhase.Off;
                // A wreck pulls up; a finisher rolls down (ShutdownBrake).
                car.brakeInput = coasting ? (Retired ? RetiredBrake : ShutdownBrake) : 0.4f;
                // THE RUN-OUT BRAKES FOR THE ROAD (cityai round 2; X1's finishers coasted into a building at up to 43 m/s
                // on the 0.22 brake): a finisher still brakes for the bends of its run-out and to a stop before its end
                if (coasting && !Retired && FinishRunOutOn && path != null && path.Count > 2)
                {
                    float want = PlanSpeed(rolling, out _, out float dec, out _, out _);
                    if (path.HasEnds)
                    {
                        float dEnd = (path.Count - 1 - nearestIdx) * path.spacing - 15f;
                        want = Mathf.Min(want, Mathf.Sqrt(2f * Mathf.Max(3f, dec * 0.8f) * Mathf.Max(0f, dEnd)));
                    }
                    if (rolling > want + 0.5f)
                        car.brakeInput = Mathf.Max(car.brakeInput, Mathf.Clamp01((rolling - want) / 6f + 0.3f));
                }
                return;
            }

            float speed = Mathf.Abs(car.forwardSpeed);

            // ---- a serious crash ends this car's race ----
            // A HIT is judged once, when it lands, against the toughness of that
            // moment: judged every tick, a knock taken under the early grace
            // retired the car half a minute later, driving fine, the moment the
            // grace wore off. Damage is a running total and is judged as it goes.
            float tough = RetireToughness();
            bool newHit = false;
            if (responder != null && responder.WorstHit > judgedHit)
            {
                newHit = responder.WorstHit >= RetireHitMps * tough;
                judgedHit = responder.WorstHit;
            }
            if (responder != null && (newHit || responder.DamageScore >= RetireDamage * tough))
            {
                RaceManager.Instance?.RetireCar(car);
                if (Retired) return;
            }

            // ---- give way to whatever is about to be hit ----
            if (CostOn) avoidSw.Restart();
            UpdateAvoidance(dt, out float throttleLift, out float trafficBrake);
            if (CostOn) { AvoidMs += avoidSw.Elapsed.TotalMilliseconds; AvoidTicks++; }
            DebugLift = throttleLift;
            DebugTrafficBrake = trafficBrake;

            // ---- steering: chase a lookahead point ----
            float steer = SteerToLine(speed);
            if (limitShare < 0f) RollPersona();
            // ...and hold a slide rather than spin it: the front wheels
            // pointed back along the car's travel (CounterSteer).
            steer = Mathf.Clamp(steer + CounterSteer(speed), -1f, 1f);

            // ---- target speed: THIS car's grip, at this driver's share ----
            // AT THE LIMIT (2026-10-07). The corner speed used to be planned on
            // mu = skill x weather, times 0.92 - about 0.8 g for cars that hold
            // well over 1.2 - and the brake went on at full the moment any
            // slower bend came into a window sized for 6.5 m/s2 of braking,
            // with 0.35 throttle all the way round it. Now (PlanSpeed): every
            // point up the road gets this car's own corner speed (AIGrip, read
            // live off the car: tyres, upgrades, faults, weather, downforce),
            // and the speed allowed HERE is the slowest of sqrt(vc^2 + 2 a d)
            // - a real braking profile on this car's real brakes.
            // The player's BUILD top speed: DeriveDrag solves the car to reach
            // exactly that on its own gearing, so it is the number the player
            // can actually reach, tuned or not.
            var rmNow = RaceManager.Instance;
            float playerVmax = rmNow != null && rmNow.playerCar != null ? rmNow.playerCar.BuildTopSpeedMps : 0f;
            float planned = PlanSpeed(speed, out bool zone, out float planDecel, out float bendSpeed, out float bendAtM);
            DebugBendSpeed = bendSpeed; DebugBendAt = bendAtM;
            float freeSpeed = Mathf.Min(Mathf.Min(planned, FlatOut ? FlatOutCap(skill, playerVmax, car.BuildTopSpeedMps) : TargetSpeedCap(skill, playerVmax)), speedCapMps);
            if (TeamRace.On) freeSpeed = Mathf.Min(freeSpeed, MateCap(rmNow, speed));
            float targetSpeed = Mathf.Min(freeSpeed, TrafficCap());
            if (JunctionTrafficOn && InJunctionZone) targetSpeed = Mathf.Min(targetSpeed, JunctionTrafficCap(speed));
            lastFreeSpeed = freeSpeed;
            DebugCapBinds = targetSpeed < freeSpeed - 0.5f && speed > targetSpeed - 1f;
            DebugTarget = targetSpeed;

            // ---- pedals: on the profile, not on/off round it ----
            // Over the target: the brake the profile is planned on (feed-
            // forward) plus what it takes to get back onto it. Just under it
            // while a bend ahead sets it: the brake tapering off - the trail
            // into the turn-in. Otherwise the throttle, flat out a metre a
            // second under the target, which is the whole of a corner's exit.
            float throttle = 0f, brake = 0f;
            float err = speed - targetSpeed;
            float fullDecel = AIGrip.BrakeDecel(car, speed);
            float ff = zone ? Mathf.Clamp01(planDecel / Mathf.Max(fullDecel, 1f)) : 0f;
            if (err > BrakeBandMps)
                brake = Mathf.Clamp01(ff + (err - BrakeBandMps) * BrakeGain);
            else if (zone && err > -TrailBandMps)
                brake = ff * Mathf.Clamp01((err + TrailBandMps) / (TrailBandMps + BrakeBandMps));
            else
                throttle = Mathf.Clamp01(HoldThrottle - err * ThrottleGain);
            // TRAIL BRAKING: what the tyres are spending on the turn is not
            // there for the brake (the friction circle) - never all of it, so
            // a car over the speed still slows.
            if (brake > 0f && car.Body != null)
            {
                float latUse = Mathf.Abs(car.Body.angularVelocity.y * speed) / (9.81f * Mathf.Max(AIGrip.LateralG(car, speed), 0.3f));
                brake = Mathf.Min(brake, Mathf.Max(MinTrailBrake, Mathf.Sqrt(Mathf.Max(0f, 1f - latUse * latUse))));
            }

            // SLIDES. The throttle used to drop to 0.4 at 0.25 rad of rear slip,
            // so nothing ever powerslid. Now it is eased only past this
            // driver's own tolerance (slideTol: 0.27-0.33 rad for a tidy
            // driver, 0.36-0.5 for a drifter), and the counter-steer above
            // holds the angle. A crawl's slip angle is noise (the arctangent
            // of centimetres a second), hence the speed floor - the ease once
            // held a rival pulling away up Chimney Rock's 8% switchbacks.
            var tsNow = TrafficSystem.Instance;
            bool oncomingNear = tsNow != null && TwoWayHere(tsNow) && OncomingAhead(tsNow, SlideOncomingM);
            float tol = oncomingNear ? Mathf.Min(slideTol, GripSlideTolRad) : slideTol;
            // ...and the faster, the tidier: a slide is for a hairpin's exit,
            // not for 120 km/h between city walls (UptownLoop, the first runs:
            // a Charger let go on the power at speed, spun into a wall).
            float fast = Mathf.InverseLerp(SlideFreeMps, SlideTidyMps, speed);
            tol = Mathf.Lerp(tol, FastSlideTolRad, fast);
            float maxBody = Mathf.Lerp(MaxBodySlipRad, FastBodySlipRad, fast);
            // ...and with an oncoming car up the road, no power slide from slow at all (PASS WINDOW, aipass): an FD
            // braked to 22 km/h behind traffic, went to full throttle in first, turned 35 degrees across the road in a
            // second and met an oncoming van at 12 m/s (CltC2, MEDIUM). Traction first; the slide is for an empty road.
            if (oncomingNear && PassWindowOn)
            {
                tol = Mathf.Min(tol, OncomingSlipTolRad);
                maxBody = Mathf.Min(maxBody, OncomingBodySlipRad);
            }
            if (speed > SlideEaseMinMps)
            {
                float rearSlip = Mathf.Abs(car.rearSlipAngle);
                if (rearSlip > tol) throttle *= Mathf.Clamp01(1f - (rearSlip - tol) / SlideFadeRad);
                // Getting away from it: off the throttle and let the car catch it.
                if (Mathf.Abs(car.chassisSlipAngle) > maxBody) throttle = 0f;
                // PUSHING (the fronts past their peak, a front-driver's exit
                // above all): ease off until they bite, or it runs wide.
                float frontSlip = Mathf.Abs(car.frontSlipAngle);
                if (frontSlip > FrontSlipTolRad) throttle *= Mathf.Clamp01(1f - (frontSlip - FrontSlipTolRad) / FrontSlipFadeRad);
                // PLOUGHING: on full lock with the fronts far past their peak
                // the car is going straight on, and more lock buys nothing -
                // scrub the speed off (the ABS keeps the wheels turning). The
                // racers took Chimney Rock's downhill hairpin at full lock and
                // 0.35-0.45 rad of front slip, off the pedals, and slid four
                // metres across the road.
                if (Mathf.Abs(steer) > PloughSteer && frontSlip > PloughSlipRad)
                {
                    throttle = 0f;
                    brake = Mathf.Max(brake, PloughBrake * Mathf.Clamp01((frontSlip - PloughSlipRad) / 0.15f));
                }
            }

            throttle = Mathf.Min(throttle, Mathf.Min(TractionPedal(dt, speed), BendThrottle(speed)));
            throttle *= Lever(dt);
            // RUNNING WIDE: off the throttle before the edge (AIDriver.Street.cs)
            GatherUp(dt, speed, ref throttle, ref brake);
            if (StreetRace) StreetTick(dt);

            // Closing on a car ahead: lift, and brake if the gap is going away
            // fast. Applied after the corner logic so it can only ever slow the
            // AI down, never talk it into more throttle than the corner allows.
            if (throttleLift > 0f)
            {
                throttle *= 1f - Mathf.Clamp01(throttleLift);
                if (throttleLift > 0.7f) brake = Mathf.Max(brake, (throttleLift - 0.7f) * 1.5f);
            }
            // A DRIVER ERROR (PlanMistake): into this corner too fast and not
            // turning enough. Before the traffic brake, which still wins - a
            // mistake is a corner overcooked, not a car driven into another.
            // (PSX_AI_ERRLOOK, AIDriver.Mistake.cs: the same error as a missed braking point; its pedals are its own)
            bool mistake = ErrorLookOn ? DriverError(dt, speed, freeSpeed, bendSpeed, bendAtM, trafficBrake, throttleLift, ref steer, ref throttle, ref brake)
                                       : UpdateMistake(speed, bendSpeed, bendAtM);
            if (mistake && !ErrorLookOn)
            {
                steer *= MistakeSteer;
                brake = 0f;
                throttle = 1f;
            }
            // Traffic that cannot be passed yet: the brake it takes to stop
            // behind it (UpdateAvoidance), not a lift that tops out at 0.45.
            if (trafficBrake > 0f)
            {
                throttle = 0f;
                brake = Mathf.Max(brake, trafficBrake);
            }
            // STEER BEFORE BRAKE beside oncoming traffic (PASS WINDOW, aipass): drifting toward the centreline, near it
            // or over it, with an oncoming car up the road, the brake is held where the fronts still turn the car back
            // (a rear-end at a few m/s is the lesser crash than a head-on - and the follow brake's full pedal had a
            // 180SX at 99 km/h going straight on, 2 m past its mark, into a taxi)
            if (PassWindowOn && oncomingNear && brake > SteerBrakeCap && speed > 5f && car.Body != null)
            {
                Vector3 pr = RightAt(nearestIdx);
                float vLat = Vector3.Dot(car.Body.linearVelocity, pr);
                // ...unless the way back is shut: a racer alongside on the right, level with this car (tier1 11-23:
                // TryonSprint MEDIUM s1, the FD at 150 km/h beside the player's RX-7 1.6 m to its right, pushed left
                // while it steered right on the held brake, met a taxi nose to nose at 45 m/s). Steering cannot open
                // that side; the full brake drops the car behind the one beside it, and its own lane is there.
                // PSX_AI_SHUT_BRAKE=0: the hold as before.
                if (DebugRoadLat < SteerBrakeLineM && vLat < -SteerBrakeDriftMps && !(ShutBrakeOn && RacerBesideRight(pr))) brake = SteerBrakeCap;
            }
            // THE HAIRPIN FLICK (drifters only): a pull of the handbrake at the
            // turn-in of a tight bend, the throttle then holding the slide.
            bool hb = UpdateFlick(dt, speed, steer, oncomingNear,
                                  !mistake && trafficBrake <= 0f && throttleLift <= 0.05f, ref throttle, ref brake);

            // BACKING UP to make the room to go round (UpdateBackUp).
            if (UpdateBackUp(dt, speed, ref steer, ref throttle, ref brake)) { hb = false; throttleLift = 1f; }

            car.steerInput = steer;
            car.throttleInput = throttle;
            car.brakeInput = brake;
            car.handbrakeInput = hb;

            // Holding station behind something it cannot pass (UpdateAvoidance
            // asked for the brake or the whole throttle) is waiting, not stuck -
            // for WaitHoldSeconds after the last tick that asked: a car nose to
            // tail with a crawling one flickers in and out of "closing" every
            // tick.
            if (trafficBrake > 0f || throttleLift >= 0.99f) waitHold = WaitHoldSeconds;
            else waitHold = Mathf.Max(0f, waitHold - dt);
            UpdateRecovery(dt, speed, waitHold > 0f);
        }

        /// <summary>
        /// Nudge off the line of any car this one is closing on, and lift when the
        /// gap is shutting. Not overtaking logic — the AI has no notion of a pass,
        /// and pretending otherwise would have it dive for gaps it cannot make.
        /// The goal is only that a car ahead stops being furniture.
        /// </summary>
        struct Obs { public float z, lat, closing, half, want; public bool oncoming, held, traffic; public Rigidbody rb; }
        /// <summary>The car this racer is passing and the side it chose (-1
        /// left, +1 right): kept while that side stays clear. Chosen afresh
        /// every tick, the side flipped when the NEXT car's lines moved - at
        /// 100 km/h, out on the right of one car, it swung 2 m back left
        /// across its nose (Sunset City, rush hour, three times in a race).</summary>
        Rigidbody passRb;
        int passSide;
        /// <summary>How fast a racer really moves across the road (m/s) - the
        /// lane damper holds drift to 3 - for "will the move be made before
        /// the car is reached". Was the give-way's own slew, 6.5, and a racer
        /// that "would be beside it in time" ran into its boot.</summary>
        const float LateralRateMps = 2.5f;
        readonly System.Collections.Generic.List<Rigidbody> stopped = new System.Collections.Generic.List<Rigidbody>(4);
        readonly System.Collections.Generic.List<float> stoppedHalf = new System.Collections.Generic.List<float>(4);
        /// <summary>Per stopped-list rival: how much faster this car would go than it (0 unless it is a rival this
        /// car is HELD behind, PSX_AI_PASS_ONCOMING).</summary>
        readonly System.Collections.Generic.List<float> stoppedWant = new System.Collections.Generic.List<float>(4);

        // ---- LANE USE (owner 2026-11-17, verbatim: "I don't like racers being forced to stay in a particular lane.
        // They should prefer staying in the 'right' lane, but passing around cars in the oncoming lane is an iconic
        // part of street racing"). PSX_AI_PASS_ONCOMING=0: the lane discipline as before.
        // - HELD BEHIND A RIVAL: a rival in this car's lane that it would go faster than (its free speed last tick)
        //   by HeldMarginMps is a car to PASS, not only one to follow: it joins the pass lines with the speed this car
        //   would pass at and the pass's whole length (this car's metres until it is a car's length by), so the
        //   oncoming cars are met within THAT. Only on a road straight enough to see the pass through
        //   (HeldPassMaxCurv) and with nothing coming for the whole pass (HeldPassOk).
        // - THE BETTER LINE where nothing is coming: the open line takes every right-hander under OpenWideRadiusM
        //   from the other lane, and a left-hander's apex from it too; back to the right lane on the way out.
        // - It returns to the right as soon as it is by (the pass lines end there); an oncoming car closing on the pass
        //   aborts it (leftLimit, as before); no head-on is ever traded for a place.
        static int passOncomingSwitch = -1;
        public static bool PassOncoming
        {
            get
            {
                if (passOncomingSwitch < 0) passOncomingSwitch = System.Environment.GetEnvironmentVariable("PSX_AI_PASS_ONCOMING") == "0" ? 0 : 1;
                return passOncomingSwitch == 1;
            }
        }
        // (11-17 races: at 1.5 m/s / 40 m / 8 s three in four held passes were given up - a swing out and back in;
        // only a clearly faster car close behind commits now)
        const float HeldMarginMps = 2.5f, HeldLookM = 30f, HeldLaneM = 2.4f, HeldPassMaxS = 6f, HeldPassMaxCurv = 1f / 70f;
        /// <summary>The oncoming speed a pass is planned against (m/s, ~100 km/h): a car out of sight now may be
        /// there before the pass is done.</summary>
        const float HeldOncomingMps = 28f;
        float lastFreeSpeed;
        /// <summary>For the harness: passes this car began (a side chosen round a car in its way), finished (that car
        /// behind it) and gave up (the side dropped with the car still ahead).</summary>
        public int PassesBegun { get; private set; }
        public int PassesDone { get; private set; }
        public int PassesAborted { get; private set; }
        public bool DebugTwoWayHere { get; private set; }
        public float DebugRoadLat { get; private set; }
        /// <summary>...of which begun into the oncoming lane (left, two-way road), and begun on a rival it was held
        /// behind.</summary>
        public int PassesOncoming { get; private set; }
        public int PassesHeld { get; private set; }
        Rigidbody countedPass;


        // ---- THE PASS WINDOW (aipass 11-17). The checkpoint round's lane use judged a pass by PRESENCE: nothing
        // oncoming within 130 m or 5 s of closing (OncomingAhead), the road under 1/70 curvature for the run, an unseen
        // car assumed at 28 m/s - and in five street races with traffic it met 3 cars head-on. A pass over the centreline
        // of a two-way road is now started only when the WHOLE of it fits:
        // - its TIME: from here until this car's centre is a length and the return air past the car being passed (or the
        //   head of the queue that car is in), at the closing it has plus what it gains (PassAccel), and the swing back;
        // - every ONCOMING car up this road, its own speed counted: it meets this car no sooner than that time plus
        //   PassStartGapS; a car STANDING in the pass's line (a queue, a wreck) lies beyond the pass's run;
        // - the SIGHT up the road (SightAhead: the line of sight round a bend past the verge, over a crest, and the route's
        //   own turn at a junction): a car just out of sight at the street's traffic speed must meet it no sooner either;
        // - never pulled out from a crawl into a moving queue (PassMinMps), never longer than PassMaxS.
        // Once out it is held while the margin stays over PassKeepGapS (no swinging out and back) and given up the moment
        // it is not - back to its own lane, braking to drop in behind; a pass given up or refused mid-swing waits
        // PassRetryS before the next try. With traffic on the road a car is not over the line without a pass that holds.
        // PSX_AI_PASS_WINDOW=0: the checkpoint round's judgement (HeldPassOk, the guard) as it was.
        static int passWindowSwitch = -1;
        public static bool PassWindowOn
        {
            get
            {
                if (passWindowSwitch < 0) passWindowSwitch = System.Environment.GetEnvironmentVariable("PSX_AI_PASS_WINDOW") == "0" ? 0 : 1;
                return passWindowSwitch == 1 && PassOncoming;
            }
        }
        /// <summary>Seconds of gap a pass must leave to the first thing that would meet it, to start / to go on.</summary>
        const float PassStartGapS = 1.6f, PassKeepGapS = 0.9f;
        /// <summary>An oncoming car this far (m) beyond the sides of the pass's line can move into it, and is met.</summary>
        const float PassLaneBufM = 1.4f;
        /// <summary>The longest pass (s), the slowest a car pulls out at (m/s) past a car that is moving, and the closing
        /// a pass gains on the car being passed (m/s2).</summary>
        const float PassMaxS = 6.5f, PassMinMps = 7f, PassAccel = 2.0f, PassAccelRival = 0.4f;
        static readonly bool RivalPullOn = System.Environment.GetEnvironmentVariable("PSX_AI_PASS_RIVALPULL") == "1";
        static readonly bool PassInTrafficOn = System.Environment.GetEnvironmentVariable("PSX_AI_PASS_IN_TRAFFIC") != "0";
        /// <summary>The pass ends with this car's centre a length plus air (m, + s of its speed) past the car's centre,
        /// then the swing back takes PassSwingS. A car within PassQueueGapM (+ s of speed) beyond the one passed is in its
        /// queue: the pass takes that one too, or is not made.</summary>
        const float PassCarLenM = 4.6f, PassReturnAirM = 4f, PassReturnAirS = 0.2f, PassSwingS = 0.8f, PassQueueGapM = 10f, PassQueueGapS = 0.4f;
        /// <summary>Air (m) a pass's run leaves short of a car standing in its line, and the wait (s) before another try
        /// after a pass is given up.</summary>
        const float PassStandAirM = 15f, PassRetryS = 1.5f;
        /// <summary>Rear slip (rad) past which the throttle eases, and body slip past which it is cut, with an oncoming
        /// car up the road (FixedUpdate).</summary>
        const float OncomingSlipTolRad = 0.12f, OncomingBodySlipRad = 0.2f;
        /// <summary>A dodge round a rival with traffic on the road keeps the car's centre this far inside its own
        /// lane's inner limit (UpdateAvoidance's racer loop).</summary>
        const float DodgeLaneAirM = 0.5f;
        /// <summary>How fast the line moves across the road where the road's lane facts change (m/s).</summary>
        const float LineSlewMps = 2.5f;
        /// <summary>A car turning in from a side street at the route's turn comes at this speed (m/s): the pass
        /// window's sight at a junction.</summary>
        const float JunctionInMps = 8f;
        bool lineSeeded;
        /// <summary>The car being passed stays the block while no more than this further than the nearest one.</summary>
        const float PassKeepBlockM = 6f;
        /// <summary>STEER BEFORE BRAKE beside oncoming traffic (FixedUpdate): drifting toward the line within this many
        /// metres of it (or over it) at this lateral speed, the give-way brake is held to this share so the front
        /// tyres can still turn the car back (no ABS: a locked front goes where it points).</summary>
        const float SteerBrakeLineM = 1.4f, SteerBrakeDriftMps = 0.4f, SteerBrakeCap = 0.55f;
        static bool ShutBrakeOn = System.Environment.GetEnvironmentVariable("PSX_AI_SHUT_BRAKE") != "0";
        /// <summary>Another racer level with this car on its right, close enough across that this car cannot steer
        /// back into its own lane: its centre 0.5-3.2 m to the right and less than a car length ahead or behind.</summary>
        bool RacerBesideRight(Vector3 right)
        {
            var rm = RaceManager.Instance;
            if (rm == null || car == null) return false;
            Vector3 fwd = transform.forward;
            foreach (var o in rm.allCars)
            {
                if (o == null || o == car || !o.gameObject.activeInHierarchy) continue;
                Vector3 d = o.transform.position - transform.position;
                float across = Vector3.Dot(d, right), along = Vector3.Dot(d, fwd);
                if (across > 0.5f && across < 3.2f && Mathf.Abs(along) < 4.6f && Mathf.Abs(d.y) < 2f) return true;
            }
            return false;
        }
        /// <summary>A pass line whose car side comes within this of the centreline (or over it) is over the line.</summary>
        const float OverLineM = 0.2f;
        /// <summary>The line of sight (SightAhead): sampled every SightStepM to SightMaxM, from an eye this high over the
        /// road to a car's roof in the other lane, blocked past the road's half-width plus SightVergeM (the verge, then a
        /// wall, a building, the trees) or under the road's own surface on a crest.</summary>
        const float SightStepM = 8f, SightMaxM = 360f, SightEyeH = 1.1f, SightTargetH = 1.2f, SightVergeM = 2.5f;
        /// <summary>For the harness: the pass window's work this race (evaluations, ms, worst ms) and its refusals by
        /// reason (oncoming, standing, bend, crest, junction, end, queue, crawl, long, retry).</summary>
        public static int PassJudgeCount;
        public static double PassJudgeMs, PassJudgeWorstMs;
        public static readonly System.Collections.Generic.Dictionary<string, int> PassRefused = new System.Collections.Generic.Dictionary<string, int>();
        public static void ResetPassStats() { PassJudgeCount = 0; PassJudgeMs = 0; PassJudgeWorstMs = 0; PassRefused.Clear(); AbortWhy.Clear(); }
        static readonly System.Diagnostics.Stopwatch passWatch = new System.Diagnostics.Stopwatch();
        float passRetryAt = -99f, sightAt = -99f, sightM; string sightWhy = "";
        float designOncoming = -1f;
        /// <summary>The fastest an unseen oncoming car comes (m/s): the venue's limit at the level's top cruise.</summary>
        float DesignOncomingMps
        {
            get
            {
                if (designOncoming > 0f) return designOncoming;
                var def = TrackCatalog.At(RaceHandoff.TrackIndex);
                var ts = TrafficSystem.Instance;
                int lvl = ts != null ? ts.Level : TrafficLevels.Medium;
                designOncoming = (def != null ? def.speedLimitKmh : 80f) / 3.6f * TrafficLevels.CruiseMax[Mathf.Clamp(lvl, 0, TrafficLevels.Count - 1)];
                return designOncoming;
            }
        }
        Vector3 RightAt(int i) => Vector3.Cross(Vector3.up, path.GetTangent(i)).normalized;
        /// <summary>The waypoint of this car's road nearest <paramref name="pos"/>, searched round where it lies up the
        /// road (this car's index plus its distance ahead), so a car 500 m off is found where it is.</summary>
        int RoadIndexNear(Vector3 pos)
        {
            float z = transform.InverseTransformPoint(pos).z;
            int guess = nearestIdx + Mathf.RoundToInt(z / path.spacing);
            if (path.HasEnds) guess = Mathf.Clamp(guess, 0, path.Count - 1);
            int a = path.NearestIndex(pos, guess, 30);
            // round a bend the straight line is shorter than the road: look on from the window's far edge once
            if (Mathf.Abs(a - guess) >= 29 && z > 0f) a = path.NearestIndex(pos, path.HasEnds ? Mathf.Min(a + 30, path.Count - 1) : a + 30, 30);
            return a;
        }
        /// <summary>Metres of the other lane this car can see up its road (cached 0.2 s), and what ends it: "bend",
        /// "crest", "junction" (a routed road's turn zone), "end" or "clear".</summary>
        float SightAhead(out string why)
        {
            if (Time.time - sightAt < 0.2f) { why = sightWhy; return sightM; }
            sightAt = Time.time;
            int st = Mathf.Max(1, Mathf.RoundToInt(SightStepM / path.spacing));
            float stepM = st * path.spacing;
            int n = Mathf.CeilToInt(SightMaxM / stepM);
            var ts = TrafficSystem.Instance;
            float laneC = ts != null ? LaneCentreHere(ts) : 1.8f;
            float side = RoadHalfHere() + SightVergeM;
            Vector3 eye = transform.position + Vector3.up * SightEyeH;
            float s = n * stepM; why = "clear";
            for (int k = 1; k <= n; k++)
            {
                int ik = nearestIdx + k * st;
                if (path.HasEnds && ik >= path.Count) { s = Mathf.Max(0f, (path.Count - 1 - nearestIdx) * path.spacing); why = "end"; break; }
                ik = path.Wrap(ik);
                if (path.Routed && path.junction[ik]) { s = k * stepM; why = "junction"; break; }
                Vector3 tk = path.GetPoint(ik) - RightAt(ik) * laneC + Vector3.up * SightTargetH;
                string lost = null;
                for (int j = 1; j < k && lost == null; j++)
                {
                    int ij = path.Wrap(nearestIdx + j * st);
                    Vector3 q = Vector3.Lerp(eye, tk, j / (float)k);
                    Vector3 pj = path.GetPoint(ij);
                    if (Mathf.Abs(Vector3.Dot(q - pj, RightAt(ij))) > side) lost = "bend";
                    else if (q.y < pj.y - 0.1f) lost = "crest";
                }
                if (lost != null) { s = (k - 1) * stepM; why = lost; break; }
            }
            sightM = s; sightWhy = why;
            return s;
        }

        /// <summary>THE PASS WINDOW's judgement: seconds of gap left at the end of a pass on <paramref name="line"/> (m
        /// right of the centreline) of the car <paramref name="z"/> m ahead going <paramref name="theirSpeed"/> - to the
        /// first thing that would meet it. NaN when the pass cannot be made at all (<paramref name="why"/> says why).
        /// <paramref name="wantRel"/>: how much faster this car would go than it.</summary>
        float PassMargin(Rigidbody target, float z, float theirSpeed, float wantRel, float line, out string why)
        {
            passWatch.Restart();
            float r = PassMarginCore(target, z, theirSpeed, wantRel, line, out why);
            passWatch.Stop();
            double ms = passWatch.Elapsed.TotalMilliseconds;
            PassJudgeCount++; PassJudgeMs += ms; if (ms > PassJudgeWorstMs) PassJudgeWorstMs = ms;
            return r;
        }
        float PassMarginCore(Rigidbody target, float z, float theirSpeed, float wantRel, float line, out string why)
        {
            why = "clear";
            float mine = Mathf.Max(car.forwardSpeed, 0f);
            var ts = TrafficSystem.Instance;
            var rm = RaceManager.Instance;
            // THE QUEUE the car is in: a car going this way within PassQueueGapM (+ s) beyond it, in its lane - the pass
            // takes the whole queue (the lane past the last car is the room to come back to)
            float headZ = z, headSpeed = theirSpeed;
            int hti = target != null ? RoadIndexNear(target.position) : nearestIdx;
            float headLat = target != null ? Vector3.Dot(target.position - path.GetPoint(hti), RightAt(hti)) : line + 2.5f;
            for (int pass = 0; pass < 6; pass++)
            {
                float gapMax = PassQueueGapM + PassQueueGapS * mine + PassCarLenM;
                // (to START one only: out already, a gap that was long enough does not become a queue as the closing speed grows)
                if (StreetRace && !(passRb == target && passSide < 0)) gapMax = Mathf.Max(gapMax, StreetSlot(mine, headSpeed, headZ, wantRel));
                float bestZ = float.PositiveInfinity, bestV = 0f, bestLat = headLat;
                int n = ts != null ? ts.Obstacles.Count : 0;
                int m = rm != null ? rm.allCars.Count : 0;
                for (int i = 0; i < n + m; i++)
                {
                    Rigidbody rb; Vector3 pos;
                    if (i < n) { rb = ts.Obstacles[i]; if (rb == null) continue; pos = rb.position; }
                    else { var c = rm.allCars[i - n]; if (c == null || c == car || c.Body == null || !c.gameObject.activeInHierarchy) continue; rb = c.Body; pos = c.transform.position; }
                    if (rb == target) continue;
                    Vector3 lo = transform.InverseTransformPoint(pos);
                    if (lo.z <= headZ + 0.5f || lo.z > headZ + gapMax || Mathf.Abs(lo.y) > 4f) continue;
                    float along = Vector3.Dot(rb.linearVelocity, transform.forward);
                    if (along < -1f) continue;                                   // coming at us: the oncoming check below
                    int qi = RoadIndexNear(pos);
                    float lat = Vector3.Dot(pos - path.GetPoint(qi), RightAt(qi));
                    if (Mathf.Abs(lat - headLat) > 2.2f) continue;               // not in that car's lane
                    if (lo.z < bestZ) { bestZ = lo.z; bestV = Mathf.Max(along, 0f); bestLat = lat; }
                }
                if (float.IsPositiveInfinity(bestZ)) break;
                headZ = bestZ; headSpeed = bestV; headLat = bestLat;
                if (headZ > 250f) break;
            }
            // pulled out from a crawl only round a car that is standing for good (a wreck, a jam's stopped car)
            if (mine < PassMinMps && headSpeed > 1.5f) { why = "crawl"; return float.NaN; }
            // ITS TIME: the closing it has, plus what it gains, to a length and the air past the queue's head
            float relDist = Mathf.Max(headZ, 0f) + PassCarLenM + PassReturnAir(mine);
            float v0 = Mathf.Max(mine - headSpeed, 0f);
            float vMax = Mathf.Max(wantRel, v0);
            if (vMax < 0.5f) { why = "nothing to gain"; return float.NaN; }
            // what it gains: PassAccel of closing. (Not raced, PSX_AI_PASS_RIVALPULL=1: a rival pass planned on the
            // closing there is - 0.4 m/s2, the rival pulls too - and a traffic pass on the car's own pull less the faster
            // it goes; aimed at the given-up rival passes, the weave. Held back: the coordinator's 08:30 wrap-up left no
            // matrix for it.)
            bool street = StreetRace;
            // (a street racer counts on what its car pulls here, not on 2 m/s2 at any speed; a rival being passed pulls too)
            float accel = street && (target == null || target.GetComponent<CarController>() == null) ? StreetGain(mine) : PassAccel;
            if (RivalPullOn)
            {
                bool rivalTarget = target != null && target.GetComponent<CarController>() != null;
                accel = rivalTarget ? PassAccelRival : PassAccel * Mathf.Clamp(1f - mine / 50f, 0.3f, 1f);
            }
            float t;
            float t1 = (vMax - v0) / accel, d1 = v0 * t1 + 0.5f * accel * t1 * t1;
            if (d1 >= relDist) t = (-v0 + Mathf.Sqrt(v0 * v0 + 2f * accel * relDist)) / accel;
            else t = t1 + (relDist - d1) / vMax;
            if (t > PassMaxSecs) { why = "long"; return float.NaN; }
            float tOcc = t + PassSwingS;
            float vAvg = headSpeed + relDist / Mathf.Max(t, 0.1f);
            float runM = vAvg * tOcc;
            float margin = float.PositiveInfinity;
            // EVERY ONCOMING CAR up this road (its speed, not only that it is there), and anything standing in the line
            if (ts != null && path != null)
            {
                float myS = nearestIdx * path.spacing + Vector3.Dot(transform.position - path.GetPoint(nearestIdx), path.GetTangent(nearestIdx));
                float total = path.TotalLength;
                for (int i = 0; i < ts.Obstacles.Count; i++)
                {
                    var rb = ts.Obstacles[i];
                    if (rb == null || rb == target) continue;
                    float ahead = ts.ObstacleS.Count == ts.Obstacles.Count ? AheadOnRoad(ts, i, myS) : transform.InverseTransformPoint(rb.position).z;
                    if (ahead > 1e5f) continue;
                    if (!path.HasEnds) { if (ahead > total * 0.5f) ahead -= total; else if (ahead < -total * 0.5f) ahead += total; }
                    if (ahead < -3f || ahead > runM + 900f) continue;
                    int oi = RoadIndexNear(rb.position);
                    float lat = Vector3.Dot(rb.position - path.GetPoint(oi), RightAt(oi));
                    float half = i < ts.ObstacleHalfW.Count ? ts.ObstacleHalfW[i] : 1f;
                    float along = Vector3.Dot(rb.linearVelocity, path.GetTangent(oi));
                    bool otherStream = i < ts.ObstacleDir.Count && ts.ObstacleDir[i] < 0;
                    if (along < -1f && !rb.useGravity)
                    {
                        // coming in the pass's line, or near enough it to move into it (PassLaneBufM); a car in an outer
                        // oncoming lane of a wide street is not met (it held every pass on North Tryon's four lanes)
                        if (Mathf.Abs(lat - line) > half + MyHalfW + PassLaneBuf) continue;
                        float w = -along;
                        float mg = (ahead - runM - w * tOcc) / (vAvg + w);
                        if (mg < margin) { margin = mg; why = "oncoming"; }
                    }
                    else if ((Mathf.Abs(along) <= 1f || rb.useGravity) && (otherStream || Mathf.Abs(lat - line) < half + MyHalfW + 0.5f))
                    {
                        if (Mathf.Abs(lat - line) >= half + MyHalfW + 0.5f) continue;
                        float mg = (ahead - runM - PassStandAirM) / Mathf.Max(vAvg, 1f);
                        if (mg < margin) { margin = mg; why = "standing"; }
                    }
                }
            }
            // THE SIGHT: a car just out of sight at the street's traffic speed (only where traffic can come)
            if (ts != null && ts.Level != TrafficLevels.None)
            {
                float s = SightAhead(out string lim);
                float w = DesignOncomingMps * (street ? style.unseen : 1f);
                // a street racer who sees the whole road ahead counts the cars that are on it (above), not one that is not
                float mg = street && lim == "clear" ? float.PositiveInfinity : lim == "clear" ? (s - runM - w * tOcc) / (vAvg + w) : lim == "end" ? (s - runM) / Mathf.Max(vAvg, 1f)
                         // at the route's turn: done before it, and a car turning in from the side street at a turn's
                         // speed met no sooner (at the street's speed from there it held most passes on CltC2)
                         : lim == "junction" ? Mathf.Min((s - runM) / Mathf.Max(vAvg, 1f), (s - runM - JunctionInMps * tOcc) / (vAvg + JunctionInMps))
                         : (s - runM - w * tOcc) / (vAvg + w);
                if (mg < margin) { margin = mg; why = lim; }
            }
            return margin;
        }
        /// <summary>The pass window for a car this one would pass on <paramref name="line"/>: true when the pass may be
        /// started (or, already this car's pass, go on). Counts the refusal's reason for the harness.</summary>
        bool PassWindowOpen(Rigidbody target, float z, float theirSpeed, float wantRel, float line, bool committed)
        {
            // PSX_AI_PASS_IN_TRAFFIC=0 (not raced; for the coordinator): no pass over the line while the race has traffic
            // (a stage or sanctioned race without traffic keeps them); the rest of the window's lane rules stay
            var tsW = TrafficSystem.Instance;
            if (!PassInTrafficOn && tsW != null && tsW.Level != TrafficLevels.None) { Refuse("off in traffic"); return false; }
            if (!committed && Time.time < passRetryAt) { Refuse("retry"); return false; }
            // judged at most every PassJudgeEveryS for the same car (the answer moves slowly; the cost is per call)
            if (target == winTarget && committed == winCommitted && Time.time - winAt < PassJudgeEveryS) return winOk;
            float mg = PassMargin(target, z, theirSpeed, wantRel, line, out string why);
            bool ok = !float.IsNaN(mg) && mg >= (committed ? PassKeepGap : PassStartGap);
            if (!ok) Refuse(why);
            winTarget = target; winCommitted = committed; winAt = Time.time; winOk = ok;
            LastPassMargin = mg; LastPassWhy = why;
            return ok;
        }
        Rigidbody winTarget; bool winCommitted, winOk; float winAt = -99f;
        const float PassJudgeEveryS = 0.1f;
        /// <summary>For the harness: the last pass window's margin (s; NaN = no pass) and what set it.</summary>
        public float LastPassMargin { get; private set; } = float.NaN;
        public string LastPassWhy { get; private set; } = "";
        static void Refuse(string why)
        {
            PassRefused.TryGetValue(why ?? "?", out int k);
            PassRefused[why ?? "?"] = k + 1;
        }

        /// <summary>May a pass of a rival <paramref name="gap"/> m ahead, at <paramref name="want"/> m/s faster, be
        /// started: done within HeldPassMaxS, the road over that run straight enough to see through, and on a two-way
        /// road nothing coming for the whole of it (the oncoming guard stretched to the pass's own time).</summary>
        bool HeldPassOk(float gap, float want)
        {
            float t = (gap + 10.5f) / Mathf.Max(want, 0.5f);
            if (t > HeldPassMaxS) return false;
            float mine = Mathf.Max(car.forwardSpeed, 5f);
            float run = mine * t;
            var curv = path.curvatures;
            if (curv != null && curv.Length == path.Count)
            {
                int n = Mathf.CeilToInt(Mathf.Min(run, 200f) / path.spacing);
                for (int j = 0; j <= n; j++) if (curv[path.Wrap(nearestIdx + j)] > HeldPassMaxCurv) return false;
            }
            var ts = TrafficSystem.Instance;
            if (ts != null && TwoWayHere(ts) && OncomingAhead(ts, (mine + HeldOncomingMps) * (t + 1.5f))) return false;
            return true;
        }
        /// <summary>Half this car's own width (its collision box), measured once.</summary>
        float myHalfW = -1f;
        float MyHalfW
        {
            get
            {
                if (myHalfW > 0f) return myHalfW;
                myHalfW = HalfWidthOf(car);
                return myHalfW;
            }
        }
        /// <summary>
        /// How far a car reaches across THIS car's road from its centre: its
        /// half-width straight, its half-LENGTH sideways. A rival spun across
        /// the road was passed as if it were 0.9 m wide - by a racer at 152
        /// km/h, into its nose (UptownLoop, the first runs).
        /// </summary>
        float HalfAcrossOf(CarController c)
        {
            var box = c != null ? c.GetComponent<BoxCollider>() : null;
            if (box == null) return HalfWidthOf(c);
            float hw = HalfWidthOf(c);
            float hl = Mathf.Clamp(box.size.z * Mathf.Abs(c.transform.lossyScale.z) * 0.5f, hw, 3f);
            float yaw = Vector3.Angle(Vector3.ProjectOnPlane(c.transform.forward, Vector3.up),
                                      Vector3.ProjectOnPlane(path.GetTangent(nearestIdx), Vector3.up)) * Mathf.Deg2Rad;
            return Mathf.Max(hw, Mathf.Abs(Mathf.Cos(yaw)) * hw + Mathf.Abs(Mathf.Sin(yaw)) * hl);
        }
        static float HalfWidthOf(CarController c)
        {
            var box = c != null ? c.GetComponent<BoxCollider>() : null;
            if (box == null) return 0.9f;
            return Mathf.Clamp(box.size.x * Mathf.Abs(c.transform.lossyScale.x) * 0.5f, 0.6f, 1.2f);
        }
        /// <summary>For the race harness's trail: which side the pass this tick
        /// is planned on (-1 left, +1 right, 0 none) and whether it uses the
        /// verge.</summary>
        public int DebugPassSide { get; private set; }
        public bool DebugOnVerge { get; private set; }
        /// <summary>Is a race on a venue with a paved verge beside the tarmac
        /// (every stage and circuit; a city street has a kerb and a pavement)?</summary>
        bool HasVerge
        {
            get
            {
                if (hasVerge < 0)
                {
                    var def = TrackCatalog.At(RaceHandoff.TrackIndex);
                    hasVerge = def != null && !def.city ? 1 : 0;
                }
                return hasVerge == 1;
            }
        }
        int hasVerge = -1;

        /// <summary>
        /// Nothing SOLID on the line a right-hand pass would drive along the
        /// shoulder - a guard wall run, a tunnel tube, a rock face, a trunk:
        /// the verge strip is drawn everywhere, but a wall can stand 1.1 m past
        /// the tarmac and a tunnel's bore closer. Four car-sized boxes down the
        /// pass, at body height (the gravel and the ground are not the Solid
        /// layer), on the path's own bends.
        /// </summary>
        bool ShoulderClear(float line, float passEnd)
        {
            float half = MyHalfW + 0.08f;
            for (int k = 0; k < 4; k++)
            {
                float along = Mathf.Lerp(-2f, Mathf.Max(passEnd, 8f), k / 3f);
                int j = nearestIdx + Mathf.RoundToInt(along / path.spacing);
                if (path.HasEnds) j = Mathf.Clamp(j, 0, path.Count - 1);
                Vector3 tan = path.GetTangent(j);
                Vector3 r = Vector3.Cross(Vector3.up, tan).normalized;
                Vector3 c = path.GetPoint(j) + r * line + Vector3.up * 0.9f;
                if (Physics.CheckBox(c, new Vector3(half, 0.4f, 2.2f), Quaternion.LookRotation(tan, Vector3.up),
                                     SolidMask, QueryTriggerInteraction.Ignore))
                    return false;
            }
            return true;
        }
        /// <summary>Under this a rival counts as stopped in the road.</summary>
        const float StoppedRacerMps = 4f;
        /// <summary>Closing on a rival ahead faster than this (m/s), it is an
        /// obstacle like traffic (see the stopped list).</summary>
        const float RacerClosingMps = 2f;
        /// <summary>Air added to a pass for the bend it is made in: a car
        /// running the outside of a bend tracks inside its mark on the way in
        /// (Sunset City, rush hour: racers passing on the right of a car on
        /// 15-19 degree left-handers clipped its rear quarter, 1.7 m centre to
        /// centre on a 2.2 m plan).</summary>
        const float BendAirPerDeg = 0.015f, BendAirMaxM = 0.45f;
        readonly System.Collections.Generic.List<Obs> obs = new System.Collections.Generic.List<Obs>(16);
        /// <summary>How far up the road something closed on at this speed is
        /// looked at: 110 m, or its planned stopping distance and 30 m - at
        /// the speeds the field runs now, 110 m is 2.2 s at 50 m/s, half the
        /// stop.</summary>
        /// <summary>Seconds ahead within which a car on the line this racer
        /// is moving to counts as in its way.</summary>
        const float WantedLineS = 3.5f;
        float LookFor(float closing) =>
            Mathf.Clamp(Mathf.Max(closing, 0f) * Mathf.Max(closing, 0f) / (2f * BrakeDecelNow * PlanBrakeShare) + 30f, 110f, FlatOut ? 420f : 260f);

        // ---- cityai round 6 (11-26): THE TRYON STANDSTILL ------------------------------------------------------------
        /// <summary>
        /// ROUND A STANDING CAR AT A CRAWL (PSX_AI_ROUND_STANDING, LAB row RIVALS GO ROUND STOPPED CARS; 0 = round 5).
        /// The left line round a car over the centre line of a two-way road goes through the PASS WINDOW, which judges a
        /// pass made at speed: its sight ends at the next junction zone (a car turning in at 8 m/s), a queue beyond the car
        /// adds to its length (over 6.5 s it is "long"), and a pass given up waits 1.5 s. Behind a car that STANDS (a
        /// wreck, a stopped traffic car, a rival held behind one) within 80 m of a junction that window never opens: the
        /// field stood behind a wreck on South Tryon's two-lane block before West 3rd Street for 40-70 s, each car until
        /// its recovery clock set it on (PC79 exe, seed 0). A driver goes round a broken-down car at a walk when nothing
        /// is coming. So: behind a car under <see cref="RoundBlockMps"/>, this car under <see cref="RoundMineMps"/>, the
        /// left line opens when the whole crawl fits: its run to a length and <see cref="RoundPastM"/> past the head of the
        /// standing queue (at most <see cref="RoundMaxRunM"/>), at <see cref="RoundMps"/> at most, and EVERY car of the
        /// oncoming stream by where it is along the road: a moving one reaches the run's far end no sooner than the crawl
        /// and the swing back plus <see cref="RoundStartGapS"/> (to go on: <see cref="RoundKeepGapS"/>); one standing in
        /// the run shuts it; one standing beyond it is taken to pull away at <see cref="RoundQueuePullMps2"/>. No sight
        /// term: race traffic drives the route's own strip, every car of it is known, and none is born within 6 s of a
        /// racer. While it is over the line it holds the crawl speed, and the file-in brake (round 4) leaves it alone.
        /// </summary>
        public static bool RoundStandingOn = System.Environment.GetEnvironmentVariable("PSX_AI_ROUND_STANDING") != "0";
        const float RoundBlockMps = 4.5f, RoundMineMps = 9f, RoundMps = 8f, RoundAccel = 2f, RoundPastM = 3f, RoundMaxRunM = 60f;
        const float RoundStartGapS = 2f, RoundKeepGapS = 0.6f, RoundQueuePullMps2 = 2.5f, RoundQueueGapM = 14f, RoundJudgeEveryS = 0.1f;
        /// <summary>ON ITS TAIL: a traffic car's centre nearer than this ahead (m; nose to tail is 4.5-4.9) is the car to
        /// deal with until it is this far off again.</summary>
        const float TailNearM = 7f, TailFarM = 11f;
        /// <summary>(cityai round 6) PSX_AI_NO_TAIL_PUSH (LAB row RIVALS OFF TRAFFIC TAILS; 0 = round 5).</summary>
        public static bool NoTailPushOn = System.Environment.GetEnvironmentVariable("PSX_AI_NO_TAIL_PUSH") != "0";
        Rigidbody tailRb;
        /// <summary>Seconds held behind the slow car before the crawl round it may start.</summary>
        const float RoundAfterS = 1f;
        float roundHeld;
        /// <summary>STANDING, AT MOST THIS LONG (s): a racing car under 1 m/s for this long, whatever holds it, is set on
        /// by the recovery (a clear station up its own road, in its lane). The waiting clocks gave a held car 20 s
        /// (stuck) or 40 s (under 12 m of road made). With <see cref="RoundStandingOn"/> only. And the clear
        /// road behind (m) a car nose to tail with a standing one needs to back off it (7 m otherwise).</summary>
        const float RoundHeldMaxS = 8f, RoundBackBehindM = 3.5f, RoundBackMaxM = 2.5f;
        Rigidbody roundTarget, roundPassRb; bool roundCommitted, roundOk; float roundAt = -99f, roundPassUntil = -99f, standHeld;
        /// <summary>Metres up its road from which this car's recovery looks for a clear station (0: from where it is).
        /// Set only while the recovery of a held car runs (RaceManager.RespawnOn reads it).</summary>
        public float RecoveryAheadM { get; private set; }
        /// <summary>Cost meter (the dev tour's &amp;ab6): the avoidance's own time per rival tick, and the crawl judgement's.</summary>
        public static bool CostOn; public static double AvoidMs, RoundJudgeMs; public static long AvoidTicks, RoundJudges;
        static readonly System.Diagnostics.Stopwatch avoidSw = new System.Diagnostics.Stopwatch(), roundSw = new System.Diagnostics.Stopwatch();
        /// <summary>For the harness: crawls round a standing car begun, why the last one was refused, recoveries by the held clock.</summary>
        public int DebugRounds { get; private set; }
        public string DebugRoundWhy { get; private set; } = "";
        public static int RoundsBegun, RoundHeldRecoveries;
        public static readonly System.Collections.Generic.Dictionary<string, int> RoundRefused = new System.Collections.Generic.Dictionary<string, int>();

        /// <summary>May this car start (or, committed, go on) round the standing car <paramref name="target"/>
        /// (<paramref name="z"/> m ahead, <paramref name="tLat"/> m right of the line) on <paramref name="line"/>?</summary>
        bool RoundStandingOpen(Rigidbody target, float z, float tLat, float theirSpeed, float line, bool committed)
        {
            if (target == roundTarget && committed == roundCommitted && Time.time - roundAt < RoundJudgeEveryS) return roundOk;
            string why = "open";
            if (CostOn) roundSw.Restart();
            bool ok = RoundStandingCore(target, z, tLat, theirSpeed, line, committed, ref why);
            if (CostOn) { RoundJudgeMs += roundSw.Elapsed.TotalMilliseconds; RoundJudges++; }
            roundTarget = target; roundCommitted = committed; roundAt = Time.time; roundOk = ok; DebugRoundWhy = why;
            if (!ok) { RoundRefused.TryGetValue(why, out int k); RoundRefused[why] = k + 1; }
            return ok;
        }
        bool RoundStandingCore(Rigidbody target, float z, float tLat, float theirSpeed, float line, bool committed, ref string why)
        {
            var ts = TrafficSystem.Instance;
            var rm = RaceManager.Instance;
            if (ts == null || path == null) { why = "no traffic system"; return false; }
            float mine = Mathf.Max(car.forwardSpeed, 0f);
            float vb = Mathf.Max(theirSpeed, 0f);
            // THE STANDING QUEUE beyond it, in its lane: the crawl takes all of it (the lane past its head is the room back)
            float headZ = z, headLat = tLat;
            int n = ts.Obstacles.Count, m = rm != null ? rm.allCars.Count : 0;
            for (int pass = 0; pass < 6; pass++)
            {
                float bestZ = float.PositiveInfinity, bestLat = headLat;
                for (int i = 0; i < n + m; i++)
                {
                    Rigidbody rb; Vector3 pos;
                    if (i < n) { rb = ts.Obstacles[i]; if (rb == null) continue; pos = rb.position; }
                    else { var c = rm.allCars[i - n]; if (c == null || c == car || c.Body == null || !c.gameObject.activeInHierarchy) continue; rb = c.Body; pos = c.transform.position; }
                    if (rb == target) continue;
                    Vector3 lo = transform.InverseTransformPoint(pos);
                    if (lo.z <= headZ + 0.5f || lo.z > headZ + RoundQueueGapM + PassCarLenM || Mathf.Abs(lo.y) > 4f) continue;
                    if (rb.linearVelocity.sqrMagnitude > RoundBlockMps * RoundBlockMps) continue;       // moving off: not part of what stands
                    int qi = RoadIndexNear(pos);
                    float lat = Vector3.Dot(pos - path.GetPoint(qi), RightAt(qi));
                    if (Mathf.Abs(lat - headLat) > 2.2f) continue;
                    if (lo.z < bestZ) { bestZ = lo.z; bestLat = lat; }
                }
                if (float.IsPositiveInfinity(bestZ)) break;
                headZ = bestZ; headLat = bestLat;
            }
            // ITS RUN AND ITS TIME: to a length and the air past the head, gaining RoundAccel up to the crawl speed
            float relDist = Mathf.Max(headZ, 0f) + PassCarLenM + RoundPastM;
            float vCap = Mathf.Max(RoundMps, vb + 4f);
            float v0 = Mathf.Clamp(mine - vb, 0f, vCap - vb), vMaxR = vCap - vb;
            float t1 = (vMaxR - v0) / RoundAccel, d1 = v0 * t1 + 0.5f * RoundAccel * t1 * t1;
            float t = d1 >= relDist ? (-v0 + Mathf.Sqrt(v0 * v0 + 2f * RoundAccel * relDist)) / RoundAccel : t1 + (relDist - d1) / vMaxR;
            float runM = relDist + vb * t;
            if (runM > RoundMaxRunM) { why = "long"; return false; }
            float tOcc = t + PassSwingS;
            float need = tOcc + (committed ? RoundKeepGapS : RoundStartGapS);
            // EVERY CAR OF THE ONCOMING STREAM, by where it is along this road
            float myS = nearestIdx * path.spacing + Vector3.Dot(transform.position - path.GetPoint(nearestIdx), path.GetTangent(nearestIdx));
            float total = path.TotalLength;
            for (int i = 0; i < n; i++)
            {
                var rb = ts.Obstacles[i];
                if (rb == null || rb == target) continue;
                float ahead = ts.ObstacleS.Count == n ? AheadOnRoad(ts, i, myS) : transform.InverseTransformPoint(rb.position).z;
                if (ahead > 1e5f) continue;
                if (!path.HasEnds) { if (ahead > total * 0.5f) ahead -= total; else if (ahead < -total * 0.5f) ahead += total; }
                if (ahead < -3f || ahead > runM + 400f) continue;
                int oi = RoadIndexNear(rb.position);
                float lat = Vector3.Dot(rb.position - path.GetPoint(oi), RightAt(oi));
                float half = i < ts.ObstacleHalfW.Count ? ts.ObstacleHalfW[i] : 1f;
                float along = Vector3.Dot(rb.linearVelocity, path.GetTangent(oi));
                bool otherStream = i < ts.ObstacleDir.Count && ts.ObstacleDir[i] < 0;
                bool nearLine = Mathf.Abs(lat - line) <= half + MyHalfW + PassLaneBufM;      // in the line, or near enough to move into it
                bool inLine = Mathf.Abs(lat - line) < half + MyHalfW + 0.5f;
                // the standing queue's own cars (on the passed car's side of the line, clear of this car's width) are
                // beside the line: each is taken as it comes up. The pass window counted them as standing IN its line
                // (its 0.5 m buffer is wider than the air a pass leaves), so a queue of two never opened it.
                if (inLine && (lat - line) * (tLat - line) > 0f && Mathf.Abs(lat - line) >= half + MyHalfW + 0.05f) inLine = false;
                if (rb.useGravity)
                {
                    // a wreck resting in the line within the run
                    if (inLine && ahead < runM) { why = "wreck in the line"; return false; }
                }
                else if (along < -1f)
                {
                    if (!nearLine) continue;
                    if (ahead < runM || (ahead - runM) / -along < need) { why = "oncoming"; return false; }
                }
                else if (otherStream)
                {
                    if (!nearLine) continue;
                    // standing (a queue, a car held for a racer): in the run it shuts it; beyond, it may pull away
                    if (ahead < runM + 6f) { why = "standing oncoming"; return false; }
                    if (Mathf.Sqrt(2f * (ahead - runM) / RoundQueuePullMps2) < need) { why = "oncoming queue"; return false; }
                }
                else if (inLine && ahead < runM) { why = "car in the line"; return false; }   // going this way, stopped out in the other lane
            }
            return true;
        }

        /// <summary>(cityai round 6) dev trace only: the car in the way this tick, the two lines round it and why each is shut.</summary>
        public static bool TraceOn;
        [System.NonSerialized] public string DebugBlock = "";   // not a serialized field: nothing in a scene or prefab changes
        public string DebugState => $"stand {standBlockZ:0.0} back {backPhase} tries {backTries} stuck {stuckTimer:0.0} crawl {crawlTimer:0.0} wait {waitHold:0.0} solid {(responder != null && responder.InSolidContact ? 1 : 0)} jz {(InJunctionZone ? 1 : 0)} sight {sightM:0}/{sightWhy} free {lastFreeSpeed:0.0} round {DebugRoundWhy} held {standHeld:0.0} rec {LastRecoveryWhy}";
        void UpdateAvoidance(float dt, out float throttleLift, out float trafficBrake)
        {
            if (TraceOn) DebugBlock = "";
            throttleLift = 0f;
            trafficBrake = 0f;
            standBlockZ = float.PositiveInfinity;
            standPick = float.NaN;
            DebugAimRb = null; DebugAimPick = float.NaN;
            float giveMost = 0f;
            string giveWhy = null;
            // For the harness: the rule behind the most give so far.
            void Why(string what, float lift, float brake)
            {
                float g = Mathf.Max(lift, brake * 2f);
                if (g > giveMost + 1e-4f) { giveMost = g; giveWhy = what; }
            }
            float wanted = 0f;
            float slew = AvoidSlew;
            // ONCOMING TRAFFIC UP THE ROAD: while there is, the give-way below
            // may not take this car across the centreline. It pushed left round
            // the rival ahead whatever was coming, and on Gillespie Gap the
            // fastest rival, in the pack eleven seconds in, met an oncoming BMW
            // head-on at 38.6 m/s.
            float leftLimit = float.NegativeInfinity;
            bool oncomingGuard = false; // (cityai round 4) set only where a car is really coming
            var twoWay = TrafficSystem.Instance;
            if (twoWay != null && TwoWayHere(twoWay) && OncomingAhead(twoWay, OncomingGuardM))
                // ...and with one about to be MET, well into its own lane: held
                // at 1.0 m the racer still lagged its mark by half a metre and
                // met cars with 2.0-2.2 m between centres - every head-on in
                // sixteen measured races (2026-11-02).
            {
                leftLimit = (OncomingNear(twoWay, OncomingNearS) ? OncomingNearInnerM : OwnLaneInnerM) - lineOffset;
                oncomingGuard = true;
            }
            // A ROAD ITS OWN MAP CALLS ONE-WAY, with the race strip's oncoming stream on it all the same (the strip lays
            // oncoming lanes along the whole route: CltC2 at MEDIUM, 12 such meets in a race): those cars are met as
            // oncoming cars, right of the line (aipass, PASS WINDOW)
            else if (PassWindowOn && twoWay != null && twoWay.TwoWay && path.Routed && !TwoWayHere(twoWay) && OncomingAhead(twoWay, OncomingGuardM))
            {
                leftLimit = (OncomingNear(twoWay, OncomingNearS) ? OncomingNearInnerM : OwnLaneInnerM) - lineOffset;
                oncomingGuard = true;
            }
            // THE PASS WINDOW's lane (aipass): with traffic on a two-way road, not over the line without a pass that
            // holds - where it cannot see far enough to be there (a car at the street's speed would meet it within
            // PassStartGapS and the swing back), or a pass was just given up
            bool windowRoad = PassWindowOn && twoWay != null && TwoWayHere(twoWay) && twoWay.Level != TrafficLevels.None && !OnDeck;
            if (windowRoad && float.IsNegativeInfinity(leftLimit) && Mathf.Abs(openLine) < 0.1f)
            {
                float needSee = (Mathf.Max(car.forwardSpeed, 0f) + DesignOncomingMps) * (PassStartGap + PassSwingS);
                if (StreetRace) needSee = (Mathf.Max(car.forwardSpeed, 0f) + DesignOncomingMps * Mathf.Max(style.unseen, 0.3f)) * (PassStartGap + PassSwingS);
                if (Time.time < passRetryAt || SightAhead(out _) < needSee) leftLimit = OwnLaneInnerM - lineOffset;
            }
            DebugLeftLimit = leftLimit;
            // (cityai round 4) THE PACK FILES IN. With oncoming traffic within the guard, the limit above holds the
            // TARGET right of the line, but a car squeezed by a rival alongside drifts off its target: Tryon MEDIUM seed 2,
            // both arms, a rival at 94 km/h four-wide, its target 1.5 m right of the line, its centre at +0.5 m (body over
            // the line) into oncoming traffic. Body edge within FileInAirM of the line with something coming: lift and
            // brake (harder with a racer alongside on the right, the squeeze) until it is back in its lane behind it.
            FilingIn = false;
            // only with a car really coming (not the pass window's short-sight limit), and only while moving: at a
            // crawl it lifts nothing, so a stopped car can still steer back in (H6 seed 0: five rivals stood 20 s 'file in')
            if (PackFileInOn && oncomingGuard && car.forwardSpeed > FileInMinMps && path != null && !(RoundStandingOn && Time.time < roundPassUntil))
            {
                fileInSw.Restart(); FileInLooks++;
                Vector3 prr = Vector3.Cross(Vector3.up, path.GetTangent(nearestIdx)).normalized;
                float myLatNow = Vector3.Dot(transform.position - path.GetPoint(nearestIdx), prr);
                float edgeAir = myLatNow - MyHalfW;
                if (edgeAir < FileInAirM)
                {
                    bool squeezed = false;
                    var rmS = RaceManager.Instance;
                    if (rmS != null)
                        foreach (var o in rmS.allCars)
                        {
                            if (o == null || o == car || !o.gameObject.activeInHierarchy) continue;
                            Vector3 lo = transform.InverseTransformPoint(o.transform.position);
                            if (lo.x > 0.5f && lo.x < 3.2f && Mathf.Abs(lo.z) < 5f) { squeezed = true; break; }
                        }
                    FilingIn = true;
                    DropIn(squeezed ? 0.5f : 0.25f, ref throttleLift, ref trafficBrake);
                    FileInBand++;
                    Why("file in", throttleLift, trafficBrake);
                }
                FileInMs += fileInSw.Elapsed.TotalMilliseconds;
            }
            bool passApproved = false;
            var rm = RaceManager.Instance;
            if (rm != null)
            {
                var others = rm.allCars;
                for (int i = 0; i < others.Count; i++)
                {
                    var other = others[i];
                    if (other == null || other == car || !other.gameObject.activeInHierarchy) continue;   // a towed wreck is gone

                    Vector3 local = transform.InverseTransformPoint(other.transform.position);
                    if (OtherFloor(local)) continue;
                    // Only cars AHEAD. Reacting to a car alongside or behind turns
                    // every side-by-side moment into a swerve, and reacting to one
                    // behind hands the lead car's line to whoever is chasing it.
                    if (local.z < 1.5f || local.z > AvoidLookM) continue;
                    if (Mathf.Abs(local.x) > (OnDeck ? DeckLaneM : AvoidWidthM)) continue;

                    float closeness = 1f - local.z / AvoidLookM;      // 0 far, 1 touching
                    // Push away from the side they are on. Dead ahead resolves
                    // left, arbitrarily but consistently — a car that dithered
                    // between the two would weave.
                    float dir = local.x >= 0f ? -1f : 1f;
                    // With traffic on a two-way road (PASS WINDOW): a rival dead ahead resolves RIGHT, and the dodge
                    // stays in this car's own lane (the left was a dodge toward the oncoming lane: a 180SX dodging a
                    // rival at 99 km/h under full braking slid 2 m past its mark over the line, into a taxi, Tryon)
                    if (windowRoad && Mathf.Abs(local.x) < 0.3f) dir = 1f;
                    if (LaneLookOn && !OldRules && !DodgeSideFree(dir, closeness, other) && DodgeSideFree(-dir, closeness, other) && (dir < 0f || leftLimit < -AvoidMaxM * closeness))
                    { dir = -dir; DodgesTurned++; }
                    float pull = dir * AvoidMaxM * closeness;
                    if (windowRoad && pull < 0f) pull = Mathf.Max(pull, OwnLaneInnerM + DodgeLaneAirM - lineOffset);
                    // Held on this side of the centreline with something coming:
                    // what it cannot steer round, it slows for.
                    bool held = pull < leftLimit;
                    if (held) pull = leftLimit;
                    if (Mathf.Abs(pull) > Mathf.Abs(wanted)) wanted = pull;

                    float closing = car.forwardSpeed - other.forwardSpeed;
                    if (closing > 0.5f)
                        throttleLift = Mathf.Max(throttleLift,
                            closeness * Mathf.Clamp01(closing / (held ? 4f : 8f)));
                    Why("racer", throttleLift, trafficBrake);
                    // NOT INTO ITS TAIL (airace2, 12-25; RIVALS LEAVE ROOM): under RacerClosingMps the lift above is a sixth of the
                    // gas and nothing brakes, so a rival held behind another racer rolled onto its bumper at 7 km/h, again and
                    // again (15 taps on the player's car in one race of Little Switzerland). In line behind it, a metre of air
                    // stays between them, and it closes up no faster than it can still take off.
                    if (SideBySideOn && !OldRules && PlaceOn && !OnDeck && car.forwardSpeed > 3f &&
                        Mathf.Abs(local.x) < HalfAcrossOf(other) + MyHalfW - 0.15f)
                    {
                        float air = local.z - TailTouchM - TailAirM - (TeamRace.Mate(car) && other == RaceManager.Instance.playerCar ? 2f * MateAirM : 0f);
                        float over = closing - (air > 0f ? Mathf.Sqrt(2f * TailEaseMps2 * air) : -0.4f);
                        if (over > 0f)
                        {
                            throttleLift = Mathf.Max(throttleLift, Mathf.Clamp01(0.4f + over));
                            if (over > 0.5f) trafficBrake = Mathf.Max(trafficBrake, Mathf.Clamp(0.2f * over, 0.1f, 0.7f));
                            TailKeptS += dt;
                            Why("its tail", throttleLift, trafficBrake);
                        }
                    }
                }
            }

            // TRAFFIC (TrafficSystem), 2026-09-26: "I don't like how often AI
            // crashes into traffic. They should slow down or drive around."
            // It used to be the racers' rule seen from further off: always
            // pass on the LEFT, whatever was coming the other way, and brake
            // only once the lift passed 0.7 - 0.45 of pedal at most, with no
            // stopping distance in it. So a racer swung out round a car in
            // its lane straight into the oncoming one, or ran up the back of
            // it at 20 m/s closing.
            //
            // Now, in the ROAD's frame (metres right of the centreline, the
            // frame the lanes are drawn in): the nearest car in this racer's
            // corridor is the one to deal with; each side of it is a line to
            // pass on if it is on the tarmac and nothing else - oncoming
            // traffic above all - stands in that line before the pass is done;
            // the nearer clear line wins (left first, North American style,
            // when both are); and when neither is clear the racer FOLLOWS -
            // brakes to hold station behind it, with the stopping distance
            // worked out, until a line opens.
            var traffic = TrafficSystem.Instance;
            // A RIVAL STOPPED IN THE ROAD - retired, or crawling out of a
            // spin - is furniture the racer loop above only sees 14 m out,
            // 0.7 s at 70 km/h: NC 226A, a rival passed a retired Supra at 21
            // m/s with 0.9 m between centres. It joins the traffic here, with
            // the look distance, the pass lines and the stopping distance.
            stopped.Clear();
            stoppedHalf.Clear();
            stoppedWant.Clear();
            bool heldTwoWay = twoWay != null && TwoWayHere(twoWay);
            if (rm != null)
                for (int i = 0; i < rm.allCars.Count; i++)
                {
                    var o = rm.allCars[i];
                    if (o == null || o == car || o.Body == null || !o.gameObject.activeInHierarchy) continue;
                    Vector3 lo0 = transform.InverseTransformPoint(o.transform.position);
                    if (OtherFloor(lo0)) continue;
                    // In a deck only a car IN THIS LANE, ahead, is in the way:
                    // the down lane is 2.4 m over and a racer creeping round the
                    // roof loop is not parked.
                    if (OnDeck && (lo0.z < -2f || Mathf.Abs(lo0.x) > DeckLaneM)) continue;
                    var op = rm.GetProgress(o);
                    // ...and a rival this car is CLOSING on, up the road: in a
                    // queue behind traffic the one in front brakes, and the
                    // racer loop's 14 m look is 0.6 s at the 24 m/s one came
                    // up on it at (Blue Ridge and Sunset City, rush hour: rivals
                    // into each other and into the player, over the line,
                    // five times in two races). Here it gets the look, the pass
                    // lines and the stopping distance traffic gets.
                    bool closingOnIt = false;
                    if (car.forwardSpeed - o.forwardSpeed > RacerClosingMps)
                    {
                        Vector3 lo = transform.InverseTransformPoint(o.transform.position);
                        closingOnIt = lo.z > 1.5f && lo.z < LookFor(car.forwardSpeed - o.forwardSpeed) && Mathf.Abs(lo.x) < 6f;
                    }
                    // HELD BEHIND IT (PSX_AI_PASS_ONCOMING): in this lane, near, slower than this car would go
                    float heldWant = 0f;
                    // ...on a TWO-WAY road only (the owner's ask is the oncoming lane); a multi-lane one-way freeway keeps
                    // its racers' rule (held passes there at 180 km/h swung a pack about: UptownLoop, 11-17)
                    if (PassOncoming && heldTwoWay && !OnDeck && !closingOnIt && op != null && !op.retired && !op.finished)
                    {
                        Vector3 lh = transform.InverseTransformPoint(o.transform.position);
                        float want = lastFreeSpeed - o.forwardSpeed;
                        if (lh.z > 3f && lh.z < HeldLookM && Mathf.Abs(lh.x) < HeldLaneM && want > HeldMarginMps)
                        {
                            bool ok;
                            if (PassWindowOn)
                            {
                                // THE PASS WINDOW, on the line round it (its lat in this car's road frame)
                                int hi = path.NearestIndex(o.transform.position, nearestIdx);
                                float hLat = Vector3.Dot(o.transform.position - path.GetPoint(hi), RightAt(hi));
                                float hLine = hLat - HalfAcrossOf(o) - PassAir(want) - MyHalfW;
                                bool committedH = passRb == o.Body && passSide < 0;
                                ok = PassWindowOpen(o.Body, lh.z, o.forwardSpeed, want, hLine, committedH);
                                if (!ok && committedH) passRetryAt = Time.time + PassRetrySecs;
                            }
                            else ok = (countedPass == o.Body && float.IsNegativeInfinity(leftLimit)) || HeldPassOk(lh.z, want);   // oncoming near: the pass is given up (back to the lane)
                            if (ok) heldWant = want;
                        }
                    }
                    if ((op != null && op.retired) || Mathf.Abs(o.forwardSpeed) < (OnDeck ? DeckStoppedMps : StoppedRacerMps) || closingOnIt || heldWant > 0f)
                    {
                        stopped.Add(o.Body);
                        stoppedHalf.Add(HalfAcrossOf(o));
                        stoppedWant.Add(heldWant);
                    }
                }
            DebugPassSide = 0;
            DebugOnVerge = false;
            // Where this car's CENTRE may go: on the tarmac with a little air
            // to the edge on an ordinary line; onto the paved verge only on
            // the right and only to pass (usedVerge, the clamp at the end).
            float myHalf = MyHalfW;
            float roadHalfW = RoadHalfHere();
            float tarmacEdge = Mathf.Max(0.5f, roadHalfW - myHalf - EdgeAirM);
            float vergeEdge = HasVerge ? Mathf.Max(tarmacEdge, roadHalfW + VergeSideM - myHalf) : tarmacEdge;
            bool usedVerge = false;
            int nTraffic = traffic != null ? traffic.Obstacles.Count : 0;
            obs.Clear();
            if (nTraffic + stopped.Count > 0)
            {
                Vector3 myRight = Vector3.Cross(Vector3.up, path.GetTangent(nearestIdx)).normalized;
                float myLat = Vector3.Dot(transform.position - path.GetPoint(nearestIdx), myRight);
                float edge = Mathf.Max(0.5f, RoadHalfHere() - EdgeMarginM);
                float mySpeed = car.forwardSpeed;
                obs.Clear();
                bool roadS = traffic != null && traffic.ObstacleS.Count == nTraffic;
                float myS = nearestIdx * path.spacing + Vector3.Dot(transform.position - path.GetPoint(nearestIdx), path.GetTangent(nearestIdx));
                for (int i = 0; i < nTraffic + stopped.Count; i++)
                {
                    var rb = i < nTraffic ? traffic.Obstacles[i] : stopped[i - nTraffic];
                    if (rb == null) continue;
                    Vector3 local = transform.InverseTransformPoint(rb.position);
                    if (OtherFloor(local)) continue;
                    // ON ANOTHER LEG of the road (OncomingAhead): the car on the
                    // far side of a switchback stood "in the pass line" here.
                    if (i < nTraffic && roadS)
                    {
                        float ds = AheadOnRoad(traffic, i, myS);
                        if (!path.HasEnds)
                        {
                            float tot = path.TotalLength;
                            if (ds > tot * 0.5f) ds -= tot; else if (ds < -tot * 0.5f) ds += tot;
                        }
                        if (Mathf.Abs(ds - local.z) > OtherLegM + OtherLegShare * Mathf.Abs(ds)) continue;
                    }
                    float along = Vector3.Dot(rb.linearVelocity, transform.forward);
                    float closing = mySpeed - along;
                    // Three seconds of closing, to 110 m: a rival closing at 22
                    // m/s on a car that then brake-checked it (a Braker, 70 m
                    // ahead) saw it 66 m out and hit it (Gillespie Gap, 2026-09-27).
                    // (street racers look past the car they are tucked behind: is the line beside it any freer?)
                    float lookMin = StreetRace ? StreetLookMinM : AvoidLookM;
                    float look = Mathf.Clamp(AvoidLookM + Mathf.Max(closing, 0f) * 3.2f, lookMin, Mathf.Max(lookMin, LookFor(closing)));
                    // From 6 m back: a car level with this one is part of the
                    // pass until it is behind (see ALONGSIDE below).
                    if (local.z < -6f || local.z > look) continue;
                    int oi = path.NearestIndex(rb.position, nearestIdx);
                    Vector3 r = Vector3.Cross(Vector3.up, path.GetTangent(oi)).normalized;
                    float lat = Vector3.Dot(rb.position - path.GetPoint(oi), r);
                    float oh = i < nTraffic
                        ? (i < traffic.ObstacleHalfW.Count ? traffic.ObstacleHalfW[i] : 1.0f)
                        : stoppedHalf[i - nTraffic];
                    // The oncoming STREAM, moving or queued (OncomingAhead).
                    bool otherStream = i < nTraffic && i < traffic.ObstacleDir.Count && traffic.ObstacleDir[i] < 0;
                    float wantPass = i >= nTraffic ? stoppedWant[i - nTraffic] : 0f;
                    obs.Add(new Obs { z = local.z, lat = lat, closing = closing, half = oh, oncoming = along < -1f || otherStream, rb = rb,
                                      want = wantPass, held = wantPass > 0f, traffic = i < nTraffic });
                }

                // The one to deal with: the nearest ahead, in this corridor.
                int block = -1, passBlock = -1;
                bool sawSlowBlock = false;   // (round 6) held behind a slow car this tick
                Rigidbody tailSeen = null;
                for (int i = 0; i < obs.Count; i++)
                {
                    var o = obs[i];
                    // In this car's corridor - OR in the lane it will come back
                    // to. Out passing, the next car up its own lane was in
                    // neither the corridor nor anything else: the racer dropped
                    // back in behind the first car at 150 km/h and met the second
                    // at 30 m/s closing (Blowing Rock, twice). Now that car is
                    // the one to deal with: stay out and take it too, or follow.
                    if (o.z < 1.5f) continue;
                    float reach = o.half + myHalf + CorridorAirM;
                    if (Mathf.Abs(o.lat - myLat) >= reach && Mathf.Abs(o.lat - lineOffset) >= reach && !AcrossItsNose(o.lat, o.z, o.closing, o.oncoming, myLat)) continue;
                    // Not closing on it: not in the way - unless both stand.
                    // Stopped behind a stopped car, nothing was closing, so
                    // nothing was the block: no line round it was looked for,
                    // the car crept up on it, braked, crept again, and ended
                    // nose to tail, too close to steer out, until the recovery
                    // put it back (owner, 2026-11-02: "cars just stop and never
                    // reverse to make room to drive around").
                    bool bothStand = mySpeed < StandBlockMps && o.rb != null && o.rb.linearVelocity.sqrMagnitude < 1f;
                    // (round 6) and a TRAFFIC car crawling just ahead of this one at a crawl: it flickered between the block
                    // and nothing every tick (full throttle, brake, full throttle) and no line round it was held. Not a
                    // rival: the grid pulls away together at these speeds.
                    bool slowPair = RoundStandingOn && o.traffic && mySpeed < RoundMineMps && o.z < 25f && o.rb != null && !o.oncoming &&
                                    o.rb.linearVelocity.sqrMagnitude < RoundBlockMps * RoundBlockMps;
                    // (round 6) and a traffic car this car is ON THE TAIL OF: at a matched speed nothing was closing, so it
                    // was nobody's block and the rival sat on the throttle against its tail for seconds (10.2 m/s, the
                    // traffic car's own bend speed, through the West 3rd Street junction: the knock that wrecked it)
                    bool onTail = NoTailPushOn && o.traffic && !o.oncoming && o.rb != null &&
                                  (o.z < TailNearM || (o.rb == tailRb && o.z < TailFarM));
                    if (onTail) tailSeen = o.rb;
                    if (o.closing <= 0.3f && !bothStand && !o.held && !slowPair && !onTail) continue;
                    if (block < 0 || o.z < obs[block].z) block = i;
                    if (o.rb != null && o.rb == passRb) passBlock = i;
                }
                // THE CAR IT IS PASSING stays the one to deal with while it is in the way and no more than
                // PassKeepBlockM further than the nearest (PASS WINDOW): two cars side by side in the lanes either side
                // of this car's line swapped as the nearest every few ticks, and the racer swapped between a pass and
                // the follow brake with them (Tryon, MEDIUM)
                if (PassWindowOn && passBlock >= 0 && block >= 0 && passBlock != block && obs[passBlock].z < obs[block].z + PassKeepBlockM)
                    block = passBlock;
                if (block >= 0)
                {
                    var bo = obs[block];
                    standBlockZ = bo.rb != null && bo.rb.linearVelocity.sqrMagnitude < 1f ? bo.z : float.PositiveInfinity;
                    standBlockLat = bo.lat;
                    standBlockOncoming = bo.oncoming;
                    if (!float.IsPositiveInfinity(standBlockZ)) { standSeenZ = standBlockZ; standSeenAt = Time.time; }
                    // How far the pass runs: to the car, and a car's length
                    // and a second past it at the speed we pass it at.
                    float passEnd = bo.z + 6f + Mathf.Max(bo.closing, 3f) * 1f;
                    // A HELD pass runs as long as it takes at the speed this car would pass at: its own metres until
                    // it is a car's length by (oncoming cars are met within THAT, not within the gap)
                    if (bo.held) passEnd = Mathf.Max(passEnd, Mathf.Min(HeldPassMaxS, (bo.z + 10.5f) / Mathf.Max(Mathf.Max(bo.closing, bo.want), 1f)) * Mathf.Max(mySpeed, 5f));
                    int bendTo = nearestIdx + Mathf.Max(2, Mathf.RoundToInt(Mathf.Max(passEnd, 20f) / path.spacing));
                    if (path.HasEnds) bendTo = Mathf.Min(bendTo, path.Count - 1);
                    float bendDeg = Mathf.Abs(Vector3.SignedAngle(path.GetTangent(nearestIdx), path.GetTangent(bendTo), Vector3.up));
                    float air = PassAir(bo.closing) + Mathf.Min(bendDeg * BendAirPerDeg, BendAirMaxM);
                    // MEETING an oncoming car: more air than passing one. At
                    // PassAir's 0.8 the line was 2.7 m off its centre, the car
                    // lagged its mark by half a metre and met it with 2.0-2.2 m
                    // between centres - a head-on at 10-33 m/s (Gillespie,
                    // Blue Ridge, Blowing Rock: every head-on measured).
                    if (bo.oncoming) air = Mathf.Max(air, OncomingMeetAirM);
                    // THE PASS WINDOW (aipass): the left line over the centreline of a two-way road only through it
                    bool overLeftNow = false, winLeftNow = false, roundNow = false;
                    string clearWhy = "";
                    bool Clear(float line, bool isLeft = false)
                    {
                        clearWhy = "";
                        // On the tarmac - or, on the right, the paved verge.
                        if (line < -tarmacEdge || line > vergeEdge) { clearWhy = "off-road"; return false; }
                        if (isLeft && overLeftNow) { if (!winLeftNow) { clearWhy = "window"; return false; } }
                        // Not over our own lane's inner edge with anything
                        // coming (leftLimit): that pass waits, and we follow.
                        else if (line - lineOffset < leftLimit) { clearWhy = "left-limit"; return false; }
                        for (int i = 0; i < obs.Count; i++)
                        {
                            if (i == block) continue;
                            var o = obs[i];
                            if (Mathf.Abs(o.lat - line) >= o.half + myHalf + air) continue;
                            // (round 6) already out at this line or beyond it: a car level with this one or behind its nose,
                            // on the side it came from and clear of its body, is BESIDE it, not in the line (two rivals side
                            // by side behind the staged wreck each held the other's line: the Civic, out in the clear at
                            // -1.0, stood 8 s for the 180SX 2 m behind its nose)
                            if (RoundStandingOn && !o.oncoming && o.z < 2f && Mathf.Abs(o.lat - myLat) >= o.half + myHalf + 0.05f &&
                                (isLeft ? myLat <= line + 0.3f && o.lat > myLat : myLat >= line - 0.3f && o.lat < myLat)) continue;
                            // An oncoming car is met sooner than it stands: it
                            // comes to us while we go to it. Anything within
                            // the pass, meeting point included, blocks the line.
                            float meet = o.oncoming ? o.z * mySpeed / Mathf.Max(mySpeed + Mathf.Abs(o.closing - mySpeed), 1f) : o.z;
                            if (meet > -3f && meet < passEnd + (o.oncoming ? 25f : 0f)) { clearWhy = TraceOn ? "car:" + (o.rb != null ? o.rb.name : "?") + "@" + o.z.ToString("0") : o.oncoming ? "oncoming car" : o.traffic ? "car" : "rival"; return false; }
                        }
                        return true;
                    }
                    // Round the car that is THERE: both half-widths and the air
                    // for this closing speed (a rival that passed a car pulled
                    // onto the verge 1.9 m centre to centre clipped it at 20 m/s
                    // on NC 226A - that was 0.1 m of air; this is 0.3-0.8).
                    float left = bo.lat - bo.half - air - myHalf;
                    float right = bo.lat + bo.half + air + myHalf;
                    if (bo.oncoming) right = KeepRightLine(right, leftLimit, block, passEnd, air, tarmacEdge);   // KEEP RIGHT FOR ONCOMING CARS (AIDriver.Street.cs)
                    overLeftNow = PassWindowOn && heldTwoWay && !OnDeck && !bo.oncoming && left - myHalf < OverLineM;
                    if (overLeftNow)
                    {
                        bool committedB = passRb == bo.rb && passSide < 0;
                        float theirs = mySpeed - bo.closing;
                        winLeftNow = PassWindowOpen(bo.rb, bo.z, theirs, Mathf.Max(bo.want, lastFreeSpeed - theirs), left, committedB);
                        // a pass this car was swinging out for, given up: back in, and a wait before the next try
                        if (!winLeftNow && committedB) passRetryAt = Time.time + PassRetrySecs;
                        // (round 6) ROUND A STANDING CAR AT A CRAWL: the window above is for a pass at speed. Only once
                        // this car has been held behind it for RoundAfterS (the grid pulling away is not a queue).
                        if (RoundStandingOn && bo.rb != null && mySpeed < RoundMineMps &&
                            bo.rb.linearVelocity.sqrMagnitude < RoundBlockMps * RoundBlockMps)
                        {
                            sawSlowBlock = true; roundHeld += dt;
                            bool mineAlready = roundPassRb == bo.rb && Time.time < roundPassUntil;
                            if (!winLeftNow && (roundHeld >= RoundAfterS || mineAlready))
                            {
                                winLeftNow = RoundStandingOpen(bo.rb, bo.z, bo.lat, theirs, left, mineAlready);
                                roundNow = winLeftNow;
                            }
                        }
                    }
                    // ...and nothing SOLID down it either: a city route's
                    // "road" can be both carriageways with a median between,
                    // and a racer passed a spun rival at 120 km/h along the
                    // median's barrier, into it (UptownLoop).
                    bool leftOk = Clear(left, true);
                    string whyL = clearWhy;
                    if (leftOk && !ShoulderClear(left, passEnd)) { leftOk = false; whyL = "shoulder"; }
                    // THE RIGHT-HAND SIDE, on the shoulder where the tarmac runs
                    // out: only past a car going OUR way (a car coming at us in
                    // our lane is dodged, not passed, and the tarmac is enough
                    // for that), only where the verge is wide enough for this
                    // car's width - Clear() holds the line to vergeEdge - and
                    // only with nothing solid standing on it.
                    bool rightOnVerge = right > tarmacEdge;
                    bool rightOk = Clear(right);
                    string whyR = clearWhy;
                    if (rightOk && rightOnVerge && !(!bo.oncoming && ShoulderClear(right, passEnd))) { rightOk = false; whyR = "verge-shoulder"; }
                    if (bo.oncoming && bo.lat + bo.half + air + myHalf - lineOffset < leftLimit) CountKeepRight(bo.rb, rightOk);
                    // CROSSING ITS NOSE: a line on the far side of the car
                    // from where this racer is, taken only if the move across
                    // is done well before the car is reached.
                    float tReach = Mathf.Max(bo.z - 4.5f, 0f) / Mathf.Max(bo.closing, 0.3f);
                    float sideNow = myLat - bo.lat;
                    if (leftOk && sideNow > 0.3f && Mathf.Abs(left - myLat) / LateralRateMps > tReach * 0.6f) { leftOk = false; whyL = "nose"; }
                    if (rightOk && sideNow < -0.3f && Mathf.Abs(right - myLat) / LateralRateMps > tReach * 0.6f) { rightOk = false; whyR = "nose"; }
                    float pick = float.NaN;
                    // The side already chosen for THIS car, while it is clear.
                    if (passRb != null && passRb == bo.rb && passSide != 0 && (passSide < 0 ? leftOk : rightOk))
                        pick = passSide < 0 ? left : right;
                    else if (leftOk && rightOk && StreetRace && traffic != null)
                        pick = LineWorth(traffic, left, myLat) - (overLeftNow ? 1f : 0f) >= LineWorth(traffic, right, myLat) ? left : right;
                    else if (leftOk && rightOk)
                        pick = Mathf.Abs(left - myLat) <= Mathf.Abs(right - myLat) + 0.5f ? left : right;
                    else if (leftOk) pick = left;
                    else if (rightOk) pick = right;
                    // A LINE FURTHER OVER (street racers): both lines beside the car ahead are shut, by the car beside it on a
                    // street of several lanes: past THAT one too, while the way across is clear. This side of the centre
                    // line only; over it the pass window alone decides.
                    if (float.IsNaN(pick) && !bo.oncoming && StreetRace && traffic != null)
                    {
                        float bestCost = float.PositiveInfinity;
                        for (int i = 0; i < obs.Count; i++)
                        {
                            var o = obs[i];
                            if (i == block || o.oncoming || o.z < -4f || o.z > passEnd) continue;
                            for (int sd = -1; sd <= 1; sd += 2)
                            {
                                float ln = o.lat + sd * (o.half + air + myHalf);
                                if (Mathf.Abs(ln - myLat) > FarMostM) continue;
                                if (heldTwoWay && ln - myHalf < OverLineM) continue;
                                if (ln < -tarmacEdge || ln > tarmacEdge || Mathf.Abs(ln - bo.lat) < bo.half + myHalf + air - 0.02f) continue;
                                if (!Clear(ln) || !CrossingClear(myLat, ln, myHalf) || !ShoulderClear(ln, passEnd)) continue;
                                float cost = -LineWorth(traffic, ln, myLat);
                                if (!float.IsNaN(farLine) && Time.time < farUntil && Mathf.Abs(ln - farLine) < FarKeepM) cost -= 1f;
                                if (cost >= bestCost) continue;
                                bestCost = cost; pick = ln;
                            }
                        }
                        if (!float.IsNaN(pick))
                        {
                            if (float.IsNaN(farLine) || Time.time > farUntil) FarLines++;
                            farLine = pick; farUntil = Time.time + 0.6f;
                        }
                    }
                    if (!float.IsNaN(pick))
                    {
                        passApproved = overLeftNow && winLeftNow && pick == left;
                        if (roundNow && pick == left)
                        {
                            // (round 6) the crawl is this car's until it is by: held through the moment it is level
                            if (roundPassRb != bo.rb || Time.time > roundPassUntil) { DebugRounds++; RoundsBegun++; }
                            roundPassRb = bo.rb; roundPassUntil = Time.time + 1.5f;
                        }
                        DebugPassSide = pick < bo.lat ? -1 : 1;
                        // the harness's pass: a candidate until the car has really moved out for it (end of tick)
                        candPass = bo.rb; candSide = DebugPassSide; candHeld = bo.held;
                        candOncoming = DebugPassSide < 0 && twoWay != null && TwoWayHere(twoWay);
                        candOver = candOncoming && pick == left && left - myHalf < OverLineM;
                        passRb = bo.rb;
                        passSide = DebugPassSide;
                        if (pick > tarmacEdge) { usedVerge = true; DebugOnVerge = true; }
                    }
                    else { passRb = null; passSide = 0; }
                    float tightPick = pick;
                    bool wide = PassWide && StreetRace && !float.IsNaN(pick) && !bo.oncoming;
                    if (wide) pick = WiderLine(pick, bo.lat, bo.half, block, passEnd, leftLimit, tarmacEdge, heldTwoWay, myHalf);   // PASS WITH ROOM (AIDriver.Street.cs)
                    standPick = pick;
                    DebugAimRb = bo.rb; DebugAimPick = pick;
                    if (TraceOn)
                        DebugBlock = $"{(bo.rb != null ? bo.rb.name : "?")} z {bo.z:0.0} lat {bo.lat:0.0} cl {bo.closing:0.0} v {(bo.rb != null ? bo.rb.linearVelocity.magnitude : 0f):0.0}{(bo.oncoming ? " onc" : "")}{(bo.held ? " held" : "")}" +
                                     $" | me {myLat:0.0} | L {left:0.0} {(leftOk ? "ok" : "no:" + whyL)} R {right:0.0} {(rightOk ? "ok" : "no:" + whyR)}" +
                                     $" | win {(overLeftNow ? (winLeftNow ? "open" : "shut:" + LastPassWhy + " " + LastPassMargin.ToString("0.0")) : "n/a")} | pick {pick:0.0} | lim {leftLimit:0.0} tarmac {tarmacEdge:0.0} verge {vergeEdge:0.0}";

                    // Time to be beside it versus time to reach it: if the
                    // move will not be made in time, brake for the gap too.
                    float gap = bo.z - 4.5f;
                    float need = FollowNeed(mySpeed);
                    float stopBrake = 0f;
                    if (bo.closing > 0.3f)
                    {
                        float room = Mathf.Max(gap - need, 0.5f);
                        // Planned on two-thirds of the brakes: the car ahead may
                        // brake too, and a stop planned on all of them has none
                        // left for that.
                        stopBrake = Mathf.Clamp01(bo.closing * bo.closing / (2f * room) / (BrakeDecelNow * FollowShare));
                    }
                    if (!float.IsNaN(pick))
                    {
                        // Already further out than the line, on the side it
                        // passes: stay out (PassHoldOutM at most) until by.
                        float aim = pick;
                        if (pick < bo.lat && myLat < pick) aim = Mathf.Max(myLat, pick - PassHoldOutM);
                        else if (pick > bo.lat && myLat > pick) aim = Mathf.Min(myLat, pick + PassHoldOutM, vergeEdge);
                        if (wide) aim = Mathf.Clamp(aim, Mathf.Min(pick, WideEdgeM - tarmacEdge), Mathf.Max(pick, tarmacEdge - WideEdgeM));
                        wanted = aim - lineOffset;
                        slew = TrafficSlew;
                        float lateralLeft = Mathf.Max(0f, bo.half + myHalf + air - Mathf.Abs(bo.lat - myLat));
                        float tSide = lateralLeft / LateralRateMps;
                        float tHit = gap / Mathf.Max(bo.closing, 0.3f);
                        // (round 6) clear of it across the road with the pass's own air: nothing left to be late for. Nose
                        // past its tail (gap under 0) the time to reach it was negative, so a car going by at a crawl got the
                        // brake and six tenths off the throttle and crept the car's length at 0.3 m/s (the Viper beside the
                        // staged wreck, seed 0: 7 s for 3 m, then its recovery).
                        // ...and nose past its tail with the two bodies clear of each other across the road (short of the
                        // pass's air by centimetres): the same. With RIVALS OFF TRAFFIC TAILS the car alongside is the block at
                        // any closing, and a rival 0.15 m short of its line hovered at the car's tail on 40 % throttle
                        // (Tryon seed 3, the Skyline beside an SUV at 22-26 s: the field lost 170 m in the first 30 s).
                        if (RoundStandingOn && (lateralLeft <= 0f || (gap <= 0f && lateralLeft <= air - 0.05f))) tHit = 1e3f;
                        if (tHit < tSide * 1.3f) trafficBrake = Mathf.Max(trafficBrake, stopBrake);
                        Why("pass-late", throttleLift, trafficBrake);
                        // A lift only while the move is MARGINAL - from twice
                        // the time it needs down to the brake above. It was
                        // 0.6 x need / have on every pass however much time
                        // there was: a racer three times the time it needed
                        // from the car still came off a fifth of the throttle,
                        // all the way up to it (owner, 2026-11-02: "slow down
                        // during a race for no apparent reason").
                        float spare = tHit / Mathf.Max(tSide * 1.3f, 0.01f);
                        throttleLift = Mathf.Max(throttleLift, (StreetRace ? Mathf.Clamp01((1.4f - spare) * 2.5f) : Mathf.Clamp01(2f - spare)) * 0.6f);
                        Why("pass-lift", throttleLift, trafficBrake);
                        // GOING BY CLOSE, GOING BY SLOWER: past a car with under
                        // a metre and a half between the sides, no faster than
                        // PassClosingCap allows for that room. At the limit a
                        // racer came up on a Camry stopped in the other lane at
                        // 33 m/s with 0.6 m planned, drifted half a metre on the
                        // way, and hit it (Gillespie Gap, the first runs).
                        float sideRoom = Mathf.Abs(pick - bo.lat) - bo.half - myHalf;
                        bool roomy = wide && !PinnedIn(pick, bo.lat, dt);
                        if (wide) sideRoom = roomy ? RoomByThen(pick, tightPick, bo.lat, bo.half + myHalf, myLat, tHit) : Mathf.Abs(tightPick - bo.lat) - bo.half - myHalf;
                        float capClose = Mathf.Lerp(CloseTight, CloseEasy, Mathf.InverseLerp(PassRoomTightM, PassRoomEasyM, sideRoom));
                        if (roomy) capClose *= WideNerve(sideRoom);
                        else if (wide && !bo.held)
                        {
                            // a car beside it keeps it in its lane: until that one is by it FOLLOWS the car ahead
                            trafficBrake = Mathf.Max(trafficBrake, StreetStopBrake(stopBrake, gap, need, bo.closing));
                            throttleLift = Mathf.Max(throttleLift, StreetFollowLift(gap, need, bo.closing));
                            Why("pinned", throttleLift, trafficBrake);
                        }
                        if (bo.closing > capClose)
                        {
                            float roomC = Mathf.Max(gap - 2f, 0.5f);
                            float needC = (bo.closing * bo.closing - capClose * capClose) / (2f * roomC) / BrakeDecelNow;
                            if (needC > 0.1f)
                            {
                                trafficBrake = Mathf.Max(trafficBrake, Mathf.Clamp01(needC));
                                throttleLift = 1f;
                                Why("pass-close", throttleLift, trafficBrake);
                            }
                        }
                        if (wide && OffItsTail(bo.rb, gap, bo.half + myHalf + 0.1f - Mathf.Abs(bo.lat - myLat), bo.closing, dt, ref throttleLift, ref trafficBrake)) Why("off its tail", throttleLift, trafficBrake);
                    }
                    else if (bo.held)
                    {
                        // A rival it is only HELD behind (not closing): no line round it now, so it stays where it is
                        // and keeps the racers' own rule (the lift by closing above). The follow rule's full lift at a
                        // freeway pace braked the pack and the car behind ran into it (UptownLoop, 11-17: 31 m/s).
                    }
                    else
                    {
                        // Nowhere to go: follow it.
                        DebugShutL = whyL; DebugShutR = whyR; DebugShutAt = Time.time; DebugShutOncoming = bo.oncoming;
                        wanted = Mathf.Clamp(myLat - lineOffset, -edge - lineOffset, edge - lineOffset);
                        trafficBrake = Mathf.Max(trafficBrake, StreetRace ? StreetStopBrake(stopBrake, gap, need, bo.closing) : stopBrake);
                        if (StreetRace)
                        {
                            throttleLift = Mathf.Max(throttleLift, StreetFollowLift(gap, need, bo.closing));
                            if (bo.traffic && !bo.oncoming) StreetHeld(bo.rb, gap, dt);
                        }
                        else if (gap < need * 1.5f) throttleLift = 1f;
                        Why("follow", throttleLift, trafficBrake);
                    }
                }
                if (!sawSlowBlock) roundHeld = Mathf.Max(0f, roundHeld - dt * 2f);
                tailRb = tailSeen;
                // (round 6) over the line round a standing car: at the crawl speed, no faster
                if (RoundStandingOn && Time.time < roundPassUntil && mySpeed > RoundMps)
                {
                    throttleLift = Mathf.Max(throttleLift, Mathf.Clamp01(0.4f + (mySpeed - RoundMps) * 0.3f));
                    Why("round-crawl", throttleLift, trafficBrake);
                }
                // ANYTHING IN THE WAY, whatever the plan: a car in this car's
                // path - where it IS, not where its line is - that it will not
                // be beside in time gets the brake it takes to stop short of
                // it. The pass above deals with the NEAREST car in the
                // corridor; out in the other lane passing one, a car queued
                // further up that lane was nobody's block, and the racer ran
                // into it at 39 m/s (Gillespie Gap, rush hour).
                for (int i = 0; i < obs.Count; i++)
                {
                    var o = obs[i];
                    if (o.z < 1.5f || o.closing <= 0.3f) continue;
                    // ...or where it is GOING: across the road to the line it
                    // wants. A racer at 182 km/h swung out to pass a rival and
                    // onto the line of a car stopped 100 m on, which nothing
                    // had braked for because it was not where the racer WAS
                    // (UptownLoop, the first runs: 40 m/s into it).
                    // Only what is reached SOON (WantedLineS): a car further
                    // up is past the end of the move, and braking for it
                    // stopped racers behind a finisher parked in their lane
                    // because another was parked up the other one.
                    float wantedAbs = wanted + lineOffset;
                    bool soon = o.z / Mathf.Max(o.closing, 0.3f) < WantedLineS;
                    float latLo = soon ? Mathf.Min(myLat, wantedAbs) : myLat, latHi = soon ? Mathf.Max(myLat, wantedAbs) : myLat;
                    float latDist = o.lat < latLo ? latLo - o.lat : o.lat > latHi ? o.lat - latHi : 0f;
                    float overlap = o.half + myHalf + 0.2f - latDist;
                    if (overlap <= 0f) continue;
                    float gapO = o.z - 4.5f;
                    float tHitO = Mathf.Max(gapO, 0f) / o.closing;
                    // Moving out of its way already, fast enough: the plan holds.
                    bool leaving = Mathf.Abs(wantedAbs - o.lat) >= o.half + myHalf;
                    if (leaving && tHitO > overlap / LateralRateMps * 1.3f) continue;
                    float roomO = Mathf.Max(gapO - 2f, 0.5f);
                    float need = Mathf.Clamp01(o.closing * o.closing / (2f * roomO) / BrakeDecelNow);
                    if (need > (StreetRace ? style.brakeAt : 0.2f))
                    {
                        trafficBrake = Mathf.Max(trafficBrake, need);
                        throttleLift = 1f;
                        Why("in-way", throttleLift, trafficBrake);
                    }
                }

                // An oncoming car beside this racer's line but not in it:
                // never drift toward it while it goes by.
                for (int i = 0; i < obs.Count; i++)
                {
                    var o = obs[i];
                    if (!o.oncoming || o.z < -3f || o.z > 45f) continue;
                    float away = myLat - o.lat;
                    // Only one BESIDE the corridor: one in it is the pass
                    // above, and pushing "away" from it could be pushing
                    // across its bow.
                    if (Mathf.Abs(away) >= TrafficClearM - 0.1f && Mathf.Abs(away) < TrafficClearM + 1.2f)
                    {
                        float keep = o.lat + Mathf.Sign(away == 0f ? 1f : away) * (TrafficClearM + 0.4f);
                        keep = Mathf.Clamp(keep, -edge, edge) - lineOffset;
                        if (block < 0 || Mathf.Abs(keep) > Mathf.Abs(wanted)) { wanted = keep; slew = TrafficSlew; }
                    }
                    // ...and one NEARER than that which is not the car being
                    // dealt with, with this racer on its own side of it: the
                    // racer following a slow car, nose out on the crown to see
                    // past, met it at 2.0 m between centres and only braked
                    // (head-ons at 10-33 m/s). Away from it, never across it.
                    else if (i != block && away > 0.3f && Mathf.Abs(away) < TrafficClearM - 0.1f)
                    {
                        float keep = Mathf.Min(o.lat + TrafficClearM + 0.4f, edge) - lineOffset;
                        if (keep > wanted) { wanted = keep; slew = TrafficSlew; }
                    }
                }
            }

            // ALONGSIDE: the car being passed drops out of "ahead" once level,
            // and with nothing ahead the racer steered back to its line - into
            // that car's door (Blowing Rock: a Skyline half past a Crown Vic at
            // 132 km/h came back across onto it). Level with a car, the line
            // may not come nearer to it than the clearance.
            bool alongsideHold = false;
            float alongsideZ = 0f;
            float roadHalf = RoadHalfHere();
            if (obs.Count > 0)
            {
                Vector3 rr = Vector3.Cross(Vector3.up, path.GetTangent(nearestIdx)).normalized;
                float at = Vector3.Dot(transform.position - path.GetPoint(nearestIdx), rr);
                for (int i = 0; i < obs.Count; i++)
                {
                    var o = obs[i];
                    if (o.z < -5.5f || o.z > 1.5f || o.oncoming) continue;
                    float side = at - o.lat;
                    if (Mathf.Abs(side) > TrafficClearM + 1.5f) continue;
                    // BEHIND, IN LINE, is following - not alongside. A rival
                    // crawling round a hairpin (under StoppedRacerMps, so it is
                    // in obs) a car length behind this one asked for TrafficClearM
                    // of the road beside it, which a 6.1 m road has not got, so
                    // this car braked to "drop in behind" the car behind it -
                    // which was braking to follow this one: both sat at 1 km/h
                    // until the recovery put them on (Chimney Rock's switchbacks,
                    // 2026-09-29: with this, the crawl-slip throttle ease, no
                    // drop-behind brake at a standstill and the waiting clock,
                    // a whole race's recoveries went 87 -> 10 up the park road
                    // and 68 -> 2 down it).
                    if (o.z < -AlongsideLevelM && Mathf.Abs(side) < AlongsideInLineM) continue;
                    // Beside it: both half-widths and the slow-pass air apart.
                    float keep = o.lat + (side >= 0f ? 1f : -1f) * (o.half + myHalf + PassAirMinM) - lineOffset;
                    if (side < 0f ? wanted > keep : wanted < keep)
                    {
                        wanted = keep;
                        slew = TrafficSlew;
                        alongsideHold = side < 0f;
                        if (alongsideHold) alongsideZ = o.z;
                        // Out on its RIGHT, on the verge, going by: that is the
                        // right-hand pass in progress, and the verge is this
                        // car's until it is past (the clamp below).
                        bool onRightVerge = side > 0f && keep + lineOffset > tarmacEdge &&
                                            keep + lineOffset <= vergeEdge;
                        if (onRightVerge) { usedVerge = true; DebugOnVerge = true; }
                        // No room beside it on the tarmac (or, on its right, the
                        // verge): not off the road for it (Blowing Rock: aimed at
                        // +4.0 on a road whose edge is +3.2, into the wall) - drop
                        // in behind. Only a car that is MOVING can drop in behind
                        // anything: two rivals jammed together at a standstill on
                        // a 6.1 m switchback each braked for the other (Chimney
                        // Rock wp 250) until the recovery parted them.
                        float room = side > 0f ? vergeEdge : tarmacEdge;
                        if (Mathf.Abs(keep + lineOffset) > room && car.forwardSpeed > DropBehindMinMps)
                        {
                            throttleLift = 1f;
                            trafficBrake = Mathf.Max(trafficBrake, 0.9f);
                            Why("alongside", throttleLift, trafficBrake);
                        }
                    }
                }
            }

            // SIDE BY SIDE (STARTSIDE 12-22): a rival level with this car keeps its room (SideBySide).
            if (SideBySideOn && !OldRules && PlaceOn && rm != null && !OnDeck)
                SideBySide(rm, roadHalf, ref wanted, ref slew, ref throttleLift, ref trafficBrake, ref alongsideHold, ref alongsideZ);
            if (MakeRoomOn && !OldRules && PlaceOn && rm != null && !OnDeck && MakeRoom(rm, roadHalf, ref wanted, ref slew, ref throttleLift))
                Why("make room", throttleLift, trafficBrake);
            // And whatever asked for it, never over the line with something
            // coming: a pass already out there comes back at the traffic slew.
            // (Gillespie/Mount Mitchell: a rival on the centreline passing
            // another met an oncoming Camry head-on at 42 m/s.)
            // (a pass through an open PASS WINDOW is judged by it, the meeting gap and the sight, not by the guard)
            if (passApproved)
            {
                DebugLeftLimit = float.NegativeInfinity;
                leftLimit = float.NegativeInfinity;
            }
            // (round 6) level with the standing car it is going round (no car is 'ahead' for those 4 m): on and by
            else if (RoundStandingOn && alongsideHold && Time.time < roundPassUntil)
            {
                DebugLeftLimit = float.NegativeInfinity;
                leftLimit = float.NegativeInfinity;
                roundPassUntil = Mathf.Max(roundPassUntil, Time.time + 0.5f);
            }
            // ...and with traffic on the road, PREFER THE RIGHT LANE: over the line with no pass that holds (the follow
            // held the car where it was - out in the other lane - for up to 19 s), back to its own lane. Not off a
            // hairpin's open line, and not into a rival level with it on its right (it stays out until it can come in).
            else if (windowRoad && float.IsNegativeInfinity(leftLimit) && Mathf.Abs(openLine) < 0.1f && !RivalBesideRight())
                leftLimit = OwnLaneInnerM - lineOffset;
            if (wanted < leftLimit && alongsideHold && car.forwardSpeed > DropBehindMinMps)
            {
                // Out in the other lane, level with the car being passed, and
                // something coming: not into its door - off the throttle and on
                // the brakes to drop in BEHIND it, then the follow above takes
                // the car back into the lane.
                // ...unless it is already more than half by (PASS WINDOW, aipass): then on and in front of it, which
                // is the shorter way out of the other lane (the brake from there left it level for longer)
                if (!(PassWindowOn && alongsideZ < -PassCarLenM * 0.5f))
                {
                    DropIn(0.9f, ref throttleLift, ref trafficBrake);
                    Why("abort", throttleLift, trafficBrake);
                }
                else Why("complete", 0f, 0f);
            }
            else if (wanted < leftLimit)
            {
                wanted = leftLimit;
                if (avoidBias < leftLimit)
                {
                    slew = Mathf.Max(slew, TrafficSlew);
                    // Aborting a pass: drop in BEHIND the car alongside on the
                    // right rather than into its door.
                    if (rm != null)
                        foreach (var other in rm.allCars)
                        {
                            if (other == null || other == car || !other.gameObject.activeInHierarchy) continue;
                            Vector3 lo = transform.InverseTransformPoint(other.transform.position);
                            if (lo.x > 0.5f && lo.x < 4f && lo.z > -5f && lo.z < 6f &&
                                car.forwardSpeed > DropBehindMinMps)
                            {
                                DropIn(0.5f, ref throttleLift, ref trafficBrake);
                                Why("abort", throttleLift, trafficBrake);
                            }
                        }
                }
            }
            // Whatever asked for it, the car's centre stays on the tarmac: a
            // half-width and a little in from each edge - and on the RIGHT,
            // only while a pass is using it, as far as the paved verge (its
            // outer side VergeSideM past the edge), never onto the grass.
            float onRoad = Mathf.Max(roadHalf - TarmacKeepM, 0.3f);
            float onRight = usedVerge ? Mathf.Max(onRoad, vergeEdge) : onRoad;
            wanted = Mathf.Clamp(wanted, -onRoad - lineOffset, onRight - lineOffset);
            if (LaneLookOn && !OldRules) LaneLook(ref wanted, oncomingGuard);   // (AIDriver.Street.cs)
            DebugAimLine = lineOffset + wanted;
            // Slewed, not snapped: the offset feeds the steering target, and a
            // step change in it reads as a flick of the wheel.
            // Toward the centreline with something coming: the mark moves no
            // faster than the car can follow it without swinging past.
            if (!float.IsNegativeInfinity(leftLimit) && wanted < avoidBias)
                slew = Mathf.Min(slew, LeftSlewOncomingMps);
            avoidBias = Mathf.MoveTowards(avoidBias, wanted, slew * dt);
            DebugGiveWhy = giveWhy;
            // ---- the pass counters (harness): done once that car is behind, given up when its side has been
            // dropped for 1.5 s with the car still ahead
            // A PASS BEGINS when the car has moved 1.2 m off its line toward the side it chose round a car ahead (a side
            // merely chosen for a tick is not a pass); it is DONE once that car is behind, GIVEN UP when the side has
            // been dropped and the car is back on its line for a second with that car still ahead.
            if (countedPass == null && candPass != null && candPass != lastDone && avoidBias * candSide >= 1.2f)
            {
                Vector3 cl0 = transform.InverseTransformPoint(candPass.position);
                if (cl0.z > 0f)
                {
                    countedPass = candPass; passLostT = 0f; PassesBegun++;
                    if (candOncoming) PassesOncoming++;
                    if (candHeld) PassesHeld++;
                    countedOver = candOver; countedSide = candSide;
                    if (candOver) PassesOverLine++;
                }
            }
            if (countedPass != null)
            {
                Vector3 cl = transform.InverseTransformPoint(countedPass.position);
                if (cl.z < -2f) { PassesDone++; if (countedOver) PassesOverLineDone++; lastDone = countedPass; countedPass = null; passLostT = 0f; }
                else if (passRb != countedPass && Mathf.Abs(avoidBias) < 0.5f)
                {
                    passLostT += dt;
                    if (passLostT > 1f || cl.z > 80f)
                    {
                        PassesAborted++; countedPass = null; passLostT = 0f;
                        if (PassWindowOn) passRetryAt = Mathf.Max(passRetryAt, Time.time + PassRetrySecs);
                        // for the harness: why it was given up (over the line: the window's last word)
                        string why = countedOver ? "over the line, " + (LastPassWhy ?? "?") : countedSide < 0 ? "left, own side" : "right";
                        AbortWhy.TryGetValue(why, out int k);
                        AbortWhy[why] = k + 1;
                    }
                }
                else passLostT = 0f;
            }
            candPass = null;
        }
        // ---- SIDE BY SIDE (STARTSIDE 12-22; owner's log of 12-21/22: 13 unplanned "serious crash" retirements in 9
        // races, nearly all on a straight or a bend of 500 m radius at 100-180 km/h) ----
        // The racer loop above looks at cars AHEAD only, and on a two-way road every rival's line is its lane's middle
        // within half a metre: two cars level with each other both steered for the same line, touched at 40 m/s, and one
        // of them spun into the wall. It never looked beside it, by its own rule ("turns every side-by-side moment into a
        // swerve") - so this one does not swerve either: it is a LIMIT on this car's line, not a push. A rival level with
        // it (or about to be) keeps the width of both cars and some air; where the road has no room for the two abreast,
        // the one whose nose is behind lifts and files in. The player's car is a rival here like any other.
        // PSX_AI_SIDE: 1 = this, 0 = as before; not set = AIRoadGrip's default.
        public static bool SideBySideOn = AIRoadGrip.Switch("PSX_AI_SIDE", AIRoadGrip.DefaultSideBySide);
        /// <summary>Air between two cars level with each other: at a crawl, per m/s, the most; and the seconds ahead a
        /// rival's drift toward this car is read.</summary>
        const float SideAirMinM = 0.35f, SideAirPerMps = 0.01f, SideAirMaxM = 0.8f, SideDriftS = 0.4f;
        /// <summary>Level: noses within two half-lengths and this (m), now or in SideSoonS of the closing it has.</summary>
        const float SideLevelM = 1.2f, SideSoonS = 0.8f;
        /// <summary>For the harness: seconds this car's line was held off a rival beside it, and seconds it gave way.</summary>
        public float SideHeldS { get; private set; }
        public float SideGaveS { get; private set; }
        /// <summary>Centre to centre (m) two racers touch nose to tail, the air kept behind another racer, and how hard that is
        /// taken off (m/s2): gentle, a driver sitting in a slipstream.</summary>
        const float TailTouchM = 4.4f, TailAirM = 1.0f, TailEaseMps2 = 2.5f;
        /// <summary>For the harness: seconds spent keeping off another racer's tail.</summary>
        public float TailKeptS { get; private set; }

        /// <summary>A driver of the player's own club (TeamRace): the extra air he leaves him, how near behind the player has to be and closing for the way
        /// to be given, and at what share of the speed.</summary>
        const float MateAirM = 0.6f, MateBehindM = 16f, MateLift = 0.94f;
        /// <summary>
        /// ONE OF HIS OWN LETS HIM BY: with the player close behind and faster, or level with it, this car goes a little under its own speed, so that he is
        /// past in a moment. No limit in any other case.
        /// </summary>
        float MateCap(RaceManager rm, float speed)
        {
            if (rm == null || rm.playerCar == null || !TeamRace.Mate(car)) return float.PositiveInfinity;
            Vector3 l = transform.InverseTransformPoint(rm.playerCar.transform.position);
            if (l.z > 2f || l.z < -MateBehindM || Mathf.Abs(l.x) > 7f || OtherFloor(l)) return float.PositiveInfinity;
            return rm.playerCar.forwardSpeed > speed - 0.5f ? Mathf.Max(speed, 8f) * MateLift : float.PositiveInfinity;
        }

        void SideBySide(RaceManager rm, float roadHalf, ref float wanted, ref float slew, ref float throttleLift, ref float trafficBrake,
                        ref bool alongsideHold, ref float alongsideZ)
        {
            Vector3 mr = RightAt(nearestIdx);
            float me = Vector3.Dot(transform.position - path.GetPoint(nearestIdx), mr);
            float v = Mathf.Max(car.forwardSpeed, 0f);
            float air = Mathf.Min(SideAirMinM + SideAirPerMps * v, SideAirMaxM);
            float reach = 2f * CarHalfLenM + SideLevelM;
            // least and most this car's line may be, and the rival that says so
            float lo = float.NegativeInfinity, hi = float.PositiveInfinity, loZ = 0f, hiZ = 0f, loGap = 9f, hiGap = 9f;
            CarController loCar = null, hiCar = null; bool hisBeside = false;
            var others = rm.allCars;
            for (int i = 0; i < others.Count; i++)
            {
                var o = others[i];
                if (o == null || o == car || !o.gameObject.activeInHierarchy) continue;
                Vector3 l = transform.InverseTransformPoint(o.transform.position);
                if (Mathf.Abs(l.z) > reach + 8f || Mathf.Abs(l.x) > 7f || OtherFloor(l)) continue;
                float soon = l.z - Mathf.Clamp((v - o.forwardSpeed) * SideSoonS, -8f, 8f);
                bool passes = l.z > 0f != soon > 0f;
                if (Mathf.Abs(l.z) > reach && Mathf.Abs(soon) > reach && !passes) continue;
                int oi = path.NearestIndex(o.transform.position, nearestIdx);
                Vector3 r = RightAt(oi);
                float lat = Vector3.Dot(o.transform.position - path.GetPoint(oi), r);
                float side = me - lat;
                float h = HalfAcrossOf(o) + MyHalfW;
                bool his = o == rm.playerCar && TeamRace.Mate(car); if (his) { h += MateAirM; hisBeside |= Mathf.Abs(l.z) <= reach; }   // (his own club: more air, and it is this car that gives way)
                // nose to tail in one line is following: the rules above
                if (Mathf.Abs(l.z) > CarHalfLenM * 1.6f && Mathf.Abs(side) < h * 0.6f) continue;
                float drift = o.Body != null ? Vector3.Dot(o.Body.linearVelocity, r) * SideDriftS : 0f;
                if (side >= 0f)
                {
                    float at = lat + Mathf.Clamp(drift, 0f, 1f) + h + air;
                    if (at > lo) { lo = at; loZ = l.z; loGap = side - h; loCar = o; }
                }
                else
                {
                    float at = lat + Mathf.Clamp(drift, -1f, 0f) - h - air;
                    if (at < hi) { hi = at; hiZ = l.z; hiGap = -side - h; hiCar = o; }
                }
            }
            bool left = !float.IsNegativeInfinity(lo), right = !float.IsPositiveInfinity(hi);   // a rival on its left / right
            if (!left && !right) { leanT = Mathf.Max(0f, leanT - 2f * Time.fixedDeltaTime); leanGive = 0f; return; }
            float room = Mathf.Max(roadHalf - TarmacKeepM, 0.3f);
            float line = lineOffset + wanted, to;
            bool noRoom = false; float zOf = 0f, gap = 9f;
            if (left && lo > room) { noRoom = true; zOf = loZ; gap = loGap; lo = room; }
            if (right && hi < -room) { noRoom = true; zOf = hiZ; gap = Mathf.Min(gap, hiGap); hi = -room; }
            if (lo > hi)
            {
                // three abreast and no room for it: between the two, and out of there
                to = (lo + hi) * 0.5f;
                if (!noRoom) { noRoom = true; bool l1 = loGap < hiGap; zOf = l1 ? loZ : hiZ; gap = Mathf.Min(loGap, hiGap); }
            }
            else to = Mathf.Clamp(line, lo, hi);
            // NOT BEHIND A SLOWER CAR (I-485, MEDIUM: out left past a car at 90 km/h, the 180SX was put 1.5 m back to the right by the
            // Skyline beside its nose, and hit that car at 15 m/s): it keeps the line it had and lets the one beside it go ahead
            if (SideLookOn && Mathf.Abs(to - line) > 0.3f && SlowerInLine(to, line, v, loCar, hiCar))
            {
                bool l2 = to > line;
                if (!noRoom) { noRoom = true; zOf = l2 ? loZ : hiZ; gap = l2 ? loGap : hiGap; }
                to = line; SidePushesHeld += Time.fixedDeltaTime;
            }
            // NOT OUT TOWARD AN ONCOMING CAR (MAKE ROOM, AIDriver.Street.cs): with one there inside 5 s, no further left than it is
            if (MakeRoomOn && right && to < line && TrafficSystem.Instance != null && MeetsOncomingIn(TrafficSystem.Instance, RoomOncomingS))
                to = Mathf.Max(to, Mathf.Min(line, me));
            if (Mathf.Abs(to - line) > 0.01f)
            {
                wanted = to - lineOffset;
                bool touching = (left && loGap < 0.2f && to > line) || (right && hiGap < 0.2f && to < line);
                slew = Mathf.Max(slew, touching ? TrafficSlew : AvoidSlew);
                SideHeldS += Time.fixedDeltaTime;
                // the oncoming guard's business below: out left of a car, with something coming, it drops in behind
                if (right && to < line) { alongsideHold = true; alongsideZ = hiZ; }
            }
            Leaning(loGap < hiGap ? loCar : hiCar, Mathf.Min(loGap, hiGap), loGap < hiGap ? loZ : hiZ, hiGap <= loGap, left && right, me, room, v, ref wanted, ref slew, ref throttleLift);
            // NO ROOM for two: the car whose nose is behind (level: the one on the left) gives way, the harder the nearer.
            // The one in front keeps its foot in and its line.
            if (noRoom && v > DropBehindMinMps && (hisBeside || zOf > 0.4f || (zOf > -0.4f && right)))
            {
                throttleLift = 1f;
                trafficBrake = Mathf.Max(trafficBrake, gap < 0.3f ? 0.35f : 0.15f);
                SideGaveS += Time.fixedDeltaTime;
            }
        }
        public static bool SideLookOn = AIRoadGrip.Switch("PSX_AI_SIDELOOK", false);
        /// <summary>For the harness: seconds the rule above did not push, for a slower car stood in the line it would have pushed to.</summary>
        public static float SidePushesHeld;
        /// <summary>A slower car within braking distance in the line <paramref name="to"/>, and not in the line this car has.</summary>
        bool SlowerInLine(float to, float line, float v, CarController a, CarController b)
        {
            for (int i = 0; i < obs.Count; i++)
            {
                var o = obs[i];
                if (o.z < CarHalfLenM || o.closing < 1f || (a != null && o.rb == a.Body) || (b != null && o.rb == b.Body)) continue;
                float need = o.half + MyHalfW + 0.2f;
                if (Mathf.Abs(o.lat - to) >= need || Mathf.Abs(o.lat - line) < need) continue;
                float theirs = Mathf.Max(v - o.closing, 0f);
                if (o.z - 2f * CarHalfLenM < (v * v - theirs * theirs) / (2f * SideLookBrakeMps2) + v * 0.5f) return true;
            }
            return false;
        }
        /// <summary>The braking the look ahead counts on (m/s2).</summary>
        const float SideLookBrakeMps2 = 6f;
        /// <summary>DOOR TO DOOR (12-25): the rule above lets the car in front keep its foot in, for the other one gives way - but the
        /// player's car follows no rule, and a Supra leaned on it for 25 s at 90 mph, both noses level, until the scraping had it
        /// out of the race. So a touch that lasts ends: between two rivals the one behind drops back after LeanS; beside a car
        /// that does not give way this one does, nose ahead or not, after LeanPlayerS. It MOVES OVER, a foot or two, away from the
        /// car it touches and never toward it or into a third one; only where the road has no room left for that does it ease off
        /// the gas, and only until the two are apart. It stays in the race for the place.</summary>
        const float LeanGapM = 0.15f, LeanS = 0.8f, LeanPlayerS = 1.6f, LeanGiveS = 1.4f, LeanOverM = 0.6f, LeanRoomM = 0.3f, LeanApartM = 0.35f;
        float leanT, leanGive;
        /// <summary>For the harness: touches that lasted and were ended this way.</summary>
        public int LeansEnded { get; private set; }
        void Leaning(CarController o, float gap, float z, bool onRight, bool both, float me, float room, float v, ref float wanted, ref float slew, ref float throttleLift)
        {
            float dt = Time.fixedDeltaTime;
            bool touch = o != null && gap < LeanGapM && Mathf.Abs(z) < 2f * CarHalfLenM && v > DropBehindMinMps;
            leanT = touch ? leanT + dt : Mathf.Max(0f, leanT - 2f * dt);
            if (touch && leanGive <= 0f && leanT > LeanS)
            {
                var oa = o.GetComponent<AIDriver>();
                bool itGives = oa != null && oa.enabled && oa.driving && !oa.Retired && !oa.OldRules && !oa.AsHim;
                bool behind = z > 0.3f || (z > -0.3f && onRight);   // (level: the one on the left, as above)
                if (itGives ? behind : behind || leanT > LeanPlayerS) { leanGive = LeanGiveS; leanT = 0f; LeansEnded++; }
            }
            if (leanGive <= 0f) return;
            leanGive -= dt;
            if (gap > LeanApartM) { leanGive = 0f; return; }
            float over = Mathf.Clamp(me + (onRight ? -LeanOverM : LeanOverM), -room, room);
            bool canMove = !both && (onRight ? me - over : over - me) > LeanRoomM;
            if (canMove)
            {
                float line = lineOffset + wanted;
                wanted = (onRight ? Mathf.Min(line, over) : Mathf.Max(line, over)) - lineOffset;
                slew = Mathf.Max(slew, AvoidSlew);
            }
            else throttleLift = 1f;
            SideGaveS += dt;
        }

        float passLostT;
        Rigidbody candPass, lastDone; int candSide; bool candHeld, candOncoming;
        bool candOver, countedOver; int countedSide;
        /// <summary>For the harness: passes begun with the car over the centreline (through the pass window, or on
        /// the guard's say with the window off: a left line whose car side is over it) and of those, done.</summary>
        public int PassesOverLine { get; private set; }
        public int PassesOverLineDone { get; private set; }
        /// <summary>For the harness: passes given up, by reason (static, reset with the pass window's stats).</summary>
        public static readonly System.Collections.Generic.Dictionary<string, int> AbortWhy = new System.Collections.Generic.Dictionary<string, int>();
        /// <summary>A rival level with this car on its right (the start's two abreast, a pass side by side).</summary>
        bool RivalBesideRight()
        {
            var rm = RaceManager.Instance;
            if (rm == null) return false;
            foreach (var other in rm.allCars)
            {
                if (other == null || other == car || !other.gameObject.activeInHierarchy) continue;
                Vector3 lo = transform.InverseTransformPoint(other.transform.position);
                if (lo.x > 0.5f && lo.x < 4f && lo.z > -5f && lo.z < 6f && Mathf.Abs(lo.y) < 3f) return true;
            }
            return false;
        }

        /// <summary>
        /// Put the car back on the road when it can no longer get there itself.
        /// Two failure modes, two clocks: pinned against something solid, and
        /// pointed the wrong way.
        /// </summary>
        // ---- backing up (owner, 2026-11-02) ----
        /// <summary>Under this speed a car and a stopped car ahead of it are
        /// both standing, and the stopped car is still the one to go round.</summary>
        const float StandBlockMps = 3f;
        /// <summary>The stopped car in this car's way this tick: how far ahead
        /// (centre to centre; +infinity when none), where across the road, and
        /// the line round it (NaN when none is clear).</summary>
        float standBlockZ = float.PositiveInfinity, standBlockLat, standPick = float.NaN;
        bool standBlockOncoming, backShort;   // (round 6) the standing car is of the oncoming stream; this back-up is the short one
        float standSeenZ, standSeenAt = -99f;   // (round 6) the last standing car seen ahead and when (the block flickers off every few ticks)
        /// <summary>Half the length of a car, about: the room a nose and a
        /// boot take up between two centres.</summary>
        const float CarHalfLenM = 2.3f;
        /// <summary>The tightest turn a car makes at a crawl (m): for how far
        /// it must have to move a given distance across the road.</summary>
        const float CrawlTurnRadiusM = 6f;
        /// <summary>How long a car stands, nose up to a stopped one, before it
        /// backs up; how long pinned against one; the most it reverses (m, s);
        /// the clear road it needs behind (m); and at most this many tries
        /// before it has moved BackUpResetM on.</summary>
        const float BackUpAfterS = 1.2f, BackUpPinnedS = 0.4f, BackUpMaxM = 6f, BackUpMaxS = 3.5f;
        const float BackUpBehindM = 7f, BackUpResetM = 20f;
        const int BackUpTries = 3;
        /// <summary>The reverse pedal and the lock it backs on.</summary>
        const float BackUpPedal = 0.55f, BackUpSteer = 0.85f;
        /// <summary>
        /// BEHIND A STOPPED CAR IT WAITS FIRST (2026-12-29). Gillespie Gap, race of eight: a traffic car that had pulled onto the
        /// verge came back in and stood for a second and a half; two rivals stood behind it, and the Charger behind them was in
        /// reverse 1.2 s after it had stopped, on full lock, at 24 km/h, across the oncoming lane to its far edge. Now it stands
        /// <see cref="BackWaitS"/> before it backs up, backs at a walk, 15 ft at most (<see cref="BackWalkM"/> and the way it needs to stop), and never with its
        /// tail over the centre line: near it the lock comes off, over it the back-up ends. Its stuck clock stands still meanwhile, or
        /// it would be put back on the road before the six seconds are over. A car pinned against something that is not a stopped car
        /// backs off as before. PSX_AI_BACK_WAIT=0: the old way.
        /// </summary>
        public static bool BackWaitOn = System.Environment.GetEnvironmentVariable("PSX_AI_BACK_WAIT") != "0";
        const float BackWaitS = 6f, BackWalkMps = 1.4f, BackWalkM = 3.9f, BackWalkMaxS = 6f, BackCentreM = 0.2f;
        bool BackWaiting => BackWaitOn && !OldRules && backPhase == BackPhase.Off && backStand > 0f && backStand < BackWaitS;

        /// <summary>How far right of the centre line (m) the outer corner of its tail is, and how much of its way back goes left.
        /// Infinite on a one-way road.</summary>
        float TailRoom(out float leftward)
        {
            leftward = 0f;
            if (!BackWaitOn || OldRules || !TwoWayHere(TrafficSystem.Instance)) return float.PositiveInfinity;
            Vector3 r = Vector3.Cross(Vector3.up, path.GetTangent(nearestIdx)).normalized, tail = transform.position - transform.forward * CarHalfLenM;
            leftward = Vector3.Dot(transform.forward, r);
            return Vector3.Dot(tail - path.GetPoint(nearestIdx), r) - MyHalfW * Mathf.Abs(Vector3.Dot(transform.right, r)) - BackCentreM;
        }
        enum BackPhase { Off, Reverse, Settle }
        BackPhase backPhase;
        float backStand, backPinned, backT, backSide;
        Vector3 backFrom;
        int backTries, backTriesIdx = -1000;
        /// <summary>For the harness: how many times this car has backed up.</summary>
        public int DebugBackUps { get; private set; }
        public bool DebugBackingUp => backPhase != BackPhase.Off;

        /// <summary>
        /// A racer stopped nose to tail with a stopped car - a wreck, a car
        /// parked across its lane, a rival stuck - has no room to steer round
        /// it: a car moves only so far across the road in the road it has. So
        /// it backs up: reverse gear, on a lock that swings its nose toward the
        /// side it will go round on, until the room a crawl's turn needs is
        /// there (or BackUpMaxM, or something behind it); then it lets the car
        /// stop, and drives on - round it, by the pass lines, when one is
        /// clear. Pinned against one it backs off sooner. Only with the road
        /// behind it clear, and at most BackUpTries times before it gets
        /// anywhere: past that the recovery has it, as before.
        /// Returns true while it is driving the car.
        /// </summary>
        bool UpdateBackUp(float dt, float speed, ref float steer, ref float throttle, ref float brake)
        {
            if (Mathf.Abs(nearestIdx - backTriesIdx) * path.spacing > BackUpResetM) { backTries = 0; backTriesIdx = nearestIdx; }
            switch (backPhase)
            {
                case BackPhase.Reverse:
                {
                    backT += dt;
                    float moved = Vector3.Distance(transform.position, backFrom);
                    float roomNeed = BackUpRoomNeed();
                    bool roomy = standBlockZ >= roomNeed + 0.5f && !float.IsPositiveInfinity(standBlockZ);
                    bool walk = BackWaitOn && !OldRules; float tailRoom = TailRoom(out float leftward);
                    if (moved > (backNose ? NoseBackM : backShort ? RoundBackMaxM : walk ? BackWalkM : BackUpMaxM) || backT > (walk ? BackWalkMaxS : BackUpMaxS) || roomy ||
                        (tailRoom < 0f && leftward > 0.05f) || !BehindClear(backNose ? NoseBehindStopM : 2.5f) ||
                        (backT > 1f && responder != null && responder.InSolidContact && car.forwardSpeed > -0.3f))
                    { backPhase = BackPhase.Settle; backT = 0f; }
                    car.allowReverse = true;
                    steer = backNose ? NoseBackSteer() : -backSide * BackUpSteer;
                    if (!backNose && steer < 0f) steer *= Mathf.Clamp01(tailRoom / 0.8f);   // (its tail swings left on that lock)
                    throttle = 0f;
                    brake = BackUpPedal;          // in reverse gear the brake pedal drives
                    if (walk)
                    {
                        brake *= Mathf.Clamp01((BackWalkMps + 0.3f + car.forwardSpeed) / 0.6f);
                        if (car.forwardSpeed < -BackWalkMps - 0.4f) throttle = 0.25f;   // ...and the gas brakes: downhill
                    }
                    return true;
                }
                case BackPhase.Settle:
                {
                    // Off both pedals until it stops rolling back: in reverse
                    // the brake pedal is the throttle, and the gas puts it
                    // back in first only once it is (nearly) stopped.
                    backT += dt;
                    car.allowReverse = false;
                    steer = backSide * BackUpSteer;
                    if (car.forwardSpeed > -0.4f || backT > 1.5f)
                    {
                        backPhase = BackPhase.Off;
                        backStand = 0f; backPinned = 0f;
                        stuckTimer = 0f;
                        return false;
                    }
                    // ...but on a hill it rolls on: the gas is the brake while the box is in reverse (under the 0.3 that puts it back in first)
                    throttle = BackWaitOn && !OldRules ? 0.29f : 0f; brake = 0f;
                    return true;
                }
            }
            car.allowReverse = false;
            bool standing = speed < 0.8f;
            bool near = !float.IsPositiveInfinity(standBlockZ);
            bool behindOne = standing && near && standBlockZ < BackUpRoomNeed(), waits = BackWaitOn && !OldRules;
            // (over six seconds the stopped car flickers off for a tick now and then)
            backStand = behindOne ? backStand + dt : waits && standing ? Mathf.Max(0f, backStand - 2f * dt) : 0f;
            // IN A JUNCTION, WAIT (cityai round 2; CltC7 University City -> N Tryon, editor tour seed 0: the Civic stood
            // behind traffic turning across the box and reversed 10 m, three times in 15 s, to and fro across the
            // junction): the car in the way is crossing and will clear, so only a car pinned against something backs up
            // ...for a while: a car stood 4 s behind something that is not clearing backs up as before
            junctionStand = JunctionWaitOn && InJunctionZone && standing ? junctionStand + dt : 0f;
            if (JunctionWaitOn && InJunctionZone && junctionStand < 4f) backStand = 0f;
            backPinned = standing && responder != null && responder.InSolidContact && ObstacleAhead() ? backPinned + dt : 0f;
            // (round 6) nose to tail with a standing car and a queue behind: 7 m of clear road behind was never there (the
            // cars behind stand 10 m off), so the car pressed on a wreck's corner stood on the throttle until its
            // recovery. It backs into the room there is (the reverse stops 2.5 m short of the car behind).
            // Only off a car of its own direction (nose to nose with an oncoming car it swung its tail 6 m across the
            // other lanes: the Viper at the East Good Samaritan Way kink, seed 0), and then only RoundBackMaxM back.
            bool longOk = BehindClear(BackUpBehindM);
            bool shortOk = !longOk && RoundStandingOn && !standBlockOncoming && standBlockZ < 2f * CarHalfLenM + 2.5f && BehindClear(RoundBackBehindM);
            // NOSE TO NOSE with an oncoming car: a rule of its own (KEEP RIGHT FOR ONCOMING CARS, AIDriver.Street.cs), and then
            // the only one: the 6 m back-up on full lock swung the tail across the road and came out on either side
            bool headOn = KeepRightOn && !OldRules && standBlockOncoming && !float.IsPositiveInfinity(standBlockZ);
            bool noseOk = NoseToNose(dt, speed) && !(JunctionWaitOn && InJunctionZone && junctionStand < 4f) &&
                          backTries < BackUpTries && BehindClear(NoseBackM + NoseBehindStopM - NoseBackSpareM) && !PlayerBehind();
            bool longEnough = waits ? backStand > BackWaitS || (backPinned > BackUpPinnedS && !near) : backStand > BackUpAfterS || backPinned > BackUpPinnedS;
            if (waits && longEnough && TailRoom(out float toLeft) < 0.2f && toLeft > 0.05f) longEnough = false;   // its tail would go over the centre line at once
            if ((!headOn && longEnough && backTries < BackUpTries && (longOk || shortOk)) || noseOk)
            {
                backShort = shortOk && !noseOk; backNose = noseOk;
                if (noseOk) { noseStand = 0f; NoseBackUps++; }
                // The side to go round on: the clear line, else away from it.
                Vector3 r = Vector3.Cross(Vector3.up, path.GetTangent(nearestIdx)).normalized;
                float myLat = Vector3.Dot(transform.position - path.GetPoint(nearestIdx), r);
                backSide = noseOk ? 1f   // out on its own right, always
                         : !float.IsNaN(standPick) ? Mathf.Sign(standPick - standBlockLat)
                         : near ? (myLat >= standBlockLat ? 1f : -1f)
                         : (myLat >= 0f ? -1f : 1f);
                backPhase = BackPhase.Reverse;
                backT = 0f;
                backFrom = transform.position;
                backTries++;
                DebugBackUps++;
            }
            return false;
        }

        /// <summary>Centre to centre, the room to the stopped car ahead a
        /// crawl needs to get round it on the line it wants: two half-lengths
        /// and the run a CrawlTurnRadiusM turn takes to move that far across
        /// (an S of two arcs: 2 sqrt(R x half the move)).</summary>
        float BackUpRoomNeed()
        {
            Vector3 r = Vector3.Cross(Vector3.up, path.GetTangent(nearestIdx)).normalized;
            float myLat = Vector3.Dot(transform.position - path.GetPoint(nearestIdx), r);
            float across = !float.IsNaN(standPick) ? Mathf.Abs(standPick - myLat) : 2f * MyHalfW + 0.3f;
            return 2f * CarHalfLenM + 2f * Mathf.Sqrt(CrawlTurnRadiusM * across * 0.5f);
        }

        /// <summary>Something solid just ahead of the nose: a pinned car that
        /// backs off is pinned against what is in front of it.</summary>
        bool ObstacleAhead()
        {
            if (standBlockZ < 2f * CarHalfLenM + 2f) return true;
            Vector3 o = transform.position + transform.up * 0.6f;
            // A face, not the road: a cast along a climbing road meets the
            // tarmac, whose normal stands up.
            return Physics.BoxCast(o, new Vector3(MyHalfW * 0.9f, 0.25f, 0.2f), transform.forward, out RaycastHit hit,
                                   transform.rotation, CarHalfLenM + 1.2f, ~0, QueryTriggerInteraction.Ignore) &&
                   Mathf.Abs(hit.normal.y) < 0.5f;
        }

        /// <summary>Nothing - rival, player or traffic - within this much road
        /// behind, in this car's width.</summary>
        bool BehindClear(float m)
        {
            Vector3 fwd = transform.forward;
            var rm = RaceManager.Instance;
            if (rm != null)
                foreach (var o in rm.allCars)
                {
                    if (o == null || o == car) continue;
                    Vector3 lo = transform.InverseTransformPoint(o.transform.position);
                    if (lo.z < -0.5f && lo.z > -(m + 2f * CarHalfLenM) && Mathf.Abs(lo.x) < 2.4f) return false;
                }
            var ts = TrafficSystem.Instance;
            if (ts != null)
                foreach (var rb in ts.Obstacles)
                {
                    if (rb == null) continue;
                    Vector3 lo = transform.InverseTransformPoint(rb.position);
                    if (lo.z < -0.5f && lo.z > -(m + 2f * CarHalfLenM) && Mathf.Abs(lo.x) < 2.4f) return false;
                }
            return true;
        }

        void UpdateRecovery(float dt, float speed, bool waiting)
        {
            bool pinned = responder != null && responder.InSolidContact;
            // ON ITS ROOF or its side: it is not driving out of that, and four
            // seconds of it in the road is four seconds for the field to find
            // it (UptownLoop: a Charger upside down in its lane, hit at 40 m/s).
            bool flipped = transform.up.y < FlippedUpY;
            float limit = pinned || flipped ? PinnedSeconds : StuckSeconds;
            // A car stopped behind a queue, or for an oncoming car filling a
            // narrow road, is WAITING: its clock runs at WaitingClockRate, so it
            // pulls away itself once the road clears (a queue of three up
            // Chimney Rock was put back every 4 s) and is still put back if
            // the wait never ends.
            if (speed < 1f) stuckTimer += waiting && !pinned ? dt * WaitingClockRate : dt;
            else stuckTimer = 0f;
            if (BackWaiting) stuckTimer = Mathf.Min(stuckTimer, (flipped || pinned ? PinnedSeconds : StuckSeconds) * 0.5f);
            // Backing up is getting itself out: the clocks wait for it.
            if (backPhase != BackPhase.Off) { stuckTimer = Mathf.Min(stuckTimer, limit * 0.5f); crawlTimer = 0f; }

            // Wrong way: measured against the road, not against the car's own
            // velocity, so a car sliding backwards through a corner it is still
            // steering through does not trip it.
            float alignment = Vector3.Dot(transform.forward, path.GetTangent(nearestIdx));
            if (alignment < WrongWayDot && speed > WrongWayMinSpeed) wrongWayTimer += dt;
            else wrongWayTimer = 0f;

            // CRAWLING IN PLACE: jammed against a wreck at 2-8 km/h, never
            // under the 1 m/s the stuck clock wants - on NC 226A a rival spent
            // four minutes of a five-minute race like that. Progress, not
            // speed: under CrawlMinM of road in CrawlSeconds is stuck too.
            if (nearestIdx > crawlIdx + Mathf.CeilToInt(CrawlMinM / path.spacing) || nearestIdx < crawlIdx - 20)
            { crawlIdx = nearestIdx; crawlTimer = 0f; }
            else crawlTimer += waiting ? dt * WaitingClockRate : dt;

            // (round 6) NEVER UNDER 1 m/s FOR LONGER THAN RoundHeldMaxS, whatever holds it (a standing car, a jam, a
            // pile-up, a back-up that gets nowhere): the waiting clocks gave a held car 20 s (stuck) or 40 s (under 12 m
            // of road made), and a creep of a metre started them again. One clock, no pauses.
            if (RoundStandingOn && speed < 1f) standHeld += dt; else standHeld = 0f;
            bool heldOut = RoundStandingOn && standHeld > RoundHeldMaxS;
            if (Retired) return;
            bool again = RejoinDue(speed, alignment, flipped);   // (AIDriver.Rejoin) it waits for a gap in what comes up the road
            if (stuckTimer > limit || wrongWayTimer > WrongWaySeconds || crawlTimer > CrawlSeconds || heldOut || again)
            {
                if (!again) LastRecoveryWhy = stuckTimer > limit ? (pinned ? "pinned" : "stuck")
                                : wrongWayTimer > WrongWaySeconds ? "wrong way" : heldOut ? "held" : "crawling";
                if (heldOut && LastRecoveryWhy == "held") RoundHeldRecoveries++;
                standHeld = 0f;
                stuckTimer = 0f;
                wrongWayTimer = 0f;
                crawlTimer = 0f;
                crawlIdx = nearestIdx;
                avoidBias = 0f;
                laneInt = 0f;
                backPhase = BackPhase.Off;
                car.allowReverse = false;
                // (round 6) HELD: the walk for a clear station starts past the car it stood behind. It started at the car's
                // own waypoint, which is clear (the car itself is not an obstacle to itself), so a car held in a queue was
                // set back where it stood, every 20 s of its waiting clock, for as long as the queue stood (the Supra,
                // editor seed 0 behind a staged wreck: s 1416.1 at 80, 100, 120 and 140 s; the PC79 exe's FD and 180SX).
                // (the standing car is not the block on every tick: at the follow gap it flickers off, and a recovery on such
                // a tick landed 8 m on, still behind it; the last one seen within 1.5 s counts)
                float zb = !float.IsPositiveInfinity(standBlockZ) ? standBlockZ : Time.time - standSeenAt < 1.5f ? standSeenZ : float.PositiveInfinity;
                bool held = heldOut || LastRecoveryWhy == "held";   // (also when it asks again after waiting for a gap: the clock is at 0 then)
                RecoveryAheadM = RoundStandingOn && (held || LastRecoveryWhy == "stuck" || LastRecoveryWhy == "crawling")
                    ? (float.IsPositiveInfinity(zb) ? (held ? 8f : 0f) : zb + 5f) : 0f;
                RaceManager.Instance?.RespawnCar(car);
                RecoveryAheadM = 0f;
            }
        }
    }
}
