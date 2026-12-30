using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PSXRacing
{
    /// <summary>
    /// THE GRID IS LIVE (owner, 2026-12-24: "A standard racing game feature that needs to be added is enabling the
    /// throttle before a race starts, allowing racers to perform burnouts or start at their ideal RPM to get a jump").
    ///
    /// From the moment the grid is on the screen from behind the car the pedals are the driver's, with the car held on its
    /// mark (CarController.Launch.cs). First <see cref="StageSeconds"/> of staging, enough for a burnout, ended at once by
    /// the confirm button; then the same 3-2-1 as ever; at GO the clutch is the driver's too. Nobody can roll over the line
    /// and nothing is a false start. The rivals rev, a few warm their tires, and they leave by their skill
    /// (<see cref="Rival"/>): their revs and their reaction are theirs alone and look at nobody else's place.
    ///
    /// For every start from a standstill. Where the grid has no room to leave in (LaunchRows: a parking deck's roof, most decks' streets)
    /// the pedals live just the same, and at GO everybody leaves alike, as every grid did before (<see cref="Even"/>). Not for a rolling
    /// start, a delivery, free roam, a tape, the title screen or a tool's run (PSX_LAUNCHREVS=1 asks for it there). LAB row "launchrevs"; PSX_LAUNCHREVS=0: the start as PC141 had it.
    /// </summary>
    public static class LaunchGrid
    {
        static string Env(string k) => System.Environment.GetEnvironmentVariable(k);
        /// <summary>LAB row "launchrevs". PSX_LAUNCHREVS=0: the start as PC141 had it.</summary>
        public static bool On = Env("PSX_LAUNCHREVS") == "1" || (OnByDefault && Env("PSX_LAUNCHREVS") != "0");
        /// <summary>The LAB row's default, the one place to turn it. ON since PC143 (12-25): in the real run full gas leaves within 0.02 s of
        /// PC141's start with all six cars, the rivals get away as before and nobody creeps before GO.</summary>
        public const bool OnByDefault = true;
        /// <summary>A tool's own choice for its run; null in the game.</summary>
        public static bool? ForTools;
        public static bool Enabled =>
            ForTools ?? (On && (Env("PSX_LAUNCHREVS") == "1" || !(Application.isBatchMode || PerfTour.Active || DoorTour.Active || ShotLink.Active)));

        /// <summary>The staging before 3-2-1.</summary>
        public const float StageSeconds = 5f;
        /// <summary>The confirm button is not heard for this long: the press that skipped the overview, or closed a menu.</summary>
        const float DeafSeconds = 0.35f;

        static RaceManager race;
        static bool live, even;
        static float stageLeft, deaf;
        static int markTurn;

        /// <summary>This grid stands too close for a jump: revs and burnouts before GO as everywhere, at GO the old start for all
        /// (CarController.GridEven). No green mark, and no word of a best start.</summary>
        public static bool Even => live && even;

        /// <summary>The cars stand on their marks with the pedals alive and the 3 is not up yet.</summary>
        public static bool Staging => live && race != null && stageLeft > 0f;

        // ---- what the race asks ------------------------------------------------------------------------------------

        /// <summary>RaceManager.Update while the countdown stands, once nothing holds it any more. True: staging, do not count
        /// down yet.</summary>
        public static bool Tick(RaceManager rm)
        {
            if (rm == null) return false;
            if (race != rm) Begin(rm);
            if (!live) return false;
            if (!Enabled) { End(); return false; }
            foreach (var car in rm.allCars)
                if (car != null && car.isActiveAndEnabled) car.GridHold();
            Marks(rm);
            if (stageLeft <= 0f) return false;
            float dt = Time.deltaTime;
            if (PauseMenu.IsOpen || dt <= 0f) { deaf = DeafSeconds; return true; }
            stageLeft -= dt;
            if (deaf > 0f) deaf -= dt;
            else if (Confirmed()) stageLeft = 0f;
            return stageLeft > 0f;
        }

        /// <summary>RaceManager, at GO, after the drivers have been given their cars.</summary>
        public static void Go(RaceManager rm)
        {
            if (!live || race != rm) return;
            stageLeft = 0f;
            float now = Time.time;
            foreach (var r in rivals.Values) r.goT = now;
            foreach (var car in rm.allCars) if (car != null) { if (even) car.GridEven(); else car.GridGo(); }
            live = false;
            Tell();
        }

        /// <summary>The race is gone (a restart, the menu), maybe in the middle of its countdown.</summary>
        public static void Drop(RaceManager rm)
        {
            if (!ReferenceEquals(race, rm)) return;
            live = false;
            Tell();
        }

        static void Begin(RaceManager rm)
        {
            race = rm;
            rivals.Clear();
            markTurn = 0;
            var venue = TrackCatalog.At(RaceHandoff.TrackIndex);
            live = LiveStart(venue, rm.RollingStart);
            even = false;
            if (live)
            {
                var grid = new List<(Vector3, Vector3)>();
                foreach (var c in rm.allCars) if (c != null && c.isActiveAndEnabled) grid.Add((c.transform.position, c.transform.forward));
                even = !LaunchRows.Room(grid, out float least) || LaunchRows.OldRows(venue);
                if (even) Debug.Log("[LaunchGrid] everybody leaves alike: " + (least < 99f ? $"{least:0.0} m to the next car ahead" : "alone on this grid"));
            }
            stageLeft = live && !RaceHandoff.TestDrive ? StageSeconds : 0f;
            deaf = DeafSeconds;
            if (live) Debug.Log($"[LaunchGrid] {rm.allCars.Count} cars on their marks, staging {stageLeft:0.0} s");
        }

        /// <summary>Does this start have live pedals? Everything the player is told about them (the banner, the mark on the tach)
        /// hangs on the same answer.</summary>
        public static bool LiveStart(TrackCatalog.TrackDef venue, bool rolling) =>
            Enabled && !rolling && !RaceHandoff.Delivery && !RaceHandoff.TitleScreen && !TapePlayback.Active &&
            NewGameIntro.Instance == null && !NewGameIntro.Pending;

        static void End()
        {
            live = false;
            Tell();
            if (race == null) return;
            foreach (var car in race.allCars) if (car != null && car.Grid == CarController.GridPhase.Held) car.GridRelease();
        }

        static bool Confirmed()
        {
            var kb = Keyboard.current;
            if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) return true;
            var pad = Gamepad.current;
            if (pad != null && pad.buttonSouth.wasPressedThisFrame) return true;
            if (WheelInput.Active && WheelInput.ResetPressed) return true;   // (its other use, back on the road, waits for GO)
            var touch = Touchscreen.current;
            if (touch != null && TouchControls.Showing)
                foreach (var t in touch.touches)
                    if (t.press.wasPressedThisFrame && RoadTap(t.position.ReadValue(), new Vector2(Screen.width, Screen.height))) return true;
            return false;
        }

        /// <summary>A finger on the road: between the wheel (MENU stands over it) and the pedals' columns, whose handbrake and
        /// shifter reach over half the height of a phone; over the dials, under the buttons at the top.</summary>
        public static bool RoadTap(Vector2 at, Vector2 screen)
        {
            float unit = Mathf.Sqrt(Mathf.Max(0f, screen.x / 1280f * (screen.y / 720f)));   // the touch panel's scaler (match 0.5)
            return at.x > (TouchControls.WheelInset + 8f) * unit && at.x < screen.x - (TouchControls.PedalsInset + 8f) * unit &&
                   at.y > 0.4f * screen.y && at.y < screen.y - (TouchControls.ActionTopInset + TouchControls.ActionH + 8f) * unit;
        }

        // ---- the words ---------------------------------------------------------------------------------------------

        static string words;
        static int wordsKey = -1;
        /// <summary>The HUD's line while the field stages, or null.</summary>
        public static string Banner
        {
            get
            {
                if (!Staging) return null;
                // the hands that drive: a finger, a wheel (3: its RESET button is READY; 4: it has none set), a pad, the keys
                int hands = TouchControls.Showing ? 2 : WheelInput.Active ? (WheelConfig.Data.reset.Bound ? 3 : 4) : Gamepad.current != null ? 1 : 0;
                float share = race.playerCar != null ? race.playerCar.frontDriveShare : 0f;
                int layout = share < 0.001f ? 0 : share > 0.999f ? 1 : 2;
                int s = Mathf.CeilToInt(stageLeft), key = s * 1000 + (even ? 100 : 0) + layout * 10 + hands;
                if (key == wordsKey) return words;
                wordsKey = key;
                return words = Words(s, layout, hands, even);
            }
        }

        /// <summary><paramref name="layout"/> 0 rear drive, 1 front drive, 2 all wheels; <paramref name="hands"/> 0 keys, 1 pad,
        /// 2 touch, 3 a wheel with a RESET button, 4 one without. For somebody who has never seen a live grid: what each pedal
        /// does and what it is good for (all wheels cannot burn: a line less). <paramref name="even"/>: a grid where the revs win nothing.</summary>
        public static string Words(int s, int layout, int hands, bool even = false)
        {
            string gas = hands == 1 ? "RT" : "GAS", stop = layout == 0 ? (hands == 1 ? "LT" : "BRAKE") : (hands == 1 ? "B" : "HANDBRAKE");
            return "WARM UP  " + s + "\n" + gas + (even ? ": REV THE ENGINE\n" : ": REV. NEEDLE IN THE GREEN = BEST START\n") +
                   (layout == 2 ? "" : gas + " + " + stop + ": BURNOUT = WARM TIRES\n") +
                   (hands == 2 ? "TAP THE ROAD" : hands == 1 ? "A" : hands == 3 ? "RESET BUTTON" : "ENTER") + ": START THE COUNTDOWN";
        }

        // ---- the mark on the rev counter ---------------------------------------------------------------------------


        /// <summary>One look a frame: the player's car first, then a rival at a time.</summary>
        static void Marks(RaceManager rm)
        {
            var me = rm.playerCar;
            if (me != null) me.GridMarkStep();
            if (rm.allCars.Count > 0)
            {
                var c = rm.allCars[markTurn % rm.allCars.Count];
                if (c != null && c != me && c.isActiveAndEnabled) c.GridMarkStep();
                markTurn++;
            }
            Tell();
        }

        /// <summary>The new dials (GaugeLook) are told; the old ones ask (<see cref="Mark"/>).</summary>
        static void Tell()
        {
            bool on = Mark(out float lo, out float hi);
            GaugeLook.LaunchBand(lo, hi, on);
        }

        /// <summary>The gauges ask once a frame (the old ones here, the new ones are told).</summary>
        public static bool Mark(out float lo, out float hi)
        {
            if (DragRun.Band(out lo, out hi)) return true;   // (staged at the drag strip)
            var me = race != null ? race.playerCar : null;
            bool on = live && !even && me != null && me.OnMark && me.LaunchKnown;
            lo = on ? me.LaunchLo : 0f; hi = on ? me.LaunchHi : 0f;
            return on;
        }

        // ---- the rivals --------------------------------------------------------------------------------------------

        sealed class R
        {
            public float skill, error, react, burnFrom, burnTo, settle, blipAt, blipTo, goT, target;
            public System.Random dice;
            public float Roll(float a, float b) => a + (b - a) * (float)dice.NextDouble();
        }
        static readonly Dictionary<AIDriver, R> rivals = new Dictionary<AIDriver, R>();

        /// <summary>How far off the best revs a driver of this skill leaves, as a share of the redline (one side or the other),
        /// and how long after GO.</summary>
        public static float RevError(float skill01) => Mathf.Lerp(0.26f, 0.05f, skill01);
        public static float Reaction(float skill01) => Mathf.Lerp(0.10f, 0.02f, skill01);   // short: the driver behind him has two meters

        static R For(AIDriver ai, CarController car)
        {
            if (rivals.TryGetValue(ai, out var r)) return r;
            r = new R { dice = new System.Random(unchecked((rivals.Count + 1) * 7919 ^ (int)(Time.realtimeSinceStartup * 1000f))) };
            r.skill = Mathf.InverseLerp(0.8f, 1.05f, ai.skill);
            r.error = r.Roll(-1f, 1f) * RevError(r.skill);
            r.react = Reaction(r.skill) + r.Roll(0f, 0.04f);
            r.settle = r.Roll(1.1f, 2.6f);
            // a burnout now and then: rear drives mostly, all wheel drives never
            float share = car.frontDriveShare;
            float chance = share < 0.001f ? 0.45f : share > 0.999f ? 0.15f : 0f;
            r.burnFrom = -1f;
            if (r.Roll(0f, 1f) < chance)
            {
                r.burnFrom = r.Roll(4.4f, 7.2f);
                r.burnTo = r.burnFrom - r.Roll(1.1f, 2.4f);
            }
            r.blipAt = r.Roll(5f, 7.8f); r.blipTo = r.blipAt - r.Roll(0.2f, 0.5f);
            return rivals[ai] = r;
        }

        /// <summary>AIDriver.FixedUpdate: a rival on its mark, before GO and until he has reacted to it. True: his pedals are set.</summary>
        public static bool Rival(AIDriver ai, CarController car)
        {
            if (!car.OnMark || race == null) return false;
            var r = For(ai, car);
            bool held = car.Grid == CarController.GridPhase.Held;
            if (!held && Time.time >= r.goT + r.react) return false;
            float toGo = held ? Mathf.Max(0f, stageLeft) + race.CountdownRemaining - 1f : 0f;
            car.steerInput = 0f;
            car.allowReverse = false;
            car.handbrakeInput = false;
            if (toGo < r.burnFrom && toGo > r.burnTo)
            {
                bool frontDrive = car.frontDriveShare > 0.999f;
                car.throttleInput = 1f;
                car.brakeInput = frontDrive ? 0f : 0.6f;
                car.handbrakeInput = frontDrive;
                return true;
            }
            car.brakeInput = held ? 0.1f : 0.3f;       // (after GO: the clutch stays in until he has seen it)
            float want = car.idleRPM;
            if (toGo < r.settle)
            {
                float best = car.LaunchKnown ? car.LaunchBest : Mathf.Lerp(car.idleRPM, car.redlineRPM, 0.6f);
                want = Mathf.Clamp(best + r.error * car.redlineRPM, 0.28f * car.redlineRPM, car.revLimitRPM - 80f);
            }
            else if (toGo < r.blipAt && toGo > r.blipTo) want = 0.6f * car.redlineRPM;
            else if (toGo < r.blipTo) { r.blipAt = r.blipTo - r.Roll(0.4f, 1.3f); r.blipTo = r.blipAt - r.Roll(0.15f, 0.4f); }
            r.target = want;
            car.throttleInput = want <= car.idleRPM + 1f ? 0f : GasFor(want, car.currentRPM);
            return true;
        }
        /// <summary>The pedal of a driver who holds an engine at these revs on its mark (0.45: about where it stays).</summary>
        public static float GasFor(float want, float rpm) => Mathf.Clamp((LaunchModel.FollowPedal ? 0.45f : 0.27f) + (want - rpm) / 900f, 0.06f, 1f);
    }
}
