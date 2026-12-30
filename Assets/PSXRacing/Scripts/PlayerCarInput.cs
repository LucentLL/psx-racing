using UnityEngine;
using UnityEngine.InputSystem;

namespace PSXRacing
{
    /// <summary>
    /// Feeds keyboard/gamepad/touch input into a CarController using the Input
    /// System. WASD/arrows drive, Space handbrake, Q/E manual shift (enables
    /// manual mode), M back to automatic, R respawn, C camera toggle.
    ///
    /// Analog sources (the steering wheel, gamepad sticks and triggers, the
    /// pedals) are passed through RAW. CarController already rate-limits the
    /// road wheels at 220 deg/s, so smoothing here as well puts two filters in
    /// series — and the resulting lag is what makes a car impossible to place
    /// and easy to overcorrect. Only the binary keyboard axis gets a ramp,
    /// because it has no travel of its own.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class PlayerCarInput : MonoBehaviour
    {
        /// <summary>Steer units per second the wheel unwinds toward centre once
        /// released (RG2's STEER_RELEASE_RATE). Attack and direction changes are
        /// instant; only the return is rate-limited, which is what a real
        /// caster does — and a one-frame snap to zero was an unwind rate an
        /// order of magnitude past anything physical.
        ///
        /// A field rather than a const since the advanced-tuning screen sells it
        /// as SELF-CENTRING: nothing in this model produces a self-aligning
        /// torque, so the input-side unwind rate is the honest home for "caster
        /// feel". A slider captioned in degrees of caster that secretly drove
        /// this would be a fake unit; this one is real.</summary>
        public float steerReleaseRate = DefaultSteerReleaseRate;
        public const float DefaultSteerReleaseRate = 3.0f;

        /// <summary>
        /// The release rate is SPEED-SCALED, which is the part of caster the
        /// flat 3.0 never had. A real self-aligning torque grows with the
        /// lateral force the tyre is making, and at a given lock that grows
        /// with speed — so a wheel let go in a parking lot drifts back, and
        /// one let go at 150 km/h snaps back. NFS Underground and MW05 are
        /// built on that visible return. The multiplier runs 0.5x at rest to
        /// 1.5x at <see cref="ReleaseRateFullMps"/> (40 m/s, 144 km/h) and
        /// holds there: 1.5 units/s (0.67 s from full lock) parking, the old
        /// 3.0 at 20 m/s, 4.5 (0.22 s) on a fast straight.
        ///
        /// Never the slower of the two filters in series: CarController's own
        /// actuator unwinds at 260 deg/s over a lock of 34 deg at rest (7.6
        /// units/s) and 18 deg at 40 m/s (14 units/s), so the release here is
        /// what the player sees at every speed, and it can never be the thing
        /// that makes the car feel late. Asserted by the self-test.
        /// </summary>
        public const float ReleaseRateLowMul = 0.5f;
        public const float ReleaseRateHighMul = 1.5f;
        public const float ReleaseRateFullMps = 40f;

        /// <summary>Steer units per second the wheel unwinds at a road speed.</summary>
        public static float ReleaseRateAt(float speedMps, float baseRate) =>
            baseRate * Mathf.Lerp(ReleaseRateLowMul, ReleaseRateHighMul,
                                  Mathf.Clamp01(Mathf.Abs(speedMps) / ReleaseRateFullMps));

        CarController car;
        float steerAxis;
        public bool inputEnabled = true;

        /// <summary>
        /// A steer CONTROL position for the play checks, read exactly where a
        /// pad stick or a held touch wheel is (null = none). It lets a check
        /// drive the real input path - through STEERING SENSITIVITY
        /// (<see cref="SteerPrefs"/>) to the car - without a device.
        /// </summary>
        public static float? ScriptedSteer;

        /// <summary>The live tank, when the scene has one. Optional: a race
        /// scene built before fuel existed simply has no tank and the throttle
        /// is never cut.</summary>
        FuelTank tank;

        /// <summary>The coolant model, on the same terms as the tank: optional,
        /// and the only thing this reads off it is whether the engine is still
        /// alive.</summary>
        EngineTemp temp;

        void Awake()
        {
            car = GetComponent<CarController>();
            tank = GetComponent<FuelTank>();
            temp = GetComponent<EngineTemp>();
        }

        /// <summary>The player's car input that is live now (the rumble and
        /// the force feedback follow it), or null.</summary>
        public static PlayerCarInput Active { get; private set; }
        public CarController Car => car;

        void OnEnable() { Active = this; }

        void OnDisable()
        {
            if (Active == this) Active = null;
            if (car != null) { car.ClearWheelSteer(); car.Converter = false; }
        }

        void Start()
        {
            var touch = TouchControls.Instance;
            if (touch != null) touch.BindShift(ShiftBy);
        }

        /// <summary>Right-stick shifting thresholds (see Update).</summary>
        public const float StickShiftFire = 0.7f, StickShiftRearm = 0.3f;
        bool stickShiftArmed = true;

        void ShiftBy(int dir)
        {
            if (!inputEnabled && !car.OnMark) return;
            car.manualMode = true;
            car.ShiftTo(car.currentGear + dir);
        }

        void Update()
        {
            // The pause menu runs at timeScale 0, but Update still ticks — so
            // without this the press that confirms a menu item is also read as a
            // driving input, and B/Circle closing the menu doubles as a stab of
            // handbrake on the frame the race resumes.
            if (PauseMenu.IsOpen) return;
            // And not while the window is unfocused and being held. The click
            // that gives the page its focus back is a click the game can see,
            // and reading it as a driving input would mean the first thing a
            // returning player does is stab a control they did not press.
            if (FocusGuard.Frozen) return;

            var kb = Keyboard.current;
            var pad = Gamepad.current;

            float kbSteer = 0f, throttle = 0f, brake = 0f;
            bool handbrake = false;
            float? analogSteer = null;

            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) kbSteer -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) kbSteer += 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle = 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) brake = 1f;
                handbrake = kb.spaceKey.isPressed;

                if (kb.eKey.wasPressedThisFrame) ShiftBy(1);
                if (kb.qKey.wasPressedThisFrame) ShiftBy(-1);
                if (kb.mKey.wasPressedThisFrame) car.manualMode = false;
                // Only while the player HAS the car. inputEnabled is false on
                // the grid and — the case that got reported — while the driver
                // is standing on the pavement: the walk-in scenes read this
                // same key as their second verb, so one press of X beside a
                // parked car was also a respawn order, and the car teleported
                // away from the person walking up to it.
                //
                // And not on the results screen, where R is CONTINUE. The flag
                // no longer takes the car away, so for the first time this key
                // is live at the same moment RaceManager is watching it for the
                // way home — and a press that both teleports the car and loads
                // the next scene is the Y/Triangle bug below, again. Being
                // stuck past the flag costs nothing anyway: the result is
                // already banked and RESET CAR is still in the pause menu.
                // And a car that is out is not set back: the way home comes up (CarOut).
                if (kb.rKey.wasPressedThisFrame && inputEnabled && !DriveSession.ResultsUp && !CarOut.Ask(car) &&
                    CareerDrive.ResetAllowed)
                    DriveSession.Respawn(car, "his key, R");
            }

            if (pad != null)
            {
                float padSteer = pad.leftStick.x.ReadValue();
                if (Mathf.Abs(padSteer) > 0.12f)
                {
                    // Mild expo: a stick has the same travel for a motorway
                    // correction and a hairpin, so the centre wants finer
                    // resolution than the edges.
                    analogSteer = Mathf.Sign(padSteer) * Mathf.Pow(Mathf.Abs(padSteer), 1.3f);
                }
                throttle = Mathf.Max(throttle, pad.rightTrigger.ReadValue());
                brake = Mathf.Max(brake, pad.leftTrigger.ReadValue());
                handbrake |= pad.buttonEast.isPressed;
                if (pad.rightShoulder.wasPressedThisFrame) ShiftBy(1);
                if (pad.leftShoulder.wasPressedThisFrame) ShiftBy(-1);
                // The right stick's Y shifts too (owner, 2026-10-14: "up/down
                // should be shifting gears"; its X is the cockpit look-over).
                // A stick is not a button: edge-triggered past StickShiftFire,
                // and armed again only once it is back under StickShiftRearm,
                // so a held stick is one shift and a stick resting off-centre
                // or drifting across the line never chatters.
                float ry = pad.rightStick.y.ReadValue();
                if (stickShiftArmed)
                {
                    if (ry > StickShiftFire) { stickShiftArmed = false; ShiftBy(1); }
                    else if (ry < -StickShiftFire) { stickShiftArmed = false; ShiftBy(-1); }
                }
                else if (Mathf.Abs(ry) < StickShiftRearm) stickShiftArmed = true;
                // X/Square as well as Back/Share. Recovering a beached car is
                // the control a player reaches for in a hurry, and Back is a
                // button most people have never pressed on purpose — it is not
                // somewhere to hide the only way out of a wall.
                //
                // NOT Y/Triangle, which is what this used to be. ChaseCamera
                // cycles the view on that same button, so on a pad the two
                // fired together: every attempt to change camera mid-race also
                // teleported the car back to the racing line and stopped it
                // dead. Two features, one button, and the destructive one wins
                // — reported as changing view respawning the car.
                // Same inputEnabled gate as R above, and it matters MORE here:
                // pad-west is the on-foot interactors' second verb, so without
                // it every X press beside a parked car respawned the car.
                //
                // And X yields entirely while a door handle is on offer — the
                // town reads the SAME press as GET OUT, script order decides
                // which component sees it first, and the losing order was a
                // player stepping out of a car already teleporting back to the
                // racing line.
                //
                // And it yields to the results screen for the same reason R
                // does: pad X is REPLAY there, and the replay takes every car
                // kinematic — a respawn firing on that same press would
                // teleport the car out from under the recording it is about to
                // play back.
                if ((pad.selectButton.wasPressedThisFrame ||
                     (pad.buttonWest.wasPressedThisFrame && !OnFoot.ForecourtMode.OfferGetOut))
                    && inputEnabled && !DriveSession.ResultsUp && !CarOut.Ask(car) &&
                    CareerDrive.ResetAllowed)
                    DriveSession.Respawn(car, "his key, on the pad");
            }

            // carparts: O / D-pad down / wheel OPEN / touch OPEN (CarPartsDrive)
            CarPartsDrive.Tick(this, car, inputEnabled && !DriveSession.ResultsUp);

            // On-screen controls (phones, tablets, touch laptops). The wheel wins
            // over the gamepad only while it is actually being held.
            var touch = TouchControls.Instance;
            if (touch != null && touch.Visible)
            {
                if (touch.SteerAxis.HasValue) analogSteer = touch.SteerAxis.Value;
                throttle = Mathf.Max(throttle, touch.Throttle);
                brake = Mathf.Max(brake, touch.Brake);
                handbrake |= touch.Handbrake;
                // No touch RESET any more — it was a permanent button for a
                // once-a-race action, and it is a pause-menu row. A beached
                // phone player is not stranded: StuckRecovery auto-resets on its
                // own timer, and RESET CAR (UNSTICK) is one tap behind MENU.
            }

            // A STEERING WHEEL and its pedals (WHEEL SETUP, CONTROLS tab). The
            // pedals and buttons add to the others like a pad's do; the
            // steering is an ANGLE and goes its own way below.
            float? wheelDeg = null;
            if (WheelInput.Active)
            {
                throttle = Mathf.Max(throttle, WheelInput.Throttle);
                brake = Mathf.Max(brake, WheelInput.Brake);
                handbrake |= WheelInput.Handbrake;
                if (WheelInput.ShiftUpPressed) ShiftBy(1);
                if (WheelInput.ShiftDownPressed) ShiftBy(-1);
                // Same gates as R and pad X above.
                if (WheelInput.ResetPressed && inputEnabled && !DriveSession.ResultsUp && !CarOut.Ask(car) &&
                    CareerDrive.ResetAllowed)
                    DriveSession.Respawn(car, "his key, on the wheel");
                wheelDeg = WheelInput.RoadDegrees(car);
            }

            // THE GAME HAS THE CONTROLS: coast to a stop, then PARK.
            //
            // It used to hold 30% of pedal and no lever, which is a car being
            // slowed rather than a car being left — and 30% of pedal settles at
            // 11 cm/s on a gradient, so anything that took the controls away
            // for longer than a moment gave the car back somewhere else. That
            // is every walk-in venue, the drive-thru, the city hand-off and the
            // whole time the player is on foot: get out on your own drive,
            // walk into the house, come back and the car is at the kerb.
            //
            // The lever only goes on once the car has actually STOPPED. This
            // also runs at the end of a race, where the car is handed back at
            // whatever it crossed the line at, and a handbrake applied at
            // 200 km/h is a rear lock and a spin — CarController reads a
            // handbrake edge above DriveGateSpeed as a drift request. Below
            // 1 m/s there is no edge worth having and no drift to enter.
            // (On its mark on the grid the car is held by CarController.Launch: the pedals stay the driver's.)
            if (!inputEnabled && !car.OnMark)
            {
                kbSteer = 0f; analogSteer = null; throttle = 0f; brake = 0.3f;
                handbrake = Mathf.Abs(car.forwardSpeed) < 1f;
                wheelDeg = null;
                // LEFT IN REVERSE (owner 2026-11-11: got out at a meet, the
                // car drove itself out of its bay backwards). In R the pedals
                // swap - CarController.TireForces reads brakeInput as the
                // ACCELERATOR - so the 0.3 of "brake" above was 30% reverse
                // throttle, the parking hold stood aside for it (it yields to
                // any accelPedal) and the handbrake held only the rear axle of
                // a front-driven car. While it is still rolling the 0.3 goes on
                // the pedal that brakes in R; once stopped the box goes back to
                // first, where the hold and the lever do their job and the
                // player gets in to a car that drives forward.
                if (CarController.LeftCarRules && car.currentGear == -1)
                {
                    if (Mathf.Abs(car.forwardSpeed) < 1f) car.currentGear = 1;
                    else { throttle = brake; brake = 0f; }
                }
            }

            // Three things take the throttle off the player, and all of them
            // are the CAR rather than the game: an empty tank, an engine that
            // has let go, and a nozzle in the filler neck.
            //
            // A seizure is the one of the three that does not come back. The
            // steering and the brakes are deliberately left alone — the car
            // still has to be got off the road, and taking those away as well
            // would be the game parking it for the player at whatever speed the
            // engine happened to die at.
            //
            // Fuelling parks the car on the HANDBRAKE rather than on the brake
            // pedal. A held brake pedal is what StuckRecovery reads as a driver
            // trying to dig themselves out, so a player standing at a pump for
            // six seconds would be warned they were stuck and then teleported
            // back to the racing line with the nozzle still in the car.
            if (tank != null && tank.Starved) throttle = 0f;
            if (temp != null && temp.Seized) throttle = 0f;
            if (DamageRules.Wrecked(car)) throttle = 0f;   // R1a part 2: the car cannot go on
            if (GasPump.Fuelling) { throttle = 0f; handbrake = true; }
            car.Converter = inputEnabled && !(tank != null && tank.Starved) && !(temp != null && temp.Seized) && !DamageRules.Wrecked(car) && !GasPump.Fuelling;   // (an engine that runs, a driver in it)

            if (ScriptedSteer.HasValue) { analogSteer = ScriptedSteer.Value; wheelDeg = null; }

            // The wheel steers unless the keys, a stick or the touch wheel are
            // being used THIS frame: a wheel at rest reads dead centre, and
            // must not hold the car straight against a player on the arrows.
            if (wheelDeg.HasValue && !analogSteer.HasValue && kbSteer == 0f)
            {
                float lowLock = Mathf.Max(1f, car.maxSteerLowSpeedDeg);
                if (WheelConfig.Data.speedLock)
                {
                    // SPEED LOCK on: the wheel as a full-travel analog control,
                    // through the car's own speed-sensitive lock (the assist
                    // the pad and the keys get) - and still no expo, no unwind
                    // and no STEERING SENSITIVITY.
                    steerAxis = Mathf.Clamp(wheelDeg.Value / lowLock, -1f, 1f);
                    car.ClearWheelSteer();
                }
                else
                {
                    car.SetWheelSteer(wheelDeg.Value);
                    steerAxis = Mathf.Clamp(wheelDeg.Value / Mathf.Max(1f, car.CurrentMaxSteerDeg), -1f, 1f);
                }
                car.steerInput = steerAxis;
                car.throttleInput = throttle;
                car.brakeInput = brake;
                car.handbrakeInput = handbrake;
                if (touch != null && touch.Visible)
                    touch.ReflectState(steerAxis, throttle, brake, car.currentGear);
                return;
            }
            car.ClearWheelSteer();

            if (analogSteer.HasValue)
            {
                // Raw. The control has travel; the car has an actuator rate.
                steerAxis = Mathf.Clamp(analogSteer.Value, -1f, 1f);
            }
            else
            {
                // The keyboard, a released touch wheel (its Axis goes null the
                // moment the finger lifts) and a pad stick inside its
                // deadband all arrive here: every analog source self-centres
                // through the same speed-scaled unwind, and the touch wheel's
                // rim is driven from the result below, so what the player
                // sees the wheel do IS what the car is doing.
                steerAxis = SlewRelease(steerAxis, kbSteer, Time.deltaTime);
            }

            // STEERING SENSITIVITY (the settings menu's GAMEPLAY page): the
            // last thing between the control and the car, for every source
            // alike, and nothing in the car changes - see SteerPrefs. The
            // unwind above keeps working on the CONTROL's position, and the
            // touch wheel's rim below still shows the control, so the setting
            // never moves the rim out from under a thumb.
            car.steerInput = SteerPrefs.Apply(steerAxis);
            car.throttleInput = throttle;
            car.brakeInput = brake;
            car.handbrakeInput = handbrake;

            // Let the on-screen controls show what the car is actually doing, so
            // they are not dead props for keyboard and gamepad players.
            if (touch != null && touch.Visible)
                touch.ReflectState(steerAxis, throttle, brake, car.currentGear);
        }

        /// <summary>
        /// Instant to add lock, instant to change direction, rate-limited only
        /// while unwinding toward centre.
        /// </summary>
        float SlewRelease(float current, float target, float dt)
        {
            bool addingLock = Mathf.Abs(target) >= Mathf.Abs(current);
            bool flipping = target != 0f && current != 0f &&
                            Mathf.Sign(target) != Mathf.Sign(current);
            if (addingLock || flipping) return target;
            float rate = ReleaseRateAt(car != null ? car.forwardSpeed : 0f, steerReleaseRate);
            return Mathf.MoveTowards(current, target, rate * dt);
        }
    }
}
