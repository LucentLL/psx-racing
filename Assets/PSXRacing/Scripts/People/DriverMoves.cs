using UnityEngine;

namespace PSXRacing.People
{
    /// <summary>
    /// WHAT A DRIVER'S BODY DOES IN THE SEAT (owner, 2026-12-31, PC152 slides 1, 2 and 14: "I don't see the character shifting gears or pulling e-brake", "I'd like to
    /// see them use pedals accurately matching inputs ... This includes clutch and heeltoe", "very stiff and low frame rate"). One and the same for who is seen through the
    /// panes from outside (Drivers.cs) and for the player's own body in the cockpit (CockpitBody.cs). Everything comes from the car: the wheel, the gear, the hand
    /// brake, the pedals, and how it is thrown about; a replay gives the same values, so it looks the same there. Places in the cabin's own meters, the driver's middle at x 0.
    /// </summary>
    public sealed class DriverMoves
    {
        readonly CarController car; readonly float seed;
        public DriverMoves(CarController c, int id) { car = c; seed = id * 1.37f; }

        // ---- what the hands and feet are doing, 0..1 ---------------------------------------------------------------------------------------
        /// <summary>The inboard hand is on the knob; on the hand brake's lever, and how far it is pulled; the pedals as they are pressed; the right foot over the brake (1) or the gas (0); rolled over both.</summary>
        public float Knob, Lever, Pull, Clutch, Gas, Brake, Over, Heel;
        public float Wheel { get; private set; }
        public int Shifts { get; private set; }
        /// <summary>TOOLS: knob, lever, clutch, gas, brake, over, heel, held as they are given.</summary>
        public static float[] Held;
        float wheelV, shiftAge = 9f, knobV, leverV, glanceAt, glanceTo, glanceNow, side, ahead; int gear = -99; bool upshift, set; Vector3 lastPos, lastVel, acc;

        /// <summary>He changes gear by hand: the player with the box on manual, and everybody else.</summary>
        bool ByHand { get { var r = RaceManager.Instance; return car.manualMode || r == null || r.playerCar != car; } }

        public void Step(float dt, float wheelWant)
        {
            Move(dt, wheelWant); if (Held != null) { Knob = Held[0]; Lever = Pull = Held[1]; Clutch = Held[2]; Gas = Held[3]; Brake = Held[4]; Over = Held[5]; Heel = Held[6]; }
        }

        void Move(float dt, float wheelWant)
        {
            if (!set || dt <= 0f || dt > 0.5f) { set = true; Wheel = wheelWant; wheelV = 0f; lastPos = car.transform.position; lastVel = Vector3.zero; acc = Vector3.zero; gear = car.currentGear; Read(1f); return; }
            // (the road wheels turn in the physics' steps, fifty a second, and an AI's in its own: the hands follow without a step)
            float w = Wheel; Wheel = Mathf.SmoothDamp(w, wheelWant, ref wheelV, 0.055f, 1080f, dt);
            if (gear != car.currentGear) { bool real = ByHand && car.currentGear >= 0 && gear >= 0 && Mathf.Abs(car.currentGear - gear) < 3; upshift = car.currentGear > gear; gear = car.currentGear; if (real) { shiftAge = 0f; Shifts++; } }
            shiftAge += dt; Read(dt);
            // how the car throws him about, out of where it is (a replay moves it by hand)
            Vector3 pos = car.transform.position, v = (pos - lastPos) / dt; lastPos = pos; if (v.sqrMagnitude > 130f * 130f) v = lastVel; Vector3 a = (v - lastVel) / dt; lastVel = v; if (a.sqrMagnitude > 60f * 60f) a = Vector3.zero;
            acc += (a - acc) * (1f - Mathf.Exp(-dt / 0.13f)); Vector3 g = car.transform.InverseTransformDirection(acc) / 9.81f; float k = 1f - Mathf.Exp(-dt / 0.10f);
            side += (Mathf.Clamp(g.x, -1.2f, 1.2f) - side) * k; ahead += (Mathf.Clamp(g.z, -1.2f, 0.8f) - ahead) * k;
        }

