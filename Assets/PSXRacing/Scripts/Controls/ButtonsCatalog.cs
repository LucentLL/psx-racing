using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// CONTROLS > BUTTONS: what every control of the drive is, on a pad and on
    /// the keyboard and mouse (2026-12-31: shifting left the right stick, and
    /// there was no page that said where it is). Read only, over the same
    /// <see cref="SettingsPanel"/> as the rest of OPTIONS. A new control is
    /// added here in the round that adds it.
    /// </summary>
    public static class ButtonsCatalog
    {
        static readonly string[] Tabs = { "GAMEPAD", "KEYBOARD", "TOUCH" };
        static readonly string[] Blurbs =
        {
            "What is where on a gamepad while you drive.",
            "What is where on the keyboard and the mouse while you drive.",
            "What is where on a touch screen while you drive.",
        };

        public static readonly SettingsPages Pages = new SettingsPages
        {
            title = "BUTTONS",
            tabNames = Tabs,
            tabBlurbs = Blurbs,
            items = (h, t, c) => Items(t),
            sortOrder = SettingsPanel.SortOrder + 2,
            hint = "Q / E  ·  LB / RB  PAGES     ESC  BACK",
        };

        /// <summary>CONTROLS > BUTTONS: over whichever settings page is open, on the page for the device in hand.</summary>
        public static void OpenFromSettings()
        {
            int tab = TouchControls.Showing ? 2 : UnityEngine.InputSystem.Gamepad.current != null ? 0 : 1;
            foreach (var p in Object.FindObjectsByType<SettingsPanel>(FindObjectsInactive.Exclude))
                if (p != null && p.IsOpen && p.pages == null) { p.OpenSub(Pages, tab); return; }
        }

        public static List<SettingItem> Items(int tab)
        {
            var list = new List<SettingItem>();
            string page = "DRIVING";
            void Row(string what, string where, string blurb) =>
                list.Add(new SettingItem { name = what, value = () => where, blurb = blurb, page = page, apply = () => { } });
            bool pizza = Edition.HasCareer && PizzaHold.On;
            const string back = "Cockpit view: the driver turns round and looks back past the seat.";
            const string hold = "With pizzas on the seat: keeps a hand on the boxes. Meanwhile no shifting and no e-brake with a manual gearbox.";
            switch (tab)
            {
                case 0:
                    Row("STEER", "LEFT STICK", "");
                    Row("GAS / BRAKE", "RT / LT", "R2 and L2 on a PlayStation pad.");
                    Row("SHIFT UP / DOWN", "RB / LB", "The first shift by hand takes the gearbox over; M on a keyboard gives it back to the automatic.");
                    Row("E-BRAKE", "B / CIRCLE", "");
                    Row("LOOK AROUND", "RIGHT STICK", "Cockpit view: left, right, up and down. Let go and the driver looks at the road.");
                    Row("LOOK BACK", "PRESS RIGHT STICK", back + " Or keep the stick fully over.");
                    if (pizza) Row("HOLD PIZZA", "HOLD A / CROSS", hold);
                    page = "THE REST";
                    Row("CAMERA", "Y / TRIANGLE", "Changes the view.");
                    Row("RESET CAR", "X / SQUARE", "Puts the car back on the road. BACK / SHARE does it as well.");
                    if (CarParts.On) Row("HOOD, TRUNK, DOORS", "D-PAD DOWN", "Parked: opens them in turn; hold it to shut them all.");
                    Row("SKIP SONG", "D-PAD RIGHT", "");
                    Row("MENU", "START", "");
                    break;
                case 1:
                    Row("STEER", "A / D", "Or the arrow keys.");
                    Row("GAS / BRAKE", "W / S", "Or the arrow keys.");
                    Row("SHIFT UP / DOWN", "E / Q", "The first shift by hand takes the gearbox over; M gives it back to the automatic.");
                    Row("E-BRAKE", "SPACE", "");
                    Row("LOOK AROUND", MouseLookPrefs.On ? "MOVE MOUSE" : "DRAG MOUSE", "Cockpit view, any direction; turn on past the side window to look back. MOUSE LOOK is one page back.");
                    if (pizza) Row("HOLD PIZZA", "H / RIGHT MOUSE", hold);
                    page = "THE REST";
                    Row("CAMERA", "C", "Changes the view; 1 to 6 pick one.");
                    Row("RESET CAR", "R", "Puts the car back on the road.");
                    if (CarParts.On) Row("HOOD, TRUNK, DOORS", "O", "Parked: opens them in turn; hold it to shut them all.");
                    Row("SKIP SONG", "N", "");
                    Row("MENU", "ESC", "");
                    break;
                default:
                    Row("STEER", "THE WHEEL", "");
                    Row("GAS / BRAKE", "THE PEDALS", "");
                    Row("SHIFT UP / DOWN", "FLICK THE KNOB", "The first shift by hand takes the gearbox over.");
                    Row("E-BRAKE", "THE LEVER", "");
                    Row("LOOK AROUND", "SLIDE A FINGER", "Cockpit view: anywhere beside the controls, any direction; further round to look back.");
                    if (pizza) Row("HOLD PIZZA", "TAP HOLD PIZZA", hold + " Tap again to let go.");
                    break;
            }
            return list;
        }
    }
}
