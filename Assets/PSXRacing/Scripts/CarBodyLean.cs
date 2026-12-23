using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Render-only body roll, dive and squat on the car's SHELL.
    ///
    /// Black Box did this as a separate layer from the physics — MW05's ecar
    /// carries BodyRoll / BodyDive / BodySquat as "degrees per g, max g,
    /// degrees per second" triplets scaled by chassis.RENDER_MOTION — and it
    /// is the right split here too. The Rigidbody already rolls on its springs
    /// and anti-roll bars; that motion is small by design (a rigid PS1 shell on
    /// a 240-line screen barely shows two degrees of it) and it is PHYSICS, so
    /// exaggerating it would change where the weight goes. This leans the mesh
    /// child and nothing else: the collider, the wheels and the solver never
    /// see it, and the wheels stay planted while the body moves over them —
    /// which is what makes a drift READ on a phone.
    ///
    /// Composed on top of the model's own yaw and offset from CarBody, so a
    /// pack whose shells face -Z still leans about the CAR'S axes.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class CarBodyLean : MonoBehaviour
    {
        public CarController car;
        public CarBody body;
        /// <summary>The shell's transform. Taken from <see cref="CarBody"/>
        /// when not wired, because that is the one component that knows which
        /// child is the body and which are the wheels.</summary>
        public Transform bodyRoot;

        // ---- MW-shaped constants (deg/g, cap in g, rate in deg/s) -----------
        // Modest on purpose: the springs already give real roll, so this is
        // the visible EXCESS. On a 1.72 m wide shell the 1.69 deg maximum here
        // (1.3 deg/g capped at 1.3 g) drops the outside sill about 2.5 cm —
        // enough to read from a chase camera, not enough to plant the sill in
        // the road. It was 1.8 x 1.5 = 2.7 deg, and 2.7 was measured against a
        // lean that ALSO pinned to its clamp for the whole of every slide,
        // because the g it read was v x yawRate rather than an accelerometer.
        // With the measure honest the same number read as too much.
        public const float RollDegPerG = 1.3f;
        public const float RollMaxG = 1.3f;
        public const float RollRateDegPerSec = 25f;
        public const float PitchDegPerG = 1.2f;
        public const float PitchMaxG = 1.0f;
        public const float PitchRateDegPerSec = 20f;
        /// <summary>The RENDER_MOTION multiplier. 1 = the constants as stated.</summary>
        public const float RenderMotion = 1f;
        /// <summary>Longitudinal g is DIFFERENCED off forward speed once a
        /// frame, and physics runs at 60 Hz under a render rate that may not
        /// be: the raw difference is zero on the frames between ticks and
        /// double on the frames after. Smoothed over this many seconds it
        /// averages to the true acceleration.</summary>
        const float LongGTau = 0.15f;
        /// <summary>The same filter on the LATERAL channel, which had none.
        /// Longer, because the lateral read is now a difference of the whole
        /// velocity vector and so carries every kerb and every wall.</summary>
        const float LatGTau = 0.20f;
        /// <summary>Seconds the lean takes to settle onto its target, on top of
        /// the degrees-per-second slew. MoveTowards alone is a linear ramp that
        /// arrives at the cap and stops dead; a first-order settle underneath it
        /// is what makes the shell ease in and ease out.</summary>
        const float RollTau = 0.30f;
        const float PitchTau = 0.25f;
        /// <summary>Above this many g the reading is a teleport or a wall, not
        /// the road — see the drop in LateUpdate. Well clear of the ~1.3 g the
        /// tyres can actually make and of the 1.3 g clamp on the lean itself.
        /// </summary>
        const float DiscontinuityG = 4f;

        /// <summary>Roll for a signed lateral g (positive = turning LEFT).
        /// The body rolls OUT of the turn — a left turn drops the right
        /// sill, which is a negative rotation about the car's forward axis.</summary>
        public static float RollDegFor(float latG) =>
            -Mathf.Clamp(latG, -RollMaxG, RollMaxG) * RollDegPerG * RenderMotion;

        /// <summary>Pitch for a signed longitudinal g (positive = accelerating).
        /// Braking dives the nose (positive rotation about the car's right
        /// axis), throttle squats it.</summary>
        public static float PitchDegFor(float longG) =>
            -Mathf.Clamp(longG, -PitchMaxG, PitchMaxG) * PitchDegPerG * RenderMotion;

        float roll, pitch;
        float rollV, pitchV;
        bool hitPending;
        double lastFixedTime = -1.0;
        float longG, latG;

        // ---- FEEL-1220: WEIGHT YOU CAN SEE (owner 12-20) --------------------
        // "Cars look very stiff when switching lanes, crashing, etc. Weight
        // transfer only seems noticeable during acceleration and braking."
        // OLD: a flat 1.3 deg/g on every car (saloon and race car alike), fed
        // through a 0.20 s g filter, a 0.30 s settle and a 25 deg/s slew - three
        // lags in a row that flattened a 2.5 s lane change to a fraction of its
        // lean and never swung back - and every jolt over 4 g (any hit) thrown
        // away, so a struck body did not move at all.
        // NEW, by rule from each car's OWN chassis (the numbers the physics
        // already runs): the drawn body rolls RollGain x the car's static roll
        // gradient m g h / K_roll (springs and bars, its tracks, its CG height)
        // and pitches RollGain x its pitch gradient m g h / K_pitch; the shell
        // is a sprung mass at the car's own roll / pitch frequency
        // sqrt(K / I) with its dampers' ratio, so it swings through a lane
        // change and settles with the overshoot its dampers allow; a hit's
        // velocity change kicks that sprung mass. The physics never sees any
        // of it: lap times and balance cannot move. RollGain 1.8 puts the
        // 1990s bands where the brief has them (soft saloon 5-7 deg/g, sports
        // coupe 3-4, race car 1-2) from each car's own physics gradient.
        // ---- 2026-12-22: BY ITS OWN SUSPENSION, AND CALM ---------------------
        // The owner, after two days with the above: "a great step forward for
        // immersion, but it is currently way too sensitive. Could probably be
        // tuned down at least 50%. Then should be based on stock suspension
        // ratings, and suspension upgrades." Two causes:
        //  1. SIZE: 1.8 x the car's own figure, on every car.
        //  2. SPEED: the lean asked for the total minus the physics' own roll
        //     SMOOTHED over 0.25 s, so for the first quarter second of every
        //     steering move the body was sent past the total by the physics'
        //     whole roll: 2.6 x in a flick, 1.6 x in a small correction.
        // NOW the drawn body is one sprung mass on the car's own numbers
        // (BodyRoll: springs, bars, dampers, tracks, height, mass - parts,
        // tuning and worn dampers included), leaning BodyRoll.DrawnShare of its
        // static figure. The rigid body underneath rolls too, so the shell turns
        // by the DIFFERENCE of two models fed the same g: the body the player
        // should see, less the roll the physics makes of that g. In a steady
        // turn the two nearly cancel and the picture IS the physics; a kerb or a
        // camber, which the model of the physics does not contain, still shows.
        /// <summary>The g the drawn body leans to, eased over this (s): a tap
        /// of the wheel is over before the body has gone anywhere.</summary>
        const float CalmGTau = 0.08f;
        /// <summary>The drawn body's damping over the dampers' own share of
        /// critical in roll: tyres, bushes and seats take the ringing out of a
        /// real car as well. A stock car comes to 0.5-0.8 (one soft roll, no
        /// wag), a worn strut to 0.2-0.3 (it floats and rocks on), a race
        /// coilover to 1 (it is just there).</summary>
        const float CalmDamping = 1.7f;
        /// <summary>Dive and squat on top of the physics' own, as a share of
        /// the car's own pitch figure (1.2 deg/g on every car before: the
        /// catalogue's middle car keeps about what it had, a soft one dives
        /// more, a stiff one less).</summary>
        const float PitchShare = 0.5f;
        /// <summary>PSX_ROLL136=1: PC136's lean, for a before / after
        /// (HandlingPlayCheck R).</summary>
        public static bool Pc136 = System.Environment.GetEnvironmentVariable("PSX_ROLL136") == "1";

        BodyRoll.Ride ride;
        int rideAge;
        /// <summary>This car's figures, re-read off the car a few times a
        /// second (a fault or a setup can change them under way).</summary>
        public BodyRoll.Ride Ride
        {
            get
            {
                if (rideAge <= 0) { ride = BodyRoll.Of(car); rideAge = 20; }
                return ride;
            }
        }
        float calmG, pitchG;
        float seen, seenV, below, belowV;   // the body the player sees; the model of the physics' own roll

        void CalmBody(float dt, bool grounded, float hitLatDv)
        {
            rideAge--;
            var r = Ride;
            float w = 2f * Mathf.PI * Mathf.Clamp(r.rollHz, 0.6f, 4.5f);
            float zBelow = Mathf.Clamp(r.rollDamping, 0.06f, 1.2f);
            float zSeen = Mathf.Clamp(r.rollDamping * CalmDamping, 0.15f, 1.2f);
            calmG = Mathf.Lerp(calmG, latG, 1f - Mathf.Exp(-dt / CalmGTau));
            float gSeen = r.rollDegPerG * BodyRoll.DrawnShare;
            // OUT OF THE TURN: latG is accel . right, + in a right turn, and a
            // right turn lifts the right sill (+z). See SprungBody.
            float wantSeen = grounded ? Mathf.Clamp(calmG, -WeightMaxG, WeightMaxG) * gSeen : 0f;
            float wantBelow = grounded ? Mathf.Clamp(latG, -WeightMaxG, WeightMaxG) * r.rollDegPerG * BodyRoll.PhysicsShare : 0f;
            // A hit's sideways velocity change, as the roll rate it gives a
            // sprung body about its roll axis: w^2 (m g h / K) dv / g.
            if (hitLatDv != 0f) seenV += w * w * r.rollDegPerG * hitLatDv / 9.81f;
            float cap = gSeen * WeightClampG;
            int n = Mathf.Clamp(Mathf.CeilToInt(dt * 240f), 1, 16);
            float h = dt / n;
            for (int k = 0; k < n; k++)
            {
                seenV += (w * w * (wantSeen - seen) - 2f * zSeen * w * seenV) * h;
                seen += seenV * h;
                if (Mathf.Abs(seen) > cap) { seen = Mathf.Sign(seen) * cap; if (seenV * seen > 0f) seenV *= -0.3f; }
                belowV += (w * w * (wantBelow - below) - 2f * zBelow * w * belowV) * h;
                below += belowV * h;
            }
            roll = seen - below;
            rollV = seenV - belowV;

            pitchG = Mathf.Lerp(pitchG, Mathf.Clamp(longG, -PitchMaxG, PitchMaxG), 1f - Mathf.Exp(-dt / LongGTau));
            float wantPitch = grounded ? -pitchG * r.pitchDegPerG * PitchShare : 0f;
            float next = Mathf.Lerp(pitch, wantPitch, 1f - Mathf.Exp(-dt / PitchTau));
            pitch = Mathf.MoveTowards(pitch, next, PitchRateDegPerSec * dt);
            pitchV = 0f;
        }

        /// <summary>LAB row "bodyweight" (live). Off = the old flat lean.</summary>
        public static bool Weight = System.Environment.GetEnvironmentVariable("PSX_BODYWEIGHT") != "0";
        /// <summary>PC136: the drawn body's total lean over the physics' own (both axes).</summary>
        public const float RollGain = 1.8f;
        /// <summary>g filter (NEW): only the per-tick jitter of a differenced
        /// velocity; the sprung body below does the rest.</summary>
        const float WeightGTau = 0.05f;
        /// <summary>Most g the target leans for (the tyres make about 1.3).</summary>
        const float WeightMaxG = 1.4f;
        /// <summary>The largest lean, in g of the car's own gradient: a hit
        /// rocks the body further than a corner, never past this.</summary>
        const float WeightClampG = 1.8f;
        /// <summary>Largest velocity change one hit sample may kick with, m/s.</summary>
        const float HitDvMax = 3f;

        /// <summary>This car's numbers, from its own chassis (see above).</summary>
        public struct Sprung { public float rollDegPerG, pitchDegPerG, rollHz, pitchHz, zeta, hM; }

        public static Sprung SprungOf(CarController c)
        {
            var s = new Sprung();
            if (c == null) return s;
            float m = Mathf.Max(300f, c.massKg);
            float wdF = Mathf.Clamp(c.weightDistFront, 0.3f, 0.7f);
            float tF = 1.46f, tR = 1.46f;
            if (c.wheelHubs != null && c.wheelHubs.Length >= 4 && c.wheelHubs[0] != null && c.wheelHubs[1] != null &&
                c.wheelHubs[2] != null && c.wheelHubs[3] != null)
            {
                tF = Mathf.Clamp(Mathf.Abs(c.wheelHubs[0].localPosition.x - c.wheelHubs[1].localPosition.x), 1.0f, 2.2f);
                tR = Mathf.Clamp(Mathf.Abs(c.wheelHubs[2].localPosition.x - c.wheelHubs[3].localPosition.x), 1.0f, 2.2f);
            }
            float a = c.wheelbase * (1f - wdF), b = c.wheelbase * wdF;
            float r = c.wheelRadius > 0.1f ? c.wheelRadius : 0.31f;
            float h = Mathf.Clamp(c.cgHeight - (CarController.StockHubRest - r), 0.2f, 0.9f);
            float kRoll = tF * tF * (c.springRateFront * 0.5f + c.antiRollFront) +
                          tR * tR * (c.springRateRear * 0.5f + c.antiRollRear);
            float kPitch = 2f * (c.springRateFront * a * a + c.springRateRear * b * b);
            kRoll = Mathf.Max(kRoll, 1000f); kPitch = Mathf.Max(kPitch, 1000f);
            s.hM = h;
            s.rollDegPerG = m * 9.81f * h / kRoll * Mathf.Rad2Deg;
            s.pitchDegPerG = m * 9.81f * h / kPitch * Mathf.Rad2Deg;
            Vector3 it = c.Body != null ? c.Body.inertiaTensor : new Vector3(m * 0.4f, m, m * 0.4f);
            s.rollHz = Mathf.Sqrt(kRoll / Mathf.Max(50f, it.z + m * h * h)) / (2f * Mathf.PI);
            s.pitchHz = Mathf.Sqrt(kPitch / Mathf.Max(50f, it.x + m * h * h)) / (2f * Mathf.PI);
            float zF = c.damperFront / (2f * Mathf.Sqrt(Mathf.Max(1f, c.springRateFront * m * wdF * 0.5f)));
            float zR = c.damperRear / (2f * Mathf.Sqrt(Mathf.Max(1f, c.springRateRear * m * (1f - wdF) * 0.5f)));
            s.zeta = Mathf.Clamp(0.5f * (zF + zR), 0.2f, 0.9f);
            return s;
        }

        /// <summary>The render lean's own angles this frame (deg), for checks.</summary>
        public float LeanRollDeg => roll;
        public float LeanPitchDeg => pitch;

        void OnCollisionEnter(Collision c) { hitPending = true; }
        void OnCollisionStay(Collision c) { hitPending = true; }

        /// <summary>The shell as a sprung mass on the car's own springs: x'' =
        /// w^2 (target - x) - 2 zeta w x', the target the EXCESS of the drawn
        /// lean over the physics' (RollGain - 1 of the car's gradient), a hit a
        /// kick of the roll rate the impulse gives the sprung mass (the rigid
        /// body, hit near its CG, barely rolls).</summary>
        void SprungBody(float dt, bool grounded, float hitLatDv, float hitLongDv)
        {
            if (!Pc136) { CalmBody(dt, grounded, hitLatDv); return; }
            var s = SprungOf(car);
            float wr = 2f * Mathf.PI * Mathf.Clamp(s.rollHz, 0.6f, 4f);
            float wp = 2f * Mathf.PI * Mathf.Clamp(s.pitchHz, 0.6f, 4f);
            float gR = s.rollDegPerG * RollGain, gP = s.pitchDegPerG * RollGain;
            float exR = gR - s.rollDegPerG, exP = gP - s.pitchDegPerG;
            // OUT OF THE TURN. latG here is accel . right, POSITIVE IN A RIGHT
            // TURN (RollDegFor's "positive = turning left" was never true: v x
            // yawRate before it was positive turning right too), so the old
            // -latG rolled the shell INTO every turn - by 1.3 deg/g against the
            // physics' own 1.6-2.4 deg/g outward, cancelling half of the roll
            // the springs made (measured 12-20, W: the Taurus at 0.5 g, physics
            // 1.20 deg, drawn 0.47). A positive z turn lifts the right sill, so
            // a right turn (load on the LEFT) wants +latG. Pitch was right.
            // ROUND 2: the DRAWN total is RollGain x the car's gradient. The
            // physics' own roll measured 0.75-0.8 of its static gradient (tyre
            // compliance, the bars' force cap), so "add 0.8 x" fell short of
            // the bands; the lean now makes up the difference to the target
            // from the physics roll the car actually has (against the road,
            // smoothed so a kerb's jolt still shows).
            float physNow = PhysRollToRoad();
            physRollSm = Mathf.Lerp(physRollSm, physNow, 1f - Mathf.Exp(-dt / 0.25f));
            float wantRoll = grounded ? Mathf.Clamp(latG, -WeightMaxG, WeightMaxG) * gR - physRollSm : 0f;
            wantRoll = Mathf.Clamp(wantRoll, -exR * 2.5f, exR * 2.5f);
            // w^2 x (m g h / K) x dv / g = m h dv / I: the roll rate an impulse
            // through the CG gives a sprung body about its roll axis.
            if (hitLatDv != 0f) rollV += wr * wr * s.rollDegPerG * hitLatDv / 9.81f;
            float capR = gR * WeightClampG;
            int n = Mathf.Clamp(Mathf.CeilToInt(dt * 240f), 1, 16);
            float h = dt / n;
            for (int k = 0; k < n; k++)
            {
                rollV += (wr * wr * (wantRoll - roll) - 2f * s.zeta * wr * rollV) * h;
                roll += rollV * h;
                // The body's travel ends: a bump stop, not a wall of rubber.
                if (Mathf.Abs(roll) > capR) { roll = Mathf.Sign(roll) * capR; if (rollV * roll > 0f) rollV *= -0.3f; }
            }
        }

        float physRollSm;
        /// <summary>This frame: how far a drawn hub was held below the physics'
        /// (a tyre the seat could not clear by lifting, m), and the seat's lift.</summary>
        public float HubHeldM { get; private set; }
        public float SeatLiftM { get; private set; }
        /// <summary>The rigid body's roll against the road under it (deg, + = right side up).</summary>
        float PhysRollToRoad()
        {
            Vector3 n = Vector3.zero;
            var wc = car.wheelContacts;
            for (int i = 0; i < wc.Length; i++) if (wc[i].grounded) n += wc[i].normal;
            if (n.sqrMagnitude < 1e-4f) n = Vector3.up;
            return Mathf.Asin(Mathf.Clamp(Vector3.Dot(car.transform.right, n.normalized), -1f, 1f)) * Mathf.Rad2Deg;
        }

        // ROUND 2: PITCH STAYS AS IT WAS (the owner likes the dive and squat):
        // the old 1.2 deg/g lean through its old filters, read every frame
        // exactly as before, whatever the roll does.
        float oldLongG, oldPrevFwd; bool oldHave;
        void OldPitch(float dt, float fwdV, bool grounded)
        {
            float aDt = Mathf.Max(dt, Time.fixedDeltaTime);
            float raw = oldHave ? (fwdV - oldPrevFwd) / aDt / 9.81f : 0f;
            if (oldHave && Mathf.Abs(raw) > DiscontinuityG) raw = oldLongG;
            oldPrevFwd = fwdV; oldHave = true;
            oldLongG = Mathf.Lerp(oldLongG, raw, 1f - Mathf.Exp(-dt / LongGTau));
            float want = grounded ? PitchDegFor(oldLongG) : 0f;
            float next = Mathf.Lerp(pitch, want, 1f - Mathf.Exp(-dt / PitchTau));
            pitch = Mathf.MoveTowards(pitch, next, PitchRateDegPerSec * dt);
            pitchV = 0f;
        }
        float prevForward;
        Vector3 prevVel;
        bool havePrev;

        void Awake()
        {
            if (car == null) car = GetComponent<CarController>();
            if (body == null) body = GetComponent<CarBody>();
            if (bodyRoot == null && body != null) bodyRoot = body.bodyRoot;
        }

        void LateUpdate() => Pose(Time.deltaTime);

        /// <summary>Back to the plain seat while paused (a replay drives the
        /// lean itself and must not inherit a frame's ride-up).</summary>
        void OnDisable()
        {
            if (bodyRoot != null && body != null && body.Def != null && CarController.BumpStopsEnabled)
                bodyRoot.localPosition = body.SeatPosition;
        }

        /// <summary>One frame of the shell's pose: the lean, then the seat on
        /// its tyres. Public so a harness stepping the physics by hand can
        /// pose the shell the way a frame would.</summary>
        public void Pose(float dt)
        {
            if (bodyRoot == null || car == null || car.Body == null) return;
            if (dt <= 0f) return;

            // AN ACCELEROMETER, not a kinematic estimate.
            //
            // This was v * yawRate, the centripetal acceleration of a car
            // following its nose. That is right in a steady grip corner and
            // badly wrong in a slide, where the yaw rate is decoupled from the
            // path: 25 m/s at 1.5 rad/s reports 3.8 g while the tyres are
            // making 1.3, so the lean pinned to its clamp and STAYED there for
            // the whole slide. And because yaw rate is mostly what steering
            // produces, that made it a steering-driven lean — the classic
            // arcade tell, and half of "the car roll is too aggressive".
            //
            // Differencing the velocity cannot report more than the tyres
            // actually delivered. Same sign as before in a steady turn, so the
            // shell still leans the way it always did; only the magnitude in a
            // slide changes, and only downward.
            Vector3 vel = car.Body.linearVelocity;
            float fwdV = Vector3.Dot(vel, transform.forward);

            // DIVIDED BY THE INTERVAL THE VELOCITY ACTUALLY CHANGED OVER, not
            // by the render frame. A Rigidbody's velocity only moves on a
            // physics step, so on a display faster than 60 Hz the difference
            // spans at most one step of fixedDeltaTime however short the frame
            // was — dividing by the frame instead reports an ordinary 1.3 g
            // corner as 5 g at 240 Hz, which the discontinuity test below would
            // then throw away as a collision. Slower than 60 Hz the frame IS
            // the interval and dt is right. Max of the two is correct in both.
            float aDt = Mathf.Max(dt, Time.fixedDeltaTime);
            // FEEL-1220: ...but a frame with NO physics step reads a difference
            // of zero, and the filter averaged those in: at 120 fps over 60 Hz
            // physics every g read HALF (measured 12-20: the lean sat at half
            // its gradient in a steady bend). NEW reads only on frames that
            // stepped, over the time the physics actually advanced, and holds
            // the last reading between them.
            if (Weight && Pc136) OldPitch(dt, fwdV, car.anyWheelGrounded);
            if (Weight && Application.isPlaying)
            {
                double ft = Time.fixedTimeAsDouble;
                if (havePrev && ft == lastFixedTime) { SprungBody(dt, car.anyWheelGrounded, 0f, 0f); PoseShell(); return; }
                float stepT = (float)(ft - lastFixedTime);
                lastFixedTime = ft;
                if (stepT > 0f && stepT < 0.25f) aDt = stepT;
                else havePrev = false;
            }
            Vector3 accel = havePrev ? (vel - prevVel) / aDt : Vector3.zero;
            prevVel = vel;
            float rawLatG = Vector3.Dot(accel, transform.right) / 9.81f;
            // A DIFFERENCE OF VELOCITIES IS ALSO A TELEPORT DETECTOR, and this
            // is the price of reading a real accelerometer. ResetTo and
            // DriveSession.Respawn zero the body's velocity in one step, and a
            // wall does something close to it: the difference then reports tens
            // of g, which the clamp turns into a full-lean lurch held for the
            // length of the filter. No tyre makes more than about two g, so
            // anything past DiscontinuityG did not come from the road and the
            // sample is dropped rather than smoothed — a lean that is not there
            // beats a lean that is wrong. The longitudinal channel gets the
            // same treatment; it always had this exposure through prevForward
            // and simply never had the check.
            float rawLongG = havePrev ? (fwdV - prevForward) / aDt / 9.81f : 0f;
            // FEEL-1220: a jolt while the car is touching something is a HIT,
            // not a teleport: its velocity change kicks the sprung body below.
            float hitLatDv = 0f, hitLongDv = 0f;
            if (Weight && hitPending && havePrev)
            {
                if (Mathf.Abs(rawLatG) > DiscontinuityG) hitLatDv = Mathf.Clamp(rawLatG * 9.81f * aDt, -HitDvMax, HitDvMax);
                if (Mathf.Abs(rawLongG) > DiscontinuityG) hitLongDv = Mathf.Clamp(rawLongG * 9.81f * aDt, -HitDvMax, HitDvMax);
            }
            hitPending = false;
            if (havePrev && Mathf.Abs(rawLatG) > DiscontinuityG) rawLatG = latG;
            if (havePrev && Mathf.Abs(rawLongG) > DiscontinuityG) rawLongG = longG;
            prevForward = fwdV;
            havePrev = true;
            float gDt = Weight && Application.isPlaying ? aDt : dt;
            latG = Mathf.Lerp(latG, rawLatG, 1f - Mathf.Exp(-gDt / (Weight ? WeightGTau : LatGTau)));
            longG = Mathf.Lerp(longG, rawLongG, 1f - Mathf.Exp(-gDt / (Weight ? WeightGTau : LongGTau)));

            // Airborne there is nothing to lean against; let it settle flat.
            bool grounded = car.anyWheelGrounded;
            if (Weight)
            {
                SprungBody(dt, grounded, hitLatDv, hitLongDv);
            }
            else
            {
                float wantRoll = grounded ? RollDegFor(latG) : 0f;
                float wantPitch = grounded ? PitchDegFor(longG) : 0f;
                // Settle onto the target, then bound the rate — the slew alone is a
                // ramp that hits the cap and stops.
                float nextRoll = Mathf.Lerp(roll, wantRoll, 1f - Mathf.Exp(-dt / RollTau));
                float nextPitch = Mathf.Lerp(pitch, wantPitch, 1f - Mathf.Exp(-dt / PitchTau));
                roll = Mathf.MoveTowards(roll, nextRoll, RollRateDegPerSec * dt);
                pitch = Mathf.MoveTowards(pitch, nextPitch, PitchRateDegPerSec * dt);
                rollV = pitchV = 0f;
            }
            PoseShell();
        }

        void PoseShell()
        {
            // Lean in CAR space, then the model's own yaw underneath it, so the
            // shell rolls about the car's nose-to-tail line whichever way the
            // pack happened to export it facing.
            var def = body != null ? body.Def : null;
            float modelYaw = def != null ? def.bodyYaw : 0f;
            var lean = Quaternion.Euler(pitch, 0f, roll);
            var yaw = Quaternion.Euler(0f, modelYaw, 0f);
            if (!Seat(lean, yaw, pitch, roll)) bodyRoot.localRotation = lean * yaw;
        }

        // ---- THE SHELL RIDES ON ITS TYRES (owner, 2026-10-19) ---------------
        // "Tires clipping up through fenders and hood ... This should never
        // happen." The shells leave a tyre 2-4 cm under its arch and ordinary
        // hard driving uses 4-7 cm of travel, so the physics' hard stop sits
        // beyond normal driving (CarController.BumperTravel) and the car
        // drives exactly as it did. What that leaves is the PICTURE: a loaded
        // corner, a landing, a lowered car at rest - the tyre reaches its arch
        // before the stop. Then the shell, which is render-only here anyway,
        // rides up on it: lifted and tilted just enough that every arch stays
        // over its own tyre, as if the tyre pushed it. The wheels stay on the
        // road where the physics put them; the body visibly rolls and dives a
        // little less at the corner that is full. Anything past
        // SeatRideMax (a kerb stepping a wheel up 15 cm in one tick) is held
        // by keeping the drawn hub under its arch instead.

        /// <summary>FEEL-1220: how far the seat may lift the shell to keep a
        /// cornering roll before it tilts the shell back instead (m).</summary>
        const float SeatLiftForRoll = 0.025f;

        /// <summary>The lift every arch needs with the roll slope scaled by s.</summary>
        float NeedLift(float s, float bx, float bz, float cx, float cz)
        {
            float a = 0f;
            for (int i = 0; i < 4; i++)
                if (seatHas[i]) a = Mathf.Max(a, seatNeed[i] - s * bx * (seatArm[i].x - cx) - bz * (seatArm[i].z - cz));
            return a;
        }

        /// <summary>Paint-to-tyre gap the seat keeps (m).</summary>
        const float SeatMargin = 0.002f;
        /// <summary>The most the seat lifts any corner of the shell (m).</summary>
        const float SeatRideMax = 0.12f;

        readonly Vector3[] seatArm = new Vector3[4];
        readonly float[] seatNeed = new float[4], seatArch = new float[4], seatLean = new float[4];
        readonly float[] seatR = new float[4], seatHalfW = new float[4];
        readonly bool[] seatHas = new bool[4];

        /// <summary>Pose the shell (lean, then the seat) and hold each drawn hub
        /// under its arch. False when the stops are off or the shell has no
        /// measured arches: the plain lean, exactly as before.</summary>
        bool Seat(Quaternion lean, Quaternion yaw, float leanPitchDeg, float leanRollDeg)
        {
            if (!CarController.BumpStopsEnabled || body == null || body.Def == null || car.wheelHubs == null) return false;
            Vector3 pivot = body.SeatPosition;
            int n = 0;
            float cx = 0f, cy = 0f, cz = 0f;
            for (int i = 0; i < 4; i++)
            {
                seatHas[i] = false;
                if (i >= car.wheelHubs.Length || car.wheelHubs[i] == null) continue;
                float h = car.HubMax(i);
                if (float.IsPositiveInfinity(h)) continue;
                Vector3 hub = car.wheelHubs[i].localPosition;
                seatArm[i] = new Vector3(hub.x, h - pivot.y, hub.z - pivot.z);
                seatArch[i] = h;
                seatR[i] = car.WheelRadiusOf(i);
                seatHalfW[i] = body.TyreHalfWidth(i);
                seatHas[i] = true;
                cx += seatArm[i].x; cy += seatArm[i].y; cz += seatArm[i].z;
                n++;
            }
            if (n == 0) return false;
            cx /= n; cy /= n; cz /= n;

            // EVERY turn of the shell - the lean and the seat - pivots about the
            // arches' own centroid at hub height, not the body's origin down at
            // the sills. Turned about the sills, 2.5 deg slid each arch's
            // near-vertical front and back walls 1.3 cm along the car, into
            // tyres that stand 5-10 mm off them; and the lean's 1.2 deg of dive
            // put the S13's straight front tyre 8-12 mm through its lip under
            // braking.
            Vector3 q = pivot + new Vector3(cx, cy, cz);
            for (int i = 0; i < 4; i++)
                if (seatHas[i]) seatLean[i] = (q + lean * (pivot + seatArm[i] - q)).y - (pivot.y + seatArm[i].y);

            // Two passes: what is still left of a tilt (the arch's own floor
            // tips across the tyre's length and width as the shell turns, which
            // a lift measured over the hub cannot see) is allowed for at the
            // tilt the first pass chose.
            float lift = 0f, sinRoll = 0f, sinPitch = 0f, tiltP = 0f, tiltR = 0f;
            for (int pass = 0; pass < 2; pass++)
            {
                tiltP = Mathf.Abs(Mathf.Sin((leanPitchDeg + Mathf.Asin(sinPitch) * Mathf.Rad2Deg) * Mathf.Deg2Rad));
                tiltR = Mathf.Abs(Mathf.Sin((leanRollDeg + Mathf.Asin(sinRoll) * Mathf.Rad2Deg) * Mathf.Deg2Rad));
                float worst = 0f;
                for (int i = 0; i < 4; i++)
                {
                    if (!seatHas[i]) continue;
                    float allow = seatR[i] * tiltP + seatHalfW[i] * tiltR;
                    seatNeed[i] = car.PhysicsHubY(i) - (seatArch[i] + seatLean[i] - SeatMargin - allow);
                    if (seatNeed[i] > worst) worst = seatNeed[i];
                }
                // Nothing to lift - or, on the second pass, the first pass's seat
                // already clears it at the tilt it actually makes: keep it.
                if (worst <= 0f) break;
                // A plane of lifts over the four arches: least squares through
                // the tyres that need lifting, then raised until every arch -
                // including the ones with room to spare - clears its tyre.
                float mean = 0f;
                for (int i = 0; i < 4; i++)
                    if (seatHas[i]) mean += Mathf.Max(0f, seatNeed[i]);
                mean /= n;
                float sxx = 0f, szz = 0f, sxd = 0f, szd = 0f;
                for (int i = 0; i < 4; i++)
                {
                    if (!seatHas[i]) continue;
                    float dx = seatArm[i].x - cx, dz = seatArm[i].z - cz, d = Mathf.Max(0f, seatNeed[i]);
                    sxx += dx * dx; szz += dz * dz; sxd += dx * d; szd += dz * d;
                }
                float bx = sxx > 1e-6f ? sxd / sxx : 0f, bz = szz > 1e-6f ? szd / szz : 0f;
                // FEEL-1220: with the body's weight on, a tyre that reaches its
                // arch in a corner LIFTS the shell (up to SeatLiftForRoll) before
                // the seat tilts it back level - the counter-tilt took the roll
                // straight back out. Only past that lift does it tilt, as little
                // as keeps the lift there (measured 12-20: a pure lift was 5 cm
                // on the Taurus at 0.8 g; the shells' arches are tighter than a
                // real car's). Side to side the shells are symmetric, so at rest
                // bx is ~0 and nothing about a parked car changes.
                if (Weight)
                {
                    // ROUND 2: the lift may go as far as the seat's own limit
                    // (SeatRideMax): the body rises off its unloaded side as it
                    // rolls, the loaded arch kept just clear of its tyre.
                    float lo = 0f, hi = 1f;
                    if (NeedLift(0f, bx, bz, cx, cz) > SeatRideMax)
                        for (int it = 0; it < 10; it++)
                        {
                            float mid = 0.5f * (lo + hi);
                            if (NeedLift(mid, bx, bz, cx, cz) > SeatRideMax) lo = mid; else hi = mid;
                        }
                    else hi = 0f;
                    bx *= hi;
                }
                float a = mean, top = 0f;
                for (int i = 0; i < 4; i++)
                    if (seatHas[i])
                        a = Mathf.Max(a, seatNeed[i] - bx * (seatArm[i].x - cx) - bz * (seatArm[i].z - cz));
                for (int i = 0; i < 4; i++)
                    if (seatHas[i]) top = Mathf.Max(top, a + bx * (seatArm[i].x - cx) + bz * (seatArm[i].z - cz));
                if (top > SeatRideMax) { float k = SeatRideMax / top; a *= k; bx *= k; bz *= k; }
                // lift = a + (x - cx) sin(roll) - (z - cz) sin(pitch), about the centroid.
                lift = a;
                sinRoll = Mathf.Clamp(bx, -0.5f, 0.5f);
                sinPitch = Mathf.Clamp(-bz, -0.5f, 0.5f);
            }
            var turn = Quaternion.Euler(Mathf.Asin(sinPitch) * Mathf.Rad2Deg, 0f, Mathf.Asin(sinRoll) * Mathf.Rad2Deg) * lean;
            bodyRoot.localPosition = q + turn * (pivot - q) + Vector3.up * lift;
            bodyRoot.localRotation = turn * yaw;

            // Each drawn hub under its own arch, as the shell now stands.
            float held = 0f;
            for (int i = 0; i < 4; i++)
            {
                if (!seatHas[i]) continue;
                Vector3 arch = q + turn * (pivot + seatArm[i] - q) + Vector3.up * lift;
                float allow = seatR[i] * tiltP + seatHalfW[i] * tiltR;
                float limit = seatArch[i] + (arch.y - (pivot.y + seatArm[i].y)) - SeatMargin - allow;
                var t = car.wheelHubs[i];
                Vector3 lp = t.localPosition;
                lp.y = Mathf.Min(car.PhysicsHubY(i), limit);
                held = Mathf.Max(held, car.PhysicsHubY(i) - lp.y);
                t.localPosition = lp;
            }
            HubHeldM = held;
            SeatLiftM = lift;
            return true;
        }
    }
}
