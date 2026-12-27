using System.Runtime.CompilerServices;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// STREET RACERS AND THE EDGE OF THE ROAD (airace2, 2026-12-25; owner: the AI drivers "regularly drive off the road,
    /// drivers slow, or get stuck behind traffic when they should be more aggressive in a street race").
    ///
    /// Two switches, both live and both OFF until the race table says otherwise:
    /// <see cref="StreetOn"/> (PSX_AI_STREET, LAB row STREET RACERS): in an ILLEGAL race with open traffic a rival drives
    /// like a street racer. Sanctioned events, drags, deck runs and races without traffic are unchanged.
    /// <see cref="EdgeOn"/> (PSX_AI_EDGE, LAB row RIVALS STAY ON THE ROAD): every race. The speed plan sees a bend's
    /// tightest point, a brow's lightness and a tightening bend in time, and a car running wide lifts before the edge.
    /// The third rule of the same report, two rivals level with each other keeping their room, is
    /// <see cref="SideBySideOn"/> (12-22), which had no LAB row.
    /// </summary>
    public partial class AIDriver
    {
        public static bool StreetOn = AIRoadGrip.Switch("PSX_AI_STREET", true);
        public static bool EdgeOn = AIRoadGrip.Switch("PSX_AI_EDGE", true);

        // ---------------------------------------------------------------- WHO IS DRIVING

        /// <summary>How one street racer treats traffic. Seconds of gap are always counted against the REAL oncoming
        /// cars; only the allowance for a car nobody can see yet (<see cref="unseen"/>) differs by nerve.</summary>
        sealed class StreetStyle
        {
            public string name;
            /// <summary>Seconds of gap to the first oncoming car at the end of a pass: to start it, to go on with it.</summary>
            public float startGap, keepGap;
            /// <summary>The most closing speed a pass is planned to gain (m/s2; never more than the car can pull), and the
            /// longest pass (s).</summary>
            public float gain, maxS;
            /// <summary>The speed of a car that MIGHT come round the bend, as a share of the street's. 0: the road the pass
            /// itself needs must be in sight, and the traffic that is there is counted; nothing more is assumed. (No
            /// traffic is born closer than a racer meets it in BirthClearS, so none appears inside a pass.)</summary>
            public float unseen;
            /// <summary>Air ahead of the passed car's nose when it pulls back in (m).</summary>
            public float returnAir;
            /// <summary>An oncoming car this far (m) beyond the sides of the pass's line is met; nearer the line it may
            /// still drift in.</summary>
            public float laneBuf;
            /// <summary>Behind a car it cannot pass yet: metres off its bumper, plus seconds of speed, and the share of the
            /// brakes it leaves its braking for.</summary>
            public float tuckM, tuckS, brakeShare;
            /// <summary>...and the share of them a stop must ask for before it brakes at all.</summary>
            public float brakeAt;
            /// <summary>Closing speed allowed past a car at arm's length and with easy room (m/s).</summary>
            public float closeTight, closeEasy;
            /// <summary>...and the general traffic cap's margins (m/s).</summary>
            public float capTight, capWide;
            /// <summary>Wait before another try after a pass was given up (s), and behind a car before it flashes (s).</summary>
            public float retryS, flashS;
        }
        // (12-25, one rival through traffic on six mountain roads, worked out offline, not raced: in medium traffic at 50 km/h
        // the old rules average 57 km/h, these 72, 84 and 100. Back in its lane before the oncoming car: careful never under
        // 1.1 s, keen one pass in 65 under a second (0.8), wild one in 19 (0.7); with 0.9 s to start it was 0.4 s, for 3 km/h more)
        static readonly StreetStyle[] Styles =
        {
            new StreetStyle { name = "careful", startGap = 1.6f, keepGap = 1f,   gain = 3.0f, maxS = 7.5f, unseen = 0.3f, returnAir = 3f, laneBuf = 1.2f,
                              tuckM = 5.5f, tuckS = 0.32f, brakeShare = 0.85f, brakeAt = 0.4f, closeTight = 13f, closeEasy = 32f, capTight = 21f, capWide = 34f, retryS = 1.2f, flashS = 4f },
            new StreetStyle { name = "keen",    startGap = 1.4f, keepGap = 0.9f, gain = 3.4f, maxS = 8.5f, unseen = 0.1f, returnAir = 3f, laneBuf = 0.9f,
                              tuckM = 4.5f, tuckS = 0.25f, brakeShare = 0.92f, brakeAt = 0.5f, closeTight = 15f, closeEasy = 36f, capTight = 24f, capWide = 38f, retryS = 0.8f, flashS = 2.5f },
            new StreetStyle { name = "wild",    startGap = 1.2f, keepGap = 0.8f, gain = 3.6f, maxS = 8.5f, unseen = 0f,   returnAir = 2f, laneBuf = 0.7f,
                              tuckM = 3.8f, tuckS = 0.18f, brakeShare = 0.97f, brakeAt = 0.58f, closeTight = 17f, closeEasy = 40f, capTight = 27f, capWide = 42f, retryS = 0.5f, flashS = 1.2f },
        };

        StreetStyle style;
        bool streetNow;
        float streetAt = -99f;
        /// <summary>For the harness: which street racer this is ("" when this race is not a street race).</summary>
        public string StreetName => StreetRace && style != null ? style.name : "";

        /// <summary>For the harness: this one driver keeps the rules of before (street racer, edge, side by side) while the field
        /// has the new ones - the autopilot in the player's car, the same yardstick for both.</summary>
        public bool OldRules;
        /// <summary>STAGE BY STAGE (12-25): the three driving rules (street racers, stay on the road, leave room) count on the fixed
        /// stages; in the streamed city only with this on as well (PSX_AI_CITY, OFF), until their city races are measured.</summary>
        public static bool CityToo = AIRoadGrip.Switch("PSX_AI_CITY", true);
        static bool PlaceOn => CityToo || City.CityWorld.Active == null;
        bool EdgeHere => EdgeOn && !OldRules && PlaceOn;

        /// <summary>Is this a street race, and the switch on? Asked again once a second.</summary>
        bool StreetRace
        {
            get
            {
                if (!StreetOn || OldRules || !PlaceOn) return false;
                if (Time.time < streetAt && Time.time > streetAt - 1.5f) return streetNow;
                streetAt = Time.time + 1f;
                var ts = TrafficSystem.Instance;
                streetNow = ts != null && ts.Level != TrafficLevels.None && path != null && !path.drag && !OnDeck
                            && !EventClosures.SanctionedEventRunning();
                if (streetNow && style == null) style = Styles[RollStyle()];
                return streetNow;
            }
        }

        /// <summary>
        /// THREE DIFFERENT DRIVERS IN EVERY FIELD. The grid is dealt careful, keen, wild in turn from a start the field's
        /// own names give (a race replays the same); a driver of real skill is never the careful one and a beginner never
        /// the wild one.
        /// </summary>
        int RollStyle()
        {
            int at = 0; uint h = 2166136261u;
            var rm = RaceManager.Instance;
            if (rm != null)
                for (int i = 0; i < rm.allCars.Count; i++)
                {
                    var c = rm.allCars[i];
                    if (c == null) continue;
                    if (c == car) at = i;
                    foreach (char ch in c.gameObject.name) { h ^= ch; h *= 16777619u; }
                }
            int k = (int)(((uint)at + h % 3u) % 3u);
            if (k == 0 && skill >= 1.02f) k = 1;
            if (k == 2 && skill < 0.84f) k = 1;
            return k;
        }

        float PassStartGap => StreetRace ? style.startGap : PassStartGapS;
        float PassKeepGap => StreetRace ? style.keepGap : PassKeepGapS;
        float PassMaxSecs => StreetRace ? style.maxS : PassMaxS;
        float PassRetrySecs => StreetRace ? style.retryS : PassRetryS;
        float PassReturnAir(float mine) => StreetRace ? style.returnAir + 0.1f * mine : PassReturnAirM + PassReturnAirS * mine;
        float PassLaneBuf => StreetRace ? style.laneBuf : PassLaneBufM;
        float CapTight => StreetRace ? style.capTight : TrafficCapMarginMps;
        float CapWide => StreetRace ? style.capWide : TrafficCapWideMps;
        float CloseTight => StreetRace ? style.closeTight : PassCloseMinMps;
        float CloseEasy => StreetRace ? style.closeEasy : PassCloseMaxMps;
        float FollowNeed(float mine) => StreetRace ? style.tuckM + Mathf.Max(mine, 0f) * style.tuckS : FollowGapM + Mathf.Max(mine, 0f) * FollowTimeS;
        float FollowShare => StreetRace ? style.brakeShare : FollowBrakeShare;

        /// <summary>What this car's engine pulls at <paramref name="v"/>, before the tyres' limit and before drag (m/s2):
        /// the power that holds it at its top speed against its own drag, spread over the speed it is doing.</summary>
        float EnginePull(float v)
        {
            float vm = Mathf.Max(car.BuildTopSpeedMps, 20f);
            return (car.dragCoefficient * vm * vm + car.rollingResistance) * vm / (Mathf.Max(car.massKg, 300f) * Mathf.Max(v, 8f));
        }

        /// <summary>The closing speed a pass may be planned to gain (m/s2): two thirds of what the car has left here, up
        /// the grade it is on, and never more than this driver counts on.</summary>
        float StreetGain(float v)
        {
            float pull = Mathf.Min(EnginePull(v), 0.5f * 9.81f * AIGrip.NominalMu(car))
                         - car.dragCoefficient * v * v / Mathf.Max(car.massKg, 300f)
                         - 9.81f * Mathf.Clamp(transform.forward.y, -0.05f, 0.2f);
            return Mathf.Clamp(pull * 0.67f, 0.6f, style.gain);
        }

        /// <summary>
        /// TUCKED IN, WAITING FOR THE GAP. The old follow came off the throttle altogether from half as far again as the
        /// gap it wanted (27 m at 90 km/h), so it had no speed when the gap came. This lifts only for closing it could
        /// not brake off in the room there is: right up behind the car at its speed, foot in.
        /// </summary>
        float StreetFollowLift(float gap, float need, float closing)
        {
            if (gap < need) return Mathf.Clamp01(0.35f + (need - gap) * 0.5f + Mathf.Max(closing, 0f) * 0.4f);
            float ok = Mathf.Sqrt(2f * BrakeDecelNow * style.brakeShare * style.brakeAt * (gap - need));
            return Mathf.Clamp01((closing - ok + 1f) * 0.5f);
        }

        /// <summary>
        /// THE GAP TO COME BACK INTO, centre to centre (m): the passed car, its air, the distance kept behind the next one -
        /// and the road to shed the closing speed the pass has built up. Without that a racer 60 km/h faster than the traffic
        /// came back 18 m behind the next car (worked out offline: hits at up to 25 m/s). A shorter gap is not one: the pass
        /// has to take that car as well, or wait.
        /// </summary>
        float StreetSlot(float mine, float headSpeed, float headZ, float wantRel)
        {
            float v0 = Mathf.Max(mine - headSpeed, 0f), rel = Mathf.Max(headZ, 0f) + PassCarLenM + style.returnAir;
            float v = Mathf.Min(Mathf.Max(wantRel, v0), Mathf.Sqrt(v0 * v0 + 2f * StreetGain(mine) * rel));
            return 2f * PassCarLenM + style.returnAir + FollowNeed(headSpeed) + v * v / (2f * BrakeDecelNow * style.brakeShare * 0.8f);
        }

        /// <summary>The brake for a car it cannot pass yet, late and firm: a stop planned on the brakes the driver leaves it to
        /// used to be begun as soon as the car was seen, at whatever small share that came to, so a racer coasted the last
        /// 60 m to it on a tenth of brake. Nothing until the stop asks for near half of them, then all it asks.
        /// Inside the gap it keeps, a light foot for whatever it still closes at: a slow drift onto the bumper ahead never asks
        /// for half the brakes, and down an 8 % grade the engine alone does not hold it (worked out offline: Gillespie Gap,
        /// a nudge at 1.5 m/s every kilometre or two).</summary>
        float StreetStopBrake(float asked, float gap, float need, float closing)
        {
            float late = asked * Mathf.InverseLerp(style.brakeAt - 0.05f, style.brakeAt + 0.1f, asked);
            if (gap >= need || closing <= 0.1f) return late;
            float last = 1.3f * closing * closing / (2f * Mathf.Max(gap - 1.5f, 0.3f)) / Mathf.Max(BrakeDecelNow, 1f) + 0.15f * (need - gap) / need;
            return Mathf.Max(late, Mathf.Clamp01(last));
        }

        /// <summary>
        /// THE TRAFFIC CAP WHERE IT IS NEEDED. "No more than its speed and some" held from 150 m away: a racer came off the
        /// gas, or braked, for a car it would reach four seconds later. The margin is for going BY it: until then the car may
        /// be as fast as it can still shed on under half of its brakes.
        /// </summary>
        float StreetCap(float theirs, float margin, float ahead, bool oncoming)
        {
            float a = BrakeDecelNow * 0.45f, d = Mathf.Max(ahead - 8f, 0f);
            // met head on: only the time until they meet is there to slow down in
            if (oncoming) return theirs + margin + a * d / Mathf.Max(Mathf.Max(car.forwardSpeed, 0f) + theirs, 10f);
            return theirs + Mathf.Sqrt(margin * margin + 2f * a * d);
        }

        /// <summary>For the harness: following, the reason each side of the car ahead was shut ("" = the crossing), when, and
        /// whether the car ahead was one of the oncoming stream.</summary>
        public string DebugShutL { get; private set; }
        public string DebugShutR { get; private set; }
        public float DebugShutAt { get; private set; } = -1f;
        public bool DebugShutOncoming { get; private set; }

        // ---------------------------------------------------------------- WHICH LINE

        /// <summary>How far on a street racer counts cars at least, tucked behind one (m).</summary>
        const float StreetLookMinM = 26f;
        const float WorthMostS = 8f, WorthLookM = 140f;

        /// <summary>
        /// WHAT A LINE IS WORTH (s): the time until this car, at the speed it would go, comes up on the next car of its own
        /// stream in that line, 8 s at most, less half the time it takes to get over there. Both lines beside the car
        /// ahead open, it took the nearer one, often in behind the next car: out of one queue into another.
        /// </summary>
        float LineWorth(TrafficSystem ts, float line, float myLat)
        {
            float free = Mathf.Max(lastFreeSpeed, car.forwardSpeed), best = WorthMostS;
            float myS = nearestIdx * path.spacing + Vector3.Dot(transform.position - path.GetPoint(nearestIdx), path.GetTangent(nearestIdx));
            float total = path.TotalLength;
            for (int i = 0; i < ts.Obstacles.Count && i < ts.ObstacleS.Count; i++)
            {
                var rb = ts.Obstacles[i];
                if (rb == null || (i < ts.ObstacleDir.Count && ts.ObstacleDir[i] < 0)) continue;
                float ahead = AheadOnRoad(ts, i, myS);
                if (!path.HasEnds) { if (ahead > total * 0.5f) ahead -= total; else if (ahead < -total * 0.5f) ahead += total; }
                if (ahead < 3f || ahead > WorthLookM) continue;
                int oi = path.NearestIndex(rb.position, nearestIdx);
                Vector3 r = Vector3.Cross(Vector3.up, path.GetTangent(oi)).normalized;
                float half = i < ts.ObstacleHalfW.Count ? ts.ObstacleHalfW[i] : 1f;
                if (Mathf.Abs(Vector3.Dot(rb.position - path.GetPoint(oi), r) - line) > half + MyHalfW + 0.2f) continue;
                float theirs = Vector3.Dot(rb.linearVelocity, path.GetTangent(oi));
                best = Mathf.Min(best, Mathf.Max(ahead - 4.5f, 0f) / Mathf.Max(free - theirs, 0.5f));
            }
            return best - 0.5f * Mathf.Abs(line - myLat) / LateralRateMps;
        }

        // ---------------------------------------------------------------- A LINE FURTHER OVER

        /// <summary>The line taken last tick past more than the car ahead (NaN: none), kept while it stays about as good.</summary>
        float farLine = float.NaN, farUntil;
        const float FarMostM = 8f, FarKeepM = 0.8f;
        /// <summary>For the harness: passes begun on a line that is not beside the car ahead.</summary>
        public int FarLines { get; private set; }
        /// <summary>For the harness: times it flashed a car it was held behind.</summary>
        public int Flashes { get; private set; }

        /// <summary>May it cross from <paramref name="from"/> to <paramref name="to"/> (metres right of the centre line)
        /// without meeting a car on the way: every one it crosses in front of or behind must be reached later than the
        /// crossing is done, and none may be level with it.</summary>
        bool CrossingClear(float from, float to, float myHalf)
        {
            float lo = Mathf.Min(from, to), hi = Mathf.Max(from, to), t = (hi - lo) / LateralRateMps;
            for (int i = 0; i < obs.Count; i++)
            {
                var o = obs[i];
                if (o.lat + o.half < lo - myHalf - 0.2f || o.lat - o.half > hi + myHalf + 0.2f) continue;
                if (o.z > -5.2f && o.z < 5f) return false;
                if (o.z >= 5f && (o.z - 4.5f) / Mathf.Max(o.closing, 0.3f) < t * 1.15f) return false;
            }
            return true;
        }

        // ---------------------------------------------------------------- FLASHING

        float heldBehind, flashNext, flashLampAt = -9f;
        int flashMask;
        CarLights myLights; bool lightsLooked;
        /// <summary>Held behind <paramref name="rb"/> this tick, <paramref name="gap"/> m off its bumper: after the
        /// driver's patience a flash of the headlamps, and that driver, if it is one who moves over, moves over.</summary>
        void StreetHeld(Rigidbody rb, float gap, float dt)
        {
            if (gap > 25f) return;
            heldBehind = Mathf.Min(heldBehind + 2f * dt, 30f);      // (StreetTick takes one dt off again)
            if (heldBehind < style.flashS || Time.time < flashNext) return;
            flashNext = Time.time + 5f;
            Flashes++;
            flashLampAt = Time.time;
            TrafficSystem.Instance?.FlashFrom(rb);
        }

        /// <summary>The clocks, and the lamps blinking twice after a flash (lit lamps only: by day there is nothing lit).</summary>
        void StreetTick(float dt)
        {
            heldBehind = Mathf.Max(0f, heldBehind - dt);
            float t = Time.time - flashLampAt;
            bool dark = t >= 0f && t < 0.55f && Mathf.Repeat(t, 0.28f) < 0.12f;
            if (!dark && flashMask == 0) return;
            if (!lightsLooked) { lightsLooked = true; myLights = GetComponentInChildren<CarLights>(); }
            if (myLights == null || (dark && !myLights.LitNow)) return;
            if (dark && flashMask == 0)
            {
                flashMask = 3 & ~myLights.lampOut;                   // only the lamps that work
                if (flashMask != 0) myLights.SetLampOut(myLights.lampOut | flashMask);
            }
            else if (!dark) FlashOff();
        }

        /// <summary>The lamps back on after a flash: also when the race ends, or the rules change, in the middle of one.</summary>
        void FlashOff()
        {
            if (flashMask != 0 && myLights != null) myLights.SetLampOut(myLights.lampOut & ~flashMask);
            flashMask = 0;
        }

        // ---------------------------------------------------------------- THE EDGE OF THE ROAD

        /// <summary>Per path: the bend each waypoint really has, and how sharply the road falls away or rises there.</summary>
        class RoadFacts { public Vector3[] of; public float[] peak, brow; }
        static readonly ConditionalWeakTable<TrackPath, RoadFacts> roadFacts = new ConditionalWeakTable<TrackPath, RoadFacts>();

        /// <summary>
        /// The baked curvature is averaged over five waypoints (20 m), so a short hairpin reads up to a quarter wider than
        /// it is. Here: the turn over two waypoints either side, unaveraged. And the vertical curvature over three: the
        /// old brow rule only kept a car from leaving the ground (0.6 g), not from losing the grip it corners on.
        /// Worked out once per path.
        /// </summary>
        const float PeakFromK = 1f / 200f, PeakMost = 1.3f;
        static RoadFacts FactsOf(TrackPath p)
        {
            var f = roadFacts.GetValue(p, _ => new RoadFacts());
            if (ReferenceEquals(f.of, p.waypoints)) return f;
            int n = p.Count;
            f.of = p.waypoints; f.peak = new float[n]; f.brow = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 a = p.GetPoint(i - 2), b = p.GetPoint(i), c = p.GetPoint(i + 2);
                Vector3 u = b - a, v = c - b; u.y = 0f; v.y = 0f;
                float len = 0.5f * (u.magnitude + v.magnitude);
                f.peak[i] = u.sqrMagnitude > 1f && v.sqrMagnitude > 1f && len > 1f ? Vector3.Angle(u, v) * Mathf.Deg2Rad / len : 0f;
                // never more than the averaging can hide: a kink in a straight is a drawing fault, not a bend
                float k0 = p.curvatures != null && i < p.curvatures.Length ? p.curvatures[i] : 0f;
                f.peak[i] = k0 > PeakFromK ? Mathf.Min(f.peak[i], k0 * PeakMost) : 0f;
                float d = 3f * p.spacing;
                f.brow[i] = -(p.GetPoint(i + 3).y - 2f * b.y + p.GetPoint(i - 3).y) / Mathf.Max(d * d, 1f);
            }
            if (p.HasEnds) for (int i = 0; i < n; i++) if (i < 3 || i > n - 4) { f.peak[i] = 0f; f.brow[i] = 0f; }
            return f;
        }

        /// <summary>The slowest car the throttle out of a fast bend is held for (m/s).</summary>
        const float BendThrottleFromMps = 20f;
        /// <summary>The brake kept back in a bend at its limit, a share.</summary>
        const float EdgeBrakeReserve = 0.15f;

        /// <summary>
        /// THE BRAKES A BEND LEAVES AT THE SPEED THE CAR HAS. The plan counted them at the speed it wants a waypoint further
        /// on, and planned on every bit of them: a car a little over the plan has more to hold in the bend and so LESS brake
        /// than planned, falls further behind it each waypoint, and is 56 km/h too fast at the hairpin at the end of a
        /// sweeper (Blowing Rock wp 1025, worked out offline: 116 km/h where the car holds 60; 3 km/h over with this).
        /// </summary>
        float EdgeBrakeAvail(float v, float k, float decel, float gripShare)
        {
            float use = Mathf.Clamp01(v * v * k / (9.81f * Mathf.Max(AIGrip.LateralG(car, PlanAeroCap ? Mathf.Min(v, PlanAeroMaxMps) : v) * limitShare * gripShare, 0.05f)));
            return decel * (1f - EdgeBrakeReserve * use) * Mathf.Max(MinBrakeInTurn, Mathf.Sqrt(1f - use * use));
        }

        /// <summary>A bend's planned speed, with the road's brow counted.</summary>
        static float EdgeCorner(float vc, float k, float brow)
        {
            if (float.IsInfinity(vc)) return vc;
            // over a brow the car is light by v2 x brow / g: the grip it corners on goes with it
            if (brow > 1e-4f && k > 1e-4f) vc /= Mathf.Sqrt(1f + vc * vc * brow / 9.81f);
            return vc;
        }

        /// <summary>How much further up the road to look for a bend: in a bend already, only part of the brakes is there
        /// (BrakeBack counts it), but the look ahead was a straight-line stop. A sweeper that tightened into a hairpin was
        /// seen when it was too late (Blowing Rock wp 1025: 170 m radius into 22 m).</summary>
        float EdgeScan(float speed)
        {
            float use = Mathf.Clamp01(speed * speed * path.curvatures[path.Wrap(nearestIdx)] / (9.81f * Mathf.Max(AIGrip.LateralG(car, Mathf.Min(speed, PlanAeroMaxMps)), 0.3f)));
            return 1f + 1.1f * use;
        }

        /// <summary>For the harness: how hard the car has to be held to stay on the road, over what it has left (over 1:
        /// it is going off), and seconds gathered up.</summary>
        public float DebugWide { get; private set; }
        public float GatherS { get; private set; }
        /// <summary>The slowest car the rule is for (m/s), the grip it always counts on (m/s2), the share of the need at
        /// which it starts to lift and has lifted, and the most brake it uses.</summary>
        const float GatherMinMps = 12f, GatherSpareMin = 0.8f, GatherFrom = 0.6f, GatherFull = 1.1f, GatherBrakeMax = 0.45f;

        /// <summary>
        /// RUNNING WIDE, IT LIFTS BEFORE THE EDGE. Its outer side is some metres from the edge of the tarmac and moving
        /// toward it; what the tyres have over the bend it is in is what can stop that. When stopping it takes more than
        /// about two thirds of what is left, the throttle comes off; when it takes all, the brakes go on lightly as well,
        /// within what the bend leaves of the tyres. Until now nothing looked at the edge at all: a car kept its foot in
        /// until its wheels were on the grass. A pass on the paved shoulder has the shoulder's edge.
        /// </summary>
        void GatherUp(float dt, float speed, ref float throttle, ref float brake)
        {
            DebugWide = 0f;
            var rb = car.Body;
            if (!EdgeHere || rb == null || speed < GatherMinMps || OnDeck || InJunctionZone || path.Count < 8) return;
            // the road's direction and curve where the car is, between waypoints
            Vector3 p0 = path.GetPoint(nearestIdx - 1), p1 = path.GetPoint(nearestIdx), p2 = path.GetPoint(nearestIdx + 1);
            Vector3 u = p1 - p0, w = p2 - p1; u.y = 0f; w.y = 0f;
            if (u.sqrMagnitude < 0.01f || w.sqrMagnitude < 0.01f) return;
            float f = Mathf.Clamp(Vector3.Dot(transform.position - p1, (u + w).normalized) / Mathf.Max(path.spacing, 0.5f), -0.5f, 0.5f);
            Vector3 tan = Vector3.Slerp(u.normalized, w.normalized, 0.5f + f).normalized;
            Vector3 right = new Vector3(tan.z, 0f, -tan.x);
            float vLat = Vector3.Dot(rb.linearVelocity, right), vAlong = Mathf.Max(Vector3.Dot(rb.linearVelocity, tan), 1f);
            float side = vLat >= 0f ? 1f : -1f, vo = Mathf.Abs(vLat);
            float edge = RoadHalfHere(side > 0f ? 1 : -1) + (side > 0f && DebugOnVerge ? VergeSideM : 0f);
            float room = edge - (side * DebugRoadLat + MyHalfW);
            if (room > 3.5f || vo < 0.25f) return;
            // what the bend takes: the road turning away from the side the car drifts to needs grip as well
            float turn = Vector3.SignedAngle(u, w, Vector3.up) * Mathf.Deg2Rad / Mathf.Max(path.spacing, 0.5f);
            float bend = vAlong * vAlong * turn * -side;            // + when the car drifts to the outside
            float has = 9.81f * AIGrip.LateralG(car, Mathf.Min(speed, PlanAeroMaxMps));
            float spare = Mathf.Max(has - bend, GatherSpareMin);
            float need = vo * vo / (2f * Mathf.Max(room, 0.15f));
            DebugWide = need / spare;
            float g = Mathf.InverseLerp(GatherFrom, GatherFull, DebugWide);
            if (g <= 0f) return;
            GatherS += dt;
            throttle *= 1f - g;
            if (DebugWide > GatherFull)
            {
                float use = Mathf.Clamp01(Mathf.Abs(rb.angularVelocity.y * speed) / Mathf.Max(has, 1f));
                float b = Mathf.Min(GatherBrakeMax * Mathf.Clamp01(DebugWide - GatherFull + 0.3f), Mathf.Max(0.12f, Mathf.Sqrt(Mathf.Max(0f, 1f - use * use))));
                brake = Mathf.Max(brake, b);
            }
        }

        /// <summary>
        /// THE THROTTLE A FAST BEND LEAVES: at speed the engine still asks a third of the driven tyres, and out of a long
        /// sweeper at the limit the pedal went straight to the floor (the two known crash places, Beech Gap wp 1900 and
        /// Mt. Mitchell wp 1000, are both where a long fast bend opens). The drive takes no more than what the bend leaves
        /// of the driven axle.
        /// </summary>
        float BendThrottle(float speed)
        {
            if (!EdgeHere || speed < BendThrottleFromMps || car.Body == null) return 1f;
            float mu = 9.81f * AIGrip.LateralG(car, Mathf.Min(speed, PlanAeroMaxMps));
            float use = Mathf.Clamp01(Mathf.Abs(car.Body.angularVelocity.y * speed) / Mathf.Max(mu, 1f));
            float rear = 1f - car.frontDriveShare;
            // the weight on the driven wheels (all four on a four-wheel drive)
            float on = rear > 0.9f ? 1f - car.weightDistFront : rear < 0.1f ? car.weightDistFront : 1f;
            float cap = mu * on * 1.1f * Mathf.Sqrt(Mathf.Max(0.02f, 1f - use * use)) / Mathf.Max(EnginePull(speed), 0.5f);
            // only in a bend: on the straight the traction pedal and the tyres decide, as before
            return Mathf.Lerp(1f, Mathf.Clamp(cap, 0.15f, 1f), Mathf.InverseLerp(0.35f, 0.65f, use));
        }

        // ---- KEEP RIGHT FOR ONCOMING CARS (airace2, 2026-12-25) ----
        /// <summary>
        /// Little Switzerland at MEDIUM: a rival on the centre line and an oncoming car stood nose to nose in a hairpin, each waiting
        /// for the other, and the field behind them for up to 43 s. The line to the RIGHT of an oncoming car is the smallest step
        /// that clears it; where that lay left of "keep to your own lane" (leftLimit) the line was refused, and with no line left
        /// the racer stopped where it was. Most often so where the oncoming driver had pulled over to his own side. Now the line
        /// is that limit: further right, further from him. It is still asked everything else (tarmac, verge, other cars).
        /// And where they do stand nose to nose (the back-up that was there asks for 7 m of clear road, so never with a queue behind):
        /// after <see cref="NoseStandS"/> the racer, never the traffic car, backs up 3 to 4.6 m, nearly straight, and goes by on
        /// its right. Not with the player's car behind it: then it waits.
        /// </summary>
        public static bool KeepRightOn = AIRoadGrip.Switch("PSX_AI_KEEPRIGHT", false);
        /// <summary>For the harness: oncoming cars whose right-hand line lay left of the lane's limit (counted with the row off too: each
        /// was a refusal), those of them this car then had a line for, and back-ups nose to nose.</summary>
        public static int LimitMet, KeptRight, NoseBackUps;
        /// <summary>Both under this (m/s, 3 mph) for this long (s), this near (m, centre to centre).</summary>
        const float NoseStandMps = 1.34f, NoseStandS = 2f, NoseNearM = 11f;
        /// <summary>It backs up this far (m, 15 ft), stops this short of a car behind, and starts with a metre and a half less than
        /// the whole way clear (10 ft); the player's car this near behind (m): it waits.</summary>
        const float NoseBackM = 4.6f, NoseBehindStopM = 1f, NoseBackSpareM = 1.6f, NosePlayerBehindM = 12f;
        float noseStand; bool backNose, keptThis; Rigidbody keptRightOf;

        /// <summary>The line right of an oncoming car: the step that clears it, or the lane's own limit where that is further right;
        /// and clear of the cars queued behind it (in the hairpin two stood there, nearer the middle than the first: Clear()
        /// asks about them too, and the limit alone would have been refused for the second). On the tarmac.</summary>
        float KeepRightLine(float right, float leftLimit, int block, float passEnd, float air, float tarmacEdge)
        {
            if (!KeepRightOn || OldRules) return right;
            float line = right;
            if (line - lineOffset < leftLimit) line = leftLimit + lineOffset + 0.01f;
            for (int i = 0; i < obs.Count; i++)
            {
                var o = obs[i];
                if (i == block || !o.oncoming || o.z < -3f || o.z > passEnd + 25f || o.lat > line) continue;
                line = Mathf.Max(line, Mathf.Min(o.lat + o.half + MyHalfW + air + 0.01f, tarmacEdge));
            }
            return line;
        }

        void CountKeepRight(Rigidbody rb, bool ok)
        {
            if (rb != keptRightOf) { keptRightOf = rb; keptThis = false; LimitMet++; }
            if (ok && !keptThis) { keptThis = true; KeptRight++; }
        }

        /// <summary>Nose to nose with an oncoming car that stands, long enough.</summary>
        bool NoseToNose(float dt, float speed)
        {
            bool nose = KeepRightOn && !OldRules && standBlockOncoming && standBlockZ < NoseNearM && speed < NoseStandMps;
            noseStand = nose ? noseStand + dt : Mathf.Max(0f, noseStand - 2f * dt);   // (the block flickers off for a tick now and then)
            return nose && noseStand > NoseStandS;
        }

        /// <summary>Backing off an oncoming car: the nose to 12 degrees right of the road and no further, so that the tail stays in the lane
        /// (on the full lock of the other back-ups it swung 6 m across).</summary>
        float NoseBackSteer()
        {
            Vector3 t = Vector3.ProjectOnPlane(path.GetTangent(nearestIdx), Vector3.up), f = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            return -Mathf.Clamp((12f - Vector3.SignedAngle(t, f, Vector3.up)) / 20f, -1f, 1f) * BackUpSteer;
        }

        bool PlayerBehind()
        {
            var rm = RaceManager.Instance; var p = rm != null ? rm.playerCar : null;
            if (p == null || p == car) return false;
            Vector3 lo = transform.InverseTransformPoint(p.transform.position);
            return lo.z < -0.5f && lo.z > -(NosePlayerBehindM + 2f * CarHalfLenM) && Mathf.Abs(lo.x) < 3f;
        }

        // ---- DROPPING IN WITHOUT STOPPING (airace2, 2026-12-25; "drivers slow") ----
        /// <summary>
        /// Out near or over the centre line with somebody oncoming within 130 m, a rival gives its place up and drops in behind the car
        /// on its right. Three rules did that, all with the brake alone and no word on how slow is slow enough: they braked down to
        /// the 14 km/h under which they are off, let go, and braked again for the next car coming by. Little Switzerland at MEDIUM:
        /// 129 s of it in one race, 27 times from over 40 to under 25 km/h, once from 100 to 14 with the road ahead empty; and
        /// whoever came behind stood too. To get in behind a car it takes to be a little slower than THAT car: 4 m/s, or 10 when the
        /// oncoming one is there within <see cref="DropInSoonS"/>. With nobody on its right it only steers back in, and half past
        /// that car and no slower it goes on, in front of it. In the last <see cref="DropInLastS"/> all the brake there is, as before.
        /// </summary>
        public static bool DropInOn = AIRoadGrip.Switch("PSX_AI_DROPIN", false);
        /// <summary>For the harness: seconds these rules held back the brake, and of those, on past a car that was braking.</summary>
        public static float DropInSpared, DropInFront;
        const float DropInSlowerMps = 4f, DropInSoonMps = 10f, DropInSoonS = 3.5f, DropInLastS = 1.5f, DropInPerMps = 0.2f, DropInFrontM = 2.4f;

        void DropIn(float ask, ref float lift, ref float brake)
        {
            float l = 1f, b = ask;
            wantsInAt = Time.time;
            var ts = TrafficSystem.Instance;
            if (DropInOn && !OldRules && ts != null && !MeetsOncomingIn(ts, DropInLastS))
            {
                float v = Mathf.Max(car.forwardSpeed, 0f);
                if (!BesideOnRight(v, out float z, out float lat, out float theirs, out bool braking) || (z < -DropInFrontM && v > theirs - 1f)) l = b = 0f;
                // not in behind a car that is itself braking: it falls back by itself, so on and in front of it where its lane is free
                else if (braking && v > theirs - 1f && LaneFreeAhead(lat, v)) { l = b = 0f; DropInFront += Time.fixedDeltaTime; }
                else
                {
                    // ...and where it brakes for something ahead: well below it, on all of the rule's brake
                    float over = v - Mathf.Max(theirs - (braking || MeetsOncomingIn(ts, DropInSoonS) ? DropInSoonMps : DropInSlowerMps), 0f);
                    if (over <= 0f) l = b = 0f; else if (!braking) b = Mathf.Min(b, over * DropInPerMps);
                }
                if (b < ask) DropInSpared += Time.fixedDeltaTime;
            }
            lift = Mathf.Max(lift, l);
            brake = Mathf.Max(brake, b);
        }

        /// <summary>The car level with this one on its right, the nearest to level: a racer, or traffic going our way (last tick's list
        /// where the rule stands above it).</summary>
        bool BesideOnRight(float v, out float z, out float lat, out float theirs, out bool braking)
        {
            z = lat = theirs = 0f; braking = false; float best = float.PositiveInfinity; Rigidbody who = null;
            float at = Vector3.Dot(transform.position - path.GetPoint(nearestIdx), RightAt(nearestIdx));
            var rm = RaceManager.Instance;
            if (rm != null)
                foreach (var o in rm.allCars)
                {
                    if (o == null || o == car || !o.gameObject.activeInHierarchy) continue;
                    Vector3 lo = transform.InverseTransformPoint(o.transform.position);
                    if (lo.x < 0.5f || lo.x > 4f || lo.z < -5f || lo.z > 6f || Mathf.Abs(lo.y) > 3f || Mathf.Abs(lo.z) >= best) continue;
                    best = Mathf.Abs(lo.z); z = lo.z; lat = at + lo.x; theirs = o.forwardSpeed; braking = o.brakeInput > 0.15f && theirs > 2f; who = null;
                }
            for (int i = 0; i < obs.Count; i++)
            {
                var o = obs[i];
                if (o.oncoming || o.lat - at < 0.5f || o.lat - at > 4f || o.z < -5f || o.z > 6f || Mathf.Abs(o.z) >= best) continue;
                best = Mathf.Abs(o.z); z = o.z; lat = o.lat; theirs = Mathf.Max(v - o.closing, 0f); braking = false; who = o.rb;
            }
            // (a traffic car has no pedal to look at: its speed over the last quarter of a second)
            if (who != null)
            {
                if (who != dropSeen || Time.time - dropSeenAt > 0.5f) { dropSeen = who; dropSeenAt = Time.time; dropSeenV = theirs; dropBrakes = false; }
                else if (Time.time - dropSeenAt > 0.25f) { dropBrakes = dropSeenV - theirs > 2f * (Time.time - dropSeenAt); dropSeenAt = Time.time; dropSeenV = theirs; }
                braking = dropBrakes;
            }
            return best < 99f;
        }
        Rigidbody dropSeen; float dropSeenAt, dropSeenV; bool dropBrakes;

        /// <summary>Room to go in ahead of the car on the right: nothing slower in its lane that this car would have to brake for, and a gap to go into.</summary>
        bool LaneFreeAhead(float lat, float v)
        {
            float Need(float u) => 2f * CarHalfLenM + 8f + Mathf.Max(0f, v * v - u * u) / 12f;
            for (int i = 0; i < obs.Count; i++)
            {
                var o = obs[i];
                if (o.oncoming || o.z < 2f || Mathf.Abs(o.lat - lat) > o.half + MyHalfW + 0.2f) continue;
                if (o.z < Need(Mathf.Max(v - o.closing, 0f))) return false;
            }
            var rm = RaceManager.Instance;
            if (rm != null)
                foreach (var o in rm.allCars)
                {
                    if (o == null || o == car || !o.gameObject.activeInHierarchy) continue;
                    Vector3 lo = transform.InverseTransformPoint(o.transform.position);
                    if (lo.z < 2f || lo.z > 80f || Mathf.Abs(lo.y) > 6f) continue;
                    int oi = path.NearestIndex(o.transform.position, nearestIdx);
                    if (Mathf.Abs(Vector3.Dot(o.transform.position - path.GetPoint(oi), RightAt(oi)) - lat) > 2f * MyHalfW + 0.2f) continue;
                    if (lo.z < Need(Mathf.Max(o.forwardSpeed, 0f))) return false;
                }
            return true;
        }

        /// <summary>An oncoming car, moving or standing, met within this many seconds.</summary>
        bool MeetsOncomingIn(TrafficSystem ts, float seconds)
        {
            var bodies = ts.Obstacles;
            if (path == null || ts.ObstacleS.Count != bodies.Count) return true;   // not known: as before
            float mine = Mathf.Max(car.forwardSpeed, 0f), total = path.TotalLength;
            float myS = nearestIdx * path.spacing + Vector3.Dot(transform.position - path.GetPoint(nearestIdx), path.GetTangent(nearestIdx));
            for (int i = 0; i < bodies.Count; i++)
            {
                var rb = bodies[i];
                if (rb == null || i >= ts.ObstacleDir.Count || ts.ObstacleDir[i] >= 0) continue;
                float ahead = AheadOnRoad(ts, i, myS);
                if (!path.HasEnds) { if (ahead > total * 0.5f) ahead -= total; else if (ahead < -total * 0.5f) ahead += total; }
                if (ahead > -3f && ahead < (mine + new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude) * seconds + 4.6f) return true;
            }
            return false;
        }

        // ---- MAKING ROOM (airace2, 2026-12-25) ----
        /// <summary>
        /// The other half of dropping in: the car on the RIGHT of one that has to get back in. It took no notice (the mark was set and
        /// nobody read it): out on the left counts as having room, for the road's whole width was asked, the oncoming lane with it.
        /// Now it moves to its right edge, and where it is level or up to a length and a half behind, with nobody close behind it, it
        /// eases off the gas for <see cref="RoomEaseS"/> at the most. It never brakes for it. Ahead, it keeps its foot down: that
        /// opens the gap sooner. Only between rivals: the player's car asks for nothing and is asked for nothing.
        /// </summary>
        public static bool MakeRoomOn = AIRoadGrip.Switch("PSX_AI_MAKEROOM", false);
        /// <summary>For the harness: cars let in, and seconds of gas given up for it.</summary>
        public static int RoomsMade; public static float RoomEased;
        const float RoomEaseS = 1.5f, RoomLift = 0.7f, RoomBackS = 4f, RoomBehindM = 4f, RoomOncomingS = 5f;
        float wantsInAt = -99f, roomT, roomLastAt = -99f; Rigidbody roomFor;
        /// <summary>This car is giving up a pass and wants back into its lane.</summary>
        public bool WantsIn => Time.time - wantsInAt < 0.2f && !Retired;

        bool MakeRoom(RaceManager rm, float roadHalf, ref float wanted, ref float slew, ref float lift)
        {
            if (Time.time - roomLastAt > RoomBackS) { roomT = 0f; roomFor = null; }
            if (car.forwardSpeed < DropBehindMinMps || WantsIn) return false;
            AIDriver who = null; float z = 0f; bool rightTaken = false;
            foreach (var o in rm.allCars)
            {
                if (o == null || o == car || !o.gameObject.activeInHierarchy) continue;
                Vector3 lo = transform.InverseTransformPoint(o.transform.position);
                if (Mathf.Abs(lo.y) > 3f || Mathf.Abs(lo.z) > 8f) continue;
                if (lo.x > 0.5f && lo.x < 4f && Mathf.Abs(lo.z) < 6f) rightTaken = true;
                if (o == rm.playerCar || lo.x > -0.5f || lo.x < -4f || lo.z < -4.6f || lo.z > 6.9f) continue;
                var oa = o.GetComponent<AIDriver>();
                if (oa != null && oa.enabled && oa.WantsIn && (who == null || Mathf.Abs(lo.z) < Mathf.Abs(z))) { who = oa; z = lo.z; }
            }
            if (who == null) return false;
            roomLastAt = Time.time;
            for (int i = 0; i < obs.Count && !rightTaken; i++) rightTaken = obs[i].lat > DebugRoadLat + 0.5f && Mathf.Abs(obs[i].z) < 6f;
            if (!rightTaken)
            {
                float edge = Mathf.Max(roadHalf - TarmacKeepM, 0.3f) - lineOffset;
                if (wanted < edge) { wanted = edge; slew = Mathf.Max(slew, AvoidSlew); }
            }
            if (who.car.Body != roomFor) { roomFor = who.car.Body; RoomsMade++; }
            if (z > -1f && roomT < RoomEaseS && BehindClear(RoomBehindM))
            {
                roomT += Time.fixedDeltaTime; RoomEased += Time.fixedDeltaTime;
                lift = Mathf.Max(lift, RoomLift);
            }
            return true;
        }

        // ---- LOOK BEFORE CHANGING LANES (airace2, 2026-12-25) ----
        /// <summary>
        /// University City at MEDIUM: the Skyline, at 120 km/h beside a slower car's lane and clear of it, moved 1.3 m over to the right in
        /// the last second and hit that car at 12 m/s; two rivals ran into it. Each rule that moves a car across asks about the car it
        /// is made for, and none about the one standing where it goes. So this is asked last, of the line all of them came to: a
        /// slower car in it that this car is clear of now, and could no longer brake for once there, keeps it out: it goes as far
        /// over as it stays clear (not asked with an oncoming car within the guard: back into its lane comes first, and the brakes
        /// of dropping in are for that). The dodge round a rival dead ahead asks both sides and takes the free one.
        /// </summary>
        public static bool LaneLookOn = AIRoadGrip.Switch("PSX_AI_LANELOOK", false);
        /// <summary>For the harness: lines held back (times, for the player's car, seconds, of those for a car beside, the longest), and
        /// dodges sent to the other side.</summary>
        public static float LanesHeld, LanesHeldBeside, LaneHoldMax; public static int LaneHolds, LaneHoldsHim, DodgesTurned;
        /// <summary>For the trace: the line all the rules came to (m right of the middle), the car the pass rule deals with, and its line round it.</summary>
        public float DebugAimLine { get; private set; }
        public float DebugAimPick { get; private set; } = float.NaN;
        public Rigidbody DebugAimRb { get; private set; }

        float LatNow => Vector3.Dot(transform.position - path.GetPoint(nearestIdx), RightAt(nearestIdx));

        /// <summary>Every car counts, the player's and the traffic's too: beside (from a car's length ahead to half a length clear behind,
        /// unless that one is falling back) this car comes no nearer to it than <see cref="LaneClearM"/> between the doors, and with an
        /// oncoming car about as well: "leave room" marks only a car it had to push, and the pull back into the lane went into the door
        /// of one that stood out far enough by itself. Not in the last <see cref="DropInLastS"/>: then a door is the smaller harm.</summary>
        void LaneLook(ref float wanted, bool oncoming)
        {
            float me = LatNow, v = Mathf.Max(car.forwardSpeed, 0f), line = lineOffset + wanted, to = line;
            var rm = RaceManager.Instance; var ts = TrafficSystem.Instance;
            bool right = line > me, him = false, beside = false;
            if (Mathf.Abs(line - me) < 0.1f || (oncoming && ts != null && MeetsOncomingIn(ts, DropInLastS))) { holdNow = 0f; return; }
            void Ask(float z, float lat, float half, float theirs, bool his)
            {
                float need = half + MyHalfW + LaneClearM, off = lat - me;
                if (off > 0f != right) return;
                bool level = z > -3f * CarHalfLenM && z < 2f * CarHalfLenM;
                if (level)
                {
                    if (Mathf.Abs(z) > CarHalfLenM * 1.6f && Mathf.Abs(off) < need * 0.6f) return;   // in line behind or ahead: following
                    if (z < -2f * CarHalfLenM && theirs < v - 2f) return;                            // falling back
                }
                else
                {
                    if (oncoming || z < 0f || v - theirs < 1f || Mathf.Abs(off) < need) return;      // in its path already: the pass and the brakes deal with it
                    if (z - 2f * CarHalfLenM > (v * v - theirs * theirs) / (2f * SideLookBrakeMps2) + v * 0.5f) return;   // time to brake once there
                }
                float was = to;
                to = right ? Mathf.Max(me, Mathf.Min(to, lat - need)) : Mathf.Min(me, Mathf.Max(to, lat + need));
                if (to != was) { him |= his; beside |= level; }
            }
            for (int i = 0; i < obs.Count; i++)
                if (obs[i].traffic && !obs[i].oncoming) Ask(obs[i].z, obs[i].lat, obs[i].half, Mathf.Max(v - obs[i].closing, 0f), false);
            if (rm != null)
                foreach (var o in rm.allCars)
                {
                    if (o == null || o == car || !o.gameObject.activeInHierarchy) continue;
                    Vector3 l = transform.InverseTransformPoint(o.transform.position);
                    if (l.z < -3f * CarHalfLenM || l.z > 90f || OtherFloor(l) || (l.z > 2f * CarHalfLenM && v - o.forwardSpeed < 1f)) continue;
                    int oi = path.NearestIndex(o.transform.position, nearestIdx);
                    Ask(l.z, Vector3.Dot(o.transform.position - path.GetPoint(oi), RightAt(oi)), HalfAcrossOf(o), Mathf.Max(o.forwardSpeed, 0f), o == rm.playerCar);
                }
            if (Mathf.Abs(to - line) < 0.05f) { if (Time.time - holdSeen > 0.5f) holdNow = 0f; return; }
            wanted = to - lineOffset;
            float dt = Time.fixedDeltaTime;
            if (holdNow <= 0f) { LaneHolds++; if (him) LaneHoldsHim++; }
            holdNow += dt; holdSeen = Time.time; LanesHeld += dt; if (beside) LanesHeldBeside += dt;
            if (holdNow > LaneHoldMax) LaneHoldMax = holdNow;
        }
        float holdNow, holdSeen;
        /// <summary>Between the doors at the least (m).</summary>
        const float LaneClearM = 0.2f;

        /// <summary>The dodge's line to this side: no slower car in it, nobody level (the last tick's list: the rule stands above it).</summary>
        bool DodgeSideFree(float dir, float closeness, CarController round)
        {
            float me = LatNow, to = lineOffset + dir * AvoidMaxM * closeness, v = Mathf.Max(car.forwardSpeed, 0f);
            for (int i = 0; i < obs.Count; i++)
            {
                var o = obs[i];
                if (o.rb == round.Body || o.z < -5f || Mathf.Abs(o.lat - to) >= o.half + MyHalfW + 0.2f || Mathf.Abs(o.lat - me) < o.half + MyHalfW + 0.2f) continue;
                if (o.z < 5f || o.oncoming) return false;
                float theirs = Mathf.Max(v - o.closing, 0f);
                if (o.closing > 1f && o.z - 2f * CarHalfLenM < (v * v - theirs * theirs) / (2f * SideLookBrakeMps2) + v * 0.5f) return false;
            }
            return true;
        }

        // ==================================================================
        //  PASS WITH ROOM (airace round 4, 12-25; LAB row RIVALS PASS WITH ROOM, PSX_AI_WIDEPASS)
        //  The Independence Sprint at MEDIUM (12-25, raced with PC143's rules and flat out): going by traffic, a rival took a line
        //  half a metre from the other car's side with a whole free lane beyond it (689 of 745 looks), and then the brakes,
        //  because half a metre is close: 16 to 20 m/s over the other car's speed at most. 22 and 34 s a rival, more than any
        //  other rule. Now the line has 1.7 m between the sides where the road has it, the middle of the gap where another car
        //  is beyond. And a car that hangs on the tail it wants to go round drops back first (OffItsTail).
        // ==================================================================
        public static bool WidePassOn = AIRoadGrip.Switch("PSX_AI_WIDEPASS", false);
        /// <summary>For the harness: seconds on a wider line, tails let go of (the field's).</summary>
        public static float WidePassS;
        public static int TailsLetGo;
        /// <summary>The rivals with the row on; the stand-in for the owner always: he goes by traffic like that.</summary>
        bool PassWide => AsHim || (WidePassOn && !OldRules);
        const float WideAirM = 1.7f, WideFullM = 1.2f, WideEdgeM = 0.6f;

        /// <summary>The line beside the car it passes, further out on the same side: on the tarmac, this side of the centre line of a
        /// two-way road (over it the pass window's own line stays), short of the oncoming guard, half way to the next car over.</summary>
        float WiderLine(float pick, float itsLat, float itsHalf, int block, float passEnd, float leftLimit, float tarmacEdge, bool twoWayHere, float myHalf)
        {
            float side = pick < itsLat ? -1f : 1f, touch = itsLat + side * (itsHalf + myHalf), want = touch + side * WideAirM;
            // (12-25, the second race with it: at the tarmac's very edge the Skyline ran along the barrier, climbed it and lay on its side)
            float edge = tarmacEdge - WideEdgeM;
            if (side < 0f)
            {
                float lim = Mathf.Max(-edge, leftLimit + lineOffset);
                if (twoWayHere) lim = Mathf.Max(lim, OverLineM + myHalf);
                want = Mathf.Max(want, lim);
            }
            else want = Mathf.Min(want, edge);
            for (int i = 0; i < obs.Count; i++)
            {
                if (i == block) continue;
                var o = obs[i];
                if (o.z < -6f || o.z > passEnd + (o.oncoming ? 25f : 0f) || (o.lat - pick) * side <= 0f) continue;
                float mid = (touch + o.lat - side * (o.half + myHalf)) * 0.5f;
                if ((want - mid) * side > 0f) want = mid;
            }
            if ((want - pick) * side < 0.1f || !ShoulderClear(want, passEnd)) return pick;
            WidePassS += Time.fixedDeltaTime;
            return want;
        }

        /// <summary>OUT ON THE WIDE LINE AND BACK ACROSS ITS NOSE (Independence, 12-25: three of four hard hits). 3 to 4 m beside the
        /// slower car it was in neither this car's corridor nor its home lane, so the pass was forgotten and the racer steered home
        /// with that car 20 to 40 m ahead BETWEEN the two, saw it again and braked too late. A car between here and the home line
        /// stays the one to deal with until this one is by.</summary>
        bool AcrossItsNose(float itsLat, float itsZ, float closing, bool oncoming, float myLat)
        {
            return PassWide && StreetRace && !oncoming && closing > 0.3f && itsZ < closing * 4f + 10f && (itsLat - myLat) * (itsLat - lineOffset) < 0f;
        }

        /// <summary>The room it will really have when it gets there: the wide line only as far as it can move over by then; never less than
        /// the narrow line's, which is what counted before.</summary>
        float RoomByThen(float pick, float tightPick, float itsLat, float halves, float myLat, float tHit)
        {
            float side = pick < itsLat ? -1f : 1f, at = Mathf.MoveTowards(myLat, pick, LateralRateMps * 0.8f * Mathf.Clamp(tHit, 0f, 10f));
            return Mathf.Max(Mathf.Abs(tightPick - itsLat) - halves, Mathf.Min((at - itsLat) * side, Mathf.Abs(pick - itsLat)) - halves);
        }

        /// <summary>HELD BACK FROM ITS LINE (Independence, 12-25, 15 s after the green): the Skyline's line round a sedan lay where the
        /// Supra was driving beside it, RIVALS LEAVE ROOM kept it in its lane, and it came at the sedan at 25 m/s as if it had a
        /// lane's room. The final line half a metre and more short of the planned one for a tenth of a second: no wide pass, PC143's
        /// caps for a close one.</summary>
        bool PinnedIn(float pick, float itsLat, float dt)
        {
            float side = pick < itsLat ? -1f : 1f;
            pinT = !float.IsNaN(DebugAimLine) && (pick - DebugAimLine) * side > 0.5f ? Mathf.Min(pinT + dt, 0.3f) : Mathf.Max(pinT - dt, 0f);
            return pinT > 0.1f;
        }
        float pinT;

        Rigidbody hookRb; float hookT, hookGap, hookUntil;
        /// <summary>HANGING ON ITS TAIL (Independence, 12-25, 40 to 245 s): the bumpers touched before the move across was done, the
        /// touch held the car where it was, a third of its width behind the police car, and it pushed that car along at 69 km/h for
        /// 204 s with a free lane beside it. No nearer and no further for a second while it wants by: off the throttle until there
        /// are two metres more, then round.</summary>
        bool OffItsTail(Rigidbody rb, float gap, float across, float closing, float dt, ref float lift, ref float brake)
        {
            if (rb != hookRb) { hookRb = rb; hookT = 0f; hookUntil = -1f; }
            bool hangs = gap < 5f && across > 0f && Mathf.Abs(closing) < 1.5f && car.forwardSpeed > 5f;
            hookT = hangs ? hookT + dt : 0f;
            if (hookT > 1.2f && Time.time > hookUntil) { hookGap = gap; hookUntil = Time.time + 2f; hookT = 0f; TailsLetGo++; }
            if (Time.time > hookUntil || gap > hookGap + 2f || across <= 0f) return false;
            lift = 1f; brake = Mathf.Max(brake, 0.3f);
            return true;
        }

        /// <summary>The same for the traffic cap: the room to a car up the road where this one will be when it gets there, not where
        /// it is now (it was held back for a car it had long begun to move out for).</summary>
        float RoomWhenThere(float lat, float half, float myLat, float myHalf, float ahead, float theirs)
        {
            float now = Mathf.Abs(lat - myLat) - half - myHalf;
            if (!PassWide || !StreetRace || ahead < 6f || float.IsNaN(DebugAimLine)) return now;
            float t = Mathf.Clamp((ahead - 4.5f) / Mathf.Max(car.forwardSpeed - theirs, 1f), 0f, 10f);
            float at = Mathf.MoveTowards(myLat, DebugAimLine, LateralRateMps * 0.8f * t);
            return Mathf.Max(now, Mathf.Abs(lat - at) - half - myHalf);
        }

        /// <summary>With a lane's room between them a good driver goes by half as fast again, a weak one hardly faster.</summary>
        float WideNerve(float room) => 1f + Mathf.Lerp(0.1f, 0.5f, SkillShare) * Mathf.InverseLerp(WideFullM, PassRoomEasyM, room);
    }
}