        void Read(float dt)
        {
            float speed = lastVel.magnitude; bool pull = car.handbrakeInput; bool hand = ByHand;
            // the hand: there at once, a moment on the knob, back; the hand brake goes before it
            float knob = hand && !pull && shiftAge < 0.36f ? 1f : 0f; Knob = Mathf.SmoothDamp(Knob, knob, ref knobV, 0.055f, 99f, Mathf.Max(dt, 1e-4f)); Lever = Mathf.SmoothDamp(Lever, pull ? 1f : 0f, ref leverV, 0.06f, 99f, Mathf.Max(dt, 1e-4f)); Pull = Mathf.MoveTowards(Pull, pull && Lever > 0.7f ? 1f : 0f, dt * 7f);
            // the clutch: down at every change by hand, at a pull of the hand brake, and while the car all but stands in gear
            float cl = hand ? Mathf.Max(shiftAge < 0.24f ? 1f : 0f, pull && speed > 2f ? 1f : 0f, car.currentGear != 0 ? 1f - Mathf.Clamp01(speed / 3f) : 0f) : 0f; Clutch = Mathf.MoveTowards(Clutch, cl, dt * (cl > Clutch ? 14f : 5.5f));
            float gas = Mathf.Clamp01(car.throttleInput), br = Mathf.Clamp01(car.brakeInput); bool blip = hand && !upshift && shiftAge < 0.30f && br > 0.08f;
            if (hand && upshift && shiftAge < 0.20f) gas *= 0.15f; if (blip) gas = Mathf.Max(gas, Mathf.Sin(Mathf.PI * Mathf.Clamp01(shiftAge / 0.30f)) * 0.8f);
            // (one foot for two pedals: it goes over to the one that is pressed and stays there; rolled over both for a downshift while braking, or when he holds both)
            if (br > 0.03f && br > gas * 0.5f || blip) Over = Mathf.MoveTowards(Over, 1f, dt * 9f); else if (gas > 0.03f) Over = Mathf.MoveTowards(Over, 0f, dt * 9f);
            Heel = Mathf.MoveTowards(Heel, blip || br > 0.08f && gas > 0.08f ? 1f : 0f, dt * 10f); Brake = Mathf.MoveTowards(Brake, br * Mathf.Clamp01(Over * 2f - 1f), dt * 9f); Gas = Mathf.MoveTowards(Gas, gas * Mathf.Max(Mathf.Clamp01(1f - Over * 2f), Heel), dt * 11f);
        }

        // ---- where things are, from the driver's eye (CockpitArms.ShiftKnob, BrakeLever), and the pedals ----------------------------------
        static Vector3 KnobAt(bool rhd) { var k = CockpitArms.ShiftKnob; return CockpitModel.L.eye + new Vector3(rhd ? -k.x : k.x, k.y, k.z); }
        static Vector3 LeverAt(bool rhd) { var k = CockpitArms.BrakeLever; return CockpitModel.L.eye + new Vector3(rhd ? -k.x : k.x, k.y, k.z); }
        // the pedals hang from up under the dashboard: how far each swings pressed down, in degrees (clutch, brake, gas)
        const float PivotY = 0.45f, PivotZ = 0.80f, FloorY = 0.056f; static readonly float[] Swing = { 13f, 6f, 9f }; const float Leans = 20f;
        /// <summary>Pedal <paramref name="k"/> (0 clutch, 1 brake, 2 gas) pressed by 0..1: its middle and its turn, from the driver's middle and the cabin's floor line.</summary>
        public static void Pedal(int k, float press, out Vector3 at, out Quaternion turn)
        {
            var c = CockpitModel.PedalAt[k]; var top = new Vector3(c.x, PivotY, PivotZ); var r = Quaternion.Euler(-Swing[k] * Mathf.Clamp01(press), 0f, 0f); at = top + r * (c - top); turn = r * Quaternion.Euler(Leans, 0f, 0f);
        }

