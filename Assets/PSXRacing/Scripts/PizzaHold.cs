using UnityEngine;
using UnityEngine.InputSystem;

namespace PSXRacing
{
    /// <summary>
    /// A HAND ON THE PIZZA (owner, 2026-12-31: "It would also be interesting
    /// to see them holding the pizza boxes in place with their off hand ...
    /// adding this an option, making the player unable to shift or ebrake
    /// (unless driving automatic transmission) while holding the Stabilize
    /// Pizza button").
    ///
    ///   pad A / Cross · keyboard H · right mouse button · a wheel's HOLD
    ///   PIZZA (WHEEL SETUP > MORE) · touch HOLD PIZZA (a tap on, a tap off:
    ///   both thumbs are driving)
    ///
    /// While it is held the inboard hand lies on the top box (CockpitArms) and
    /// presses on it (PizzaCargo.Hold): the stack slides clearly less, a hard
    /// hit still throws it. That hand is then missing elsewhere: with a manual
    /// box no shift and no e-brake; an automatic shifts by itself, and a pull
    /// at the lever takes the hand off the boxes for as long as it lasts.
    /// The button and its hint exist only with a box on the seat to hold, and
    /// only with OPTIONS > CONTROLS > HOLD PIZZA on (the default).
    /// </summary>
    public static class PizzaHold
    {
        const string PrefKey = "psx.pizzaHold";
        /// <summary>Wheel to boxes, seconds (CockpitArms: let go, over), and off them.</summary>
        public const float ReachSec = 0.4f, OffSec = 0.15f;
        /// <summary>How long the hint stands at the start of a drive, and a refusal.</summary>
        const float HintSec = 9f, RefusedSec = 1.4f;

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
        public static string Label => On ? "ON" : "OFF";
        public static void Toggle() { On = !On; if (!On) Clear(); }
        public static void ForgetCache() => cached = -1;

        /// <summary>Tests: whether the button is held now (null = the devices).</summary>
        public static bool? ScriptedHeld;

        /// <summary>There are pizzas on the seat to hold, and a driver at the wheel to do it.</summary>
        public static bool Available { get; private set; }
        /// <summary>The button is held: this hand belongs to the boxes.</summary>
        public static bool Wanted { get; private set; }
        /// <summary>The hand is on its way to the boxes or on them (off the wheel, off the lever).</summary>
        public static bool Holding { get; private set; }
        /// <summary>0 on the wheel .. 1 on the boxes.</summary>
        public static float Amount { get; private set; }
        /// <summary>The touch button is on the screen (it takes OPEN's place).</summary>
        public static bool TouchShown { get; private set; }

        static bool latched, wasDown;   // touch: tapped on
        static float offeredAt = -1f, refusedAt = -99f;
        static string refused;
        static bool used;
        static PizzaCargo cargo;

        /// <summary>Hands off, nothing offered: no driver, no pizza, a new scene.</summary>
        public static void Clear()
        {
            Available = Wanted = Holding = latched = false;
            Amount = 0f;
            offeredAt = -1f;
            if (cargo != null) { cargo.Hold = 0f; cargo.PalmOff(); }
            cargo = null;
            onLever = false;
            ShowTouch(TouchControls.Instance, false);
        }

        /// <summary>One frame, before the shifts and the lever are read (PlayerCarInput).</summary>
        public static void Tick(CarController car, bool live, float dt)
        {
            var now = PizzaCargo.Instance;
            bool can = On && live && car != null && now != null && now.Car == car && !GasPump.Fuelling && now.CanHold;
            if (!can)
            {
                if (Available || Amount > 0f || TouchShown) Clear();
                return;
            }
            cargo = now;
            if (!Available) { Available = true; offeredAt = Time.unscaledTime; }

            var touch = TouchControls.Instance;
            bool touching = touch != null && touch.Visible;
            bool down = touching && touch.HoldDown;
            if (!touching) latched = false;
            else if (down && !wasDown) latched = !latched;
            wasDown = down;
            // (standing still there is nothing to steady, and that place is OPEN's)
            ShowTouch(touch, touching && (latched || Mathf.Abs(car.speedKmh) > CarParts.OpenBelowKmh));

            bool held;
            if (ScriptedHeld.HasValue) held = ScriptedHeld.Value;
            else
            {
                var kb = Keyboard.current;
                var pad = Gamepad.current;
                var mouse = Mouse.current;
                held = latched ||
                       (kb != null && kb.hKey.isPressed) ||
                       (pad != null && pad.buttonSouth.isPressed) ||
                       (mouse != null && !touching && mouse.rightButton.isPressed) ||
                       (WheelInput.Active && WheelInput.HoldPizza);
            }
            if (held && !Wanted) used = true;
            Wanted = held;
            // An automatic's e-brake: that hand is on the lever (Lever, last frame).
            Holding = held && !onLever;
            Amount = Mathf.MoveTowards(Amount, Holding ? 1f : 0f, dt / (Holding ? ReachSec : OffSec));
            // The hand steadies them once it lies there, not on its way over.
            cargo.Hold = Mathf.Clamp01((Amount - 0.9f) / 0.1f);
            if (Amount <= 0f) cargo.PalmOff();
        }

        static bool onLever;

        /// <summary>A shift is asked for: false = no hand free for it.</summary>
        public static bool MayShift()
        {
            if (!Wanted) return true;
            Refuse("HAND ON THE PIZZA: NO SHIFTING");
            return false;
        }

        /// <summary>The e-brake as pulled, after the hand's say: with a manual box it stays down while the
        /// button is held; an automatic's driver takes the hand off the boxes for it.</summary>
        public static bool Lever(CarController car, bool pulled)
        {
            onLever = false;
            if (!pulled || !Wanted) return pulled;
            if (car != null && !car.manualMode) { onLever = true; return true; }
            Refuse("HAND ON THE PIZZA: NO E-BRAKE");
            return false;
        }

        static void Refuse(string why) { refused = why; refusedAt = Time.unscaledTime; }

        static void ShowTouch(TouchControls touch, bool on)
        {
            TouchShown = on;
            if (touch != null) touch.SetHold(on, latched);
        }

        /// <summary>For the HUD's small line, or null: what a pull could not do, and at the start of a drive
        /// with pizzas how to hold them - until it was used once. A phone has the button itself.</summary>
        public static string Hint
        {
            get
            {
                if (!Available) return null;
                if (Time.unscaledTime - refusedAt < RefusedSec) return refused;
                if (used || TouchControls.Showing || Time.unscaledTime - offeredAt > HintSec) return null;
                return "HOLD " + Button + " TO STEADY THE PIZZA";
            }
        }

        /// <summary>The control, named for the device in hand.</summary>
        public static string Button =>
            WheelInput.Active && WheelConfig.Data.holdPizza.Bound ? "THE WHEEL'S " + WheelConfig.Data.holdPizza.Label :
            Gamepad.current != null ? "A / CROSS" : "H OR RIGHT MOUSE";
    }
}
