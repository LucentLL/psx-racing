using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PSXRacing
{
    /// <summary>
    /// THE DRIVER'S HEAD in COCKPIT view. FREE since 2026-12-31 (owner: "right
    /// stick/mouse should give player full freedom to look around ...
    /// Accommodation needs to be made for attempting to look behind driver's
    /// seat, like a real human would need to while seated").
    ///
    ///   Pad      right stick, both axes; the head follows the stick and goes
    ///            back to the road when it is let go. The stick fully over is
    ///            <see cref="MaxYaw"/>; kept there <see cref="PushOnSec"/> the
    ///            driver turns on and looks back. Toward the passenger with
    ///            pizzas aboard it rests on the boxes instead (what the owner
    ///            liked). Right stick PRESSED looks back at once, over the
    ///            shoulder the stick leans to (the passenger's by itself).
    ///   Mouse    moving it turns the head; the pointer is hidden and held
    ///            meanwhile and comes back with every menu. Untouched for
    ///            <see cref="MouseReturnDelay"/> on a moving car, the head goes
    ///            back to the road; standing, it stays. MOUSE LOOK off
    ///            (<see cref="MouseLookPrefs"/>): a left-button drag, the
    ///            pointer left alone.
    ///   Touch    a slide in both axes that starts OUTSIDE every control.
    ///   Wheel    its LOOK BACK button.
    ///
    /// PAST ~80 DEGREES THE SHOULDERS TURN TOO: the eye leaves the seat's
    /// middle (<see cref="LeanFor"/>) - toward the passenger between the
    /// seats, toward the door past the headrest's outer side - so one looks
    /// PAST the seat and never through it. Not further than a belted driver
    /// gets: <see cref="BackPassenger"/> and <see cref="BackDoor"/>.
    ///
    /// Turning to the PASSENGER also tips the head down
    /// (<see cref="DownFor"/>), so the stack on the seat is framed; without
    /// pizzas only a little (<see cref="EmptySeatDip"/>), for the window.
    /// ChaseCamera reads <see cref="Yaw"/> and <see cref="Pitch"/>,
    /// CockpitInterior the lean.
    /// </summary>
    public static class CockpitLook
    {
        // ---- SHARED with tools/cockpit/universal_cockpit.py (near plane) ----
        public const float MaxYaw = 80f;
        public const float DownAtFull = 28.5f;
        // ---------------------------------------------------------------------
        /// <summary>LAB "cockpitlook" / PSX_COCKPITLOOK=0: left and right only, as before 12-31.</summary>
        public static bool Free = System.Environment.GetEnvironmentVariable("PSX_COCKPITLOOK") != "0";

        /// <summary>How far round the driver gets, over the inboard shoulder and over the one at the door.</summary>
        public const float BackPassenger = 155f, BackDoor = 135f;
        /// <summary>How far up and down from the road; turned right round, less. (Up: past 30 there is only black
        /// headliner. Down: past 44 the ends of the driver's arms come into the picture.)</summary>
        public const float MaxUp = 30f, MaxDown = 44f, BackUp = 22f, BackDown = 26f;
        /// <summary>The shoulders come along from here on, degrees of yaw.</summary>
        public const float LeanFrom = 72f;
        /// <summary>The eye's way at the end of the turn, his cabin's metres: toward the side
        /// turned to, up, ahead.</summary>
        static readonly Vector3 LeanIn = new Vector3(0.17f, 0.015f, 0.07f), LeanOut = new Vector3(0.05f, 0.01f, 0.10f);

        public const float ReturnSeconds = 0.25f;
        /// <summary>The mouse has no spring: this long untouched on a moving car, the head goes back.</summary>
        public const float MouseReturnDelay = 1.0f, MouseReturnMps = 2f;
        /// <summary>Degrees a pixel of mouse (the walker's own, FirstPersonWalk).</summary>
        public const float MouseDegPerPx = 0.12f;
        /// <summary>From the road the head moves only for this many pixels in one go: a bumped desk is not a look.</summary>
        const float MouseWakePx = 7f;
        /// <summary>The share of the dip with no pizza to look at.</summary>
        const float EmptySeatDip = 0.2f;
        /// <summary>The stick this far over for this long goes on past MaxYaw; under StickLetGo it comes back.</summary>
        public const float StickFull = 0.92f, StickLetGo = 0.75f, PushOnSec = 0.5f;
        /// <summary>A body turns no faster than this once the shoulders are in it, degrees a second.</summary>
        const float BodyRate = 300f;
        /// <summary>Stick dead zone, and how fast the head follows the stick.</summary>
        const float StickDead = 0.15f, StickTau = 0.05f;
        /// <summary>A slide across this fraction of the screen width is a full turn.</summary>
        const float SlideFullFrac = 0.35f;

        /// <summary>Head yaw, degrees, + = right (<see cref="PassengerSign"/> says which way the passenger is).</summary>
        public static float Yaw { get; private set; }
        /// <summary>The head's own tilt, degrees, + = down, on top of the dip.</summary>
        public static float Tilt { get; private set; }
        /// <summary>Downward tilt, degrees, all of it.</summary>
        public static float Pitch => DownFor(Yaw) * dip + Tilt;
        /// <summary>0 looking ahead, 1 at full turn either way.</summary>
        public static float Amount => Mathf.Clamp01(Mathf.Abs(Yaw) / MaxYaw);

        /// <summary>The dip onto the passenger seat at a yaw: all of it at MaxYaw, gone again further round.</summary>
        public static float DownFor(float yaw)
        {
            if (yaw * PassengerSign <= 0f) return 0f;
            float a = Mathf.Abs(yaw);
            return DownAtFull * (a <= MaxYaw ? ChaseCamera.Smooth01(a / MaxYaw) : 1f - ChaseCamera.Smooth01((a - MaxYaw) / 40f));
        }

        /// <summary>How far round this way, degrees.</summary>
        public static float LimitFor(float side) => !Free ? MaxYaw : side * PassengerSign >= 0f ? BackPassenger : BackDoor;

        /// <summary>0 while only the head turns, 1 turned right round.</summary>
        public static float BackAmount(float yaw) =>
            !Free ? 0f : ChaseCamera.Smooth01((Mathf.Abs(yaw) - LeanFrom) / (LimitFor(yaw) - LeanFrom));

        /// <summary>The eye's way off the seat's middle at a yaw, car axes, in his cabin's own
        /// metres (CockpitInterior scales it with the cabin).</summary>
        public static Vector3 LeanFor(float yaw)
        {
            float t = BackAmount(yaw);
            if (t <= 0f) return Vector3.zero;
            var l = yaw * PassengerSign >= 0f ? LeanIn : LeanOut;
            return new Vector3(l.x * Mathf.Sign(yaw), l.y, l.z) * t;
        }

        /// <summary>0 on the old arc (ahead, down to the seat), 1 well off it: the near plane's.</summary>
        public static float Strayed => Mathf.Clamp01(Mathf.Max(BackAmount(Yaw) * 4f, Mathf.Abs(Tilt) / 12f));

        /// <summary>+1 when the passenger seat is to the RIGHT (a left-hand
        /// drive cabin), -1 in a right-hand drive one: the look-over dips
        /// toward the cargo on whichever side it rides. CockpitInterior sets
        /// it with the cabin's variant (DriveSide).</summary>
        public static float PassengerSign = 1f;

        static int tickFrame = -1;
        static int slideTouch = -1;
        static Vector2 slide0;
        static float slideYaw0, slideTilt0;
        static bool mouseDrag;
        static Vector2 mouse0;
        static float mouseYaw0, mouseTilt0;
        static float dip = 1f, overFor, mouseIdle;
        static bool pushedOn;
        static bool byMouse;          // the head stands where the mouse left it
        static Vector2 wake; static float wakeFor;
        static bool holdsPointer; static int pointerSince;
        static readonly List<RaycastResult> hits = new List<RaycastResult>();

        /// <summary>The pointer is hidden and turns the head now.</summary>
        public static bool HoldsPointer => holdsPointer;

        /// <summary>Forget everything: out of the cockpit, on foot, a new scene.</summary>
        public static void Reset()
        {
            Yaw = Tilt = 0f;
            slideTouch = -1;
            mouseDrag = byMouse = pushedOn = false;
            overFor = mouseIdle = 0f;
            wake = Vector2.zero;
            GivePointer();
        }

        /// <summary>For stills and checks: the head at a pose, no input.</summary>
        public static void Pose(float yaw, float tilt)
        {
            Yaw = yaw; dip = 1f;
            Tilt = ClampTilt(yaw, tilt);
        }

        static float ClampTilt(float yaw, float tilt)
        {
            float t = BackAmount(yaw), d = DownFor(yaw) * dip;
            return Mathf.Clamp(tilt, -Mathf.Lerp(MaxUp, BackUp, t) - d, Mathf.Lerp(MaxDown, BackDown, t) - d);
        }

        static bool PizzasAboard => PizzaCargo.Instance != null && PizzaCargo.Instance.BoxCount > 0;

        /// <summary>
        /// One frame. <paramref name="active"/>: the cockpit is the view and the
        /// driver is in the car. <paramref name="readInput"/>: false while a menu
        /// or the focus guard holds the controls (the head stays put).
        /// </summary>
        public static void Tick(float dt, bool active, bool readInput)
        {
            // Once a frame, whoever calls (a second chase camera must not
            // double the easing).
            if (Time.frameCount == tickFrame && Application.isPlaying) return;
            tickFrame = Time.frameCount;
            if (!active) { if (Yaw != 0f || Tilt != 0f || slideTouch >= 0 || mouseDrag || holdsPointer) Reset(); return; }
            if (!readInput || dt <= 0f) { GivePointer(); return; }

            dip = Mathf.MoveTowards(dip, !Free || PizzasAboard ? 1f : EmptySeatDip, dt * 2f);

            bool held = false, direct = false;
            float yaw = 0f, tilt = 0f;
            float sign = Free ? LookPrefs.PitchSign : 0f;     // (0: no up and down, as before)

            // ---- the stick, and looking back
            var pad = Gamepad.current;
            Vector2 st = pad != null ? pad.rightStick.ReadValue() : Vector2.zero;
            float sx = Dead(st.x), sy = Dead(st.y);
            bool back = Free && ((pad != null && pad.rightStickButton.isPressed) || (WheelInput.Active && WheelInput.LookBack));
            if (sx != 0f || sy != 0f || back)
            {
                held = true;
                yaw = sx * MaxYaw;
                tilt = -sy * sign * (sy > 0f ? MaxUp : MaxDown);
                overFor = Free && Mathf.Abs(st.x) >= StickFull ? overFor + dt : 0f;
                if (overFor > PushOnSec && !(st.x * PassengerSign > 0f && PizzasAboard)) pushedOn = true;
                if (Mathf.Abs(st.x) < StickLetGo) pushedOn = false;
                if (back || pushedOn)
                {
                    float side = Mathf.Abs(sx) > 0.05f ? Mathf.Sign(sx) : PassengerSign;
                    yaw = side * LimitFor(side);
                }
            }
            else { overFor = 0f; pushedOn = false; }

            // ---- Touch: one finger owns the look, from the frame it lands until
            // it lifts; the slide moves the head directly (no lag - a finger
            // is direct manipulation), relative to where the head was.
            float perPx = MaxYaw / Mathf.Max(1f, Screen.width * SlideFullFrac);
            var screen = Touchscreen.current;
            bool stillSliding = false;
            if (screen != null)
            {
                var touches = screen.touches;
                for (int i = 0; i < touches.Count; i++)
                {
                    var t = touches[i];
                    var phase = t.phase.ReadValue();
                    bool live = phase == UnityEngine.InputSystem.TouchPhase.Began ||
                                phase == UnityEngine.InputSystem.TouchPhase.Moved ||
                                phase == UnityEngine.InputSystem.TouchPhase.Stationary;
                    if (!live) continue;
                    int id = t.touchId.ReadValue();
                    Vector2 pos = t.position.ReadValue();
                    if (phase == UnityEngine.InputSystem.TouchPhase.Began && slideTouch < 0 && !OnControl(pos))
                    {
                        slideTouch = id;
                        slide0 = pos;
                        slideYaw0 = Yaw; slideTilt0 = Tilt;
                    }
                    if (id == slideTouch)
                    {
                        stillSliding = held = direct = true;
                        yaw = slideYaw0 + (pos.x - slide0.x) * perPx;
                        tilt = slideTilt0 - (pos.y - slide0.y) * perPx * sign;
                    }
                }
            }
            if (!stillSliding) slideTouch = -1;

            // ---- Mouse: moving it (the pointer held), or a drag with the left button.
            var mouse = Mouse.current;
            bool canMouse = mouse != null && !TouchControls.Showing;
            if (canMouse && Free && MouseLookPrefs.On && DriverHasTheCar() && !ButtonsUp()) TakePointer();
            else GivePointer();
            if (holdsPointer && !direct)
            {
                mouseDrag = false;
                // (the frames after the pointer was taken carry its jump to the middle)
                Vector2 d = Time.frameCount - pointerSince > 2 || !Application.isPlaying ? mouse.delta.ReadValue() : Vector2.zero;
                if (!byMouse && d != Vector2.zero)
                {
                    wake += d; wakeFor += dt;
                    if (wake.magnitude < MouseWakePx) d = Vector2.zero; else byMouse = true;
                }
                else if (!byMouse) { wakeFor += dt; if (wakeFor > 0.25f) { wake = Vector2.zero; wakeFor = 0f; } }
                if (d != Vector2.zero) mouseIdle = 0f; else mouseIdle += dt;
                if (held) byMouse = false;            // the stick has it
                else if (byMouse)
                {
                    var car = PlayerCarInput.Active != null ? PlayerCarInput.Active.Car : null;
                    bool rolling = car != null && Mathf.Abs(car.forwardSpeed) > MouseReturnMps;
                    if (mouseIdle > MouseReturnDelay && rolling) { byMouse = false; wake = Vector2.zero; wakeFor = 0f; }
                    else
                    {
                        held = direct = true;
                        yaw = Yaw + d.x * MouseDegPerPx;
                        tilt = Tilt - d.y * MouseDegPerPx * sign;
                    }
                }
            }
            else if (canMouse && !holdsPointer)
            {
                Vector2 mp = mouse.position.ReadValue();
                if (mouse.leftButton.wasPressedThisFrame && !OnControl(mp))
                {
                    mouseDrag = true;
                    mouse0 = mp;
                    mouseYaw0 = Yaw; mouseTilt0 = Tilt;
                }
                if (!mouse.leftButton.isPressed) mouseDrag = false;
                if (mouseDrag && !direct)
                {
                    held = direct = true;
                    yaw = mouseYaw0 + (mp.x - mouse0.x) * perPx;
                    tilt = mouseTilt0 - (mp.y - mouse0.y) * perPx * sign;
                }
            }
            else mouseDrag = false;

            // ---- the head
            if (held && direct)
            {
                Yaw = Mathf.Clamp(yaw, -LimitFor(-1f), LimitFor(1f));
                Tilt = tilt;
            }
            else
            {
                float k = 1f - Mathf.Exp(-dt / (held ? StickTau : ReturnSeconds / 3f));   // (back to the road: ~95% of the way in ReturnSeconds)
                float next = Mathf.Lerp(Yaw, yaw, k);
                // Shoulders are slower than a neck.
                if (Mathf.Abs(Yaw) > MaxYaw || Mathf.Abs(next) > MaxYaw) next = Mathf.MoveTowards(Yaw, next, BodyRate * dt);
                Yaw = !held && Mathf.Abs(next) < 0.05f ? 0f : next;
                float down = Mathf.Lerp(Tilt, tilt, k);
                Tilt = !held && Mathf.Abs(down) < 0.05f ? 0f : down;
            }
            Tilt = ClampTilt(Yaw, Tilt);
        }

        static float Dead(float v) =>
            Mathf.Abs(v) <= StickDead ? 0f : Mathf.Sign(v) * Mathf.Min(1f, (Mathf.Abs(v) - StickDead) / (1f - StickDead));

        // ------------------------------------------------------------------
        //  the pointer
        // ------------------------------------------------------------------
        static void TakePointer()
        {
            if (holdsPointer && Cursor.lockState == CursorLockMode.Locked) return;
            if (!holdsPointer) pointerSince = Time.frameCount;
            holdsPointer = true;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        /// <summary>The pointer back to the menus. On foot the walker has it (FirstPersonWalk): only let go of.</summary>
        static void GivePointer()
        {
            if (!holdsPointer) return;
            holdsPointer = byMouse = false;
            if (OnFoot.ForecourtMode.OnFoot) return;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        static bool DriverHasTheCar()
        {
            var input = PlayerCarInput.Active;
            if (input == null || input.Car == null) return false;
            if (!input.inputEnabled && !input.Car.OnMark) return false;      // a counter, a page, the results
            return !DriveSession.ResultsUp && !LifeSim.SkipPrompt.Blocks && !RaceReplay.Playing;
        }

        static Selectable[] seen = new Selectable[16];
        /// <summary>Something on the screen is there to be clicked (the pause menu's own corner button is not reason enough).</summary>
        static bool ButtonsUp()
        {
            int n = Selectable.allSelectableCount;
            if (n == 0) return false;
            if (seen.Length < n) seen = new Selectable[n + 8];
            n = Selectable.AllSelectablesNoAlloc(seen);
            bool up = false;
            for (int i = 0; i < n; i++)
            {
                var s = seen[i];
                seen[i] = null;
                if (up || s == null || !s.IsInteractable() || PauseMenu.IsMenuButton(s)) continue;
                var c = s.GetComponentInParent<Canvas>();
                up = c != null && c.isActiveAndEnabled && c.renderMode != RenderMode.WorldSpace;
            }
            return up;
        }

        /// <summary>
        /// Would the UI take a press here? The same question the EventSystem
        /// asks: anything under the point that handles a pointer press, click
        /// or drag (the touch wheel, pedals, shifter, every button) owns it.
        /// </summary>
        static bool OnControl(Vector2 pos)
        {
            var es = EventSystem.current;
            if (es == null) return false;
            // Only on a press (a finger landing, a click): a fresh probe is fine.
            var probe = new PointerEventData(es) { position = pos };
            hits.Clear();
            es.RaycastAll(probe, hits);
            foreach (var h in hits)
            {
                var go = h.gameObject;
                if (go == null) continue;
                if (ExecuteEvents.GetEventHandler<IPointerDownHandler>(go) != null ||
                    ExecuteEvents.GetEventHandler<IPointerClickHandler>(go) != null ||
                    ExecuteEvents.GetEventHandler<IBeginDragHandler>(go) != null ||
                    ExecuteEvents.GetEventHandler<IDragHandler>(go) != null)
                    return true;
            }
            return false;
        }
    }

    /// <summary>CONTROLS > MOUSE LOOK: moving the mouse turns the head in the cockpit view (default), or only a drag with
    /// the left button does and the pointer stays on the screen.</summary>
    public static class MouseLookPrefs
    {
        const string PrefKey = "psx.mouseLook";
        static int cached = -1;
        public static bool On
        {
            get { if (cached < 0) cached = PlayerPrefs.GetInt(PrefKey, 1); return cached != 0; }
            set
            {
                int v = value ? 1 : 0;
                if (cached == v) return;
                cached = v;
                PlayerPrefs.SetInt(PrefKey, v);
                PlayerPrefs.Save();
            }
        }
        public static string Label => On ? "MOVE" : "DRAG";
        public static void Toggle() => On = !On;
    }
}
