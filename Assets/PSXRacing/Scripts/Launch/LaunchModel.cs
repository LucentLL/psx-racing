using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE STANDING START'S OWN PHYSICS (owner, 2026-12-24, playing PC141: "A standard racing game feature that needs
    /// to be added is enabling the throttle before a race starts, allowing racers to perform burnouts or start at
    /// their ideal RPM to get a jump").
    ///
    /// The driving model has no engine inertia and no wheel speed of its own: the revs are the road speed's, and from
    /// rest the clutch holds one fixed figure (CarController.LaunchTargetRPM). A start cannot be won or lost with
    /// that. This file adds, for the grid and the first moments after GO only:
    ///
    ///   an ENGINE that turns by itself: crank inertia, the manifold filling, friction, the limiter;
    ///   a CLUTCH that slips from the revs the driver really has: the torque it passes and the energy stored in the
    ///     flywheel do the work;
    ///   DRIVEN WHEELS that can turn faster than the road, on a tire whose grip rises to a peak at a little slip and
    ///     falls off when it spins.
    ///
    /// Everything here is a pure function of its arguments: the car (CarController.Launch.cs), the tach's mark
    /// (<see cref="Estimate"/>), the rivals and the offline check all run the same lines. No figure in here rewards a
    /// "perfect" start: the mark is WHERE this model leaves quickest, found by running it.
    ///
    /// Units: rpm, N.m, N, m/s, kg.m2, seconds.
    /// </summary>
    public static class LaunchModel
    {
        const float RadPerRpm = Mathf.PI / 30f;

        // ---- the tire, as a share of the friction circle the driving model gives it --------------------------------
        // The circle (1.0) is what that model hands a wheel asked for more than it can hold, spinning or not. A real
        // tire holds more than that at 10-15% slip and less once it is smoking; both sides of that are here, set so
        // that a start with the pedal held flat from before GO comes out where PC141's start did.
        /// <summary>Grip at the best slip, in circles.</summary>
        public const float GripPeak = 1.22f;
        /// <summary>Grip of a tire spinning freely, in circles.</summary>
        public const float GripSpin = 0.95f;
        /// <summary>Tread speed over road speed (m/s) at the peak, at rest; and more per m/s of road speed.</summary>
        public const float PeakSlip = 0.6f, PeakSlipPerMps = 0.04f;
        /// <summary>How quickly the grip falls past the peak (m/s of extra slip to lose 63% of the difference).</summary>
        public const float SpinFall = 2.2f;
        /// <summary>Between these road speeds the tire's two figures fade back to the driving model's 1.0.</summary>
        public const float FadeFrom = 11f, FadeTo = 18f;

        // ---- the engine -------------------------------------------------------------------------------------------
        /// <summary>Drag of a closed throttle, as a share of peak torque, at standstill and more at the redline.</summary>
        public const float DragLow = 0.15f, DragHigh = 0.15f;
        /// <summary>The ignition cut's length on the limiter: the bounce you hear.</summary>
        public const float CutSeconds = 0.055f;

        /// <summary>What does not change during a start. Built by <see cref="Make"/>.</summary>
        public struct Car
        {
            public float idle, redline, limit;
            /// <summary>Crank, flywheel and clutch.</summary>
            public float inertia;
            /// <summary>Share of full torque a free-revving engine speeds up with (it never fills as a loaded one does).</summary>
            public float freeShare;
            public float peakNm;
            /// <summary>First gear x final drive; driveline efficiency; driven wheel radius.</summary>
            public float gear, eff, radius;
            /// <summary>Driven wheels, brakes and shafts, as mass at the tread.</summary>
            public float wheelKg;
            /// <summary>The revs the clutch is slipped at when it is done right, and the torque it passes there.</summary>
            public float hold, footNm;
            /// <summary>The clutch never pulls the engine under this.</summary>
            public float floor;
            /// <summary>Everything the clutch can carry once it is fully home.</summary>
            public float clutchNm;
            /// <summary>Air past the closed throttle, as a share of all it can pass: what keeps it idling (<see cref="Cylinders"/>).</summary>
            public float idleAir;
            /// <summary>The revs the driving model's own start holds the clutch at (<see cref="NotLess"/>); 0: not asked.</summary>
            public float oldHold;
        }

        public struct State
        {
            public float rpm;
            /// <summary>How far the manifold has filled, 0..1: the pedal the engine feels.</summary>
            public float air;
            /// <summary>Ignition cut still to run (limiter).</summary>
            public float cut;
            /// <summary>How fast the driven tread runs over the road, m/s.</summary>
            public float slip;
            /// <summary>The clutch pedal coming up, 0..1.</summary>
            public float foot;
            /// <summary>The clutch has caught the road speed.</summary>
            public bool home;
            /// <summary>The clutch has been asked for more than it was made for and is slipping hot, 0..1.</summary>
            public float burnt;
            /// <summary>Force the tires put down, in circles (last step).</summary>
            public float share;
            public bool onLimiter;
        }

        /// <summary>Crankshaft, flywheel and clutch from the displacement (a rotary is given its two rotors by the
        /// caller); a built engine has a lighter flywheel, 4% a power stage.</summary>
        public static float InertiaFor(float litres, int powerStage) =>
            (0.05f + 0.05f * Mathf.Clamp(litres, 0.6f, 9f)) * (1f - 0.04f * Mathf.Clamp(powerStage, 0, 4));

        /// <param name="torque">Full-throttle crank torque at an rpm, boost as it settles there.</param>
        /// <param name="gripN">The friction circle under the driven wheels while the car is pulling away.</param>
        public static Car Make(float idle, float redline, float limit, float inertia, float peakNm, float gear, float eff,
                               float radius, bool allWheels, System.Func<float, float> torque, float gripN)
        {
            var c = new Car
            {
                idle = idle, redline = redline, limit = Mathf.Max(limit, redline * 0.9f), inertia = Mathf.Max(0.05f, inertia),
                peakNm = Mathf.Max(1f, peakNm), gear = Mathf.Max(1f, Mathf.Abs(gear)), eff = eff, radius = Mathf.Max(0.15f, radius),
                wheelKg = allWheels ? 60f : 34f,
            };
            // from idle to the redline in 0.8 s at the quickest, whatever the engine: a key is on or off, and an engine
            // that crossed its whole band in one tap could not be set to anything
            float span = (c.redline - c.idle) * RadPerRpm, sum = 0f;
            for (int i = 0; i < 8; i++) sum += torque(Mathf.Lerp(c.idle, c.redline, (i + 0.5f) / 8f));
            float mean = Mathf.Max(1f, sum / 8f);
            c.freeShare = Mathf.Min(0.6f, c.inertia * span / (0.8f * mean));
            float idles = Drag(in c, c.idle);
            c.idleAir = Mathf.Min(1f, idles / Mathf.Max(1f, Lifts(in c, c.idle, torque(c.idle)) + 0.85f * idles)) * c.idle / c.limit;

            // THE REVS THE CLUTCH WANTS. Where the engine's torque alone puts the tires at their peak, if it can; the
            // lowest such figure, but never down in the bottom of the range. An engine too weak for that is slipped
            // where it pulls hardest.
            float needNm = FootOfPeak * GripPeak * gripN * c.radius / (c.gear * c.eff);
            float lo = Mathf.Lerp(c.idle, c.redline, 0.36f), hi = Mathf.Min(c.redline * 0.82f, c.limit - 400f);
            c.hold = 0f;
            float best = 0f;
            for (float r = lo; r <= hi; r += 50f) best = Mathf.Max(best, torque(r));
            for (float r = lo; r <= hi; r += 50f)
            {
                float t = torque(r);
                if (t >= needNm * 1.12f) { c.hold = r; c.footNm = needNm; break; }
                if (t >= best * 0.985f) { c.hold = r; c.footNm = Mathf.Min(t, needNm); }   // the highest revs of the flat top
            }
            if (c.hold <= 0f) { c.hold = 0.5f * (lo + hi); c.footNm = Mathf.Min(torque(c.hold), needNm); }
            c.floor = Mathf.Max(c.idle * 1.15f, c.hold * FloorShare);
            c.clutchNm = Mathf.Max(2.2f * c.peakNm, 1.6f * needNm);
            return c;
        }
        /// <summary>The clutch is feathered to keep the engine over this share of its best launch revs: a start from too
        /// few revs bogs there until the road speed has caught up.</summary>
        public const float FloorShare = 0.35f;

        // ---- the engine by itself ----------------------------------------------------------------------------------

        /// <summary>The manifold follows the pedal in a few turns of the crank: slowly at idle, at once up high.</summary>
        public static float Fill(float air, float pedal, float rpm, float dt)
        {
            float tau = pedal > air ? Mathf.Clamp(120f / Mathf.Max(300f, rpm), 0.04f, 0.16f) : 0.06f;
            return Mathf.Lerp(air, pedal, 1f - Mathf.Exp(-dt / tau));
        }

        /// <summary>
        /// HOW FULL THE CYLINDERS GET (12-30). The pedal turns a flap, and a flap a quarter open lets the same air past in a second at any
        /// revs: at idle, where the engine asks for little, that is all it can take, up high it is a sip. The pedal used to count as a share
        /// of the torque at every revs alike. So half of it could not lift an engine off its idle (friction took more than that), and a
        /// little more ran it to the limiter: there were no revs in between that a foot could hold. Now every place of the pedal has its own.
        /// Flat down it is what it was, and so is the engine with the foot off it. PSX_REVRULE=0: as before, for the checks.
        /// </summary>
        public static bool FollowPedal = System.Environment.GetEnvironmentVariable("PSX_REVRULE") != "0";
        public static float Cylinders(in Car c, float air, float rpm)
        {
            if (!FollowPedal) return air;
            float flap = 1f - Mathf.Cos(0.5f * Mathf.PI * Mathf.Clamp01(air));
            float flow = c.idleAir * Mathf.Clamp01(air / 0.05f) * (1f - flap) + flap;
            return Mathf.Min(1f, flow * c.limit / Mathf.Max(c.idle * 0.8f, rpm));
        }
        /// <summary>Full torque of an engine turning free. A big turbo's sheet has next to nothing at idle, and one car of 321 did not rev at all, flat
        /// down: what idles can also lift itself.</summary>
        static float Lifts(in Car c, float rpm, float fullNm) => FollowPedal ? Mathf.Max(fullNm * c.freeShare, 0.6f * Drag(in c, rpm)) : fullNm * c.freeShare;
        /// <summary>What the crank gives with this much air at these revs, after its own friction, N.m.</summary>
        public static float Crank(in Car c, float air, float rpm, float fullNm) { float f = Cylinders(in c, air, rpm); return fullNm * f - Drag(in c, rpm) * (1f - f); }
        /// <summary>Where a pedal held still holds the engine without a load, on paper (for the checks).</summary>
        public static float RevsAt(in Car c, float pedal, System.Func<float, float> torque, float from, float seconds = 4f)
        {
            var s = new State { rpm = from }; float sum = 0f; int n = 0;
            for (float t = 0f; t < seconds; t += 1f / 60f) { FreeRev(in c, ref s, pedal, torque(s.rpm), 1f / 60f); if (t > seconds - 0.5f) { sum += s.rpm; n++; } }
            return sum / n;
        }

        static float Drag(in Car c, float rpm) => c.peakNm * (DragLow + DragHigh * Mathf.Clamp01(rpm / c.redline));

        /// <summary>Clutch in, or no load: the engine revs by itself (one physics tick).</summary>
        /// <param name="fullNm">Its torque at these revs, boost included, pedal flat.</param>
        public static void FreeRev(in Car c, ref State s, float pedal, float fullNm, float dt)
        {
            s.air = Fill(s.air, Mathf.Clamp01(pedal), s.rpm, dt);
            s.slip = 0f; s.foot = 0f; s.home = false; s.share = 0f;
            float fill = Cylinders(in c, s.air, s.rpm);
            float nm = Cut(in c, ref s, dt) ? 0f : Lifts(in c, s.rpm, fullNm) * fill;
            nm -= Drag(in c, s.rpm) * (1f - 0.85f * fill);
            s.rpm = Mathf.Clamp(s.rpm + nm / c.inertia / RadPerRpm * dt, c.idle, c.limit);
        }

        /// <summary>The limiter: over it the spark stops for a moment, the revs drop back, and it comes on again.</summary>
        static bool Cut(in Car c, ref State s, float dt)
        {
            if (s.cut > 0f) s.cut -= dt;
            else if (s.rpm >= c.limit - 40f && s.air > 0.05f) s.cut = CutSeconds;
            s.onLimiter = s.cut > 0f;
            return s.onLimiter;
        }

        // ---- the tire ----------------------------------------------------------------------------------------------

        /// <summary>Force of a driven tire in circles, at a tread speed over the road speed.</summary>
        public static float Grip(float slip, float roadMps)
        {
            float fade = Mathf.Clamp01((roadMps - FadeFrom) / (FadeTo - FadeFrom));
            float peak = Mathf.Lerp(GripPeak, 1f, fade), spin = Mathf.Lerp(GripSpin, 1f, fade);
            float at = PeakSlip + PeakSlipPerMps * roadMps;
            if (slip <= 0f) return 0f;
            if (slip < at) return peak * Mathf.Sin(0.5f * Mathf.PI * slip / at);
            return spin + (peak - spin) * Mathf.Exp(-(slip - at) / SpinFall);
        }

        // ---- the start ---------------------------------------------------------------------------------------------

        public const int Substeps = 16;
        /// <summary>Between these slips (m/s) the driver goes from having the wheels in hand (he feathers the pedal round the
        /// peak, as the driving model always assumed) to having lost them: then only a lift or the road speed ends it.</summary>
        public const float HandFrom = 1.6f, HandTo = 4.5f;
        const float BiteSeconds = 0.10f;
        /// <summary>The clutch asks the tires for this share of their peak when it is slipped at the right revs.</summary>
        /// <summary>What a clutch takes before it slips by itself, in peak torques of its engine; and what it loses hot.</summary>
        const float ClutchAsk = 1.22f, BurntLoss = 0.34f;
        /// <summary>From too few revs the clutch passes this share of what the engine makes; the rest brings the revs up.</summary>
        const float BogShare = 0.80f;
        const float FootOfPeak = 0.95f;

        /// <summary>
        /// One physics tick of the clutch coming in. Returns the force on the road (N), never against the car.
        /// </summary>
        /// <param name="fullNm">Crank torque at the present revs, boost and faults included, pedal flat.</param>
        /// <param name="gripN">The friction circle under the driven wheels this tick.</param>
        public static float Launch(in Car c, ref State s, float pedal, float fullNm, float roadMps, float gripN, float dt)
        {
            float h = dt / Substeps, sum = 0f;
            float v = Mathf.Max(0f, roadMps);
            float toCrank = c.gear / c.radius / RadPerRpm;      // m/s at the tread -> rpm at the crank
            float push = c.gear * c.eff / c.radius;             // N.m at the clutch -> N at the tread
            gripN = Mathf.Max(100f, gripN);
            s.air = Fill(s.air, Mathf.Clamp01(pedal), s.rpm, dt);
            bool cut = Cut(in c, ref s, dt);
            float drag = Drag(in c, s.rpm) * (1f - s.air);
            float full = (cut ? 0f : fullNm * s.air) - drag;
            for (int i = 0; i < Substeps; i++)
            {
                float gap = s.rpm - (v + s.slip) * toCrank;     // engine over gearbox
                s.foot = Mathf.Min(1f, s.foot + h / BiteSeconds);
                // the foot: at the launch revs what the tires can take this moment (the weight is still going back);
                // from more revs it hits harder, from fewer it asks the same and drags the engine down
                float over = Mathf.Max(1f, s.rpm / c.hold);
                float feel = Mathf.Min(c.footNm, FootOfPeak * GripPeak * gripN / push);
                float ask = feel * over * over;
                // a clutch asked for much more than the engine's own torque while the tires hold is what slips then: it
                // burns, passes less, and needs a moment to come back
                bool burning = !s.home && s.slip < HandFrom && ask > ClutchAsk * c.peakNm;
                s.burnt = Mathf.MoveTowards(s.burnt, burning ? 1f : 0f, h / (burning ? 0.10f : 1.6f));
                float can = s.home ? c.clutchNm : Mathf.Min(c.clutchNm, ask * s.foot) * (1f - BurntLoss * s.burnt);
                // in hand: the revs are held where the clutch works; lost: the pedal is the pedal
                float hand = 1f - Mathf.Clamp01((s.slip - HandFrom) / (HandTo - HandFrom));
                float eng = full;
                if (hand > 0f)
                {
                    float at = PeakSlip + PeakSlipPerMps * v;
                    float held = s.home
                        ? Grip(at, v) * gripN / push * (1f + 1.5f * (at - s.slip) / at)   // round the slip the tires hold best at
                        : can + c.inertia * (Mathf.Max(c.hold, s.rpm - gap + 60f) - s.rpm) * RadPerRpm / 0.15f;
                    eng = Mathf.Lerp(full, Mathf.Clamp(held, -drag, full), hand);
                }
                // never under the floor: the clutch is let slip instead
                float spare = eng + c.inertia * (s.rpm - c.floor) * RadPerRpm / 0.04f;
                if (!s.home && s.rpm < c.hold * 0.97f) spare = Mathf.Min(spare, eng * BogShare);
                can = Mathf.Clamp(can, 0f, Mathf.Max(0f, spare));
                // the plates: what they carry is the smaller of what the foot allows and what the difference in speed drags
                // through them; once that is the second, they turn together
                float stick = 12f * gap * RadPerRpm * Mathf.Clamp01(c.inertia / 0.12f);
                float nm = Mathf.Clamp(stick, -c.clutchNm * 0.5f, can);
                if (!s.home) s.home = v > 1f && stick < can;
                else if (stick > c.clutchNm) s.home = false;
                float road = Grip(s.slip, v) * gripN;
                s.slip = Mathf.Max(0f, s.slip + (nm * push - road) / c.wheelKg * h);
                s.rpm = Mathf.Clamp(s.rpm + (eng - nm) / c.inertia / RadPerRpm * h, c.idle * 0.8f, c.limit);
                sum += Mathf.Max(0f, road);
            }
            float n = sum / Substeps;
            s.share = n / gripN;
            return n;
        }

        /// <summary>
        /// NOBODY LEAVES SLOWER THAN IN PC141 (12-25): a start from the clutch's revs or more, the pedal held flat among them, never
        /// pushes less than the driving model's own start would at this moment. From fewer revs it does: that is the bog.
        /// </summary>
        /// <param name="oldNm">Crank torque at <see cref="OldRpm"/>, boost and faults included.</param>
        public static float NotLess(in Car c, float push, float fromRpm, float oldNm, float gripN) =>
            c.oldHold > 0f && fromRpm >= c.hold ? Mathf.Max(push, Mathf.Min(gripN, oldNm * c.gear * c.eff / c.radius)) : push;
        /// <summary>The revs that start has at a road speed (CarController.UpdateGearbox): the clutch's, handed over to the road's by
        /// 3.5 m/s.</summary>
        public static float OldRpm(in Car c, float roadMps)
        {
            float v = Mathf.Max(0f, roadMps), road = v * c.gear / c.radius / RadPerRpm;
            return Mathf.Clamp(Mathf.Lerp(Mathf.Max(road, c.oldHold), road, v / 3.5f), c.idle, c.limit);
        }

        /// <summary>Is the start over: the clutch home, the wheels gripping, the car rolling on its own revs.</summary>
        public static bool Over(in Car c, in State s, float roadMps, float fullNm, float gripN)
        {
            if (roadMps > FadeTo + 1f && s.slip < 1.5f) return true;
            if (!s.home || s.slip > PeakSlip + PeakSlipPerMps * roadMps || roadMps < 3.6f) return false;
            // an engine that cannot spin them any more has nothing left to feather
            return fullNm * c.gear * c.eff / c.radius < 0.98f * gripN || roadMps > FadeTo;
        }

        // ---- the burnout -------------------------------------------------------------------------------------------

        /// <summary>Friction of rubber spinning on the spot, in circles: the smoke is carrying the tire.</summary>
        public const float BurnGrip = 0.62f;
        /// <summary>
        /// The car stands, the driven wheels turn. <paramref name="holdN"/>: what the brakes hold those very wheels with
        /// (the front brakes against a front-driver, the lever against the rears). Returns true while they spin.
        /// </summary>
        public static bool Burn(in Car c, ref State s, float pedal, float fullNm, float gripN, float holdN, float dt)
        {
            float toCrank = c.gear / c.radius / RadPerRpm, push = c.gear * c.eff / c.radius;
            s.air = Fill(s.air, Mathf.Clamp01(pedal), s.rpm, dt);
            float fill = Cylinders(in c, s.air, s.rpm);
            bool cut = Cut(in c, ref s, dt);
            float drag = Drag(in c, s.rpm) * (1f - fill);
            float full = (cut ? 0f : fullNm * fill) - drag;
            float h = dt / Substeps;
            for (int i = 0; i < Substeps; i++)
            {
                float gap = s.rpm - s.slip * toCrank;
                s.foot = Mathf.Min(1f, s.foot + h / 0.10f);
                float spare = full + c.inertia * (s.rpm - c.floor) * RadPerRpm / 0.04f;
                float can = Mathf.Clamp(c.clutchNm * s.foot, 0f, Mathf.Max(0f, spare));
                float nm = Mathf.Clamp(12f * gap * RadPerRpm * Mathf.Clamp01(c.inertia / 0.12f), -c.clutchNm * 0.5f, can);
                float road = (s.slip < 1.5f ? Mathf.Lerp(1.05f, BurnGrip, s.slip / 1.5f) : BurnGrip) * gripN + holdN;
                s.slip = Mathf.Max(0f, s.slip + (nm * push - road) / c.wheelKg * h);
                s.rpm = Mathf.Clamp(s.rpm + (full - nm) / c.inertia / RadPerRpm * h, c.idle * 0.8f, c.limit);
            }
            s.home = false; s.share = 0f;
            return s.slip > 0.8f;
        }

        // ---- the driven tires' heat --------------------------------------------------------------------------------
        // 1 = warm, sticky; from 1.25 the tread goes greasy. A burnout of about three seconds warms them; they cool on
        // the way into the first corner.
        public const float HeatPerSecond = 0.38f, HeatFullSlip = 9f, HeatCoolSeconds = 14f, HeatMost = 2f;
        public const float WarmGain = 0.05f, GreasyLoss = 0.09f;

        public static float Heat(float heat, float slip, float dt)
        {
            heat += HeatPerSecond * Mathf.Clamp01(slip / HeatFullSlip) * dt;
            return Mathf.Clamp(heat - heat / HeatCoolSeconds * dt * (slip > 1f ? 0f : 1f), 0f, HeatMost);
        }

        /// <summary>The driven tires' grip at a heat: +5% warm, falling to -4% when they have been cooked.</summary>
        public static float HeatGrip(float heat)
        {
            if (heat <= 0f) return 1f;
            float warm = Mathf.SmoothStep(0f, 1f, heat);
            float cooked = Mathf.Clamp01((heat - 1.25f) / 0.75f);
            return 1f + WarmGain * warm - GreasyLoss * cooked;
        }

        // ---- the mark ----------------------------------------------------------------------------------------------

        /// <summary>
        /// Seconds this car needs for the first 60 feet from standing at <paramref name="rpm"/>, the pedal flat at GO: the
        /// same steps the car itself takes, on a flat road, with the weight going back as it pulls.
        /// </summary>
        /// <param name="gripAt">The driven wheels' friction circle (N) at a forward acceleration (m/s2).</param>
        public static float Estimate(in Car c, System.Func<float, float> torque, System.Func<float, float> gripAt, float massKg,
                                     float rpm, float air, float metres = SixtyFeet)
        {
            const float dt = 1f / 60f;
            var s = new State { rpm = Mathf.Clamp(rpm, c.idle, c.limit), air = air };
            float v = 0f, x = 0f, a = 0f, t = 0f;
            float toCrank = c.gear / c.radius / RadPerRpm, push = c.gear * c.eff / c.radius;
            bool over = false;
            while (x < metres && t < 8f)
            {
                float grip = gripAt(a), f;
                if (!over)
                {
                    float nm = torque(s.rpm);
                    f = NotLess(in c, Launch(in c, ref s, 1f, nm, v, grip, dt), rpm, torque(OldRpm(in c, v)), grip);
                    over = Over(in c, in s, v, nm, grip);
                }
                else f = Mathf.Min(grip, torque(Mathf.Clamp(v * toCrank, c.idle, c.limit)) * push);
                a = Mathf.Lerp(a, f / massKg, 0.25f);
                v += f / massKg * dt; x += v * dt; t += dt;
            }
            return t;
        }
        public const float SixtyFeet = 18.288f;
    }
}
