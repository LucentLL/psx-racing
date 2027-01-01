using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// One car's data, baked from RG2's catalog (which itself is built from the
    /// GT4 database). Everything the physics needs to stop being hardcoded to a
    /// single RX-7: mass, a real per-car torque curve, gearing, drivetrain
    /// layout and a spec'd top speed.
    ///
    /// Curve and gear arrays arrive as ';'-joined strings — JsonUtility handles
    /// float lists, but keeping the pairing explicit in one field makes a bad
    /// bake obvious at a glance instead of silently mismatching indices.
    /// </summary>
    [Serializable]
    public class CarSpec
    {
        public string id, name, drv, color, origin;
        /// <summary>CARS-1219 (owner 12-19, slide 14: "cars that don't have front engines should have their powertrain
        /// icons corrected"): where the engine sits, "F" front / "M" mid / "R" rear. RG2's drive code says it for FR, FF,
        /// MR and RR but not for 4WD, which it drew as a front engine; the catalogue row carries it for every 4WD car whose
        /// engine is not in front (a 205 Turbo 16, a Delta S4, an RS200, the Escudo hill-climb car, a CTR2). Empty = the
        /// drive code's own (<see cref="EnginePos"/>).</summary>
        public string eng;
        /// <summary>"F", "M" or "R": the row's <see cref="eng"/>, else what the drive code says (MR mid, RR rear, else front).</summary>
        public string EnginePos => eng == "F" || eng == "M" || eng == "R" ? eng : drv == "MR" ? "M" : drv == "RR" ? "R" : "F";
        public int price, hp, kg, gears, modelYear, redline, idleRPM, peakTorqueNm;
        /// <summary>The real car's width and front/rear track, mm, from GT4
        /// (tools/bake_dims.py). The shell is scaled across to the width
        /// (CarBody); 0 means "use the shell's own reference car".</summary>
        public int widthMm, trackFMm, trackRMm;
        /// <summary>TO SPEC (owner, 2026-10-07: "Everything should be designed
        /// to spec and scale"): wheelbase, overall length, and each axle's
        /// tyre diameter and section width, mm, off the owner's GT4 Specs
        /// sheet (tools/bake_spec_geometry.py). CarModelLibrary.Fit builds
        /// the chassis to them and stretches the shell to them; 0 = keep the
        /// shell's own value.</summary>
        public int wheelbaseMm, lengthMm, tyreFDiaMm, tyreRDiaMm, tyreFWidthMm, tyreRWidthMm;
        /// <summary>TO SPEC handling (owner, 2026-10-07: "I want everything to
        /// spec"), off the same sheet by tools/bake_spec_handling.py. All 0 =
        /// not baked: the car drives as the RX-7 FD reference chassis.
        /// wdFront: % of the weight on the front axle ("63 : 37" = 63), where
        /// CarController puts the centre of mass. springF/R: stock spring
        /// rates, kgf/mm (the centre of the range for a race car's adjustable
        /// stock coilover). rideFMm/RMm: stock ride height, mm - only the F-R
        /// difference is used (the rake the car sits at); the shell sets the
        /// clearance. gripF/R: GT4's per-axle grip modifier; the tuned FD's
        /// 96/96 maps to tireMu 1.000/1.050 and every car scales from it.
        /// revLimit: the rev limiter, rpm (0 = redline + 500).
        /// lsdInit/Accel/Decel: the factory LSD on the driven axle in GT4's
        /// units (all 0 = an open diff).</summary>
        public int wdFront;
        public float springF, springR;
        public int rideFMm, rideRMm, gripF, gripR, revLimit, lsdInit, lsdAccel, lsdDecel;
        /// <summary>1 = the sheet's stock suspension is an adjustable race /
        /// rally coilover (a Min..Max range on a car that is not a road car;
        /// tools/bake_spec_handling.py). See <see cref="IsBuiltToTune"/>.</summary>
        public int raceSusp;
        /// <summary>On a raceSusp car only (0 elsewhere): the sheet's Stock
        /// Springs Min..Max F / R, kgf/mm, and Stock Height Min..Max, mm (mean
        /// of F and R). The adjustable coilover's own range - the spring and
        /// ride-height sliders are fenced to it (CarSetupRanges), so a built
        /// car is never set up past its own hardware.</summary>
        public float springMinF, springMaxF, springMinR, springMaxR;
        public int rideMinMm, rideMaxMm;
        /// <summary>The sheet gives this car's adjustable springs a range.</summary>
        public bool HasSheetSpringRange => IsBuiltToTune && springMaxF > 0f && springMaxR > 0f;
        /// <summary>The sheet gives this car's adjustable ride height a range.</summary>
        public bool HasSheetRideRange => IsBuiltToTune && rideMaxMm > rideMinMm && rideMinMm > 0 &&
                                         rideFMm > 0 && rideRMm > 0;

        /// <summary>The car left the factory with a limited-slip diff on its
        /// driven axle (the sheet's LSD columns). It is FITTED and works at
        /// these figures; on a road car it unlocks NO slider (2026-10-07, the
        /// owner: "Factory parts are not tuneable") - the shop sells an
        /// adjustable plate pack in its place.</summary>
        public bool HasFactoryLsd => lsdInit > 0 || lsdAccel > 0 || lsdDecel > 0;

        /// <summary>The rev limiter, rpm: the sheet's (never under the
        /// redline), or redline + 500 for a car with none baked.</summary>
        public float RevLimitRPM => revLimit >= redline && revLimit > 0 ? revLimit : redline + 500f;

        /// <summary>
        /// POWER UNITS. <see cref="hp"/> is the sheet's "Peak Power (ps)":
        /// METRIC horsepower, 735.5 W, which RG2 stored as if it were 745.7 W
        /// mechanical hp (every engine ran 1.4% strong). The field keeps its
        /// name and its number - every ladder, price and save is keyed on it -
        /// and the physics reads it as PS (<see cref="PsWatts"/>, applied in
        /// <see cref="Decode"/>). What the PLAYER reads is mechanical hp:
        /// every "hp" on screen goes through <see cref="ToHp"/>.
        /// </summary>
        public const float PsWatts = 735.49875f;
        public const float PsToHp = PsWatts / 745.69987f;
        public static int ToHp(int ps) => Mathf.RoundToInt(ps * PsToHp);
        public bool defaultManual;
        public float topSpeedMps;
        public string tcRPMs, tcNorm, gearSpeeds;

        // === Engine identity ===
        /// <summary>Raw GT4 engine-type string, e.g. "V8 (OHV)", "Rotor2
        /// (Rotary)". Kept verbatim rather than parsed into an enum so a car
        /// that sounds wrong can be diffed straight against RG2's rules.</summary>
        public string eType;
        /// <summary>GT4 aspiration: "NA", "TURBO" or "SuperCharger". 137 of the
        /// 317 are factory turbos; this is what decides whether the forced-
        /// induction voice exists at all.</summary>
        public string asp;
        /// <summary>Displacement in cc, per GT4. 0 when unknown. Rotaries report
        /// PER CHAMBER here (a 13B reads 654), matching the source data.</summary>
        public int dispCc;
        /// <summary>Recorded engine family key — the folder under
        /// Resources/Engines this car speaks through. Empty means "no recording
        /// for this layout": the built-in rotary set stands in.</summary>
        public string engineFamily;

        // === Per-car engine voice ===
        // There is ONE recording per family, so without these all 30 cars that
        // share v8_american_classic_1 are the identical loop at the identical
        // rate. Baked by scripts/bake_voice.mjs straight out of RG2's own
        // computeEngineVoice + the iconic-voice table, so a car sounds here
        // exactly as it does in the game these recordings were tuned in.
        // Everything is the STOCK voice; CarTune's power stage walks the
        // exhaust ladder on top at runtime.

        /// <summary>Playback-rate multiplier on every band, ~0.87-1.14. The
        /// single biggest character axis: a 440 big-block plays its family
        /// 12% slower than the recording, which is 2.1 semitones of "lazy".
        /// Derived inside a per-car safety window, so it can never push a
        /// crossfade slot into the 0.66-1.50 pitch clamp.</summary>
        public float voiceRateMul;
        /// <summary>Level trim so a big-bore car sits heavier in the mix.</summary>
        public float voiceLevelMul;
        /// <summary>Peaking-filter formant: the axis that separates a gruff
        /// pushrod V8 (290 Hz) from an S2000 (980 Hz). Applied on the master
        /// tone chain, which is the only place this project has a parametric
        /// EQ — see AudioToneChain.</summary>
        public float voicePeakHz;
        public float voicePeakDb;
        /// <summary>High-shelf trim, dB. NEGATIVE for a soft cruiser, which is
        /// how a car ends up duller than the recording it borrows.</summary>
        public float voiceShelfDb;

        /// <summary>Firing-order lope: the once-per-cycle unevenness a big-cam
        /// pushrod V8 or an inline-five has and a static filter cannot say.
        /// 0 on an even-fire engine.</summary>
        public float lopeDepth;
        /// <summary>Modulation rate in cycles per crank revolution — 0.5 is the
        /// classic half-order lope.</summary>
        public float lopeOrder;
        /// <summary>RPM by which the wobble has fully smoothed out, as the real
        /// pulses fuse.</summary>
        public float lopeFadeTop;
        /// <summary>Per-car phase seed so spec-twin cars don't pulse in sync.</summary>
        public float lopePhase;

        // === Upgrade ladder endpoints ===
        /// <summary>Realistic fully-built streetable crank HP. The stage ladder
        /// interpolates stock -> built, so this is what a maxed POWER build is
        /// worth. Baked from RG2's platform overrides + aspiration buckets.</summary>
        public int builtHp;
        /// <summary>Minimum weight after streetable reduction, kg.</summary>
        public int minKg;

        [NonSerialized] public float[] curveRPM;
        [NonSerialized] public float[] curveNm;
        [NonSerialized] public float[] gearBoundMps;

        // ---- a factory turbo with its turbo off (EngineNatural) ----------------

        [NonSerialized] CarSpec asBuilt, without;
        [NonSerialized] bool askedWithout;
        /// <summary>The car as the factory built it: itself, but for the sheet of a car whose turbo is off.</summary>
        public CarSpec Factory => asBuilt ?? this;
        /// <summary>This is the sheet of a factory turbo without its turbo.</summary>
        public bool TurboOff => asBuilt != null;
        /// <summary>The same car with its factory turbo off; null = none to take off, or the game has no figures of it.</summary>
        public CarSpec WithoutTurbo
        {
            get
            {
                if (asBuilt != null) return this;
                if (!askedWithout) { askedWithout = true; without = EngineNatural.Of(this); }
                return without;
            }
        }
        /// <summary>The engine has more ways than the factory's: without boost and with a turbo, and with a blower where one is offered (<see cref="Ways"/>).</summary>
        public bool ThreeWays => CanFitTurboKit || IsTurbo && WithoutTurbo != null;
        /// <summary>Rotors and ports where the others have pistons, cams and valves: 13 of the turbo cars since 12-31, and the two 110S.</summary>
        public bool IsRotary => eType != null && eType.Contains("Rotary");
        /// <summary>A line's own figure for the full build without boost, and why no blower goes on it (EngineNatural); 0 and null = the rule, and one does.</summary>
        [NonSerialized] public int naFull;
        [NonSerialized] public string noBlower;
        /// <summary>Why this engine is offered no blower though it has figures without its turbo; null = it is, or that is not the question.</summary>
        public string NoBlower => (IsTurbo ? WithoutTurbo : this)?.noBlower;
        /// <summary>How many ways the engine can go: 1 = the factory's only.</summary>
        public int Ways => !ThreeWays ? 1 : NoBlower != null ? 2 : 3;
        /// <summary>A copy to put another engine in: what was worked out of the old one is left behind.</summary>
        internal CarSpec CopyForEngine()
        {
            var c = (CarSpec)MemberwiseClone();
            c.asBuilt = Factory; c.without = null; c.askedWithout = false;
            c.curveRPM = c.curveNm = c.gearBoundMps = null; c.peakPowerRpmMemo = null;
            return c;
        }

        public void Decode()
        {
            if (curveRPM != null) return;
            curveRPM = ParseFloats(tcRPMs);
            var norm = ParseFloats(tcNorm);
            curveNm = new float[norm.Length];
            for (int i = 0; i < norm.Length; i++) curveNm[i] = norm[i] * peakTorqueNm;
            // ON THE PS BASIS: the curve's peak power over its sample points is
            // EXACTLY hp x 735.5 W. peakTorqueNm is baked on that basis already
            // (tools/bake_spec_handling.py); this takes out the last half-Nm of
            // its integer rounding, and tools/bake_topspeed.py assumes it.
            if (hp > 0 && curveRPM.Length == curveNm.Length && curveNm.Length > 0)
            {
                float best = 0f;
                for (int i = 0; i < curveNm.Length; i++)
                    best = Mathf.Max(best, curveNm[i] * curveRPM[i] * (Mathf.PI / 30f));
                if (best > 1f)
                {
                    float s = hp * PsWatts / best;
                    for (int i = 0; i < curveNm.Length; i++) curveNm[i] *= s;
                }
            }
            gearBoundMps = ParseFloats(gearSpeeds);
        }

        static float[] ParseFloats(string s)
        {
            if (string.IsNullOrEmpty(s)) return new float[0];
            var parts = s.Split(';');
            var outv = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                float.TryParse(parts[i], System.Globalization.NumberStyles.Float,
                               System.Globalization.CultureInfo.InvariantCulture, out outv[i]);
            return outv;
        }

        /// <summary>
        /// Ratio SHAPE relative to top gear, by gear count — taken from real
        /// road-car gearboxes (the 6-speed row is the RX-7 FD's own box, which
        /// is what this project's handling was tuned against).
        ///
        /// Deliberately NOT derived from the catalog's gearSpeeds. Those look
        /// per-car but are not: RG2 builds them from GEAR_PATTERNS, a generic
        /// table keyed only on gear COUNT, whose 6-speed row implies a 5.88
        /// ratio spread against a real box's 4.98. Deriving from it handed every
        /// six-speed a first gear ~24% shorter than reality, and since first
        /// gear already makes roughly twice the force the rear tires can hold,
        /// that inflated the wheelspin ratio by half — which is the direct input
        /// to the yaw injector that rotates the car on throttle. The car got
        /// noticeably snappier, for no gain in fidelity over a fixed shape.
        /// </summary>
        static readonly float[] Shape4 = { 3.55f, 2.05f, 1.35f, 1.00f };
        static readonly float[] Shape5 = { 4.10f, 2.30f, 1.55f, 1.15f, 1.00f };
        static readonly float[] Shape6 = { 4.98f, 2.88f, 1.99f, 1.43f, 1.15f, 1.00f };

        /// <summary>
        /// Torque off this car's STOCK curve, Nm: CarController.RawTorqueAtRPM's
        /// walk exactly (ramp from zero under the first sample, linear between
        /// samples, flat past the last), on the unscaled curve. A power stage
        /// scales the whole curve, so for finding WHERE the engine peaks the
        /// stock shape is the only input there is.
        /// </summary>
        public float StockTorqueAt(float rpm)
        {
            Decode();
            var xs = curveRPM; var ys = curveNm;
            if (xs == null || ys == null || xs.Length < 2) return Mathf.Max(1f, peakTorqueNm);
            if (rpm <= xs[0]) return ys[0] * Mathf.InverseLerp(0f, xs[0], rpm);
            for (int i = 0; i < xs.Length - 1; i++)
            {
                if (rpm > xs[i + 1]) continue;
                float f = Mathf.InverseLerp(xs[i], xs[i + 1], rpm);
                return Mathf.Lerp(ys[i], ys[i + 1], f);
            }
            return ys[ys.Length - 1];
        }

        /// <summary>
        /// Where this engine makes its most power, between idle and redline —
        /// with the blower's curve on top when one is fitted, because a Roots
        /// blower boosts the bottom of the range hardest and so moves the peak.
        /// It is where top gear is anchored (see <see cref="BuildGearRatios"/>).
        ///
        /// Searched on a fixed 25 rpm grid so the race side and the garage side
        /// arrive at the same float, and memoised: both ask on every spec.
        /// </summary>
        /// <param name="cap">The most a blower may add (<see cref="BlowCap"/>), 0 = all it can.</param>
        public float PeakPowerRPM(bool blower, float cap = 0f)
        {
            int slot = blower ? 1 : 0;
            bool capped = blower && cap > 0f;
            if (!capped && peakPowerRpmMemo != null && peakPowerRpmMemo[slot] > 0f) return peakPowerRpmMemo[slot];
            Decode();
            float best = -1f, at = redline;
            float from = Mathf.Max(idleRPM, 500);
            // Up to the LIMITER, not the redline (2026-10-07): with the sheet's
            // limiter up to 2100 rpm past the redline, an engine still pulling
            // there (the GALANT GTO MR, the Chaparral 2D) reaches it in top gear,
            // so that is where top gear and the top-speed bake must anchor.
            for (float rpm = from; rpm <= RevLimitRPM + 1e-3f; rpm += 25f)
            {
                float p = StockTorqueAt(rpm) * rpm *
                          (blower ? capped ? Mathf.Min(cap, CarTune.BlowerBoost(rpm, idleRPM, redline)) : CarTune.BlowerBoost(rpm, idleRPM, redline) : 1f);
                if (p > best) { best = p; at = rpm; }
            }
            if (capped) return at;
            if (peakPowerRpmMemo == null) peakPowerRpmMemo = new float[2];
            peakPowerRpmMemo[slot] = at;
            return at;
        }
        [NonSerialized] float[] peakPowerRpmMemo;

        /// <summary>
        /// The top speed of this car AS BUILT, m/s: the stock figure
        /// (<see cref="topSpeedMps"/>, baked from GT4's spec fields) times the
        /// power build's percentage (<see cref="CarTune.TopSpeedMult"/>). A built
        /// car (<see cref="IsBuiltToTune"/>) takes nothing — see
        /// <see cref="CarTune.BoughtOf"/>.
        /// </summary>
        public float BuildTopSpeedMps(int powerStage, bool blower) =>
            BuildTopSpeedMps(powerStage, blower, false);

        /// <param name="turboKit">A turbo kit fitted to an NA engine: the car is
        /// on the TURBO path (see <see cref="OnTurboPath"/>).</param>
        public float BuildTopSpeedMps(int powerStage, bool blower, bool turboKit)
        {
            float stock = topSpeedMps > 1f ? topSpeedMps : 60f;
            return IsBuiltToTune ? stock
                : stock * CarTune.TopSpeedMult(powerStage, blower && !turboKit, PathShare(turboKit));
        }

        // ---- the two power paths (CarTune: "two ladders") ----------------------

        public bool IsNaturallyAspirated => !IsForcedInduction;
        /// <summary>May take a turbo kit: an NA road car. A factory turbo is
        /// already on the turbo path; a factory blower and a built car
        /// (<see cref="IsBuiltToTune"/>) stay put.</summary>
        public bool CanFitTurboKit => IsNaturallyAspirated && !IsBuiltToTune;
        /// <summary>Whether this car's power ladder is the TURBO one.</summary>
        public bool OnTurboPath(bool turboKit) => IsTurbo || (turboKit && CanFitTurboKit);

        /// <summary>Crank hp at stage 4 on this car's path: the baked build
        /// ceiling on the turbo path (and for anything with only one path), on
        /// the NA path what the engine can breathe (EngineNatural.FullBuild).</summary>
        public int CeilingHp(bool turboKit)
        {
            if (!CanFitTurboKit || turboKit) return builtHp;
            return naFull > 0 ? naFull : EngineNatural.FullBuild(this);
        }

        /// <summary>The ceiling's share of the full build's gain (1 on the
        /// turbo path, NaPathShare or less without boost): what the top-speed
        /// rule scales by.</summary>
        public float PathShare(bool turboKit) =>
            builtHp > hp ? (CeilingHp(turboKit) - hp) / (float)(builtHp - hp) : 1f;

        /// <summary>Peak torque, Nm, at a power stage on this car's path. A
        /// stage scales the whole torque curve by the same factor as the
        /// horsepower (CarController.ApplySpec), so the peak scales with it.</summary>
        public int TorqueAtStage(int stage, bool turboKit) =>
            hp > 0 ? Mathf.RoundToInt(peakTorqueNm * HpAtStage(stage, turboKit) / (float)hp) : peakTorqueNm;

        /// <summary>Crank hp at a power stage on this car's path.</summary>
        public int HpAtStage(int stage, bool turboKit) =>
            CarTune.PowerAtStage(hp, CeilingHp(turboKit), stage);

        // ---- boost on an engine of high compression (CarTune, "boost and compression") ---

        /// <summary>The most a kit or a blower gets out of this engine built to NA stage <paramref name="under"/>.</summary>
        public int CapHp(int under) => Mathf.Min(HpAtStage(CarTune.MaxStage, true), Mathf.RoundToInt(HpAtStage(under, false) * CarTune.CompGain(under)));

        /// <summary>A turbo kit on an NA build of high compression?</summary>
        bool KitOnNa(CarTune.Stages t, bool turboKit) => turboKit && t.under >= CarTune.HighComp && CanFitTurboKit;

        /// <summary>Crank hp with these stages on it (without a blower): the ladder's figure, or a kit's on an engine built to breathe by itself.</summary>
        public int HpOf(CarTune.Stages t, bool turboKit)
        {
            if (!KitOnNa(t, turboKit)) return HpAtStage(t.power, turboKit);
            if (t.power <= 0) return HpAtStage(t.under, false);   // (the kit is paid for and not on yet)
            int cap = CapHp(t.under);
            return t.limit ? cap : Mathf.Max(cap, HpAtStage(t.power, true));
        }

        public int TorqueOf(CarTune.Stages t, bool turboKit) =>
            hp > 0 ? Mathf.RoundToInt(peakTorqueNm * HpOf(t, turboKit) / (float)hp) : peakTorqueNm;

        /// <summary>Is a kit on this engine still held at what its compression allows?</summary>
        public bool AtCap(CarTune.Stages t, bool turboKit) => KitOnNa(t, turboKit) && t.power > 0 && HpOf(t, turboKit) <= CapHp(t.under);

        /// <summary>The most a blower may multiply this engine's torque by; 0 = all it can (a normal compression, or no limit asked for).</summary>
        public float BlowCap(CarTune.Stages t)
        {
            if (!t.limit || t.power < CarTune.HighComp || !CanFitTurboKit) return 0f;
            return Mathf.Max(1f, CapHp(t.power) / (float)Mathf.Max(1, HpAtStage(t.power, false)));
        }

        /// <summary>The build's top speed, a kit on an NA build by its share of the full build's power.</summary>
        public float TopSpeedOf(CarTune.Stages t, bool blower, bool turboKit)
        {
            if (!KitOnNa(t, turboKit) || builtHp <= hp) return BuildTopSpeedMps(t.power, blower, turboKit);
            float stock = topSpeedMps > 1f ? topSpeedMps : 60f;
            return stock * (1f + CarTune.BuiltTopSpeedGain * Mathf.Clamp01((HpOf(t, turboKit) - hp) / (float)(builtHp - hp)));
        }

        /// <summary>The stock gearbox: see the overload below.</summary>
        public float[] BuildGearRatios(float wheelRadius, float finalDrive) =>
            BuildGearRatios(wheelRadius, finalDrive, BuildTopSpeedMps(0, false), PeakPowerRPM(false));

        /// <summary>
        /// Gear ratios for this car: the shape above, scaled so that in top
        /// gear the engine is at <paramref name="anchorRpm"/> exactly at
        /// <paramref name="vmax"/>. That anchor is what makes a 90 hp hatchback
        /// and a 600 hp supercar both gear sensibly off one table.
        ///
        /// THE ANCHOR IS PEAK POWER, not redline (2026-09-21). With redline at
        /// top speed, a car whose power falls away before redline could be
        /// geared LONGER on the tuning page and go faster than its own top
        /// speed — up to 32% faster on the '71 Cuda, whose torque dies at the
        /// top of the range. With the power peak there, this gearbox is the
        /// fastest the car can have: go longer and the engine is below its peak
        /// at that speed, go shorter and it is past it. Over the catalog that
        /// puts first gear a median 3% LONGER than the old anchor did, so the
        /// feel of a launch barely moved.
        /// </summary>
        public float[] BuildGearRatios(float wheelRadius, float finalDrive, float vmax, float anchorRpm)
        {
            Decode();
            int n = Mathf.Clamp(gears, 3, 8);
            float[] shape = n <= 4 ? Shape4 : (n == 5 ? Shape5 : Shape6);

            vmax = vmax > 1f ? vmax : 60f;
            // Capped at the LIMITER, not the redline (2026-10-07): PeakPowerRPM
            // walks to the limiter, and an engine still pulling past its
            // redline (GALANT GTO MR, Chaparral 2D) clamped here sat at the
            // redline at vmax with more power above it - it ran on past its
            // build's top speed, and a longer box beat stock by 3%. 100 rpm
            // under the limiter at most, so an engine still pulling there
            // tops out clear of the cut (TireForces cuts at limit - 50)
            // instead of bouncing on it; DeriveDrag balances it at vmax.
            float anchor = anchorRpm > 1f ? Mathf.Min(anchorRpm, RevLimitRPM - 100f) : redline;
            float wheelRpmAtVmax = vmax / (2f * Mathf.PI * wheelRadius) * 60f;
            float topRatio = anchor / Mathf.Max(1f, wheelRpmAtVmax * finalDrive);

            var ratios = new float[n];
            for (int g = 0; g < n; g++)
            {
                // Gear counts outside the table (7-8) stretch the six-speed
                // shape rather than inventing a new one.
                float t = shape.Length > 1 ? g / (float)(n - 1) * (shape.Length - 1) : 0f;
                int i = Mathf.Clamp(Mathf.FloorToInt(t), 0, shape.Length - 1);
                int j = Mathf.Min(i + 1, shape.Length - 1);
                ratios[g] = topRatio * Mathf.Lerp(shape[i], shape[j], t - i);
            }
            return ratios;
        }

        public bool IsTurbo => asp == "TURBO";
        public bool IsSupercharged => asp == "SuperCharger";
        /// <summary>Any forced induction — the gate on the boost voice.</summary>
        public bool IsForcedInduction => IsTurbo || IsSupercharged;
        /// <summary>Purpose-built race cars. Same name test RG2 uses; it drives
        /// the repair-cost premium and the skill gate, not the physics.</summary>
        public bool IsRaceCar => !string.IsNullOrEmpty(name) && name.Contains("Race Car");
        /// <summary>A rally car ("Rally Car", the Pajero's "Rally Raid Car").
        /// NOT covered by <see cref="IsRaceCar"/>.</summary>
        public bool IsRallyCar => !string.IsNullOrEmpty(name) && name.Contains("Rally");
        /// <summary>
        /// BUILT TO BE TUNED (2026-10-07, the owner: "Factory parts are not
        /// tuneable (exception is race cars and rally cars since they're built
        /// to be customized and can't receive different parts)"). A race car,
        /// a rally car, or any car whose sheet gives it an adjustable race
        /// suspension (the touring cars, the JGTC GT-R, the 155 TI, the Escudo
        /// dirt car): every setup row its factory hardware supports is open
        /// without buying a part, and NO shop part is sold for it - not a stage,
        /// not a weld, not a blower or a turbo kit: it drives on its sheet
        /// hardware (CarTune.BoughtOf), a race car with its race kit on the
        /// handling (CarTune.HandlingOf). Every other car's factory part works at
        /// its factory settings and opens nothing (CarSetupGate).
        /// </summary>
        public bool IsBuiltToTune => IsRaceCar || IsRallyCar || raceSusp > 0;

        public bool IsFrontDriven => drv == "FF" || drv == "4WD";
        public bool IsRearDriven => drv != "FF";
        /// <summary>Share of drive torque sent forward. RG2 does not carry a
        /// centre-diff bias, so 4WD uses a fixed rear-leaning split — that is
        /// what makes an Impreza still rotate on throttle instead of ploughing.
        /// </summary>
        public float FrontDriveShare => drv == "FF" ? 1f : (drv == "4WD" ? 0.4f : 0f);
    }

    /// <summary>
    /// The baked catalog: 317 accessible non-bike cars from RG2, price-sorted.
    /// Loaded once from Resources.
    /// </summary>
    public static class CarCatalog
    {
        [Serializable] class Bundle { public List<CarSpec> cars = new List<CarSpec>(); }

        const string ResourceName = "rg2_cars";
        static List<CarSpec> all;
        static Dictionary<string, CarSpec> byId;

        static void Load()
        {
            if (all != null) return;
            var text = Resources.Load<TextAsset>(ResourceName);
            if (text == null)
            {
                Debug.LogWarning("CarCatalog: Resources/" + ResourceName +
                                 ".json missing — falling back to the built-in car.");
                all = new List<CarSpec>();
            }
            else all = JsonUtility.FromJson<Bundle>(text.text).cars;

            byId = new Dictionary<string, CarSpec>();
            foreach (var c in all) { c.name = OneMaker(c.name); c.Decode(); byId[c.id] = c; }
            // 12-17: a withdrawn row (its model is out of the game: CarModelLibrary.WithdrawnRows) leaves the
            // list every dealer, rival, event and traffic pick reads; Get(id) still finds it for a save.
            all.RemoveAll(c => CarModelLibrary.IsWithdrawnRow(c.id));
        }

        /// <summary>A car's name with its maker once: some rows of the table say it twice.</summary>
        public static string OneMaker(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            int a = name.IndexOf(' ');
            if (a <= 0 || a + 1 >= name.Length) return name;
            int b = name.IndexOf(' ', a + 1), len = (b < 0 ? name.Length : b) - a - 1;
            return len == a && string.Compare(name, 0, name, a + 1, a, StringComparison.OrdinalIgnoreCase) == 0 ? name.Substring(a + 1) : name;
        }

        public static IReadOnlyList<CarSpec> All { get { Load(); return all; } }
        public static bool Ready { get { Load(); return all.Count > 0; } }

        public static CarSpec Get(string id)
        {
            Load();
            return id != null && byId.TryGetValue(id, out var c) ? c : null;
        }

        /// <summary>The sheet of a car somebody owns, with the engine it has: a factory turbo whose turbo is off has another one
        /// (<see cref="CarSpec.WithoutTurbo"/>). Whoever has the car and not only its id asks here.</summary>
        public static CarSpec Get(LifeSim.OwnedCar car) => car == null ? null : As(Get(car.specId), car.turboOff);

        /// <summary>That sheet with the factory's turbo off or on.</summary>
        public static CarSpec As(CarSpec spec, bool turboOff) => spec == null ? null : turboOff ? spec.WithoutTurbo ?? spec : spec.Factory;

        /// <summary>Cars whose price sits in a band, for the market's lanes.</summary>
        public static List<CarSpec> InPriceBand(int min, int max)
        {
            Load();
            var hits = new List<CarSpec>();
            foreach (var c in all) if (c.price >= min && c.price <= max) hits.Add(c);
            return hits;
        }

        public static List<CarSpec> InPriceBand(int min, int max, int maxAgeYears, int gameYear)
        {
            var hits = InPriceBand(min, max);
            hits.RemoveAll(c => gameYear - c.modelYear > maxAgeYears);
            return hits;
        }

        /// <summary>
        /// RG2's pick rule: sort by price and draw from the most expensive half
        /// of the eligible set, so a lane offers the best car the band allows
        /// rather than regressing to the cheapest every time.
        /// </summary>
        public static CarSpec PickFromUpperHalf(List<CarSpec> pool)
        {
            if (pool == null || pool.Count == 0) return null;
            pool.Sort((a, b) => b.price.CompareTo(a.price));
            int half = Mathf.Max(1, pool.Count / 2);
            return pool[UnityEngine.Random.Range(0, half)];
        }
    }
}
