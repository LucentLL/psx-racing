using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Arcade-sim car physics: raycast suspension, per-wheel friction-circle
    /// tire model, and a gear/torque-curve engine using GT4 data for the
    /// Mazda RX-7 Type RS (FD) '98 — 280 PS, 1280 kg, FR, 6-speed,
    /// redline 7500 / rev limit 8000.
    ///
    /// The tire model and the drift layer are ported from Racing Game 2
    /// (src/physics/tire.ts and the Phase 0B force integrator). Mechanics that
    /// a 3D Rigidbody produces for free — weight transfer, centripetal
    /// coupling, per-corner load — are deliberately NOT ported; they emerge
    /// from the four raycast suspension anchors. What IS ported is the
    /// gameplay layer that has no physical analogue: the wheelspin yaw
    /// injector, the e-brake mu collapse, the drift state machine, and the
    /// yaw damping tiers that let a slide feel weightless but still end.
    ///
    /// Note on units: the source game works in "world pixels" at 6.2746 wpx/m,
    /// so its speed gates (8, 12, 5 ...) are NOT metres per second. They are
    /// converted here — the source's 8 gu/s handbrake gate is 1.3 m/s.
    /// </summary>
    public class CarController : MonoBehaviour
    {
        // ---- GT4 spec: Mazda RX-7 Type RS (FD) '98 -------------------------
        [Header("Chassis (GT4)")]
        public float massKg = 1280f;
        public float wheelbase = 2.425f;     // wb: 2425 mm
        public float trackWidth = 1.46f;     // trF/trR: 1460 mm
        /// <summary>The DRIVEN axle's rolling radius: gearing, top speed,
        /// engine RPM and the drive force all turn through it (rear for
        /// FR/MR/RR, front for FF, the mean for 4WD).</summary>
        public float wheelRadius = 0.31f;    // 255/40 R17
        /// <summary>
        /// TO SPEC (owner, 2026-10-07: "Everything should be designed to spec
        /// and scale"). The REAR track and each axle's own tyre radius, off
        /// the spec sheet through CarModelLibrary.Fit. <see cref="trackWidth"/>
        /// is then the FRONT track. Zero = the same as the front / the same as
        /// <see cref="wheelRadius"/>, which is what every car baked before
        /// these existed carries, so nothing moves until CarBody fits it.
        /// </summary>
        public float trackWidthRear;
        public float wheelRadiusFront, wheelRadiusRear;
        /// <summary>Wheel <paramref name="i"/>'s own tyre radius (0,1 front).</summary>
        public float WheelRadiusOf(int i)
        {
            float r = i < 2 ? wheelRadiusFront : wheelRadiusRear;
            return r > 0.05f ? r : wheelRadius;
        }
        public float TrackOf(int i) => i >= 2 && trackWidthRear > 0.1f ? trackWidthRear : trackWidth;
        /// <summary>Share of the weight on the FRONT axle. TO SPEC since
        /// 2026-10-07: the sheet's "Weight Distribution" (ApplySpec), and the
        /// centre of mass sits where that split puts it - forward of the axle
        /// midpoint on a front-heavy car (<see cref="CenterOfMassLocal"/>).
        /// It was 0.5 for every car, so every car was 50:50.</summary>
        public float weightDistFront = 0.5f; // wdF: 50
        /// <summary>Body-local centre of mass: cgHeight up, and along the car
        /// so the static axle loads split weightDistFront : rest (the wheels
        /// sit at +/- wheelbase / 2, RebuildGeometry).</summary>
        public Vector3 CenterOfMassLocal =>
            new Vector3(0f, cgHeight, (weightDistFront - 0.5f) * wheelbase);
        /// <summary>CG height above ground. h/L = 0.1856 matches true geometry;
        /// the source's effective ratio was 0.1746.</summary>
        public float cgHeight = 0.465f;
        /// <summary>Yaw inertia as a fraction of the box-slab value. The 2D
        /// source ran 0.55, but in a 3D rig that reads as a car pivoting about
        /// its own boot — it changes heading far too willingly. NFS-era arcade
        /// handling feels heavy in yaw, so this sits much closer to slab.</summary>
        public float yawInertiaScale = 0.85f;

        /// <summary>Default curve: the RX-7's 13B-REW, 1000-8000 RPM in 500 RPM
        /// steps. Used when no CarSpec has been applied, which keeps standalone
        /// editor play identical to how it has always driven.</summary>
        static readonly float[] DefaultTorqueNm =
        { 147f, 201f, 253f, 280f, 295f, 307f, 309f, 314f, 313f, 313f, 312f, 303f, 274f, 244f, 206f };
        const float DefaultCurveStartRPM = 1000f;
        const float DefaultCurveStepRPM = 500f;

        // Per-instance curve, so different catalog cars pull differently. Null
        // until a spec is applied; GetTorqueAtRPM falls back to the default.
        float[] curveRPM, curveNm;

        [Header("Engine / Drivetrain")]
        public float idleRPM = 900f;
        public float redlineRPM = 7500f;
        public float revLimitRPM = 8000f;
        public float finalDrive = 4.10f;
        public float drivetrainEfficiency = 0.88f;
        public float[] gearRatios = { 3.483f, 2.015f, 1.391f, 1.000f, 0.806f, 0.700f };
        public float reverseRatio = 3.6f;
        public float shiftTime = 0.18f;
        public float upshiftRPM = 7200f;
        public float downshiftRPM = 3400f;
        public float topSpeedMps = 64.75f;
        /// <summary>
        /// Engine braking, as FRACTIONS OF THE ENGINE'S OWN PEAK TORQUE: this
        /// much crank drag with the throttle shut at idle, rising linearly to
        /// this much at redline. MW05 tunes it the same way — its VLT
        /// ENGINE_BRAKING "multiplies maximum torque at current gear", 0.70-0.90
        /// — and it is what gives those cars their lift-off weight: let go and
        /// the car slows, visibly, until it stops.
        ///
        /// It was a flat 38 Nm rising to 78 for EVERY car: the RX-7's 13B
        /// figure, never rescaled by ApplySpec. On the catalog's 952 Nm
        /// muscle car that was 8% of its torque and on its 71 Nm hatchback
        /// 110% — the small cars braked harder off throttle than they pulled
        /// on it, and the big ones coasted like bicycles. A fraction of the
        /// car's own peak makes the lift feel the same on all 317.
        ///
        /// 0.20 -> 0.60 sits under MW's 0.7-0.9 on purpose, and the reason is
        /// arithmetic, not taste. Their number drives a scripted decel; here
        /// it goes through the TYRES. On the reference FD (297 Nm peak, first
        /// gear 3.65 x 4.10 x 0.88 / 0.31 m = 42.5 N per Nm) 0.9 x 297 through
        /// first is 11.4 kN against an 8.1 kN rear friction circle — a locked
        /// rear axle on every lift. What the chosen pair does: third gear at
        /// 100 km/h is 5124 rpm, 0.66 of the way to redline, so the drag is
        /// 297 x (0.20 + 0.40 x 0.66) = 138 Nm x 17.0 N/Nm = 2.34 kN, plus
        /// ~0.40 kN of aero and rolling drag: 2.74 kN on 1280 kg = 0.22 g of
        /// lift-off deceleration, twice a real road car's and short of a
        /// brake. The old 64 Nm gave 0.12 g. In top gear at low revs it is
        /// 0.05 g, which is coasting, and the auto box downshifts at 3.4 x
        /// idle so the drag rises as the car slows — "auto brakes until it
        /// stands still", the GTPlanet description of MW. Low gears are fenced
        /// by <see cref="EngineBrakeRearCircleShare"/>. Starting values.
        /// </summary>
        public float engineBrakeFracIdle = DefaultEngineBrakeFracIdle;
        public float engineBrakeFracRedline = DefaultEngineBrakeFracRedline;
        public const float DefaultEngineBrakeFracIdle = 0.20f;
        public const float DefaultEngineBrakeFracRedline = 0.60f;
        /// <summary>
        /// Engine braking may never take more than this share of the rear
        /// friction circle, whatever the gear. A lift in first at redline asks
        /// 0.60 x 297 x 42.5 = 7.6 kN of the FD's 8.1 kN circle and would leave
        /// the rear 34% of its lateral grip mid-corner — a spin, and the
        /// handling note says never randomly loose. At 0.45 the rear keeps
        /// sqrt(1 - 0.45^2) = 89% of its lateral grip, so lift-off oversteer
        /// stays a nudge the stability layer can hold. On the FD it binds in
        /// first and second at high revs (7.6 and 4.4 kN asked) and never in
        /// third (3.0 kN, 37%).
        /// </summary>
        public const float EngineBrakeRearCircleShare = 0.30f;
        // Was 0.45, which left the rear 89% of its lateral grip on a lift. On
        // a long descent that lift is the whole road: the engine brakes the
        // rear axle for eleven kilometres and the rear is the weak end of the
        // car the entire way down, before the pedal is even touched. 0.30
        // keeps 95%, and the pedal's own budget (RearBrakeLockShare) is what
        // bounds the two together now.
        /// <summary>Peak of the STOCK torque curve, Nm — what the two fractions
        /// multiply. Derived, never configured: the default curve's 314 for the
        /// built-in car, the spec's own peak after ApplySpec. Stock rather than
        /// the power-scaled curve because engine braking is displacement and
        /// valvetrain, and a turbo stage buys none of that.</summary>
        public float engineBrakePeakNm = 314f;
        public float clutchEngageSpeed = 3.5f;
        /// <summary>AI cars never need reverse, and holding them on the brake at
        /// the grid would otherwise select it and drive them backwards.</summary>
        public bool allowReverse = true;
        /// <summary>Share of drive torque sent to the front axle: 0 = RWD,
        /// 1 = FWD, 0.4 = the 4WD split. Set from the CarSpec's drv field.</summary>
        [Range(0f, 1f)] public float frontDriveShare;
        /// <summary>The catalog entry currently applied, or null for the
        /// built-in RX-7 spec the controller ships with.</summary>
        public CarSpec activeSpec { get; private set; }

        [Header("Arcade stabilizers (NFS Underground / MW05 / Carbon feel)")]
        /// <summary>Sideways-velocity damping at the CG, 1/s. This is the single
        /// biggest difference between a sim and an NFS-style arcade car: the game
        /// actively deletes lateral velocity so the car feels bolted to the road,
        /// then relaxes it while drifting so slides still work. It deliberately
        /// fights the tire model — that is the point.
        ///
        /// 4.5 was too much of a good thing. Paired with the 0.7 g cap it bound
        /// at 1.53 m/s of lateral velocity — 2.9 deg of body slip at 30 m/s —
        /// and above that supplied a flat 0.7 g against a total tire budget of
        /// 1.275 g, so 55% of the car's whole lateral capacity came from
        /// something that was not a tire. That is what "arcade-like" means when
        /// a player says it: past about 7 deg of lock the car is already being
        /// dragged onto its nose vector and more steering does nothing. 3.6 with
        /// a 0.45 g cap binds at 2.34 deg and is 35% of the budget — still
        /// planted under 2.3 deg, which is where the Underground/MW05 feel
        /// actually lives, but a real slide is no longer half-deleted before it
        /// begins.</summary>
        public float lateralDampGrip = DefaultLateralDampGrip;
        public float lateralDampDrift = DefaultLateralDampDrift;
        public const float DefaultLateralDampGrip = 3.6f;
        public const float DefaultLateralDampDrift = 0.6f;
        /// <summary>Ceiling on the stabilizer in g, so it assists rather than
        /// teleports the car sideways.</summary>
        public float lateralDampMaxG = DefaultLateralDampMaxG;
        public const float DefaultLateralDampMaxG = 0.45f;
        /// <summary>Speed (m/s) below which the yaw injector is fully suppressed.
        /// Without this, full throttle at walking pace spins the car on the spot.</summary>
        public float yawInjectorMinSpeed = 4f;
        public float yawInjectorFullSpeed = 12f;
        /// <summary>How long after an impact the stabilizers stay stood down.
        /// Scaled by hit severity — see <see cref="RegisterImpact"/>.</summary>
        public float impactGraceWindow = 0.45f;
        /// <summary>How far the lateral damper is cut at peak grace. Not to zero:
        /// a fully unassisted car after a heavy hit is unrecoverable, and the
        /// target is "knocked off line", not "spun out and beached".</summary>
        [Range(0f, 1f)] public float impactStabilizerCut = 0.85f;

        [Header("Advanced tune (written by ApplySetup — all default to no effect)")]
        /// <summary>Static camber, degrees. Negative is the useful direction.</summary>
        public float camberFrontDeg, camberRearDeg;
        /// <summary>Static toe, degrees. POSITIVE IS TOE-IN.</summary>
        public float toeFrontDeg, toeRearDeg;
        /// <summary>How hard the differential ties the two wheels of the driven
        /// axle together, 0 = open, 1 = solid. Split on/off throttle because
        /// that is the distinction a plate pack actually makes.</summary>
        [Range(0f, 1f)] public float diffAccelLock;
        [Range(0f, 1f)] public float diffDecelLock;
        /// <summary>Standing clamp force in the plate pack, N. It dominates when
        /// there is little torque about and is irrelevant when there is a lot,
        /// which is what makes an LSD felt on corner ENTRY and not only on exit.
        /// </summary>
        public float diffPreloadN;
        /// <summary>Share of downforce carried by the front axle. At 0.5 with the
        /// CG at the geometric midpoint this is identical to applying the whole
        /// force at the CG, which is what the car did before.</summary>
        [Range(0f, 1f)] public float downforceBalanceFront = 0.5f;

        [Header("Fault handicaps (set by RaceHandoffApplier from the LifeSim)")]
        /// <summary>All neutral by default, so a race played standalone in the
        /// editor drives exactly as it always has. A car carrying faults races
        /// worse — that is the whole point of the garage economy being wired to
        /// the track rather than being a spreadsheet.</summary>
        public float faultAccelMult = 1f;
        public float faultGripMult = 1f;
        public float faultBrakeMult = 1f;
        public float faultShiftMult = 1f;
        /// <summary>What a worn strut leaves of the dampers (2026-12-22): the
        /// car floats and rocks on after a bump or a turn
        /// (FaultCatalog.DamperMultOf). 1 = sound.</summary>
        [System.NonSerialized] public float faultDamperMult = 1f;
        /// <summary>Signed steering bias, added to the steering target.</summary>
        public float faultSteerPull;
        /// <summary>R0a: the car's ALIGNMENT fault as a pull in ROAD-WHEEL
        /// DEGREES (+ = right), by its severity (CrashStopGap.PullDeg).
        /// Rewritten with the other fault handicaps on every apply.</summary>
        public float faultSteerPullDeg;

        /// <summary>
        /// What the coolant temperature is taking away right now, 0-1. Written
        /// every frame by <see cref="EngineTemp"/>, and a SEPARATE field from
        /// <see cref="faultAccelMult"/> on purpose: the fault handicaps are
        /// re-applied wholesale whenever the debug bench re-specs the car, so a
        /// heat cut folded into that one would be wiped by a bench press and
        /// then silently re-applied on the next overheat.
        /// </summary>
        public float heatAccelMult = 1f;

        /// <summary>
        /// R0a: the pull THIS DRIVE'S crash left, in ROAD-WHEEL DEGREES
        /// (+ = right, toward the struck side), set at the hit by the career
        /// car's crash ledger (CrashStopGap). Its own field beside
        /// heatAccelMult for the same reason: RaceHandoffApplier.ReapplyCar
        /// rewrites the fault handicaps wholesale on a bench press and must not
        /// mend a crash that has not been banked yet. Steering reads it
        /// against faultSteerPullDeg through CrashStopGap.CombinePull (the
        /// worse band wins, a tie to this hit). Zero = the car as it was.
        /// </summary>
        public float hitSteerPull;

        [Header("Tires")]
        public float roadGrip = 1.25f;
        /// <summary>The source's 0.55 is a MULTIPLIER on base grip, not an
        /// absolute: 1.05 * 0.55 = 0.578.</summary>
        public float offroadGrip = 0.72f;
        /// <summary>N/rad per N of Fz. Hard ceiling around 13 — the source tried
        /// raising this and reverted it with a "rear warps left to right" spike.</summary>
        public float corneringStiffness = 11.0f;
        /// <summary>Staggered tires (235 front / 255 rear) give the rear more
        /// grip than the front, so the front saturates first. That is the FD's
        /// designed limit understeer, and it is what keeps the car catchable.</summary>
        public float tireMuFront = DefaultTireMuFront;
        public float tireMuRear = DefaultTireMuRear;
        /// <summary>Longitudinal speed floor in the slip-angle denominator (m/s).
        /// Too large and the car feels numb turning in at low speed.</summary>
        public float slipEpsilon = 0.30f;
        const float SlipPeak = 0.17f;
        /// <summary>Lateral velocity a GRIPPING tyre carries, as a fraction of
        /// its rolling speed: tan of the slip angle where its curve peaks.
        /// Everything above this is scrub. Precomputed — it is read four times
        /// per car per physics tick.</summary>
        const float SlipPeakTan = 0.1717f;
        /// <summary>How abruptly a wheel goes from gripping to locked once the
        /// demand passes its friction circle. At 2.5 a demand 40% over the
        /// circle already reads as fully locked, which is about how quickly a
        /// real wheel stops turning once the pads win.</summary>
        const float LockSharpness = 2.5f;
        /// <summary>Surface speed a fully spinning tyre is treated as having
        /// when the car itself is barely moving (m/s). There is no wheel
        /// angular velocity in this model to read it from, and without a floor
        /// a standing burnout — the smokiest thing a car does — scrubs at zero.
        /// </summary>
        const float SpinScrubSpeed = 6f;

        [Header("Suspension (GT4 susp[]: 4.8 / 3.6 kgf/mm)")]
        public float springRateFront = 47100f;
        public float springRateRear = 35300f;
        public float damperFront = 4000f;
        public float damperRear = 3400f;
        public float antiRollFront = 16000f;
        public float antiRollRear = 12000f;
        /// <summary>Cap the anti-roll couple at half the static axle load, so a
        /// one-wheel kerb strike cannot launch the car.</summary>
        public float antiRollMaxForce = 6280f;
        /// <summary>Ceiling on a single wheel's spring+damper force, as a
        /// multiple of its static load. The road sits ~13 cm proud of the gravel,
        /// so rejoining the track steps compression in one tick; without a cap
        /// the damper term alone spikes to ~24 kN and launches the car.</summary>
        public float maxSuspensionForceRatio = 5f;
        public float restLength = 0.30f;
        public float mountHeight = DefaultMountHeight;

        [Header("Aero")]
        public float dragCoefficient = 0.34f;
        /// <summary>N per (m/s)^2 pressing the car down. DERIVED, not configured
        /// — see <see cref="DeriveDownforce"/>; the value here is only what an
        /// un-Awakened prefab shows in the inspector.</summary>
        public float downforceCoefficient = 1.05f;
        /// <summary>
        /// Downforce at a car's own top speed, as a fraction of its own weight.
        /// This is the P4 knob, and it is expressed as a FRACTION rather than as
        /// a coefficient so it means the same thing on every car in the catalog:
        /// a 950 kg hatchback and a 1700 kg GT both gain 35% of their weight at
        /// the point where they are hardest to hold, instead of the hatchback
        /// gaining 60% and the GT 15% off one shared number.
        ///
        /// 0.35 landed the reference FD at a 1.05 coefficient, where the
        /// handling notes first wanted it (they suggested 1.0-1.2 by hand); the
        /// old flat 0.35 coefficient gave the FD 11% of its weight — enough to
        /// measure and not enough to feel.
        ///
        /// 0.70 now, and the case for it is that downforce is TYRE grip, not
        /// stabiliser. The 2026-08-31 note backed the arcade layer off because
        /// a flat 0.45 g of non-tyre force was 35% of the car's lateral
        /// budget; downforce goes the other way — it loads the wheels, the
        /// friction circle grows with the load, so the budget itself rises
        /// with speed (mu * g * (1 + df/W)) and the damper's share of it
        /// FALLS. On the FD (1280 kg, vmax 81.1 m/s, front mu 1.26):
        ///
        ///   30 m/s (108 km/h): df/W 0.048 -> 0.096, budget 1.32 g -> 1.38 g
        ///   50 m/s (180 km/h): df/W 0.133 -> 0.266, budget 1.43 g -> 1.60 g
        ///   damper share of the budget at 50 m/s: 31% -> 28%
        ///
        /// (2026-09-21: the catalog FD's stock top speed is 74.6 m/s now, not
        /// 81.1 — the old figure was 29% inflated, see tools/bake_topspeed.py —
        /// so the same 0.70 at ITS vmax is 0.314 of its weight at 50 m/s. Still
        /// under the built-in FD this was tuned on, whose 64.75 m/s gives 0.42.)
        ///
        /// That is the "progressively more glued as speed rises" an NFS car
        /// has, bought with load rather than with a damper. What does NOT
        /// move is the front's saturation angle: circle / C = mu / 11 whatever
        /// Fz is, so the 6.6 deg of the lock note still holds and steering
        /// lock is still not the lever. What it costs is ride height: at vmax
        /// 0.7 x 12.6 kN over the 47/35 kN/m springs is 4.7 cm front and
        /// 6.2 cm rear of a 30 cm rest length, which is why this stops at 0.7
        /// and not at 1.0.
        /// </summary>
        public float downforceWeightFractionAtVmax = DefaultDownforceWeightFraction;
        public float rollingResistance = 165f;

        [Header("Steering")]
        public float maxSteerLowSpeedDeg = 34f;
        public float maxSteerHighSpeedDeg = DefaultMaxSteerHighSpeedDeg;
        /// <summary>At 34 deg falling to 22 at speed, a deep slide is
        /// mathematically uncatchable: the front wheel cannot make its slip
        /// angle change sign, so counter-steer is cosmetic. This is not a grip
        /// cheat — the friction circle still bounds lateral force.</summary>
        public float maxSteerDriftDeg = 45f;
        public float steerSpeedFalloff = DefaultSteerSpeedFalloff;
        /// <summary>Steering actuator rate, deg/s. 220 -> 260: at 30 m/s the
        /// front axle saturates at only 6.6 deg of the 22 deg available (the
        /// rest is dead travel), so this is 30 ms to saturation rather than 25 —
        /// below the perceptual floor on its own, and not the fix for a car that
        /// feels late (see <see cref="yawDampGrip"/>). Worth having anyway for
        /// hairpins, and 260 stays well under steerRateDriftDeg so the grip ->
        /// drift blend below keeps its shape.</summary>
        public float steerRateDeg = 260f;
        public float steerRateDriftDeg = 400f;   // lock-to-lock in 0.3 s
        /// <summary>Fraction of <see cref="steerRateDeg"/> the actuator is
        /// allowed at and above <see cref="steerSpeedFalloff"/> — see
        /// UpdateSteering. 260 deg/s becomes 143.</summary>
        public const float SteerRateHighSpeedFrac = 0.55f;
        public float gripBonus = 1f;

        // ---- bolt-on mods (LifeSim parts shop) ----
        /// <summary>
        /// Welded rear diff. Set from the owned car's mods.
        ///
        /// A property rather than a plain field because the SETUP reads it to
        /// decide the differential, and the setup is applied at the end of
        /// ApplySpec — so assigning this afterwards silently did nothing, and a
        /// welded car raced with an open diff while keeping the weld's wheelspin
        /// penalty. The call site is fixed; this makes the ordering stop
        /// mattering, which is the difference between a bug that was fixed and a
        /// bug that cannot come back.
        /// </summary>
        public bool weldedDiff
        {
            get => weldedDiffFitted;
            set
            {
                if (weldedDiffFitted == value) return;
                weldedDiffFitted = value;
                if (setupBaselineCaptured) ApplySetup();
            }
        }
        [SerializeField] bool weldedDiffFitted;
        const float WeldedSpinGain = 1.3f;
        /// <summary>Roots blower fitted. Multiplies engine torque on the curve
        /// below, NOT the drive force — so gearing, wheelspin and the yaw
        /// injector all see the extra torque the way they see the engine's.</summary>
        public bool supercharged;
        // The boost curve — 1.30 held to 60% of the rev range, tapering to 1.15
        // at redline — lives in CarTune.BlowerBoost now. That flat-then-taper
        // shape is ROOTS character: a positive-displacement blower moves a
        // fixed volume per revolution, so it makes its boost immediately and
        // runs out of breath at the top — which is also why it suits the NA
        // muscle cars this mod is offered on and not the turbo cars, which
        // already have boost. It moved because the GEARBOX reads it: a blower
        // shifts the engine's power peak, and top gear is anchored there.

        /// <summary>A turbo kit fitted to an NA engine: the car is on the TURBO
        /// power path (CarTune, "two ladders"). Set before ApplySpec, like the
        /// blower; a factory turbo is on that path without it.</summary>
        public bool turboKit;
        /// <summary>Torque with NO boost as a share of the boosted curve; 1 on
        /// an engine without a turbo. See CarTune.TurboOffBoost.</summary>
        public float turboOffBoost = 1f;
        /// <summary>The turbo's size, as the power stage it was fitted at: a
        /// bigger turbo comes on later and spools slower.</summary>
        public int turboStage;
        /// <summary>Boost now, 0..1: builds with revs and throttle at the
        /// turbo's own pace, bleeds off when the throttle shuts. 1 on an
        /// engine without a turbo. For the audio and a boost gauge.</summary>
        public float Boost { get; private set; } = 1f;
        public bool HasTurbo => turboOffBoost < 0.999f;

        [Header("Brakes")]
        public float brakeDemandG = 0.9f;
        public float brakeFrontShare = DefaultBrakeFrontShare;
        /// <summary>How much of the front/rear split follows the LIVE axle
        /// loads rather than the fixed hardware bias — see the brake block in
        /// TireForces. 0 is the old fixed-fraction behaviour.</summary>
        public const float BrakeLoadSensitivity = 0.5f;
        /// <summary>The most of its friction circle a wheel may spend on
        /// stopping, engine braking included — the ABS. See the brake block
        /// in TireForces. Front 0.80 keeps sqrt(1 - 0.80^2) = 60% of its
        /// cornering force at the limit; rear 0.75 keeps 66%, so the rear is
        /// never the axle that lets go under the pedal.
        ///
        /// It was 0.92, which kept 39%: full brake and the wheel barely
        /// turned the car - the owner's "locking steering" (2026-09-25), who
        /// then chose "more steering". A driver can trail-brake into a corner
        /// now; overdo it and the nose still washes wide.</summary>
        public const float FrontBrakeLockShare = 0.80f;
        /// <summary>How much of a braking tyre's over-demand shows up as scrub
        /// on the road. The ABS never lets a wheel lock, so a stop leaves the
        /// faint marks of a tyre at its peak slip, not the black stripes of a
        /// locked one - which is what every hard stop used to draw, and what
        /// made the car look (and, with the old screech, sound) locked up.
        /// The handbrake is a real lock and still marks in full.</summary>
        const float AbsScrub = 0.06f;
        public const float RearBrakeLockShare = 0.75f;

        /// <summary>
        /// NO ABS (owner, 2026-09-30: "Brakes feel like they have ABS. No tire
        /// screech during full braking."). This is 1999: a full pedal can LOCK
        /// the front wheels. The pedal's force is brakeDemandG times this, so
        /// the hardware can out-brake the tyres - about 80% pedal is the
        /// threshold on a stock car, the last 20% locks the fronts. A locked
        /// wheel slides at <see cref="LockedSlideMu"/> of its circle, opposite
        /// its own travel, with no cornering force of its own (so it no longer
        /// steers), and it marks, smokes and screeches because it is sliding.
        /// The REAR keeps <see cref="RearBrakeLockShare"/> - the proportioning
        /// valve every car of the era had - so a stomp understeers straight
        /// on, never spins. AI drivers keep the old ABS (<see cref="Abs"/>):
        /// they brake at full pedal into every corner.
        /// </summary>
        public const float BrakeLockHeadroom = 1.6f;
        /// <summary>A locked tyre's sliding grip as a share of its peak circle.</summary>
        public const float LockedSlideMu = 0.80f;
        /// <summary>A locked wheel rolls again once the demand falls under this
        /// share of its circle (the driver eased off the pedal).</summary>
        const float LockReleaseFrac = 0.85f;
        /// <summary>True for a car that has ABS: every AI car (see Abs). No
        /// catalog car carries ABS data, so the player's cars have none.</summary>
        [System.NonSerialized] public bool hasAbs;
        AIDriver aiDriver;
        int aiRecheck;
        /// <summary>ABS fitted, or an AI at the wheel. The AI is looked up
        /// again once a second: harnesses and the autopilot add one to a car
        /// that has already been driving.</summary>
        public bool Abs
        {
            get
            {
                if (aiDriver == null && --aiRecheck <= 0) { aiRecheck = 50; aiDriver = GetComponent<AIDriver>(); }
                return hasAbs || (aiDriver != null && aiDriver.enabled);
            }
        }
        readonly bool[] wheelLocked = new bool[4];
        /// <summary>True while wheel i (FL, FR, RL, RR) is locked by the pedal.</summary>
        public bool WheelLocked(int i) => wheelLocked[i];

        /// <summary>
        /// DRIVEN AGAINST THE TRAVEL: a car facing opposite to where it is
        /// sliding, on the throttle. Its driven wheels are spun FORWARD against
        /// a road running backwards under them, so they push with the whole
        /// sliding circle whatever gear the box is in (share of the circle, at
        /// full pedal). It used to be the gear's tractive force - and worse,
        /// the revs were worked out from |forwardSpeed|, so a car sliding
        /// backwards at 80 mph read as doing 80 forwards: it sat on the rev
        /// limiter with the ECU cutting 95% of the torque. The owner's "full
        /// gas pedal does not fight against the force".
        /// </summary>
        const float SpinAgainstShare = 0.90f;

        /// <summary>Layer holding the drivable road surface. Checked by layer
        /// rather than by collider name: reading Collider.name allocates a
        /// managed string on every wheel of every car on every physics tick.</summary>
        public int roadLayer = 8;

        /// <summary>Layer holding walls, buildings and other solid scenery. The
        /// suspension rays must NOT see it: with no mask at all a wheel can
        /// "ground" on a barrier face or a building wall and take spring force
        /// from it, which launches the car when it pitches near a barrier.</summary>
        public int solidLayer = 9;

        [Header("Drift feel (Racing Game 2 gameplay layer)")]
        /// <summary>0 = simulator, 1 = maximum forgiveness. (An older note here
        /// claimed "the source ships 0.3"; there is no such constant in either
        /// Racing Game 2 source — this layer is the Unity port's own.)</summary>
        [Range(0f, 1f)] public float countersteerAssist = DefaultCountersteerAssist;
        public const float DefaultCountersteerAssist = 0.55f;
        /// <summary>Racing Game 2's physBrakeDrift. Zero here — see gesture 2
        /// in UpdateDriftGestures for why the brake pedal no longer starts a
        /// slide. <see cref="DefaultBrakeStabDrift"/> is what the scene builder
        /// bakes, so a stale scene cannot outvote this.</summary>
        [Range(0f, 2f)] public float brakeStabDrift = DefaultBrakeStabDrift;
        public const float DefaultBrakeStabDrift = 0f;
        [Range(0f, 2f)] public float wheelspinYawGain = 1f;

        // ---- ported tuning constants ---------------------------------------
        const float EbrakeWindow = 0.75f;
        const float EbrakeMuCollapse = 0.70f;     // rear mu -> 30% at full window
        const float EbrakeKickCooldown = 0.15f;
        /// <summary>How long a handbrake press waits for the wheels to catch up
        /// before it gives up on kicking — see gesture 1. Five ticks: the
        /// actuator crosses the 0.15 gate in about 17 ms from centre, and a
        /// player who pulls the lever and only then starts steering is making a
        /// different move.</summary>
        const float EbrakePendingSeconds = 0.08f;
        const float EbrakeKickBase = 1.2f;        // rad/s
        /// <summary>Share of road speed a handbrake kick scrubs at full steer
        /// and vmax (the source's 2.5% x 1.1). The slide is not free speed:
        /// this is the punch's cost, and the locked rears keep charging for
        /// the rest of the window through their own friction circle. Named
        /// so the self-test can hold it — an NFS drift that lost no speed
        /// would be the exploit every corner is taken with.</summary>
        public const float EbrakeKickScrub = 0.0275f;
        const float DriveGateSpeed = 1.3f;        // source 8 gu/s
        const float ThrottleSustainWindow = 0.4f;
        const float BrakeStabWindow = 0.35f;
        const float BrakeStabCooldown = 0.3f;
        const float BrakeStabBase = 0.55f;
        const float DriftEnterSlip = 0.32f;
        const float DriftExitSlip = 0.10f;
        /// <summary>How far the whole car has to be pointing away from where it
        /// is going before rear slip counts as a DRIFT rather than as a rear
        /// axle working hard: 7 degrees in, 4.6 out. See UpdateDriftState — the
        /// rear slip test on its own is satisfied by any committed corner near
        /// the limit, which is what made the drift state latch.</summary>
        const float DriftEnterBodySlip = 0.12f;
        const float DriftExitBodySlip = 0.08f;
        const float DriftStopSpeed = 0.8f;        // source 5 gu/s
        const float PostDriftLockout = 0.5f;
        const float CountersteerDeadzone = 0.14f;
        const float CountersteerMinSpeed = 2.0f;  // source 12 gu/s
        const float CountersteerMaxAccel = 3.0f;
        /// <summary>~40 deg. Was 1.3 (~75): the throttle kept the rear's grip
        /// collapsed for as long as the car was anywhere short of a spin, so
        /// a slide begun at 90 mph sat at 70 deg under full opposite lock and
        /// only came back at 17 mph - the owner's "sliding on ice" after a
        /// high-speed slide. Past 40 deg it is a spin to catch, not a drift to
        /// hold. Without any cap, donuts never end.</summary>
        const float MaxBodySlipForSustain = 0.70f;
        /// <summary>
        /// THE LOOSE CAR FADES WITH SPEED AND WITH THE REQUEST. The drift
        /// layer (stabilizer, yaw tiers, sustain) is a high-speed toy: full
        /// from <see cref="DriftFullSpeed"/> (36 mph), gone by
        /// <see cref="DriftNoneSpeed"/> (18 mph). And it needs a REQUEST - the
        /// throttle, the lever or a clutch-kick window. Lift off with none of
        /// those and the grip layer comes back over DriftBlendTau, so a slide
        /// ends as the driver lets it instead of skating on until the tyres
        /// alone get round to it.
        /// </summary>
        const float DriftFullSpeed = 16f;
        const float DriftNoneSpeed = 8f;
        const float DriftRequestThrottle = 0.3f;

        // ---- yaw layer (P4) ------------------------------------------------
        // These were fifteen bare numbers inline in ApplyYawLayer and
        // ApplyLateralStabilizer. Every one of them is a tuning decision, and a
        // tuning session that has to find them by reading the algorithm is a
        // tuning session that changes the wrong one. Named here, used once each
        // below; the values are unchanged.

        /// <summary>How much steering the injector needs before it will rotate
        /// the car. The handbrake gate is near-zero because pulling the lever IS
        /// the request — you should be able to kick the tail out on a whiff of
        /// lock — while on throttle alone it takes a real commitment.</summary>
        const float InjectorSteerGate = 0.35f;
        const float InjectorSteerGateEbrake = 0.05f;
        /// <summary>Injector strength by mode: a subtle rotation on corner exit,
        /// enough to SUSTAIN an existing slide, and a committed entry off the
        /// handbrake. The 10x spread between the first and last is what keeps
        /// normal driving from feeling like it is always half-drifting.</summary>
        const float InjectorGrip = 0.20f;
        const float InjectorDrift = 1.5f;
        const float InjectorEbrake = 2.0f;
        /// <summary>Off the tarmac there is less to push against.</summary>
        const float InjectorOffroadMult = 0.6f;
        /// <summary>Share of the rear friction circle the injector may borrow as
        /// a yaw couple. Not a physical quantity — it is the scale factor that
        /// makes the whole term land in the right order of magnitude.</summary>
        const float InjectorCircleShare = 0.8f;

        /// <summary>Below this the driver is not asking for a direction.</summary>
        const float YawSteerNeutral = 0.10f;

        // ---- the parking brake ---------------------------------------------

        /// <summary>Road speed under which a car with the lever up and the
        /// throttle shut counts as PARKED rather than as crawling.
        ///
        /// The same 0.3 m/s the rest of this solver already calls a standstill,
        /// deliberately: it is the floor the low-speed brake hold uses and the
        /// ceiling the handbrake's own branch starts at, so parking picks up
        /// exactly where those two leave a gap and opens no new one. A car
        /// creeping at walking pace is not parked and must not be seized.
        /// </summary>
        const float ParkHoldSpeed = 0.3f;
        /// <summary>How long the car has to have been still, with nothing
        /// asked of it, before the hold latches by itself — see the parkHold
        /// line in TireForces. Short: it should be continuous with the brake
        /// that stopped the car, not a pause the gradient can use.</summary>
        const float ParkAutoSeconds = 0.5f;
        float parkRestTimer;

        /// <summary>
        /// Where the hold latched (world), and its stiffness (1/s^2; with
        /// ParkHoldDamp 8/s that is critically damped). The hold cancels the
        /// gravity it can SEE and damps the rest, so anything it cannot see -
        /// the spring forces along a tilted ground normal, a shared load the
        /// tyres resolve unevenly - was a steady creep: 5.5 mm/s on the 15%
        /// test slope, 16 cm over a 30 s walk (ParkedPlayCheck, 2026-11-11).
        /// A pull back to the latch point makes the drift zero by construction,
        /// still inside each tyre's friction circle. LeftCarRules off = the
        /// hold as it was.
        /// </summary>
        Vector3 parkAnchor;
        bool parkAnchored;
        const float ParkHoldStiff = 16f;
        /// <summary>Re-latch rather than drag the car back further than this (m):
        /// a car shoved by something heavier stays where it was shoved.</summary>
        const float ParkAnchorSlack = 0.25f;

        /// <summary>Damping on the parked hold, in 1/s of the mass each tyre
        /// carries. It is NOT what holds the car — the gravity cancellation is
        /// — so it only has to mop up solver residue, and it is deliberately
        /// stiff: 8/s kills a millimetre-per-second wobble inside a tick
        /// without ever reaching the friction circle at speeds this small. Any
        /// larger and it becomes the bang-bang force the low-speed hold's own
        /// comment warns buzzes the car.</summary>
        const float ParkHoldDamp = 8f;

        /// <summary>Yaw rate above which a car is turning rather than parked,
        /// in rad/s. 0.35 is about 20 deg/s — slower than anything a car does
        /// on purpose and far faster than the solver's own noise at a
        /// standstill, so it separates "settling on its springs" from "still
        /// coming round".</summary>
        const float ParkHoldSpin = 0.35f;

        // ---- static grip: the contact patch at rest and at a crawl ----------
        //
        // Owner 2026-11-17: "I noticed that cars slide on banked roads. Even
        // when resting in place at the start of a race. This means tires don't
        // actually grip the roads."
        //
        // They did not, below a walk. Measured (Editor/GridGripCheck.cs,
        // GripSim.cs), three ways:
        //  1. THE PARKED CAR TURNED. The parking hold (TireForces) shared the
        //     car's weight EVENLY over the four tyres and anchored only the
        //     centre of mass. On a bank that is a couple about the CG on any
        //     car that is not 50:50 front to rear, which only the hold's
        //     velocity damper resisted: a steady yaw. On the Lake Lure grid
        //     (a 10% bank) every car turned 22 degrees in 20 s of the
        //     countdown, its corners moving 84 cm, while the centre stayed put;
        //     40 degrees on Chimney Rock's 14% bend. That is "cars slide on
        //     banked roads, even resting in place at the start of a race".
        //  2. NO GRIP AT REST. The lateral force is a SLIP model: slip =
        //     atan2(vLat, max(|vLong|, slipEpsilon)), force = C x slip, then
        //     faded by |contact speed| / 0.6 so the solver does not buzz.
        //     Both halves go with the sideways speed, so the force goes as its
        //     square and is ZERO at rest: until the hold latched (and while a
        //     car dropped onto its grid settled) the tyres held nothing.
        //  3. THE CRAWL CHATTERED. Between about 0.15 and 0.9 m/s the slip
        //     model is past its explicit stability limit (see StaticGripGone):
        //     sideways speed flipped sign every other tick (lateral jerk ~1500
        //     m/s^3 pulling away from the grid) and a car rolling slowly down
        //     a banked grade walked 1-2.5 m sideways per 10 m.
        //
        // A real tyre at rest is a spring, not a damper: the tread in the
        // contact patch is stuck to the road and DEFLECTS (a few mm) until it
        // carries the load, up to the friction circle. As the wheel rolls,
        // fresh tread is laid down and the deflection relaxes over a rolling
        // distance - the relaxation length - which is where a slip angle comes
        // from at speed. So: per wheel, the patch's sideways deflection
        // (patchLat), integrated from the contact's sideways speed and relaxed
        // by its rolling speed over StaticRelaxLen; the force is the patch's
        // stiffness C / StaticRelaxLen times the deflection, plus a critical
        // damper on the deflection's RATE (zero in steady rolling), clamped to
        // the grip the friction circle leaves. In steady rolling the
        // deflection settles at StaticRelaxLen x vLat / |vLong| and the force
        // is exactly C x tan(slip): the slip model's own linear branch. That is
        // what makes the hand-over seamless: the two agree wherever they are
        // blended, from StaticGripFull to StaticGripGone of contact speed, and
        // above that the slip model is used alone, bit for bit as before - the
        // handling at speed does not change.
        //
        // PSX_STATIC_GRIP=0 = the tyres as they were.

        /// <summary>The switch. Off = the slip model alone at every speed, as
        /// it was (with the parking hold still latching a car left still).</summary>
        public static bool StaticGripOn =
            System.Environment.GetEnvironmentVariable("PSX_STATIC_GRIP") != "0";
        /// <summary>Relaxation length, m: how far a tyre rolls to forget a
        /// sideways deflection. A road tyre's is about its radius.</summary>
        const float StaticRelaxLen = 0.30f;
        /// <summary>Contact speed (m/s, in the road's plane) up to which the
        /// patch model is used alone, and the speed from which the slip model
        /// is used alone. Between them a smoothstep blend; both give the same
        /// force there in steady rolling. Above StaticGripGone nothing here
        /// runs - the handling at speed is the slip model's, unchanged.
        ///
        /// 2 m/s and not lower because the slip model's sideways stiffness
        /// per m/s is C / v, applied explicitly: at 60 Hz that is 11 g dt / v
        /// = 1.8 / v of the tyre's own mass per tick, past the stability limit
        /// (2) below 0.9 m/s and ringing (over 1) below 1.8. The blend keeps
        /// the slip model's share times that under about 1 everywhere.</summary>
        const float StaticGripFull = 0.5f, StaticGripGone = 2.0f;
        /// <summary>Damping on the deflection's rate, as a fraction of
        /// critical for the mass the tyre carries.</summary>
        const float StaticDampRatio = 0.9f;
        /// <summary>Each tyre's contact-patch deflection along its own right
        /// (m). Zero off the ground and after a teleport.</summary>
        readonly float[] patchLat = new float[4];
        /// <summary>The same along the wheel's heading, for a BRAKED wheel
        /// only (a free-rolling one carries no fore-and-aft load at rest: in
        /// neutral on a grade a car rolls, as a real one does).</summary>
        readonly float[] patchLong = new float[4];

        /// <summary>The static-grip weight at a contact speed: 1 at rest, 0 from
        /// <see cref="StaticGripGone"/>. Public for the self-test.</summary>
        public static float StaticGripWeight(float contactSpeed)
        {
            float t = Mathf.Clamp01((contactSpeed - StaticGripFull) / (StaticGripGone - StaticGripFull));
            return 1f - t * t * (3f - 2f * t);
        }

        /// <summary>One tyre's patch, one tick: integrate the deflection
        /// <paramref name="s"/> (m) from the contact's sideways and rolling
        /// speeds, and return the lateral force (N, along the wheel's right)
        /// the stuck tread pushes back with, clamped to <paramref name="cap"/>
        /// (a clamped patch is SLIDING: the deflection is held at the limit).
        /// C is the slip model's cornering stiffness at this load (N/rad), so
        /// steady rolling gives C x vLat / |vLong| - its linear branch. Public
        /// and static for the self-test.</summary>
        public static float PatchForce(ref float s, float vLat, float vLong, float C, float massShare,
                                       float cap, float dt)
        {
            if (C < 1f || cap <= 0f) { s = 0f; return 0f; }
            float roll = Mathf.Abs(vLong);
            // Exact for constant speeds over the tick: a first-order lag whose
            // distance constant is the relaxation length.
            if (roll * dt > 1e-6f)
            {
                float e = Mathf.Exp(-roll * dt / StaticRelaxLen);
                s = s * e + vLat * (StaticRelaxLen / roll) * (1f - e);
            }
            else s += vLat * dt;
            float k = C / StaticRelaxLen;
            float c = 2f * StaticDampRatio * Mathf.Sqrt(k * Mathf.Max(massShare, 1f));
            float rate = vLat - roll * s / StaticRelaxLen;
            float f = -k * s - c * rate;
            if (f > cap || f < -cap)
            {
                f = Mathf.Clamp(f, -cap, cap);
                float sMax = cap / k;
                s = Mathf.Clamp(s, -sMax, sMax);
            }
            return f;
        }

        /// <summary>Below this on BOTH controls the driver has let go entirely,
        /// which is the one case where the car should tidy itself up hardest.
        /// </summary>
        const float YawDriverIdleInput = 0.05f;
        /// <summary>Body-slip window (rad) over which hands-off damping ramps
        /// from its floor to its ceiling — ~34 deg to ~69 deg.</summary>
        const float YawSlipRampStart = 0.6f;
        const float YawSlipRampWidth = 0.6f;
        /// <summary>What counts as catching it: real opposite lock against a
        /// yaw rate that is actually going somewhere.</summary>
        const float YawCounterSteerInput = 0.4f;
        const float YawCounterSteerRate = 0.3f;
        /// <summary>The four-tier damping table, ~2.5x the 2D source's numbers.
        /// That game had a synthetic heading integrator holding the car straight;
        /// a Rigidbody has nothing equivalent, so the source values leave the car
        /// rotating long after the driver stopped asking. The 4x spread between
        /// Committed and NeutralMax is the whole "weightless slide that still
        /// ends cleanly" character.</summary>
        const float YawDampIdle = 1.8f;
        const float YawDampNeutralMin = 2.2f;
        const float YawDampNeutralMax = 4.0f;
        const float YawDampCounter = 2.2f;
        const float YawDampCommitted = 0.45f;

        /// <summary>
        /// Yaw damping while GRIPPING — a field, not a const, because it is the
        /// one number in this table that decides how late the car feels and it
        /// wants to be reachable from the inspector.
        ///
        /// It was 1.6, and 1.6 was the "too late" the player was feeling. As a
        /// torque it is I*1.6 = 2868 N.m per rad/s on a 1280 kg car; the rear
        /// axle's own natural yaw damping at 30 m/s is 2*C*Fz*(b/v)*b = 3383,
        /// so the artificial term added 85% on top of the entire rear axle and
        /// cut steady-state yaw gain to 0.54 of what the tires asked for. Worse,
        /// the natural term falls off as 1/v and this one does not, so by 60 m/s
        /// it was 1.7x the real one — which is exactly the "I need more lock
        /// than I expected, and more of it the faster I go" signature.
        ///
        /// 0.9 puts the gain at 0.68 — about +25% yaw response — and it is a
        /// reduction rather than a removal, because the comment above is right
        /// that a Rigidbody has no synthetic heading integrator and the 2D
        /// source's numbers leave the car rotating after the driver stopped
        /// asking.
        ///
        /// Lower damping lengthens the time constant, so the obvious objection
        /// is that the car gets SLOWER to respond. It does not: for w' = (T -
        /// D*w)/I the initial slope T/I is independent of D, and w(t) is
        /// monotonically decreasing in D at every t > 0. At every instant after
        /// the input the less-damped car has more yaw rate, not less.
        ///
        /// This is the arcade STABILITY layer, not a steering-system parameter.
        /// The advanced-tuning screen deliberately does not expose it — a slider
        /// on this is a cheat slider. What that screen exposes is the rack:
        /// steering lock, rate, and the input-side self-centring.
        /// </summary>
        public float yawDampGrip = 0.9f;

        /// <summary>Assist torque per radian of body slip past the deadzone.</summary>
        const float CountersteerGain = 15f;
        /// <summary>Steering input at which the assist has fully backed out, so
        /// held opposite lock is the player's alone.</summary>
        const float CountersteerReleaseSpan = 0.55f;

        /// <summary>Lateral velocity below which the stabilizer has nothing worth
        /// correcting, and the speed over which it fades in so that parking
        /// manoeuvres are not rail-roaded.</summary>
        const float LateralDampDeadzone = 0.05f;
        const float LateralDampFadeSpeed = 3f;

        // ---- runtime state -------------------------------------------------
        [HideInInspector] public float throttleInput;
        [HideInInspector] public float brakeInput;
        [HideInInspector] public float steerInput;
        [HideInInspector] public bool handbrakeInput;

        [HideInInspector] public float currentRPM;
        [HideInInspector] public int currentGear = 1;
        [HideInInspector] public bool manualMode;
        [HideInInspector] public float speedKmh;
        [HideInInspector] public float forwardSpeed;
        [HideInInspector] public float rearSlipAngle;
        [HideInInspector] public float frontSlipAngle;
        [HideInInspector] public float chassisSlipAngle;
        /// <summary>Smoothed 0..1, for audio and visuals only.</summary>
        [HideInInspector] public float wheelSpin;
        /// <summary>Unsmoothed 0..2 friction-circle exceedance. Drives the yaw
        /// injector, which needs the immediate value, not a 0.25 s average.</summary>
        [HideInInspector] public float wheelspinRatio;
        [HideInInspector] public bool anyWheelGrounded;
        [HideInInspector] public bool onRoad = true;

        public bool Drifting { get; private set; }
        /// <summary>
        /// HOW SIDEWAYS THE CAR IS, 0 to 1 — the thing every consumer of
        /// <see cref="Drifting"/> should actually be asking.
        ///
        /// Drifting is a bool, and four separate systems used to switch on it
        /// in the same tick: the lateral stabilizer (a 6x collapse), the yaw
        /// damper (halved), the wheelspin injector (7.5x, or 10x with the
        /// e-brake window live) and the steering lock. So the instant the flag
        /// tripped the car lost most of what was holding it on the road, which
        /// made more slip, which held the flag — and that cascade is what "just
        /// tapping the turn initiates a drift" felt like from the inside.
        ///
        /// This ramps with the body slip angle instead, over a quarter of a
        /// second, so five degrees of slide gets five degrees' worth of loose
        /// car. Same threshold and span the steering lock already blends on
        /// (UpdateSteering's slideT), deliberately, so the lock and the damping
        /// cannot step at different body angles.
        /// </summary>
        public float DriftBlend { get; private set; }
        const float DriftBlendStart = 0.15f;
        const float DriftBlendSpan = 0.45f;
        const float DriftBlendTau = 0.25f;
        /// <summary>How much of the loose car a live handbrake or clutch-kick
        /// window buys before the body has gone anywhere — see the ramp in
        /// FixedUpdate.</summary>
        const float DriftBlendGestureFloor = 0.65f;
        public float EbrakeTimer { get; private set; }
        /// <summary>1 immediately after an impact, decaying to 0 across the grace
        /// window. Read by the stabilizer and the counter-steer assist.</summary>
        public float ImpactGrace01 { get; private set; }
        /// <summary>True while the ECU is actually cutting fuel. Audio gates the
        /// on-the-limiter recordings on this rather than on RPM position, because
        /// RPM alone cannot tell "deep in the red" from "bouncing off the cut".</summary>
        public bool RevLimiterActive { get; private set; }
        /// <summary>True while the tyres are holding a stationary car against
        /// gravity rather than rolling — the handbrake is up (or the pedal is
        /// buried), the throttle is shut, and the car has stopped. Read by the
        /// self-test, and worth having on the outside because "is this car
        /// parked" is a question three different systems ask by guessing.
        /// </summary>
        public bool Parked { get; private set; }

        /// <summary>
        /// THE LEFT CAR (owner 2026-11-11: "I parked my Honda at a car meet and
        /// it rolled away, lights on, front suspension lifted like a monster
        /// truck"). True = the rules for a car its driver has got out of:
        /// the game's parking hold never drives a car left in reverse
        /// (PlayerCarInput), an empty car's lamps are off (CarLights), and the
        /// box is put back in first when the car is held. PSX_PARKED=0 = the
        /// car exactly as it was left before, for before/after shots.
        /// </summary>
        public static bool LeftCarRules =
            System.Environment.GetEnvironmentVariable("PSX_PARKED") != "0";

        /// <summary>Nobody is in this car: the driver got out (ForecourtMode).
        /// Engine off, lamps off; the game holds it parked.</summary>
        [System.NonSerialized] public bool Unattended;

        public Rigidbody Body { get; private set; }

        public Transform[] wheelHubs = new Transform[4];
        public Transform[] wheelMeshes = new Transform[4];

        /// <summary>
        /// Where one tyre meets the ground and how hard it is scrubbing across
        /// it. Published for the VISUALS — the skid marks and the smoke — which
        /// otherwise have to raycast for a contact patch the physics already
        /// found this tick, four times per car per frame.
        ///
        /// <see cref="slide"/> is the part that matters and the part worth
        /// naming carefully: it is metres per second of tyre sliding over
        /// tarmac, not slip angle and not a 0..1 "driftiness". A tyre generates
        /// its grip THROUGH a few degrees of slip, so any measure that starts
        /// at zero slip paints a black line through every corner taken at
        /// walking pace. This one is zero until the tyre is past the peak of
        /// its own curve and then grows with how fast the rubber is actually
        /// moving over the road, which is also what decides how much smoke
        /// comes off it.
        /// </summary>
        public struct WheelContact
        {
            public bool grounded;
            /// <summary>World contact patch, from the suspension ray's hit.</summary>
            public Vector3 point;
            /// <summary>Surface normal there — a mark on a banked corner has to
            /// lie in the road, not in the horizontal plane.</summary>
            public Vector3 normal;
            /// <summary>Wheel heading, steer included. The mark is laid ACROSS
            /// this, so a locked front wheel on full lock leaves a mark at the
            /// angle the tyre is pointing rather than the angle the car is.</summary>
            public Vector3 forward;
            /// <summary>m/s of rubber scrubbing over the surface. Zero while the
            /// tyre is inside its grip envelope.</summary>
            public float slide;
            /// <summary>FEEL-1220: the fore-and-aft part of <see cref="slide"/>
            /// (wheelspin, a locked or braked-over wheel), m/s. The rest is
            /// the sideways slide.</summary>
            public float longSlide;
            /// <summary>FEEL-1220: |force| / friction circle, 0..1: how much of
            /// its grip this tyre is using.</summary>
            public float use;
            /// <summary>Vertical load, N. A wheel light on its springs marks
            /// and smokes less than one the weight has transferred onto.</summary>
            public float load;
            /// <summary>Hit the road layer, rather than grass or dirt. Decides
            /// black rubber against pale dust.</summary>
            public bool onRoad;
            /// <summary>THE SURFACE THIS TYRE STANDS ON (weather layers,
            /// RoadSurface.At): 0 dry .. 1 as slippery as a soaked road - the
            /// screech, the marks and the smoke read it per wheel.</summary>
            public float wetT;
            public SurfaceKind surface;
            /// <summary>On a bridge deck (found only while decks differ from
            /// the road today: RoadSurface.BridgeMatters).</summary>
            public bool bridge;
            /// <summary>The tyre's lateral force along the wheel's right, N,
            /// as last applied; its slip angle (rad); and its grip circle at
            /// this load (N). The FORCE FEEDBACK's self-aligning torque reads
            /// these (FfbModel.SatOne). Stale while the wheel is airborne -
            /// read them only when <see cref="grounded"/>.</summary>
            public float latForce, slipAngle, gripCircle;
        }

        /// <summary>Live contact state for the four wheels, in the usual order:
        /// FL, FR, RL, RR.</summary>
        public readonly WheelContact[] wheelContacts = new WheelContact[4];

        /// <summary>Front road-wheel angle in degrees, signed like the steering
        /// input. The cockpit's steering wheel turns from this rather than from
        /// the raw input, so it lags and self-centres exactly as the car does.
        /// </summary>
        public float SteerAngleDeg => steerAngleDeg;

        Vector3[] wheelLocalPos;
        readonly float[] suspensionCompression = new float[4];
        readonly float[] prevCompression = new float[4];
        readonly float[] wheelLoad = new float[4];
        readonly bool[] wheelGrounded = new bool[4];
        /// <summary>(NIGHT 4 round 3) every wheel on the ground this step (CarLights' fan stands over the ground when not).</summary>
        public bool AllWheelsGrounded => wheelGrounded[0] && wheelGrounded[1] && wheelGrounded[2] && wheelGrounded[3];
        readonly float[] wheelGrip = new float[4];
        readonly bool[] wheelOnBridge = new bool[4];
        int bridgeTick;
        /// <summary>The open road's grip a second ahead of the car (or the
        /// worst a wheel stands on now, if lower): the AI plans its corners
        /// and its braking on the road it is about to meet (AIGrip,
        /// AIDriver). 1 on a dry day.</summary>
        [HideInInspector] public float SurfaceGripAhead = 1f;
        /// <summary>The weather's multiplier on the road under the grounded
        /// tyres (their mean): the arcade stabilizer's cap falls with it.</summary>
        float roadSurfaceGrip = 1f;
        /// <summary>
        /// HOW FAST EACH DRAWN WHEEL TURNS (owner 12-22: "the wheels/tires don't
        /// seem to rotate at the accurate speeds, matching their cars").
        /// VISUAL ONLY - nothing here feeds a force. Each wheel rolls at the
        /// speed of its own patch of road over its own radius; on top of that
        /// what the tyre solver found for THIS wheel: a driven tyre asked for
        /// more than its circle runs ahead by the same slide the marks and the
        /// smoke use (a share of its own speed, never past what the gear and
        /// the rev limiter allow), a locked one or a rear held by the lever
        /// stands still. Before: 2 turns a second on both REAR wheels of every
        /// car, front-drive ones too, and a locked wheel rolled on.
        /// PSX_WHEELTURN136=1 = as it was, for a comparison.
        /// </summary>
        public static bool WheelTurn136 = System.Environment.GetEnvironmentVariable("PSX_WHEELTURN136") == "1";
        const float WheelLockSeconds = 0.08f, WheelSlipSeconds = 0.08f, WheelCoastSeconds = 4f;
        readonly double[] wheelRollAngle = new double[4];
        /// <summary>This tick, per wheel: road speed under it along its own heading; what its slide adds; stands still.</summary>
        readonly float[] wheelRoadMps = new float[4], wheelRunsAhead = new float[4];
        readonly bool[] wheelStands = new bool[4];
        /// <summary>The drawn state: slide eased in, share of the lock, and the tyre's surface speed.</summary>
        readonly float[] drawnAhead = new float[4], drawnLock = new float[4], drawnMps = new float[4];
        /// <summary>Degrees wheel i (FL, FR, RL, RR) has turned since the car was made, as drawn, forwards positive.</summary>
        public double WheelTurnedDeg(int i) => wheelRollAngle[i];
        /// <summary>The drawn tyre's surface speed, m/s (road speed when it neither slips nor stands).</summary>
        public float WheelSurfaceMps(int i) => drawnMps[i];
        float steerAngleDeg;
        float shiftTimer;
        float gearJustChangedTimer;
        float reverseHold;
        float postDriftTimer;
        float ebrakeCooldown;
        bool prevHandbrake;
        /// <summary>Seconds a handbrake press is still waiting for lock — see gesture 1.</summary>
        float ebrakePending;
        bool prevBrake;
        float rearCircleTotal;
        float yawDamp = 0.6f;
        float staticWheelLoad;
        float impactGraceTimer, impactGraceDuration;
        int suspensionMask;
        /// <summary>The layers the wheels stand on (damage round 2: WheelScuff reads the kerbs beside them).</summary>
        public int SuspensionMask => suspensionMask;

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            if (Body == null) Body = gameObject.AddComponent<Rigidbody>();
            Body.mass = massKg;
            Body.linearDamping = 0f;
            // Angular damping applies to ALL THREE axes. Left at 0.6 it silently
            // damps body roll and pitch, and stacks with the yaw tier table so a
            // committed drift damps at 0.75/s instead of 0.15/s — dead on arrival.
            Body.angularDamping = 0.05f;
            Body.automaticCenterOfMass = false;
            Body.centerOfMass = CenterOfMassLocal;
            // At 80 m/s the car covers 1.6 m per 50 Hz tick and the barriers are
            // 0.35 m thick, so discrete detection can step straight through one.
            // The builder sets ContinuousDynamic on the player (car-vs-car sweeps
            // too) and ContinuousSpeculative on the AI; see RivalSweep for why the
            // AI do not keep it.
            if (Body.collisionDetectionMode == CollisionDetectionMode.Discrete)
                Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            else if (RivalSweep && Body.collisionDetectionMode == CollisionDetectionMode.ContinuousSpeculative)
            {
                Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; sweptRival = true;
            }
            // Interpolation, unlike the mode above, is NOT a per-car choice:
            // every car is drawn, and a body left at None repeats its last pose
            // on any rendered frame that lands inside a physics step already
            // drawn — which on a 120 Hz phone against PSXBootstrap's 60 Hz
            // physics is every other frame. The builder bakes Interpolate on
            // all four now; this is the floor for a car that never went through
            // the builder and for a scene baked before it did, because a
            // serialised field is inert until a rebake and "the AI are jerky"
            // is not a symptom anybody should have to diagnose twice.
            if (Body.interpolation == RigidbodyInterpolation.None)
                Body.interpolation = RigidbodyInterpolation.Interpolate;

            // Everything except cars (layer 2) and solid scenery.
            suspensionMask = ~((1 << 2) | (1 << solidLayer));

            staticWheelLoad = massKg * 9.81f * 0.25f;
            // The built-in car never goes through ApplySpec, so derive its aero
            // here too — otherwise standalone editor play and a race launched
            // from the LifeSim would be two different cars.
            DeriveDownforce();
            engineBrakePeakNm = PeakTorque(DefaultTorqueNm);

            RebuildGeometry();
            currentRPM = idleRPM;

            // The box the ghost-contact filter knows this car by: the seam and
            // end-cap contacts that stop a car dead while it slides along a
            // smooth wall are dropped there. Registered in OnEnable below and
            // published at the top of every FixedUpdate, because CarBody.Apply
            // resizes this box per model at runtime.
            ghostBox = GetComponent<BoxCollider>();
            if (Application.isPlaying && GetComponent<CarFlight>() == null) gameObject.AddComponent<CarFlight>();
        }

        /// <summary>
        /// NO PREDICTED CONTACTS ON CARS (physics-1225; the owner, 2026-12-25: "a lot of AI cars flip randomly only open
        /// road for no apparent reason"). The builder bakes the rivals ContinuousSpeculative, and so was the traffic. That
        /// mode does not sweep: it makes contacts with everything the box MIGHT reach in the next step and lets the solver
        /// close them. Two cars that pass each other a foot apart, closing at 190 mph, are 1.4 m of travel apart nose to
        /// nose one step before: a contact against the direction of travel, without a touch. Measured (CurbFlipCheck,
        /// "passing close"): up to 102 ft/s taken off in one step, cars on their roofs, one 54 ft up; and in a dip a rival
        /// was thrown over by the road ahead of it. Swept (ContinuousDynamic against Continuous): nothing at all.
        /// PSX_RIVAL_SWEEP=0 brings the old mode back.
        /// </summary>
        public static bool RivalSweep = System.Environment.GetEnvironmentVariable("PSX_RIVAL_SWEEP") != "0";
        // IN THE AIR IT LOOKS AHEAD AS EVER (physics-1225). A sweep stops a falling car at the first corner that touches,
        // and that corner spins it: of 198 rivals and players let fall on a real stage's road and verge 90 went over at 60
        // mph with the rivals swept, 63 before. The shoves the sweep is there for come from cars and curbs beside a car
        // that drives. So a rival that has left the ground goes back to the mode it always had until it has stood on its
        // wheels again for LandedS. 0: swept in the air too, 1: this, 2: the player's car as well.
        public static int AirMode = System.Environment.GetEnvironmentVariable("PSX_AIRMODE") is string am && int.TryParse(am, out int amv) ? amv : 1;
        const float AirborneS = 0.04f, LandedS = 0.4f;
        bool sweptRival; float airT, downT;
        void SweepOrLook(float dt)
        {
            if (AirMode == 0 || !(sweptRival || AirMode == 2) || Body.isKinematic) return;
            if (!anyWheelGrounded) { airT += dt; downT = 0f; } else if ((downT += dt) > LandedS) airT = 0f;
            var mode = airT > AirborneS ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.ContinuousDynamic;
            if (Body.collisionDetectionMode != mode) Body.collisionDetectionMode = mode;
        }
        /// <summary>What a traffic car's body has to be for a swept car to find it (see <see cref="RivalSweep"/>).</summary>
        public static CollisionDetectionMode TrafficSweep => RivalSweep ? CollisionDetectionMode.Continuous : CollisionDetectionMode.ContinuousSpeculative;

        /// <summary>The speed this car went into the running step with (the damage file asks it: a collision message comes after the solver).</summary>
        public Vector3 StepVelocity { get; private set; }

        /// <summary>The plane this car's tyres stand on (last step's contacts), for the filter's chin rule: a curb under
        /// one wheel must not lift it, so it is the LOWEST grounded contact seen along the car's own up.</summary>
        void PublishStand()
        {
            int g = 0; float low = float.PositiveInfinity; Vector3 at = Vector3.zero, up = transform.up;
            for (int i = 0; i < 4; i++)
            {
                if (!wheelContacts[i].grounded) continue;
                g++;
                float h = Vector3.Dot(wheelContacts[i].point, up);
                if (h < low) { low = h; at = wheelContacts[i].point; }
            }
            GhostContactFilter.LookForBuilt(ghostBox);
            GhostContactFilter.LookForBank(ghostBox);
            // (a wall, a rail, the foot of a bank beside or before the car: what the chin meets there is no curb)
            GhostContactFilter.Stand(ghostBox, g >= 2 && !GhostContactFilter.TallerThanACurb(ghostBox, at, up, Body.linearVelocity), at, up, massKg);
        }

        BoxCollider ghostBox;
        /// <summary>Dev (the "r2 cost" check): the time all cars spend on asking what is around them, in stopwatch ticks.</summary>
        public static bool AskTimed; public static long AskTicks;

        // In the filter only while this component RUNS, not from Awake to
        // OnDestroy. The filter's verdict for a step — "the path ahead is
        // clear, this car is sliding on its left" — is only renewed by the
        // Publish at the top of FixedUpdate, and the callbacks keep stamping
        // the sliding evidence with whatever step number they last saw. A
        // disabled controller on a body that is still moving would leave that
        // verdict frozen: filtering on, with no sweep ever looking ahead
        // again. Out of the registry, its contacts are plain PhysX.
        void OnEnable() => GhostContactFilter.Register(ghostBox);

        // By reference, not by Unity's null: the box may be torn down before
        // this component is, and its slot must still be freed. OnDisable also
        // runs on destroy, so this is the teardown too.
        void OnDisable() => GhostContactFilter.Unregister(ghostBox);

        /// <summary>Peak of a torque curve, Nm. Zero for no curve, so a car
        /// with none gets no engine braking rather than a default car's.</summary>
        public static float PeakTorque(float[] nm)
        {
            float p = 0f;
            if (nm != null) foreach (float v in nm) if (v > p) p = v;
            return p;
        }

        /// <summary>
        /// Rebuild everything derived from the car's SHAPE: the four suspension
        /// mounts and the inertia tensor.
        ///
        /// Public because the body shell is no longer fixed. CarBody writes
        /// wheelbase, track and wheel radius when it swaps a catalog car's mesh
        /// in, and those three feed a table that is otherwise built once in
        /// Awake — a Charger on an RX-7's mount table steers from the wrong
        /// axle and rolls about the wrong centre.
        /// </summary>
        public void RebuildGeometry()
        {
            float halfF = TrackOf(0) * 0.5f, halfR = TrackOf(2) * 0.5f;
            float halfBase = wheelbase * 0.5f;
            wheelLocalPos = new[]
            {
                new Vector3(-halfF, mountHeight,  halfBase),
                new Vector3( halfF, mountHeight,  halfBase),
                new Vector3(-halfR, mountHeight, -halfBase),
                new Vector3( halfR, mountHeight, -halfBase),
            };
            // Null before Awake: the builder fits a shell at bake time, where
            // there is no Rigidbody cached yet and none is needed — Awake runs
            // this again the moment the scene loads.
            if (Body != null)
            {
                // The wheelbase moved, so the centre of mass moves with it.
                Body.centerOfMass = CenterOfMassLocal;
                ApplyInertiaTensor();
            }
        }

        /// <summary>
        /// Unity derives the tensor from the box collider, landing on the
        /// textbook slab value. Real cars centralize mass, so yaw is scaled
        /// down; pitch and roll stay at slab. Body dimensions come from the
        /// collider itself rather than from literals — two independent sources
        /// of truth for the car's size is how they drift apart.
        /// </summary>
        void ApplyInertiaTensor()
        {
            var box = GetComponent<BoxCollider>();
            float lng = box != null ? box.size.z : 4.1f;
            float wid = box != null ? box.size.x : 1.72f;
            float hgt = box != null ? box.size.y : 1.0f;
            float slabYaw = massKg * (lng * lng + wid * wid) / 12f;
            float slabPitch = massKg * (lng * lng + hgt * hgt) / 12f;
            float slabRoll = massKg * (wid * wid + hgt * hgt) / 12f;
            Body.automaticInertiaTensor = false;
            baseInertia = new Vector3(slabPitch, slabYaw * yawInertiaScale, slabRoll);
            Body.inertiaTensor = baseInertia;
            Body.inertiaTensorRotation = Quaternion.identity;
            slideInertiaApplied = 1f;
        }

        // ---- WEIGHT IN A SLIDE (2026-10-02) ---------------------------------
        // The owner, over NFS Carbon drift videos: "The cars also feel more
        // planted to the ground. More weight, even when sliding." Measured in
        // HandlingPlayCheck F (RX-7 FD, a lever kick at 60 mph held at 35 deg
        // on 85% throttle): the kick spun the car at 136 deg/s, and the slide
        // shed 60 -> 26 mph in two seconds - half of that taken by the lateral
        // stabilizer, which DELETED the sideways velocity instead of turning
        // it along the nose. A heavy car in a slide turns slowly and carries
        // its speed; both terms below are scaled by DriftBlend, so a gripping
        // car (the turn-in and the lane change the owner tuned) is untouched.
        /// <summary>How much heavier the car is to THROW further sideways
        /// once it is fully sliding (yaw inertia x this at DriftBlend 1, while
        /// the yaw is GROWING the slip). Catching it - yaw that takes the slip
        /// away - keeps the car's own inertia: a first cut at 1.6 both ways
        /// slowed the kick (136 -> 116 deg/s) and also the catch, and the
        /// runaway slide in HandlingPlayCheck G hung at 85 deg under full
        /// opposite lock instead of coming back to 41. Heavy to throw, light to
        /// catch is the NFS slide.</summary>
        public const float SlideYawInertiaMul = 2.0f;
        /// <summary>Share of the speed the stabilizer would scrub in a slide
        /// that is handed back along the nose: the sideways momentum is
        /// TURNED toward where the car points, not deleted.</summary>
        public const float SlideMomentumKeep = 0.8f;
        Vector3 baseInertia;
        float slideInertiaApplied = 1f;

        void ApplySlideInertia()
        {
            if (baseInertia == Vector3.zero) return;
            // Is the yaw THROWING the slip further (yaw and slip the same
            // sign: + is the nose right of the travel, + yaw turns it right)?
            // From straight, any turn is a throw. Over +-0.3 rad/s (17 deg/s)
            // it fades smoothly, so at the turn of a catch - where the yaw
            // and its angular momentum are near zero - the change is unfelt.
            float slip = chassisSlipAngle;
            float yaw = Vector3.Dot(Body.angularVelocity, transform.up);
            float throwT = Mathf.Abs(slip) < 0.05f || Mathf.Abs(slip) > Mathf.PI * 0.5f
                ? 1f
                : Mathf.Clamp01(0.5f + yaw * Mathf.Sign(slip) / 0.6f);
            float mul = 1f + (SlideYawInertiaMul - 1f) * DriftBlend * throwT;
            if (Mathf.Abs(mul - slideInertiaApplied) < 0.02f) return;
            Body.inertiaTensor = new Vector3(baseInertia.x, baseInertia.y * mul, baseInertia.z);
            slideInertiaApplied = mul;
        }

        public float GetTorqueAtRPM(float rpm) =>
            RawTorqueAtRPM(rpm) * (supercharged ? CarTune.BlowerBoost(rpm, idleRPM, redlineRPM) : 1f);

        /// <summary>Torque off the curve with no forced-induction layer on top.
        /// The setup ranges derive from this rather than from
        /// <see cref="GetTorqueAtRPM"/>, so that bolting on a blower does not
        /// move where a slider's ends sit — the garage cannot see the blower at
        /// the moment it draws the row, and the two must agree.</summary>
        public float StockTorqueAtRPM(float rpm) => RawTorqueAtRPM(rpm);

        float RawTorqueAtRPM(float rpm)
        {
            if (curveRPM == null || curveRPM.Length < 2)
            {
                float t = (rpm - DefaultCurveStartRPM) / DefaultCurveStepRPM;
                if (t <= 0f)
                    return DefaultTorqueNm[0] * Mathf.InverseLerp(0f, DefaultCurveStartRPM, rpm);
                int i = Mathf.FloorToInt(t);
                if (i >= DefaultTorqueNm.Length - 1) return DefaultTorqueNm[DefaultTorqueNm.Length - 1];
                return Mathf.Lerp(DefaultTorqueNm[i], DefaultTorqueNm[i + 1], t - i);
            }

            // GT4 curves are sampled at arbitrary RPM points, not a fixed step,
            // so walk them. They are short (a handful of points) and sorted
            // ascending, which makes a linear scan cheaper than a binary search.
            if (rpm <= curveRPM[0])
                return curveNm[0] * Mathf.InverseLerp(0f, curveRPM[0], rpm);
            for (int i = 0; i < curveRPM.Length - 1; i++)
            {
                if (rpm > curveRPM[i + 1]) continue;
                float f = Mathf.InverseLerp(curveRPM[i], curveRPM[i + 1], rpm);
                return Mathf.Lerp(curveNm[i], curveNm[i + 1], f);
            }
            return curveNm[curveNm.Length - 1];
        }

        /// <summary>
        /// Re-spec this car from the catalog. Called by RaceHandoffApplier for
        /// the player's owned car and by the builder for the AI field.
        ///
        /// Drag is DERIVED rather than configured: solving it from the car's
        /// spec'd top speed is what makes every catalog car actually reach the
        /// number on its spec sheet. The old hardcoded dragCoefficient produced
        /// a terminal velocity about 25% above the topSpeedMps field, which is
        /// why that field was only ever safe to use as a normalizer.
        /// </summary>
        public void ApplySpec(CarSpec spec) => ApplySpec(spec, default);

        /// <param name="tune">The parts bolted to this particular example.
        /// Folded in HERE rather than applied afterwards because half of what
        /// ApplySpec does is derived from mass and power — drag, downforce,
        /// inertia tensor, chassis rates — and re-deriving them from stock
        /// numbers and then overwriting mass leaves a lightened car with a
        /// heavy car's springs. Stock stages make this identical to before.</param>
        public void ApplySpec(CarSpec spec, CarTune.Stages tune)
        {
            if (spec == null) return;
            // A BUILT CAR (race, rally, touring - CarSpec.IsBuiltToTune) TAKES
            // NO PARTS. Whatever the request says was bought for it counts for
            // nothing - only a save from before the shop refused it can say
            // anything at all - and it drives on its SHEET hardware. First, so
            // every line below sees the car it is building. See CarTune.BoughtOf.
            tune = CarTune.BoughtOf(spec.IsBuiltToTune, tune);
            // (The weld's backing field, not the property: the property re-runs
            // the setup, and this method runs it once, at the end.)
            if (spec.IsBuiltToTune) { supercharged = false; weldedDiffFitted = false; turboKit = false; }
            // One path: a turbo kit replaces the blower, and only an NA road
            // car takes one.
            if (!spec.CanFitTurboKit) turboKit = false;
            if (turboKit) supercharged = false;
            activeSpec = spec;
            activeTune = tune;
            spec.Decode();

            massKg = CarTune.WeightAtStage(spec.kg, spec.minKg, tune.weight);
            redlineRPM = spec.redline;
            // TO SPEC: the sheet's rev limiter (it was redline + 500 for all).
            revLimitRPM = spec.RevLimitRPM;
            weightDistFront = WeightDistFrontOf(spec);
            rideRakeM = RideRakeOf(spec);
            tireMuFront = TireMuFrontOf(spec);
            tireMuRear = TireMuRearOf(spec);
            factoryDiffAccel = FactoryDiffAccelOf(spec);
            factoryDiffDecel = FactoryDiffDecelOf(spec);
            idleRPM = spec.idleRPM;
            upshiftRPM = spec.redline * 0.96f;
            downshiftRPM = Mathf.Max(1200f, spec.idleRPM * 3.4f);

            if (spec.curveRPM != null && spec.curveRPM.Length >= 2)
            {
                curveRPM = spec.curveRPM;
                // A POWER stage scales the whole curve rather than adding a flat
                // figure: the shape is this engine's character and the stage is
                // buying more of the same engine. Never write into spec.curveNm —
                // CarSpec instances are shared out of the catalog, so scaling in
                // place would tune every other car of the same model, including
                // the opponents, and would compound each time a race loaded.
                powerScale = spec.hp > 0
                    ? spec.HpAtStage(tune.power, turboKit) / (float)spec.hp
                    : 1f;
                if (Mathf.Abs(powerScale - 1f) < 1e-4f) curveNm = spec.curveNm;
                else
                {
                    curveNm = new float[spec.curveNm.Length];
                    for (int i = 0; i < curveNm.Length; i++) curveNm[i] = spec.curveNm[i] * powerScale;
                }
            }

            // THE BUILD'S TOP SPEED, and the gearbox that reaches it: top gear
            // puts the engine's power peak (blown, when a blower is fitted) at
            // exactly that speed. DeriveDrag then solves the body to balance
            // there. See CarTune.TopSpeedMult and CarSpec.BuildGearRatios.
            buildTopSpeed = spec.BuildTopSpeedMps(tune.power, supercharged, turboKit);
            // THE TURBO: on the turbo path (a factory turbo, or a kit), the
            // torque below the boost comes in with lag. Only the drive force
            // waits for it (TireForces): gearing, top speed and the drag solve
            // all read the steady, full-boost curve, so a turbo car still tops
            // out exactly where its build says.
            turboStage = CarTune.Clamp(tune.power);
            turboOffBoost = spec.OnTurboPath(turboKit)
                ? CarTune.TurboOffBoost(spec.hp, spec.HpAtStage(tune.power, turboKit), spec.IsTurbo)
                : 1f;
            Boost = HasTurbo ? 0f : 1f;
            topSpeedAnchorRPM = spec.PeakPowerRPM(supercharged);
            var ratios = spec.BuildGearRatios(wheelRadius, finalDrive, buildTopSpeed, topSpeedAnchorRPM);
            if (ratios != null && ratios.Length > 0) gearRatios = ratios;

            frontDriveShare = spec.FrontDriveShare;
            // STOCK, still: the handling consumers (downforce, the steering's
            // speed falloff) were tuned against the car as it left the factory,
            // and a build should not change how its aero or its steering scale.
            topSpeedMps = spec.topSpeedMps > 1f ? spec.topSpeedMps : topSpeedMps;
            // The STOCK curve's peak, not the power-scaled copy above.
            if (spec.curveNm != null && spec.curveNm.Length > 0)
                engineBrakePeakNm = PeakTorque(spec.curveNm);
            ApplyTuneHandling();
            DeriveDrag();
            DeriveDownforce();
            ScaleChassisToMass();

            if (Body != null)
            {
                Body.mass = massKg;
                ApplyInertiaTensor();
            }

            // LAST, and in this order. Everything above re-derives a chassis
            // from the spec and the parts; the driver's own setup is a decision
            // ON TOP of that result, so it has to be the thing that gets the
            // final word or half of it would be silently overwritten.
            CaptureSetupBaseline();
            ApplySetup();
        }

        /// <summary>The parts fitted to this car. Read by the HUD and by
        /// anything that wants to know why the numbers moved.</summary>
        public CarTune.Stages activeTune { get; private set; }

        /// <summary>
        /// Chassis-side effects of the tuning stages. Power and weight are folded
        /// into ApplySpec because everything downstream derives from them; these
        /// three are direct multipliers on knobs the physics already has.
        ///
        /// Baselines are captured on the first call so re-specing a car (which
        /// happens on every race load) multiplies against stock rather than
        /// against the last race's already-upgraded value.
        /// </summary>
        void ApplyTuneHandling()
        {
            if (!tuneBaselineCaptured)
            {
                stockBrakeDemandG = brakeDemandG;
                stockCorneringStiffness = corneringStiffness;
                stockGripBonus = gripBonus;
                tuneBaselineCaptured = true;
            }

            // What the handling is built FROM: the ladders as bought, nothing on
            // a built car (its sheet), or a RACE car's race kit. Not activeTune
            // itself, because the ride height reads that and a race car keeps
            // its own. See CarTune.HandlingOf.
            var hw = CarTune.HandlingOf(activeSpec != null && activeSpec.IsRaceCar,
                                        activeSpec != null && activeSpec.IsBuiltToTune, activeTune);
            brakeDemandG = CarTune.BrakeDemandG(stockBrakeDemandG, hw);
            gripBonus = stockGripBonus * CarTune.GripStageMult(hw.tires);

            // SUSPENSION. RG2 models this as a turn-rate multiplier, which has no
            // direct analogue in a raycast-wheel car — the turn rate here is an
            // OUTPUT of the tyre model. Cornering stiffness is the input that
            // moves it the same way: a stiffer, better-located tyre builds
            // lateral force in fewer degrees of slip, which is what "sharper
            // turn-in" physically is. Hard-capped at 13, the ceiling the drift
            // tuning was established against — above it the rear steps out
            // before the front loads and the car darts.
            // Kept UNCLAMPED as well. The setup's tyre-pressure term multiplies
            // this and then clamps once, so that a car on stage-3 suspension —
            // where the stage alone already asks for 13.42 and is cut to 13 —
            // still gets something back for raising its pressures. Clamping
            // twice made the whole upper half of that slider pure downside on
            // exactly the cars the player had spent the most on.
            rawCorneringStiffness =
                stockCorneringStiffness * CarTune.SuspStageMult(hw.suspension);
            corneringStiffness = Mathf.Min(rawCorneringStiffness, CorneringStiffnessCap);
        }

        /// <summary>Cornering stiffness before the ceiling. See ApplySetup.
        /// Not [SerializeField] — it is derived, and the inspector showing a
        /// second stiffness would invite somebody to edit the wrong one.
        /// </summary>
        [System.NonSerialized] public float rawCorneringStiffness = DefaultCorneringStiffness;
        /// <summary>The ceiling the drift tuning was established against — above
        /// it the rear steps out before the front loads and the car darts.
        /// </summary>
        public const float CorneringStiffnessCap = 13f;

        bool tuneBaselineCaptured;
        float stockBrakeDemandG, stockCorneringStiffness, stockGripBonus;
        /// <summary>The grip bonus before tyre upgrades (0 until captured).</summary>
        public float StockGripBonus => stockGripBonus > 0f ? stockGripBonus : gripBonus;
        /// <summary>How much the POWER stage scaled the torque curve by. Held so
        /// DeriveDrag can take it back out — see the note there.</summary>
        float powerScale = 1f;

        // ================= advanced tuning (the driver's own setup) =========

        /// <summary>
        /// Everything <see cref="ApplySetup"/> writes, as it stood before it
        /// wrote anything. Not the same job as the stock* fields above: those
        /// exist because ApplyTuneHandling reads the fields it writes, and this
        /// exists because ApplySetup runs AFTER every derivation and so has to
        /// know what the derivations produced.
        /// </summary>
        struct SetupBaseline
        {
            public float brakeDemandG, brakeFrontShare;
            public float tireMuFront, tireMuRear, corneringStiffness, rawCorneringStiffness;
            public float maxSteerLowSpeedDeg, steerRateDeg;
            public float springRateFront, springRateRear, damperFront, damperRear;
            public float antiRollFront, antiRollRear, antiRollMaxForce;
            public float restLength, cgHeight;
            public float frontDriveShare;
            public float downforceWeightFractionAtVmax, downforceBalanceFront;
            public float[] gearRatios;

            public void Capture(CarController c)
            {
                brakeDemandG = c.brakeDemandG; brakeFrontShare = c.brakeFrontShare;
                tireMuFront = c.tireMuFront; tireMuRear = c.tireMuRear;
                corneringStiffness = c.corneringStiffness;
                rawCorneringStiffness = c.rawCorneringStiffness;
                maxSteerLowSpeedDeg = c.maxSteerLowSpeedDeg; steerRateDeg = c.steerRateDeg;
                springRateFront = c.springRateFront; springRateRear = c.springRateRear;
                damperFront = c.damperFront; damperRear = c.damperRear;
                antiRollFront = c.antiRollFront; antiRollRear = c.antiRollRear;
                antiRollMaxForce = c.antiRollMaxForce;
                restLength = c.restLength; cgHeight = c.cgHeight;
                frontDriveShare = c.frontDriveShare;
                downforceWeightFractionAtVmax = c.downforceWeightFractionAtVmax;
                downforceBalanceFront = c.downforceBalanceFront;
                gearRatios = c.gearRatios == null ? null : (float[])c.gearRatios.Clone();
            }

            /// <summary>Put everything back. Used when a car is handed a NULL
            /// setup — it must end up exactly where the derivations left it.
            /// </summary>
            public void Restore(CarController c)
            {
                RestoreOwned(c);
                c.brakeDemandG = brakeDemandG;
                c.corneringStiffness = corneringStiffness;
                c.rawCorneringStiffness = rawCorneringStiffness;
                c.springRateFront = springRateFront; c.springRateRear = springRateRear;
                c.damperFront = damperFront; c.damperRear = damperRear;
                c.antiRollFront = antiRollFront; c.antiRollRear = antiRollRear;
                c.antiRollMaxForce = antiRollMaxForce;
                c.frontDriveShare = frontDriveShare;
                if (gearRatios != null) c.gearRatios = (float[])gearRatios.Clone();
            }

            /// <summary>
            /// Put back only the fields ApplySetup OWNS — the ones no derivation
            /// ever rewrites, so whatever is sitting in them is last race's tune
            /// and nothing else.
            ///
            /// The split matters and getting it backwards is silent. Restoring
            /// the whole struct before a re-capture would undo ScaleChassisToMass:
            /// buy a weight stage, and the freshly derived 40477 N/m spring gets
            /// overwritten by the 47100 the heavier car had, and that wrong
            /// number becomes the new baseline. Restoring NOTHING is the mirror
            /// failure: brakeFrontShare would snapshot last race's 65% as this
            /// race's "stock", and a +15% front bias would creep another 15%
            /// every time the player lined up.
            /// </summary>
            public void RestoreOwned(CarController c)
            {
                c.brakeFrontShare = brakeFrontShare;
                // NOT the tyre mus any more: ApplySpec writes them off the sheet
                // (2026-10-07), and restoring the last capture here latched the
                // FIRST car an instance was ever spec'd as onto every re-spec.
                c.maxSteerLowSpeedDeg = maxSteerLowSpeedDeg; c.steerRateDeg = steerRateDeg;
                c.restLength = restLength; c.cgHeight = cgHeight;
                c.downforceWeightFractionAtVmax = downforceWeightFractionAtVmax;
                c.downforceBalanceFront = downforceBalanceFront;
            }

            /// <summary>
            /// The range basis, built from the SNAPSHOT rather than from the
            /// live car.
            ///
            /// CarSetupBasis.FromController reads whatever is in the fields right
            /// now, and after one ApplySetup that is a tuned car — so deriving
            /// ranges from it would compound every setting on the second call.
            /// SetSetup after ApplySpec is exactly that second call, and it is on
            /// the normal path.
            /// </summary>
            public CarSetupBasis BasisFor(CarController c)
            {
                var b = CarSetupBasis.FromController(c);
                b.brakeDemandG = brakeDemandG; b.brakeFrontShare = brakeFrontShare;
                b.tireMuFront = tireMuFront; b.tireMuRear = tireMuRear;
                b.corneringStiffness = corneringStiffness;
                b.rawCorneringStiffness = rawCorneringStiffness;
                b.maxSteerLowSpeedDeg = maxSteerLowSpeedDeg; b.steerRateDeg = steerRateDeg;
                b.springRateFront = springRateFront; b.springRateRear = springRateRear;
                b.damperFront = damperFront; b.damperRear = damperRear;
                b.antiRollFront = antiRollFront; b.antiRollRear = antiRollRear;
                b.restLength = restLength; b.cgHeight = cgHeight;
                // The ride fence hangs off the SNAPSHOT height, not the live one.
                CarSetupBasis.SheetFences(ref b, c.activeSpec);
                b.frontDriveShare = frontDriveShare;
                b.downforceWeightFractionAtVmax = downforceWeightFractionAtVmax;
                b.downforceBalanceFront = downforceBalanceFront;
                if (gearRatios != null) b.gearRatios = gearRatios;
                // The two DERIVED fields, recomputed from the snapshot. Missing
                // these is the whole hole this method exists to plug and it is
                // easy to miss twice: FromController computed firstGearForceN
                // from the LIVE gearbox, so putting the baseline array back
                // above does not put the force back. A car on a short final
                // drive would then quote a preload range 30% too wide on the
                // second apply, and applying a setup twice would not equal
                // applying it once.
                b.fourWheelDrive = b.frontDriveShare > 0.01f && b.frontDriveShare < 0.99f;
                b.firstGearForceN = CarSetupBasis.FirstGearForceFor(
                    c.StockTorqueAtRPM(0.6f * c.redlineRPM), b.gearRatios,
                    b.finalDrive, b.drivetrainEfficiency, b.wheelRadius);
                return b;
            }
        }

        SetupBaseline setupBaseline;
        bool setupBaselineCaptured;

        /// <summary>The driver's own tune, already gated by the garage against
        /// the parts this car actually carries. Null on a standalone editor
        /// race, on every AI car, and on a stock car — and a null setup means
        /// the car behaves exactly as it did before this feature existed.
        /// </summary>
        public CarSetup activeSetup { get; private set; }

        /// <summary>
        /// Hand the car its setup. Safe either side of <see cref="ApplySpec"/>:
        /// before, it is stored and ApplySpec applies it at the end; after, it
        /// is applied immediately. Either way ApplySetup reads only the
        /// baseline, so calling this ten times cannot compound.
        /// </summary>
        public void SetSetup(CarSetup s)
        {
            activeSetup = s;
            if (setupBaselineCaptured) ApplySetup();
        }

        /// <summary>The basis this car's setup ranges are derived from. Anything
        /// outside this class that needs to evaluate a range against this car
        /// must use THIS and never CarSetupBasis.FromController — the live
        /// fields are a tuned car the moment ApplySetup has run once.</summary>
        public CarSetupBasis SetupRangeBasis => setupBaselineCaptured
            ? setupBaseline.BasisFor(this)
            : CarSetupBasis.FromController(this);

        /// <summary>
        /// Snapshot what the derivations produced, so ApplySetup has something
        /// honest to work from.
        ///
        /// NOT latched-once, unlike <see cref="tuneBaselineCaptured"/>, and the
        /// difference is the single easiest thing in this file to "fix" into a
        /// bug. ApplyTuneHandling latches because it writes the same fields it
        /// reads. This runs after ScaleChassisToMass, which re-derives every
        /// spring and bar from mass on every single ApplySpec — so a latched
        /// baseline would leave a lightened car's setup sitting on the heavy
        /// car's numbers.
        ///
        /// And the subtle half: restore the OWNED fields before capturing, and
        /// only those. Nothing upstream re-derives brakeFrontShare,
        /// maxSteerLowSpeedDeg, restLength, the tyre mus or the downforce
        /// fraction — ApplySetup wrote those itself last time round, so
        /// capturing them where they stand would snapshot the previous TUNE as
        /// the new "stock" and every setting would creep a little further every
        /// time a race loaded. See RestoreOwned for why the other half must NOT
        /// be restored.
        /// </summary>
        void CaptureSetupBaseline()
        {
            if (setupBaselineCaptured) setupBaseline.RestoreOwned(this);
            ApplyStageRide();
            setupBaseline.Capture(this);
            setupBaselineCaptured = true;
        }

        /// <summary>
        /// The part of a suspension build that is NOT a slider: how far the
        /// stage sits the car down. See CarTune.RideDropAtStage.
        ///
        /// Here rather than in <see cref="ApplyTuneHandling"/>, and the reason
        /// is the whole subtlety of this file. restLength and cgHeight are two
        /// of the fields ApplySetup OWNS, so <see cref="CaptureSetupBaseline"/>
        /// restores them from the previous snapshot before it captures. Written
        /// any earlier, a build bought between two races would be put straight
        /// back to the OLD stage's ride height and that would become the new
        /// baseline — the car would keep the height it had when the parts were
        /// fitted, for ever, with nothing on screen to say so.
        ///
        /// Latches its own stock pair for the same reason ApplyTuneHandling
        /// latches: it writes the fields it reads, and ApplySpec runs on every
        /// race load.
        /// </summary>
        void ApplyStageRide()
        {
            if (!stageRideCaptured)
            {
                stockRestLength = restLength;
                stockCgHeight = cgHeight;
                stageRideCaptured = true;
            }
            restLength = CarTune.RestLengthAtStage(stockRestLength, activeTune.suspension);
            cgHeight = CarTune.CgHeightAtStage(stockCgHeight, stockRestLength,
                                               activeTune.suspension);
            if (Body != null) Body.centerOfMass = CenterOfMassLocal;
        }

        bool stageRideCaptured;
        float stockRestLength, stockCgHeight;

        /// <summary>
        /// Write the setup onto the physics. Everything here is either a direct
        /// assignment onto a knob the model already had, or one of the four
        /// small new models in the region below — nothing rewrites an equation.
        /// </summary>
        void ApplySetup()
        {
            if (!setupBaselineCaptured) return;
            var b = setupBaseline;
            var s = activeSetup;

            // A car with no setup — or with one that is still entirely at
            // factory — is restored to exactly what the derivations produced and
            // then left alone. This is the guarantee that every AI car, every
            // standalone editor race and every stock car drives bit-for-bit as
            // it did before advanced tuning existed.
            //
            // The IsFactory half matters as much as the null half: the garage
            // sanitizes a setup on the way to EVERY race and never hands over
            // null, so a stock player car arrives here with an all-zero object,
            // not with nothing. Without this test the "no setup" path would be
            // the one path no player ever took.
            if (s == null || s.IsFactory)
            {
                b.Restore(this);
                camberFrontDeg = camberRearDeg = toeFrontDeg = toeRearDeg = 0f;
                // A factory LSD is the car as it left the factory (all 0 on an
                // open diff, so every other car is untouched).
                diffAccelLock = factoryDiffAccel;
                diffDecelLock = factoryDiffDecel;
                diffPreloadN = FactoryDiffPreloadN;
                if (weldedDiff) { diffAccelLock = 1f; diffDecelLock = 1f; diffPreloadN = 0f; }
                DeriveDownforce();
                if (Body != null) Body.centerOfMass = CenterOfMassLocal;
                return;
            }

            // The ranges are derived from the SNAPSHOT, never from the live car.
            // Reading the live fields here is what makes a setting compound on
            // the second call — and SetSetup after ApplySpec is a second call on
            // the ordinary path, not an edge case.
            var basis = b.BasisFor(this);

            // ---- tires and brakes ----
            var rPf = CarSetupRanges.Of(basis, SetupParam.TyrePressureFront);
            var rPr = CarSetupRanges.Of(basis, SetupParam.TyrePressureRear);
            float nF = CarSetupRanges.PressureNorm(rPf, s.tyrePressureFront);
            float nR = CarSetupRanges.PressureNorm(rPr, s.tyrePressureRear);

            // Peak grip is best AT the recommended pressure and falls off either
            // side of it — a crowned patch under-inflated, a rolled-under one
            // over. A parabola is the cheapest shape that is still honest, and
            // it makes the factory setting a real choice rather than a floor.
            tireMuFront = b.tireMuFront * (1f - PressureMuLoss * nF * nF);
            tireMuRear = b.tireMuRear * (1f - PressureMuLoss * nR * nR);
            // Carcass stiffness rises with pressure, and that IS the trade: a
            // harder tyre turns in sharper and holds less. Cornering stiffness
            // is per-car rather than per-axle, so it takes the mean — and the 13
            // ceiling is re-applied so no setup can breach the limit the whole
            // drift layer was established against.
            // Off the UNCLAMPED figure, clamped once here — see
            // ApplyTuneHandling. Clamping the stage first and then multiplying
            // meant a stage-3 car got the pressure penalty and none of the gain.
            corneringStiffness = Mathf.Min(
                b.rawCorneringStiffness * (1f + PressureStiffGain * (nF + nR)),
                CorneringStiffnessCap);

            brakeDemandG = b.brakeDemandG *
                CarSetupRanges.Of(basis, SetupParam.BrakePressure).Value(s.brakePressure);
            brakeFrontShare = CarSetupRanges.Of(basis, SetupParam.BrakeBalance).Value(s.brakeBalance);

            // ---- alignment ----
            maxSteerLowSpeedDeg = CarSetupRanges.Of(basis, SetupParam.SteerLock).Value(s.steerLock);
            steerRateDeg = CarSetupRanges.Of(basis, SetupParam.SteerRate).Value(s.steerRate);
            camberFrontDeg = CarSetupRanges.Of(basis, SetupParam.CamberFront).Value(s.camberFront);
            camberRearDeg = CarSetupRanges.Of(basis, SetupParam.CamberRear).Value(s.camberRear);
            toeFrontDeg = CarSetupRanges.Of(basis, SetupParam.ToeFront).Value(s.toeFront);
            toeRearDeg = CarSetupRanges.Of(basis, SetupParam.ToeRear).Value(s.toeRear);

            // ---- springs and dampers ----
            springRateFront = CarSetupRanges.Of(basis, SetupParam.SpringFront).Value(s.springFront);
            springRateRear = CarSetupRanges.Of(basis, SetupParam.SpringRear).Value(s.springRear);
            damperFront = CarSetupRanges.Of(basis, SetupParam.DamperFront).Value(s.damperFront);
            damperRear = CarSetupRanges.Of(basis, SetupParam.DamperRear).Value(s.damperRear);
            antiRollFront = CarSetupRanges.Of(basis, SetupParam.ArbFront).Value(s.arbFront);
            antiRollRear = CarSetupRanges.Of(basis, SetupParam.ArbRear).Value(s.arbRear);

            // Ride height has to move the CENTRE OF GRAVITY or it means nothing:
            // rest length alone changes only available travel and where the
            // wheel is drawn, because static compression is mg/4k either way.
            // Moving the CG makes the lower car transfer less weight through the
            // AddForceAtPosition physics that is already there — real physics for
            // one line, and no new equation anywhere.
            restLength = CarSetupRanges.Of(basis, SetupParam.RideHeight).Value(s.rideHeight);
            cgHeight = Mathf.Max(0.30f, b.cgHeight + (restLength - b.restLength));
            if (Body != null) Body.centerOfMass = CenterOfMassLocal;

            // ---- differential ----
            if (weldedDiff)
            {
                // A weld is not a setting. It is fully locked both ways, and it
                // KEEPS its separate wheelspin gain: a weld also drags the inside
                // wheel round a corner, which a plate pack does not do.
                diffAccelLock = 1f; diffDecelLock = 1f; diffPreloadN = 0f;
            }
            else
            {
                diffAccelLock = CarSetupRanges.Of(basis, SetupParam.DiffAccel).Value(s.diffAccel);
                diffDecelLock = CarSetupRanges.Of(basis, SetupParam.DiffDecel).Value(s.diffDecel);
                diffPreloadN = CarSetupRanges.Of(basis, SetupParam.DiffPreload).Value(s.diffPreload);
            }
            if (basis.fourWheelDrive)
                frontDriveShare = CarSetupRanges.Of(basis, SetupParam.DriveSplit).Value(s.driveSplit);

            // ---- gearing ----
            ApplyGearing(b, basis, s);

            // ---- aero ----
            downforceWeightFractionAtVmax =
                CarSetupRanges.Of(basis, SetupParam.AeroLevel).Value(s.aeroLevel);
            downforceBalanceFront =
                CarSetupRanges.Of(basis, SetupParam.AeroBalance).Value(s.aeroBalance);
            DeriveDownforce();
            // NOT DeriveDrag(). Drag is solved from the STOCK torque so it stays
            // a property of the body — re-solving it after a short final drive
            // would quietly hand the car back the top speed the short gearing was
            // supposed to cost it. A short final drive should hit the limiter
            // below vmax. That is what a short final drive IS.
        }

        void ApplyGearing(in SetupBaseline b, in CarSetupBasis basis, CarSetup s)
        {
            if (b.gearRatios == null || b.gearRatios.Length == 0) return;
            int n = b.gearRatios.Length;
            // Read the caller's array, never grow it. SetSetup takes no
            // ownership of the object it is handed, and today it happens to be
            // a Sanitize clone — but a caller that passed the SAVE's own setup
            // would have the race scene writing into the player's file.

            // The final drive is applied as a SCALE on every gear, never by
            // writing finalDrive. BuildGearRatios solves for the PRODUCT
            // ratio*finalDrive and every consumer uses that product, so the
            // field cancels out of its own definition — writing it does exactly
            // nothing, in either order. LifeSimSelfTest asserts that a final
            // drive setting actually moves first gear, which is the only thing
            // standing between this screen and a slider that does nothing.
            var rFd = CarSetupRanges.Of(basis, SetupParam.FinalDrive);
            float fdScale = rFd.def > 1e-3f ? rFd.Value(s.finalDriveScale) / rFd.def : 1f;

            var outv = new float[n];
            for (int g = 0; g < n; g++)
            {
                var rg = CarSetupRanges.Of(basis, CarSetupTable.GearParam(g));
                float t = s.gear != null && g < s.gear.Length ? s.gear[g] : 0f;
                outv[g] = rg.Value(t) * fdScale;
            }
            // Keep the box strictly descending whatever the player asked for. A
            // second gear taller than first is a car that cannot pull away, and
            // the gearbox's upshift logic assumes the order.
            for (int g = 1; g < n; g++)
                outv[g] = Mathf.Min(outv[g], outv[g - 1] * GearMinStep);
            gearRatios = outv;
        }

        /// <summary>
        /// The gearbox a setup actually produces, without applying it. The setup
        /// screen needs this because the clamp above is REACHABLE by the most
        /// obvious edit on the page — every gear shape has a top pair close
        /// enough together that a +20% trim on the taller one gets cut — and a
        /// row that prints a ratio the car will not use is a lying row.
        /// </summary>
        public static float[] TunedRatios(in CarSetupBasis basis, CarSetup s)
        {
            if (basis.gearRatios == null || basis.gearRatios.Length == 0 || s == null)
                return basis.gearRatios;
            int n = basis.gearRatios.Length;
            var rFd = CarSetupRanges.Of(basis, SetupParam.FinalDrive);
            float fdScale = rFd.def > 1e-3f ? rFd.Value(s.finalDriveScale) / rFd.def : 1f;
            var outv = new float[n];
            for (int g = 0; g < n; g++)
            {
                var p = CarSetupTable.GearParam(g);
                outv[g] = CarSetupRanges.Of(basis, p).Value(s.Get(p)) * fdScale;
            }
            for (int g = 1; g < n; g++)
                outv[g] = Mathf.Min(outv[g], outv[g - 1] * GearMinStep);
            return outv;
        }

        /// <summary>
        /// The steer rotation for wheel <paramref name="i"/>, static toe
        /// included.
        ///
        /// Extracted because there were two copies of this line — one in
        /// RefreshSlipAngles and one in TireForces — and toe would have had to
        /// be added to both. Two expressions that must stay identical, will not.
        ///
        /// Mount order is FL, FR, RL, RR and the LEFT wheels are the -halfTrack
        /// ones, so left takes +toe to point its nose at the centreline.
        /// POSITIVE IS TOE-IN.
        /// </summary>
        Quaternion SteerRotFor(int i)
        {
            float a = SteerDegFor(i);
            return a == 0f ? Quaternion.identity : Quaternion.AngleAxis(a, transform.up);
        }

        /// <summary>The angle behind <see cref="SteerRotFor"/>, so the wheel
        /// VISUAL can use the same number without building a world-space
        /// quaternion and unpicking it again.</summary>
        float SteerDegFor(int i)
        {
            bool front = i < 2;
            float toe = (front ? toeFrontDeg : toeRearDeg) * ((i == 0 || i == 2) ? 1f : -1f);
            return (front ? steerAngleDeg : 0f) + toe;
        }

        /// <summary>
        /// Static camber, as an axle grip multiplier that flips sign with roll.
        ///
        /// Nothing in this model carries a wheel roll angle, and inventing one
        /// would mean a real tyre model — which this game is explicitly not.
        /// What a camber setting DOES is trade straight-line contact patch for
        /// cornering contact patch, and the roll that makes that trade pay is
        /// already being measured one function upstream for the anti-roll bars.
        /// So: cost it always, pay it back in proportion to how hard this axle
        /// is actually rolled.
        ///
        /// At -2.0 deg that is -2.4% of grip on a straight and +3.2% net at the
        /// limit, breaking even around 0.4 g. The whole span stays inside +-5%,
        /// which keeps camber a setup decision and not a power-up. Positive
        /// camber is offered and is simply worse everywhere, as it should be.
        /// </summary>
        float CamberMu(bool front)
        {
            float camDeg = front ? camberFrontDeg : camberRearDeg;
            if (camDeg > -1e-4f && camDeg < 1e-4f) return 1f;
            int l = front ? 0 : 2, r = front ? 1 : 3;
            float roll = Mathf.Clamp01(
                Mathf.Abs(suspensionCompression[l] - suspensionCompression[r]) / CamberRollRef);
            float c = -camDeg;
            // The straight-line term is a LOSS only. Without the Max, positive
            // camber came out as a small free grip bonus on a flat car — which
            // is a slider documented as pure downside quietly paying out for the
            // whole of a drag run.
            return Mathf.Max(0.85f,
                1f - CamberStraightLoss * Mathf.Max(0f, c) + CamberRollGain * c * roll);
        }
        /// <summary>Compression difference the camber trade is measured against.
        /// At the reference chassis 1.0 g of lateral puts about 42 mm across the
        /// front axle, so the full camber benefit arrives right at the limit.
        /// </summary>
        const float CamberRollRef = 0.040f;
        const float CamberStraightLoss = 0.012f;   // per degree, going straight
        const float CamberRollGain = 0.028f;       // per degree, at full roll

        /// <summary>
        /// How one wheel's share of its axle's drive torque is decided.
        ///
        /// An open differential splits evenly whatever the wheels are doing; a
        /// locked one feeds the wheel with the load on it, which is the whole
        /// reason to fit one. Pure function of three numbers so the self-test
        /// can pin it without a physics step — and so the "an open diff is
        /// bit-for-bit the car we shipped" guarantee is checkable rather than
        /// argued.
        /// </summary>
        public static float DiffShare(float loadShare, float evenShare, float lockT) =>
            Mathf.Lerp(evenShare, loadShare, Mathf.Clamp01(lockT));

        /// <summary>Peak grip lost at the far end of the pressure range. A real
        /// pressure sweep moves peak mu 5-10% over 10 psi; 8% over the full
        /// span keeps setup as fine-tuning and never a power-up.</summary>
        const float PressureMuLoss = 0.08f;
        /// <summary>Cornering stiffness gained per unit of normalised pressure,
        /// per axle. About +-10% across the full span.</summary>
        const float PressureStiffGain = 0.05f;
        /// <summary>The most two adjacent gears may be squeezed together before
        /// the clamp bites. Anything closer is not a gearbox.</summary>
        public const float GearMinStep = 0.97f;

        /// <summary>
        /// Re-scale every load-bearing suspension figure to the new mass.
        ///
        /// Springs, dampers, anti-roll rates and the force caps were all tuned
        /// against the RX-7's 1280 kg. Applying a spec without rescaling them
        /// leaves a 950 kg hatchback on springs 35% too stiff (it skates, because
        /// the wheels barely load) and a 1700 kg GT on springs too soft (it
        /// wallows and rolls onto its outside tire). Both read to the player as
        /// the car swinging around unpredictably rather than as a spring rate.
        ///
        /// Ratios are held to the reference car, so this is a scale, not a
        /// retune: the FD still gets exactly the numbers it was tuned with.
        /// </summary>
        /// <summary>
        /// The reference chassis every car's rates are scaled from: the RX-7 FD
        /// this project's handling was established against.
        ///
        /// Public because the garage has to quote a spring rate for a car that
        /// has no CarController in the scene — the menu lives two scene loads
        /// away from the physics. Same rule <see cref="CarTune"/> opens with: if
        /// the shop screen and the stopwatch keep two copies of what a number
        /// is, they will disagree, and nobody will find it for weeks.
        /// </summary>
        public const float ChassisRefMass = 1280f;
        public const float SpringFrontRef = 47100f;
        public const float SpringRearRef = 35300f;
        public const float DamperFrontRef = 4000f;
        public const float DamperRearRef = 3400f;
        public const float AntiRollFrontRef = 16000f;
        public const float AntiRollRearRef = 12000f;

        /// <summary>
        /// The fields ApplySpec does NOT rewrite, as constants the garage can
        /// read. Each one must stay equal to the field initialiser above it — a
        /// value that drifts here quotes a range the race scene will not honour,
        /// which is the exact failure mode the fence exists to prevent. Pinned
        /// by the self-test rather than by hoping.
        /// </summary>
        public const float DefaultBrakeDemandG = 0.9f;
        /// <summary>0.66, up from 0.60. With the load-sensitive term in
        /// TireForces this puts both axles at about the same fraction of their
        /// own friction circle at full pedal, so the car brakes STRAIGHT. The
        /// garage's BrakeBalance range is this +/- 0.15, so a player who wants
        /// the loose car can still dial 51% front.</summary>
        public const float DefaultBrakeFrontShare = 0.66f;
        /// <summary>Front 1.00 / rear 1.05 (was 1.01 / 1.03). A 2% stagger
        /// is inside the noise of one wheel finding the verge; 5% means the
        /// front reliably lets go first, which is understeer at the limit —
        /// the stable end of the car goes wide and the driver lifts. The
        /// rear's engine-braking penalty on a descent used to be larger than
        /// this stagger, which flipped the car to oversteer whenever the road
        /// went downhill in gear.</summary>
        public const float DefaultTireMuFront = 1.000f;
        public const float DefaultTireMuRear = 1.050f;
        public const float DefaultCorneringStiffness = 11.0f;

        // ---- TYRE LOAD SENSITIVITY (2026-10-07, the owner: "Yes") ----------
        // The tyre used to be LINEAR in load (circle = mu x Fz, C = cs x Fz),
        // so moving load between wheels never changed what an axle could hold
        // and every car balanced like the FD at the limit, whatever its weight
        // split (22 cars at +1.4..+2.2 deg). A real tyre's friction falls as
        // its load rises. Here a wheel's load is read against the mean of the
        // grounded wheels (so downforce and a dip or crest, which load all four
        // together, move nothing) and the tyre uses Fz x LoadMuFactor(Fz /
        // mean) for BOTH its friction circle and its cornering stiffness - the
        // whole curve scales, the slip it peaks at does not:
        //   - a front-heavy car's front tyres run above the mean and push;
        //     a rear-engined car's rears run above it and the tail is livelier;
        //   - the axle carrying more of the roll couple (springs AND bars -
        //     the bars now feed the tyre loads) loses more grip, so the roll
        //     split finally moves the balance, as it does on a real car.

        /// <summary>Friction lost per unit of load over the mean: 8% from the
        /// mean load to double it (a real tyre loses 5-15%). 0.10 put the
        /// Stratos at 15.3 deg of body slip in P's 70 mph lane change (12.5
        /// before), 0.15 the A310 and Elise too; 0.08 keeps every surveyed
        /// car under 15 (HandlingPlayCheck P, 2026-10-07).</summary>
        public static float TyreLoadSensitivity = 0.08f;
        /// <summary>The base friction re-calibrated for the load transfer it now
        /// pays: the tuned FD (50:50) holds the same skidpad g as before
        /// (HandlingPlayCheck P, 2026-10-07, at 0.08: 1.33 g, +1.8 -> +2.0 deg
        /// at the first limit; at 0.10 a gain of 1.00 gave 1.28 g and 1.10
        /// gave 1.37). Friction circle
        /// only - the cornering stiffness is untouched, so the FD's response
        /// below the limit does not move.</summary>
        public static float TyreLoadGain = 1.05f;
        /// <summary>Calibration switch (HandlingPlayCheck "lgc"): the gain on the
        /// cornering stiffness as well as the circle.</summary>
        public static bool TyreLoadGainOnStiffness = false;
        /// <summary>Calibration switch (HandlingPlayCheck "nobar"): false puts
        /// the anti-roll bars back to pushing the body only, not the tyre loads.</summary>
        public static bool ArbFeedsTyreLoads = true;

        /// <summary>The share of its load a tyre can use at
        /// <paramref name="loadRatio"/> x the mean wheel load.</summary>
        public static float LoadMuFactor(float loadRatio) =>
            Mathf.Clamp(1f - TyreLoadSensitivity * (loadRatio - 1f),
                        1f - 2f * TyreLoadSensitivity, 1f + TyreLoadSensitivity);

        /// <summary>An axle's tyres at rest on a car with this weight share on
        /// that axle (a wheel carries 2 x share of the mean): 1 on a 50:50
        /// car. The AI's grip read (AIGrip.NominalMu) takes it.</summary>
        public static float StaticAxleMuFactor(float axleWeightShare) =>
            LoadMuFactor(2f * axleWeightShare);
        public const float DefaultRestLength = 0.30f;
        /// <summary>The suspension mounts' height in the car frame (m).</summary>
        public const float DefaultMountHeight = 0.55f;
        public const float DefaultCgHeight = 0.465f;
        public const float DefaultMaxSteerLowSpeedDeg = 34f;
        /// <summary>9, down from 12, and the speed it is reached at 50 m/s,
        /// down from 55. A neutral-steer car at 40 m/s reaches its cornering
        /// limit at about 1 degree of road wheel; 18 degrees of lock there
        /// meant 94% of the stick was past the limit, and every adjustment
        /// was a demand for more than the tyres had — "every adjustment to
        /// steering made the car want to go sideways". Black Box cars take
        /// most of the lock away at speed for exactly this reason. Low-speed
        /// lock is untouched; hairpins keep their 34.</summary>
        public const float DefaultMaxSteerHighSpeedDeg = 9f;
        public const float DefaultSteerSpeedFalloff = 50f;
        public const float DefaultMaxSteerDriftDeg = 45f;
        public const float DefaultSteerRateDeg = 260f;
        public const float DefaultSteerRateDriftDeg = 400f;
        public const float DefaultDownforceWeightFraction = 0.70f;
        public const float DefaultDrivetrainEfficiency = 0.88f;
        public const float DefaultFinalDrive = 4.10f;

        void ScaleChassisToMass()
        {
            // A suspension stage is springs and dampers, not only a height
            // (2026-12-22; CarTune.SpringAtStage). Bought stages only: a race
            // car's springs are its sheet's (BoughtOf zeroed them above).
            var ch = StockChassisOf(activeSpec, massKg, activeTune.suspension);
            springRateFront = ch.springF;
            springRateRear = ch.springR;
            damperFront = ch.damperF;
            damperRear = ch.damperR;
            antiRollFront = ch.arbF;
            antiRollRear = ch.arbR;

            staticWheelLoad = massKg * 9.81f * 0.25f;
            // Half the static load, same relationship the reference used; each
            // axle scales it by its own share of the weight (SuspensionAndLoads).
            antiRollMaxForce = staticWheelLoad * 2f;
        }

        // ================= TO SPEC chassis (2026-10-07) ======================
        // The owner: "I want everything to spec." Every car used to run the
        // FD's chassis scaled by mass: 50:50, the FD's 4.8 / 3.6 kgf/mm, its
        // grip. These read the sheet (tools/bake_spec_handling.py) and are
        // public static so the garage (CarSetupRanges) quotes the same car.
        // A spec with nothing baked, and the built-in car, get exactly the old
        // reference chassis.

        /// <summary>kgf/mm to N/m.</summary>
        public const float KgfPerMm = 9806.65f;
        /// <summary>The tuned FD's grip modifier, both axles: it keeps
        /// DefaultTireMuFront / Rear exactly and every car scales from it.</summary>
        public const float GripModifierRef = 96f;
        /// <summary>How far each axle sits down on its springs at rest, m: the
        /// mean of the reference FD's two static sags (front 0.067, rear 0.089
        /// - it squatted 2 cm at the tail). The spring PRELOAD holds every car
        /// there whatever its rate and load, so a soft, front-heavy car does not
        /// sit on its nose and the shell keeps the height it was fitted at.</summary>
        /// <summary>Where every hub hangs at stock ride, car frame (m): the
        /// mounts, less the rest length, plus the preloaded sag - whatever the
        /// tyre (the ray is rest + r long, so the ROAD moves instead). The
        /// sheet's rake splits about it per axle. CarBody seats the shell on
        /// it (CarBody.Lifted).</summary>
        public const float StockHubRest = DefaultMountHeight - DefaultRestLength + StaticSagRef;
        public const float StaticSagRef = 0.5f * (ChassisRefMass * 9.81f * 0.25f / SpringFrontRef +
                                                  ChassisRefMass * 9.81f * 0.25f / SpringRearRef);
        /// <summary>The reference's front share of ROLL stiffness above its
        /// front share of weight (57.2% on 50:50). Each car carries the same
        /// margin over its own split - a front-heavy car is stiffer at the
        /// front, a rear-engined one at the rear - which keeps the balance
        /// each car's anti-roll bars give in the same family as the FD's.</summary>
        public const float RollShareOverWeight =
            (SpringFrontRef * 0.5f + AntiRollFrontRef) /
            (SpringFrontRef * 0.5f + AntiRollFrontRef + SpringRearRef * 0.5f + AntiRollRearRef) - 0.5f;
        /// <summary>A bar never drops below this share of the reference bar
        /// scaled to the car's mass (a stiff-sprung car would otherwise
        /// solve to no bar at all at one end).</summary>
        public const float AntiRollFloorShare = 0.25f;
        /// <summary>The tyre's own vertical rate, N/m, in series with a
        /// PRELOADED spring: the contact force builds over a centimetre or so
        /// of tyre instead of stepping to the preload the instant a ray
        /// touches (no chatter on a lifting inside wheel).</summary>
        public const float TyreVerticalRate = 200000f;
        /// <summary>The drift injector's lever arm as a share of the wheelbase.
        /// It read weightDistFront, which was 0.5 for every car; pinned there
        /// so the drift ASSIST feels as it did, while the real centre of mass
        /// now does the physics.</summary>
        public const float InjectorArmShare = 0.5f;
        /// <summary>The reference's damping ratio per axle - kept for every car
        /// as its rates and corner masses change.</summary>
        public static readonly float DampingRatioFront =
            DamperFrontRef / (2f * Mathf.Sqrt(SpringFrontRef * ChassisRefMass * 0.25f));
        public static readonly float DampingRatioRear =
            DamperRearRef / (2f * Mathf.Sqrt(SpringRearRef * ChassisRefMass * 0.25f));

        public struct Chassis { public float springF, springR, damperF, damperR, arbF, arbR; }

        public static float WeightDistFrontOf(CarSpec spec) =>
            spec != null && spec.wdFront > 0 ? Mathf.Clamp(spec.wdFront / 100f, 0.30f, 0.70f) : 0.5f;
        public static float TireMuFrontOf(CarSpec spec) =>
            spec != null && spec.gripF > 0 ? DefaultTireMuFront * spec.gripF / GripModifierRef : DefaultTireMuFront;
        public static float TireMuRearOf(CarSpec spec) =>
            spec != null && spec.gripR > 0 ? DefaultTireMuRear * spec.gripR / GripModifierRef : DefaultTireMuRear;
        /// <summary>Front sits this much LOWER than the rear at rest, m: the
        /// sheet's stock height F/R difference. 0 for all but a handful.</summary>
        public static float RideRakeOf(CarSpec spec) =>
            spec != null && spec.rideFMm > 0 && spec.rideRMm > 0
                ? Mathf.Clamp((spec.rideRMm - spec.rideFMm) * 0.001f, -0.04f, 0.04f) : 0f;
        /// <summary>GT4's accel / decel LSD figures as this diff model's lock
        /// share (GT4 runs them 5..60, race cars to 80).</summary>
        public static float FactoryDiffAccelOf(CarSpec spec) =>
            spec != null ? Mathf.Clamp01(spec.lsdAccel / 100f) : 0f;
        public static float FactoryDiffDecelOf(CarSpec spec) =>
            spec != null ? Mathf.Clamp01(spec.lsdDecel / 100f) : 0f;
        /// <summary>GT4's initial torque (kgf.m, between the two wheels) as a
        /// clamp force at the contact patch, N.</summary>
        public static float FactoryDiffPreloadOf(CarSpec spec, float driveRadius) =>
            spec != null && spec.lsdInit > 0 ? spec.lsdInit * 9.80665f / Mathf.Max(0.2f, driveRadius) : 0f;

        /// <summary>The chassis at a suspension stage (0 = stock). The stage
        /// stiffens the springs and the dampers; the bars then make up the same
        /// front : rear roll split as before, so a stiffer car keeps its
        /// balance and only moves less.</summary>
        public static Chassis StockChassisOf(CarSpec spec, float massKg, int suspStage = 0)
        {
            float scale = massKg / ChassisRefMass;
            float wdF = WeightDistFrontOf(spec);
            var ch = new Chassis
            {
                springF = spec != null && spec.springF > 0f ? spec.springF * KgfPerMm : SpringFrontRef * scale,
                springR = spec != null && spec.springR > 0f ? spec.springR * KgfPerMm : SpringRearRef * scale,
            };
            if (suspStage > 0)
            {
                ch.springF = CarTune.SpringAtStage(ch.springF, massKg * wdF * 0.5f, suspStage);
                ch.springR = CarTune.SpringAtStage(ch.springR, massKg * (1f - wdF) * 0.5f, suspStage);
            }
            // The same damping RATIO as the reference, on each axle's own rate
            // and corner mass (for the reference itself this is DamperRef x scale).
            ch.damperF = DampingRatioFront * 2f * Mathf.Sqrt(ch.springF * massKg * wdF * 0.5f);
            ch.damperR = DampingRatioRear * 2f * Mathf.Sqrt(ch.springR * massKg * (1f - wdF) * 0.5f);
            if (suspStage > 0) { ch.damperF *= CarTune.DamperStageMult(suspStage); ch.damperR *= CarTune.DamperStageMult(suspStage); }
            // ROLL: the reference's total roll stiffness at this mass (springs
            // and bars, each axle t^2 (k/2 + bar)), with the springs now the
            // sheet's, split front:rear at the car's weight split plus the
            // reference's margin. The bars make up the split.
            float tF = spec != null && spec.trackFMm > 0 ? spec.trackFMm * 0.001f : 1.46f;
            float tR = spec != null && spec.trackRMm > 0 ? spec.trackRMm * 0.001f : tF;
            float total = tF * tF * (ch.springF * 0.5f + AntiRollFrontRef * scale) +
                          tR * tR * (ch.springR * 0.5f + AntiRollRearRef * scale);
            float share = Mathf.Clamp(wdF + RollShareOverWeight, 0.30f, 0.80f);
            ch.arbF = Mathf.Max(AntiRollFloorShare * AntiRollFrontRef * scale,
                                share * total / (tF * tF) - ch.springF * 0.5f);
            ch.arbR = Mathf.Max(AntiRollFloorShare * AntiRollRearRef * scale,
                                (1f - share) * total / (tR * tR) - ch.springR * 0.5f);
            return ch;
        }

        /// <summary>The sheet's ride rake, m (see RideRakeOf).</summary>
        [System.NonSerialized] public float rideRakeM;
        /// <summary>The factory LSD's lock shares (0 = an open diff).</summary>
        [System.NonSerialized] public float factoryDiffAccel, factoryDiffDecel;
        public float FactoryDiffPreloadN => FactoryDiffPreloadOf(activeSpec, wheelRadius);
        /// <summary>Static load on ONE wheel of an axle, N.</summary>
        float StaticWheelLoadOf(bool front) =>
            massKg * 9.81f * 0.5f * (front ? weightDistFront : 1f - weightDistFront);

        /// <summary>
        /// The top speed of this car AS BUILT, m/s: the stock figure times the
        /// power build's percentage (<see cref="CarSpec.BuildTopSpeedMps"/>).
        /// The gearbox is anchored to it and <see cref="DeriveDrag"/> solves the
        /// body to balance at it, so it is the speed the car actually reaches on
        /// its own gearing. <see cref="topSpeedMps"/> stays the STOCK figure,
        /// which the aero and the steering scale from. A car nobody has spec'd
        /// (the built-in RX-7) reads its own serialized top speed.
        /// </summary>
        public float BuildTopSpeedMps => buildTopSpeed > 1f ? buildTopSpeed : topSpeedMps;
        [System.NonSerialized] float buildTopSpeed;
        /// <summary>The rpm top gear puts the engine at, at
        /// <see cref="BuildTopSpeedMps"/>: its power peak. 0 until spec'd.</summary>
        [System.NonSerialized] public float topSpeedAnchorRPM;

        /// <summary>
        /// Pick the drag coefficient that makes the car top out at its build's
        /// top speed: there the tractive effort in top gear, with the engine at
        /// its power peak, exactly balances drag plus rolling resistance.
        ///
        /// THE BUILT engine's torque, blower and all (2026-09-21). It used to be
        /// the stock torque with the power stage divided back out, so that drag
        /// stayed "a property of the body" and a build went faster the honest
        /// way — by the cube root of its power. Honest, and unbounded: add the
        /// tuning page's long gearing and nothing stopped a built car running
        /// on past 300 mph. The rule now is the owner's — a build adds a
        /// percentage to the stock figure — and this is where it is enforced:
        /// the car is solved to reach exactly that, and because top gear sits on
        /// the power peak, no gearing it can be given does better.
        /// </summary>
        void DeriveDrag()
        {
            float vmax = BuildTopSpeedMps;
            if (vmax < 5f || gearRatios == null || gearRatios.Length == 0) return;
            float topRatio = gearRatios[gearRatios.Length - 1];
            float wheelRpm = vmax / (2f * Mathf.PI * wheelRadius) * 60f;
            float rpmAtVmax = Mathf.Min(wheelRpm * topRatio * finalDrive, revLimitRPM);
            float force = GetTorqueAtRPM(rpmAtVmax)
                          * topRatio * finalDrive * drivetrainEfficiency / wheelRadius;
            float net = force - rollingResistance;
            // A car geared so it cannot reach its own quoted top speed would
            // otherwise ask for negative drag. Keep a floor rather than let the
            // car accelerate forever.
            dragCoefficient = net > 1f
                ? net / (vmax * vmax)
                : 0.30f;
        }

        /// <summary>
        /// THE SPEED THIS CAR, AS BUILT AND GEARED RIGHT NOW, CAN REACH on a
        /// level road. On the car's own gearbox that is
        /// <see cref="BuildTopSpeedMps"/> to within a rounding step; the driver's
        /// gearing can only take a little off it (or, on an engine whose power
        /// curve is flat round its peak, add a percent or two).
        ///
        /// The speedometer is scaled from it. The dial used to be scaled from
        /// the sheet figure plus 8%, and a full engine build cleared that by
        /// far more: the owner's RUF CTR — 469 hp, 797 built, final drive
        /// lengthened — sat with the needle against the 280 end stop and the
        /// owner asked whether the speeds were accurate. (They were not: see
        /// <see cref="DeriveDrag"/> and tools/bake_topspeed.py.)
        ///
        /// For each gear: the fastest speed under the limiter's cut at which
        /// the engine still out-pulls drag and rolling resistance, walked down
        /// from the limiter in 0.5 m/s steps; the best gear wins (a box geared
        /// long enough makes that fifth, not sixth). The car's own
        /// <see cref="GetTorqueAtRPM"/>, so the power stage and the blower are
        /// in it; the fault multipliers are not — a dial does not re-mark
        /// itself because a plug lead came off. Solved on demand and memoised
        /// on the inputs, because the cluster asks every frame.
        /// </summary>
        public float ReachableTopSpeedMps
        {
            get
            {
                if (gearRatios == null || gearRatios.Length == 0 || wheelRadius <= 0.01f)
                    return BuildTopSpeedMps;
                float key = dragCoefficient * 31f + gearRatios[gearRatios.Length - 1] * 17f +
                            finalDrive * 13f + wheelRadius * 7f + revLimitRPM * 0.001f +
                            GetTorqueAtRPM(redlineRPM) * 0.01f + gearRatios.Length;
                if (Mathf.Approximately(key, reachKey)) return reachMps;
                reachKey = key;

                float best = 0f;
                float mpsPerRpm = 2f * Mathf.PI * wheelRadius / 60f;
                for (int g = 0; g < gearRatios.Length; g++)
                {
                    float overall = Mathf.Abs(gearRatios[g]) * finalDrive;
                    if (overall < 1e-3f) continue;
                    // 50 rpm under the limit is where TireForces cuts the torque.
                    float vLimiter = (revLimitRPM - 50f) / overall * mpsPerRpm;
                    for (float v = vLimiter; v > best; v -= 0.5f)
                    {
                        float rpm = v / mpsPerRpm * overall;
                        float force = GetTorqueAtRPM(rpm) * overall * drivetrainEfficiency / wheelRadius;
                        if (force >= dragCoefficient * v * v + rollingResistance) { best = v; break; }
                    }
                }
                reachMps = best > 1f ? best : BuildTopSpeedMps;
                return reachMps;
            }
        }
        float reachKey = float.NaN, reachMps;

        /// <summary>
        /// Solve the downforce coefficient from the weight fraction: the force
        /// law is k*v^2, so k = fraction * m * g / vmax^2.
        ///
        /// Downforce is applied to the BODY, not straight into the friction
        /// circle, so it reaches grip the honest way — it compresses the springs,
        /// which raises wheel load, which widens the circle. That also means it
        /// costs ride height, which is why the fraction stays well under 1.
        /// </summary>
        void DeriveDownforce()
        {
            float vmax = Mathf.Max(topSpeedMps, 10f);
            downforceCoefficient = downforceWeightFractionAtVmax * massKg * 9.81f / (vmax * vmax);
            // Split per axle so an aero balance means something. Kept as two
            // derived coefficients rather than a runtime multiply, because
            // AeroForces runs every tick and this runs once per spec.
            downforceFrontCoef = downforceCoefficient * downforceBalanceFront;
            downforceRearCoef = downforceCoefficient * (1f - downforceBalanceFront);
        }
        float downforceFrontCoef, downforceRearCoef;

        /// <summary>Downforce as a fraction of weight at a road speed, for a
        /// car that carries <paramref name="fractionAtVmax"/> at its top speed:
        /// the v^2 law <see cref="DeriveDownforce"/> solves. Static so the
        /// self-test can pin the FD's 30 and 50 m/s figures quoted on the
        /// field — a tuning pass that moves the fraction sees what moved.</summary>
        public static float DownforceFractionAt(float fractionAtVmax, float speedMps, float vmaxMps) =>
            fractionAtVmax * (speedMps * speedMps) / Mathf.Max(vmaxMps * vmaxMps, 1f);

        /// <summary>Lateral tire force. Ported 1:1 from tire.ts tireCurve().</summary>
        static float TireCurve(float slip, float C)
        {
            float sMag = Mathf.Abs(slip);
            if (sMag <= SlipPeak) return -C * slip;
            float peakF = C * SlipPeak;
            float t = Mathf.Min(1f, (sMag - SlipPeak) / (Mathf.PI / 2f - SlipPeak));
            return -Mathf.Sign(slip) * peakF * (1.0f - 0.65f * t);
        }

        /// <summary>Longitudinal capacity cut when sliding. From tire.ts.</summary>
        static float CombinedSlipFactor(float slipMag)
        {
            if (slipMag <= SlipPeak) return 1.0f;
            float t = Mathf.Min(1f, (slipMag - SlipPeak) / (Mathf.PI / 2f - SlipPeak));
            return 1.0f - 0.7f * t;
        }

        float wheelsDrawnAt = -1f;
        /// <summary>Wheel i's turn as the replay keeps it: its own mesh's angle, -180..180 (the left ones run backwards).</summary>
        public float WheelMeshDeg(int i) => (float)System.Math.IEEERemainder(wheelRollAngle[i] * (i % 2 == 0 ? -1 : 1), 360.0);

        /// <summary>
        /// The wheels between two physics steps. The body is interpolated from
        /// picture to picture and the wheels were not: at 45 or 144 pictures a
        /// second they stood for one and jumped for the next. Drawn only; the
        /// angle itself is the step's (UpdateWheelVisuals).
        /// </summary>
        void Update()
        {
            if (WheelTurn136) return;
            float step = Time.fixedDeltaTime;
            if (Time.fixedTime - wheelsDrawnAt > step * 1.5f) return;   // (a car held still is not stepped)
            float since = Mathf.Clamp(Time.time - Time.fixedTime, 0f, step);
            for (int i = 0; i < 4 && i < wheelMeshes.Length; i++)
            {
                if (wheelMeshes[i] == null) continue;
                float rate = drawnMps[i] / WheelRadiusOf(i) * Mathf.Rad2Deg;
                wheelMeshes[i].localRotation = Quaternion.Euler((float)((wheelRollAngle[i] + rate * since) % 360.0) * (i % 2 == 0 ? -1f : 1f), 0f, 0f);
            }
        }

        void FixedUpdate()
        {
            // First thing in the step: the ghost filter judges this step's
            // contacts against the pose the solver is about to use and the
            // box's size as CarBody last set it.
            long asked = AskTimed ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
            GhostContactFilter.Publish(ghostBox);
            StepVelocity = Body.linearVelocity;
            PublishStand();
            if (AskTimed) AskTicks += System.Diagnostics.Stopwatch.GetTimestamp() - asked;
            float dt = Time.fixedDeltaTime;
            SweepOrLook(dt);
            Vector3 vel = Body.linearVelocity;
            forwardSpeed = Vector3.Dot(vel, transform.forward);
            speedKmh = vel.magnitude * 3.6f;

            UpdateImpactGrace(dt);
            UpdateChassisSlip(vel);
            // Slip pre-pass, then the mode switch, then everything that reads it.
            //
            // UpdateDriftState used to run AFTER TireForces, which put the tick's
            // consumers of Drifting on two different sides of the switch: the
            // steering (34 deg gripping vs 45 deg sliding) and the gesture layer
            // read LAST tick's answer, while the yaw damper and the injector read
            // this one. So for one tick out of every mode change the car steered
            // like it was gripping while being damped like it was sliding — and
            // mode changes are exactly the moments the driver is paying most
            // attention to.
            //
            // The pre-pass measures slip from THIS tick's velocity using last
            // tick's contact geometry and steer angle. That is strictly fresher
            // than what the steering saw before (velocity is what actually
            // changed; the steer angle moves at most 4.4 deg per tick), and now
            // there is exactly one value of Drifting per tick.
            RefreshSlipAngles();
            UpdateDriftState(vel);
            // The ramp the mode switch is actually read through — see DriftBlend.
            // Driven here, once, between the state machine that sets Drifting and
            // everything downstream that used to branch on it.
            {
                float slip = Mathf.Abs(chassisSlipAngle);
                if (slip > Mathf.PI * 0.5f) slip = Mathf.PI - slip;   // see UpdateDriftState
                float want = Drifting
                    ? Mathf.Clamp01((slip - DriftBlendStart) / DriftBlendSpan)
                    : 0f;
                // Faded by speed and by the request - see DriftFullSpeed.
                want *= DriftSpeedFactor();
                if (!DriftRequested()) want = 0f;
                // A GESTURE BUYS THE LOOSE CAR AT ONCE, without waiting for the
                // car to be sideways first. Ramping purely on body slip is
                // right for a slide that develops out of the tyres, and wrong
                // for the handbrake: the lever used to switch the stabilizer
                // from 3.6 to 0.6 in one tick, and blending instead made the
                // one gesture the player is MEANT to drift with feel duller
                // than it did — the opposite of what was asked for. So a live
                // e-brake window or clutch kick puts a floor under the blend,
                // decaying with the window. Not 1.0: a lever held with the car
                // pointing dead straight should not pin the stabilizer fully
                // off, or a handbrake dab on a straight is a spin again.
                float gesture = Mathf.Max(EbrakeTimer / EbrakeWindow,
                                          clutchKickTimer / ClutchKickWindow);
                want = Mathf.Max(want, Mathf.Clamp01(gesture) * DriftBlendGestureFloor);
                DriftBlend = Mathf.MoveTowards(DriftBlend, want, dt / DriftBlendTau);
            }
            ApplySlideInertia();
            UpdateDriftGestures(dt);      // runs early, so the frame sees the kick
            UpdateSteering(dt);
            UpdateGearbox(dt);
            SuspensionAndLoads(dt);
            TireForces(dt);               // recomputes slip for the force integration
            ApplyLateralStabilizer();
            ApplyYawLayer(dt);
            AeroForces();
            WaterBodies.Apply(this, Body, dt);   // (water-1221) the same water physics in every lake, river, creek and sea
            UpdateWheelVisuals(dt);
        }

        /// <summary>
        /// Per-axle slip angles for the current velocity, using the wheel contact
        /// points and steer angle left over from the previous tick. Same maths as
        /// the loop in <see cref="TireForces"/>, which recomputes them against
        /// this tick's suspension before integrating forces — this pass exists
        /// only so the drift state machine has something to read before the
        /// steering asks it a question.
        ///
        /// Silent no-op with no wheel on the ground: the previous answer is a
        /// better guess than zero, and zeroing would drop the car out of drift
        /// state every time it went over a crest.
        /// </summary>
        void RefreshSlipAngles()
        {
            if (wheelLocalPos == null) return;
            float frontSum = 0f, rearSum = 0f;
            int frontCount = 0, rearCount = 0;

            for (int i = 0; i < 4; i++)
            {
                if (!wheelGrounded[i]) continue;
                bool front = i < 2;
                Vector3 mount = transform.TransformPoint(wheelLocalPos[i]);
                Vector3 contact = mount - transform.up *
                                  (restLength + WheelRadiusOf(i) - suspensionCompression[i]);

                Quaternion steerRot = SteerRotFor(i);
                Vector3 contactVel = Body.GetPointVelocity(contact);
                float vLong = Vector3.Dot(contactVel, steerRot * transform.forward);
                float vLat = Vector3.Dot(contactVel, steerRot * transform.right);
                float slip = Mathf.Atan2(vLat, Mathf.Max(Mathf.Abs(vLong), slipEpsilon));

                if (front) { frontSum += slip; frontCount++; }
                else { rearSum += slip; rearCount++; }
            }

            if (frontCount > 0) frontSlipAngle = frontSum / frontCount;
            if (rearCount > 0) rearSlipAngle = rearSum / rearCount;
        }

        /// <summary>Real hits told to this car (read by the curb-and-flip check).</summary>
        public int Impacts { get; private set; }

        /// <summary>
        /// Called by <see cref="CollisionResponder"/> on impact.
        /// <paramref name="severity01"/> 0..1 scales both how deep the stabilizer
        /// cut goes and how long it lasts, so a kerb tap barely registers while a
        /// barrier hit genuinely takes the car away from the driver for a moment.
        /// Impacts extend an existing window rather than restarting it, so a
        /// scraping series of contacts cannot hold the car unassisted forever.
        /// </summary>
        public void RegisterImpact(float severity01)
        {
            severity01 = Mathf.Clamp01(severity01);
            // Light contact must NOT stand the stabilizers down. Scraping a
            // barrier fires OnCollisionEnter over and over as contacts break and
            // reform, and at a low threshold each one re-armed the grace window —
            // holding the car unassisted for the whole length of the wall. That
            // is the same self-feeding shape as the drift-latch bug: the state
            // that makes the car loose is refreshed by the consequences of being
            // loose. Only a real hit (~1.4 m/s into the surface) counts.
            if (severity01 <= 0.15f) return;
            Impacts++;
            float window = impactGraceWindow * Mathf.Lerp(0.35f, 1f, severity01);
            if (window <= impactGraceTimer) return;
            impactGraceTimer = window;
            impactGraceDuration = window;
        }

        void UpdateImpactGrace(float dt)
        {
            if (impactGraceTimer <= 0f) { ImpactGrace01 = 0f; return; }
            impactGraceTimer = Mathf.Max(0f, impactGraceTimer - dt);
            ImpactGrace01 = impactGraceDuration > 0f ? impactGraceTimer / impactGraceDuration : 0f;
        }

        void UpdateChassisSlip(Vector3 vel)
        {
            Vector3 flat = new Vector3(vel.x, 0f, vel.z);
            if (flat.sqrMagnitude < 1f) { chassisSlipAngle = 0f; return; }
            Vector3 fwd = transform.forward; fwd.y = 0f;
            chassisSlipAngle = Vector3.SignedAngle(flat, fwd, Vector3.up) * Mathf.Deg2Rad;
        }

        void UpdateDriftGestures(float dt)
        {
            EbrakeTimer = Mathf.Max(0f, EbrakeTimer - dt);
            postDriftTimer = Mathf.Max(0f, postDriftTimer - dt);
            ebrakeCooldown = Mathf.Max(0f, ebrakeCooldown - dt);
            clutchKickTimer = Mathf.Max(0f, clutchKickTimer - dt);

            float speed = Mathf.Abs(forwardSpeed);
            float steerMag = Mathf.Abs(SteerCommand);   // actuated lock, not the stick — see SteerCommand
            float massDamp = Mathf.Sqrt(1200f / Mathf.Max(800f, massKg));
            float speedRatio = Mathf.Min(1f, speed / topSpeedMps);
            float surfBoost = onRoad ? 1.0f : 1.3f;

            // --- gesture 1: handbrake press edge. The mu collapse alone slides
            // the car but has no punch; this is the punch. The steer gate is not
            // optional — without it ambient yaw noise spins a straight-line pull.
            //
            // THE EDGE IS LATCHED, because the gate now reads the ACTUATOR and
            // the actuator has not moved yet. A flick entry presses the lever
            // and the stick on the same frame; steerInput is 1 immediately but
            // steerCommandDeg is still 0 on the physics tick that follows, so a
            // gate of 0.15 fails — and `prevHandbrake` is assigned
            // unconditionally below, so the edge would be spent and never come
            // back for that pull. Held for a few ticks instead, and fired on the
            // first one where the wheels are actually turned, scaled by the lock
            // as it stands THEN. Reading steerInput here instead would undo the
            // whole point: a keyboard tap would buy a maximum kick again.
            if (handbrakeInput && !prevHandbrake && anyWheelGrounded &&
                speed > DriveGateSpeed && ebrakeCooldown <= 0f)
                ebrakePending = EbrakePendingSeconds;
            ebrakePending = Mathf.Max(0f, ebrakePending - dt);
            if (ebrakePending > 0f && handbrakeInput && anyWheelGrounded &&
                speed > DriveGateSpeed && ebrakeCooldown <= 0f && steerMag > 0.15f)
            {
                ebrakePending = 0f;
                float inputScale = steerMag * (0.3f + speedRatio * 0.7f);
                // VelocityChange ignores the inertia tensor, which is why massDamp stays.
                float dOmega = Mathf.Sign(steerCommandDeg) * EbrakeKickBase * 1.1f * massDamp *
                               surfBoost * inputScale;
                Body.AddTorque(transform.up * dOmega, ForceMode.VelocityChange);
                Body.linearVelocity *= 1f - EbrakeKickScrub * inputScale;
                ebrakeCooldown = EbrakeKickCooldown;
            }
            if (handbrakeInput && speed > DriveGateSpeed)
            {
                EbrakeTimer = EbrakeWindow;
                // The lever is a REQUEST, and this is where the throttle sustain
                // gets the seconds it later spends. Refilled on the hold rather
                // than only on the press edge, so a long pull keeps paying.
                sustainBudget = SustainBudgetSeconds;
            }
            prevHandbrake = handbrakeInput;

            // --- gesture 2: brake stab. OFF BY DEFAULT NOW, and no longer
            // allowed to arm the handbrake's window even when it is on.
            //
            // "Even using front brakes (not e-brake) while turning initiates a
            // drift. This is not fun and low skill." It did three things on the
            // rising edge of half pedal with a fifth of a turn of lock: a
            // direct yaw assignment, EbrakeTimer = 0.35 s — which is the
            // HANDBRAKE's timer, so it collapsed rear mu by a third — and,
            // through that timer, an unconditional `Drifting = true` plus the
            // injector at its e-brake multiplier with its gate dropped to 0.05.
            // One tap of the pedal mid-corner therefore bought the whole loose
            // car, and it also switched OFF the counter-steer assist, which is
            // gated on EbrakeTimer being clear. The builder already turned this
            // off for the AI with the comment "would keep tripping the
            // brake-stab drift initiator and spin it"; only the human still had
            // it. Default is now 0 for everyone.
            //
            // Left in the file, and re-gated rather than deleted, because it is
            // a real Racing Game 2 setting (physBrakeDrift) that a player may
            // want: a genuine STAB now — near-full pedal, off the throttle,
            // most of a turn of lock — and it never touches EbrakeTimer, so it
            // is a yaw nudge and not a mode change.
            bool brakeEdge = brakeInput > 0.5f && !prevBrake;
            if (brakeStabDrift > 0f && brakeEdge && anyWheelGrounded &&
                forwardSpeed > topSpeedMps * 0.15f &&
                ebrakeCooldown <= 0f && EbrakeTimer <= 0f &&
                brakeInput > 0.85f && throttleInput < 0.05f && steerMag > 0.6f)
            {
                float inputScale = steerMag * (0.4f + speedRatio * 0.6f);
                float dOmega = Mathf.Sign(steerCommandDeg) * BrakeStabBase * brakeStabDrift *
                               1.1f * massDamp * inputScale;
                Body.AddTorque(transform.up * dOmega, ForceMode.VelocityChange);
                ebrakeCooldown = BrakeStabCooldown;
            }
            prevBrake = brakeInput > 0.5f;

            // --- sustain: throttle holds the drift after the handbrake is out.
            // Bounded, so a held handbrake (0.75) always dominates. Two caps are
            // mandatory. The upper one stops a donut that never ends: collapsed
            // rear mu plus low yaw damping is otherwise a stable limit cycle. The
            // LOWER one stops the latch: without it, being in the drift state
            // refreshes the timer, the live timer blocks the drift exit, and the
            // car stays permanently loose for as long as the throttle is held.
            //
            // Neither cap closed the latch, because the timer is what blocks
            // the drift EXIT and this re-arms it every tick. A third bound now
            // does: the sustain spends a budget that only a real gesture
            // refills, so a drift you asked for outlives the lever by a second
            // and a half and a drift nobody asked for cannot outlive anything.
            // And the measure is the REAR axle, matching UpdateDriftState —
            // sustaining on front understeer was half of the same bug.
            sustainBudget = Mathf.Max(0f, sustainBudget - dt);
            float slipNow = Mathf.Abs(rearSlipAngle);
            if (!handbrakeInput && Drifting && throttleInput > 0.3f && speed > DriveGateSpeed &&
                slipNow > DriftExitSlip && sustainBudget > 0f &&
                Mathf.Abs(chassisSlipAngle) < MaxBodySlipForSustain &&
                PlanarSpeed() > DriftNoneSpeed &&
                EbrakeTimer < ThrottleSustainWindow)
                EbrakeTimer = ThrottleSustainWindow;
        }

        /// <summary>Seconds of throttle-sustained drift still owed by the last
        /// deliberate gesture. Refilled by the handbrake and by a clutch kick,
        /// spent by the sustain, and never topped up by the drift state itself
        /// — see UpdateDriftGestures.</summary>
        float sustainBudget;
        const float SustainBudgetSeconds = 1.5f;

        void UpdateSteering(float dt)
        {
            float speed = Mathf.Abs(forwardSpeed);
            float gripSteer = Mathf.Lerp(maxSteerLowSpeedDeg, maxSteerHighSpeedDeg,
                                         Mathf.Clamp01(speed / steerSpeedFalloff));
            // Blend the extra lock in with actual body slip rather than snapping
            // to it the instant the drift flag sets. A brake-stab entry would
            // otherwise hand the player 60 degrees of lock mid-corner.
            float slideT = Mathf.Clamp01((Mathf.Abs(chassisSlipAngle) - DriftBlendStart) / DriftBlendSpan);
            float maxSteer = Mathf.Lerp(gripSteer, maxSteerDriftDeg, Drifting ? slideT : 0f);
            // THE RATE FALLS OFF WITH SPEED TOO, not just the lock.
            //
            // The lock was already speed-sensitive and the rate was not, so at
            // 30 m/s the actuator still swept the whole useful range — the
            // front axle saturates at mu/C = 6.6 deg — in about 30 ms, under
            // the threshold at which a player can feel themselves doing it.
            // That is the "flick" half of "just tapping the turn initiates a
            // drift", and it is the specific thing that gives a Black Box car
            // its heavy, deliberate feel at speed: their wheel visibly moves
            // slower the faster you are going. Down to 55% at the top of the
            // falloff. The DRIFT rate is left alone at 400 deg/s — that is
            // counter-steer authority, and it is what makes a slide catchable.
            float rateFalloff = Mathf.Lerp(1f, SteerRateHighSpeedFrac,
                                           Mathf.Clamp01(speed / steerSpeedFalloff));
            float rate = Mathf.Lerp(steerRateDeg * rateFalloff, steerRateDriftDeg,
                                    Drifting ? slideT : 0f);
            // A pulling fault (bad alignment) biases the wheels, so holding a
            // straight line costs the player constant correction. Added to the
            // TARGET, not to steerInput, so it survives a released stick.
            // R0a: alignment and a fresh crash pull in road-wheel DEGREES, not
            // in shares of lock - a share of lock is five degrees at 100 km/h
            // and most of a lane per car length. ONE alignment: this drive's
            // crash against the carried one by the rule the apply-back banks
            // by (CrashStopGap.CombinePull), never their sum. Added only when
            // there is one, so a sound car steers to the bit.
            float pullDeg = CrashStopGap.CombinePull(faultSteerPullDeg, hitSteerPull);
            if (WheelSteerLive)
            {
                // A STEERING WHEEL asks for an ANGLE (WheelConfig): the
                // driver's hands are the actuator, so the speed falloff of
                // the lock and of the rate - both there so a thumb or a key
                // cannot flick a car into a spin - stand aside. The car's
                // most lock (its drift lock) is still the hard stop, and the
                // drift actuator rate is the cap, so the tyres never see a
                // step a frame. A pulling fault still pulls.
                float lockMax = Mathf.Max(maxSteerLowSpeedDeg, maxSteer);
                float wheelRate = Mathf.Max(steerRateDriftDeg, steerRateDeg);
                float want = Mathf.Clamp(wheelSteerDeg, -lockMax, lockMax);
                float wheelTarget = want + faultSteerPull * maxSteer;
                if (pullDeg != 0f) wheelTarget += pullDeg;
                steerAngleDeg = Mathf.MoveTowards(steerAngleDeg,
                    Mathf.Clamp(wheelTarget, -lockMax, lockMax), wheelRate * dt);
                steerCommandDeg = Mathf.MoveTowards(steerCommandDeg, want, wheelRate * dt);
                currentMaxSteerDeg = Mathf.Max(maxSteer, 1f);
                return;
            }
            float steerTarget = Mathf.Clamp(steerInput + faultSteerPull, -1f, 1f);
            float angleTarget = steerTarget * maxSteer;
            if (pullDeg != 0f) angleTarget += pullDeg;
            steerAngleDeg = Mathf.MoveTowards(steerAngleDeg, angleTarget, rate * dt);
            // The same actuator, WITHOUT the fault — see SteerCommand.
            steerCommandDeg = Mathf.MoveTowards(steerCommandDeg,
                                                Mathf.Clamp(steerInput, -1f, 1f) * maxSteer, rate * dt);
            currentMaxSteerDeg = Mathf.Max(maxSteer, 1f);
        }

        /// <summary>
        /// A steering wheel's road-wheel angle in degrees (+ = right), written
        /// by PlayerCarInput each frame a configured wheel is driving
        /// (<see cref="SetWheelSteer"/>). Used only while FRESH - written this
        /// frame or the last - so a wheel unplugged, a disabled input or the
        /// AI taking the car can never leave a stale angle on the rack.
        /// </summary>
        [System.NonSerialized] public float wheelSteerDeg;
        [System.NonSerialized] int wheelSteerFrame = -10;

        public void SetWheelSteer(float deg)
        {
            wheelSteerDeg = deg;
            wheelSteerFrame = Time.frameCount;
        }

        public void ClearWheelSteer() => wheelSteerFrame = -10;

        /// <summary>A wheel angle was written this frame or the one before.</summary>
        public bool WheelSteerLive => Time.frameCount - wheelSteerFrame <= 1;

        /// <summary>Lock available this tick, for normalising <see cref="SteerCommand"/>.</summary>
        float currentMaxSteerDeg = 34f;
        /// <summary>The actuated wheel angle the DRIVER asked for, with
        /// faultSteerPull left out — see <see cref="SteerCommand"/>.</summary>
        float steerCommandDeg;

        /// <summary>
        /// HOW MUCH LOCK THE CAR HAS ACTUALLY GOT ON, -1 to 1 — what the drift
        /// gestures and the yaw injector read instead of <c>steerInput</c>.
        ///
        /// The keyboard drives steerInput 0 to 1 in a single frame on purpose
        /// (PlayerCarInput rate-limits the release only, so the car never feels
        /// late), and the 260 deg/s actuator limit protects only
        /// <c>steerAngleDeg</c>. Every gate in the arcade layer was reading the
        /// raw value, so one frame of a key press was FULL commitment: maximum
        /// handbrake kick, maximum injector torque — and, through
        /// CountersteerReleaseSpan, the counter-steer assist fully released, so
        /// the one thing that catches a slide contributed nothing at all
        /// whenever the player was steering. Normalised by the lock available
        /// at THIS speed, not by the low-speed maximum, or the gates would
        /// silently stop being reachable above about 30 m/s.
        ///
        /// AND WITHOUT faultSteerPull. These gates exist to detect that the
        /// DRIVER asked for something — the handbrake's own comment says the
        /// steer gate is what stops ambient yaw noise spinning a straight-line
        /// pull — and a bad-alignment fault carries up to 0.25 of lock the
        /// player never asked for. Reading the raw wheel angle would hand a
        /// mis-aligned car a handbrake kick, an active yaw injector and a
        /// "not steering neutral" verdict while the wheel sits centred, i.e.
        /// the fault would quietly buy the arcade layer. The pull still reaches
        /// the TYRES through steerAngleDeg, which is where a pull belongs.
        /// </summary>
        public float SteerCommand => Mathf.Clamp(steerCommandDeg / currentMaxSteerDeg, -1f, 1f);

        /// <summary>Degrees of wheel a full steerInput buys at this speed (the
        /// lock falls from maxSteerLowSpeedDeg to maxSteerHighSpeedDeg) - for a
        /// driver that wants a wheel ANGLE, the AI's pure pursuit.</summary>
        public float CurrentMaxSteerDeg => currentMaxSteerDeg;

        /// <summary>
        /// Revs the clutch holds the engine at on a full-pedal launch — the
        /// old hardcoded 5200. Now bounded under the upshift point: five cars
        /// in the catalog (Camaro IROC-Z '88, Charger 440 R/T '70, Corvette C1
        /// '54, Jensen Interceptor '74, Chaparral 2D) redline at 5400 or below,
        /// so 0.96 x redline is UNDER 5200 and a standing start pushed them
        /// straight past their own upshift trigger — an automatic shift to
        /// second from rest, then hunting between gears below 3.5 m/s where
        /// the clutch is still slipping. The margin keeps the launch note
        /// clearly below the shift on those cars; everything else still
        /// launches at 5200.
        /// </summary>
        public const float LaunchTargetRPM = 5200f;
        public const float LaunchUpshiftMarginRPM = 300f;

        public static float LaunchRPMFor(float idleRPM, float upshiftRPM, float pedal) =>
            Mathf.Lerp(idleRPM,
                       Mathf.Max(idleRPM, Mathf.Min(LaunchTargetRPM, upshiftRPM - LaunchUpshiftMarginRPM)),
                       Mathf.Clamp01(pedal));

        /// <summary>
        /// Boost this tick, and the share of the curve's torque it makes
        /// available. The turbo can only make what the revs allow
        /// (CarTune.BoostAvailable) and gets there at its own pace
        /// (CarTune.SpoolRate) - the lag, bigger for a bigger turbo - and
        /// bleeds off with the throttle shut, so a lift mid-corner costs the
        /// boost back. Off boost the engine makes turboOffBoost of the curve.
        /// </summary>
        float TurboTorqueMult(float pedal, float dt)
        {
            if (!HasTurbo) { Boost = 1f; return 1f; }
            float frac = Mathf.Clamp01((currentRPM - idleRPM) / Mathf.Max(redlineRPM - idleRPM, 1f));
            float target = pedal > 0.1f ? CarTune.BoostAvailable(frac, turboStage) * Mathf.Clamp01(pedal * 1.25f) : 0f;
            float rate = target > Boost ? CarTune.SpoolRate(frac, turboStage) : CarTune.BoostBleedRate;
            Boost = Mathf.MoveTowards(Boost, target, rate * dt);
            return turboOffBoost + (1f - turboOffBoost) * Boost;
        }

        /// <summary>1 at DriftFullSpeed and above, 0 at DriftNoneSpeed and below.</summary>
        float DriftSpeedFactor() =>
            Mathf.Clamp01((PlanarSpeed() - DriftNoneSpeed) / (DriftFullSpeed - DriftNoneSpeed));

        /// <summary>Is the driver asking for the slide: on the throttle, on the
        /// lever, or inside a handbrake / clutch-kick window.</summary>
        bool DriftRequested() =>
            throttleInput > DriftRequestThrottle || handbrakeInput ||
            EbrakeTimer > 0f || clutchKickTimer > 0f;

        /// <summary>Ground speed in any direction, sideways included.</summary>
        float PlanarSpeed()
        {
            Vector3 v = Body != null ? Body.linearVelocity : Vector3.zero;
            v.y = 0f;
            return v.magnitude;
        }

        void UpdateGearbox(float dt)
        {
            if (shiftTimer > 0f) shiftTimer -= dt;
            if (gearJustChangedTimer > 0f) gearJustChangedTimer -= dt;

            float speed = Mathf.Abs(forwardSpeed);

            if (currentGear == -1)
            {
                if (throttleInput > 0.3f && forwardSpeed > -0.5f) { currentGear = 1; reverseHold = 0f; }
            }
            // STOPPED means stopped, not "stopped along the nose": forwardSpeed
            // of a car sliding SIDEWAYS is near zero, and a held brake then
            // selected reverse half a second into the slide - after which the
            // brake pedal drove the car backwards and the brakes answered only
            // to the gas. Part of "sometimes braking does nothing".
            else if (allowReverse && brakeInput > 0.3f && throttleInput < 0.05f &&
                     speed < 0.6f && PlanarSpeed() < 0.6f && shiftTimer <= 0f)
            {
                // Require a deliberate hold. A car merely being held stationary on
                // the brake — the whole grid during the countdown — must not
                // silently select reverse and then drive off backwards.
                reverseHold += dt;
                if (reverseHold > 0.4f) { currentGear = -1; reverseHold = 0f; }
            }
            else reverseHold = 0f;

            // SLIDING BACKWARDS IN A FORWARD GEAR (a 180): the automatic box
            // drops straight to first so the throttle has its full torque to
            // spin the wheels against the slide, and it will not change up
            // until the car is going forwards again. See SpinAgainstShare.
            if (currentGear > 1 && !manualMode && forwardSpeed < -2f && throttleInput > 0.3f &&
                shiftTimer <= 0f)
                ShiftTo(1);

            // The revs follow the road speed IN THE GEAR'S OWN DIRECTION. A
            // forward gear on a car rolling backwards has its wheels spun up
            // (or the clutch slipping), not an engine at 80 mph worth of revs:
            // that reading put a backwards slide on the rev limiter, where the
            // ECU cut the very torque meant to fight it.
            speed = currentGear == -1 ? Mathf.Max(0f, -forwardSpeed) : Mathf.Max(0f, forwardSpeed);

            float ratio = GearRatio();
            float wheelRPM = speed / (2f * Mathf.PI * wheelRadius) * 60f;
            float kinematicRPM = wheelRPM * Mathf.Abs(ratio) * finalDrive;

            float accelPedal = currentGear == -1 ? brakeInput : throttleInput;
            float launchRPM = LaunchRPMFor(idleRPM, upshiftRPM, accelPedal);
            float clutchLock = Mathf.Clamp01(speed / clutchEngageSpeed);
            kinematicRPM = Mathf.Lerp(Mathf.Max(kinematicRPM, launchRPM), kinematicRPM, clutchLock);

            float target = Mathf.Lerp(kinematicRPM, revLimitRPM * 0.97f, Mathf.Clamp01(wheelSpin) * 0.6f);
            target = Mathf.Clamp(target, idleRPM, revLimitRPM);
            currentRPM = Mathf.MoveTowards(currentRPM, target, 12000f * dt);

            if (currentGear >= 1 && !manualMode && shiftTimer <= 0f && gearJustChangedTimer <= 0f &&
                forwardSpeed > -0.5f)
            {
                if (currentGear < gearRatios.Length && wheelSpin < 0.5f &&
                    (currentRPM > upshiftRPM || NextGearPullsHarder(currentRPM, accelPedal)))
                    ShiftTo(currentGear + 1);
                else
                {
                    // THE KICKDOWN (KickdownGear) - not with the rears already
                    // spinning, where a lower gear only spins them harder, and
                    // not in a slide or a handbrake window: a drift holds its
                    // gear, and the drift layer was tuned on that.
                    int down = wheelSpin < KickdownMaxWheelSpin && !Drifting &&
                               !handbrakeInput && EbrakeTimer <= 0f
                        ? KickdownGear(speed, accelPedal, currentGear)
                        : currentGear;
                    if (down < currentGear)
                        ShiftTo(down);
                    else if (currentRPM < downshiftRPM && currentGear > 1)
                        ShiftTo(currentGear - 1);
                }
            }
        }

        float GearRatio() => currentGear == -1
            ? -reverseRatio
            : gearRatios[Mathf.Clamp(currentGear, 1, gearRatios.Length) - 1];

        /// <summary>
        /// Would the next gear up push the car harder than this one, right now?
        /// The automatic box's second reason to change up, beside the fixed
        /// 96%-of-redline point.
        ///
        /// Needed since top gear was anchored on the engine's POWER PEAK rather
        /// than redline (2026-09-21, see CarSpec.BuildGearRatios). With the
        /// peak at top speed, the gear below reaches 96% of redline only at
        /// about 95% of top speed — and on an engine whose power falls away
        /// before redline, that gear runs out of pull short of it. The first
        /// flat-out run of the top-speed check sat a RUF CTR in fifth at 6,527
        /// rpm with the upshift at 6,528, 5% under its top speed, for as long
        /// as the throttle was held. Changing up where the next gear pulls
        /// harder is also simply where the fastest shift is.
        ///
        /// Only at full throttle (a part-throttle cruise keeps the old point),
        /// only past the power peak (so it can never short-shift a car off the
        /// meat of its curve), and only on a car that has been spec'd — the
        /// built-in RX-7 the handling was tuned on has no anchor and shifts
        /// exactly as it always has.
        /// </summary>
        /// <summary>
        /// Which way a wheel's spring pushes the body: along the body's own up,
        /// with its PITCH against the road taken out.
        ///
        /// The spring used to push along transform.up, full stop, and the ground
        /// under a real tyre pushes along ITS normal. The difference is a lean,
        /// and a lean of the body up turns part of everything the springs carry
        /// into a force along the road: a car sitting 1.3 degrees nose-up (soft
        /// rear springs, squat under power, the rear axle's downforce) was being
        /// pushed BACKWARDS by 2.3% of its weight — 150-370 N on every car,
        /// always. Nothing noticed until 2026-09-21, when top speed was solved to
        /// a figure and the top-speed play check found every car settling 5-7%
        /// short of it with exactly that much force unaccounted for.
        ///
        /// Only the fore-aft lean comes out. The ROLL component stays exactly as
        /// it was, because that one is part of how the car corners and the whole
        /// handling pass was tuned on it; a fore-aft push was never part of any
        /// tuning, it was a brake nobody fitted. On level ground at rest, and on
        /// any grade the car is sitting parallel to, this is transform.up.
        /// </summary>
        /// <summary>The road under the car: the mean of the grounded wheels'
        /// contact normals this tick, or the body's up when none is down.</summary>
        Vector3 GroundNormal()
        {
            Vector3 n = Vector3.zero;
            for (int i = 0; i < 4; i++)
                if (wheelContacts[i].grounded) n += wheelContacts[i].normal;
            return n.sqrMagnitude > 1e-6f ? n.normalized : transform.up;
        }

        // ---- THE TYRE ENVELOPE (curbs2 round 2, 2026-11-11) ------------------
        // A wheel is one ray down from its mount: over a plumb 15 cm curb face
        // the ray steps the whole height in one tick, and the drawn tyre (a
        // 0.3 m circle round the hub) cuts 17.5 cm into the drawn curb's edge
        // before its ray reaches the face, whatever the collider's chamfer.
        // A real tyre meets the EDGE first: its hub rises on a circle of its
        // radius round the edge, from r - sqrt(r^2 - (r-h)^2) ahead of the
        // face (26 cm for 15 cm). Here: four more rays ahead of the contact,
        // along the wheel's own travel, each lowered by the tyre's curve
        // there (r - sqrt(r^2 - x^2)); the highest wins. The edge pushes back
        // along its line to the hub (a curb strike slows and turns the car;
        // capped at EnvLeanMax of the spring's load). Off (the old ray):
        // PSX_WHEEL_ENVELOPE=0.
        public static bool WheelEnvelopeOn = System.Environment.GetEnvironmentVariable("PSX_WHEEL_ENVELOPE") == "1";
        static readonly float[] EnvAt = { 0.35f, 0.6f, 0.8f, 0.92f };
        const float EnvLeanMax = 1.0f;
        readonly float[] envLean = new float[4];
        readonly Vector3[] envDir = new Vector3[4];

        bool TyreEnvelope(int i, Vector3 mount, float rayLength, bool grounded, ref RaycastHit hit)
        {
            Vector3 up = transform.up;
            Vector3 hv = Vector3.ProjectOnPlane(Body.GetPointVelocity(mount), up);
            if (hv.sqrMagnitude < 0.04f) return grounded;
            Vector3 fw = hv.normalized;
            float r = WheelRadiusOf(i);
            float best = grounded ? rayLength - hit.distance : 0f;
            float bestX = 0f; RaycastHit bestHit = default;
            foreach (float k in EnvAt)
            {
                float x = k * r;
                if (!Physics.Raycast(mount + fw * x, -up, out RaycastHit h, rayLength, suspensionMask, QueryTriggerInteraction.Ignore)) continue;
                float comp = rayLength - h.distance - (r - Mathf.Sqrt(r * r - x * x));
                if (comp > best + 0.002f) { best = comp; bestX = x; bestHit = h; }
            }
            if (bestX <= 0f) return grounded;
            float lift = Mathf.Sqrt(r * r - bestX * bestX);
            bestHit.distance = rayLength - best;
            hit = bestHit;
            envLean[i] = Mathf.Min(bestX / lift, EnvLeanMax);
            envDir[i] = fw;
            return true;
        }

        Vector3 SpringDirection(Vector3 groundNormal)
        {
            Vector3 up = transform.up;
            // The car's heading IN the road's plane.
            Vector3 fwd = transform.forward - Vector3.Dot(transform.forward, groundNormal) * groundNormal;
            if (fwd.sqrMagnitude < 1e-6f) return up;
            fwd.Normalize();
            Vector3 dir = up - Vector3.Dot(up, fwd) * fwd;
            return dir.sqrMagnitude > 1e-6f ? dir.normalized : up;
        }

        bool NextGearPullsHarder(float rpm, float accelPedal)
        {
            if (accelPedal < 0.5f || topSpeedAnchorRPM <= 0f || rpm < topSpeedAnchorRPM) return false;
            if (currentGear < 1 || currentGear >= gearRatios.Length) return false;
            float rNow = Mathf.Abs(gearRatios[currentGear - 1]);
            float rNext = Mathf.Abs(gearRatios[currentGear]);
            if (rNow < 1e-4f) return false;
            float rpmNext = rpm * rNext / rNow;
            if (rpmNext <= idleRPM) return false;
            return GetTorqueAtRPM(rpmNext) * rNext >= GetTorqueAtRPM(rpm) * rNow;
        }

        /// <summary>Raised on an upshift, with the RPM fraction at the moment of
        /// the change. Audio uses it for the turbo flutter between gears.</summary>
        public event System.Action<float> Upshifted;

        /// <summary>Gear changes made by hand (manual mode), counted - the
        /// cockpit's arms reach for the shifter on each. A counter, as
        /// <see cref="TeleportCount"/>, so nothing has to subscribe.</summary>
        public int ManualShifts { get; private set; }

        public void ShiftTo(int gear)
        {
            gear = Mathf.Clamp(gear, 1, gearRatios.Length);
            if (gear == currentGear) return;
            bool up = gear > currentGear;
            int from = currentGear;
            currentGear = gear;
            // The player's own lever moves (PlayerCarInput.ShiftBy sets
            // manualMode first; the automatic box never runs in manual).
            if (manualMode) ManualShifts++;
            shiftTimer = shiftTime * faultShiftMult;
            gearJustChangedTimer = 0.6f;
            if (up && Upshifted != null)
                Upshifted(Mathf.Clamp01((currentRPM - idleRPM) /
                                        Mathf.Max(revLimitRPM - idleRPM, 1f)));
            else if (!up) TryClutchKick(from);
        }

        /// <summary>
        /// THE CLUTCH KICK: a downshift that can break the rear loose.
        ///
        /// "Downshifting and e-brake pulls should be able to initiate drifts
        /// while turning." The e-brake always could; a downshift never could
        /// and structurally could not, because the only path from a gear change
        /// to the tyres was engine braking, and engine braking is hard-fenced
        /// at <see cref="EngineBrakeRearCircleShare"/> — 45% of the rear
        /// friction circle, which costs the rear about 11% of its lateral grip.
        /// You cannot drift a car on 11%.
        ///
        /// So the transient is modelled directly, as its own short window with
        /// its own mu collapse, rather than by loosening that fence (which
        /// would make every trailing-throttle corner loose, which is the bug
        /// this whole pass exists to remove).
        ///
        /// Four gates, and all four are the difference between a MOVE and an
        /// accident:
        ///   * OVERRUN — how far up the rev range the new gear lands the
        ///     engine. Sixth to fifth at 200 km/h is nothing; fourth to second
        ///     into a hairpin is everything. This is also what keeps the
        ///     automatic box out of it: an auto downshift fires at
        ///     downshiftRPM, which by definition puts the engine LOW.
        ///   * OFF THE THROTTLE. A downshift with the pedal down is a
        ///     power-on rev match, not a clutch drop.
        ///   * A DRIVEN REAR AXLE. A front-driver that shocks its driven wheels
        ///     understeers; it does not swing.
        ///   * LOCK ON THE WHEEL for the yaw punch (the mu collapse still
        ///     happens straight-line, which is what makes a badly-timed
        ///     downshift out of a corner cost you).
        /// </summary>
        void TryClutchKick(int fromGear)
        {
            if (Body == null || !anyWheelGrounded) return;
            // MANUAL ONLY. The doc below claims the overrun gate keeps the
            // automatic box out of this; it does not — on the reference car an
            // auto downshift at downshiftRPM produces an overrun of 0.32 to
            // 0.60, so three of five automatic downshifts would kick, including
            // on every AI car braking into a corner. The AI never set
            // manualMode, and UpdateGearbox's auto branch is already gated on
            // it, so one line excludes both. It is not a restriction on the
            // player: PlayerCarInput.ShiftBy sets manualMode true before it
            // calls ShiftTo, on the same press.
            if (!manualMode) return;
            if (throttleInput >= 0.2f) return;
            if (frontDriveShare > 0.6f) return;
            float speed = Mathf.Abs(forwardSpeed);
            if (speed <= DriveGateSpeed) return;

            float rpmAfter = KinematicRPM(speed, currentGear);
            float rpmBefore = KinematicRPM(speed, fromGear);
            // A MONEY SHIFT IS NOT THE BEST MOVE IN THE GAME. overrun clamps to
            // 1 exactly when the new gear would take the engine past the
            // limiter, and UpdateGearbox silently clamps currentRPM, so the
            // strongest kick available was a shift that should have cost an
            // engine. No kick for a downshift the gearbox cannot take.
            if (rpmAfter > revLimitRPM) return;
            // Fraction of the band the change JUMPS, measured against how much
            // band is left above the old revs. A big jump into the top of the
            // range is a shock; a small one is a gear change.
            float head = Mathf.Max(redlineRPM - rpmBefore, redlineRPM * 0.15f);
            float overrun = Mathf.Clamp01((rpmAfter - rpmBefore) / head);
            if (overrun <= ClutchKickMinOverrun) return;

            clutchKickTimer = ClutchKickWindow * overrun;

            float lock01 = Mathf.Abs(SteerCommand);
            if (lock01 > 0.25f)
            {
                // The budget is bought by a gesture that ROTATED the car, and
                // scaled by how hard: a straight-line downshift unsticks the
                // rear for half a second and buys no sustain at all.
                sustainBudget = SustainBudgetSeconds * overrun;
                float massDamp = Mathf.Sqrt(1200f / Mathf.Max(800f, massKg));
                float dOmega = Mathf.Sign(steerCommandDeg) * ClutchKickBase * overrun *
                               lock01 * massDamp;
                Body.AddTorque(transform.up * dOmega, ForceMode.VelocityChange);
            }
        }

        /// <summary>Seconds left on the clutch-kick transient — see
        /// <see cref="TryClutchKick"/>. Collapses rear mu while it runs.</summary>
        [HideInInspector] public float clutchKickTimer;
        const float ClutchKickWindow = 0.5f;
        /// <summary>Rear mu lost at the peak of a full-strength kick: 40%.
        /// Under the handbrake's 70%, because a clutch drop unsticks the rear
        /// and a locked rear axle deletes it.</summary>
        const float ClutchKickMuCollapse = 0.40f;
        const float ClutchKickBase = 0.55f;      // rad/s at full overrun and full lock
        const float ClutchKickMinOverrun = 0.25f;

        /// <summary>0 dry .. 1 soaked (or worse): the mean wetT of the road
        /// under the grounded tyres (RoadSurface, per wheel), what the drift
        /// layer and the recovery read (see WetRecovery).</summary>
        [HideInInspector] public float wetT;

        // ---- WET TARMAC: the drift layer and the recovery (2026-10-06) ----
        //
        // The tyres already lose their grip to Seasons.GripMult. These turn
        // the ARCADE layer on top of them so a wet road is a change of pace,
        // not a punishment: every assist still works, on less grip.
        //   - the lateral stabilizer's cap falls WITH the grip (it is 0.45 g
        //     of grip the tyres do not have; left whole it would hand a wet
        //     car most of its dry cornering back);
        //   - its gain and the grip-mode yaw damper ease off by WetRecovery,
        //     a slightly lazier catch;
        //   - a slide starts at WetDriftEnter of the dry rear slip and lives
        //     on to WetDriftExit of the dry exit, the stabilizer's drift gain
        //     at WetDriftHold: longer slides, easier to begin.
        // All of it at wetT = 0 is exactly 1: a dry road drives as it did.
        const float WetRecovery = 0.85f;
        const float WetDriftEnter = 0.80f;
        const float WetDriftExit = 0.70f;
        const float WetDriftHold = 0.70f;

        // AQUAPLANING: standing water, fronts only, above AquaFromKph on a
        // soaked road - a brief lightness in the steering through a puddle.
        // The puddles are fixed in the WORLD (a Perlin field over x/z), so
        // the same stretch floats every lap and a driver can learn it.
        const float AquaFromKph = 110f, AquaFullKph = 160f;
        const float AquaFrontCut = 0.25f;   // front mu lost at full speed in the deepest puddle
        const float AquaPuddleScale = 0.035f, AquaPuddleFrom = 0.60f, AquaPuddleWidth = 0.15f;

        /// <summary>The front-mu cut a wheel at this point takes from
        /// standing water right now: 0 off the rain, below AquaFromKph, or
        /// between puddles.</summary>
        float AquaCut(Vector3 at, Vector3 n, float water)
        {
            // (weatherlayers-1223) the pools that are drawn, not a noise of the tyres' own
            if (WeatherLayers.Separate && Rain2.On && Rain2.Pools)
            {
                float v = Mathf.Abs(forwardSpeed) * 3.6f, deep = Mathf.Clamp01((Mathf.Max(Rain2.PoolLevel, ShowersDriver.Standing(at)) - 0.35f) / 0.35f);
                if (v <= AquaFromKph || deep <= 0f) return 0f;
                return AquaFrontCut * Mathf.Clamp01((v - AquaFromKph) / (AquaFullKph - AquaFromKph)) * deep * Rain2.PoolAt(at, n);
            }
            // Standing water: only where this spot is soaked (weather layers,
            // RoadSurface) - not a drying road, not under a clear sky's damp.
            float soak = Mathf.Clamp01((water - 0.8f) / 0.2f);
            if (soak <= 0f) return 0f;
            float kph = Mathf.Abs(forwardSpeed) * 3.6f;
            if (kph <= AquaFromKph) return 0f;
            float speedT = Mathf.Clamp01((kph - AquaFromKph) / (AquaFullKph - AquaFromKph));
            float puddle = Mathf.Clamp01((Mathf.PerlinNoise(at.x * AquaPuddleScale + 311.7f,
                                                            at.z * AquaPuddleScale + 97.3f) - AquaPuddleFrom) / AquaPuddleWidth);
            return AquaFrontCut * speedT * puddle * soak;
        }

        void SuspensionAndLoads(float dt)
        {
            // THE WEATHER'S ROAD, PER WHEEL (2026-10-25): each tyre reads the
            // surface at its own contact - the open road or a bridge deck,
            // through the world-fixed patches the road shader draws - so a
            // drying road is wet in its low spots and a bridge can be ice on
            // a night the road is only wet (RoadSurface).
            var wn = Seasons.Now;
            bool decksDiffer = RoadSurface.BridgeMatters(wn);
            bridgeTick++;
            float wetSum = 0f, gripSum = 0f, worstRoad = 1f; int wetN = 0;
            anyWheelGrounded = false;
            for (int i = 0; i < 4; i++) { bumpStart[i] = BumpStart(i); bumpLimit[i] = bumpStart[i] + BumpRubberLen; }
            int roadHits = 0, hits = 0;
            for (int i = 0; i < 4; i++)
            {
                // Each axle on its own tyre (a staggered car stands on two).
                float rayLength = restLength + WheelRadiusOf(i);
                bool front = i < 2;
                prevCompression[i] = suspensionCompression[i];
                Vector3 mount = transform.TransformPoint(wheelLocalPos[i]);
                wheelGrounded[i] = Physics.Raycast(mount, -transform.up, out RaycastHit hit,
                                                   rayLength, suspensionMask,
                                                   QueryTriggerInteraction.Ignore);
                envLean[i] = 0f;
                if (WheelEnvelopeOn) wheelGrounded[i] = TyreEnvelope(i, mount, rayLength, wheelGrounded[i], ref hit);

                // Contact geometry for the visuals, taken from the ray that was
                // cast anyway. TireForces fills in the sliding speed a few lines
                // later; everything geometric is known here and here only —
                // hit.normal in particular, which nothing downstream can
                // reconstruct without casting the same ray a second time.
                wheelContacts[i].grounded = wheelGrounded[i];
                if (!wheelGrounded[i]) { wheelContacts[i].slide = 0f; wheelContacts[i].load = 0f; wheelContacts[i].use = 0f; wheelContacts[i].longSlide = 0f; }

                if (wheelGrounded[i])
                {
                    anyWheelGrounded = true;
                    hits++;
                    float compression = rayLength - hit.distance;
                    suspensionCompression[i] = compression;
                    // Clamp damper velocity: landing after air time otherwise steps
                    // compression from 0 to full in one tick and fires the car away.
                    float compressionVel = Mathf.Clamp((compression - prevCompression[i]) / dt, -4f, 4f);
                    float k = front ? springRateFront : springRateRear;
                    float c = (front ? damperFront : damperRear) * faultDamperMult;
                    // PRELOAD: the spring holds this axle at the reference sag
                    // (plus the sheet's rake) whatever its rate and its share of
                    // the weight - a soft front-heavy car does not sit on its
                    // nose. Rate and load still decide how it MOVES. A preload
                    // builds through the tyre's own rate, not in one step.
                    float wheelStatic = StaticWheelLoadOf(front);
                    // The sag split also takes up a staggered car's tyre
                    // difference (the mounts stand on rayLength = rest + r):
                    // without it an NSX on a smaller front tyre sat 0.5 deg
                    // nose-down against a sheet that says 135 / 135.
                    float sagSplit = rideRakeM + (WheelRadiusOf(0) - WheelRadiusOf(2));
                    float preload = wheelStatic - k * (StaticSagRef + (front ? 0.5f : -0.5f) * sagSplit);
                    float spring = k * compression + preload;
                    if (preload > 0f) spring = Mathf.Min(spring, TyreVerticalRate * compression);
                    float force = Mathf.Max(0f, spring + c * compressionVel);
                    force = Mathf.Min(force, wheelStatic * maxSuspensionForceRatio);
                    // The jounce bumper, over the BumpRubberLen before the hard
                    // stop - outside the cap, which is exactly what let a
                    // landing drive the wheel through the arch. Zero anywhere
                    // short of it (see BumpStops).
                    force += BumpRubberForce(i, compression, compressionVel, wheelStatic);
                    wheelLoad[i] = force;
                    // How fast the GROUND rose under this wheel, apart from the
                    // body falling onto it: a ray steps onto a kerb in one tick
                    // at any speed, so the raw step is capped at what a rolling
                    // tyre of this radius climbs at this pace (h / sqrt(2rh)
                    // per metre). A wheel that was in the air has no rate - its
                    // ray simply caught up with the ground.
                    bumpGroundRate[i] = 0f;
                    if (prevCompression[i] > 0f)
                    {
                        float bodyRate = -Vector3.Dot(Body.GetPointVelocity(mount), SpringDirection(hit.normal));
                        float rise = (compression - prevCompression[i]) / dt - bodyRate;
                        float horiz = Vector3.ProjectOnPlane(Body.linearVelocity, transform.up).magnitude;
                        float climb = horiz * Mathf.Sqrt(Mathf.Max(rise * dt, 0f) / (2f * WheelRadiusOf(i)));
                        bumpGroundRate[i] = Mathf.Clamp(rise, 0f, climb);
                    }

                    bool isRoad = hit.collider != null && hit.collider.gameObject.layer == roadLayer;
                    if (isRoad) roadHits++;
                    // The weather's cut, on top of the surface's: the surface
                    // AT THIS TYRE (RoadSurface). A bridge is looked for a
                    // wheel at a time, every eighth tick, and only on a day
                    // its decks differ from the road.
                    bool onBridge = false;
                    if (isRoad && decksDiffer)
                    {
                        if (((bridgeTick + i * 2) & 7) == 0)
                            wheelOnBridge[i] = RoadSurface.IsBridge(hit.point, hit.normal, hit.collider, suspensionMask);
                        onBridge = wheelOnBridge[i];
                    }
                    else wheelOnBridge[i] = false;
                    var surf = isRoad
                        ? RoadSurface.DeckAt(onBridge ? wn.bridge : wn.road, hit.point, hit.normal)
                        : RoadSurface.OffRoadAt(wn, hit.point);
                    wheelGrip[i] = (isRoad ? roadGrip : offroadGrip) * surf.grip;
                    if (front && isRoad && surf.water > 0f) wheelGrip[i] *= 1f - AquaCut(hit.point, hit.normal, surf.water);
                    wheelContacts[i].wetT = surf.wetT;
                    wheelContacts[i].surface = surf.kind;
                    wheelContacts[i].bridge = onBridge;
                    if (isRoad) { wetSum += surf.wetT; gripSum += surf.grip; wetN++; if (surf.grip < worstRoad) worstRoad = surf.grip; }

                    wheelContacts[i].point = hit.point;
                    wheelContacts[i].normal = hit.normal;
                    wheelContacts[i].load = force;
                    wheelContacts[i].onRoad = isRoad;

                    Body.AddForceAtPosition(SpringDirection(hit.normal) * force, mount);
                    // (tyre envelope) an edge ahead of the contact pushes back along its line to the hub
                    if (envLean[i] > 0f) Body.AddForceAtPosition(-envDir[i] * (force * envLean[i]), mount);
                }
                else
                {
                    suspensionCompression[i] = 0f;
                    wheelLoad[i] = 0f;
                    wheelGrip[i] = roadGrip;
                }
            }
            onRoad = hits == 0 || roadHits * 2 >= hits;
            // The drift layer's and the recovery's wetness: the road under
            // the tyres (a car in the air keeps the last).
            if (wetN > 0) { wetT = wetSum / wetN; roadSurfaceGrip = gripSum / wetN; }
            // The road a second ahead, for the AI's plan.
            Vector3 ahead = transform.position + Body.linearVelocity;
            SurfaceGripAhead = Mathf.Min(worstRoad,
                RoadSurface.DeckAt(wn.road, ahead, Vector3.up).grip);

            for (int axle = 0; axle < 2; axle++)
            {
                int l = axle * 2, r = axle * 2 + 1;
                if (!wheelGrounded[l] || !wheelGrounded[r]) continue;
                float rate = axle == 0 ? antiRollFront : antiRollRear;
                // Each axle's bar tops out at its own share of the weight.
                float arbMax = antiRollMaxForce * 2f * (axle == 0 ? weightDistFront : 1f - weightDistFront);
                float arb = Mathf.Clamp((suspensionCompression[l] - suspensionCompression[r]) * rate,
                                        -arbMax, arbMax);
                // Push the MORE COMPRESSED side up and the extended side down.
                // `compression` grows as the wheel is pushed in, which is the
                // opposite sign to the "suspension travel" the usual formulation
                // uses — getting this backwards makes the bar amplify roll
                // instead of resisting it, and the car wallows like it has blown
                // dampers.
                Body.AddForceAtPosition(transform.up * arb, transform.TransformPoint(wheelLocalPos[l]));
                Body.AddForceAtPosition(-transform.up * arb, transform.TransformPoint(wheelLocalPos[r]));
                // ...and the bar's reaction goes through the TYRES: the loaded
                // wheel is pressed down by what lifts the body there. Without
                // this the bars moved the body and never the grip, so the roll
                // split could not change the balance (2026-10-07; see
                // TyreLoadSensitivity). The axle's total is unchanged.
                if (!ArbFeedsTyreLoads) continue;
                float shift = arb >= 0f ? Mathf.Min(arb, wheelLoad[r]) : Mathf.Max(arb, -wheelLoad[l]);
                wheelLoad[l] += shift; wheelLoad[r] -= shift;
                wheelContacts[l].load = wheelLoad[l]; wheelContacts[r].load = wheelLoad[r];
            }

            BumpStops(dt);
        }

        // ---- BUMP STOPS (owner, 2026-10-19) ---------------------------------
        // "I've noticed tires clipping up through fenders and hood ... This
        // should never happen. A tire should bottom out when hitting the body,
        // potentially reducing speed, increasing wear, and causing damages."
        //
        // The spring and damper are capped at maxSuspensionForceRatio x the
        // static load, so a kerb cannot fire the car into the air - and past
        // that cap nothing at all resisted compression: a landing, a kerb, a
        // car lowered to its last stage drove the hub straight on up through
        // the arch, and the wheel was drawn wherever the ray put it (a 1 m
        // landing put tyres 17-23 cm up through the bonnet). CarBody now knows
        // where the bodywork is over each tyre (HubMax, from ArchCeilings),
        // and the suspension ends:
        //   1. in a JOUNCE BUMPER over the last BumpRubberLen (2026-10-25: 7
        //      cm of progressive foam, see BumperPush), met where the old 2 cm
        //      rubber began - BumperTravel over the settled ride, or 2 cm
        //      short of the arch, whichever is higher;
        //   2. at a HARD STOP where the bumper goes solid: the corner's closing speed is taken
        //      out (an inelastic contact, solved over every corner on its stop
        //      together, so a flat landing on four is not four stops each
        //      fighting alone) and the body takes the load through the stop;
        //   3. and the tyre is never DRAWN in the body: CarBodyLean seats the
        //      render-only shell on any tyre that reaches its arch before the
        //      stop, and holds each drawn hub under its arch.
        // A stop met hard enough is a BOTTOMING HIT (Bottomed): the
        // CollisionResponder turns it into a speed scrub, tyre wear and, past
        // a threshold, a bent-suspension fault - a fault with a cause.
        // Ordinary driving never reaches the rubber (BumpStopShots measures
        // it), so the car drives exactly as it did.
        //
        // THE BUMPER (owner, 2026-10-25: "Stock suspension almost NEVER
        // bottoms out, but every car currently bottoms out on every bump").
        // The first stop was a 2 cm rubber (3x static at full squash) in
        // front of a wall 8.5 cm over the settled ride. Measured on the I-277
        // loop at race pace (SuspensionRideCheck, 150 s, ~6.4 km a car): the
        // '70 Charger struck that wall 102-112 times (31-36 of them at 2 m/s
        // and up, the clunk), the reference FD 78 times (30) - every one a
        // speed scrub and camera trauma. Two reasons. The cars carry their
        // downforce on their springs (70% of the weight at their own top
        // speed): a soft stock car - the Charger's springs are 2.2 / 2.0
        // kgf/mm, 18-20 cm of natural sag against the FD's 7-9 - sits on its
        // rubber from ~110 mph and rode there half the race. And the rubber
        // was too short to stop anything: a road's kink or step at 100 mph
        // closes a corner at 1-4 m/s, which 2 cm of 3x static cannot take
        // out, so the wall did, every time.
        // A real jounce bumper is several centimetres of micro-cellular foam,
        // soft at first contact and rising steeply (a road car's runs to ~5-8x
        // static before it blocks), and it gives back about half of what it
        // took (hysteresis). That is this one: met where the rubber began (so
        // nothing that never reached the rubber changes), 7 cm long, the hard
        // stop where it goes solid. A car riding low on its aero rides on the
        // soft start of its bumper, a rising-rate spring; the wall is for what
        // a real car bottoms on too - a landing, a big kerb, a kink no road
        // should have. The same loop after: the Chargers 46-50 hits (25-26
        // clunks), the FD 22 (17), and 30 of the player's 50 came within
        // 0.4 s of a 2-5 deg grade break at 100+ mph (the road's angular
        // profile: an energy no stock suspension takes out); a 150 mph
        // freeway with a 0.5 deg break every 15 m, 21 hits -> 0. Nothing
        // that stayed off the old rubber moved (BumpStopShots' and
        // SuspensionRideCheck's control drives end on the same centimetre).

        /// <summary>The tyre stops this far short of the paint (m).</summary>
        public const float BumpMargin = 0.005f;
        /// <summary>Length of the jounce bumper, first contact to solid (the
        /// hard stop), m.</summary>
        public const float BumpRubberLen = 0.07f;
        /// <summary>The bumper's push at solid, as a multiple of the wheel's
        /// static load (a road car's foam bumper runs to ~5-8x before it
        /// blocks). Progressive: see <see cref="BumperPush"/>. Not more: 8x
        /// took no more hits on the I-277 trace and fired the car harder off
        /// a 15 cm kerb (the push a wheel stepped past solid in one tick gets).</summary>
        public const float BumpRubberLoad = 6f;
        /// <summary>How progressive the bumper is: its push is
        /// Load x (e^(Curve t) - 1) / (e^Curve - 1) at squash share t - 0.2x
        /// static a quarter of the way in, 0.7x at half, 2.1x at three
        /// quarters (rate at solid ~1.1 MN/m on the reference car, well inside
        /// what a 60 Hz step integrates).</summary>
        public const float BumpRubberCurve = 4f;
        /// <summary>Share of its push the foam gives back while it recovers
        /// (the bumper's hysteresis): the energy of a hit is taken, not handed
        /// back to throw the car off the kerb that caused it.</summary>
        public const float BumpRubberReturn = 0.5f;
        /// <summary>Extension speed over which the push blends down to its
        /// return share (m/s): no step at the turn of a stroke.</summary>
        const float BumpRubberReturnBlend = 0.05f;
        /// <summary>The bumper's damping at full squash, N s/m.</summary>
        public const float BumpRubberDamp = 2500f;
        /// <summary>The bumper's push at squash share <paramref name="t"/>
        /// (0 = first contact, 1 = solid), x the wheel's static load.</summary>
        public static float BumperPush(float t) =>
            BumpRubberLoad * (Mathf.Exp(BumpRubberCurve * t) - 1f) / (Mathf.Exp(BumpRubberCurve) - 1f);
        /// <summary>Push-out from an overshoot of the hard stop: per metre of
        /// overshoot, and its cap (m/s). Small on purpose - the stop takes the
        /// closing speed away; this only walks a residual few mm back out.</summary>
        const float BumpBiasRate = 12f, BumpBiasMax = 0.6f;
        /// <summary>Closing speed at the stop that makes it a HIT (m/s). Below
        /// it the stop was met, not struck.</summary>
        public const float BottomHitMps = 1.0f;
        /// <summary>One wheel's hits closer together than this are one hit (s).</summary>
        const float BottomHitWindow = 0.15f;
        /// <summary>How much of the hard stop's push one tick may add to the
        /// tyre's load, x static. The stop carries the body; the tyre under it
        /// does see that load, but a single tick of a landing should not hand
        /// the tyre three tonnes of grip.</summary>
        const float BumpStopLoadCap = 3f;
        /// <summary>Debug / harness switch: off = the suspension as it was.</summary>
        public static bool BumpStopsEnabled = true;

        /// <summary>A stop was struck: closing speed at the stop (m/s), wheel.
        /// Once per tick at most (the hardest wheel).</summary>
        public event System.Action<float, int> Bottomed;
        /// <summary>Tyre-metres run on a hard stop since the car loaded (every
        /// wheel on its stop counts the distance it rolled): the rub.</summary>
        public float BumpRubMeters { get; private set; }
        /// <summary>Per wheel: on its hard stop this tick.</summary>
        public bool OnBumpStop(int i) => bumpOnStop[i];
        /// <summary>Per wheel: in the rubber or on the stop this tick.</summary>
        public bool InBumpRubber(int i) => bumpInRubber[i];

        readonly float[] bumpLimit = new float[4], bumpStart = new float[4];
        readonly float[] bumpGroundRate = new float[4];
        readonly float[] bumpHitClock = { 9f, 9f, 9f, 9f };
        readonly bool[] bumpOnStop = new bool[4];
        readonly bool[] bumpInRubber = new bool[4];
        readonly int[] stopIdx = new int[4];
        readonly Vector3[] stopArm = new Vector3[4], stopNormal = new Vector3[4], stopMount = new Vector3[4];
        readonly float[] stopK = new float[4], stopBias = new float[4], stopImpulse = new float[4], stopFalling = new float[4];

        [System.NonSerialized] CarBody archBody;
        [System.NonSerialized] bool archBodyLooked;
        CarBody ArchBody
        {
            get
            {
                if (!archBodyLooked) { archBody = GetComponent<CarBody>(); archBodyLooked = true; }
                return archBody;
            }
        }

        /// <summary>Wheel <paramref name="i"/>'s highest hub, car frame (m),
        /// with the shell at rest: where its tyre meets the bodywork
        /// (CarBody.HubMax). +inf with no measured arches.</summary>
        public float HubMax(int i)
        {
            var b = ArchBody;
            return b != null ? b.HubMax(i) : float.PositiveInfinity;
        }

        /// <summary>
        /// THE BUMPER'S TRAVEL, from the settled ride (m). The shells leave a
        /// tyre 2-4 cm under its arch (median 2 cm across the catalog with the
        /// sheet's tyres; PSXRacing_archroom.txt) while ordinary hard driving
        /// uses 4-7 cm of travel (BumpStopShots: full throttle, a 0.45-lock
        /// corner, a stop from 80 km/h, a slalom; the Charger 5.6 / 6.7). A
        /// bumper AT the arch would ride every car on it through every corner
        /// - a different car. So the bumper is met this far above the settled
        /// ride or 2 cm short of the arch, whichever is higher, from the ride
        /// the car has NOW (a lowered car keeps its travel and its handling) -
        /// exactly where the first stop's 2 cm rubber began - and goes solid
        /// BumpRubberLen on; the render-only shell rides up on any tyre that
        /// reaches its arch first (CarBodyLean), so no tyre is ever drawn
        /// through the paint.
        /// </summary>
        public const float BumperTravel = 0.07f;
        /// <summary>Where the arch places the bumper instead: this far short of
        /// the tyre meeting the paint (m).</summary>
        const float BumperArchShort = 0.02f;

        /// <summary>The compression at which wheel <paramref name="i"/>'s jounce
        /// bumper is met (see <see cref="BumperTravel"/>); +inf with no stop.</summary>
        public float BumpStart(int i)
        {
            if (!BumpStopsEnabled) return float.PositiveInfinity;
            float h = HubMax(i);
            if (float.IsPositiveInfinity(h)) return h;
            float split = rideRakeM + (WheelRadiusOf(0) - WheelRadiusOf(2));
            float settled = StaticSagRef + (i < 2 ? 0.5f : -0.5f) * split;
            return Mathf.Max(h - (mountHeight - restLength) - BumperArchShort, settled + BumperTravel) - BumpMargin;
        }

        /// <summary>The compression at which wheel <paramref name="i"/>'s hard
        /// stop is met - its bumper solid; +inf with no stop.</summary>
        public float BumpLimit(int i) => BumpStart(i) + BumpRubberLen;

        /// <summary>Wheel <paramref name="i"/>'s hub height as the suspension
        /// has it this tick, car frame (m) - before anything holds the drawn
        /// tyre under its arch.</summary>
        public float PhysicsHubY(int i) => wheelGrounded[i]
            ? mountHeight - restLength + suspensionCompression[i]
            : mountHeight - restLength;

        float BumpRubberForce(int i, float compression, float compressionVel, float wheelStatic)
        {
            float into = compression - bumpStart[i];
            bumpInRubber[i] = into > 0f;
            if (into <= 0f) return 0f;
            float t = Mathf.Min(into / BumpRubberLen, 1f);
            float push = wheelStatic * BumperPush(t);
            // Recovering, the foam pushes back with only part of what it took.
            if (compressionVel < 0f)
                push *= 1f - (1f - BumpRubberReturn) * Mathf.Clamp01(-compressionVel / BumpRubberReturnBlend);
            return Mathf.Max(0f, push + BumpRubberDamp * t * compressionVel);
        }

        // ---- A STOP ON A CURB'S FACE (physics-1225; the owner, 2026-12-25: "my car launches unrealistically high ... like
        // 40ft into the air when hitting a curb"). The stop took its closing speed along the NORMAL of what the wheel's
        // ray stands on, as if that plane went on for ever. A curb's chamfer is 9 in long and 26 degrees steep: at 90 mph
        // the ray lands on it in one tick out of three, reads up to 58 ft/s of "falling", and the stop took all of it out
        // of the car in that tick - straight up. Measured (CurbFlipCheck): 29 ft up with hardly a touch of the body; the
        // next run, a foot further on, hopped by inches. Now the stop asks the ground where the wheel is one tick later:
        // on the same plane still (every road, crest, dip and landing) it works as it always did; past the face it is
        // judged by the surface the wheel stands on THEN.
        // THE FOOT OF A BANK. A face that goes on is a ramp to the stop: at 90 mph square on into a bank 3 ft high and 20
        // degrees steep it gave the car the whole climb, 45 ft/s, in one tick (measured: 43 ft up). A real suspension and
        // the structure behind it take some g for the few hundredths of a second such a bank lasts. So where the ground
        // turns up ABRUPTLY - more than StopKinkDeg against the plane this wheel has been riding on, which follows the
        // ground at RideDegPerS, so that every hill, dip and long ramp is ridden as before - the stop takes the car's
        // fall out whole, as ever, and of the climb no more than StopRiseMps a tick. The body meets the rest.
        public static bool StopFaces = System.Environment.GetEnvironmentVariable("PSX_STOPFACES") != "0";
        const float StopSamePlaneDot = 0.9990f /* 2.6 deg */, StopSamePlaneM = 0.03f;
        /// <summary>(static, not const: the check drives several values in one run)</summary>
        public static float StopRiseMps = 1.5f, StopKinkDeg = 12f;
        const float RideDegPerS = 90f;
        /// <summary>A surface this far over the wheel's stop is a solid beside the car, not ground under it.</summary>
        const float StopTooHighM = 0.35f;
        readonly Vector3[] ridePlane = { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        /// <summary>Stops judged by the surface ahead since the scene began (the checks read it).</summary>
        public static int StopFaceCount;

        /// <summary>Where wheel i stands a tick from now: false = the same plane as now, else its surface and compression there.</summary>
        bool FaceEnds(int i, Vector3 mount, Vector3 mountVel, float dt, out Vector3 normal, out float compression)
        {
            normal = wheelContacts[i].normal; compression = 0f;
            Vector3 up = transform.up; float ray = restLength + WheelRadiusOf(i);
            if (!Physics.Raycast(mount + mountVel * dt + up, -up, out RaycastHit h, ray + 1f, suspensionMask, QueryTriggerInteraction.Ignore)) return true;   // (nothing there: no stop)
            if (Vector3.Dot(h.normal, normal) > StopSamePlaneDot && Mathf.Abs(Vector3.Dot(h.point - wheelContacts[i].point, normal)) < StopSamePlaneM) return false;
            normal = h.normal; compression = ray + 1f - h.distance;
            if (compression > bumpLimit[i] + StopTooHighM) compression = 0f;   // (the ray starts a metre over the mount: the top of a rock or a wall is no ground)
            return true;
        }

        static Vector3 MulInvInertia(Quaternion frame, Vector3 invI, Vector3 x) =>
            frame * Vector3.Scale(Quaternion.Inverse(frame) * x, invI);

        /// <summary>
        /// The hard stops: every grounded wheel at or past its limit is an
        /// inelastic contact between body and wheel along the spring axis. The
        /// impulses are found together (a few Gauss-Seidel passes on a copy of
        /// the body's velocity - a flat landing loads all four at once, and four
        /// stops each sized as if it were alone would throw the car back up),
        /// then applied at the mounts. Also books the hits and the rub.
        /// </summary>
        void BumpStops(float dt)
        {
            var body = Body;
            float invM = 1f / Mathf.Max(body.mass, 1f);
            Vector3 com = body.worldCenterOfMass;
            Vector3 v = body.linearVelocity, w = body.angularVelocity;
            int n = 0;
            float hardest = 0f; int hardestWheel = -1;
            for (int i = 0; i < 4; i++)
            {
                bumpHitClock[i] += dt;
                if (!wheelGrounded[i]) bumpInRubber[i] = false;
                else ridePlane[i] = Vector3.RotateTowards(ridePlane[i], wheelContacts[i].normal, RideDegPerS * Mathf.Deg2Rad * dt, 0f);
                float gap = bumpLimit[i] - suspensionCompression[i];
                bumpOnStop[i] = wheelGrounded[i] && gap <= 0f;
                if (!wheelGrounded[i] || float.IsPositiveInfinity(gap)) continue;
                // SPECULATIVE: a corner that will REACH its stop within this tick
                // is stopped this tick, not one tick late and centimetres deep (a
                // 4 m/s landing covers 6.7 cm per 60 Hz step).
                Vector3 mount = transform.TransformPoint(wheelLocalPos[i]);
                Vector3 nrm = SpringDirection(wheelContacts[i].normal), face = wheelContacts[i].normal;
                Vector3 arm = mount - com;
                float falling = -Vector3.Dot(v + Vector3.Cross(w, arm), nrm);
                if (gap > 0f && gap >= falling * dt) continue;
                // (a face that ends under the wheel within the tick: see StopFaces)
                if (StopFaces && FaceEnds(i, mount, v + Vector3.Cross(w, arm), dt, out Vector3 nextN, out float nextC))
                {
                    StopFaceCount++; face = nextN;
                    // The tyre still struck that edge, though it does not throw the car: the thud, the wheel's damage and
                    // the speed it costs are told as they always were (a curb at 60 mph had fallen silent).
                    float edge = falling + bumpGroundRate[i];
                    if (edge > BottomHitMps && bumpHitClock[i] >= BottomHitWindow)
                    {
                        bumpHitClock[i] = 0f;
                        if (edge > hardest) { hardest = edge; hardestWheel = i; }
                    }
                    gap = bumpLimit[i] - nextC;
                    if (nextC <= 0f || gap > 0f) continue;
                    nrm = SpringDirection(nextN);
                    falling = -Vector3.Dot(v + Vector3.Cross(w, arm), nrm);
                }
                stopIdx[n] = i;
                stopMount[n] = mount;
                stopNormal[n] = nrm;
                stopArm[n] = arm;
                stopFalling[n] = falling;
                // Past the stop: walk back out. Short of it: close no faster than the gap allows.
                stopBias[n] = gap <= 0f ? Mathf.Min(-gap * BumpBiasRate, BumpBiasMax) : -gap / dt;
                if (StopFaces && Vector3.Angle(face, ridePlane[i]) > StopKinkDeg)
                {
                    Vector3 mv = v + Vector3.Cross(w, arm);
                    float fall = Mathf.Max(0f, -mv.y) * Mathf.Max(0f, nrm.y);
                    if (falling > fall) stopBias[n] = Mathf.Min(stopBias[n], fall + StopRiseMps - falling);
                }
                n++;
            }
            if (n == 0) { if (hardestWheel >= 0) Bottomed?.Invoke(hardest, hardestWheel); return; }

            Quaternion frame = body.rotation * body.inertiaTensorRotation;
            Vector3 it = body.inertiaTensor;
            var invI = new Vector3(1f / Mathf.Max(it.x, 1e-3f), 1f / Mathf.Max(it.y, 1e-3f), 1f / Mathf.Max(it.z, 1e-3f));
            for (int k = 0; k < n; k++)
            {
                Vector3 rn = Vector3.Cross(stopArm[k], stopNormal[k]);
                stopK[k] = invM + Vector3.Dot(rn, MulInvInertia(frame, invI, rn));
                stopImpulse[k] = 0f;
            }

            for (int pass = 0; pass < 6; pass++)
                for (int k = 0; k < n; k++)
                {
                    float sep = Vector3.Dot(v + Vector3.Cross(w, stopArm[k]), stopNormal[k]);
                    float d = (stopBias[k] - sep) / stopK[k];
                    float next = Mathf.Max(0f, stopImpulse[k] + d);
                    d = next - stopImpulse[k];
                    stopImpulse[k] = next;
                    v += stopNormal[k] * (d * invM);
                    w += MulInvInertia(frame, invI, Vector3.Cross(stopArm[k], stopNormal[k] * d));
                }

            float horiz = Vector3.ProjectOnPlane(body.linearVelocity, transform.up).magnitude;
            for (int k = 0; k < n; k++)
            {
                int i = stopIdx[k];
                if (bumpOnStop[i]) BumpRubMeters += horiz * dt;
                if (stopImpulse[k] <= 0f) continue;
                body.AddForceAtPosition(stopNormal[k] * stopImpulse[k], stopMount[k], ForceMode.Impulse);
                // The stop's load reaches the road through this tyre.
                wheelLoad[i] += Mathf.Min(stopImpulse[k] / dt, StaticWheelLoadOf(i < 2) * BumpStopLoadCap);
                wheelContacts[i].load = wheelLoad[i];

                // The strike: the body falling onto the stop at this corner, plus
                // the ground coming up under the wheel - counted when the stop
                // actually had to stop something. The two are ONE closing
                // speed: a body already rising off the last bump takes that
                // much off the ground's rise (this was max(0, falling) + rise,
                // which booked a body lifting at 1 m/s over ground rising at
                // 1.5 as a 1.5 m/s strike).
                float strike = Mathf.Max(0f, stopFalling[k] + bumpGroundRate[i]);
                if (strike > BottomHitMps && bumpHitClock[i] >= BottomHitWindow)
                {
                    bumpHitClock[i] = 0f;
                    if (strike > hardest) { hardest = strike; hardestWheel = i; }
                }
            }

            if (hardestWheel >= 0) Bottomed?.Invoke(hardest, hardestWheel);
        }

        /// <summary>Crank drag with the throttle at <paramref name="accelPedal"/>,
        /// Nm: the idle-to-redline fraction of peak torque, faded out as the
        /// pedal goes down. Static so the self-test can pin the FD's 138 Nm at
        /// 100 km/h in third that the field comment derives.</summary>
        public static float EngineBrakeTorque(float peakNm, float rpmNorm, float accelPedal,
                                              float fracIdle, float fracRedline) =>
            peakNm * Mathf.Lerp(fracIdle, fracRedline, Mathf.Clamp01(rpmNorm)) *
            (1f - Mathf.Clamp01(accelPedal));

        void TireForces(float dt)
        {
            float speed = Mathf.Abs(forwardSpeed);
            float accelPedal = currentGear == -1 ? brakeInput : throttleInput;
            float brakePedal = currentGear == -1 ? throttleInput : brakeInput;
            float ratio = GearRatio();

            // Tractive effort and engine drag are tracked separately. They can
            // both be non-zero at part throttle, and only the tractive part may
            // count toward wheelspin.
            float tractionForce = 0f;
            RevLimiterActive = false;
            // Every tick, pedal or not: the boost has to bleed off while the
            // throttle is shut, or a lift would cost nothing.
            float turboMult = TurboTorqueMult(accelPedal, dt);
            if (accelPedal > 0.01f)
            {
                float torque = GetTorqueAtRPM(currentRPM) * accelPedal * turboMult;
                if (shiftTimer > 0f) torque *= 0.15f;
                RevLimiterActive = currentRPM >= revLimitRPM - 50f;
                if (RevLimiterActive) torque *= 0.05f;                  // hard ECU cut
                tractionForce = torque * ratio * finalDrive * drivetrainEfficiency /
                                wheelRadius * faultAccelMult * heatAccelMult;
            }
            // Engine braking, on the driven axle and gear-scaled, so downshifting
            // into a corner actually does something and lift-off rotates the car.
            float driveForce = tractionForce;
            if (accelPedal < 0.99f && currentGear >= 1 && speed > 0.5f)
            {
                float rpmNorm = Mathf.Clamp01((currentRPM - idleRPM) / Mathf.Max(redlineRPM - idleRPM, 1f));
                float tBrake = EngineBrakeTorque(engineBrakePeakNm, rpmNorm, accelPedal,
                                                 engineBrakeFracIdle, engineBrakeFracRedline);
                float fBrake = tBrake * ratio * finalDrive * drivetrainEfficiency / wheelRadius;
                // THE FENCE. rearCircleTotal is rebuilt further down this
                // function, so here it still holds last tick's circle (zero on
                // the very first tick, which is one tick of coasting). It
                // stands in for the front's circle on a front-driver too: the
                // static split is 50/50, and this is a ceiling, not a model.
                fBrake = Mathf.Min(fBrake, EngineBrakeRearCircleShare * rearCircleTotal);
                driveForce -= fBrake * Mathf.Sign(forwardSpeed);
            }

            bool abs = Abs;
            float brakeForceTotal = brakePedal * brakeDemandG * massKg * 9.81f * faultBrakeMult *
                                    (abs ? 1f : BrakeLockHeadroom);

            // Rear-mu collapse: the handbrake shrinks the rear friction circle so
            // the integrator saturates the rear first and yaw develops from the
            // tire model, not from a scripted "drift mode". Collapse mu, NOT
            // cornering stiffness — backwards makes the rear feel numb, not loose.
            // Two collapses, and the DEEPER one wins rather than the two
            // multiplying: a handbrake pull during a clutch kick is still a
            // handbrake pull, not a rear axle with 18% of its grip left.
            float rearMuMult = EbrakeTimer > 0f
                ? 1f - EbrakeMuCollapse * Mathf.Min(1f, EbrakeTimer / EbrakeWindow)
                : 1f;
            if (clutchKickTimer > 0f)
                rearMuMult = Mathf.Min(rearMuMult,
                    1f - ClutchKickMuCollapse * Mathf.Min(1f, clutchKickTimer / ClutchKickWindow));

            // THE PARKING BRAKE. "When I park my car it tends to roll away. It
            // should park in gear and/or with e-brake."
            //
            // It rolled away because NOTHING in this model held a stationary
            // car. brakeForceTotal is the PEDAL only, so the handbrake never
            // reached the low-speed hold below; the handbrake's own branch is
            // gated on speed > 0.3, so a parked car got no lever at all until
            // it was already moving, and then a full rear lock stopped it dead
            // — and released it again the moment it dropped back under 0.3.
            // A car left on the neighbourhood's 15% drive ratcheted down it a
            // third of a metre at a time. Laterally it was worse: fLat is faded
            // to ZERO below 0.6 m/s to stop solver jitter, so a parked car had
            // no sideways grip whatever and slid off any camber it was left on.
            //
            // A DAMPER CANNOT FIX THIS, which is why the existing low-speed
            // hold does not: it opposes VELOCITY, so on a slope it settles at
            // whatever speed makes its force equal gravity's — 3 cm/s with the
            // pedal buried, 11 cm/s on the 0.3 the game applies when it takes
            // the controls away. Non-zero by construction. Static friction does
            // not work like that. It opposes the LOAD, and a parked tyre's load
            // is the component of gravity that runs along the car.
            //
            // So: cancel that component outright, up to the grip the tyre
            // actually has, and keep a stiff damper on top of it for solver
            // residue. Above the tyres' grip it still slides — a car parked on
            // ice, or across a 1-in-1 bank, should.
            //
            // NOT while the throttle is open: a standing burnout is throttle
            // plus handbrake at zero road speed, and a hold that fought it
            // would make the smokiest thing a car can do the quietest. Which is
            // the same argument the scrub model makes twenty lines down.
            //
            // GATED ON THE WHOLE BODY, not on forwardSpeed, and this is the one
            // place in the solver where that distinction is not pedantry.
            // `speed` is Abs(forwardSpeed) — the component along the car's nose
            // — so a car travelling SIDEWAYS reads as stationary by it. Every
            // 0.3 m/s gate in this function shares that blind spot, which is
            // half of why a car left on a cambered street drifted off it. But
            // it cuts both ways: a car properly sideways mid-drift also reads
            // near zero, and seizing THAT would clamp full lateral grip onto
            // the exact moment the whole drift layer exists to allow. The
            // angular gate is the second half of the same guard — a car
            // spinning on the spot is not parked either.
            bool atRest = Body.linearVelocity.magnitude <= ParkHoldSpeed &&
                          Body.angularVelocity.magnitude <= ParkHoldSpin;
            // AND IT LATCHES ON ITS OWN once the car has been still for a
            // moment, which is the whole of "car still rolls away when
            // parked". The hold only ever engaged while a pedal or the lever
            // was HELD, so the instant the player let go of both — which is
            // what parking is — nothing was holding the car and any gradient
            // took it. And it could not re-engage afterwards: once the roll
            // passes ParkHoldSpeed, atRest is false and the test can never
            // become true again.
            //
            // Cheap to get right because the timer runs while braking too, so
            // a car brought to a stop on the pedal has already earned the
            // latch by the time the pedal comes up, and the hold is continuous
            // with no moment of freewheel in between. Any throttle drops it on
            // the same tick — accelPedal gates the whole expression — so
            // pulling away is unaffected, and a driver who wants to roll a
            // slope just touches the pedal.
            if (atRest && accelPedal < 0.02f) parkRestTimer += dt;
            else parkRestTimer = 0f;
            bool parkHold = atRest && accelPedal < 0.02f &&
                            (handbrakeInput || brakePedal > 0.5f ||
                             parkRestTimer >= ParkAutoSeconds);
            int groundedAll = 0;
            for (int i = 0; i < 4; i++) if (wheelGrounded[i]) groundedAll++;
            // Shared over the wheels holding the car up, so a car with a wheel
            // in the air is held by the three that are down rather than by a
            // quarter of itself four times.
            //
            // The load each one carries is resolved in ITS OWN axes, down in
            // the loop, not in the chassis's. A tyre's force can only ever be
            // applied along wheelForward and wheelRight, and on a car left with
            // lock on those are up to 34 degrees round from the body's — so a
            // hold computed against transform.forward and then applied along
            // the steered axis is the right magnitude pointing the wrong way,
            // and the part that misses is a sideways shove the damper then has
            // to argue with. The two axes are orthogonal and both lie in the
            // ground plane, so a dot product each captures the whole of the
            // in-plane load with nothing left over.
            float parkShareKg = groundedAll > 0 ? massKg / groundedAll : 0f;
            Parked = parkHold;
            Vector3 parkOff = Vector3.zero;
            if (parkHold && LeftCarRules)
            {
                if (!parkAnchored || (Body.position - parkAnchor).sqrMagnitude > ParkAnchorSlack * ParkAnchorSlack)
                { parkAnchor = Body.position; parkAnchored = true; }
                parkOff = Body.position - parkAnchor;
            }
            else parkAnchored = false;

            // Only tractive effort counts toward wheelspin. Engine drag would
            // otherwise report wheelspin on a lift, firing the power-oversteer
            // yaw injector every time the player came off the throttle.
            float totalDriveDemand = Mathf.Abs(tractionForce);
            float frontCircleTotal = 0f;
            rearCircleTotal = 0f;
            float frontSlipSum = 0f, rearSlipSum = 0f;
            int frontCount = 0, rearCount = 0;
            // A body the replay (or anything else) is moving by hand has no
            // tread on the road: nothing it does there is a deflection.
            if (Body.isKinematic)
            {
                System.Array.Clear(patchLat, 0, 4);
                System.Array.Clear(patchLong, 0, 4);
            }

            // Count grounded wheels per axle BEFORE distributing force. The old
            // code split drive and brake force by a flat 0.5 per wheel, so with
            // one wheel of an axle in the air half that axle's force silently
            // vanished instead of moving to the wheel that could still use it.
            int groundedFront = 0, groundedRear = 0;
            for (int i = 0; i < 4; i++)
            {
                if (!wheelGrounded[i]) continue;
                if (i < 2) groundedFront++; else groundedRear++;
            }
            float frontShare = frontDriveShare;
            float rearShare = 1f - frontDriveShare;

            // Axle loads for the differential. wheelLoad[] is a COMPLETED pass
            // by now — SuspensionAndLoads runs one call earlier in FixedUpdate —
            // so a load-biased diff needs no restructuring of the loop below,
            // only a different share going into it.
            float frontAxleLoad = 0f, rearAxleLoad = 0f;
            for (int i = 0; i < 4; i++)
            {
                if (!wheelGrounded[i]) continue;
                if (i < 2) frontAxleLoad += wheelLoad[i]; else rearAxleLoad += wheelLoad[i];
            }
            // LOAD SENSITIVITY reads each wheel against the mean of the
            // grounded ones (TyreLoadSensitivity).
            int groundedAxles = groundedFront + groundedRear;
            float loadMean = groundedAxles > 0 ? (frontAxleLoad + rearAxleLoad) / groundedAxles : 0f;

            for (int i = 0; i < 4; i++)
            {
                // A tyre in the air has no patch to deflect.
                if (!wheelGrounded[i]) { patchLat[i] = 0f; patchLong[i] = 0f; continue; }
                bool front = i < 2;
                Vector3 mount = transform.TransformPoint(wheelLocalPos[i]);
                Vector3 contact = mount - transform.up * (restLength + WheelRadiusOf(i) - suspensionCompression[i]);

                Quaternion steerRot = SteerRotFor(i);
                Vector3 wheelForward = steerRot * transform.forward;
                Vector3 wheelRight = steerRot * transform.right;

                Vector3 contactVel = Body.GetPointVelocity(contact);
                float vLong = Vector3.Dot(contactVel, wheelForward);
                float vLat = Vector3.Dot(contactVel, wheelRight);
                float slip = Mathf.Atan2(vLat, Mathf.Max(Mathf.Abs(vLong), slipEpsilon));

                if (front) { frontSlipSum += slip; frontCount++; }
                else { rearSlipSum += slip; rearCount++; }

                float Fz = wheelLoad[i];
                // The load the tyre can USE: its friction and its cornering
                // stiffness both scale with it (TyreLoadSensitivity).
                float FzGrip = loadMean > 1f ? Fz * LoadMuFactor(Fz / loadMean) : Fz;
                float mu = wheelGrip[i] * gripBonus * faultGripMult *
                           (front ? tireMuFront : tireMuRear) * CamberMu(front);
                if (!front) mu *= rearMuMult;
                float circle = mu * FzGrip * TyreLoadGain;
                // FULL circle, not the combined-slip reduced cap: using the
                // reduced one inflates the wheelspin ratio during a slide and
                // the yaw injector runs away.
                if (front) frontCircleTotal += circle; else rearCircleTotal += circle;

                float fLong = 0f;
                float longCap = circle * CombinedSlipFactor(Mathf.Abs(slip));
                // What the wheel was ASKED for along its own axis, before the
                // friction circle took its cut, kept as two numbers because the
                // two ways of exceeding it look nothing alike. The DELIVERED
                // force cannot tell them apart — a locked wheel, a spinning one
                // and a perfectly gripping one all report exactly longCap — so
                // the demand is the only place the difference survives, and it
                // is what the marks and the smoke are made of.
                float driveDemand = 0f, brakeDemand = 0f;

                // Drive torque goes to the driven axle(s), divided among the
                // wheels of that axle still touching the road.
                float axleShare = front ? frontShare : rearShare;
                int axleWheels = front ? groundedFront : groundedRear;
                if (axleShare > 0f && axleWheels > 0)
                {
                    // THE DIFFERENTIAL. An open one splits evenly; a locked one
                    // feeds the loaded wheel, whose friction circle is bigger by
                    // exactly the same ratio, which is why locking buys traction
                    // rather than just moving the problem.
                    //
                    // With every lock at zero this reduces to
                    // driveForce * axleShare / axleWheels — bit-for-bit the line
                    // it replaced. That is what keeps every AI car and every car
                    // without an LSD driving exactly as it did.
                    float even = 1f / axleWheels;
                    float axleLoad = front ? frontAxleLoad : rearAxleLoad;
                    float loadShare = (axleWheels > 1 && axleLoad > 1f) ? Fz / axleLoad : even;

                    // Preload is a fixed clamping force in the plate pack: it
                    // dominates when there is little torque about and washes out
                    // when there is a lot. That is what makes an LSD felt on
                    // corner ENTRY and not only on the way out.
                    float axleDemandN = Mathf.Abs(driveForce * axleShare);
                    float preloadT = axleDemandN > 1f
                        ? Mathf.Clamp01(diffPreloadN / axleDemandN) : 0f;
                    float lockT = Mathf.Max(preloadT,
                        driveForce >= 0f ? diffAccelLock : diffDecelLock);

                    driveDemand = driveForce * axleShare * DiffShare(loadShare, even, lockT);
                    fLong = Mathf.Clamp(driveDemand, -longCap, longCap);
                }
                // Throttle on a car going the other way - see SpinAgainstShare.
                // The gear pushes one way (the sign of its ratio), the tyre is
                // travelling the other. Engine braking also opposes vLong, but
                // it pushes against the GEAR's direction, so it never counts.
                bool spinAgainst = driveDemand != 0f && accelPedal > 0.05f && Mathf.Abs(vLong) > 0.5f &&
                                   Mathf.Sign(driveDemand) == Mathf.Sign(ratio) &&
                                   Mathf.Sign(vLong) != Mathf.Sign(ratio);
                if (spinAgainst)
                    fLong = Mathf.Sign(driveDemand) *
                            Mathf.Max(Mathf.Abs(fLong), longCap * SpinAgainstShare * Mathf.Clamp01(accelPedal));

                // Below the solver-jitter floor the brakes still hold the car:
                // without this the car creeps off on any gradient with the
                // pedal buried, which reads as a broken handbrake.
                if (brakeForceTotal > 0f && speed <= 0.3f)
                {
                    // Scale with velocity instead of taking its sign: at a
                    // near-standstill the sign flips on solver noise, and a
                    // bang-bang force that flips with it buzzes the car.
                    float hold = Mathf.Clamp(vLong * 4f, -1f, 1f);
                    fLong -= hold * Mathf.Min(brakeForceTotal * 0.25f, longCap);
                }
                if (brakeForceTotal > 0f && speed > 0.3f)
                {
                    // LOAD-SENSITIVE, which is what a proportioning valve is
                    // for and why trail-braking used to spin the car.
                    //
                    // The split was a fixed fraction of pedal force with no
                    // reference to what the axle was carrying, while weight
                    // transfer under 0.9 g takes about a third of the load off
                    // the rear. So at full pedal a rear wheel spent ~85% of its
                    // shrunken friction circle on stopping and a front wheel
                    // ~64% of its grown one — and a wheel at its longitudinal
                    // cap has EXACTLY zero lateral grip left, with no
                    // transition. Braking into a corner therefore removed the
                    // rear's cornering force first, every time. "Even using
                    // front brakes (not e-brake) while turning initiates a
                    // drift."
                    //
                    // Half the bias now follows the live axle loads, so the
                    // rear demand falls as the nose dives. Half, not all,
                    // because the fixed number is the car's brake hardware and
                    // the player can still dial it in the garage.
                    float fixedShare = front ? brakeFrontShare : (1f - brakeFrontShare);
                    float totalLoad = frontAxleLoad + rearAxleLoad;
                    // Clamped, because wheelLoad is a raw spring+damper
                    // reading and an axle with one wheel in the air reports
                    // half of what it is carrying. A proportioning valve
                    // shifts the bias; it does not hand one axle everything.
                    float loadShareAxle = totalLoad > 1f
                        ? Mathf.Clamp((front ? frontAxleLoad : rearAxleLoad) / totalLoad, 0.4f, 0.75f)
                        : 0.5f;
                    float share = Mathf.Lerp(fixedShare, loadShareAxle, BrakeLoadSensitivity);
                    int brakeWheels = Mathf.Max(1, front ? groundedFront : groundedRear);
                    brakeDemand = brakeForceTotal * share / brakeWheels;
                    // NO ABS: a front wheel asked for more than its circle
                    // (engine braking on a front-driver included) LOCKS, and
                    // stays locked until the pedal eases - see
                    // BrakeLockHeadroom. The force itself is set further down.
                    if (!abs && front)
                    {
                        float asked = brakeDemand + Mathf.Max(0f, -Mathf.Sign(vLong) * fLong);
                        if (asked > longCap) wheelLocked[i] = true;
                        else if (asked < longCap * LockReleaseFrac) wheelLocked[i] = false;
                    }
                    else wheelLocked[i] = false;
                    fLong -= Mathf.Sign(vLong) * Mathf.Min(brakeDemand, longCap);
                }
                else wheelLocked[i] = false;
                // THE BRAKES NEVER LOCK A WHEEL, and this is the whole of
                // "every tap on the brake made the car want to go sideways"
                // coming down Beech Gap.
                //
                // Engine braking lands in fLong first (up to
                // EngineBrakeRearCircleShare of the circle, on the driven
                // axle), and the pedal is then SUBTRACTED on top of it with no
                // second look at the circle -- so the two together could ask a
                // rear wheel for more longitudinal force than it has, and
                // latCap = sqrt(circle^2 - fLong^2) below then came out at
                // exactly ZERO. Not reduced: zero. On a 7% descent in gear the
                // rear axle is carrying engine braking the whole way down, so
                // a firm pedal there removed every newton of the rear's
                // cornering force in one tick, while the front -- no engine
                // braking, more load -- kept most of its own. That is a car
                // that oversteers on every brake application, and it is worse
                // the faster and the steeper the road.
                //
                // A real car has ABS; a Black Box car has perfect ABS. So the
                // TOTAL braking demand on a wheel is held under a share of its
                // circle, lower on the rear than the front, which leaves the
                // rear more cornering force than the front under hard braking
                // -- hard braking into a corner now understeers, which is the
                // stable, catchable, NFS answer. The share is on the total, so
                // engine braking spends the same budget the pedal does rather
                // than a budget of its own.
                //
                // On braking only. Traction is left alone: wheelspin is the
                // yaw injector's input and the burnout is the smokiest thing
                // in the game on purpose.
                {
                    // With ABS off the FRONT is the driver's to lock; the rear
                    // keeps its cap (the proportioning valve). A wheel spun
                    // against the travel is not braking at all.
                    bool braking = Mathf.Sign(fLong) != Mathf.Sign(vLong) && Mathf.Abs(vLong) > 0.3f &&
                                   !spinAgainst && (abs || !front);
                    float lockShare = front ? FrontBrakeLockShare : RearBrakeLockShare;
                    if (braking && Mathf.Abs(fLong) > longCap * lockShare)
                        fLong = -Mathf.Sign(vLong) * longCap * lockShare;
                }
                // STATIC GRIP, FORE AND AFT (see StaticGripOn): a BRAKED wheel
                // at a crawl is stuck to the road by its pads the way the tread
                // is stuck by friction, up to what the brake can hold - the
                // pedal's share (the same quarter of the pedal force the
                // low-speed hold above used) and, on the rear, the lever. The
                // velocity damper above settles at a creep on any grade by
                // construction; this is a spring on how far the patch has
                // moved since the brake caught it. Not with the throttle open
                // (a brake-and-throttle launch is the driver's), not on a free
                // wheel, and above StaticGripGone not at all.
                //
                // PARKED (the hold below) is every wheel held to its circle -
                // the game's "in gear, lever on" - through the same patches.
                // The hold's own arithmetic shared the car's weight EVENLY over
                // the wheels and anchored only the centre of mass, so on a bank
                // a car that is not 50:50 front to rear was pushed round by a
                // couple the anchor cannot see: 2F x (a - b) about the CG, a
                // few hundred N.m, balanced only by the hold's velocity damper
                // at a steady yaw of about 0.02 rad/s - every car on the Lake
                // Lure grid turned 22 degrees in 20 s while its centre stayed
                // put. Four anchored patches cannot turn.
                float vPlaneW = Mathf.Sqrt(vLong * vLong + vLat * vLat);
                float staticW = StaticGripOn ? StaticGripWeight(vPlaneW) : 0f;
                float C = corneringStiffness * FzGrip * (TyreLoadGainOnStiffness ? TyreLoadGain : 1f);
                if (staticW > 0f && accelPedal < 0.02f)
                {
                    float brakeHold = brakeForceTotal > 0f ? brakeForceTotal * 0.25f : 0f;
                    if (!front && handbrakeInput) brakeHold += circle * 0.9f;
                    if (parkHold) brakeHold = longCap;
                    brakeHold = Mathf.Min(brakeHold, longCap);
                    if (brakeHold > 0f)
                    {
                        float pl = patchLong[i];
                        float fHold = PatchForce(ref pl, vLong, 0f, C, Fz / 9.81f, brakeHold, dt);
                        patchLong[i] = pl;
                        fLong += (fHold - fLong) * staticW;
                    }
                    else patchLong[i] = 0f;
                }
                else patchLong[i] = 0f;
                // PARKED: this tyre holds its share of the car, full stop. It
                // REPLACES the demand rather than adding to it — a parked wheel
                // is not braking against a drive torque, it is standing still,
                // and at this speed with the throttle shut there is nothing in
                // fLong to preserve anyway (tractive effort is zero below 0.02
                // pedal and engine braking is gated at 0.5 m/s).
                // (With static grip on, the patches above are the hold.)
                if (parkHold && !StaticGripOn)
                    fLong = Mathf.Clamp(
                        -Vector3.Dot(Physics.gravity, wheelForward) * parkShareKg
                        - vLong * ParkHoldDamp * parkShareKg
                        - Vector3.Dot(parkOff, wheelForward) * ParkHoldStiff * parkShareKg, -longCap, longCap);
                bool handLocked = !front && handbrakeInput && speed > 0.3f;
                if (handLocked)
                {
                    fLong = -Mathf.Sign(vLong) * Mathf.Min(circle * 0.9f, Mathf.Abs(fLong) + circle * 0.6f);
                    // A pulled handbrake is a locked rear wheel by definition,
                    // whatever the arithmetic above worked out — the pads are
                    // not modulating anything. Say so, or a flick of the lever
                    // marks the road only in proportion to how hard the car
                    // happened to be braking already.
                    brakeDemand = circle * (1f + 1f / LockSharpness);
                }

                // Contact-patch scrub, for the marks and the smoke.
                //
                // Laterally the free part is the slip a tyre needs to make grip
                // AT ALL — tan(SlipPeak) of the rolling speed — and only the
                // excess is rubber moving over tarmac. Without that subtraction
                // every corner taken at walking pace paints a black line.
                //
                // Longitudinally a wheel asked for more than its circle can
                // give has stopped matching road speed, and the two ways that
                // happens are NOT symmetric. A locked wheel slides at whatever
                // speed the car is doing, so at a crawl it barely scrubs. A
                // SPINNING one is the opposite: the less the car is moving the
                // faster the tyre is turning relative to the road, and a
                // standing burnout — road speed zero — is the single smokiest
                // thing a car can do. Taking |vLong| for both would make it the
                // quietest.
                float driveOver = longCap > 1f
                    ? Mathf.Clamp01((Mathf.Abs(driveDemand) / longCap - 1f) * LockSharpness) : 0f;
                float brakeOver = longCap > 1f
                    ? Mathf.Clamp01((brakeDemand / longCap - 1f) * LockSharpness) : 0f;
                if (!handLocked) brakeOver *= AbsScrub;
                float rollSpeed = Mathf.Abs(vLong);
                float longSlide = Mathf.Max(driveOver * Mathf.Max(rollSpeed, SpinScrubSpeed),
                                            brakeOver * rollSpeed);
                // A wheel spun against the road slides at least at road speed.
                if (spinAgainst) longSlide = Mathf.Max(longSlide, rollSpeed);
                float latSlide = Mathf.Max(0f, Mathf.Abs(vLat) - rollSpeed * SlipPeakTan);
                wheelContacts[i].slide = Mathf.Sqrt(latSlide * latSlide + longSlide * longSlide);
                wheelContacts[i].longSlide = longSlide;
                wheelContacts[i].forward = wheelForward;
                // What the drawn wheel does with it (WheelTurn136): read by UpdateWheelVisuals, by no force.
                wheelRoadMps[i] = vLong;
                wheelStands[i] = handLocked || parkHold || wheelLocked[i];
                wheelRunsAhead[i] = 0f;
                if (driveOver > 0f && !wheelStands[i])
                {
                    float ahead = driveOver * Mathf.Max(rollSpeed, SpinScrubSpeed);
                    if (spinAgainst) ahead = Mathf.Max(ahead, rollSpeed);
                    float way = Mathf.Sign(driveDemand);
                    if (ratio != 0f && way == Mathf.Sign(ratio))
                    {
                        // Power: no faster than the engine can turn it in this gear.
                        float limit = revLimitRPM / (Mathf.Abs(ratio) * finalDrive) * (2f * Mathf.PI / 60f) * WheelRadiusOf(i);
                        wheelRunsAhead[i] = way * Mathf.Min(ahead, Mathf.Max(0f, limit - way * vLong));
                    }
                    else wheelRunsAhead[i] = -Mathf.Sign(vLong) * Mathf.Min(ahead, rollSpeed);   // engine braking past the grip drags it slower, never backwards
                }

                float fLat = TireCurve(slip, C);
                float latCap = Mathf.Sqrt(Mathf.Max(circle * circle - fLong * fLong, 0f));
                fLat = Mathf.Clamp(fLat, -latCap, latCap);
                // Only fade lateral force right at a standstill, to stop solver
                // jitter. Fading it out to 2 m/s made the tires let go at parking
                // speeds, which is most of why the car felt unbound from the road.
                fLat *= Mathf.Clamp01(contactVel.magnitude / 0.6f);
                // STATIC GRIP, ACROSS (see StaticGripOn): at a crawl the patch
                // model takes over from the slip model above, which is a
                // damper there - no force at rest - and an UNSTABLE one: its
                // sideways stiffness C / max(|vLong|, slipEpsilon) per m/s,
                // applied explicitly at 60 Hz, is past the stability limit
                // below about 0.9 m/s of rolling speed (11 g dt / 2v > 1), so a
                // car crawling on a bank chattered sideways every other tick
                // and walked downhill while it did. Above StaticGripGone this
                // only keeps the patch in step with the slip model's force, so
                // slowing into the blend starts from the force the car has.
                if (StaticGripOn)
                {
                    float kPatch = C / StaticRelaxLen;
                    if (staticW > 0f)
                    {
                        float fPatch = PatchForce(ref patchLat[i], vLat, vLong, C, Fz / 9.81f, latCap, dt);
                        fLat += (fPatch - fLat) * staticW;
                    }
                    else
                        patchLat[i] = kPatch > 1f ? Mathf.Clamp(-fLat / kPatch, -latCap / kPatch, latCap / kPatch) : 0f;
                }

                // A LOCKED WHEEL is a block of rubber sliding over the road: one
                // force, LockedSlideMu of its circle, straight against its own
                // travel. Where the wheel points no longer matters - that is why
                // a locked front does not steer - and all of that travel is
                // rubber on tarmac, so it marks, smokes and screeches in full.
                if (wheelLocked[i] && !parkHold)
                {
                    float vPlane = Mathf.Sqrt(vLong * vLong + vLat * vLat);
                    if (vPlane > 0.3f)
                    {
                        float fSlide = circle * LockedSlideMu;
                        fLong = -fSlide * vLong / vPlane;
                        fLat = -fSlide * vLat / vPlane;
                        wheelContacts[i].slide = vPlane;
                        wheelContacts[i].longSlide = vPlane;
                    }
                }
                // EXCEPT WHEN PARKED, where that fade is the bug: a stationary
                // car has no slip angle, so TireCurve gives it nothing to fade
                // in the first place, and the multiply then takes away the last
                // of it. A parked tyre on a cambered street holds sideways for
                // the same reason it holds fore-and-aft, and by the same
                // arithmetic — the load, not the velocity.
                // (With static grip on, the patch already holds it - see the
                // fore-and-aft block for why the even split must not.)
                if (parkHold && !StaticGripOn)
                    fLat = Mathf.Clamp(
                        -Vector3.Dot(Physics.gravity, wheelRight) * parkShareKg
                        - vLat * ParkHoldDamp * parkShareKg
                        - Vector3.Dot(parkOff, wheelRight) * ParkHoldStiff * parkShareKg, -latCap, latCap);

                wheelContacts[i].latForce = fLat;
                wheelContacts[i].slipAngle = slip;
                wheelContacts[i].gripCircle = circle;
                // FEEL-1220: the share of this tyre's friction circle in use (read by the squeal; no force changes).
                wheelContacts[i].use = circle > 1f ? Mathf.Sqrt(fLong * fLong + fLat * fLat) / circle : 0f;
                Body.AddForceAtPosition(wheelForward * fLong + wheelRight * fLat, contact);
            }

            frontSlipAngle = frontCount > 0 ? frontSlipSum / frontCount : 0f;
            rearSlipAngle = rearCount > 0 ? rearSlipSum / rearCount : 0f;

            // Wheelspin is per-AXLE: a 4WD splitting torque two ways can be
            // within grip at the front and over it at the rear, and it is the
            // worse axle that is actually spinning.
            wheelspinRatio = Mathf.Max(
                AxleSpin(totalDriveDemand * frontShare, frontCircleTotal),
                AxleSpin(totalDriveDemand * rearShare, rearCircleTotal));
            // WELDED DIFF, the half of it the lock cannot express. There IS a
            // left/right differential now (see DiffShare in TireForces), and a
            // weld drives it fully locked both ways — but locking only decides
            // where the torque goes. The other reason people weld a diff is that
            // the driven wheels break away together
            // instead of the open diff dumping torque into whichever one gave up
            // first. Scaling the spin ratio is the honest single-knob version of
            // that: it is the input to the yaw injector, so the car lights up its
            // rear earlier and holds the slide, which is the mod's whole point.
            // Deliberately modest — this multiplies a term the drift feel was
            // tuned around, and a welded diff should change the car's manners,
            // not re-tune it.
            if (weldedDiff) wheelspinRatio *= WeldedSpinGain;
            wheelSpin = Mathf.MoveTowards(wheelSpin, Mathf.Clamp01(wheelspinRatio), dt * 4f);
        }

        static float AxleSpin(float demand, float cap) =>
            cap > 1f ? Mathf.Min(2f, Mathf.Max(0f, Mathf.Abs(demand) - cap) / cap) : 0f;

        /// <summary>
        /// Hysteresis state machine over per-axle slip. Not cosmetic: it is a
        /// mode switch for steering authority, yaw damping, and the wheelspin
        /// multiplier. The 6-to-18-degree band is what stops mode chatter.
        /// </summary>
        void UpdateDriftState(Vector3 vel)
        {
            // A DRIFT IS A REAR-AXLE EVENT, and measuring it as
            // max(front, rear) is why turning the wheel drifted the car.
            //
            // Front slip is computed in the STEERED wheel frame, so for the
            // first tenth of a second after a steering input the contact
            // velocity still points down the old heading and the front slip
            // angle is essentially the road-wheel angle itself. Lock is 34 deg
            // at rest falling to 12 at 55 m/s — above the 18.3 deg entry
            // threshold everywhere below about 40 m/s — so a hard turn-in at
            // any ordinary speed tripped the drift flag off the FRONT axle
            // while the rear was still planted. That flag is a mode switch:
            // the lateral stabilizer, the yaw damper, the injector and the
            // steering lock all change with it, so understeer was being
            // answered with the loose-car settings. Reported as "just tapping
            // the turn initiates a drift".
            //
            // Two measures now, and both have to agree: the REAR tyres are
            // past their peak, AND the whole car is pointing away from where
            // it is going. The second is what separates a rear axle working
            // hard in a fast corner from a car that is actually sideways.
            float rearSlip = Mathf.Abs(rearSlipAngle);
            // MEASURED OFF THE NOSE, and REVERSING IS NOT A DRIFT.
            //
            // chassisSlipAngle is the signed angle between where the car is
            // going and where it points, so a car in reverse reads pi — which
            // sails past the entry threshold AND can never satisfy the exit
            // one. Backing out of a parking space in an arc would have set the
            // drift state and latched it there for the whole manoeuvre, with
            // the stabilizer faded off and the yaw damper halved. Reversing is
            // its own thing: the slip measure is folded about 90 degrees so a
            // car travelling backwards reads as pointing STRAIGHT backwards
            // rather than as maximally sideways, and the drift layer simply
            // does not apply to it.
            float bodySlip = Mathf.Abs(chassisSlipAngle);
            if (bodySlip > Mathf.PI * 0.5f) bodySlip = Mathf.PI - bodySlip;
            bool ebrakeActive = EbrakeTimer > 0f;

            if (Mathf.Abs(forwardSpeed) < DriftStopSpeed && vel.magnitude < DriftStopSpeed)
            {
                Drifting = false;      // deliberately does not clear postDriftTimer
            }
            else if (Drifting)
            {
                // A GESTURE WINDOW HOLDS THE STATE, both of them. Without the
                // clutch-kick term this exits on the very next tick whenever
                // the kick has not yet loosened the rear, the entry branch
                // sets it again the tick after, and the flag chatters at 25 Hz
                // — refreshing postDriftTimer the whole time, so a kick that
                // did not take locks the player out of a drift for half a
                // second afterwards. Exactly the feature they asked for,
                // failing quietly.
                // Or it has simply slowed out of drift territory with nothing
                // asking for it: a slide begun at 90 mph must not still be the
                // "drift state" at walking pace - see DriftFullSpeed.
                bool slowedOut = vel.magnitude < DriftNoneSpeed && !DriftRequested();
                // WET TARMAC: the slide lives on to a smaller exit (WetDriftExit).
                float exitT = Mathf.Lerp(1f, WetDriftExit, wetT);
                if ((rearSlip < DriftExitSlip * exitT && bodySlip < DriftExitBodySlip * exitT || slowedOut) &&
                    !ebrakeActive && clutchKickTimer <= 0f)
                {
                    Drifting = false;
                    postDriftTimer = PostDriftLockout;
                }
            }
            else
            {
                // A gesture is a request: the handbrake's window, and a clutch
                // kick's. On the ENTRY branch only — folding the kick into
                // ebrakeActive would also block the EXIT for its whole window,
                // which is the latch this pass exists to remove.
                if (ebrakeActive || clutchKickTimer > 0f) Drifting = true;
                else if (rearSlip > DriftEnterSlip * Mathf.Lerp(1f, WetDriftEnter, wetT) &&
                         bodySlip > DriftEnterBodySlip && postDriftTimer <= 0f) Drifting = true;
            }
        }

        /// <summary>
        /// Deletes sideways velocity at the CG. This is the arcade stabilizer
        /// that separates an NFS-style car from a simulator: the tire model alone
        /// lets the whole car drift laterally whenever grip is exceeded, which
        /// reads as the wheels not being attached to the road. Damping the
        /// lateral component directly makes the car track where it is pointed,
        /// and backing the gain off while drifting keeps deliberate slides alive.
        /// </summary>
        void ApplyLateralStabilizer()
        {
            if (!anyWheelGrounded) return;
            float vLat = Vector3.Dot(Body.linearVelocity, transform.right);
            if (Mathf.Abs(vLat) < LateralDampDeadzone) return;

            // WET TARMAC: a lazier catch and a longer-lived slide (see WetRecovery).
            float k = Mathf.Lerp(lateralDampGrip * Mathf.Lerp(1f, WetRecovery, wetT),
                                 lateralDampDrift * Mathf.Lerp(1f, WetDriftHold, wetT), DriftBlend);
            // Stand down after an impact, or the hit is deleted before the player
            // can see it — the damper would pull the car straight within ~3 ticks.
            k *= 1f - impactStabilizerCut * ImpactGrace01;
            // Fade in with speed so low-speed manoeuvring is not rail-roaded.
            float speedFade = Mathf.Clamp01(Mathf.Abs(forwardSpeed) / LateralDampFadeSpeed);
            // The assist works on the road's grip: its cap falls with the weather's.
            float cap = lateralDampMaxG * roadSurfaceGrip * 9.81f;
            float accel = Mathf.Clamp(-vLat * k * speedFade, -cap, cap);
            Body.AddForce(transform.right * (accel * massKg), ForceMode.Force);
            // IN A SLIDE THE MOMENTUM IS TURNED, NOT DELETED (see
            // SlideMomentumKeep): the speed the lateral pull takes,
            // d|v|/dt = vLat * accel / |v|, handed back along the nose -
            // vFwd * aFwd + vLat * accel = 0 keeps |v|. Never more than the
            // stabilizer's own cap, never going backwards.
            float vFwd = Vector3.Dot(Body.linearVelocity, transform.forward);
            if (DriftBlend > 0f && vFwd > 2f)
            {
                float give = Mathf.Min(-(vLat * accel) / vFwd, cap) * SlideMomentumKeep * DriftBlend;
                if (give > 0f) Body.AddForce(transform.forward * (give * massKg), ForceMode.Force);
            }
        }

        void ApplyYawLayer(float dt)
        {
            float steerMag = Mathf.Abs(SteerCommand);   // actuated lock, not the stick — see SteerCommand
            float yawRate = Vector3.Dot(Body.angularVelocity, transform.up);

            // --- wheelspin yaw boost: the injector that makes throttle rotate
            // the car. Models a spinning rear tire producing rotation the linear
            // slip-angle model cannot capture.
            float steerGate = EbrakeTimer > 0f ? InjectorSteerGateEbrake : InjectorSteerGate;
            // Fade the injector in with speed. First gear makes ~12.7 kN against
            // ~6.8 kN of rear grip, so wheelspinRatio is near 1 the moment you
            // touch the throttle from rest — ungated, that alone rotates a
            // stationary car, which reads as pivoting about the rear axle.
            float injectorFade = Mathf.Clamp01(
                (Mathf.Abs(forwardSpeed) - yawInjectorMinSpeed) /
                Mathf.Max(yawInjectorFullSpeed - yawInjectorMinSpeed, 0.01f));
            // Power oversteer needs a driven REAR axle. A front-driver that
            // lights up its tires understeers instead, so the injector is gated
            // off entirely for FWD and scaled down for 4WD.
            float layoutGain = 1f - frontDriveShare;
            // Not while going backwards: wheels spun against a slide are
            // stopping the car, not power oversteer (see SpinAgainstShare).
            if (wheelspinRatio > 0f && injectorFade > 0f && steerMag > steerGate && forwardSpeed > 0f &&
                postDriftTimer <= 0f && anyWheelGrounded && layoutGain > 0.05f)
            {
                float mult = Mathf.Lerp(InjectorGrip,
                                        EbrakeTimer > 0f ? InjectorEbrake : InjectorDrift,
                                        DriftBlend);
                float surfMult = onRoad ? 1.0f : InjectorOffroadMult;
                float arm = wheelbase * InjectorArmShare;
                float torque = Mathf.Sign(steerCommandDeg) * steerMag * wheelspinRatio *
                               arm * rearCircleTotal * InjectorCircleShare * mult * surfMult *
                               wheelspinYawGain * injectorFade * layoutGain;
                Body.AddTorque(transform.up * torque, ForceMode.Force);
            }

            // --- four-tier yaw damping (table and rationale at the const block)
            bool steerNeutral = steerMag < YawSteerNeutral;
            bool driverIdle = steerMag < YawDriverIdleInput &&
                              throttleInput < YawDriverIdleInput && !handbrakeInput;
            float slipT = Mathf.Clamp01(
                (Mathf.Abs(chassisSlipAngle) - YawSlipRampStart) / YawSlipRampWidth);
            bool counterSteering = Drifting && steerMag > YawCounterSteerInput &&
                                   Mathf.Abs(yawRate) > YawCounterSteerRate &&
                                   Mathf.Sign(steerCommandDeg) != Mathf.Sign(yawRate);

            if (Drifting)
            {
                float loose;
                if (driverIdle) loose = YawDampIdle;
                else if (steerNeutral) loose = Mathf.Lerp(YawDampNeutralMin, YawDampNeutralMax, slipT);
                else if (counterSteering) loose = YawDampCounter;
                else loose = YawDampCommitted;   // committed slide still feels loose
                // Faded in with how sideways the car is, not switched on with
                // the flag — see DriftBlend.
                yawDamp = Mathf.Lerp(yawDampGrip * Mathf.Lerp(1f, WetRecovery, wetT), loose, DriftBlend);
            }
            else yawDamp = yawDampGrip * Mathf.Lerp(1f, WetRecovery, wetT);   // WET TARMAC: a lazier catch

            // Damp only the yaw component, in the body frame — leave roll/pitch alone.
            Vector3 w = Body.angularVelocity;
            float newYaw = yawRate * Mathf.Max(0f, 1f - yawDamp * dt);
            Body.angularVelocity = w + transform.up * (newYaw - yawRate);

            // --- counter-steer assist: never catches a deliberate slide, and
            // backs off as the player steers, so held-opposite-lock is untouched.
            if (countersteerAssist > 0f && EbrakeTimer <= 0f && clutchKickTimer <= 0f && !handbrakeInput &&
                forwardSpeed > CountersteerMinSpeed)
            {
                float excess = Mathf.Abs(chassisSlipAngle) - CountersteerDeadzone;
                // Both of these were declared as named constants above and then
                // shadowed by identical inline literals, so editing the constant
                // did nothing at all. Wired up, so the next tuning pass changes
                // what it thinks it is changing.
                float steerRelease = 1f - Mathf.Min(1f, steerMag / CountersteerReleaseSpan);
                if (excess > 0f && steerRelease > 0f)
                {
                    float accel = Mathf.Min(
                        excess * CountersteerGain * countersteerAssist * steerRelease,
                        CountersteerMaxAccel);
                    // Fully off at the moment of impact: this assist reads the
                    // hit as a slide to be caught, and catching it is precisely
                    // what makes barriers feel like they are not there.
                    accel *= 1f - ImpactGrace01;
                    Body.AddTorque(transform.up * (-Mathf.Sign(chassisSlipAngle) * accel),
                                   ForceMode.Acceleration);
                }
            }
        }

        void AeroForces()
        {
            Vector3 vel = Body.linearVelocity;
            float v2 = vel.sqrMagnitude;
            if (v2 < 0.01f) return;
            Body.AddForce(-vel.normalized * (dragCoefficient * v2));
            if (anyWheelGrounded)
            {
                // Applied at the two axle midpoints rather than at the CG, so an
                // aero balance produces a real pitch couple and loads the axle
                // it is dialled toward. With balance at 0.5 and the CG at the
                // geometric centre these two sum to exactly the single CG force
                // this used to be — an un-setup car is untouched.
                Vector3 fMid = transform.TransformPoint(
                    (wheelLocalPos[0] + wheelLocalPos[1]) * 0.5f);
                Vector3 rMid = transform.TransformPoint(
                    (wheelLocalPos[2] + wheelLocalPos[3]) * 0.5f);
                // Pressed into the ROAD, not along a body that is leaning on it:
                // the springs push along SpringDirection, and the downforce has
                // to press along the same axis or the pair stops cancelling. With
                // downforce along transform.up a car sitting nose-up was shoved
                // FORWARD by DF x sin(pitch) — up to 390 N on a built Cizeta,
                // measured, once the springs' own leak was taken out.
                Vector3 press = -SpringDirection(GroundNormal());
                Body.AddForceAtPosition(press * (downforceFrontCoef * v2), fMid);
                Body.AddForceAtPosition(press * (downforceRearCoef * v2), rMid);
                // Drag and rolling resistance stay at the CG: they make no pitch
                // couple today and should not start making one.
                Body.AddForce(-vel.normalized * rollingResistance * Mathf.Clamp01(vel.magnitude));
            }
        }

        void UpdateWheelVisuals(float dt)
        {
            float rollPerR = forwardSpeed * Mathf.Rad2Deg * dt;
            float spinExtra = wheelSpin * 720f * dt;
            wheelsDrawnAt = Time.fixedTime;
            float ease = 1f - Mathf.Exp(-dt / WheelSlipSeconds);

            for (int i = 0; i < 4; i++)
            {
                if (wheelHubs[i] == null) continue;
                bool front = i < 2;

                Vector3 local = wheelLocalPos[i];
                local.y = wheelGrounded[i]
                    ? mountHeight - restLength + suspensionCompression[i]
                    : mountHeight - restLength;
                // Never drawn past the hard stop, whatever the solver did this
                // tick (a kerb steps the ray up faster than any stop can lift
                // the body). The ARCH is CarBodyLean's: it seats the shell on
                // the tyres and holds each drawn hub under its own arch.
                if (BumpStopsEnabled)
                    local.y = Mathf.Min(local.y, BumpLimit(i) + BumpMargin + mountHeight - restLength);
                wheelHubs[i].localPosition = local;
                // Through SteerDegFor, so the visible wheel carries the toe the
                // physics is using. This was the THIRD copy of the steer
                // expression — the extraction note on SteerRotFor says there
                // were two, and it was wrong when it was written.
                wheelHubs[i].localRotation = front || toeRearDeg != 0f
                    ? Quaternion.Euler(0f, SteerDegFor(i), 0f)
                    : Quaternion.identity;

                if (wheelGrounded[i])
                {
                    drawnAhead[i] += (wheelRunsAhead[i] - drawnAhead[i]) * ease;
                    drawnLock[i] = Mathf.MoveTowards(drawnLock[i], wheelStands[i] ? 1f : 0f, dt / WheelLockSeconds);
                    drawnMps[i] = (wheelRoadMps[i] + drawnAhead[i]) * (1f - drawnLock[i]);
                }
                else drawnMps[i] *= Mathf.Exp(-dt / WheelCoastSeconds);   // in the air it runs on

                if (wheelMeshes[i] != null)
                {
                    wheelRollAngle[i] += WheelTurn136 ? rollPerR / WheelRadiusOf(i) + (front ? 0f : spinExtra)
                                                      : drawnMps[i] / WheelRadiusOf(i) * Mathf.Rad2Deg * dt;
                    float sign = (i % 2 == 0) ? -1f : 1f;
                    wheelMeshes[i].localRotation = Quaternion.Euler((float)(wheelRollAngle[i] % 360.0) * sign, 0f, 0f);
                }
            }
        }

        /// <summary>How far above the point it is given <see cref="ResetTo"/>
        /// actually puts the car. Named because the recovery code has to run its
        /// clearance test at the height the car will END UP at, and two copies
        /// of this number would drift.</summary>
        public const float ResetLift = 0.4f;

        /// <summary>
        /// SEAT A RESET ON THE SURFACE rather than trusting the Y it was
        /// handed, which is the whole of "the car flies 15 ft off the ground
        /// going to a new area".
        ///
        /// Two callers were handing over a Y that was never the road, and they
        /// produced the same symptom by different routes. TownReturn stores
        /// <c>car.transform.position</c> when you step into a venue and hands
        /// it straight back on the way out, so the 0.3 m its caller adds and
        /// the ResetLift added here were BAKED INTO THE STORED POSITION and
        /// paid again on the next visit: 0.7 m compounding per trip, which is
        /// fifteen feet after ten of them. TownEdge.ArrivalSpot is worse in one
        /// go — it derives the arrival point from its trigger volume's BOUNDS
        /// CENTRE, and a zone line tall enough to catch a car is metres deep,
        /// so its centre is metres above the tarmac.
        ///
        /// Fixing it here rather than at the two call sites is deliberate:
        /// "put the car back" means on the ground in every caller, and the
        /// next one to pass a hopeful Y should not have to know that. A miss
        /// keeps the Y it was given, which is what every caller got before.
        ///
        /// BUT ONLY FOR A HOPEFUL Y. A caller that has already found the
        /// surface passes <c>seated</c> to <see cref="ResetTo"/> and never
        /// reaches this, because the probe takes the FIRST upward-facing hit
        /// under a point six metres up — and a road crossing overhead is
        /// closer than that. Charlotte's deck top stands ClearanceM 5.0 +
        /// DeckThick 0.55 = 5.55 m over the road beneath it. DriveSession's
        /// recovery probes from only 3 m precisely so it finds the lower road
        /// and runs its clearance test THERE; handing that height on to this
        /// probe puts the car on the overpass instead — where no clearance
        /// test ran, on a road the player was not driving.
        /// </summary>
        /// <summary>
        /// A ROAD MAY BE BANKED: a mountain stage's road is crowned on the
        /// straights and superelevated up to 12% in the bends, as the real one
        /// is (PSXRacingBuilder.Bank). A car put back on it stands ROLLED with
        /// the cross slope under it, so all four wheels meet the road together
        /// rather than the low side dropping onto it. Forward is the caller's
        /// and only the roll about it changes, so on a road that is flat across
        /// (every circuit and street) the pose is exactly what was asked for.
        /// The road (layer 8) right under the car only: from half a metre over
        /// the seat, so a deck overhead is never asked.
        /// </summary>
        public static Quaternion RollToRoad(Vector3 at, Quaternion rot)
        {
            const int RoadLayerMask = 1 << 8;
            if (!Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, out var hit, 2.5f,
                                 RoadLayerMask, QueryTriggerInteraction.Ignore))
                return rot;
            if (Vector3.Angle(hit.normal, Vector3.up) > 15f) return rot;
            Vector3 fwd = rot * Vector3.forward;
            Vector3 up = Vector3.ProjectOnPlane(hit.normal, fwd);
            if (up.sqrMagnitude < 1e-6f || fwd.sqrMagnitude < 1e-6f) return rot;
            return Quaternion.LookRotation(fwd, up.normalized);
        }

        static Vector3 GroundedResetPos(Vector3 position)
        {
            const float ProbeUp = 6f, ProbeDown = 80f;
            if (Physics.Raycast(position + Vector3.up * ProbeUp, Vector3.down,
                                out var hit, ProbeUp + ProbeDown,
                                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return new Vector3(position.x, hit.point.y + ResetLift, position.z);
            return position + Vector3.up * ResetLift;
        }

        /// <summary>
        /// How many times <see cref="TeleportTo"/> has moved this car — every
        /// reset, respawn, grid stand and replay restore goes through it.
        ///
        /// For anything that remembers facts about where the car WAS. The
        /// wheel contacts are the physics step's, so for the frames between a
        /// teleport and the next step they still describe the old place: a
        /// watchdog that asks "how long since a wheel touched a road, and how
        /// far has it dropped since" reads the old answer against the new
        /// position — StuckRecovery's fall test, handed a reset (R, or the
        /// stuck countdown) that lands a car on a street under a deck, would
        /// see a car 3 m below its last road AND below the deck overhead, and
        /// throw it straight back up onto the overpass.
        ///
        /// A counter rather than an event so nothing has to subscribe before
        /// Awake — the city grid teleports before it.
        /// </summary>
        public int TeleportCount { get; private set; }
#if UNITY_EDITOR
        /// <summary>For the checks (Editor/RoamStartCheck): every placement of any car, from where to where.</summary>
        public static System.Action<CarController, Vector3, Vector3> Teleported;
#endif

        /// <summary>
        /// Put the car EXACTLY here, standing still — no ground probe, no ride-
        /// height lift, none of <see cref="ResetTo"/>'s driveline reset. The
        /// staging teleport, as opposed to the recovery one.
        ///
        /// IT GOES THROUGH THE RIGIDBODY, and that is the whole reason it
        /// exists. The builder interpolates the body of the car the camera
        /// follows and leaves the three AI at None, so the player's is the only
        /// INTERPOLATED body on the grid — and an interpolated body owns its
        /// transform: every frame it writes a pose derived from its own
        /// internal one, so a plain transform.position written before the first
        /// physics step is simply painted over with the pose the scene was
        /// baked at. Three cars moved and the fourth did not.
        ///
        /// That is what stranded the player on the FORWARD grid of a reversed
        /// venue: on Beech Gap II the field lined up 6.3 km away at the top of
        /// the mountain while the car sat at the bottom, facing back down the
        /// road it was supposed to be climbing — which the wrong-way watchdog,
        /// correctly, called out. Every symptom of that bug was one car in the
        /// field behaving differently from the other three for a reason that
        /// has nothing to do with racing.
        ///
        /// Interpolation is toggled OFF and back ON around the write because
        /// that is what drops the pose history: without it the body still
        /// smears from where it was to where it now is, over the first frames
        /// of the countdown.
        /// </summary>
        public void TeleportTo(Vector3 position, Quaternion rotation)
        {
            TeleportCount++;
            for (int i = 0; i < 4; i++) ridePlane[i] = rotation * Vector3.up;
#if UNITY_EDITOR
            Teleported?.Invoke(this, transform.position, position);
#endif
            // A tyre put down somewhere new has nothing stuck to that road yet.
            System.Array.Clear(patchLat, 0, 4);
            System.Array.Clear(patchLong, 0, 4);
            transform.SetPositionAndRotation(position, rotation);
            // BEFORE THIS CAR'S OWN AWAKE, Body is still null. A city race
            // stands its grid from CityMode.Awake, and Awake order between
            // two objects in one scene is a coin flip; an early return here
            // wrote the transform and left the rigidbody at its baked pose,
            // and the interpolated body painted that pose straight back over
            // the transform on the first physics step. The player started
            // the 277 race at the free-roam spawn in uptown, exactly as if it
            // were free roam. The component may not have woken yet, but the
            // rigidbody is already there to be asked for.
            var body = Body != null ? Body : GetComponent<Rigidbody>();
            if (body == null) return;
            var interp = body.interpolation;
            body.interpolation = RigidbodyInterpolation.None;
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.interpolation = interp;
        }

        /// <summary>
        /// The recovery teleport: stand the car still on the road at
        /// <paramref name="position"/>, <see cref="ResetLift"/> up, with the
        /// driveline reset to first gear at idle.
        /// </summary>
        /// <param name="seated">True when <paramref name="position"/>'s Y IS
        /// the surface — the caller probed for it, or read it off the road
        /// graph — so it is kept exactly. False (every caller that hands over
        /// a stored or authored point) seats it with
        /// <see cref="GroundedResetPos"/>, which looks for the surface from
        /// six metres up and so cannot tell a road from the deck above it.</param>
        public void ResetTo(Vector3 position, Quaternion rotation, bool seated = false)
        {
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            // A respawn is not a crash. PizzaCargo drives itself off the
            // velocity difference between two physics ticks, so a teleport that
            // zeroes the body reads to it as the hardest braking it can
            // represent and throws the order across the seat — for a stop the
            // player did not make. See PizzaCargo.ForgetMotion.
            PizzaCargo.Instance?.ForgetMotion();
            // Through the teleport, not straight onto the transform: the
            // player's body is interpolated, and see TeleportTo for what that
            // does to a pose written from outside the physics step.
            Vector3 at = seated ? position + Vector3.up * ResetLift : GroundedResetPos(position);
            TeleportTo(at, RollToRoad(at, rotation));
            currentGear = 1;
            currentRPM = idleRPM;
            wheelSpin = 0f;
            wheelspinRatio = 0f;
            System.Array.Clear(drawnAhead, 0, 4); System.Array.Clear(drawnLock, 0, 4); System.Array.Clear(drawnMps, 0, 4);
            EbrakeTimer = 0f;
            clutchKickTimer = 0f;
            ebrakePending = 0f;
            sustainBudget = 0f;
            DriftBlend = 0f;
            Drifting = false;
            postDriftTimer = 0f;
            impactGraceTimer = 0f;
            ImpactGrace01 = 0f;
        }

        /// <summary>
        /// Engine speed for a road speed in a gear, with the clutch locked —
        /// the same arithmetic UpdateGearbox runs every tick, exposed so a
        /// rolling start can pick its gear from it before the first tick
        /// rather than after the first tick has already picked for it.
        /// </summary>
        public float KinematicRPM(float mps, int gear)
        {
            if (gearRatios == null || gearRatios.Length == 0) return idleRPM;
            float wheelRPM = Mathf.Abs(mps) / (2f * Mathf.PI * wheelRadius) * 60f;
            float ratio = gearRatios[Mathf.Clamp(gear, 1, gearRatios.Length) - 1];
            return wheelRPM * Mathf.Abs(ratio) * finalDrive;
        }

        /// <summary>
        /// Headroom under the upshift point a rolling start's gear is chosen
        /// with, as a fraction of upshiftRPM. The box shifts up on the first
        /// tick currentRPM crosses upshiftRPM, and the RPM slews at 12,000
        /// rpm/s, so a gear picked within a few hundred rpm of the point
        /// upshifts on the driver's first squeeze of throttle — a car that
        /// changes gear before it has done anything. A tenth is ~720 rpm on
        /// the RX-7, 0.06 s of slew. Starting value for tuning.
        /// </summary>
        public const float RollingGearHeadroom = 0.9f;

        /// <summary>
        /// The gear a car already doing <paramref name="mps"/> should be in:
        /// the LOWEST gear whose kinematic RPM sits under the upshift point
        /// with <see cref="RollingGearHeadroom"/> to spare, so the engine is
        /// in the meat of its band rather than lugging at the downshift
        /// threshold in the tallest gear that will hold the speed. Top gear if
        /// none will, first if the car is stopped. Pure — reads the ratios and
        /// the shift points and nothing else — so the self-test can ask it
        /// about the built-in RX-7 and about catalog cars without a scene.
        ///
        /// On the built-in ratios: 45 km/h is first at ~5500 rpm, 72 km/h is
        /// second at ~5100 (first would be 8800, over the limiter).
        /// </summary>
        public int GearForSpeed(float mps)
        {
            if (gearRatios == null || gearRatios.Length == 0) return 1;
            float ceiling = upshiftRPM * RollingGearHeadroom;
            for (int g = 1; g <= gearRatios.Length; g++)
                if (KinematicRPM(mps, g) <= ceiling) return g;
            return gearRatios.Length;
        }

        /// <summary>
        /// THE KICKDOWN. Owner, 2026-10-30: "the car does not downshift after
        /// deceleration without braking. Ex: letting off the gas or slowing
        /// down due to terrain. Car stays in high gear and bogs while trying
        /// to accelerate again."
        ///
        /// The only way down was <see cref="downshiftRPM"/>, 3.4 x idle, and
        /// that is a COAST schedule: a lift or a climb keeps the tall gear
        /// until the revs fall that far, which is the lift-off feel the
        /// engine-brake numbers were tuned on, so it stays. What was missing
        /// is the pedal coming back. Nothing read it, so the throttle went
        /// back on at the bottom of the band in the tallest gear - under a
        /// turbo's threshold (CarTune.BoostAvailable starts at 20-40% of the
        /// rev range) and off the meat of every curve.
        ///
        /// So with the pedal down the box goes straight - skipping gears, as
        /// a real kickdown does - to the gear that pulls hardest at this road
        /// speed: the curve's torque at the revs the gear would land on times
        /// its ratio, which at one speed is the gear making the most power.
        /// Only gears under a ceiling count, and the ceiling rises with the
        /// pedal: a light squeeze lifts the floor a little, a full pedal may
        /// take the revs to <see cref="RollingGearHeadroom"/> of the upshift
        /// point - the margin a rolling start is picked with, so the box never
        /// kicks into a gear it would change straight back out of. A lower
        /// gear has to beat the current one by <see cref="KickdownPullMargin"/>,
        /// a margin over the wheelspin flare in the revs the upshift reads,
        /// and ties keep the taller gear, so from the pick the gear above pulls less
        /// and <see cref="NextGearPullsHarder"/> - the same comparison the
        /// other way - cannot send it back up: the two rules do not hunt.
        /// Pure, like <see cref="GearForSpeed"/>, so the self-test can ask it.
        /// </summary>
        public int KickdownGear(float mps, float pedal, int fromGear)
        {
            if (gearRatios == null || fromGear <= 1 || fromGear > gearRatios.Length) return fromGear;
            float t = Mathf.InverseLerp(KickdownPedalStart, 1f, pedal);
            if (t <= 0f) return fromGear;
            float ceiling = upshiftRPM * Mathf.Lerp(KickdownLightHeadroom, RollingGearHeadroom, t);
            float fromPull = GearPull(mps, fromGear);
            int best = fromGear;
            float bestPull = fromPull * KickdownPullMargin;
            for (int g = fromGear - 1; g >= 1; g--)
            {
                // Every gear below revs higher still.
                if (KinematicRPM(mps, g) > ceiling) break;
                float pull = GearPull(mps, g);
                if (pull > bestPull) { best = g; bestPull = pull; }
            }
            return best;
        }

        /// <summary>Pedal under which the box never kicks down: a lift, a
        /// feathered cruise.</summary>
        public const float KickdownPedalStart = 0.25f;
        /// <summary>The kickdown ceiling just past KickdownPedalStart, as a
        /// fraction of upshiftRPM; it rises to RollingGearHeadroom at full
        /// pedal. On the built-in RX-7 that is 3,960 rpm rising to 6,480.</summary>
        public const float KickdownLightHeadroom = 0.55f;
        /// <summary>How much harder a lower gear must pull to be worth a shift.</summary>
        public const float KickdownPullMargin = 1.05f;
        /// <summary>The kickdown waits while the driven wheels spin harder
        /// than this (wheelSpin, 0..1).</summary>
        const float KickdownMaxWheelSpin = 0.25f;

        /// <summary>A gear's drive at this road speed, per unit of final drive:
        /// the curve's torque at the revs it would land on (idle at the
        /// least - below that the clutch slips) times its ratio.</summary>
        float GearPull(float mps, int gear) =>
            GetTorqueAtRPM(Mathf.Max(idleRPM, KinematicRPM(mps, gear))) *
            Mathf.Abs(gearRatios[Mathf.Clamp(gear, 1, gearRatios.Length) - 1]);

        /// <summary>
        /// Put the car on the road ALREADY MOVING, where it stands and the way
        /// it faces: a delivery arrives at the venue's speed limit rather than
        /// turning the key on the grid. The mirror of <see cref="ResetTo"/>
        /// for a car that is meant to be going.
        ///
        /// Everything the drivetrain remembers is written to agree with the
        /// speed — gear from <see cref="GearForSpeed"/>, RPM from the gear —
        /// because ResetTo's "gear 1, idle" on a car doing 72 km/h is 8,800
        /// rpm on the first tick, over the limiter until the slew and the
        /// auto-upshift catch it. Called from RaceManager.Start, AFTER the
        /// handoff has restaged the grid (which zeroes velocity and reseats
        /// the car, so the forward vector has to be read after it) and BEFORE
        /// the first FixedUpdate (so PizzaCargo seeds its velocity memory on
        /// a car that is already moving instead of reading the step as a
        /// crash — ForgetMotion below is belt and braces for the same thing).
        /// </summary>
        public void SetRolling(float mps)
        {
            if (Body != null)
            {
                Body.linearVelocity = transform.forward * mps;
                Body.angularVelocity = Vector3.zero;
            }
            PizzaCargo.Instance?.ForgetMotion();
            currentGear = GearForSpeed(mps);
            currentRPM = Mathf.Clamp(KinematicRPM(mps, currentGear), idleRPM, revLimitRPM);
            wheelSpin = 0f;
            wheelspinRatio = 0f;
            EbrakeTimer = 0f;
            clutchKickTimer = 0f;
            ebrakePending = 0f;
            sustainBudget = 0f;
            DriftBlend = 0f;
            Drifting = false;
            postDriftTimer = 0f;
            impactGraceTimer = 0f;
            ImpactGrace01 = 0f;
        }
    }
}