        /// <summary>The seated body for this moment: <paramref name="look"/> the head to the side, <paramref name="arms"/> false: the arms are somebody else's.</summary>
        public void Pose(PeopleKit.Figure fig, float look, bool rhd, bool arms, Vector3[] p, Quaternion[] q)
        {
            fig.Pose(fig.LoopOf(Drivers.SeatKind), (Drivers.HandDeg - Mathf.Clamp(Wheel, -Drivers.HandDeg, Drivers.HandDeg)) / Drivers.HandStep, p, q); if (fig.bones != Limbs.Count) return;
            Vector3 wl = p[Limbs.HandL], wr = p[Limbs.HandR]; Quaternion ql = q[Limbs.HandL], qr = q[Limbs.HandR]; float now = Time.time + seed, breath = Mathf.Sin(now * 1.7f);
            // the trunk: out of the corner, forward under the brakes; the head stays upright
            float roll = 3.6f * side, pitch = Mathf.Clamp(-3.2f * ahead, -1.2f, 4f), to = rhd ? -1f : 1f, busy = Mathf.Max(Knob, Lever);
            Limbs.Turn(Limbs.Spine, Quaternion.Euler(pitch * 0.4f, 0f, roll * 0.4f), p, q); Limbs.Turn(Limbs.Spine2, Quaternion.Euler(pitch * 0.3f, 0f, roll * 0.3f), p, q);
            Limbs.Turn(Limbs.Chest, Quaternion.Euler(pitch * 0.3f - 0.8f * breath + 2f * busy, to * 5f * busy, roll * 0.3f - to * 2.5f * busy), p, q); Limbs.Turn(Limbs.Neck, Quaternion.Euler(-pitch * 0.7f + 0.7f * breath, 0f, -roll * 0.9f), p, q);
            // the head: into the corner, and now and then a look into the inside mirror
            if (now > glanceAt) { if (glanceTo != 0f) { glanceTo = 0f; glanceAt = now + 4f + Mathf.PerlinNoise(now, seed) * 9f; } else { glanceTo = to * 24f; glanceAt = now + 0.55f; } }
            glanceNow += (glanceTo - glanceNow) * (1f - Mathf.Exp(-11f * Mathf.Min(0.1f, Time.deltaTime))); float yaw = Mathf.Clamp(look + glanceNow * (1f - Mathf.Clamp01(Mathf.Abs(look) / 14f)), -34f, 34f);
            Limbs.Turn(Limbs.Neck, Quaternion.Euler(0f, yaw * 0.45f, 0f), p, q); Limbs.Turn(Limbs.Head, Quaternion.Euler(0f, yaw * 0.55f, 0f), p, q);
            if (arms)
            {
                // both hands stay on the rim while the body moves; the inboard one goes to the knob or the lever
                Vector3 knob = KnobAt(rhd) + new Vector3(0f, 0.02f, (upshift ? -0.03f : 0.03f) * Mathf.Clamp01(shiftAge / 0.12f)), lever = LeverAt(rhd) + new Vector3(0f, 0.01f + 0.055f * Pull, -0.035f * Pull), there = Vector3.Lerp(knob, lever, Lever > Knob ? 1f : Mathf.Clamp01(Lever / Mathf.Max(0.01f, Knob + Lever)));
                Hand(!rhd ? 0f : busy, there, wl, ql, Limbs.ArmL, Limbs.ForeL, Limbs.HandL, -1f, p, q); Hand(rhd ? 0f : busy, there, wr, qr, Limbs.ArmR, Limbs.ForeR, Limbs.HandR, 1f, p, q);
            }
            Feet(fig, p, q);
        }

