using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE HOUSE MENU (owner, 2026-12-13): INVENTORY, COMPUTER and PHONE.
    ///
    /// "I would like the player to be able to navigate locations on the city
    /// map. clicking on the location will open a website. My target for the
    /// computer is 90s aesthetic (Windoors 98, with a door shape instead of a
    /// window). Logging into LOL (instead of AOL) dial-up internet. The
    /// services available in town can list their available inventory, pricing,
    /// (dealerships, junkyard) but scheduling is done by calling on phone (text
    /// menu options, no voice). Car Clubs and Events have their own websites.
    /// Like Final Fantasy 2, you only gain access to them once you learn about
    /// them, you don't get to type in the url."
    ///
    /// So: the COMPUTER is a desktop drawn here (grey bevelled windows, a
    /// taskbar, a door for a logo), a short dial-up once a play session, then
    /// the city map in a browser window with one marker per place the player
    /// KNOWS (Places). A marker opens the place's web page: stock and prices
    /// from the game's own data, a phone number, a CALL button. A page sells
    /// and books nothing. The PHONE lists the numbers the player knows; a
    /// number answers with numbered options, and each option is a booking the
    /// game already had (an event sign-up, an inspection, a club invitation)
    /// or the desk page that takes the order (the yard, the mechanic, the
    /// classifieds). Nothing here has a price or a rule of its own.
    ///
    /// Every control is a button in page order, so a pad walks them; the map's
    /// markers are for a mouse or a finger and the list beside the map is the
    /// same places in the same numbers for a pad.
    /// </summary>
    public partial class LifeHomeScreen
    {
        // ---- state ----
        /// <summary>"map" or "site" (a place's web page).</summary>
        string pcView = "map";
        string pcPlace = "";
        /// <summary>The number dialled, or empty for the list of numbers.</summary>
        string phonePlace = "";
        /// <summary>"computer" when the call was made from a web page's CALL button.</summary>
        string phoneFrom = "";
        /// <summary>What the other end said last.</summary>
        string phoneSaid = "";
        /// <summary>The page a phone option / the inventory opened: BACK from it returns there.</summary>
        string phoneDoor = "", invDoor = "";
        /// <summary>Dialled in already this play session (a static: it outlives a scene load).</summary>
        public static bool PcOnline;
        float pcDialStart = -1f;
        int pcDialStep;
        const float PcDialStepSeconds = 1.3f;
        RectTransform pcTaskbar, pcFrame, pcPaper;
        /// <summary>How much of the body's foot the page gave away (the taskbar).</summary>
        float bodyBottomInset;
        bool homeMenuBuilt;
        readonly List<UnityEngine.Events.UnityAction> phoneActs = new List<UnityEngine.Events.UnityAction>();
        UnityEngine.Events.UnityAction phoneZero;

        // ---- the 1990s desktop's colours: its own look, inside the computer only ----
        static readonly Color PcDesk = new Color(0f, 0.50f, 0.50f, 1f);
        static readonly Color PcFace = new Color(0.753f, 0.753f, 0.753f, 1f);
        static readonly Color PcShade = new Color(0.50f, 0.50f, 0.50f, 1f);
        static readonly Color PcDark = new Color(0.05f, 0.05f, 0.05f, 1f);
        static readonly Color PcNavy = new Color(0f, 0f, 0.50f, 1f);
        static readonly Color PcInk = new Color(0.04f, 0.04f, 0.04f, 1f);
        const float PcTaskH = 36f;

        // =================== shared plumbing ===================

        /// <summary>Before every rebuild: the taskbar goes, the body is whole again.</summary>
        void HomePcReset()
        {
            if (pcTaskbar != null) KillNow(pcTaskbar);
            pcTaskbar = null; pcFrame = null; pcPaper = null;
            bodyBottomInset = 0f;
            phoneActs.Clear();
            phoneZero = null;
            // A door only holds while the player is behind it.
            if (System.Array.IndexOf(tabIds, tab) >= 0)
            {
                if (tab != "phone") phoneDoor = "";
                if (tab != "inventory") invDoor = "";
                HomeCalls.TaxiVisitOrd = -1;   // back in the house: the cab's visit is over
            }
        }

        /// <summary>The car the tow truck's number is talking about.</summary>
        string towCarId = "";

        /// <summary>Where BACK goes under the house menu, or null for the table's answer.</summary>
        string HomeParentOf(string t)
        {
            if (!HomeMenu.On) return null;
            if (!string.IsNullOrEmpty(phoneDoor) && t == phoneDoor) return "phone";
            if (!string.IsNullOrEmpty(invDoor) && t == invDoor) return "inventory";
            // The paper's two pages: the paper is on the computer, its desks on the phone.
            if (t == "market" || t == "junkyard") return "phone";
            if (t == "wheels" || t == "parts") return "inventory";
            return null;
        }

        /// <summary>B / Escape / BACK inside the computer and the phone. True when it was theirs.</summary>
        bool HomePcBack()
        {
            if (tab == "computer" && pcView == "site") { pcView = "map"; Rebuild(); return true; }
            if (tab == "phone" && !string.IsNullOrEmpty(phonePlace))
            {
                if (phoneFrom == "computer") PhoneBackToPage(); else PhoneHangUp();
                return true;
            }
            return false;
        }

        /// <summary>
        /// Every frame from Update: the LAB row flipped under the page, a place
        /// just heard about, the dial-up's steps and its "any button", and the
        /// phone's number keys. True when the frame's input was used here.
        /// </summary>
        bool TickHomePC()
        {
            if (homeMenuBuilt != HomeMenu.On)
            {
                if (tab == "news" || tab == "wheels" || tab == "inventory" || tab == "computer" || tab == "phone")
                    tab = "main";
                Relayout();
                return true;
            }
            if (!string.IsNullOrEmpty(Places.lastHeard) && statusText == null)
            {
                string heard = Places.lastHeard;
                Places.lastHeard = null;
                Toast(heard);
            }
            if (!HomeMenu.On) return false;

            if (tab == "computer" && !PcOnline)
            {
                if (pcDialStart < 0f) pcDialStart = Time.unscaledTime;
                float t = Time.unscaledTime - pcDialStart;
                bool skip = t > 0.35f && AnyPress();
                int step = (int)(t / PcDialStepSeconds);
                if (skip || step >= 3) { PcFinishDial(); return skip; }
                if (step != pcDialStep) { pcDialStep = step; Rebuild(); }
                return false;
            }

            var kb = Keyboard.current;
            if (tab == "phone" && kb != null && !string.IsNullOrEmpty(phonePlace))
            {
                for (int d = 0; d <= 9; d++)
                {
                    if (!DigitPressed(kb, d)) continue;
                    var act = d == 0 ? phoneZero : d - 1 < phoneActs.Count ? phoneActs[d - 1] : null;
                    if (act == null) continue;
                    act.Invoke();
                    return true;
                }
            }
            return false;
        }

        static bool DigitPressed(Keyboard kb, int d)
        {
            switch (d)
            {
                case 0: return kb.digit0Key.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame;
                case 1: return kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame;
                case 2: return kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame;
                case 3: return kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame;
                case 4: return kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame;
                case 5: return kb.digit5Key.wasPressedThisFrame || kb.numpad5Key.wasPressedThisFrame;
                case 6: return kb.digit6Key.wasPressedThisFrame || kb.numpad6Key.wasPressedThisFrame;
                case 7: return kb.digit7Key.wasPressedThisFrame || kb.numpad7Key.wasPressedThisFrame;
                case 8: return kb.digit8Key.wasPressedThisFrame || kb.numpad8Key.wasPressedThisFrame;
                default: return kb.digit9Key.wasPressedThisFrame || kb.numpad9Key.wasPressedThisFrame;
            }
        }

        /// <summary>Any button: a key, a pad's face buttons or START, a click, a tap.</summary>
        static bool AnyPress()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame) return true;
            var pad = Gamepad.current;
            if (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame ||
                                pad.buttonWest.wasPressedThisFrame || pad.buttonNorth.wasPressedThisFrame ||
                                pad.startButton.wasPressedThisFrame)) return true;
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) return true;
            var ts = Touchscreen.current;
            return ts != null && ts.primaryTouch.press.wasPressedThisFrame;
        }

        // =================== INVENTORY ===================

        /// <summary>
        /// Everything stored at the house: the parts shelf, the wheel rack and
        /// the tools (and the tape shelf). Each is the page the game already
        /// had, reached from here; BACK from one returns here.
        /// </summary>
        void BuildInventory()
        {
            float y = -16f;
            PageHeader(ref y, "INVENTORY");
            MenuKit.Label(body, "Everything stored at the house: parts, wheels and tools.", MenuKit.Tiny,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Dim, ColW, height: 24f);
            y -= 34f;

            float w = Mathf.Min(ColW, 560f);
            float x = MenuKit.ColLeft(ColL, w);
            int parts = S.partsShelf != null ? S.partsShelf.Count : 0;
            int tools = 0;
            foreach (var t in Toolbox.All) if (Toolbox.Owned(S, t.id)) tools++;

            void Door(string label, string page, System.Action before)
            {
                MenuKit.Button(body, label, new Vector2(0.5f, 1f), new Vector2(x, y), new Vector2(w, 50f),
                    () => { before?.Invoke(); invDoor = page; tab = page; Rebuild(); }, 18);
                y -= 58f;
            }
            Door("STORED PARTS (" + parts + "/" + Spares.Capacity + ")", "parts", () => spareSellArmed = "");
            Door("STORED WHEELS (" + S.wheelRack.Count + ")", "wheels",
                () => { wheelTargetId = S.activeCar; wheelsFromInspect = false; });
            Door("TOOLBOX (" + tools + " OF " + Toolbox.All.Length + " TOOLS)", "toolbox", () => garageCarId = S.activeCar);
            if (Tapes.Enabled) Door("TAPE SHELF", "tapes", null);

            // What is there, at a glance: the first few of each, the rest behind the doors.
            y -= 6f;
            void Head(string s)
            {
                MenuKit.Label(body, s, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                    TextAnchor.MiddleLeft, MenuKit.Accent, ColW, height: 24f, bold: true);
                y -= 26f;
            }
            void Line(string s)
            {
                MenuKit.FitOneLine(MenuKit.Label(body, "   " + s, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                    TextAnchor.MiddleLeft, Color.white, ColW, height: 24f), ColW);
                y -= 24f;
            }
            Head("ON THE PARTS SHELF");
            if (parts == 0) Line("nothing yet - a part bought for no car goes here");
            for (int i = 0; i < parts && i < 5; i++) Line(SpareHead(S.partsShelf[i]));
            if (parts > 5) Line("... and " + (parts - 5) + " more");
            y -= 6f;
            Head("TOOLS");
            foreach (var t in Toolbox.All) if (Toolbox.Owned(S, t.id)) Line(t.name);
        }

        // =================== the desktop's drawing kit ===================

        /// <summary>A flat rect by its LEFT edge and its TOP, in the parent's own
        /// top-centre coordinates (the body's, unless said). Never a click target.</summary>
        static RectTransform PcRect(Transform parent, string name, float left, float top, float w, float h, Color bg)
        {
            var rt = MenuKit.Rect(parent, name, new Vector2(0.5f, 1f), new Vector2(0f, 1f),
                new Vector2(left, top), new Vector2(w, h), bg);
            rt.GetComponent<Image>().raycastTarget = false;
            return rt;
        }

        static void PcEdge(RectTransform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = aMin; rt.anchorMax = aMax;
            rt.offsetMin = oMin; rt.offsetMax = oMax;
        }

        /// <summary>The 1990s bevel: light from the top left. Raised for a
        /// window or a button, sunken for a field.</summary>
        static void PcBevel(RectTransform rt, bool raised, float t = 2f)
        {
            Color hi = raised ? Color.white : PcShade, lo = raised ? PcDark : Color.white;
            PcEdge(rt, "BevelT", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -t), Vector2.zero, hi);
            PcEdge(rt, "BevelL", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(t, 0f), hi);
            PcEdge(rt, "BevelB", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, t), lo);
            PcEdge(rt, "BevelR", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-t, 0f), Vector2.zero, lo);
        }

        /// <summary>Type on the desktop: the menu's font without its black
        /// outline (black type in a black outline fills in).</summary>
        Text PcText(string s, int size, float left, float top, float w, float h, Color ink,
                    TextAnchor align = TextAnchor.MiddleLeft, bool bold = false, Transform parent = null)
        {
            var t = MenuKit.Label(parent != null ? parent : body, s, size, new Vector2(0.5f, 1f),
                new Vector2(align == TextAnchor.MiddleRight ? left + w : align == TextAnchor.MiddleCenter ? left + w * 0.5f : left, top),
                align, ink, w, h, bold);
            var ol = t.GetComponent<Outline>();
            if (ol != null) ol.enabled = false;
            return t;
        }

        /// <summary>A wrapped paragraph on the desktop; moves y down by what it took.</summary>
        void PcPara(string s, int size, float left, ref float y, float w, Color ink, bool bold = false)
        {
            var t = MenuKit.Para(body, s, size, new Vector2(0.5f, 1f), new Vector2(left, y), out float used,
                TextAnchor.UpperLeft, ink, w, bold);
            var ol = t.GetComponent<Outline>();
            if (ol != null) ol.enabled = false;
            y -= used + 6f;
        }

        /// <summary>A grey bevelled button, by its left edge and top.</summary>
        Button PcButton(string label, float left, float top, float w, float h,
                        UnityEngine.Events.UnityAction act, int size = 20, Color? face = null, Color? ink = null)
        {
            var b = MenuKit.Button(body, label, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(left, w), top),
                new Vector2(w, h), act, size, face ?? PcFace);
            var t = b.GetComponentInChildren<Text>();
            if (t != null)
            {
                t.color = act != null ? (ink ?? PcInk) : PcShade;
                var ol = t.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                if (w >= 60f) MenuKit.FitOneLine(t, w - 16f);
            }
            var edge = b.transform.Find("Edge");
            if (edge != null) edge.gameObject.SetActive(false);
            PcBevel((RectTransform)b.transform, true);
            return b;
        }

        /// <summary>The logo: a door, not a window. A leaf in its frame, two
        /// panels and a knob.</summary>
        static void PcDoor(Transform parent, float left, float top, float h)
        {
            float w = Mathf.Round(h * 0.64f);
            PcRect(parent, "DoorFrame", left, top, w, h, new Color(0.16f, 0.09f, 0.03f, 1f));
            PcRect(parent, "DoorLeaf", left + 2f, top - 2f, w - 4f, h - 2f, new Color(0.84f, 0.53f, 0.16f, 1f));
            float pw = w - 8f, ph = (h - 10f) * 0.5f;
            if (pw >= 3f && ph >= 3f)
            {
                PcRect(parent, "DoorPanelA", left + 4f, top - 4f, pw, ph, new Color(0.66f, 0.38f, 0.10f, 1f));
                PcRect(parent, "DoorPanelB", left + 4f, top - 6f - ph, pw, ph, new Color(0.66f, 0.38f, 0.10f, 1f));
            }
            PcRect(parent, "DoorKnob", left + w - 6f, top - h * 0.52f, 3f, 3f, new Color(1f, 0.92f, 0.30f, 1f));
        }

        /// <summary>A window: the frame, the navy title bar with the door on it,
        /// a close box when there is somewhere to close to. Returns the y under
        /// the title bar. The frame is sized again by <see cref="PcWindowEnd"/>
        /// once the page knows how long it ran.</summary>
        float PcWindow(string title, float left, float top, float w, float h, UnityEngine.Events.UnityAction close)
        {
            pcFrame = PcRect(body, "PcWindow", left, top, w, h, PcFace);
            PcBevel(pcFrame, true, 3f);
            PcRect(body, "PcTitleBar", left + 5f, top - 5f, w - 10f, 32f, PcNavy);
            PcDoor(body, left + 12f, top - 9f, 24f);
            float tw = w - 10f - 40f - (close != null ? 40f : 8f);
            MenuKit.FitOneLine(PcText(title, 20, left + 38f, top - 5f, tw, 32f, Color.white, bold: true), tw);
            if (close != null) PcButton("X", left + w - 5f - 32f, top - 8f, 28f, 26f, close);
            return top - 5f - 32f - 6f;
        }

        /// <summary>The window (and its page) run down to <paramref name="bottom"/>.</summary>
        void PcWindowEnd(float bottom)
        {
            if (pcFrame != null)
                pcFrame.sizeDelta = new Vector2(pcFrame.sizeDelta.x, pcFrame.anchoredPosition.y - bottom);
            if (pcPaper != null)
                pcPaper.sizeDelta = new Vector2(pcPaper.sizeDelta.x, pcPaper.anchoredPosition.y - bottom - 8f);
        }

        /// <summary>The desktop under the page and the taskbar along the foot of
        /// the screen: START with the door, the running window, the block of
        /// the day where the clock would be.</summary>
        void PcDesktop(string task)
        {
            bodyBottomInset = PcTaskH;
            bodyViewport.offsetMin = new Vector2(bodyViewport.offsetMin.x, PcTaskH);
            var back = bodyViewport.GetComponent<Image>();
            if (back != null) back.color = PcDesk;

            pcTaskbar = MenuKit.Stretch(canvas.transform, "PcTaskbar", new Vector2(0f, 0f), new Vector2(1f, 0f),
                0f, 0f, 0f, PcTaskH, PcFace);
            PcBevel(pcTaskbar, true);
            RectTransform Cell(string name, Vector2 anchor, float x, float w, bool raised)
            {
                var rt = MenuKit.Rect(pcTaskbar, name, anchor, new Vector2(anchor.x, 0.5f), new Vector2(x, 0f),
                    new Vector2(w, PcTaskH - 8f), PcFace);
                rt.GetComponent<Image>().raycastTarget = false;
                PcBevel(rt, raised);
                return rt;
            }
            Text Word(RectTransform cell, string s, float pad, bool bold)
            {
                var t = MenuKit.Label(cell, s, 20, new Vector2(0f, 0.5f), new Vector2(pad, 0f), TextAnchor.MiddleLeft,
                    PcInk, cell.sizeDelta.x - pad - 6f, PcTaskH - 8f, bold);
                var ol = t.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                MenuKit.FitOneLine(t, cell.sizeDelta.x - pad - 6f);
                return t;
            }
            var start = Cell("PcStart", new Vector2(0f, 0.5f), 4f, 104f, true);
            PcDoor(start, -104f * 0.5f + 8f, -3f, 22f);
            Word(start, "Start", 30f, true);
            float trayW = 150f;
            float taskW = Mathf.Min(420f, MenuKit.HalfWidth * 2f - 104f - trayW - 24f);
            var run = Cell("PcTask", new Vector2(0f, 0.5f), 114f, taskW, false);
            Word(run, task, 8f, true);
            var tray = Cell("PcTray", new Vector2(1f, 0.5f), -4f, trayW, false);
            Word(tray, (PcOnline ? "LOL  " : "") + LifeRules.SlotNames[Mathf.Clamp(S.slotIndex, 0, LifeRules.SlotCount - 1)], 8f, false);
        }

        // =================== COMPUTER ===================

        void BuildComputer()
        {
            if (!PcOnline) { BuildPcDial(); return; }
            var p = pcView == "site" ? Places.ById(pcPlace) : null;
            if (p != null && Places.IsKnown(S, p)) BuildPcSite(p);
            else { pcView = "map"; BuildPcMap(); }
        }

        void PcFinishDial()
        {
            PcOnline = true;
            pcDialStart = -1f;
            pcDialStep = 0;
            Rebuild();
        }

        /// <summary>
        /// LOL, the dial-up: three steps in about four seconds, once a play
        /// session, and any button skips it. No password: the box remembers.
        /// </summary>
        void BuildPcDial()
        {
            PcDesktop("Connect To LOL");
            float H = BodyH - PcTaskH;
            float w = Mathf.Min(ColW, 640f), h = Mathf.Min(H - 16f, 296f);
            float left = -w * 0.5f, top = -Mathf.Max(8f, (H - h) * 0.5f);
            float y = PcWindow("Connect To LOL", left, top, w, h, null);
            float x0 = left + 20f, cw = w - 40f;

            PcText("LOL", 44, x0, y, 110f, 52f, PcNavy, bold: true);
            PcText("dial-up internet", 22, x0 + 116f, y + 2f, cw - 116f, 28f, PcInk, bold: true);
            MenuKit.FitOneLine(PcText("Charlotte, N.C.  ·  28,800 bps", 20, x0 + 116f, y - 26f, cw - 116f, 24f, PcShade), cw - 116f);
            y -= 62f;

            string[] steps = { "1  DIALLING", "2  HANDSHAKE", "3  ON LINE" };
            float gap = 10f, bw = (cw - gap * 2f) / 3f, bh = Mathf.Clamp(h - 250f, 40f, 70f);
            for (int i = 0; i < 3; i++)
            {
                bool lit = pcDialStep >= i;
                var box = PcRect(body, "PcStep" + i, x0 + i * (bw + gap), y, bw, bh, lit ? new Color(1f, 0.95f, 0.55f, 1f) : Color.white);
                PcBevel(box, false);
                MenuKit.FitOneLine(PcText(steps[i], 20, x0 + i * (bw + gap) + 4f, y, bw - 8f, bh, lit ? PcInk : PcShade,
                    TextAnchor.MiddleCenter, lit), bw - 8f);
            }
            y -= bh + 12f;
            string status = pcDialStep <= 0 ? "Dialling 555-0100"
                : pcDialStep == 1 ? "The modem is talking"
                : "Password saved. Signing on";
            MenuKit.FitOneLine(PcText(status, 20, x0, y, cw, 26f, PcInk), cw);
            y -= 36f;
            float sw = Mathf.Min(cw, 360f);
            PcButton("SKIP  (ANY BUTTON)", left + (w - sw) * 0.5f, y, sw, 44f, PcFinishDial);
            y -= 44f;
            PcWindowEnd(y - 16f);
        }

        void OpenSite(Place p)
        {
            if (p == null) return;
            pcView = "site";
            pcPlace = p.id;
            tab = "computer";
            Rebuild();
        }

        static Color MarkerColor(PlaceKind k)
        {
            switch (k)
            {
                case PlaceKind.Paper: return new Color(0.95f, 0.95f, 0.95f, 1f);
                case PlaceKind.Dealer: return new Color(0.45f, 0.70f, 1f, 1f);
                case PlaceKind.Junkyard: return new Color(1f, 0.62f, 0.25f, 1f);
                case PlaceKind.Mechanic: return new Color(1f, 0.45f, 0.42f, 1f);
                case PlaceKind.Paint: return new Color(0.88f, 0.55f, 1f, 1f);
                case PlaceKind.Club: return new Color(0.50f, 0.95f, 0.55f, 1f);
                case PlaceKind.Event: return new Color(1f, 0.90f, 0.30f, 1f);
                case PlaceKind.Tow: return new Color(0.86f, 0.80f, 0.58f, 1f);
                case PlaceKind.Taxi: return new Color(0.45f, 0.95f, 0.95f, 1f);
                default: return new Color(0.70f, 0.70f, 0.70f, 1f);
            }
        }

        /// <summary>
        /// The city map in the browser: the game's own picture of Charlotte's
        /// roads (CityMapTiles: the whole-city map the race cards stand on),
        /// one numbered marker per place the player knows, and the same places
        /// as a numbered list beside it. A place nobody has named is simply not
        /// there. The map is as wide as the window lets it be, so a wide screen
        /// sees the middle band of the city; every place's spot is inside the
        /// band the widest phone shows.
        /// </summary>
        void BuildPcMap()
        {
            PcDesktop("LOL Navigator");
            var known = Places.Known(S);
            float H = BodyH - PcTaskH;
            float left = ColL, w = ColW, top = -6f, h = H - 12f;
            float y = PcWindow("LOL Navigator - Charlotte City Map", left, top, w, h, null);
            float x0 = left + 10f, cw = w - 20f;

            // The location line: something to read, nothing to type in.
            var loc = PcRect(body, "PcLocation", x0, y, cw, 28f, Color.white);
            PcBevel(loc, false);
            MenuKit.FitOneLine(PcText("Location:  lol://maps/charlotte      " + known.Count + " places you know", 20,
                x0 + 8f, y, cw - 16f, 28f, PcInk), cw - 16f);
            y -= 34f;

            const float RowH = 40f, RowStep = 42f;   // a finger's row, as the game's own lists are
            float areaTop = y, areaH = Mathf.Max(160f, areaTop - (top - h + 8f));
            float listW = Mathf.Clamp(cw * 0.36f, 324f, 380f);
            float mapW = cw - listW - 10f;

            // ---- the map ----
            var frame = PcRect(body, "PcMap", x0, areaTop, mapW, areaH, new Color(0.09f, 0.10f, 0.11f, 1f));
            frame.gameObject.AddComponent<RectMask2D>();
            float side = Mathf.Max(mapW, areaH);
            var sqGo = new GameObject("PcMapSquare", typeof(RectTransform));
            sqGo.transform.SetParent(frame, false);
            var sq = (RectTransform)sqGo.transform;
            sq.anchorMin = sq.anchorMax = sq.pivot = new Vector2(0.5f, 0.5f);
            sq.anchoredPosition = Vector2.zero;
            sq.sizeDelta = new Vector2(side, side);
            if (CityMapTiles.Enabled)
            {
                float screenH = MenuKit.ScreenSizeOverride.y > 0f ? MenuKit.ScreenSizeOverride.y : Screen.height;
                CityMapTiles.BeginCard();
                CityMapTiles.Place(sq, CityMapTiles.CityCentre, CityMapTiles.CitySpan,
                    side * screenH / Mathf.Max(1f, MenuKit.DesignHeight));
            }
            else
            {
                // A build without the baked map: the small picture of the city's roads.
                var thumb = Resources.Load<Texture2D>("charlotte_thumb");
                if (thumb != null)
                {
                    var tg = new GameObject("PcMapThumb", typeof(RectTransform));
                    tg.transform.SetParent(sq, false);
                    var ri = tg.AddComponent<RawImage>();
                    ri.texture = thumb;
                    ri.raycastTarget = false;
                    ri.color = new Color(0.85f, 0.85f, 0.85f, 1f);
                    ri.rectTransform.anchorMin = Vector2.zero; ri.rectTransform.anchorMax = Vector2.one;
                    ri.rectTransform.offsetMin = ri.rectTransform.offsetMax = Vector2.zero;
                }
            }
            // A marker is at most 5.5% of the map across: the spots are set 6% apart or more.
            float Mark = Mathf.Clamp(side * 0.055f, 30f, 36f);
            for (int i = 0; i < known.Count; i++)
            {
                var p = known[i];
                var m = MenuKit.Rect(sq, "PcMarker_" + p.id, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2((p.at.x - 0.5f) * side, (p.at.y - 0.5f) * side), new Vector2(Mark, Mark), MarkerColor(p.kind));
                PcBevel(m, true);
                // A finger's target, wider than the marker where its neighbours leave room.
                float reach = Mathf.Max(0f, (Mathf.Min(48f, side * 0.06f) - Mark) * 0.5f);
                m.GetComponent<Image>().raycastPadding = new Vector4(-reach, -reach, -reach, -reach);
                var num = MenuKit.Label(m, (i + 1).ToString(), 20, new Vector2(0.5f, 0.5f), Vector2.zero,
                    TextAnchor.MiddleCenter, PcInk, Mark, Mark, bold: true);
                var ol = num.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                var captured = p;
                m.gameObject.AddComponent<PcClick>().act = () => OpenSite(captured);
            }
            PcBevel(frame, false);

            // ---- the same places, as a list a pad can walk ----
            float lx = x0 + mapW + 10f, ly = areaTop;
            PcText("PLACES YOU KNOW", 20, lx, ly, listW, 26f, PcInk, bold: true);
            ly -= 28f;
            for (int i = 0; i < known.Count; i++)
            {
                var p = known[i];
                var captured = p;
                var b = PcButton((i + 1) + "  " + p.name, lx, ly, listW, RowH, () => OpenSite(captured));
                b.gameObject.name = "Btn_place_" + p.id;
                var sw = PcRect(b.transform, "Swatch", -listW * 0.5f + 4f, -5f, 8f, RowH - 10f, MarkerColor(p.kind));
                sw.SetAsFirstSibling();
                ly -= RowStep;
            }
            PcWindowEnd(Mathf.Min(top - h, ly - 6f));
        }

        // ---- a web page ----

        /// <summary>A 1990s table: a coloured head, striped rows, one line a cell.</summary>
        void PcTable(ref float y, float x0, float cw, string[] head, float[] frac, List<string[]> rows,
                     Color headBg, string empty)
        {
            const float RowH = 28f;
            PcRect(body, "PcTh", x0, y, cw, RowH, headBg);
            float cx = x0;
            for (int c = 0; c < head.Length; c++)
            {
                float colW = cw * frac[c];
                MenuKit.FitOneLine(PcText(head[c], 20, cx + 6f, y, colW - 10f, RowH, Color.white, bold: true), colW - 10f);
                cx += colW;
            }
            y -= RowH;
            if (rows.Count == 0)
            {
                PcRect(body, "PcTr", x0, y, cw, RowH, Color.white);
                MenuKit.FitOneLine(PcText(empty, 20, x0 + 6f, y, cw - 12f, RowH, PcShade), cw - 12f);
                y -= RowH;
            }
            for (int r = 0; r < rows.Count; r++)
            {
                PcRect(body, "PcTr", x0, y, cw, RowH, r % 2 == 0 ? Color.white : new Color(0.90f, 0.92f, 0.96f, 1f));
                cx = x0;
                for (int c = 0; c < head.Length && c < rows[r].Length; c++)
                {
                    float colW = cw * frac[c];
                    MenuKit.FitOneLine(PcText(rows[r][c] ?? "", 20, cx + 6f, y, colW - 10f, RowH, PcInk), colW - 10f);
                    cx += colW;
                }
                y -= RowH;
            }
            y -= 12f;
        }

        void PcCall(Place p)
        {
            phonePlace = p.id;
            phoneFrom = "computer";
            phoneSaid = "";
            tab = "phone";
            Rebuild();
        }

        /// <summary>
        /// A place's web page: its name on a banner, what it has and what it
        /// costs out of the game's own data, its number, CALL. Nothing on it
        /// is bought or booked: CALL goes to the phone with this number
        /// dialled, and the phone comes back here.
        /// </summary>
        void BuildPcSite(Place p)
        {
            PcDesktop(p.name);
            float H = BodyH - PcTaskH;
            float left = ColL, w = ColW, top = -6f;
            UnityEngine.Events.UnityAction toMap = () => { pcView = "map"; Rebuild(); };
            float y = PcWindow(p.name + " - LOL Navigator", left, top, w, H - 12f, toMap);
            float x0 = left + 10f, cw = w - 20f;

            // The bar: back to the map, CALL, and the address to read (never to type).
            float bw = Mathf.Min(170f, cw * 0.22f), cb = Mathf.Min(250f, cw * 0.32f);
            PcButton("< MAP", x0, y, bw, 40f, toMap);
            PcButton("CALL  " + p.phone, x0 + bw + 8f, y, cb, 40f, () => PcCall(p), 20, new Color(1f, 0.93f, 0.45f, 1f));
            float lw = cw - bw - cb - 24f;
            if (lw > 120f)
            {
                var loc = PcRect(body, "PcLocation", x0 + bw + cb + 16f, y - 5f, lw, 30f, Color.white);
                PcBevel(loc, false);
                MenuKit.FitOneLine(PcText("lol://www." + p.site + ".lol/", 20, x0 + bw + cb + 24f, y - 5f, lw - 16f, 30f, PcInk), lw - 16f);
            }
            y -= 48f;

            Color paper = Color.white, ink = PcInk, bannerBg = PcNavy, bannerInk = Color.white;
            switch (p.kind)
            {
                case PlaceKind.Junkyard: paper = new Color(1f, 0.98f, 0.80f, 1f); bannerBg = PcDark; bannerInk = new Color(1f, 0.88f, 0.20f, 1f); break;
                case PlaceKind.Paper: paper = new Color(0.96f, 0.94f, 0.88f, 1f); bannerBg = new Color(0.96f, 0.94f, 0.88f, 1f); bannerInk = PcInk; break;
                case PlaceKind.Mechanic: paper = new Color(0.90f, 0.90f, 0.90f, 1f); bannerBg = new Color(0.55f, 0.08f, 0.06f, 1f); break;
                case PlaceKind.Paint: paper = new Color(1f, 0.93f, 1f, 1f); bannerBg = new Color(0.45f, 0.10f, 0.55f, 1f); break;
                case PlaceKind.Club: paper = new Color(0.92f, 1f, 0.92f, 1f); bannerBg = new Color(0.05f, 0.30f, 0.10f, 1f); bannerInk = new Color(1f, 0.95f, 0.50f, 1f); break;
                case PlaceKind.Event: bannerBg = p.ev != null ? p.ev.color : PcNavy; break;
                case PlaceKind.Hidden: paper = new Color(0.82f, 0.82f, 0.82f, 1f); bannerBg = PcDark; bannerInk = new Color(0.45f, 1f, 0.50f, 1f); break;
                case PlaceKind.Tow: paper = new Color(0.95f, 0.93f, 0.86f, 1f); bannerBg = new Color(0.62f, 0.24f, 0.04f, 1f); break;
                case PlaceKind.Taxi: paper = new Color(1f, 0.98f, 0.86f, 1f); bannerBg = new Color(1f, 0.84f, 0.10f, 1f); bannerInk = PcInk; break;
            }
            pcPaper = PcRect(body, "PcPaper", x0, y, cw, 100f, paper);
            PcBevel(pcPaper, false);
            float px = x0 + 14f, pw = cw - 28f;
            y -= 12f;
            PcRect(body, "PcBanner", px, y, pw, 54f, bannerBg);
            MenuKit.FitOneLine(PcText(p.name, 32, px + 12f, y, pw - 24f, 54f, bannerInk, bold: true), pw - 24f);
            y -= 62f;
            PcPara(p.blurb, 20, px, ref y, pw, ink, bold: true);
            y -= 4f;

            switch (p.kind)
            {
                case PlaceKind.Junkyard: SiteJunkyard(ref y, px, pw); break;
                case PlaceKind.Dealer: SiteDealer(ref y, px, pw); break;
                case PlaceKind.Paper: SitePaper(ref y, px, pw); break;
                case PlaceKind.Mechanic: SiteMechanic(ref y, px, pw); break;
                case PlaceKind.Paint: SitePaint(ref y, px, pw); break;
                case PlaceKind.Club: SiteClub(ref y, px, pw, p.club); break;
                case PlaceKind.Event: SiteEvent(ref y, px, pw, p.ev); break;
                case PlaceKind.Tow: SiteTow(ref y, px, pw); break;
                case PlaceKind.Taxi: SiteTaxi(ref y, px, pw); break;
                default: PcPara("UNDER CONSTRUCTION. Come back later.", 20, px, ref y, pw, ink); break;
            }

            PcRect(body, "PcRule", px, y, pw, 2f, PcShade);
            y -= 10f;
            PcPara("To book, buy or ask: CALL " + p.phone + ". Nothing is sold on this page.", 20, px, ref y, pw, ink, bold: true);
            MenuKit.FitOneLine(PcText("You are visitor no. " + (1200 + (S.day * 37 + p.site.Length * 211) % 8800).ToString("000000"),
                20, px, y, pw, 26f, PcShade), pw);
            y -= 34f;
            PcButton("BACK TO THE MAP", px, y, Mathf.Min(pw, 300f), 42f, toMap);
            y -= 42f;
            PcWindowEnd(Mathf.Min(top - (H - 12f), y - 20f));
        }

        void SiteJunkyard(ref float y, float px, float pw)
        {
            var car = S.ActiveCar;
            var spec = car != null ? CarCatalog.Get(car.specId) : null;
            PcPara(car != null ? "Prices quoted for your " + car.displayName + ". A part that does not fit it is priced as a spare for your shelf."
                               : "No car on file: every part is priced as a spare for your shelf.", 20, px, ref y, pw, PcInk);
            for (int sh = 0; sh < Junkyard.ShelfNames.Length; sh++)
            {
                var shelf = (Junkyard.Shelf)sh;
                var parts = Junkyard.OnShelf(S, shelf);
                MenuKit.FitOneLine(PcText(Junkyard.ShelfNames[sh] + "  (" + parts.Count + "/" + Junkyard.SlotsOn(shelf) + ")", 20,
                    px, y, pw, 26f, PcInk, bold: true), pw);
                y -= 28f;
                var rows = new List<string[]>();
                foreach (var part in parts)
                {
                    var q = Junkyard.GetQuote(S, car, spec, part);
                    int days = Mathf.Max(0, part.expiresDay - S.day);
                    rows.Add(new[]
                    {
                        part.label, Junkyard.GradeWord(part.grade),
                        q.available ? MenuKit.Money(q.price) : MenuKit.Money(Junkyard.RackKeepPrice(part)) + " spare",
                        days + "d",
                    });
                }
                PcTable(ref y, px, pw, new[] { "PART", "GRADE", "PRICE", "LEFT" }, new[] { 0.50f, 0.18f, 0.20f, 0.12f },
                    rows, PcDark, "Picked clean. Something turns up.");
            }
        }

        void SiteDealer(ref float y, float px, float pw)
        {
            if (S.dealerLot.Count == 0) CarMarket.RefreshLot(S);
            for (int pass = 0; pass < 2; pass++)
            {
                bool wantNew = pass == 0;
                var rows = new List<string[]>();
                foreach (var l in S.dealerLot)
                    if (l.isNew == wantNew)
                        rows.Add(new[]
                        {
                            l.displayName, wantNew ? "delivery" : l.odoMiles.ToString("N0") + " mi",
                            wantNew ? "NEW" : l.cond.ToString(), MenuKit.Money(l.price),
                        });
                MenuKit.FitOneLine(PcText(wantNew ? "IN THE SHOWROOM - NEW" : "ON THE LOT - USED", 20, px, y, pw, 26f, PcInk, bold: true), pw);
                y -= 28f;
                PcTable(ref y, px, pw, new[] { "CAR", "MILES", "COND", "PRICE" }, new[] { 0.60f, 0.16f, 0.09f, 0.15f },
                    rows, PcNavy, "None this week.");
            }
            PcPara("Credit on file: " + S.creditScore + " (" + CarMarket.CreditTier(S.creditScore).name +
                   "). Finance is arranged on the lot.", 20, px, ref y, pw, PcInk);
        }

        void SitePaper(ref float y, float px, float pw)
        {
            void Head(ref float yy, string s)
            {
                MenuKit.FitOneLine(PcText(s, 20, px, yy, pw, 26f, PcInk, bold: true), pw);
                yy -= 28f;
            }
            void Line(ref float yy, string s)
            {
                MenuKit.FitOneLine(PcText(s, 20, px + 12f, yy, pw - 12f, 24f, PcInk), pw - 12f);
                yy -= 24f;
            }
            Head(ref y, "CLASSIFIEDS - CARS FOR SALE");
            var rows = new List<string[]>();
            if (S.newspaper != null)
                foreach (var l in S.newspaper)
                    rows.Add(new[] { l.displayName, l.odoMiles.ToString("N0") + " mi", l.cond.ToString(), MenuKit.Money(l.price) });
            PcTable(ref y, px, pw, new[] { "CAR", "MILES", "COND", "ASKING" }, new[] { 0.60f, 0.16f, 0.09f, 0.15f },
                rows, new Color(0.25f, 0.25f, 0.25f, 1f), "No cars this week.");

            Head(ref y, "MOTORING - the clubs");
            var clubWire = S.clubNews;
            if (clubWire != null && clubWire.Count > 0)
                for (int i = clubWire.Count - 1, shown = 0; i >= 0 && shown < 2; i--, shown++) Line(ref y, clubWire[i]);
            else Line(ref y, "Nothing filed this week.");
            y -= 6f;
            Head(ref y, "SPORT - off the street");
            var wire = S.blNews;
            if (wire != null && wire.Count > 0)
                for (int i = wire.Count - 1, shown = 0; i >= 0 && shown < 3; i--, shown++) Line(ref y, wire[i]);
            else Line(ref y, "Quiet week on the board.");
            y -= 6f;
            var wx = Seasons.At(S.day, TimeOfDay.ForSlot(S.slotIndex, S.day), "Charlotte");
            Head(ref y, "WEATHER");
            Line(ref y, Seasons.SkyLine(wx) + ", " + Seasons.Of(S.day).ToString().ToUpperInvariant());
            Line(ref y, Seasons.TempLine(wx, hiLo: true));
            y -= 8f;
        }

        void SiteMechanic(ref float y, float px, float pw)
        {
            var car = S.ActiveCar;
            var rows = new List<string[]>();
            if (car != null)
            {
                rows.Add(new[] { Inspection.ProLabel(Inspection.Pro.Mechanic), car.displayName,
                                 MenuKit.Money(Inspection.ProCost(car, Inspection.Pro.Mechanic)) });
            }
            PcTable(ref y, px, pw, new[] { "SERVICE", "FOR", "PRICE" }, new[] { 0.42f, 0.38f, 0.20f },
                rows, new Color(0.55f, 0.08f, 0.06f, 1f), "No car on file. Call with a car.");
            var jobs = new List<string[]>();
            if (S.pendingParts != null)
                foreach (var j in S.pendingParts)
                {
                    if (j == null || j.venue != CarWhere.VenueMechanic) continue;
                    var jc = S.FindCar(j.carId);
                    jobs.Add(new[] { j.label, jc != null ? jc.displayName : "", LifeRules.DateLabel(j.readyDay) });
                }
            MenuKit.FitOneLine(PcText("YOUR JOBS ON THE RAMP", 20, px, y, pw, 26f, PcInk, bold: true), pw);
            y -= 28f;
            PcTable(ref y, px, pw, new[] { "JOB", "CAR", "READY" }, new[] { 0.42f, 0.30f, 0.28f },
                jobs, new Color(0.55f, 0.08f, 0.06f, 1f), "Nothing of yours is in the shop.");
            PcPara("Repairs and servicing are quoted for the car, by phone.", 20, px, ref y, pw, PcInk);
        }

        void SitePaint(ref float y, float px, float pw)
        {
            var jobs = new List<string[]>();
            if (S.pendingParts != null)
                foreach (var j in S.pendingParts)
                {
                    if (j == null || j.venue != CarWhere.VenuePaint) continue;
                    var jc = S.FindCar(j.carId);
                    jobs.Add(new[] { j.label, jc != null ? jc.displayName : "", LifeRules.DateLabel(j.readyDay) });
                }
            MenuKit.FitOneLine(PcText("YOUR CARS IN THE BOOTH", 20, px, y, pw, 26f, PcInk, bold: true), pw);
            y -= 28f;
            PcTable(ref y, px, pw, new[] { "JOB", "CAR", "READY" }, new[] { 0.42f, 0.30f, 0.28f },
                jobs, new Color(0.45f, 0.10f, 0.55f, 1f), "Nothing of yours is in the booth.");
            PcPara("The colours and the price depend on the car. Call for the paint desk.", 20, px, ref y, pw, PcInk);
        }

        void SiteClub(ref float y, float px, float pw, ClubDef c)
        {
            if (c == null) return;
            var st = Clubs.StandingOf(S, c);
            int rank = Clubs.PlayerRank(S, c);
            string you = Clubs.IsMember(S, c) ? "MEMBER - #" + rank + " OF " + Clubs.BoardSize
                : st != null && st.invited ? "INVITED - call to accept"
                : c.elite ? "INVITATION ONLY" : "NOT A MEMBER - join at the meet";
            var rows = new List<string[]>
            {
                new[] { "CARS", c.rule },
                new[] { "MEETS", c.MeetWhen + ", " + CarMeets.PlaceName },
                new[] { "RACES", c.RaceWhen },
                new[] { "YOU", you },
            };
            PcTable(ref y, px, pw, new[] { "THE CLUB", "" }, new[] { 0.24f, 0.76f }, rows, new Color(0.05f, 0.30f, 0.10f, 1f), "");
            var board = Clubs.Board(S, c);
            if (board.Count > 0)
            {
                var top = new List<string[]>();
                for (int i = 0; i < board.Count && i < 5; i++)
                    top.Add(new[] { "#" + (i + 1), board[i].IsPlayer ? S.playerName : board[i].alias,
                                    board[i].wins + " - " + board[i].losses });
                MenuKit.FitOneLine(PcText("THE BOARD - top five", 20, px, y, pw, 26f, PcInk, bold: true), pw);
                y -= 28f;
                PcTable(ref y, px, pw, new[] { "RANK", "DRIVER", "WON - LOST" }, new[] { 0.18f, 0.52f, 0.30f },
                    top, new Color(0.05f, 0.30f, 0.10f, 1f), "");
            }
        }

        void SiteEvent(ref float y, float px, float pw, EventDef ev)
        {
            if (ev == null) return;
            int n = Events.ShownEdition(S, ev);
            var entry = Events.ActiveEntry(S, ev);
            var facts = new List<string[]>
            {
                new[] { "KIND", ev.street ? "STREET - word of mouth" : "SANCTIONED" },
                new[] { "CARS", Events.RuleWords(ev) },
                new[] { "ENTRY", MenuKit.Money(ev.fee) },
                new[] { "FIRST PRIZE", ev.prizes != null && ev.prizes.Length > 0 ? MenuKit.Money(ev.prizes[0]) : "-" },
                new[] { "YOU", entry != null ? "SIGNED UP" : "NOT ENTERED - call to sign up" },
            };
            PcTable(ref y, px, pw, new[] { "THE EVENT", "" }, new[] { 0.24f, 0.76f }, facts, ev.color, "");
            var races = new List<string[]>();
            for (int r = 0; r < ev.races.Length; r++)
            {
                int venue = Events.VenueOf(ev, r);
                races.Add(new[] { "RACE " + (r + 1), Events.WhenLine(ev, n, r), venue >= 0 ? TrackCatalog.At(venue).name : "to be announced" });
            }
            MenuKit.FitOneLine(PcText("THE NEXT RUNNING", 20, px, y, pw, 26f, PcInk, bold: true), pw);
            y -= 28f;
            PcTable(ref y, px, pw, new[] { "RACE", "WHEN", "WHERE" }, new[] { 0.16f, 0.40f, 0.44f }, races, ev.color, "");
        }

        // =================== PHONE ===================

        void PhoneHangUp()
        {
            phonePlace = "";
            phoneFrom = "";
            phoneSaid = "";
            Rebuild();
        }

        /// <summary>From a call that a web page's CALL made: that page again.</summary>
        void PhoneBackToPage()
        {
            string id = phonePlace;
            phonePlace = "";
            phoneFrom = "";
            phoneSaid = "";
            pcView = "site";
            pcPlace = id;
            tab = "computer";
            Rebuild();
        }

        void PhoneSay(string line)
        {
            phoneSaid = line;
            Rebuild();
        }

        /// <summary>A phone option opens the desk page that takes the order;
        /// BACK from it is the phone again, the number still dialled.</summary>
        void PhoneDoor(string page)
        {
            phoneDoor = page;
            tab = page;
            Rebuild();
        }

        struct PhoneOption
        {
            public string label;
            public UnityEngine.Events.UnityAction act;
            public PhoneOption(string label, UnityEngine.Events.UnityAction act) { this.label = label; this.act = act; }
        }

        /// <summary>
        /// The phone: the numbers the player knows, and behind each a short
        /// list of numbered options in text (no voice). The game look, not the
        /// desktop's: the phone is on the wall, not in the computer.
        /// </summary>
        void BuildPhone()
        {
            var p = Places.ById(phonePlace);
            if (p != null && !Places.IsKnown(S, p)) { p = null; phonePlace = ""; phoneFrom = ""; }
            float y = -16f;
            float w = Mathf.Min(ColW, 760f);
            float x = MenuKit.ColLeft(ColL, w);

            if (p == null)
            {
                PageHeader(ref y, "PHONE");
                MenuKit.Label(body, "The numbers you know. Pick one to call.", MenuKit.Tiny,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Dim, ColW, height: 24f);
                y -= 34f;
                foreach (var k in Places.Known(S))
                {
                    var captured = k;
                    var row = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(x, y), new Vector2(w, 44f),
                        () => { phonePlace = captured.id; phoneFrom = ""; phoneSaid = ""; Rebuild(); }, 18);
                    row.gameObject.name = "Btn_phone_" + k.id;
                    MenuKit.FitOneLine(MenuKit.Label(row.transform, k.name, 20, new Vector2(0f, 0.5f), new Vector2(14f, 0f),
                        TextAnchor.MiddleLeft, Color.white, w - 170f, 40f, bold: true), w - 170f);
                    MenuKit.Label(row.transform, k.phone, 20, new Vector2(1f, 0.5f), new Vector2(-14f, 0f),
                        TextAnchor.MiddleRight, MenuKit.Accent, 140f, 40f, bold: true);
                    y -= 50f;
                }
                // DEBUG: the one hidden place of this round, so the unlock can be watched.
                if (S.debugMode && !Places.IsKnown(S, Places.TestPlaceId))
                {
                    y -= 6f;
                    MenuKit.Button(body, "DEBUG - HEAR ABOUT A HIDDEN PLACE", new Vector2(0.5f, 1f), new Vector2(x, y),
                        new Vector2(w, 44f), () =>
                        {
                            Places.Learn(S, Places.TestPlaceId, "debug");
                            LifeSimManager.Save();
                            Rebuild();
                        }, 18, new Color(0.26f, 0.14f, 0.34f, 1f));
                    y -= 50f;
                }
                return;
            }

            PageHeader(ref y, "PHONE");
            MenuKit.FitOneLine(MenuKit.Label(body, p.name, MenuKit.Body, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, Color.white, ColW - 180f, 34f, bold: true), ColW - 180f);
            MenuKit.Label(body, p.phone, MenuKit.Body, new Vector2(0.5f, 1f), new Vector2(ColR, y),
                TextAnchor.MiddleRight, MenuKit.Accent, 170f, 34f, bold: true);
            y -= 40f;
            MenuKit.Para(body, string.IsNullOrEmpty(phoneSaid) ? PhoneGreeting(p) : phoneSaid, 20, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), out float saidH, TextAnchor.UpperLeft, MenuKit.Dim, ColW);
            y -= saidH + 12f;

            var opts = PhoneOptions(p);
            for (int i = 0; i < opts.Count && i < 8; i++)
            {
                var o = opts[i];
                var b = MenuKit.Button(body, (i + 1) + "   " + o.label, new Vector2(0.5f, 1f), new Vector2(x, y),
                    new Vector2(w, 46f), o.act, 18, o.act != null ? (Color?)null : MenuKit.BtnBgDisabled);
                b.gameObject.name = "Btn_phoneopt_" + (i + 1);
                MenuKit.FitOneLine(b.GetComponentInChildren<Text>(), w - 24f);
                phoneActs.Add(o.act);
                y -= 52f;
            }
            if (phoneFrom == "computer")
            {
                MenuKit.Button(body, "9   BACK TO THE WEB PAGE", new Vector2(0.5f, 1f), new Vector2(x, y),
                    new Vector2(w, 46f), PhoneBackToPage, 18, GoBg);
                while (phoneActs.Count < 8) phoneActs.Add(null);
                phoneActs.Add(PhoneBackToPage);
                y -= 52f;
            }
            MenuKit.Button(body, "0   HANG UP", new Vector2(0.5f, 1f), new Vector2(x, y), new Vector2(w, 46f),
                PhoneHangUp, 18);
            phoneZero = PhoneHangUp;
            y -= 52f;
        }

        static string PhoneGreeting(Place p)
        {
            switch (p.kind)
            {
                case PlaceKind.Junkyard: return "\"" + p.name + ". Cash only, no returns. What do you need?\"";
                case PlaceKind.Dealer: return "\"" + p.name + ", sales. How can we help?\"";
                case PlaceKind.Paper: return "\"" + p.name + ", classifieds desk.\"";
                case PlaceKind.Mechanic: return "\"" + p.name + ", workshop.\"";
                case PlaceKind.Paint: return "\"" + p.name + ". Paint desk.\"";
                case PlaceKind.Club: return "\"" + p.name + ". Who gave you this number?\"";
                case PlaceKind.Event: return "\"" + p.name + ", entries.\"";
                case PlaceKind.Tow: return "\"" + p.name + ". Which car, and where is it going?\"";
                case PlaceKind.Taxi: return "\"" + p.name + ". Where to?\"";
                default: return "It rings and rings.";
            }
        }

        /// <summary>
        /// What a number can do. Each option is either said back as a line of
        /// text, or it is one of the game's own bookings (made by the same call
        /// the old pages made), or it opens the desk page that takes the order.
        /// </summary>
        List<PhoneOption> PhoneOptions(Place p)
        {
            var o = new List<PhoneOption>();
            var car = S.ActiveCar;
            switch (p.kind)
            {
                case PlaceKind.Junkyard:
                {
                    o.Add(new PhoneOption("WHAT IS ON THE RACKS?", () =>
                    {
                        var bits = new List<string>();
                        for (int sh = 0; sh < Junkyard.ShelfNames.Length; sh++)
                            bits.Add(Junkyard.ShelfNames[sh].ToLowerInvariant() + ": " + Junkyard.OnShelf(S, (Junkyard.Shelf)sh).Count);
                        PhoneSay("\"Racked today - " + string.Join(", ", bits.ToArray()) +
                                 ". The rest is still bolted to the shells: drive out and walk the rows.\"");
                    }));
                    // The yard's own order page: the prices, the fitting days and the skill gates it always had.
                    o.Add(new PhoneOption("ORDER A RACKED PART - THE PARTS DESK", () => PhoneDoor("junkyard")));
                    break;
                }
                case PlaceKind.Dealer:
                {
                    o.Add(new PhoneOption("WHAT IS ON THE LOT?", () =>
                    {
                        if (S.dealerLot.Count == 0) CarMarket.RefreshLot(S);
                        int lo = int.MaxValue, hi = 0;
                        foreach (var l in S.dealerLot) { lo = Mathf.Min(lo, l.price); hi = Mathf.Max(hi, l.price); }
                        PhoneSay(S.dealerLot.Count == 0 ? "\"Nothing this week.\""
                            : "\"" + S.dealerLot.Count + " cars, " + MenuKit.Money(lo) + " to " + MenuKit.Money(hi) +
                              ". Come and walk the lot: a test drive with the salesman, finance at the desk.\"");
                    }));
                    AddInspection(o, car, Inspection.Pro.Dealer);
                    break;
                }
                case PlaceKind.Mechanic:
                {
                    AddInspection(o, car, Inspection.Pro.Mechanic);
                    o.Add(new PhoneOption(car != null ? "BOOK SHOP WORK - THE SERVICE DESK" : "BOOK SHOP WORK - NO CAR",
                        car != null ? (UnityEngine.Events.UnityAction)(() => { garageCarId = car.id; PhoneDoor("service"); }) : null));
                    break;
                }
                case PlaceKind.Paint:
                {
                    o.Add(new PhoneOption(car != null ? "BOOK A RESPRAY - THE PAINT DESK" : "BOOK A RESPRAY - NO CAR",
                        car != null ? (UnityEngine.Events.UnityAction)(() => { garageCarId = car.id; paintPick = -1; PhoneDoor("paint"); }) : null));
                    break;
                }
                case PlaceKind.Paper:
                {
                    o.Add(new PhoneOption("THE CLASSIFIEDS DESK - EVERY ADVERT, AND YOUR OWN", () => { buyTarget = null; PhoneDoor("market"); }));
                    if (S.newspaper != null)
                        foreach (var l in S.newspaper)
                        {
                            if (o.Count >= 7) break;
                            var captured = l;
                            // The advert's own page: GO AND SEE IT is the viewing, as it always was.
                            o.Add(new PhoneOption("RING ABOUT THE " + l.displayName + " - " + MenuKit.Money(l.price),
                                () => { buyTarget = captured; phoneDoor = "market"; tab = "buy"; Rebuild(); }));
                        }
                    break;
                }
                case PlaceKind.Club:
                {
                    var c = p.club;
                    var st = Clubs.StandingOf(S, c);
                    o.Add(new PhoneOption("WHEN DO YOU MEET?", () =>
                        PhoneSay("\"" + c.rule + ". We meet " + c.MeetWhen + " at " + CarMeets.PlaceName +
                                 " and race " + c.RaceWhen + ".\"")));
                    if (Clubs.IsMember(S, c))
                        o.Add(new PhoneOption("YOU ARE A MEMBER - #" + Clubs.PlayerRank(S, c), null));
                    else if (st != null && st.invited)
                    {
                        string no = Clubs.JoinRefusal(S, c);
                        o.Add(new PhoneOption(no == null ? "ACCEPT THE INVITATION" : "ACCEPT THE INVITATION - " + no.ToUpperInvariant(),
                            no == null ? (UnityEngine.Events.UnityAction)(() =>
                            {
                                string line = Clubs.Join(S, c);
                                LifeSimManager.Save();
                                Rebuild();
                                Toast(line);
                            }) : null));
                    }
                    else
                        o.Add(new PhoneOption("HOW DO I JOIN?", () =>
                            PhoneSay("\"" + (Clubs.JoinRefusal(S, c) ?? "Turn up at the meet in a car we take") + ".\"")));
                    o.Add(new PhoneOption("THE CLUB'S PAGE - BOARD, PERKS, FIXTURES",
                        () => { clubView = c.id; confirmLeaveClub = false; PhoneDoor("club"); }));
                    break;
                }
                case PlaceKind.Event:
                {
                    var ev = p.ev;
                    int n = Events.ShownEdition(S, ev);
                    o.Add(new PhoneOption("WHEN IS IT?", () =>
                        PhoneSay("\"" + Events.ScheduleWords(ev, n) + ". Entry " + MenuKit.Money(ev.fee) + ". " + Events.RuleWords(ev) + ".\"")));
                    if (Events.ActiveEntry(S, ev) != null)
                        o.Add(new PhoneOption("YOU ARE SIGNED UP - IT IS IN THE CALENDAR", null));
                    else
                    {
                        string no = Events.SignUpRefusal(S, ev);
                        o.Add(new PhoneOption(no == null ? "SIGN UP - " + MenuKit.Money(ev.fee) : "SIGN UP - " + no.ToUpperInvariant(),
                            no == null ? (UnityEngine.Events.UnityAction)(() =>
                            {
                                Events.SignUp(S, ev, out string line);
                                LifeSimManager.Save();
                                Rebuild();
                                Toast(line);
                            }) : null));
                    }
                    o.Add(new PhoneOption("THE EVENT'S PAGE - FIELD, PRIZES, WITHDRAW", () =>
                    {
                        evList = ev.street ? "street" : "sanctioned";
                        evView = ev.id;
                        evConfirmWithdraw = false;
                        PhoneDoor("events");
                    }));
                    break;
                }
                case PlaceKind.Tow: TowOptions(o); break;
                case PlaceKind.Taxi: TaxiOptions(o); break;
                default:
                    o.Add(new PhoneOption("ANYONE THERE?", () => PhoneSay("\"Wrong number.\"  (A test place: nothing is sold here yet.)")));
                    break;
            }
            return o;
        }

        // =================== the tow truck and the taxi (HomeCalls) ===================

        /// <summary>
        /// THE TOW TRUCK. One car at a time (option 1 steps through them, a car
        /// that will not drive included): fuel brought to it at the house - the
        /// game's own call-out - or the car taken to a shop, which is that
        /// shop's own desk opened for THAT car: ordering there is what sends
        /// it, and a repair on a car that cannot be driven carries the game's
        /// own hook-up fee. A car at a shop comes home by itself when its job
        /// is done, so TOW IT HOME says when; the insurer's line is not built.
        /// </summary>
        void TowOptions(List<PhoneOption> o)
        {
            var cars = S.cars;
            var tc = S.FindCar(towCarId) ?? S.ActiveCar ?? (cars.Count > 0 ? cars[0] : null);
            if (tc == null) { o.Add(new PhoneOption("NO CAR ON FILE", null)); return; }
            towCarId = tc.id;
            bool away = CarWhere.Away(S, tc), dead = CrashFates.Undrivable(tc);
            string state = away ? CarWhere.BlockedReason(S, tc)
                : dead ? "WON'T DRIVE, " + MenuKit.Money(CareerDrive.TowHookUp) + " HOOK-UP ON A REPAIR" : "AT HOME, FUEL " + Mathf.RoundToInt(tc.fuel) + "%";
            o.Add(new PhoneOption("CAR: " + ShortCarName(tc).ToUpperInvariant() + " - " + state + (cars.Count > 1 ? "  (NEXT CAR)" : ""),
                cars.Count > 1 ? (UnityEngine.Events.UnityAction)(() =>
                {
                    int i = cars.IndexOf(tc);
                    towCarId = cars[(i + 1) % cars.Count].id;
                    Rebuild();
                }) : null));

            string noFuel = HomeCalls.FuelRefusal(S, tc);
            o.Add(new PhoneOption(noFuel == null ? "BRING FUEL - " + MenuKit.Money(LifeRules.CallOutRefuelCost(tc)) + ", TANK FILLED"
                                                 : "BRING FUEL - " + noFuel.ToUpperInvariant(),
                noFuel == null ? (UnityEngine.Events.UnityAction)(() =>
                {
                    int cost = LifeRules.CallOutRefuelCost(tc);
                    string err = HomeCalls.BringFuel(S, tc);
                    LifeSimManager.Save();
                    Rebuild();
                    Toast(err ?? "TANK FILLED - " + MenuKit.Money(cost));
                }) : null));

            void Shop(string label, int venue, string page, System.Action before)
            {
                string no = CarWhere.RefuseWork(S, tc, venue);
                o.Add(new PhoneOption(no == null ? label : label + " - " + no.ToUpperInvariant(),
                    no == null ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        garageCarId = tc.id;
                        before?.Invoke();
                        PhoneDoor(page);
                    }) : null));
            }
            Shop("TO " + CarWhere.MechanicName + " - THE SERVICE DESK", CarWhere.VenueMechanic, "service", null);
            Shop("TO " + CarWhere.PaintName + " - THE PAINT DESK", CarWhere.VenuePaint, "paint", () => paintPick = -1);
            Shop("TO " + CarWhere.DealerName + " - THE CAR'S JOB SHEET", CarWhere.VenueDealer, "carmenu", null);
            o.Add(new PhoneOption(away ? "TOW IT HOME - NO NEED: " + CarWhere.ReadyLabel(S, tc)
                                       : "TOW IT HOME - IT IS AT HOME", null));
            o.Add(new PhoneOption("THROUGH YOUR INSURER - NOT AVAILABLE YET", null));
        }

        /// <summary>
        /// THE TAXI: the house to the dealership and home again, for the fare
        /// and the block the trip takes (HomeCalls). The lot is the lot's own
        /// page - walk it, test drive, buy and drive the car home - without the
        /// trade-in rows, because no car of the player's is standing there.
        /// </summary>
        void TaxiOptions(List<PhoneOption> o)
        {
            string no = HomeCalls.TaxiRefusal(S);
            o.Add(new PhoneOption("TO " + CarWhere.DealerName + " AND BACK - " + MenuKit.Money(HomeCalls.TaxiReturnFare) +
                                  (no == null ? ", ONE BLOCK" : " (SHORT)"),
                no == null ? (UnityEngine.Events.UnityAction)(() =>
                {
                    string err = HomeCalls.TaxiToDealer(S);
                    if (err != null) { Toast(err); return; }
                    LifeSimManager.Save();
                    phoneDoor = "dealer";
                    tab = "dealer";
                    Rebuild();
                    Toast("THE CAB SETS YOU DOWN AT " + CarWhere.DealerName + " - " + MenuKit.Money(HomeCalls.TaxiReturnFare) + " THERE AND BACK");
                }) : null));
            o.Add(new PhoneOption("TO SEE A CAR FROM THE PAPER - NO CAB NEEDED, RING THE HERALD", null));
            o.Add(new PhoneOption("TO A SHOP HOLDING YOUR CAR - NOT AVAILABLE YET", null));
        }

        void SiteTow(ref float y, float px, float pw)
        {
            var prices = new List<string[]>
            {
                new[] { "HOOK-UP, FIRST " + CareerDrive.TowIncludedMiles.ToString("0") + " MILES", MenuKit.Money(CareerDrive.TowHookUp) },
                new[] { "EACH MILE AFTER", "$" + CareerDrive.TowPerMile.ToString("0.00") },
                new[] { "FUEL BROUGHT TO YOUR DOOR", MenuKit.Money(LifeRules.FuelCallOutFee) + " + the fuel" },
            };
            PcTable(ref y, px, pw, new[] { "SERVICE", "PRICE" }, new[] { 0.62f, 0.38f }, prices, new Color(0.62f, 0.24f, 0.04f, 1f), "");
            var mine = new List<string[]>();
            foreach (var c in S.cars)
                mine.Add(new[]
                {
                    c.displayName,
                    CarWhere.Away(S, c) ? CarWhere.ShopName(CarWhere.PlaceOf(S, c)) : "AT HOME",
                    CrashFates.Undrivable(c) ? "WON'T DRIVE" : "FUEL " + Mathf.RoundToInt(c.fuel) + "%",
                });
            MenuKit.FitOneLine(PcText("YOUR CARS", 20, px, y, pw, 26f, PcInk, bold: true), pw);
            y -= 28f;
            PcTable(ref y, px, pw, new[] { "CAR", "WHERE", "STATE" }, new[] { 0.52f, 0.26f, 0.22f }, mine,
                new Color(0.62f, 0.24f, 0.04f, 1f), "No car on file.");
            PcPara("We take a car to the mechanic, the paint shop or the dealership: call, pick the car, and the shop's desk books the work.",
                20, px, ref y, pw, PcInk);
        }

        void SiteTaxi(ref float y, float px, float pw)
        {
            var fares = new List<string[]>
            {
                new[] { "YOUR HOUSE TO " + CarWhere.DealerName + " AND BACK", MenuKit.Money(HomeCalls.TaxiReturnFare) },
            };
            PcTable(ref y, px, pw, new[] { "RIDE", "FARE" }, new[] { 0.72f, 0.28f }, fares, new Color(0.20f, 0.20f, 0.20f, 1f), "");
            PcPara("No car, or none fit to drive? Ride out to the lot, and drive home in the one you buy. The trip takes one block of the day.",
                20, px, ref y, pw, PcInk);
        }

        /// <summary>The professional inspection, booked as the car's own page
        /// books it: the same fee, the same block, the same gate.</summary>
        void AddInspection(List<PhoneOption> o, OwnedCar car, Inspection.Pro who)
        {
            if (car == null) { o.Add(new PhoneOption("BOOK AN INSPECTION - NO CAR", null)); return; }
            int fee = Inspection.ProCost(car, who);
            bool can = S.money >= fee && !CarWhere.Away(S, car);
            string why = CarWhere.Away(S, car) ? " - THE CAR IS AWAY" : S.money < fee ? " - SHORT" : ", THIS BLOCK";
            o.Add(new PhoneOption("BOOK AN INSPECTION - " + MenuKit.Money(fee) + why,
                can ? (UnityEngine.Events.UnityAction)(() =>
                {
                    string line = Inspection.BookPro(S, car, who);
                    LifeSimManager.Save();
                    Rebuild();
                    Toast(line);
                }) : null));
        }
    }

    /// <summary>A click or a tap on something that is not a pad stop (a map
    /// marker: the list beside the map is the pad's way to the same place).</summary>
    public sealed class PcClick : MonoBehaviour, IPointerClickHandler
    {
        public System.Action act;
        public void OnPointerClick(PointerEventData e) { act?.Invoke(); }
    }
}
