using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE CAR ON ITS MARK (owner, 2026-12-24: "enabling the throttle before a race starts, allowing racers to perform
    /// burnouts or start at their ideal RPM to get a jump"). Held: the driving model holds the car as it holds a parked
    /// one, and the engine turns by itself (<see cref="LaunchModel"/>). Gas with the brake or the lever: the driven wheels
    /// spin on the spot. After GO the clutch comes in from the revs there are, and once the wheels have the road the car is
    /// the driving model's again.
    ///
    /// <see cref="LaunchGrid"/> says which cars and when; nothing in here runs for a car it never put on its mark, and every
    /// hook in CarController.cs is an <c>if</c> on <see cref="Grid"/> or a multiplier of exactly 1.
    /// </summary>
    public partial class CarController
    {
        public enum GridPhase
        {
            Off,
            /// <summary>On the mark before GO: nothing moves the car.</summary>
            Held,
            /// <summary>GO was given; the driver still has the clutch in, or his foot on the brake.</summary>
            Armed,
            /// <summary>The clutch is coming in.</summary>
            Launch,
        }
        public GridPhase Grid { get; private set; }
        /// <summary>Held on its mark, before GO or after it with the clutch still in.</summary>
        public bool OnMark => Grid == GridPhase.Held || Grid == GridPhase.Armed;

        /// <summary>How fast the driven tread runs over the road, m/s (0 = it grips), for the sound and the marks.</summary>
        public float GridSlip => Grid == GridPhase.Off ? 0f : gridState.slip;
        /// <summary>The driven wheels are turning on the spot.</summary>
        public bool GridBurning { get; private set; }
        /// <summary>Heat in the driven tires from a burnout: 1 = warm, past 1.25 greasy.</summary>
        public float TireHeat { get; private set; }
        /// <summary>Seconds of burnout since the car was put on its mark.</summary>
        public float GridBurnSeconds { get; private set; }
        /// <summary>What the last start was made of, for the checks: revs at the moment the clutch came in.</summary>
        public float LaunchedAtRPM { get; private set; } = -1f;
        /// <summary>Staged at the drag strip (DragRun): the brake is his clutch foot here, so gas with it only revs the engine.</summary>
        [System.NonSerialized] public bool GridNoBurn;

        LaunchModel.Car gridCar;
        LaunchModel.State gridState;
        /// <summary>Under this much gas, from idle, GO is no launch but a car that drives off; so long the foot may take to get past it.</summary>
        const float LightPedal = 0.6f, LightSeconds = 0.25f;
        float gridT, gridQuietT, gridLightT, gridDriven, gridBuiltGrip, gridPeak = 1f, gridSide = 1f;
        float gridMuFront = 1f, gridMuRear = 1f;
        int gridGear = -9, gridTeleport;

        bool GridDrives(bool front) => front ? frontDriveShare > 0.001f : frontDriveShare < 0.999f;

        // ---- the switch --------------------------------------------------------------------------------------------

        /// <summary>Put the car on its mark (before GO). May be called every frame.</summary>
        public void GridHold()
        {
            if (Grid == GridPhase.Held || Body == null || Body.isKinematic) return;
            Grid = GridPhase.Held;
            gridState = new LaunchModel.State { rpm = Mathf.Max(idleRPM, currentRPM) };
            gridGear = -9; gridTeleport = TeleportCount;
            gridT = gridQuietT = 0f; gridDriven = 0f;
            GridBurnSeconds = 0f; GridBurning = false; LaunchedAtRPM = -1f;
            gridEven = false; gridEvenM = GridEvenWhole;
        }

        /// <summary>GO: from now on the first gas without a brake lets the clutch in.</summary>
        public void GridGo()
        {
            if (Grid != GridPhase.Held) return;
            Grid = GridPhase.Armed;
            gridT = gridQuietT = gridLightT = 0f;
        }

        // AN EVEN START (LaunchGrid.Even): a grid without the room for a jump leaves as every grid left before 12-25. The driving model
        // starts from idle and without boost, as it always did, whatever the needle showed; the needle and the voice come down to its
        // revs by the slew that model has, as when the clutch bites. Warm tires wait for the first 60 feet to be over.
        bool gridEven;
        float gridOldRpm, gridShownRpm, gridEvenM = GridEvenWhole;
        const float GridEvenWhole = LaunchModel.SixtyFeet + 20f;

        /// <summary>GO on such a grid: the car is the driving model's at once, exactly as if it had stood at idle.</summary>
        public void GridEven()
        {
            if (Grid != GridPhase.Held) return;
            GridRelease();
            gridEven = true; gridEvenM = 0f; gridTeleport = TeleportCount;
            gridShownRpm = currentRPM; gridOldRpm = idleRPM;
            if (HasTurbo) Boost = 0f;
            throttleInput = 0f; brakeInput = 0.3f;   // the gas comes after GO, as it did there: one already down was a step (a foot by 60 ft) early
        }

        /// <summary>FixedUpdate, behind the forces: the model keeps its own revs, the rest of the game sees the needle on its way.</summary>
        void GridEvenShow(float dt)
        {
            gridOldRpm = currentRPM;
            gridShownRpm = Mathf.MoveTowards(gridShownRpm, gridOldRpm, 12000f * dt);
            if (Mathf.Abs(gridShownRpm - gridOldRpm) < 1f) gridEven = false; else currentRPM = gridShownRpm;
        }

        /// <summary>The car is the driving model's again, at the revs it has.</summary>
        public void GridRelease()
        {
            if (Grid == GridPhase.Off) return;
            wheelSpin = Grid == GridPhase.Launch ? Mathf.Clamp01(gridState.slip / 8f) : 0f;
            wheelspinRatio = wheelSpin;
            Grid = GridPhase.Off;
            GridBurning = false;
            gridState.slip = 0f;
        }

        // ---- the hooks ---------------------------------------------------------------------------------------------

        /// <summary>UpdateGearbox, first line: the tires cool; true = the box and the revs are the start's this tick.</summary>
        bool GridBox(float dt)
        {
            if (TireHeat > 0f)
            {
                if (!GridBurning)   // (never while it burns: the first tick brings less than the floor)
                {
                    TireHeat = LaunchModel.Heat(TireHeat, 0f, dt);
                    if (TireHeat < 0.02f) TireHeat = 0f;
                }
                float g = LaunchModel.HeatGrip(TireHeat);
                if (gridEvenM < GridEvenWhole)
                {
                    gridEvenM += Mathf.Abs(forwardSpeed) * dt;
                    g = Mathf.Lerp(Mathf.Min(1f, g), g, (gridEvenM - LaunchModel.SixtyFeet) / 20f);
                }
                gridMuFront = GridDrives(true) ? g : 1f;
                gridMuRear = GridDrives(false) ? g : 1f;
            }
            if (gridEven)
            {
                if (Body.isKinematic || TeleportCount != gridTeleport) gridEven = false; else currentRPM = gridOldRpm;
            }
            if (Grid == GridPhase.Off) return false;
            if (Body.isKinematic || (TeleportCount != gridTeleport && Grid != GridPhase.Held)) { GridRelease(); return false; }
            gridTeleport = TeleportCount;
            if (currentGear < 1) currentGear = 1;      // on the mark the brake is a brake
            reverseHold = 0f;
            return true;
        }

        /// <summary>The boost, as TurboTorqueMult keeps it, from the revs the engine has by itself: an engine turning without
        /// a load makes little exhaust, one that pulls makes all of it.</summary>
        float GridTorque(float pedal, bool loaded, float dt)
        {
            var engine = Engine;
            Boost = engine.StepBoost(Boost, gridState.rpm, pedal, loaded ? 1f : GridFreeBoost, dt);
            return engine.Nm(gridState.rpm, 1f, engine.Share(Boost), faultAccelMult, heatAccelMult);
        }
        /// <summary>What the driving model's own start would have from the engine at this road speed.</summary>
        float GridOldTorque(float pedal)
        {
            float r = LaunchModel.OldRpm(in gridCar, forwardSpeed);
            var engine = Engine;
            return r >= revLimitRPM - 50f ? 0f : engine.Nm(r, pedal, engine.Share(Boost), faultAccelMult, heatAccelMult);
        }
        /// <summary>Share of its boost a turbo makes on an engine revving free.</summary>
        public const float GridFreeBoost = 0.3f;

        /// <summary>TireForces: the push of the driven wheels this tick, N (0 on the mark).</summary>
        float GridDrive(float dt)
        {
            if (gridDriven <= 1f) gridDriven = GridCircle(0f);
            GridModel();
            gridT += dt;
            float pedal = Mathf.Clamp01(throttleInput);
            bool braked = brakeInput > 0.25f || handbrakeInput;
            gridQuietT = pedal < 0.03f ? gridQuietT + dt : 0f;
            RevLimiterActive = false;
            float push = 0f;

            if (Grid == GridPhase.Armed)
            {
                // A LIGHT FOOT AT GO (12-30). The start that follows is one with the revs up and the pedal down. From idle and with a fifth of
                // the gas there was no torque in it at all: the car stood, or rolled back down the slope. Such a car just drives off
                // (and since the revs follow the pedal, a third of it has 2,800 of them and still no start in it: that foot drives off too)
                bool light = pedal > 0.05f && !braked && (pedal < 0.35f || pedal < LightPedal && gridState.rpm < gridCar.hold * 0.5f);
                gridLightT = light ? gridLightT + dt : 0f;
                if (gridLightT > LightSeconds) { GridRelease(); return 0f; }   // (a foot on its way down has got there by then)
                if (light) { }
                else if (pedal > 0.05f && !braked) { Grid = GridPhase.Launch; gridT = 0f; LaunchedAtRPM = gridState.rpm; }
                // nobody is starting: the brake is the driver's own again (reverse), or he has let everything go
                else if (gridQuietT > (braked ? 0.2f : 1.5f)) { GridRelease(); return 0f; }
            }
            if (OnMark)
            {
                float hold = GridBurnHold();
                // the clutch is only dropped when the engine can keep them turning, WITH THIS PEDAL (12-30), and only from some revs. Where the
                // sum was wrong and they stand, it is let out again and not tried twice with the same foot
                if (pedal < 0.1f || !braked) gridDud = 0f;
                gridStandT = GridBurning && gridState.slip < 0.5f ? gridStandT + dt : 0f;
                if (LaunchModel.FollowPedal && gridStandT > 0.6f) gridDud = pedal + 0.08f;
                bool burn = pedal > 0.25f && pedal >= gridDud && braked && !GridNoBurn &&
                            (GridBurning || gridState.rpm > Mathf.Lerp(idleRPM, redlineRPM, 0.38f)) &&
                            GridMostNm(pedal) * gridCar.gear * gridCar.eff / gridCar.radius > (LaunchModel.BurnGrip * gridDriven + hold) * 1.04f;
                float nm = GridTorque(pedal, burn, dt);
                if (burn)
                {
                    LaunchModel.Burn(in gridCar, ref gridState, pedal, nm, gridDriven, hold, dt);
                    GridBurning = true;
                    GridBurnSeconds += gridState.slip > 1.5f ? dt : 0f;
                    TireHeat = LaunchModel.Heat(TireHeat, gridState.slip, dt);
                }
                else
                {
                    if (GridBurning) { GridBurning = false; gridState.slip = 0f; }
                    LaunchModel.FreeRev(in gridCar, ref gridState, pedal, nm, dt);
                }
            }
            else
            {
                GridBurning = false;
                float nm = GridTorque(pedal, true, dt);
                push = LaunchModel.Launch(in gridCar, ref gridState, pedal, nm, forwardSpeed, gridDriven, dt);
                push = LaunchModel.NotLess(in gridCar, push, pedal < LightPedal ? gridCar.hold : LaunchedAtRPM, GridOldTorque(pedal), gridDriven);   // (half a pedal: never less than driving off with it)
                if (currentGear != gridGear || brakeInput > 0.1f || handbrakeInput || gridT > 10f ||
                    (gridQuietT > 0.35f && (forwardSpeed > 3.6f || gridQuietT > 2f)) ||
                    LaunchModel.Over(in gridCar, in gridState, forwardSpeed, nm, gridDriven))
                {
                    currentRPM = Mathf.Clamp(gridState.rpm, idleRPM, revLimitRPM);
                    RevLimiterActive = gridState.onLimiter;
                    GridRelease();
                    return push;
                }
            }
            currentRPM = Mathf.Clamp(gridState.rpm, idleRPM, revLimitRPM);
            RevLimiterActive = gridState.onLimiter;
            float v = Mathf.Max(0f, forwardSpeed);
            gridPeak = Mathf.Max(1f, LaunchModel.Grip(LaunchModel.PeakSlip + LaunchModel.PeakSlipPerMps * v, v));
            gridSide = 1f / (1f + Mathf.Max(0f, gridState.slip - 1f) * 0.5f);
            return push;
        }

        /// <summary>What stands against wheels turned on the spot, N: hardly anything behind a rear drive (the brakes hold the
        /// front); on a front drive the same brakes hold the very wheels, so it takes the lever; all four driven push.</summary>
        float GridBurnHold()
        {
            if (frontDriveShare < 0.001f) return 0.05f * gridDriven;
            if (frontDriveShare > 0.999f) return brakeInput > 0.25f && !handbrakeInput ? 3f * gridDriven : 0.05f * gridDriven;
            return 0.55f * gridDriven;
        }

        /// <summary>Can it do a burnout here, as it is today: first gear against the driven tires, by GridDrive's own rule? All four driven: never.</summary>
        public bool GridCanBurn()
        {
            if (frontDriveShare > 0.001f && frontDriveShare < 0.999f || gearRatios == null || gearRatios.Length == 0) return false;
            float nm = 1f; for (float r = 500f; r < revLimitRPM; r += 100f) nm = Mathf.Max(nm, GridSettledTorque(r));
            return nm * Mathf.Abs(gearRatios[0]) * finalDrive * drivetrainEfficiency / wheelRadius > (LaunchModel.BurnGrip + 0.05f) * 1.04f * GridCircle(0f);
        }

        /// <summary>TireForces, once a wheel's circle is in the axle's total: what the tire holds at its best slip.</summary>
        float GridCap(bool front, float circle) => GridDrives(front) ? circle * gridPeak : circle;

        /// <summary>The start's push over the driven wheels, each by its own circle.</summary>
        float GridShare(float force, float cap) => force * cap / Mathf.Max(1f, gridPeak * gridDriven);

        /// <summary>TireForces, a wheel's contact as the smoke, the marks, the sound and the drawn wheel read it.</summary>
        void GridWheel(int i, bool front, float vLong)
        {
            if (!GridDrives(front)) return;
            float slip = gridState.slip;
            float slide = Mathf.Max(0f, slip - LaunchModel.PeakSlip - LaunchModel.PeakSlipPerMps * Mathf.Abs(vLong));
            wheelContacts[i].longSlide = slide;
            wheelContacts[i].slide = Mathf.Max(wheelContacts[i].slide, slide);
            wheelRunsAhead[i] = slip;
            wheelStands[i] = OnMark && slip < 0.3f;
        }

        /// <summary>TireForces, after the wheels.</summary>
        void GridAfter(float frontCircle)
        {
            gridDriven = (GridDrives(true) ? frontCircle : 0f) + (GridDrives(false) ? rearCircleTotal : 0f);
            float spin = Mathf.Clamp01((gridState.slip - 1f) / 7f);
            // the power-oversteer push belongs to a car on the move
            wheelspinRatio = Grid == GridPhase.Launch ? spin : 0f;
            wheelSpin = Mathf.MoveTowards(wheelSpin, spin, Time.fixedDeltaTime * 6f);
        }

        // ---- the car as the model wants it --------------------------------------------------------------------------

        /// <summary>Built when the car is put on its mark, and again when the gear or the grip under it has changed.</summary>
        void GridModel()
        {
            if (gridGear == currentGear && Mathf.Abs(gridDriven / Mathf.Max(1f, gridBuiltGrip) - 1f) < 0.03f) return;
            if (Grid == GridPhase.Launch) return;      // (another gear ends the start, see GridDrive)
            gridGear = currentGear; gridBuiltGrip = gridDriven;
            gridCar = GridMake();
        }

        LaunchModel.Car GridMake()
        {
            float gear = Mathf.Abs(gearRatios[Mathf.Clamp(currentGear, 1, gearRatios.Length) - 1]) * finalDrive;
            float peak = 1f;
            for (float r = 500f; r < revLimitRPM; r += 100f) peak = Mathf.Max(peak, GridSettledTorque(r));
            float a = 0f, top = GridSettledTorque(0.7f * redlineRPM) * gear * drivetrainEfficiency / wheelRadius;
            for (int k = 0; k < 4; k++) a = Mathf.Min(1.05f * GridCircle(a), top) / massKg;
            var c = LaunchModel.Make(idleRPM, redlineRPM, revLimitRPM, GridInertia(), peak, gear, drivetrainEfficiency, wheelRadius,
                                     frontDriveShare > 0.001f && frontDriveShare < 0.999f, GridSettledTorque, GridCircle(a));
            c.oldHold = LaunchRPMFor(idleRPM, upshiftRPM, 1f);
            return c;
        }

        /// <summary>Flywheel, crank and clutch off the sheet's displacement (a rotary's is one chamber's: "Rotor2 (Rotary)"
        /// has two); no sheet: off the torque.</summary>
        float GridInertia()
        {
            float litres = engineBrakePeakNm / 95f;
            if (activeSpec != null && activeSpec.dispCc > 0)
            {
                string type = activeSpec.eType ?? "";
                litres = activeSpec.dispCc * 0.001f * (type.Contains("Rotary") ? (type.Contains("4") ? 4f : type.Contains("3") ? 3f : 2f) : 1f);
            }
            return LaunchModel.InertiaFor(litres, activeTune.power);
        }

        /// <summary>The most this engine gives at any revs with the pedal here.</summary>
        float GridMostNm(float pedal)
        {
            if (!LaunchModel.FollowPedal || pedal > 0.95f) return gridCar.peakNm;
            float most = 0f; for (int k = 2; k <= 9; k++) { float rpm = Mathf.Lerp(idleRPM, redlineRPM, k * 0.1f); most = Mathf.Max(most, LaunchModel.Crank(in gridCar, pedal, rpm, GridSettledTorque(rpm))); }
            return most;
        }
        float gridDud, gridStandT;

        /// <summary>Full-throttle torque at an rpm with the boost settled there.</summary>
        float GridSettledTorque(float rpm)
        {
            var engine = Engine;
            return engine.Nm(rpm, 1f, engine.Share(engine.FullBoost(rpm)), faultAccelMult, heatAccelMult);
        }

        /// <summary>The driven wheels' friction circles (N) at a forward acceleration: TireForces' own product, with the weight
        /// that goes back.</summary>
        float GridCircle(float accel)
        {
            float w = massKg * 9.81f, dz = massKg * accel * cgHeight / wheelbase, mean = w * 0.25f, sum = 0f;
            for (int axle = 0; axle < 2; axle++)
            {
                bool front = axle == 0;
                if (!GridDrives(front)) continue;
                float fz = Mathf.Max(0f, front ? w * weightDistFront - dz : w * (1f - weightDistFront) + dz) * 0.5f;
                float grip = front ? wheelGrip[0] + wheelGrip[1] : wheelGrip[2] + wheelGrip[3];
                sum += grip * gripBonus * faultGripMult * (front ? tireMuFront : tireMuRear) * CamberMu(front) *
                       (front ? gridMuFront : gridMuRear) * fz * LoadMuFactor(fz / mean) * TyreLoadGain;
            }
            return Mathf.Max(100f, sum);
        }

        // ---- the mark on the rev counter ---------------------------------------------------------------------------

        /// <summary>The revs this car leaves best from, once <see cref="GridMarkStep"/> has looked at all of them.</summary>
        public float LaunchLo { get; private set; }
        public float LaunchHi { get; private set; }
        /// <summary>The revs the quickest of them had.</summary>
        public float LaunchBest { get; private set; }
        public bool LaunchKnown => LaunchHi > LaunchLo;
        const int MarkSteps = 16;
        /// <summary>A start within this of the best over 60 feet is a good one, seconds.</summary>
        public const float GoodWithin = 0.045f;
        readonly float[] markT = new float[MarkSteps + 1];
        int markStep, markGear = -9;
        float markGrip;

        /// <summary>One candidate a call (the car's own start, run ahead on paper): the band is known after seventeen, and it is
        /// looked for again when the gear or the grip has changed.</summary>
        public void GridMarkStep()
        {
            if (!OnMark || gridGear != currentGear) return;
            float grip = GridCircle(0f);
            if (markGear != currentGear || Mathf.Abs(grip / Mathf.Max(1f, markGrip) - 1f) > 0.02f)
            {
                markGear = currentGear; markGrip = grip; markStep = 0;
            }
            if (markStep > MarkSteps) return;
            markT[markStep] = LaunchTimeFrom(MarkRpm(markStep));
            if (++markStep <= MarkSteps) return;
            int best = 0;
            for (int k = 1; k <= MarkSteps; k++) if (markT[k] < markT[best]) best = k;
            int lo = best, hi = best;
            while (lo > 0 && markT[lo - 1] <= markT[best] + GoodWithin) lo--;
            while (hi < MarkSteps && markT[hi + 1] <= markT[best] + GoodWithin) hi++;
            LaunchBest = MarkRpm(best);
            float from = MarkRpm(lo), to = MarkRpm(hi);
            // never the whole dial, never a hair
            float half = 0.06f * redlineRPM;
            if (to - from > 6f * half) from = Mathf.Max(from, Mathf.Min(LaunchBest - half, to - 5f * half));
            if (to - from < 2f * half) { float mid = 0.5f * (from + to); from = mid - half; to = Mathf.Min(mid + half, revLimitRPM); }
            LaunchLo = from; LaunchHi = to;
        }
        /// <summary>For the checks: where a pedal held still keeps this engine on its mark, on paper.</summary>
        public float GridRevsAt(float pedal, float from, float seconds = 4f) => LaunchModel.RevsAt(in gridCar, pedal, r => GridSettledTorque(r), from, seconds);
        float MarkRpm(int k) => Mathf.Lerp(Mathf.Lerp(idleRPM, redlineRPM, 0.12f), revLimitRPM - 50f, k / (float)MarkSteps);

        /// <summary>Seconds over the first 60 feet on the flat from these revs, by the start's own steps.</summary>
        public float LaunchTimeFrom(float rpm) =>
            LaunchModel.Estimate(in gridCar, GridSettledTorque, GridCircle, massKg, rpm, 1f);

        /// <summary>A scene check's own start: the revs as if they had been held there.</summary>
        public void GridSetRevs(float rpm)
        {
            if (!OnMark) return;
            bool up = rpm > idleRPM + 50f;
            gridState.rpm = Mathf.Clamp(rpm, idleRPM, revLimitRPM);
            gridState.air = up ? 1f : 0f;
            gridState.slip = 0f; gridState.cut = 0f;
            if (HasTurbo) Boost = up ? GridFreeBoost * CarTune.BoostAvailable(Mathf.Clamp01((rpm - idleRPM) / Mathf.Max(redlineRPM - idleRPM, 1f)), turboStage) : 0f;
        }
    }
}