        /// <summary>A hand between the rim (0) and the console (1): over the way it is lifted, and there it lies on top, palm down.</summary>
        static void Hand(float k, Vector3 there, Vector3 rim, Quaternion turn, int up, int mid, int end, float sg, Vector3[] p, Quaternion[] q)
        {
            if (k < 0.002f) { Limbs.Reach(up, mid, end, rim, turn, Vector3.zero, p, q); return; }
            float s = k * k * (3f - 2f * k); var at = Vector3.Lerp(rim, there + new Vector3(0f, 0.045f, -0.05f), s) + Vector3.up * (0.06f * Mathf.Sin(Mathf.PI * s));
            Limbs.Reach(up, mid, end, at, turn, new Vector3(sg * 0.25f, -0.25f, 0f) * s, p, q); var along = (p[end] - p[mid]).normalized; var flat = Quaternion.AngleAxis(sg * 70f, along) * q[mid]; flat = Quaternion.AngleAxis(24f, Vector3.right) * flat;
            Limbs.Turn(end, Quaternion.Slerp(Quaternion.identity, flat * Quaternion.Inverse(q[end]), s), p, q);
        }

        /// <summary>Both feet: the heel on the floor, the ball on its pedal, wherever that is now. The right one goes over from the gas to the brake and back; rolled over both it
        /// stays on the brake and its outer edge gives the gas a push. The left one rests beside the clutch.</summary>
        public void Feet(PeopleKit.Figure fig, Vector3[] p, Quaternion[] q)
        {
            float over = Over * Over * (3f - 2f * Over), between = Mathf.Sin(Mathf.PI * over); Pedal(1, Brake, out var brake, out _); Pedal(2, Gas, out var gas, out _); Pedal(0, Clutch, out var clutch, out _);
            var r = Vector3.Lerp(gas, brake, over) + new Vector3(0.05f * Heel * over, 0.014f * between, -0.035f * between);
            Sole(fig, Limbs.ThighR, Limbs.ShinR, Limbs.FootR, r, 0.02f * between, Mathf.Lerp(4f, 1f + 10f * Heel, over), -(5f + 9f * Gas) * Heel * over, 0.02f, p, q);
            float go = Mathf.Clamp01(Clutch * 4f), cl = go * go * (3f - 2f * go), step = Mathf.Sin(Mathf.PI * cl);
            var l = Vector3.Lerp(new Vector3(-0.180f, 0.105f, 0.700f), clutch, cl) + new Vector3(0f, 0.02f * step, -0.03f * step); Sole(fig, Limbs.ThighL, Limbs.ShinL, Limbs.FootL, l, 0.03f * cl + 0.02f * step, Mathf.Lerp(-7f, -2f, cl), 0f, -0.02f, p, q);
        }

        /// <summary>A foot with its ball at <paramref name="ball"/> and its heel <paramref name="lift"/> over the floor, turned out by <paramref name="yaw"/>, rolled by <paramref name="roll"/>.</summary>
        static void Sole(PeopleKit.Figure fig, int up, int mid, int end, Vector3 ball, float lift, float yaw, float roll, float knee, Vector3[] p, Quaternion[] q)
        {
            Vector3 ankle = fig.at[end], ahead = fig.at[end + 1] - ankle; float h = Mathf.Clamp(ankle.y, 0.05f, 0.16f); ahead.y = 0f; float d = Mathf.Clamp(ahead.magnitude + 0.045f, 0.10f, 0.26f), own = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg; ball.z -= 0.012f;
            float up0 = Mathf.Asin(Mathf.Clamp((ball.y - FloorY - lift) / (d + 0.05f), -0.2f, 0.7f)) * Mathf.Rad2Deg; var way = Quaternion.Euler(-up0, yaw, roll); Limbs.Reach(up, mid, end, ball - way * new Vector3(0f, -h, d), way * Quaternion.Euler(0f, -own, 0f), new Vector3(knee, 0.25f, 0f), p, q);
        }
    }
}
