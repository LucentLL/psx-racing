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
                HomeCalls.TaxiVenue = "";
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
            if (tab == "popup") { ClosePopup(false); return true; }
            if (tab == "computer" && pcView == "site")
            {
                // An event's page opened from the board backs out to the board.
                var at = Places.ById(pcPlace);
                if (pcFromBoard && at != null && at.onBoard) { pcFromBoard = false; pcPlace = Places.BoardId; }
                else pcView = "map";
                Rebuild();
                return true;
            }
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
            // LAB "relations" flipped under the page (round RELATIONS): the map, a page, the phone list.
            if (RelationsFlipped()) { Rebuild(); return true; }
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
            // The desktop's own name, where the desktop shows: the door, and Windoors 98.
            PcDoor(body, ColL + 8f, -8f, 30f);
            PcText("Windoors 98", 22, ColL + 34f, -8f, 220f, 30f, Color.white, bold: true);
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
                case PlaceKind.EventBoard: return new Color(1f, 0.90f, 0.30f, 1f);
                case PlaceKind.Insurer: return new Color(0.70f, 0.82f, 1f, 1f);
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
            var known = Places.Listed(S);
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

            PcMapLegend(x0, ref y, cw);   // the standing's colours and marks (round RELATIONS)
            const float RowH = 40f, RowStep = 42f;   // a finger's row, as the game's own lists are
            float areaTop = y, areaH = Mathf.Max(160f, areaTop - (top - h + 8f));
            float listW = Mathf.Clamp(cw * 0.36f, Relations.On ? 356f : 324f, 380f);   // room for the standing's mark (round RELATIONS)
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
                    new Vector2((p.at.x - 0.5f) * side, (p.at.y - 0.5f) * side), new Vector2(Mark, Mark), PcMarkerColor(p));
                PcBevel(m, true);
                // A finger's target, wider than the marker where its neighbours leave room.
                float reach = Mathf.Max(0f, (Mathf.Min(48f, side * 0.06f) - Mark) * 0.5f);
                m.GetComponent<Image>().raycastPadding = new Vector4(-reach, -reach, -reach, -reach);
                var num = MenuKit.Label(m, (i + 1).ToString(), 20, new Vector2(0.5f, 0.5f), Vector2.zero,
                    TextAnchor.MiddleCenter, PcInk, Mark, Mark, bold: true);
                var ol = num.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                var captured = p;
                PcMarkerPips(m, p, Mark);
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
                var b = PcButton(Relations.On ? "" : (i + 1) + "  " + p.name, lx, ly, listW, RowH, () => OpenSite(captured));
                b.gameObject.name = "Btn_place_" + p.id;
                PcPlaceRow(b, p, i + 1, listW, RowH);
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
            // A posted event's page came off the board, and goes back to it.
            bool offBoard = p.onBoard && pcFromBoard;
            UnityEngine.Events.UnityAction toMap = () =>
            {
                if (offBoard) { pcFromBoard = false; pcPlace = Places.BoardId; } else pcView = "map";
                Rebuild();
            };
            float y = PcWindow(p.name + " - LOL Navigator", left, top, w, H - 12f, toMap);
            float x0 = left + 10f, cw = w - 20f;

            // The bar: back to the map, then CALL - or, on an event's page, SIGN
            // UP (the one thing paid on line) - and the address to read (never
            // to type).
            bool isEvent = p.kind == PlaceKind.Event;
            float bw = Mathf.Min(170f, cw * 0.22f), cb = isEvent || p.HasPhone ? Mathf.Min(isEvent ? 300f : 250f, cw * (isEvent ? 0.36f : 0.32f)) : -8f;
            PcButton(offBoard ? "< EVENTS" : "< MAP", x0, y, bw, 40f, toMap);
            if (isEvent)
            {
                var entry = Events.ActiveEntry(S, p.ev);
                string shut = entry == null ? Events.SignUpRefusal(S, p.ev) : null;
                var cev = p.ev;
                PcButton(entry != null ? "SIGNED UP" : shut == null ? "SIGN UP - " + MenuKit.Money(p.ev.fee) : "CAN'T SIGN UP",
                        x0 + bw + 8f, y, cb, 40f,
                        entry == null && shut == null ? (UnityEngine.Events.UnityAction)(() => EventSignUp(cev)) : null,
                        20, new Color(1f, 0.93f, 0.45f, 1f))
                    .gameObject.name = "Btn_SIGNUP " + p.ev.id;
            }
            else if (p.HasPhone)
                PcButton("CALL  " + p.phone, x0 + bw + 8f, y, cb, 40f, () => PcCall(p), 20, new Color(1f, 0.93f, 0.45f, 1f))
                    .gameObject.name = "Btn_CALL " + p.id;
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
                case PlaceKind.EventBoard: paper = new Color(0.94f, 0.96f, 1f, 1f); bannerBg = new Color(0.10f, 0.20f, 0.42f, 1f); bannerInk = new Color(1f, 0.90f, 0.35f, 1f); break;
            }
            bool hiddenShop = PcHiddenShopLook(p, ref paper, ref bannerBg, ref bannerInk);   // round RELATIONS
            pcPaper = PcRect(body, "PcPaper", x0, y, cw, 100f, paper);
            PcBevel(pcPaper, false);
            float px = x0 + 14f, pw = cw - 28f;
            y -= 12f;
            PcRect(body, "PcBanner", px, y, pw, 54f, bannerBg);
            MenuKit.FitOneLine(PcText(p.name, 32, px + 12f, y, pw - 24f, 54f, bannerInk, bold: true), pw - 24f);
            y -= 62f;
            PcPara(p.blurb, 20, px, ref y, pw, ink, bold: true);
            y -= 4f;
            PcStandingLine(p, ref y, px, pw);   // the player's standing with it, in words (round RELATIONS)

            if (hiddenShop) SiteHiddenShop(p, ref y, px, pw);
            else switch (p.kind)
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
                case PlaceKind.EventBoard: SiteBoard(ref y, px, pw); break;
                case PlaceKind.Insurer: SiteInsurer(ref y, px, pw); break;
                default: PcPara("UNDER CONSTRUCTION. Come back later.", 20, px, ref y, pw, ink); break;
            }

            PcRect(body, "PcRule", px, y, pw, 2f, PcShade);
            y -= 10f;
            PcPara(isEvent ? "Sign up on this page: the entry is paid on line and every race goes into your calendar."
                : p.kind == PlaceKind.EventBoard ? "Pick an event for its page. You sign up there; the entry is paid on line."
                : "To ask, or to make an appointment: CALL " + p.phone + ". Nothing is sold on this page - you pay in person.", 20, px, ref y, pw, ink, bold: true);
            MenuKit.FitOneLine(PcText("You are visitor no. " + (1200 + (S.day * 37 + p.site.Length * 211) % 8800).ToString("000000"),
                20, px, y, pw, 26f, PcShade), pw);
            y -= 34f;
            PcButton(offBoard ? "BACK TO THE EVENTS BOARD" : "BACK TO THE MAP", px, y, Mathf.Min(pw, 340f), 42f, toMap);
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
                new[] { "YOU", entry != null ? "SIGNED UP - it is in your calendar" : "NOT ENTERED - SIGN UP is at the top of this page" },
            };
            PcTable(ref y, px, pw, new[] { "THE EVENT", "" }, new[] { 0.24f, 0.76f }, facts, ev.color, "");
            PcPara(ev.street ? "A street event: the night's traffic is on the road."
                             : "A sanctioned event: marshals on the course, the road closed. NO TRAFFIC.", 20, px, ref y, pw, PcInk, bold: true);
            string shutWhy = entry == null ? Events.SignUpRefusal(S, ev) : null;
            if (shutWhy != null) PcPara("Sign-up is shut: " + shutWhy + ".", 20, px, ref y, pw, PcInk, bold: true);
            if (entry == null && Events.NoEligibleCarLine(S, ev) != null)
                PcPara("You have no car it takes today. You can still sign up, and bring one on race day.", 20, px, ref y, pw, PcInk);
            var races = new List<string[]>();
            for (int r = 0; r < ev.races.Length; r++)
            {
                int venue = Events.VenueOf(ev, r);
                int hp = Events.FieldFor(ev, n, r).roughHp;
                races.Add(new[] { Events.WhenLine(ev, n, r), venue >= 0 ? TrackCatalog.At(venue).name : "to be announced",
                                  hp > 0 ? "~" + hp + " HP" : "-" });
            }
            MenuKit.FitOneLine(PcText("THE NEXT RUNNING", 20, px, y, pw, 26f, PcInk, bold: true), pw);
            y -= 28f;
            PcTable(ref y, px, pw, new[] { "WHEN", "WHERE", "FIELD" }, new[] { 0.33f, 0.54f, 0.13f }, races, ev.color, "");
            PrizeTable(ref y, px, pw, ev);
        }

        /// <summary>What each race pays, places 1 to 6, and the bonus for winning them all.</summary>
        void PrizeTable(ref float y, float px, float pw, EventDef ev)
        {
            if (ev.prizes == null || ev.prizes.Length == 0) return;
            int n = Mathf.Min(6, ev.prizes.Length);
            var head = new string[n];
            var row = new string[n];
            var frac = new float[n];
            string[] ord = { "1ST", "2ND", "3RD", "4TH", "5TH", "6TH" };
            for (int i = 0; i < n; i++) { head[i] = ord[i]; row[i] = MenuKit.Money(ev.prizes[i]); frac[i] = 1f / n; }
            MenuKit.FitOneLine(PcText("PRIZES, EACH RACE" + (ev.bonus > 0 ? "   (win every race: +" + MenuKit.Money(ev.bonus) + ")" : ""),
                20, px, y, pw, 26f, PcInk, bold: true), pw);
            y -= 28f;
            PcTable(ref y, px, pw, head, frac, new List<string[]> { row }, ev.color, "");
        }

        /// <summary>
        /// THE EVENTS BOARD (owner, 2026-12-13: "on the computer, I'd like
        /// Events to be posted. They can have entry fees, restrictions, and
        /// since they are sanctioned, they have no traffic"). Every sanctioned
        /// event, posted: when it next runs, the entry, the cars it takes, each
        /// race's road and the field's rough power, the prizes for places 1 to
        /// 6. An event's name is a link to its own page, and that page's CALL
        /// TO SIGN UP goes to the phone. Street events are not here: they pass
        /// by word of mouth, as before.
        /// </summary>
        void SiteBoard(ref float y, float px, float pw)
        {
            PcPara("SANCTIONED EVENTS: marshals on the course and the road closed. NO TRAFFIC. " +
                   "Pick an event for its page and sign up there: the entry is paid on line and the races go into your calendar. You do not need the car to sign up - only on the day.",
                   20, px, ref y, pw, PcInk);
            foreach (var ev in Events.OfKind(false))
            {
                var cev = ev;
                int n = Events.ShownEdition(S, ev);
                bool signed = Events.ActiveEntry(S, ev) != null;
                // The event's name: the link to its page.
                var link = PcButton(ev.name + (signed ? "   - YOU ARE SIGNED UP" : ""), px, y, pw, 40f, () =>
                {
                    pcPlace = "event:" + cev.id;
                    pcFromBoard = true;
                    Rebuild();
                }, 20, ev.color, Color.white);
                link.gameObject.name = "Btn_board_" + ev.id;
                y -= 42f;
                var rows = new List<string[]>
                {
                    new[] { MenuKit.Money(ev.fee), Events.RuleWords(ev),
                            ev.repNeed > 0 ? ev.repNeed + " OR MORE" : "OPEN TO ALL" },
                };
                PcTable(ref y, px, pw, new[] { "ENTRY", "CARS IT TAKES", "RACING REP" }, new[] { 0.22f, 0.50f, 0.28f }, rows,
                    new Color(0.30f, 0.30f, 0.34f, 1f), "");
                y += 12f;   // the two tables of one posting sit together
                var races = new List<string[]>();
                for (int r = 0; r < ev.races.Length; r++)
                {
                    int venue = Events.VenueOf(ev, r);
                    int hp = Events.FieldFor(ev, n, r).roughHp;
                    races.Add(new[] { Events.WhenLine(ev, n, r), venue >= 0 ? TrackCatalog.At(venue).name : "to be announced",
                                      hp > 0 ? "~" + hp + " HP" : "-" });
                }
                PcTable(ref y, px, pw, new[] { "WHEN", "WHERE", "FIELD" }, new[] { 0.33f, 0.54f, 0.13f }, races,
                    new Color(0.30f, 0.30f, 0.34f, 1f), "");
                y += 12f;
                var prize = new List<string[]> { new string[6] };
                for (int i = 0; i < 6; i++) prize[0][i] = ev.prizes != null && i < ev.prizes.Length ? MenuKit.Money(ev.prizes[i]) : "-";
                PcTable(ref y, px, pw, new[] { "1ST", "2ND", "3RD", "4TH", "5TH", "6TH" },
                    new[] { 1f / 6f, 1f / 6f, 1f / 6f, 1f / 6f, 1f / 6f, 1f / 6f }, prize, new Color(0.30f, 0.30f, 0.34f, 1f), "");
                y -= 8f;
            }
        }

        /// <summary>An event's page was opened from the board (its way back).</summary>
        bool pcFromBoard;

        // =================== the pop-up ===================
        //
        // A notice that takes the page: a box, its words, one or two buttons.
        // It is a page of its own ("popup"), so the strip shows BACK alone, a
        // pad lands on its buttons and nothing else can be pressed under it.

        sealed class HomePopup
        {
            public string title, text, yes, no;
            public UnityEngine.Events.UnityAction onYes;
        }
        HomePopup popup;
        /// <summary>PREVIEW ONLY: the event whose sign-up pop-up the page opens on.</summary>
        string popupPreviewEvent = "";
        string popupReturn = "main";

        void ShowPopup(string title, string text, string yes, UnityEngine.Events.UnityAction onYes, string no)
        {
            popup = new HomePopup { title = title, text = text, yes = yes, onYes = onYes, no = no };
            if (tab != "popup") popupReturn = tab;
            tab = "popup";
            Rebuild();
        }

        void ClosePopup(bool yes)
        {
            var p = popup;
            popup = null;
            tab = popupReturn;
            if (yes && p != null && p.onYes != null) p.onYes();
            else Rebuild();
        }

        /// <summary>
        /// At the top of every rebuild. The catch-all for an entered event that
        /// has lost its last eligible car (whatever took the car away), and the
        /// queue: one waiting notice takes the page, the next one after it.
        /// </summary>
        void PopupGate()
        {
            if (wizard || S == null || S.cars == null || S.cars.Count == 0) return;
            if (Events.CheckEligibility(S) > 0) LifeSimManager.Save();
            // PREVIEW ONLY: open on the sign-up pop-up of this event.
            if (popup == null && !string.IsNullOrEmpty(popupPreviewEvent))
            {
                var pev = Events.ById(popupPreviewEvent);
                popupPreviewEvent = "";
                if (pev != null)
                {
                    popup = new HomePopup { title = "NO ELIGIBLE CAR", yes = "SIGN UP ANYWAY - " + MenuKit.Money(pev.fee), onYes = () => { }, no = "NOT NOW",
                        text = Events.NoEligibleCarLine(S, pev) ?? "You have a car the " + pev.name + " takes." };
                    popupReturn = tab;
                    tab = "popup";
                }
            }
            if (tab == "popup" && popup == null) tab = popupReturn;   // a pop-up page with nothing to say
            if (popup != null || tab == "fate" || tab == "popup" || Events.lostCarNotices.Count == 0) return;
            string line = Events.lostCarNotices[0];
            Events.lostCarNotices.RemoveAt(0);
            popup = new HomePopup { title = "NO ELIGIBLE CAR", text = line, no = "OK" };
            popupReturn = tab;
            tab = "popup";
        }

        void BuildPopup()
        {
            if (popup == null) return;
            float w = Mathf.Min(ColW, 760f), pad = 28f;
            float top = -28f, y = top - 22f;
            var box = MenuKit.Rect(body, "PopupBox", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, top),
                new Vector2(w, 100f), new Color(0.10f, 0.10f, 0.13f, 0.98f));
            box.GetComponent<Image>().raycastTarget = false;
            MenuKit.Rect(body, "PopupRule", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, top),
                new Vector2(w, 3f), MenuKit.Accent).GetComponent<Image>().raycastTarget = false;
            MenuKit.FitOneLine(MenuKit.Label(body, popup.title, MenuKit.Head, new Vector2(0.5f, 1f), new Vector2(-w * 0.5f + pad, y),
                TextAnchor.MiddleLeft, MenuKit.Accent, w - pad * 2f, 40f, bold: true), w - pad * 2f);
            y -= 52f;
            MenuKit.Para(body, popup.text, MenuKit.Small, new Vector2(0.5f, 1f), new Vector2(-w * 0.5f + pad, y), out float used,
                TextAnchor.UpperLeft, Color.white, w - pad * 2f);
            y -= used + 22f;
            bool two = popup.onYes != null && !string.IsNullOrEmpty(popup.yes);
            float bwid = two ? (w - pad * 2f - 12f) * 0.5f : Mathf.Min(w - pad * 2f, 320f);
            if (two)
            {
                var yesB = MenuKit.Button(body, popup.yes, new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(-w * 0.5f + pad, bwid), y), new Vector2(bwid, 52f), () => ClosePopup(true), 18, GoBg);
                yesB.gameObject.name = "Btn_popup_yes";
                MenuKit.FitOneLine(yesB.GetComponentInChildren<Text>(), bwid - 20f);
            }
            var noB = MenuKit.Button(body, string.IsNullOrEmpty(popup.no) ? "OK" : popup.no, new Vector2(0.5f, 1f),
                new Vector2(two ? MenuKit.ColLeft(-w * 0.5f + pad + bwid + 12f, bwid) : 0f, y), new Vector2(bwid, 52f),
                () => ClosePopup(false), 18);
            noB.gameObject.name = "Btn_popup_no";
            y -= 52f + pad;
            box.sizeDelta = new Vector2(w, top - y);
        }

        /// <summary>
        /// SIGN UP, from the phone or from the EVENTS page: the events' own
        /// sign-up, with the owner's pop-up first when no car in the garage
        /// meets the restrictions ("You don't have to have the car that meets
        /// the requirements, but a pop-up would be nice"): go on, or back out.
        /// </summary>
        void EventSignUp(EventDef ev)
        {
            if (ev == null) return;
            UnityEngine.Events.UnityAction go = () =>
            {
                bool ok = Events.SignUp(S, ev, out string line);
                LifeSimManager.Save();
                Rebuild();
                Toast(ok ? line : line.ToUpperInvariant());
            };
            string warn = Events.NoEligibleCarLine(S, ev);
            if (warn == null) { go(); return; }
            ShowPopup("NO ELIGIBLE CAR", warn, "SIGN UP ANYWAY - " + MenuKit.Money(ev.fee), go, "NOT NOW");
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
            public string label, sub;
            public UnityEngine.Events.UnityAction act;
            /// <summary>sub: a second line under the label (a long car name gets a line to itself).</summary>
            public PhoneOption(string label, UnityEngine.Events.UnityAction act, string sub = null) { this.label = label; this.act = act; this.sub = sub; }
        }

        /// <summary>
        /// The phone: the numbers the player knows, and behind each a short
        /// list of numbered options in text (no voice). The game look, not the
        /// desktop's: the phone is on the wall, not in the computer.
        /// </summary>
        void BuildPhone()
        {
            var p = Places.ById(phonePlace);
            if (p != null && (!Places.IsKnown(S, p) || !p.HasPhone)) { p = null; phonePlace = ""; phoneFrom = ""; }
            float y = -16f;
            float w = Mathf.Min(ColW, 760f);
            float x = MenuKit.ColLeft(ColL, w);

            if (p == null)
            {
                PageHeader(ref y, "PHONE");
                MenuKit.Label(body, "The numbers you know. Pick one to call.", MenuKit.Tiny,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Dim, ColW, height: 24f);
                y -= 34f;
                foreach (var k in Places.Listed(S))
                {
                    if (!k.HasPhone) continue;   // an event is signed up for on its page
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
                bool twoLine = !string.IsNullOrEmpty(o.sub);
                float oh = twoLine ? 62f : 46f;
                var b = MenuKit.Button(body, twoLine ? "" : (i + 1) + "   " + o.label, new Vector2(0.5f, 1f), new Vector2(x, y),
                    new Vector2(w, oh), o.act, 18, o.act != null ? (Color?)null : MenuKit.BtnBgDisabled);
                b.gameObject.name = "Btn_phoneopt_" + (i + 1);
                if (twoLine)
                {
                    // Two lines in one button: what the option does, and the long name it is about.
                    MenuKit.FitOneLine(MenuKit.Label(b.transform, (i + 1) + "   " + o.label, 20, new Vector2(0.5f, 0.5f), new Vector2(0f, 13f),
                        TextAnchor.MiddleCenter, Color.white, w - 24f, 26f, bold: true), w - 24f);
                    MenuKit.FitOneLine(MenuKit.Label(b.transform, o.sub, MenuKit.Tiny, new Vector2(0.5f, 0.5f), new Vector2(0f, -14f),
                        TextAnchor.MiddleCenter, MenuKit.Accent, w - 24f, 24f), w - 24f);
                }
                else MenuKit.FitOneLine(b.GetComponentInChildren<Text>(), w - 24f);
                phoneActs.Add(o.act);
                y -= oh + 6f;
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
                case PlaceKind.Tow: return "\"" + p.name + ". Which car? You pay the driver when the truck comes.\"";
                case PlaceKind.Taxi: return "\"" + p.name.TrimEnd('.') + ". Where to? You pay the driver when he comes.\"";
                case PlaceKind.Insurer: return "\"" + p.name + ", roadside claims. Which car is it?\"";
                default: return "It rings and rings.";
            }
        }

        /// <summary>
        /// What a number can do. NOTHING IS PAID FOR ON THE PHONE (owner,
        /// 2026-12-13: "I'd like car purchases and payments for services to be
        /// done in person (on-site) not over computer or phone"). An option is
        /// said back as a line of text, or it is an appointment the game has (a
        /// viewing of a car in the paper, a club's invitation), or - the tow
        /// truck and the cab - it is paid to the driver when he comes. A thing
        /// the game cannot book yet is a greyed row that says so.
        /// </summary>
        List<PhoneOption> PhoneOptions(Place p)
        {
            var o = new List<PhoneOption>();
            var car = S.ActiveCar;
            string cab = HomeCalls.TaxiName + ", " + (Places.ById("taxi")?.phone ?? "");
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
                    o.Add(new PhoneOption("HOW DO I BUY?", () =>
                        PhoneSay("\"Cash at the counter, nothing by phone. Drive out, or take a cab: " + cab + ".\"")));
                    o.Add(new PhoneOption("HOLD A PART FOR ME - NOT AVAILABLE YET", null));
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
                    o.Add(new PhoneOption("CAN I BUY BY PHONE?", () =>
                        PhoneSay("\"No. Cars are sold on the lot, in person. No car to come in? A cab runs here: " + cab + ".\"")));
                    break;
                }
                case PlaceKind.Mechanic:
                {
                    o.Add(new PhoneOption("WHAT DOES AN INSPECTION COST?", () =>
                        PhoneSay(car == null ? "\"For which car?\""
                            : "\"" + MenuKit.Money(HomeCalls.PlacePrice(p.id, Inspection.ProListCost(car, Inspection.Pro.Mechanic))) + " for your " + car.displayName +   // integrate1: this place's own price
                              ". The rest is quoted with the car in front of us.\"")));
                    o.Add(new PhoneOption("HOW DO I PAY?", () =>
                        PhoneSay("\"At the counter. Drive in, or take a cab (" + cab + ") and we fetch the car.\"")));
                    // v32: no slot is needed - a slot would only cost clicks ("Realistic, but not fun").
                    o.Add(new PhoneOption("DO I NEED A SLOT?", () =>
                        PhoneSay("\"No appointment. Bring the car in any block, or have it towed in, and order at the counter. A car left with us waits until you collect it.\"")));
                    break;
                }
                case PlaceKind.Paint:
                {
                    o.Add(new PhoneOption("HOW MUCH FOR A RESPRAY?", () =>
                        PhoneSay("\"It depends on the car and the colour. The chart is at the counter, and so is the till: drive in, or take a cab (" + cab + ").\"")));
                    o.Add(new PhoneOption("DO I NEED TO BOOK THE BOOTH?", () =>
                        PhoneSay("\"No. Bring the car in, or have it towed in, and pick the colour at the counter. It is back the next morning.\"")));
                    break;
                }
                case PlaceKind.Paper:
                {
                    // The paper's desk: every advert, and the player's own. A car is
                    // bought at the seller's, so an advert's page offers the visit.
                    o.Add(new PhoneOption("THE CLASSIFIEDS DESK - EVERY ADVERT, AND YOUR OWN", () => { buyTarget = null; PhoneDoor("market"); }));
                    if (S.newspaper != null)
                        foreach (var l in S.newspaper)
                        {
                            if (o.Count >= 7) break;
                            var captured = l;
                            o.Add(new PhoneOption("ARRANGE TO SEE A CAR - " + MenuKit.Money(l.price),
                                () => { buyTarget = captured; phoneDoor = "market"; tab = "buy"; Rebuild(); }, l.displayName));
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
                case PlaceKind.Tow: TowOptions(o, false); break;
                case PlaceKind.Insurer: TowOptions(o, true); break;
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
        /// that will not drive included). BUILT: fuel brought to the car at the
        /// house - the game's own call-out, paid to the driver when he comes.
        /// NOT BUILT, greyed: taking a car to a shop and back (the game has no
        /// place for a car to stand at a shop without a job; a shop fetches the
        /// car when work is booked at its counter), and the insurer's line.
        /// </summary>
        /// <summary>Where the tow truck is asked to take the car: a service
        /// place's id, or "" for home. Page state.</summary>
        string towDest = null;

        /// <summary>The places a car can be towed to from where it is: every
        /// known service place it is not at, and home when it is away.</summary>
        List<string> TowDests(OwnedCar car)
        {
            var list = new List<string>();
            var st = CarWhere.StandPlace(S, car);
            if (st != null) list.Add("");
            foreach (var p in Places.Listed(S))
                if (CarWhere.IsServicePlace(p) && (st == null || st.id != p.id)) list.Add(p.id);
            return list;
        }

        static string DestName(string id) => string.IsNullOrEmpty(id) ? "HOME" : (Places.ById(id)?.name ?? id);

        void TowOptions(List<PhoneOption> o, bool insured)
        {
            var cars = S.cars;
            var tc = S.FindCar(towCarId) ?? S.ActiveCar ?? (cars.Count > 0 ? cars[0] : null);
            if (tc == null) { o.Add(new PhoneOption("NO CAR ON FILE", null)); return; }
            towCarId = tc.id;
            bool away = CarWhere.Away(S, tc), dead = CrashFates.Undrivable(tc);
            string state = away ? CarWhere.BlockedReason(S, tc)
                : dead ? "WON'T DRIVE" : "AT HOME, FUEL " + Mathf.RoundToInt(tc.fuel) + "%";
            o.Add(new PhoneOption("CAR: " + ShortCarName(tc).ToUpperInvariant() + " - " + state + (cars.Count > 1 ? "  (NEXT CAR)" : ""),
                cars.Count > 1 ? (UnityEngine.Events.UnityAction)(() =>
                {
                    int i = cars.IndexOf(tc);
                    towCarId = cars[(i + 1) % cars.Count].id;
                    Rebuild();
                }) : null));

            if (insured)
            {
                // THE INSURER'S LINE (v32): the same truck, on the policy.
                string cover = HomeCalls.RoadsideRefusal(S, tc);
                o.Add(new PhoneOption(cover == null
                        ? "COVERED: FULL COVER, " + HomeCalls.RoadsideLeft(S) + " OF " + HomeCalls.RoadsideFreePerMonth + " CALL-OUTS LEFT THIS MONTH"
                        : "NOT COVERED: " + cover.ToUpperInvariant(),
                    () => PhoneSay(cover == null
                        ? "\"Your " + ShortCarName(tc) + " has full cover: a tow or fuel brought, free, " + HomeCalls.RoadsideFreePerMonth +
                          " times a month. " + HomeCalls.RoadsideLeft(S) + " left this month.\""
                        : "\"I'm sorry, you're not covered for that: " + cover + ". The towing company will come for the fee: " +
                          HomeCalls.TowName + ", " + (Places.ById("tow")?.phone ?? "") + ".\"")));
            }

            string noFuel = !insured ? HomeCalls.FuelRefusal(S, tc)
                : CarWhere.Away(S, tc) ? "the car is at a shop"
                : tc.fuel >= 99.5f ? "the tank is full"
                : HomeCalls.RoadsideRefusal(S, tc);
            string fuelPrice = insured ? "ON THE POLICY" : MenuKit.Money(LifeRules.CallOutRefuelCost(tc));
            o.Add(new PhoneOption(noFuel == null ? "BRING FUEL - " + fuelPrice + ", TANK FILLED"
                                                 : "BRING FUEL - " + noFuel.ToUpperInvariant(),
                noFuel == null ? (UnityEngine.Events.UnityAction)(() =>
                {
                    int cost = LifeRules.CallOutRefuelCost(tc);
                    string err = insured ? HomeCalls.BringFuelInsured(S, tc) : HomeCalls.BringFuel(S, tc);
                    LifeSimManager.Save();
                    Rebuild();
                    Toast(err != null ? err.ToUpperInvariant()
                        : insured ? "TANK FILLED - ON THE INSURER" : "TANK FILLED - " + MenuKit.Money(cost) + " PAID TO THE DRIVER");
                }) : null));

            // THE TOW, BOTH WAYS (v32): to a service place, or home from one.
            var dests = TowDests(tc);
            if (towDest == null || !dests.Contains(towDest)) towDest = dests.Count > 0 ? dests[0] : "";
            o.Add(new PhoneOption("TAKE IT TO: " + DestName(towDest) + (dests.Count > 1 ? "  (NEXT PLACE)" : ""),
                dests.Count > 1 ? (UnityEngine.Events.UnityAction)(() =>
                {
                    int i = dests.IndexOf(towDest);
                    towDest = dests[(i + 1) % dests.Count];
                    Rebuild();
                }) : null));
            string noTow = HomeCalls.TowRefusal(S, tc, towDest, insured);
            string towPrice = insured ? "ON THE POLICY" : MenuKit.Money(HomeCalls.TowFee) + " TO THE DRIVER";
            o.Add(new PhoneOption(noTow == null ? "SEND THE TRUCK - " + towPrice : "SEND THE TRUCK - " + noTow.ToUpperInvariant(),
                noTow == null ? (UnityEngine.Events.UnityAction)(() =>
                {
                    string dest = towDest;
                    string err = HomeCalls.Tow(S, tc, dest, insured);
                    LifeSimManager.Save();
                    towDest = null;
                    Rebuild();
                    Toast(err != null ? err.ToUpperInvariant()
                        : ShortCarName(tc).ToUpperInvariant() + " TOWED TO " + DestName(dest) + (insured ? " - ON THE INSURER" : " - " + towPrice));
                }) : null));
            if (!insured)
                o.Add(new PhoneOption("ON YOUR INSURANCE? RING " + HomeCalls.InsurerName, () =>
                    PhoneSay("\"If your policy covers roadside help, call them first: " + HomeCalls.InsurerName + ", " +
                             (Places.ById("insurer")?.phone ?? "") + ". Otherwise you pay the driver.\"")));
        }

        /// <summary>
        /// THE TAXI: from the house to a counter and home again - the
        /// dealership, the mechanic, the paint shop, the yard - for the fare
        /// (paid to the driver) and the block the trip takes (HomeCalls). What
        /// opens is that place's own on-site page, where money changes hands in
        /// person; the dealer's has no trade-in rows, because no car of the
        /// player's is standing on the lot.
        /// </summary>
        void TaxiOptions(List<PhoneOption> o)
        {
            string no = HomeCalls.TaxiRefusal(S);
            void Ride(string name, string page, System.Action before)
            {
                o.Add(new PhoneOption("TO " + name + " AND BACK - " + MenuKit.Money(HomeCalls.TaxiReturnFare) +
                                      (no == null ? ", ONE BLOCK" : " (SHORT)"),
                    no == null ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        string err = HomeCalls.TaxiTo(S, page, name);
                        if (err != null) { Toast(err); return; }
                        LifeSimManager.Save();
                        before?.Invoke();
                        phoneDoor = page;
                        tab = page;
                        Rebuild();
                        Toast("THE CAB SETS YOU DOWN AT " + name + " - " + MenuKit.Money(HomeCalls.TaxiReturnFare) + " THERE AND BACK");
                    }) : null));
            }
            // v32: every known service place (a row of Places.All of kind Dealer,
            // Mechanic or Paint); the counter's page opens on a car of the
            // player's standing there, if one is.
            foreach (var sp in Places.Listed(S))
            {
                if (!CarWhere.IsServicePlace(sp)) continue;
                var place = sp;
                Ride(place.name, CarWhere.PageOf(place), () =>
                {
                    HomeCalls.TaxiPlaceId = place.id;
                    var there = CarWhere.FirstAt(S, place);
                    garageCarId = there != null ? there.id : S.activeCar;
                    paintPick = -1;
                });
            }
            Ride(Junkyard.YardName, "junkyard", null);
            o.Add(new PhoneOption("TO SEE A CAR FROM THE PAPER - NO CAB NEEDED, RING THE HERALD", null));
        }

        void SiteTow(ref float y, float px, float pw)
        {
            var prices = new List<string[]>
            {
                new[] { "HOOK-UP, FIRST " + CareerDrive.TowIncludedMiles.ToString("0") + " MILES", MenuKit.Money(HomeCalls.TowFee) },
                new[] { "EACH MILE AFTER", "$" + CareerDrive.TowPerMile.ToString("0.00") },
                new[] { "FUEL BROUGHT TO YOUR DOOR", MenuKit.Money(LifeRules.FuelCallOutFee) + " + the fuel" },
            };
            PcTable(ref y, px, pw, new[] { "SERVICE", "PRICE" }, new[] { 0.62f, 0.38f }, prices, new Color(0.62f, 0.24f, 0.04f, 1f), "");
            var mine = new List<string[]>();
            foreach (var c in S.cars)
                mine.Add(new[]
                {
                    c.displayName,
                    CarWhere.Away(S, c) ? CarWhere.WhereName(S, c) : "AT HOME",
                    CrashFates.Undrivable(c) ? "WON'T DRIVE" : "FUEL " + Mathf.RoundToInt(c.fuel) + "%",
                });
            MenuKit.FitOneLine(PcText("YOUR CARS", 20, px, y, pw, 26f, PcInk, bold: true), pw);
            y -= 28f;
            PcTable(ref y, px, pw, new[] { "CAR", "WHERE", "STATE" }, new[] { 0.52f, 0.26f, 0.22f }, mine,
                new Color(0.62f, 0.24f, 0.04f, 1f), "No car on file.");
            PcPara("To a shop, or home from one: the hook-up, paid to the driver when the truck comes. On full cover? Ring your insurer first.", 20, px, ref y, pw, PcInk);
        }

        /// <summary>The insurer's web page (v32): the roadside cover, plainly.</summary>
        void SiteInsurer(ref float y, float px, float pw)
        {
            var rows = new List<string[]>
            {
                new[] { "FULL COVER", "a tow or fuel brought, free, " + HomeCalls.RoadsideFreePerMonth + " a month" },
                new[] { "LIABILITY " + Insurance.MinimumLimits, "no roadside help" },
            };
            PcTable(ref y, px, pw, new[] { "POLICY", "ROADSIDE" }, new[] { 0.40f, 0.60f }, rows, new Color(0.10f, 0.20f, 0.42f, 1f), "");
            var mine = new List<string[]>();
            foreach (var c in S.cars)
                mine.Add(new[] { c.displayName, Insurance.On ? Insurance.CoverName(S, c) : "NO POLICY",
                                 HomeCalls.RoadsideRefusal(S, c) == null ? "COVERED" : "NOT COVERED" });
            MenuKit.FitOneLine(PcText("YOUR CARS", 20, px, y, pw, 26f, PcInk, bold: true), pw);
            y -= 28f;
            PcTable(ref y, px, pw, new[] { "CAR", "POLICY", "ROADSIDE" }, new[] { 0.44f, 0.34f, 0.22f }, mine,
                new Color(0.10f, 0.20f, 0.42f, 1f), "No car on file.");
            PcPara(HomeCalls.RoadsideLeft(S) + " of " + HomeCalls.RoadsideFreePerMonth + " free call-outs left this month. Call the number to send a truck.",
                20, px, ref y, pw, PcInk);
        }

        void SiteTaxi(ref float y, float px, float pw)
        {
            var fares = new List<string[]>();
            foreach (var name in new[] { CarWhere.DealerName, CarWhere.MechanicName, CarWhere.PaintName, Junkyard.YardName })
                fares.Add(new[] { "YOUR HOUSE TO " + name + " AND BACK", MenuKit.Money(HomeCalls.TaxiReturnFare) });
            PcTable(ref y, px, pw, new[] { "RIDE", "FARE" }, new[] { 0.72f, 0.28f }, fares, new Color(0.20f, 0.20f, 0.20f, 1f), "");
            PcPara("No car, or none fit to drive? Ride out to the counter, and drive home in the car you buy. You pay the driver; the trip takes one block of the day.",
                20, px, ref y, pw, PcInk);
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
