using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// HOW FAR A CAR'S BODY LEANS, FROM ITS OWN SUSPENSION (owner, 2026-12-22,
    /// slide 1: "Side to side weight transfer is a great step forward for
    /// immersion, but it is currently way too sensitive. Could probably be
    /// tuned down at least 50%. Then should be based on stock suspension
    /// ratings, and suspension upgrades.").
    ///
    /// ONE derivation, from the numbers the physics itself drives on - the
    /// sheet's spring rates, the bars, the dampers, the tracks, the mass and
    /// its split, the centre of mass over the road:
    ///
    ///   lean per g   = m g h / K,   K = track^2 x (spring / 2 + bar), both axles
    ///   its rhythm   = sqrt(K / I)
    ///   its settling = the dampers against that K and I
    ///
    /// The race reads it off the car as it stands (<see cref="From(CarController)"/>:
    /// parts, the ADVANCED TUNING sliders and worn dampers are in it, because
    /// they are in the car), the garage off a catalogue entry
    /// (<see cref="Of(CarSpec, CarTune.Stages, CarSetup)"/>) with no car in the
    /// scene, and the traffic off its class (<see cref="TrafficDegPerG"/>).
    /// Nothing here holds a per-car table: a stiffer spring, a stiffer bar or a
    /// lower car leans less because K went up or h came down.
    /// </summary>
    public static class BodyRoll
    {
        /// <summary>The numbers the lean comes from, SI units.</summary>
        public struct Chassis
        {
            public float massKg, weightFront, wheelbase, trackF, trackR;
            /// <summary>Per wheel, N/m; per axle bar rate, N/m; per wheel, Ns/m.</summary>
            public float springF, springR, barF, barR, damperF, damperR;
            /// <summary>Centre of mass over the road, m.</summary>
            public float cgOverRoad;
            /// <summary>About the centre of mass, kg m^2.</summary>
            public float inertiaRoll, inertiaPitch;
        }

        /// <summary>What follows from them.</summary>
        public struct Ride
        {
            /// <summary>Static: what the springs and bars give under a g.</summary>
            public float rollDegPerG, pitchDegPerG;
            public float rollHz, pitchHz;
            /// <summary>The dampers' share of critical in roll. The bars add
            /// stiffness and no damping, so an old car that leans on its bars
            /// rocks longer than a stiff-sprung one.</summary>
            public float rollDamping;
            public float cgOverRoad;
            /// <summary>What the player sees, deg per g (<see cref="DrawnShare"/>).</summary>
            public float DrawnDegPerG => rollDegPerG * DrawnShare;
        }

        /// <summary>The drawn body's lean over the static figure. PC136 drew
        /// 1.8 of it (and over 2.5 for a moment in a flick); this is the
        /// owner's "at least 50 %" less, the same share for every car.</summary>
        public const float DrawnShare = 0.85f;
        /// <summary>The share of the static figure the rigid body itself rolls
        /// in the running game (measured 0.75-0.80, HandlingPlayCheck W: part
        /// of the cornering force is the arcade stabilizer at the centre of
        /// mass, which rolls nothing).</summary>
        public const float PhysicsShare = 0.78f;

        public static Ride Of(in Chassis c)
        {
            var r = new Ride();
            float m = Mathf.Max(300f, c.massKg);
            float wdF = Mathf.Clamp(c.weightFront, 0.3f, 0.7f);
            float a = c.wheelbase * (1f - wdF), b = c.wheelbase * wdF;
            float h = Mathf.Clamp(c.cgOverRoad, 0.15f, 1.6f);
            float tF2 = c.trackF * c.trackF, tR2 = c.trackR * c.trackR;
            float kRoll = Mathf.Max(1000f, tF2 * (c.springF * 0.5f + c.barF) + tR2 * (c.springR * 0.5f + c.barR));
            float kPitch = Mathf.Max(1000f, 2f * (c.springF * a * a + c.springR * b * b));
            float iRoll = Mathf.Max(50f, c.inertiaRoll + m * h * h);
            float iPitch = Mathf.Max(50f, c.inertiaPitch + m * h * h);
            r.cgOverRoad = h;
            r.rollDegPerG = m * 9.81f * h / kRoll * Mathf.Rad2Deg;
            r.pitchDegPerG = m * 9.81f * h / kPitch * Mathf.Rad2Deg;
            r.rollHz = Mathf.Sqrt(kRoll / iRoll) / (2f * Mathf.PI);
            r.pitchHz = Mathf.Sqrt(kPitch / iPitch) / (2f * Mathf.PI);
            r.rollDamping = 0.5f * (c.damperF * tF2 + c.damperR * tR2) / (2f * Mathf.Sqrt(kRoll * iRoll));
            return r;
        }

        /// <summary>The car as it stands: its parts, its setup and what its
        /// faults leave of the dampers are already in these fields.</summary>
        public static Chassis From(CarController c)
        {
            var o = new Chassis();
            if (c == null) return o;
            o.massKg = c.massKg;
            o.weightFront = c.weightDistFront;
            o.wheelbase = c.wheelbase;
            o.trackF = Mathf.Clamp(c.TrackOf(0), 1.0f, 2.2f);
            o.trackR = Mathf.Clamp(c.TrackOf(2), 1.0f, 2.2f);
            o.springF = c.springRateFront; o.springR = c.springRateRear;
            o.barF = c.antiRollFront; o.barR = c.antiRollRear;
            o.damperF = c.damperFront * c.faultDamperMult; o.damperR = c.damperRear * c.faultDamperMult;
            o.cgOverRoad = CgOverRoad(c.cgHeight, c.mountHeight, c.restLength,
                                      0.5f * (c.WheelRadiusOf(0) + c.WheelRadiusOf(2)));
            Vector3 it = c.Body != null ? c.Body.inertiaTensor : new Vector3(o.massKg * 1.5f, 0f, o.massKg * 0.33f);
            o.inertiaRoll = it.z; o.inertiaPitch = it.x;
            return o;
        }

        public static Ride Of(CarController c) => Of(From(c));

        /// <summary>The car settles StaticSagRef into a rest length measured
        /// from its mounts, so a shorter spring brings the body down to the
        /// road (the ride-height parts and slider), and the centre of mass
        /// with it.</summary>
        public static float CgOverRoad(float cgHeight, float mountHeight, float restLength, float tyreRadius) =>
            cgHeight - (mountHeight - (restLength + tyreRadius - CarController.StaticSagRef));

        /// <summary>
        /// The same car with no CarController in the scene (the garage, the
        /// parts page): <paramref name="tune"/> is what is bolted on,
        /// <paramref name="setup"/> the ADVANCED TUNING sliders (null = as the
        /// parts leave it). DrawnDegPerG of the result is what the player will
        /// see on the road.
        /// </summary>
        public static Ride Of(CarSpec spec, CarTune.Stages tune, CarSetup setup = null) =>
            spec == null ? default : Of(From(spec, CarSetupBasis.FromSpec(spec, tune, false), setup));

        public static Chassis From(CarSpec spec, in CarSetupBasis b, CarSetup s = null)
        {
            var o = new Chassis();
            if (spec == null) return o;
            var fit = CarModelLibrary.Fit(CarModelLibrary.LoadFor(spec), spec);
            o.massKg = b.massKg;
            o.weightFront = CarController.WeightDistFrontOf(spec);
            o.wheelbase = fit.wheelbase;
            o.trackF = Mathf.Clamp(fit.trackF, 1.0f, 2.2f);
            o.trackR = Mathf.Clamp(fit.trackR, 1.0f, 2.2f);
            float T(SetupParam p) => s == null ? 0f : s.Get(p);
            o.springF = CarSetupRanges.Of(b, SetupParam.SpringFront).Value(T(SetupParam.SpringFront));
            o.springR = CarSetupRanges.Of(b, SetupParam.SpringRear).Value(T(SetupParam.SpringRear));
            o.barF = CarSetupRanges.Of(b, SetupParam.ArbFront).Value(T(SetupParam.ArbFront));
            o.barR = CarSetupRanges.Of(b, SetupParam.ArbRear).Value(T(SetupParam.ArbRear));
            o.damperF = CarSetupRanges.Of(b, SetupParam.DamperFront).Value(T(SetupParam.DamperFront));
            o.damperR = CarSetupRanges.Of(b, SetupParam.DamperRear).Value(T(SetupParam.DamperRear));
            float rest = CarSetupRanges.Of(b, SetupParam.RideHeight).Value(T(SetupParam.RideHeight));
            // (ApplySetup's own line for the centre of mass.)
            float cg = Mathf.Max(CarTune.MinCgHeight, b.cgHeight + (rest - b.restLength));
            o.cgOverRoad = CgOverRoad(cg, CarController.DefaultMountHeight, rest, 0.5f * (fit.radiusF + fit.radiusR));
            // The slab the physics uses (CarController.ApplyInertiaTensor), its
            // box about a metre high.
            float w = spec.widthMm > 0 ? spec.widthMm * 0.001f : 1.72f, l = spec.lengthMm > 0 ? spec.lengthMm * 0.001f : 4.1f;
            o.inertiaRoll = o.massKg * (w * w + 1f) / 12f;
            o.inertiaPitch = o.massKg * (l * l + 1f) / 12f;
            return o;
        }

        // ---- traffic ---------------------------------------------------------
        // Not CarControllers, and no sheet to read: the same formula with the
        // springs written as the ride frequency their class is sprung at, and
        // the bars as their share of the roll stiffness. Per wheel k = (2 pi
        // f)^2 m / 4, so the mass drops out of m g h / K:
        //   4 g h (1 - bars) / (track^2 (2 pi f)^2).
        // The saloon row is the catalogue's own everyday saloon (the '98 Taurus
        // off its sheet: 1.08 / 1.41 Hz, 60 % on its bars, 2.95 deg/g); a
        // police car is sprung stiffer, a van, truck, bus or rig stands taller.

        /// <summary>One traffic body's drawn lean, deg per g, from what it is
        /// (TrafficModels.Car .. Rig) and its size (m).</summary>
        public static float TrafficDegPerG(int kind, float widthM, float heightM)
        {
            float hz, bars, cg;
            switch (kind)
            {
                case TrafficModels.Police: hz = 1.40f; bars = 0.60f; cg = 0.32f; break;
                case TrafficModels.Van: hz = 1.50f; bars = 0.50f; cg = 0.36f; break;
                case TrafficModels.Truck: hz = 1.55f; bars = 0.45f; cg = 0.38f; break;
                case TrafficModels.Bus: hz = 1.35f; bars = 0.55f; cg = 0.36f; break;
                case TrafficModels.Rig: hz = 1.60f; bars = 0.45f; cg = 0.38f; break;
                default: hz = 1.25f; bars = 0.60f; cg = 0.32f; break;
            }
            float track = 0.86f * Mathf.Clamp(widthM, 1.4f, 2.6f);
            float h = cg * Mathf.Clamp(heightM, 1.1f, 4.2f), w = 2f * Mathf.PI * hz;
            float deg = 4f * 9.81f * h * (1f - bars) / (track * track * w * w) * Mathf.Rad2Deg;
            return Mathf.Clamp(deg, 0.5f, 6f) * DrawnShare;
        }

        /// <summary>One traffic body's lean as it drives: the g of the path it
        /// is on (speed x yaw rate, 0.15 s), eased onto over a body's settle
        /// (0.3 s). A handful of flops a car a step.</summary>
        public struct TrafficLean
        {
            public float degPerG, deg;
            float g, yawWas;
            bool have;

            /// <summary>The lean for this step, deg about the car's nose (+ =
            /// right side up, a right turn).</summary>
            public float Step(float speed, float yawDeg, float dt, bool jumped)
            {
                float want = 0f;
                if (have && !jumped && speed > 0.5f && dt > 1e-4f)
                {
                    float r = Mathf.DeltaAngle(yawWas, yawDeg) * Mathf.Deg2Rad / dt;
                    g = Mathf.Lerp(g, Mathf.Clamp(speed * r / 9.81f, -0.6f, 0.6f), 1f - Mathf.Exp(-dt / 0.15f));
                    want = g * degPerG;
                }
                else g = 0f;
                yawWas = yawDeg; have = true;
                deg = jumped ? 0f : Mathf.Lerp(deg, want, 1f - Mathf.Exp(-dt / 0.3f));
                return deg;
            }
        }
    }
}
