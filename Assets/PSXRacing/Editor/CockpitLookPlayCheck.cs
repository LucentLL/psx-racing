using System.Collections;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using PSXRacing;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE DRIVER'S HEAD AND HAND BY REAL DEVICES (2026-12-31), in a running race: right stick, mouse and finger in both
    /// axes, looking back, back to the road, the pointer and the menu; nothing on the right stick shifts in any view and
    /// RB / LB, E / Q do; the hand on the pizza by pad, key, mouse and touch, what it refuses with a manual gearbox and
    /// what it lets an automatic do; nothing of it without pizzas or with its row off.
    ///   -executeMethod PSXRacing.EditorTools.CockpitLookPlayCheck.Run -nographics -> PSXRacing_cockpitlook_play_check.txt
    /// </summary>
    public static class CockpitLookPlayCheck
    {
        /// <summary>The same race for pictures (CockpitLookPlayCheck.Sheet.cs): needs a drawing editor.</summary>
        internal static bool pictures;
        public static void Sheet() { pictures = true; Run(); }

        /// <summary>The arms' own checks alone: -executeMethod PSXRacing.EditorTools.CockpitLookPlayCheck.Arms -nographics -> PSXRacing_cockpitlook_arms.txt</summary>
        public static void Arms()
        {
            log = new StringBuilder(); fails = 0;
            try { CockpitArmsShots.SelfTest((ok, what, got) => Check(ok, what, got)); } catch (System.Exception e) { Check(false, "it runs through", e); }
            log.AppendLine(fails == 0 ? "ALL HOLD" : fails + " FAIL");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_cockpitlook_arms.txt"), log.ToString());
            EditorApplication.Exit(fails == 0 ? 0 : 1);
        }

        internal static StringBuilder log;
        internal static int fails;
        static bool wasHold, wasMove;
        static int wasLookY;

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) fails++;
            string s = (ok ? "  ok    " : "  FAIL  ") + what + (got != null ? "  [" + got + "]" : "");
            log.AppendLine(s); Debug.Log("[CockpitLookCheck] " + s);
        }

        public static void Run()
        {
            log = new StringBuilder(); fails = 0;
            if (pictures) { CockpitArmsShots.SelfTest((ok, what, got) => Check(ok, what, got)); LifeSimSelfTest.RunLab(); }
            wasHold = PizzaHold.On; wasMove = MouseLookPrefs.On; wasLookY = LookPrefs.PitchSign > 0f ? 1 : -1;
            PizzaHold.On = true; MouseLookPrefs.On = true;
            if (LookPrefs.PitchSign < 0f) LookPrefs.Toggle();
            EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/" + TrackCatalog.At(TrackCatalog.CheckVenue).id + ".unity");
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = TrackCatalog.CheckVenue;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            RaceHandoff.Solo = pictures;
            RaceHandoff.CarSpecId = System.Environment.GetEnvironmentVariable("PSX_LOOK_SPEC") ?? "dodge_charger_440_r_t__70";
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            var go = new GameObject("CockpitLookPlayCheckRunner");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<CockpitLookPlayCheckRunner>();
        }

        internal static void Finish()
        {
            PizzaHold.On = wasHold; MouseLookPrefs.On = wasMove;
            if ((LookPrefs.PitchSign > 0f ? 1 : -1) != wasLookY) LookPrefs.Toggle();
            RaceHandoff.ClearAll();
            log.AppendLine(fails == 0 ? "ALL HOLD" : fails + " FAIL");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), pictures ? "PSXRacing_cockpitlook_sheet.txt" : "PSXRacing_cockpitlook_play_check.txt"), log.ToString());
            EditorApplication.Exit(fails == 0 ? 0 : 1);
        }
    }

    public partial class CockpitLookPlayCheckRunner : MonoBehaviour
    {
        static void Check(bool ok, string what, object got = null) => CockpitLookPlayCheck.Check(ok, what, got);
        Gamepad pad; Keyboard kb; Mouse mouse; Touchscreen touch;
        CarController car; PlayerCarInput input;
        float born;

        void Pad(Vector2 look, params GamepadButton[] b)
        {
            var s = new GamepadState { rightStick = look };
            foreach (var x in b) s = s.WithButton(x);
            InputSystem.QueueStateEvent(pad, s);
        }
        void Keys(params Key[] k) => InputSystem.QueueStateEvent(kb, new KeyboardState(k));
        IEnumerator Sec(float s) { for (float t = Time.time; Time.time - t < s;) yield return null; }
        IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        static string Head => $"yaw {CockpitLook.Yaw:0.0} tilt {CockpitLook.Tilt:0.0}";
        static bool Road => Mathf.Abs(CockpitLook.Yaw) < 1f && Mathf.Abs(CockpitLook.Tilt) < 1f;

        void Update()
        {
            if (Time.realtimeSinceStartup - born > (CockpitLookPlayCheck.pictures ? 1800f : 900f)) { Check(false, "HUNG"); CockpitLookPlayCheck.Finish(); }
        }

        IEnumerator Start()
        {
            born = Time.realtimeSinceStartup;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) gameObject.AddComponent<LaunchPlayCheckRunner.NoDraw>();
            Application.targetFrameRate = 60;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var run = CockpitLookPlayCheck.pictures ? Sheet() : All();
            var stack = new System.Collections.Generic.Stack<IEnumerator>(); stack.Push(run);
            while (stack.Count > 0)
            {
                object now = null; bool more;
                try { more = stack.Peek().MoveNext(); if (more) now = stack.Peek().Current; }
                catch (System.Exception e) { Check(false, "it runs through", e.ToString()); break; }
                if (!more) { stack.Pop(); continue; }
                if (now is IEnumerator sub) { stack.Push(sub); continue; }
                yield return now;
            }
            CockpitLookPlayCheck.Finish();
        }

        IEnumerator Ready()
        {
            for (int i = 0; i < 1200 && (input == null || input.Car == null); i++) { input = PlayerCarInput.Active; yield return null; }
            Check(input != null, "there is a driver"); if (input == null) yield break;
            car = input.Car;
            foreach (var d in InputSystem.devices) if (!(d is Keyboard) && d.enabled) InputSystem.DisableDevice(d);   // (this PC's own)
            kb = InputSystem.AddDevice<Keyboard>("LookKeys"); kb.MakeCurrent();
            pad = InputSystem.AddDevice<Gamepad>("LookPad"); pad.MakeCurrent();
            for (float t = Time.realtimeSinceStartup; !input.inputEnabled && Time.realtimeSinceStartup - t < (CockpitLookPlayCheck.pictures ? 300f : 60f);) yield return null;
            Check(input.inputEnabled, "GO, the player has the car");
            foreach (var sr in car.GetComponentsInChildren<StuckRecovery>(true)) sr.enabled = false;
        }

        IEnumerator All()
        {
            yield return Ready(); if (car == null || !input.inputEnabled) yield break;
            ChaseCamera.PreviewView(ChaseCamera.View.Cockpit);
            yield return Sec(0.5f);
            float sign = CockpitLook.PassengerSign;
            Vector3 start = car.transform.position; Quaternion way = car.transform.rotation;
            Check(Road, "at first the head looks at the road", Head);

            // ---- the stick
            int gear = car.currentGear;
            Pad(new Vector2(0f, 1f)); yield return Sec(0.8f);
            Check(CockpitLook.Tilt < 1f - CockpitLook.MaxUp && Mathf.Abs(CockpitLook.Yaw) < 1f, "stick up: the head goes up", Head);
            Check(!car.manualMode && car.currentGear == gear, "and nothing shifts", $"gear {car.currentGear}, manual {car.manualMode}");
            Pad(new Vector2(0f, -1f)); yield return Sec(0.8f);
            Check(CockpitLook.Tilt > CockpitLook.MaxDown - 1f, "stick down: into the lap", Head);
            Check(!car.manualMode && car.currentGear == gear, "and nothing shifts");
            Pad(new Vector2(0.55f, 0.5f)); yield return Sec(0.5f);
            Check(CockpitLook.Yaw > 25f && CockpitLook.Yaw < 60f && CockpitLook.Tilt < -8f, "both axes at once, half way", Head);
            Pad(Vector2.zero); yield return Sec(0.6f);
            Check(Road, "let go: back to the road", Head);
            foreach (var v in new[] { ChaseCamera.View.Chase, ChaseCamera.View.Hood })
            {
                ChaseCamera.PreviewView(v); yield return Frames(3);
                Pad(new Vector2(0f, 1f)); yield return Sec(0.3f); Pad(Vector2.zero); yield return Sec(0.2f); Pad(new Vector2(0f, -1f)); yield return Sec(0.3f); Pad(Vector2.zero); yield return Frames(3);
                Check(!car.manualMode && car.currentGear == gear, "stick up and down in the " + v + " view: no shift");
            }
            ChaseCamera.PreviewView(ChaseCamera.View.Cockpit); yield return Frames(3);

            // ---- looking back
            Pad(new Vector2(-sign, 0f)); yield return Sec(0.35f);
            Check(Mathf.Abs(CockpitLook.Yaw) > 70f && Mathf.Abs(CockpitLook.Yaw) < 82f, "stick at the door: the side window first", Head);
            yield return Sec(1.2f);
            Check(Mathf.Abs(CockpitLook.Yaw + sign * CockpitLook.BackDoor) < 2f, "kept there: he turns round over that shoulder", Head);
            Pad(Vector2.zero); yield return Sec(0.9f); Check(Road, "let go: the road", Head);
            Pad(Vector2.zero, GamepadButton.RightStick); yield return Sec(0.9f);
            Check(Mathf.Abs(CockpitLook.Yaw - sign * CockpitLook.BackPassenger) < 2f, "right stick pressed: back over the passenger's shoulder", Head);
            Pad(Vector2.zero); yield return Sec(0.9f); Check(Road, "let go: the road", Head);

            // ---- shifting is on the shoulders
            Pad(Vector2.zero, GamepadButton.RightShoulder); yield return Frames(4); Pad(Vector2.zero); yield return Sec(0.5f);
            Check(car.manualMode && car.currentGear == gear + 1, "RB shifts up, by hand from now on", $"gear {gear} -> {car.currentGear}");
            Pad(Vector2.zero, GamepadButton.LeftShoulder); yield return Frames(4); Pad(Vector2.zero); yield return Sec(0.5f);
            Check(car.currentGear == gear, "LB shifts down", car.currentGear);

            // ---- no pizza, no hand
            Pad(Vector2.zero, GamepadButton.South); yield return Sec(0.6f);
            Check(!PizzaHold.Available && !PizzaHold.Holding && PizzaHold.Hint == null, "no pizza aboard: the button does nothing and nothing is offered");
            Pad(Vector2.zero);
            var cargo = PizzaCargo.Spawn(car, new[] { 0, 3, 6 }, 2);
            Check(cargo != null, "(three pizzas and two bottles)"); if (cargo == null) yield break;
            yield return Sec(1f);
            Check(PizzaHold.Available && PizzaHold.Hint != null, "pizzas aboard: the hint", PizzaHold.Hint);

            // ---- the seat keeps what he liked: full over = the boxes in the picture, and it stays there
            Pad(new Vector2(sign, 0f)); yield return Sec(1.6f);
            Check(Mathf.Abs(CockpitLook.Yaw - sign * CockpitLook.MaxYaw) < 1.5f && CockpitLook.Pitch > 26f, "stick at the passenger with pizzas: it rests on the boxes", Head + $" pitch {CockpitLook.Pitch:0.0}");
            Pad(Vector2.zero); yield return Sec(0.8f);

            // ---- the hand, by hand-shifted gearbox
            gear = car.currentGear;
            yield return Hold(true, "the pad's A");
            Pad(Vector2.zero, GamepadButton.South, GamepadButton.RightShoulder); yield return Frames(4); Pad(Vector2.zero, GamepadButton.South); yield return Sec(0.4f);
            Check(car.currentGear == gear, "hand on the boxes, manual: RB does not shift", car.currentGear);
            Check((PizzaHold.Hint ?? "").Contains("NO SHIFTING"), "and the HUD says why", PizzaHold.Hint);
            Pad(Vector2.zero, GamepadButton.South, GamepadButton.East); yield return Sec(0.3f);
            Check(!car.handbrakeInput && PizzaHold.Holding, "manual: no e-brake either", PizzaHold.Hint);
            Pad(Vector2.zero); yield return Sec(0.4f);
            Check(PizzaHold.Amount <= 0f && cargo.Hold <= 0f, "let go: off the boxes", PizzaHold.Amount);
            Pad(Vector2.zero, GamepadButton.East); yield return Sec(0.2f); Check(car.handbrakeInput, "and the e-brake is there again");
            Pad(Vector2.zero, GamepadButton.RightShoulder); yield return Frames(4); Pad(Vector2.zero); yield return Sec(0.4f);
            Check(car.currentGear == gear + 1, "and the shift", car.currentGear);

            // ---- the hand, automatic
            Keys(Key.M); yield return Frames(3); Keys(); yield return Frames(3);
            Check(!car.manualMode, "M: automatic");
            yield return Hold(true, "A again");
            Pad(Vector2.zero, GamepadButton.South, GamepadButton.East); yield return Sec(0.4f);
            Check(car.handbrakeInput && !PizzaHold.Holding, "automatic: the e-brake works, the hand is off the boxes for it", $"amount {PizzaHold.Amount:0.00}");
            Pad(Vector2.zero, GamepadButton.South); yield return Sec(0.7f);
            Check(PizzaHold.Holding && PizzaHold.Amount >= 1f && !car.handbrakeInput, "lever let go: back on the boxes");
            Pad(Vector2.zero, GamepadButton.South, GamepadButton.RightShoulder); yield return Frames(4); Pad(Vector2.zero); yield return Sec(0.4f);
            Check(!car.manualMode, "a stray RB does not take the automatic away from him");

            // ---- keyboard
            InputSystem.DisableDevice(pad); yield return Frames(2);
            Keys(Key.H); yield return Sec(0.6f); Check(PizzaHold.Holding && cargo.Hold > 0.9f, "H holds them"); Keys(); yield return Sec(0.4f); Check(!PizzaHold.Holding, "H let go");
            Keys(Key.E); yield return Frames(3); Keys(); yield return Sec(0.4f); Check(car.manualMode, "E still shifts"); Keys(Key.M); yield return Frames(3); Keys(); yield return Frames(3);

            // ---- the mouse
            mouse = InputSystem.AddDevice<Mouse>("LookMouse"); mouse.MakeCurrent(); yield return Frames(6);
            Check(CockpitLook.HoldsPointer, "driving in the cockpit: the pointer is the head's");
            yield return Move(new Vector2(300f, 0f)); 
            Check(Mathf.Abs(CockpitLook.Yaw - 36f) < 2f, "300 pixels right: 36 degrees", Head);
            yield return Move(new Vector2(0f, 200f)); Check(CockpitLook.Tilt < -18f, "and up", Head);
            car.Body.linearVelocity = Vector3.zero; Keys(Key.Space); yield return Sec(1.8f);
            Check(CockpitLook.Yaw > 30f, "standing: it stays where he looks", Head + $" at {car.forwardSpeed:0.0} m/s");
            yield return Move(new Vector2(-1700f, -200f));
            Check(Mathf.Abs(CockpitLook.Yaw + CockpitLook.LimitFor(-1f)) < 1f, "far round to the left: as far as a seated man gets", Head);
            yield return Move(new Vector2(2600f, 0f)); Check(Mathf.Abs(CockpitLook.Yaw - CockpitLook.LimitFor(1f)) < 1f, "and to the right", Head);
            Keys(Key.W); for (float t = Time.time; Time.time - t < 5f && car.forwardSpeed < 5f;) yield return null;
            yield return Sec(1.3f);     // (from right round: half a second of shoulders, then the neck)
            Check(car.forwardSpeed > 3f && Road, "rolling, the mouse left alone: back to the road", Head + $" at {car.forwardSpeed:0.0} m/s");
            yield return Move(new Vector2(3f, 1f)); yield return Sec(0.1f); Check(Road, "a bumped desk is no look", Head);
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right)); yield return Sec(0.6f);
            Check(PizzaHold.Holding && PizzaHold.Amount >= 1f, "right mouse button holds the boxes"); InputSystem.QueueStateEvent(mouse, new MouseState()); yield return Sec(0.3f);
            Keys(Key.Space); yield return Sec(0.8f); Keys();
            var menu = FindAnyObjectByType<PauseMenu>(); Check(menu != null, "(a pause menu)");
            if (menu != null)
            {
                menu.ToolOpen(true); for (int i = 0; i < 5; i++) yield return null;
                Check(!CockpitLook.HoldsPointer && Cursor.lockState != CursorLockMode.Locked, "the menu has the pointer", Cursor.lockState);
                menu.ToolOpen(false); for (int i = 0; i < 6; i++) yield return null;
                Check(CockpitLook.HoldsPointer, "menu shut: the head has it again");
            }
            var page = new GameObject("a page").AddComponent<Canvas>(); page.renderMode = RenderMode.ScreenSpaceOverlay;
            var click = new GameObject("a button", typeof(RectTransform), typeof(Image), typeof(Button)); click.transform.SetParent(page.transform, false);
            yield return Frames(4); Check(!CockpitLook.HoldsPointer, "anything to click on the screen: the pointer is there"); Destroy(page.gameObject); yield return Frames(4);
            MouseLookPrefs.On = false; yield return Frames(4);
            Check(!CockpitLook.HoldsPointer, "MOUSE LOOK on DRAG: the pointer stays on the screen");
            var mid = new Vector2(Screen.width * 0.5f, Screen.height * 0.6f);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mid }); yield return Frames(3);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mid + new Vector2(60f, 0f) }); yield return Frames(3); Check(Road, "moving it turns nothing", Head);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mid }.WithButton(MouseButton.Left)); yield return Frames(3);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mid + new Vector2(60f, 40f) }.WithButton(MouseButton.Left)); yield return Frames(4);
            Check(CockpitLook.Yaw > 10f && CockpitLook.Tilt < -5f, "a drag turns it, both axes", Head);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mid }); yield return Sec(0.5f); Check(Road, "let go: the road", Head);
            MouseLookPrefs.On = true; InputSystem.RemoveDevice(mouse); mouse = null; yield return Frames(3);
            Check(!CockpitLook.HoldsPointer, "no mouse: the pointer is let go of");

            // ---- fingers
            var tc = TouchControls.Instance; Check(tc != null, "(the touch panel)"); if (tc == null) yield break;
            touch = InputSystem.AddDevice<Touchscreen>("LookGlass"); touch.MakeCurrent(); tc.SetVisible(true); yield return Frames(4);
            Vector2 from = new Vector2(Screen.width * 0.5f, Screen.height * 0.62f);
            Finger(5, UnityEngine.InputSystem.TouchPhase.Began, from); yield return Frames(2);
            for (int i = 1; i <= 8; i++) { Finger(5, UnityEngine.InputSystem.TouchPhase.Moved, from + new Vector2(Screen.width * 0.02f, Screen.height * 0.015f) * i); yield return null; }
            yield return Frames(2);
            Check(CockpitLook.Yaw > 25f && CockpitLook.Tilt < -8f, "a finger slid right and up: so does the head", Head);
            Finger(5, UnityEngine.InputSystem.TouchPhase.Ended, from); yield return Sec(0.6f); Check(Road, "lifted: the road", Head);
            // (back at the start with a fresh load: the drive above ended in the scenery)
            Destroy(cargo.gameObject); yield return Frames(3);
            car.TeleportTo(start, way); Keys(Key.Space); yield return Sec(1f);
            cargo = PizzaCargo.Spawn(car, new[] { 0, 3, 6 }, 2); yield return Sec(1f);
            Check(PizzaHold.Available, "(a fresh load)");
            Check(!PizzaHold.TouchShown, "standing: no HOLD PIZZA button (OPEN has that place)");
            Keys(Key.W); for (float t = Time.time; Time.time - t < 6f && car.speedKmh < 15f;) yield return null;
            yield return Frames(3); Keys(Key.W);
            Check(PizzaHold.TouchShown && tc.HoldRect != null && tc.HoldRect.gameObject.activeInHierarchy, "rolling with pizzas: the button is there", $"{car.speedKmh:0} km/h");
            yield return Tap(tc.HoldRect); yield return Sec(0.6f);
            Check(PizzaHold.Holding && PizzaHold.Amount >= 1f, "a tap: the hand stays on the boxes");
            yield return Tap(tc.HoldRect); yield return Sec(0.4f);
            Check(!PizzaHold.Wanted && PizzaHold.Amount <= 0f, "another tap: off again");
            Keys();

            // ---- the row, and the last pizza
            PizzaHold.Toggle(); yield return Frames(3);
            Check(!PizzaHold.Available && PizzaHold.Hint == null && !PizzaHold.TouchShown, "HOLD PIZZA off: no button, no hint");
            Keys(Key.H); yield return Sec(0.3f); Check(!PizzaHold.Holding && cargo.Hold <= 0f, "and H does nothing"); Keys();
            PizzaHold.Toggle(); yield return Frames(3); Check(PizzaHold.Available, "on again");
            Destroy(cargo.gameObject); yield return Frames(4);
            Check(!PizzaHold.Available && !PizzaHold.TouchShown, "delivered: gone");
        }

        IEnumerator Hold(bool on, string by)
        {
            Pad(Vector2.zero, GamepadButton.South); yield return Sec(0.15f);
            Check(PizzaHold.Holding && PizzaHold.Amount > 0f && PizzaHold.Amount < 1f, by + ": the hand is on its way", $"{PizzaHold.Amount:0.00}");
            yield return Sec(0.5f);
            Check(PizzaHold.Amount >= 1f && PizzaCargo.Instance.Hold > 0.99f && PizzaCargo.Instance.Palm(out _, out _), "and on the boxes");
        }

        /// <summary>The mouse moved by so many pixels, a few a frame.</summary>
        IEnumerator Move(Vector2 by)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt(by.magnitude / 40f));
            for (int i = 0; i < n; i++) { InputSystem.QueueStateEvent(mouse, new MouseState { delta = by / n }); yield return null; }
            InputSystem.QueueStateEvent(mouse, new MouseState()); yield return null; yield return null;
        }

        void Finger(int id, UnityEngine.InputSystem.TouchPhase ph, Vector2 at) =>
            InputSystem.QueueStateEvent(touch, new TouchState { touchId = id, phase = ph, position = at });

        IEnumerator Tap(RectTransform r)
        {
            var c = new Vector3[4]; r.GetWorldCorners(c); var at = (Vector2)(c[0] + c[2]) * 0.5f;
            Finger(9, UnityEngine.InputSystem.TouchPhase.Began, at); yield return Frames(4);
            Finger(9, UnityEngine.InputSystem.TouchPhase.Ended, at); yield return Frames(3);
        }
    }
}
