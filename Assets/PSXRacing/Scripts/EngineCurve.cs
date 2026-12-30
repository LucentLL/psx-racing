using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WHAT THE ENGINE GIVES AT AN RPM: the one place it is worked out (dyno-1226; the owner: "The game needs a Dyno").
    ///
    /// The drive (CarController.TireForces), the start (Launch/CarController.Launch) and the dyno's chart (LifeSim/Dyno) all
    /// ask this struct, so a chart cannot say anything the road does not. It holds what is bolted to one car: the torque curve
    /// at its power stage, the blower, the turbo and its lag. The pedal, the boost of the moment, the faults and the heat come
    /// in with each question.
    ///
    ///   torque at the crank = curve x blower x pedal x turbo share
    ///   push at the wheels  = that x gear x final drive x drivetrain share / wheel radius x faults x heat
    ///
    /// The order of the factors is the order the drive always had, so the numbers are the same to the last bit.
    /// </summary>
    public struct EngineCurve
    {
        /// <summary>The curve's points, rpm and Nm at full throttle, power stage in. Shared with the catalog on a stock car: never write into them.</summary>
        public float[] rpm, nm;
        /// <summary>How much the power stage scaled the sheet's curve by.</summary>
        public float scale;
        /// <summary>A Roots blower is on it.</summary>
        public bool blown;
        /// <summary>The most the blower may multiply the torque by (CarSpec.BlowCap), 0 = all it can.</summary>
        public float blowCap;
        public float idle, redline, limiter;
        /// <summary>The power stage a turbo spools by, and the share of the curve the engine makes with no boost (1 = no turbo).</summary>
        public int stage;
        public float offBoost;
        /// <summary>
        /// A PLACE FOR THE FAULTS' SHAPE, empty today. Every fault costs the same share at every rpm. When a fault may cost more
        /// where it hurts (plugs at the top, an air leak at the bottom), this is what the flat share is multiplied by, evenly
        /// spaced from idle to redline. Null = flat, exactly as before. Who fills it: FaultCatalog.ShapeOf.
        /// </summary>
        public float[] faultShape;

        public bool HasTurbo => offBoost < 0.999f;

        /// <summary>The engine of a car with these parts on it: what CarController.ApplySpec drives with and what the dyno measures.</summary>
        public static EngineCurve Of(CarSpec spec, CarTune.Stages tune, bool blower, bool turboKit)
        {
            tune = CarTune.BoughtOf(spec.IsBuiltToTune, tune);
            if (spec.IsBuiltToTune) blower = turboKit = false;
            if (!spec.CanFitTurboKit) turboKit = false;
            if (turboKit) blower = false;
            spec.Decode();
            var e = new EngineCurve
            {
                scale = 1f, blown = blower, blowCap = blower ? spec.BlowCap(tune) : 0f, idle = spec.idleRPM, redline = spec.redline, limiter = spec.RevLimitRPM, stage = CarTune.Clamp(tune.power),
                offBoost = spec.OnTurboPath(turboKit) ? CarTune.TurboOffBoost(spec.hp, spec.HpAtStage(tune.power, turboKit), spec.IsTurbo) : 1f,
            };
            if (turboKit && tune.under >= CarTune.HighComp)
            {
                // (the NA build is still under the kit: off boost it makes what it made, and a kit that may give little is a small one)
                e.offBoost = CarTune.TurboOffBoost(spec.HpAtStage(tune.under, false), spec.HpOf(tune, true), false);
                if (spec.AtCap(tune, true)) e.stage = 1;
            }
            if (spec.curveRPM != null && spec.curveRPM.Length >= 2)
            {
                e.rpm = spec.curveRPM;
                // A POWER stage scales the whole curve rather than adding a flat
                // figure: the shape is this engine's character and the stage is
                // buying more of the same engine. Never write into spec.curveNm:
                // CarSpec instances are shared out of the catalog, so scaling in
                // place would tune every other car of the same model, including
                // the opponents, and would compound each time a race loaded.
                e.scale = spec.hp > 0 ? spec.HpOf(tune, turboKit) / (float)spec.hp : 1f;
                if (Mathf.Abs(e.scale - 1f) < 1e-4f) e.nm = spec.curveNm;
                else
                {
                    e.nm = new float[spec.curveNm.Length];
                    for (int i = 0; i < e.nm.Length; i++) e.nm[i] = spec.curveNm[i] * e.scale;
                }
            }
            return e;
        }

        // ---- the curve ---------------------------------------------------------------------------------------------

        /// <summary>Torque off the points alone, no blower. They are at arbitrary rpm, few and in order, so a walk is cheaper
        /// than a search.</summary>
        public static float Raw(float[] rpm, float[] nm, float r)
        {
            if (rpm == null || rpm.Length < 2) return CarController.DefaultTorqueAt(r);
            if (r <= rpm[0]) return nm[0] * Mathf.InverseLerp(0f, rpm[0], r);
            for (int i = 0; i < rpm.Length - 1; i++)
            {
                if (r > rpm[i + 1]) continue;
                float f = Mathf.InverseLerp(rpm[i], rpm[i + 1], r);
                return Mathf.Lerp(nm[i], nm[i + 1], f);
            }
            return nm[nm.Length - 1];
        }

        /// <summary>Full throttle with the boost up: what gearing, top speed and drag are solved from.</summary>
        public float Steady(float r) => Raw(rpm, nm, r) * (!blown ? 1f : blowCap > 0f ? Mathf.Min(blowCap, CarTune.BlowerBoost(r, idle, redline)) : CarTune.BlowerBoost(r, idle, redline));

        // ---- the turbo ---------------------------------------------------------------------------------------------

        /// <summary>0 at idle, 1 at redline.</summary>
        public float Frac(float r) => Mathf.Clamp01((r - idle) / Mathf.Max(redline - idle, 1f));

        /// <summary>The boost the revs allow, once it has had the time.</summary>
        public float FullBoost(float r) => CarTune.BoostAvailable(Frac(r), stage);

        /// <summary>
        /// The boost one step of time on. The turbo can only make what the revs allow (CarTune.BoostAvailable) and gets there at
        /// its own pace (CarTune.SpoolRate), the lag, longer for a bigger turbo; with the throttle shut it bleeds off, so a lift
        /// in a corner costs the boost back. <paramref name="load"/>: the share an engine turning free makes (1 = it pulls).
        /// </summary>
        public float StepBoost(float boost, float r, float pedal, float load, float dt)
        {
            if (!HasTurbo) return 1f;
            float frac = Frac(r);
            float target = pedal > 0.1f ? CarTune.BoostAvailable(frac, stage) * Mathf.Clamp01(pedal * 1.25f) * load : 0f;
            float rate = target > boost ? CarTune.SpoolRate(frac, stage) : CarTune.BoostBleedRate;
            return Mathf.MoveTowards(boost, target, rate * dt);
        }

        /// <summary>The share of the curve the engine makes at this boost.</summary>
        public float Share(float boost) => HasTurbo ? offBoost + (1f - offBoost) * boost : 1f;

        // ---- what comes out ----------------------------------------------------------------------------------------

        /// <summary>Torque at the crank, Nm, a sound engine at its proper heat.</summary>
        public float Crank(float r, float pedal, float share) => Steady(r) * pedal * share;

        /// <summary>What the faults leave at these revs: their flat share, or (faultShape) more here and less there.</summary>
        public float Faults(float r, float flat)
        {
            if (faultShape == null || faultShape.Length < 2) return flat;
            float at = Frac(r) * (faultShape.Length - 1);
            int i = Mathf.Min((int)at, faultShape.Length - 2);
            return flat * Mathf.Lerp(faultShape[i], faultShape[i + 1], at - i);
        }

        /// <summary>Torque at the crank with the car's faults and heat in it.</summary>
        public float Nm(float r, float pedal, float share, float fault, float heat) => Steady(r) * pedal * share * Faults(r, fault) * heat;

        /// <summary>What a torque pushes with where the tires meet the road, or the rollers, N.</summary>
        public static float Push(float crankNm, float gear, float finalDrive, float drivetrain, float radius, float fault, float heat) =>
            crankNm * gear * finalDrive * drivetrain / radius * fault * heat;
    }
}
