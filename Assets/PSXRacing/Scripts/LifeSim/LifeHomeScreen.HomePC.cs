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
    /// window). Logging into KOL (Keyboard Online), dial-up internet. The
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
        /// <summary>"desktop", "map" or "site" (a place's web page).</summary>
        string pcView = "desktop";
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
        /// <summary>The taskbar's START as a pad stop (slide 12), or null when no taskbar is up.</summary>
        Button pcStartBtn;
        /// <summary>How much of the body's foot the page gave away (the taskbar).</summary>
        float bodyBottomInset;
        bool homeMenuBuilt, garageRoomBuilt;
        readonly List<UnityEngine.Events.UnityAction> phoneActs = new List<UnityEngine.Events.UnityAction>();
        UnityEngine.Events.UnityAction phoneZero;

        // ---- the 1990s desktop's colours: its own look, inside the computer only ----
        // TWO THEMES (owner, 2026-12-13: "There should be light/dark mode for
        // browser and desktop theme"): the grey 1990s LIGHT look and a DARK one
        // (PcNight; START > SETTINGS; LifeHomeScreen.Desktop.cs). Every colour
        // that follows the theme is a property; a colour that does not (a
        // banner, a marker, a table's head) keeps its own ink.
        // round MENUS-1217 (LAB pcsites): the dark desktop a step lighter - on the CRT, behind its glass and scanlines, the old
        // near-black read as a screen still warming up (slide 6).
        static Color PcDesk => PcNight ? (PcSites.On ? new Color(0.10f, 0.19f, 0.26f, 1f) : new Color(0.04f, 0.09f, 0.12f, 1f)) : new Color(0f, 0.50f, 0.50f, 1f);
        static Color PcFace => PcNight ? new Color(0.19f, 0.20f, 0.23f, 1f) : new Color(0.753f, 0.753f, 0.753f, 1f);
        /// <summary>The bevel's mid tone, a rule, a greyed caption.</summary>
        static Color PcShade => PcNight ? new Color(0.40f, 0.41f, 0.46f, 1f) : new Color(0.50f, 0.50f, 0.50f, 1f);
        /// <summary>A fixed dark: a banner, a table's head, the light bevel's shadow.</summary>
        static readonly Color PcDark = new Color(0.05f, 0.05f, 0.05f, 1f);
        /// <summary>The title bar (white type on it in both themes).</summary>
        static Color PcNavy => PcNight ? new Color(0.13f, 0.17f, 0.36f, 1f) : new Color(0f, 0f, 0.50f, 1f);
        static Color PcInk => PcNight ? new Color(0.92f, 0.92f, 0.94f, 1f) : new Color(0.04f, 0.04f, 0.04f, 1f);
        /// <summary>Quieter type that still passes for contrast on a face, a field or a page.</summary>
        static Color PcDim => PcNight ? new Color(0.70f, 0.71f, 0.75f, 1f) : new Color(0.27f, 0.27f, 0.30f, 1f);
        /// <summary>A sunken field, a table's row.</summary>
        static Color PcField => PcNight ? new Color(0.10f, 0.11f, 0.13f, 1f) : Color.white;
        static Color PcRowAlt => PcNight ? new Color(0.15f, 0.16f, 0.19f, 1f) : new Color(0.90f, 0.92f, 0.96f, 1f);
        /// <summary>Type on a colour that stays bright in both themes (a marker, CALL, a lit box).</summary>
        static readonly Color PcOnBright = new Color(0.04f, 0.04f, 0.04f, 1f);
        /// <summary>A coloured word on a face (KOL).</summary>
        static Color PcAccentInk => PcNight ? new Color(0.62f, 0.76f, 1f, 1f) : new Color(0f, 0f, 0.50f, 1f);
        static Color PcHi => PcNight ? new Color(0.36f, 0.37f, 0.42f, 1f) : Color.white;
        static Color PcLo => PcNight ? new Color(0.02f, 0.02f, 0.03f, 1f) : PcDark;
        /// <summary>A web page's paper: its own light colour, or a dark tint of it.</summary>
        static Color PcPaper(Color light) =>
            PcNight ? new Color(light.r * 0.11f + 0.03f, light.g * 0.11f + 0.03f, light.b * 0.11f + 0.04f, 1f) : light;
        const float PcTaskH = 36f;

        // =================== shared plumbing ===================

        /// <summary>Before every rebuild: the taskbar goes, the body is whole again.</summary>
        void HomePcReset()
        {
            if (pcTaskbar != null) KillNow(pcTaskbar);
            pcTaskbar = null; pcFrame = null; pcPaper = null; pcScroll = null; pcStartBtn = null;
            pcDeskUp = false; pcIconRoot = pcStartRoot = pcDialRoot = pcAddrRoot = null; pcTaskKeys.Clear(); trkModel = null; trkHeld = false;   // desktop-1224: LifeHomeScreen.Windows.cs
            bodyBottomInset = 0f;
            phoneActs.Clear();
            phoneZero = null;
            PhoneLine.SetHost(this);   // this is where the phone is
            // A door only holds while the player is behind it.
            if (System.Array.IndexOf(tabIds, tab) >= 0)
            {
                if (tab != "phone") phoneDoor = "";
                if (tab != "inventory") invDoor = "";
                raceFromSite = false;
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
            if (!string.IsNullOrEmpty(phoneDoor) && t == phoneDoor) return !OverOn ? "phone" : string.IsNullOrEmpty(overDoorFrom) ? "main" : overDoorFrom;   // (the page the call was made from)
            if (GarageRoom.Ready && (t == "wheels" || t == "parts" || t == "prints")) return "garage";   // garage153: the inventory is in the room
            if (GarageRoom.Ready && t == "print") return "prints";
            if (!string.IsNullOrEmpty(invDoor) && t == invDoor) return "inventory";
            if (t == "mail") return mailFrom;
            if (mailDoor != "" && t == mailDoor) return "mail";
            if (raceFromSite && t == "rivals") return "computer";
            // The paper's two pages: the paper is on the computer, its desks on the phone.
            if (t == "market" || t == "junkyard") return OverOn ? "computer" : "phone";
            if (t == "wheels" || t == "parts") return "inventory";
            return null;
        }

        /// <summary>B / Escape / BACK inside the computer and the phone. True when it was theirs.</summary>
        bool HomePcBack()
        {
            if (tab == "popup") { ClosePopup(false); return true; }
            // MY CARS' list (round COMPUTER 3): B is the stage again.
            if (tab == "garage" && garageList) { garageList = false; Rebuild(); return true; }
            if (tab == "computer" && PcDeskOn) return PcDeskBack();   // desktop-1224: a page back, then the window, then the house
            // The Start menu: B closes a sub-menu, then the menu.
            if (tab == "computer" && pcStart)
            {
                if (pcStartSub != "") { pcStartSub = ""; pcStartPage = 0; } else pcStart = false;
                Rebuild();
                return true;
            }
            if (tab == "computer" && pcView == "site") { PcSiteBack(); return true; }
            // A window closes to the desktop; from the desktop, B is the house menu's own way out.
            if (tab == "computer" && pcView == "map") { pcView = "desktop"; Rebuild(); return true; }
            if (tab == "computer" && pcView == "ranks") { if (pcRankPage != "ladder") PcGoRanks("ladder"); else { pcView = "desktop"; Rebuild(); } return true; }
            if (tab == "phone" && PhoneLine.Now != null && string.IsNullOrEmpty(phonePlace)) { PhoneLine.HangUp(); return true; }
            if (tab == "phone" && !string.IsNullOrEmpty(phonePlace))
            {
                if (TowStepBack()) return true;   // round MENUS-1217: a tow call goes back one step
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
            if (garageRoomBuilt != GarageRoom.Ready)   // LAB "garageroom" flipped under the page
            {
                if (tab == "inventory" || tab == "wheels" || tab == "parts" || tab == "toolbox" || tab == "garagejack" || tab == "garagegas") tab = "garage";
                Relayout();
                return true;
            }
            if (overBuilt != OverOn)   // LAB "phoneover" or "phonetalk" flipped under the page
            {
                if (tab == "phone") tab = "main";
                Relayout();
                return true;
            }
            if (pcSitesBuilt != PcSites.On)   // LAB "pcsites" flipped under the page (round MENUS-1217)
            {
                if (!PcSites.On && (pcView == "ranks" || tab == "prints" || tab == "print")) { pcView = "desktop"; if (tab != "computer") tab = GarageRoom.Ready ? "garage" : "inventory"; }
                Relayout();
                pcSitesBuilt = PcSites.On;
                return true;
            }
            if (TickPcDesk()) return true;   // desktop-1224: LAB "pcdesk", the windows' own keys
            if (!string.IsNullOrEmpty(Places.lastHeard) && statusText == null)
            {
                string heard = Places.lastHeard;
                Places.lastHeard = null;
                Toast(heard);
            }
            // LAB "relations" flipped under the page (round RELATIONS): the map, a page, the phone list.
            if (RelationsFlipped()) { Rebuild(); return true; }
            if (!HomeMenu.On) return false;
            PhoneLineTick();

            if (PcDialling)
            {
                if (pcDialStart < 0f) { pcDialStart = Time.unscaledTime; PcSounds.Play(PcSounds.Cue.Modem); }
                float t = Time.unscaledTime - pcDialStart;
                bool skip = !PcSetOn && t > 0.35f && AnyPress();   // (owner, 2026-12-25: no skip)
                int step = (int)(t / PcDialStepSeconds);
                if (skip || step >= 3) { PcFinishDial(); return skip; }
                if (step != pcDialStep) { pcDialStep = step; Rebuild(); }
                return false;
            }

            var kb = Keyboard.current;
            // START, without a pointer: a pad's Y or START, the keyboard's TAB.
            if (tab == "computer")
            {
                var pad = Gamepad.current;
                if ((pad != null && (pad.buttonNorth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame)) ||
                    (kb != null && kb.tabKey.wasPressedThisFrame))
                {
                    PcToggleStart();
                    return true;
                }
            }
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
            if (HomeMenu.On) { BuildInventoryCards(); return; }   // MENUS-1222: LifeHomeScreen.ShopCards.cs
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
            if (Tapes.Enabled && !FootageUp) Door("TAPE SHELF", "tapes", null);
            if (PcSites.On) Door("PRINTED PAGES (" + (S.prints != null ? S.prints.Count : 0) + ")", "prints", () => { printListPage = 0; printOpen = -1; });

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
            Color hi = raised ? PcHi : PcNight ? PcLo : PcShade, lo = raised ? PcLo : PcHi;
            PcEdge(rt, "BevelT", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -t), Vector2.zero, hi);
            PcEdge(rt, "BevelL", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(t, 0f), hi);
            PcEdge(rt, "BevelB", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, t), lo);
            PcEdge(rt, "BevelR", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-t, 0f), Vector2.zero, lo);
        }

        /// <summary>Type on the desktop: the menu's font without its black
        /// outline (black type in a black outline fills in).</summary>
        Text PcText(string s, int size, float left, float top, float w, float h, Color ink,
                    TextAnchor align = TextAnchor.MiddleLeft, bool bold = false, Transform parent = null) =>
            PcTextOn(parent != null ? parent : body, s, size, left, top, w, h, ink, align, bold);

        static Text PcTextOn(Transform on, string s, int size, float left, float top, float w, float h, Color ink, TextAnchor align, bool bold)
        {
            var t = MenuKit.Label(on, s, size, new Vector2(0.5f, 1f),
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
                        UnityEngine.Events.UnityAction act, int size = 20, Color? face = null, Color? ink = null) =>
            PcButtonOn(body, label, left, top, w, h, act, size, face, ink);

        static Button PcButtonOn(Transform on, string label, float left, float top, float w, float h,
                                 UnityEngine.Events.UnityAction act, int size, Color? face, Color? ink)
        {
            var b = MenuKit.Button(on, label, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(left, w), top),
                new Vector2(w, h), act, size, face ?? PcFace);
            var t = b.GetComponentInChildren<Text>();
            if (t != null)
            {
                // (round MENUS-1217 r2, LAB pcsites) a greyed button's words stay readable on its face
                t.color = act != null ? (ink ?? PcInk) : PcSites.On ? (PcNight ? new Color(0.62f, 0.63f, 0.67f, 1f) : new Color(0.34f, 0.34f, 0.36f, 1f)) : PcShade;
                var ol = t.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                if (w >= 60f) MenuKit.FitOneLine(t, w - 16f);
            }
            var edge = b.transform.Find("Edge");
            if (edge != null) edge.gameObject.SetActive(false);
            PcBevel((RectTransform)b.transform, true);
            return b;
        }

        /// <summary>The same kit for a machine that stands somewhere else (the computer at Tony's, ShopScreen): one look, one
        /// set of colors, light and dark as the player has them.</summary>
        internal static class PcKit
        {
            public static Color Face => PcFace;
            public static Color Navy => PcNavy;
            public static Color Ink => PcInk;
            public static Color Dim => PcDim;
            public static Color Field => PcField;
            public static Color RowAlt => PcRowAlt;
            public static Color OnBright => PcOnBright;
            public static RectTransform Rect(Transform on, string name, float left, float top, float w, float h, Color bg) => PcRect(on, name, left, top, w, h, bg);
            public static void Bevel(RectTransform rt, bool raised, float t = 2f) => PcBevel(rt, raised, t);
            public static Text Word(Transform on, string s, int size, float left, float top, float w, float h, Color ink, TextAnchor align = TextAnchor.MiddleLeft, bool bold = false) =>
                PcTextOn(on, s, size, left, top, w, h, ink, align, bold);
            public static Button Press(Transform on, string label, float left, float top, float w, float h, UnityEngine.Events.UnityAction act, int size = 20, Color? face = null, Color? ink = null) =>
                PcButtonOn(on, label, left, top, w, h, act, size, face, ink);
        }

        /// <summary>The logo: a door, not a window. A leaf in its frame, two
        /// panels and a knob.</summary>
        static void PcDoor(Transform parent, float left, float top, float h)
        {
            if (PcSites.On) { PixLogo16(parent, left, top, h); return; }   // round MENUS-1217 r2: the new logo, 16 x 16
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
            if (pcDrawing != null) return PcDeskFrame(title, left, top, w, h);   // desktop-1224: one of several
            pcFrame = PcRect(body, "PcWindow", left, top, w, h, PcFace);
            PcBevel(pcFrame, true, 3f);
            PcRect(body, "PcTitleBar", left + 5f, top - 5f, w - 10f, 32f, PcNavy);
            PcDoor(body, left + 12f, top - 9f, 24f);
            float tw = w - 10f - 40f - (close != null ? 52f : 8f);
            MenuKit.FitOneLine(PcText(title, 20, left + (PcSites.On ? 44f : 38f), top - 5f, tw - (PcSites.On ? 6f : 0f), 32f, Color.white, bold: true), tw);
            // The close box: back to the desktop. A finger's width, in the title bar's corner.
            if (close != null) PcButton("X", left + w - 5f - 44f, top - 7f, 42f, 28f, close).gameObject.name = "Btn_X";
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
            if (pcDeskUp) return;   // desktop-1224: one desk and one task bar under every window (PcDeskChrome)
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
            // START works (owner, 2026-12-13: "Clicking Start Button does nothing"): a
            // click or a tap opens the Start menu; a pad's Y / START and TAB do the
            // same (TickHomePC). Sunken while the menu is open.
            var start = Cell("PcStart", new Vector2(0f, 0.5f), 4f, 112f, !pcStart);
            var startImg = start.GetComponent<Image>();
            startImg.raycastTarget = true;
            // A PAD STOP TOO (owner, 2026-12-19, slide 12: "No way to toggle through apps with a controller"): the
            // cursor reaches START like any icon, down from the last one (WireNavigation adds it to the page's rows).
            // A Button rather than PcClick, so a click, a tap and a pad's A are one handler.
            pcStartBtn = start.gameObject.AddComponent<Button>();
            pcStartBtn.targetGraphic = startImg;
            var sc = pcStartBtn.colors;
            sc.normalColor = Color.white;
            sc.highlightedColor = new Color(1.12f, 1.12f, 1.18f);
            sc.pressedColor = new Color(0.85f, 0.85f, 0.85f);
            sc.selectedColor = new Color(1.60f, 1.30f, 0.60f);   // the menus' gold pad cursor (MenuKit.Button)
            pcStartBtn.colors = sc;
            pcStartBtn.onClick.AddListener(PcToggleStart);
            PcDoor(start, -112f * 0.5f + 8f, -3f, 22f);
            Word(start, "Start", PcSites.On ? 38f : 30f, true);   // r3: a gap after the logo
            string tray = (PcOnline ? KolNet.Name + "  " : "") + LifeRules.SlotNames[Mathf.Clamp(S.slotIndex, 0, LifeRules.SlotCount - 1)];
            float full = MenuKit.HalfWidth * 2f, trayW = 190f;
            // Round PCMODEL-1215: on the modelled PC the house's header is not on the CRT, so the tray
            // carries the one figure of it a page can need (an event's entry is paid on line): the money.
            // (the same on a phone, where the computer has the header's room: ChromeFit)
            if (deviceLayout || pcCompact) { tray = MenuKit.Money(S.money) + "   " + tray; trayW = 360f; }
            float taskW = Mathf.Min(360f, full - 122f - trayW - 24f);
            if (!string.IsNullOrEmpty(task))
            {
                var run = Cell("PcTask", new Vector2(0f, 0.5f), 122f, taskW, false);
                Word(run, task, 8f, true);
            }
            // What a pad or a keyboard presses for START and for back, where there is room to say it.
            float hintL = 122f + taskW + 12f, hintW = full - hintL - trayW - 16f;
            if (hintW > 300f)
            {
                var hint = MenuKit.Label(pcTaskbar, "START: Y / TAB      BACK: B / ESC", 20, new Vector2(0f, 0.5f), new Vector2(hintL, 0f),
                    TextAnchor.MiddleLeft, PcDim, hintW, PcTaskH - 8f);
                var hol = hint.GetComponent<Outline>();
                if (hol != null) hol.enabled = false;
                if (hint.preferredWidth > hintW) hint.gameObject.SetActive(false);
            }
            var trayCell = Cell("PcTray", new Vector2(1f, 0.5f), -4f, trayW, false);
            Word(trayCell, tray, 8f, false);
        }

        // =================== COMPUTER ===================

        /// <summary>
        /// The desktop first; a program is a window over it (the map, a place's
        /// page); START's menu over either. The dial-up comes up once a play
        /// session, on the first thing that needs the net.
        /// </summary>
        void BuildComputer()
        {
            if (PcDeskOn) { BuildPcDesk(); return; }   // desktop-1224: LifeHomeScreen.Windows.cs
            if (pcView == "win") pcView = "desktop";
            if (pcStart) { BuildPcStart(); return; }
            if (PcDialling) { BuildPcDial(); return; }
            var p = pcView == "site" ? Places.ById(pcPlace) : null;
            if (p != null && Places.IsKnown(S, p)) BuildPcSite(p);
            else if (pcView == "ranks" && PcSites.On) BuildPcRanks();
            else if (pcView == "map" || pcView == "site") { pcView = "map"; BuildPcMap(); }
            else { pcView = "desktop"; BuildPcDesktop(); }
        }

        /// <summary>The page asked for needs the net, and this session has not dialled yet.</summary>
        bool PcDialling => tab == "computer" && !PcOnline && !pcStart && (pcView == "map" || pcView == "site" || pcView == "ranks" || (pcView == "web" && PcSetOn));

        void PcFinishDial()
        {
            PcOnline = true;
            pcDialStart = -1f;
            pcDialStep = 0;
            PcSounds.HangUp();
            PcSounds.Play(PcSounds.Cue.Online);
            Rebuild();
        }

        /// <summary>
        /// KOL, the dial-up: three steps in about four seconds, once a play
        /// session. No password: the box remembers. (LAB "deskset" off: any button skips it.)
        /// </summary>
        void BuildPcDial()
        {
            PcDesktop("Connect To " + KolNet.Name);
            // The desktop's own name, where the desktop shows: the door, and Windoors 98.
            PcDoor(body, ColL + 8f, -8f, 30f);
            PcText("Windoors 98", 22, ColL + 34f, -8f, 220f, 30f, Color.white, bold: true);
            PcDialWindow();
        }

        /// <summary>The dial-up's own window, in the middle of the desk.</summary>
        void PcDialWindow()
        {
            float H = BodyH - PcTaskH;
            bool skip = !PcSetOn;
            float w = Mathf.Min(ColW, 640f), h = Mathf.Min(H - 16f, skip ? 296f : 252f);
            float left = -w * 0.5f, top = -Mathf.Max(8f, (H - h) * 0.5f);
            float y = PcWindow("Connect To " + KolNet.Name, left, top, w, h, null);
            float x0 = left + 20f, cw = w - 40f;

            PcText(KolNet.Name, 44, x0, y, 110f, 52f, PcAccentInk, bold: true);
            PcText("dial-up internet", 22, x0 + 116f, y + 2f, cw - 116f, 28f, PcInk, bold: true);
            MenuKit.FitOneLine(PcText("Charlotte, N.C.  ·  28,800 bps", 20, x0 + 116f, y - 26f, cw - 116f, 24f, PcDim), cw - 116f);
            y -= 62f;

            string[] steps = { "1  DIALING", "2  HANDSHAKE", "3  ONLINE" };
            float gap = 10f, bw = (cw - gap * 2f) / 3f, bh = Mathf.Clamp(h - (skip ? 250f : 196f), 40f, 70f);
            for (int i = 0; i < 3; i++)
            {
                bool lit = pcDialStep >= i;
                var box = PcRect(body, "PcStep" + i, x0 + i * (bw + gap), y, bw, bh, lit ? new Color(1f, 0.95f, 0.55f, 1f) : PcField);
                PcBevel(box, false);
                MenuKit.FitOneLine(PcText(steps[i], 20, x0 + i * (bw + gap) + 4f, y, bw - 8f, bh, lit ? PcOnBright : PcDim,
                    TextAnchor.MiddleCenter, lit), bw - 8f);
            }
            y -= bh + 12f;
            string status = pcDialStep <= 0 ? "Dialing 555-0100"
                : pcDialStep == 1 ? "The modem is talking"
                : "Password saved. Signing on";
            MenuKit.FitOneLine(PcText(status, 20, x0, y, cw, 26f, PcInk), cw);
            y -= 36f;
            if (skip)
            {
                float sw = Mathf.Min(cw, 360f);
                PcButton("SKIP  (ANY BUTTON)", left + (w - sw) * 0.5f, y, sw, 44f, PcFinishDial);
                y -= 44f;
            }
            PcWindowEnd(y - (skip ? 16f : 8f));
        }

        void OpenSite(Place p)
        {
            if (p == null) return;
            // BACK from the page returns to where it was opened from: the map, or the desktop.
            if (!(tab == "computer" && pcView == "site")) pcSiteFrom = tab == "computer" && pcView == "map" && !pcStart ? "map" : "desktop";
            pcStart = false;
            pcStartSub = "";
            pcFromBoard = false;
            pcPageScroll = 0f;
            pcCarShow = -1;   // (a dealer's site opens on its line-up: LifeHomeScreen.DealerSite.cs)
            pcLotFocus = -1;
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
                case PlaceKind.Strip: return new Color(1f, 0.72f, 0.20f, 1f);
                case PlaceKind.Insurer: return new Color(0.70f, 0.82f, 1f, 1f);
                case PlaceKind.Dyno: return new Color(1f, 0.66f, 0.14f, 1f);
                case PlaceKind.Clothes: return new Color(1f, 0.62f, 0.62f, 1f);
                case PlaceKind.Wheels: return new Color(0.74f, 0.84f, 0.94f, 1f);
                default: return new Color(0.70f, 0.70f, 0.70f, 1f);
            }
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
                PcRect(body, "PcTr", x0, y, cw, RowH, PcField);
                MenuKit.FitOneLine(PcText(empty, 20, x0 + 6f, y, cw - 12f, RowH, PcDim), cw - 12f);
                y -= RowH;
            }
            for (int r = 0; r < rows.Count; r++)
            {
                PcRect(body, "PcTr", x0, y, cw, RowH, r % 2 == 0 ? PcField : PcRowAlt);
                cx = x0;
                for (int c = 0; c < head.Length && c < rows[r].Length; c++)
                {
                    float colW = cw * frac[c];
                    var cell = PcText(rows[r][c] ?? "", 20, cx + 6f, y, colW - 10f, RowH, PcInk);
                    if (PcDeskOn)
                    {   // desktop-1224: smaller type, then the car's short name, before any cut
                        string full = cell.text, brief = ShortCar(full);
                        if (!FitNoCut(cell, colW - 10f) && brief.Length > 0 && brief != full) { cell.text = brief; cell.fontSize = 20; FitNoCut(cell, colW - 10f); }
                    }
                    MenuKit.FitOneLine(cell, colW - 10f);
                    cx += colW;
                }
                y -= RowH;
            }
            y -= 12f;
        }

        void PcCall(Place p)
        {
            if (OverOn) { PhoneRing(p.id); return; }
            phonePlace = p.id;
            towStep = 0;
            phoneFrom = "computer";
            phoneSaid = "";
            phoneOptPage = 0;
            tab = "phone";
            Rebuild();
        }

        void SiteJunkyard(ref float y, float px, float pw)
        {
            var car = S.ActiveCar;
            var spec = car != null ? CarCatalog.Get(car) : null;
            PcPara(car != null ? "Prices quoted for your " + car.displayName + ". A part that does not fit it is priced as a spare for your shelf."
                               : "No car on file: every part is priced as a spare for your shelf.", 20, px, ref y, pw, PcInk);
            // round MENU-OPEN: the part the yard holds for this player, said first.
            var heldPart = Junkyard.Held(S);
            if (heldPart != null)
                PcPara("HELD FOR YOU: " + YardHoldLine(heldPart) + " Pay at the yard's counter.", 20, px, ref y, pw, PcInk, bold: true);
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
                        Shown.Of(part.label), Junkyard.GradeWord(part.grade),
                        q.available ? MenuKit.Money(q.price) : MenuKit.Money(Junkyard.RackKeepPrice(part)) + " spare",
                        Junkyard.IsHeld(S, part) ? "HELD" : days + "d",   // round MENU-OPEN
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
            // (round MENUS-1214 part B) the cars for sale as cards with their pictures, as on the dealer's site
            if (DealerPics.On && rows.Count > 0) PaperCards(ref y, px, pw);
            else
            PcTable(ref y, px, pw, new[] { "CAR", "MILES", "COND", "ASKING" }, new[] { 0.60f, 0.16f, 0.09f, 0.15f },
                rows, new Color(0.25f, 0.25f, 0.25f, 1f), "No cars this week.");

            Head(ref y, "CARS - the clubs");
            var clubWire = S.clubNews;
            if (clubWire != null && clubWire.Count > 0)
                for (int i = clubWire.Count - 1, shown = 0; i >= 0 && shown < 2; i--, shown++) Line(ref y, clubWire[i]);
            else Line(ref y, "Nothing filed this week.");
            y -= 6f;
            Head(ref y, "SPORTS - off the street");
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
                    jobs.Add(new[] { Shown.Of(j.label), jc != null ? jc.displayName : "", LifeRules.DateLabel(j.readyDay) });
                }
            MenuKit.FitOneLine(PcText("YOUR JOBS ON THE LIFT", 20, px, y, pw, 26f, PcInk, bold: true), pw);
            y -= 28f;
            PcTable(ref y, px, pw, new[] { "JOB", "CAR", "READY" }, new[] { 0.42f, 0.30f, 0.28f },
                jobs, new Color(0.55f, 0.08f, 0.06f, 1f), "Nothing of yours is in the shop.");
            PcPara("Repairs and service are quoted for the car, by phone.", 20, px, ref y, pw, PcInk);
        }

        void SitePaint(ref float y, float px, float pw)
        {
            var jobs = new List<string[]>();
            if (S.pendingParts != null)
                foreach (var j in S.pendingParts)
                {
                    if (j == null || j.venue != CarWhere.VenuePaint) continue;
                    var jc = S.FindCar(j.carId);
                    jobs.Add(new[] { Shown.Of(j.label), jc != null ? jc.displayName : "", LifeRules.DateLabel(j.readyDay) });
                }
            MenuKit.FitOneLine(PcText(BodyShop.On ? "YOUR CARS IN THE SHOP" : "YOUR CARS IN THE BOOTH", 20, px, y, pw, 26f, PcInk, bold: true), pw);
            y -= 28f;
            PcTable(ref y, px, pw, new[] { "JOB", "CAR", "READY" }, new[] { 0.42f, 0.30f, 0.28f },
                jobs, new Color(0.45f, 0.10f, 0.55f, 1f), BodyShop.On ? "Nothing of yours is in the shop." : "Nothing of yours is in the booth.");
            PcPara(BodyShop.On ? "Dents, bumpers, glass, rust: straightened first, then painted. Estimates are free: call, or bring it in." : "The colors and the price depend on the car. Call for the paint desk.", 20, px, ref y, pw, PcInk);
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
            public UnityEngine.Events.UnityAction onYes, onNo;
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
            else if (!yes && p != null && p.onNo != null) p.onNo();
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
                    popup = new HomePopup { title = "NO ELIGIBLE CAR", yes = "SIGN UP ANYWAY - " + MenuKit.Money(Events.FeeFor(S, pev)), onYes = () => { }, no = "NOT NOW",
                        text = Events.NoEligibleCarLine(S, pev) ?? "You have a car the " + pev.name + " takes." };
                    popupReturn = tab;
                    tab = "popup";
                }
            }
            if (tab == "popup" && popup == null) tab = popupReturn;   // a pop-up page with nothing to say
            if (RingGate()) return;   // v36: a shop calls back (LifeHomeScreen.PhoneTalk.cs)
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
            if (OverOn) { PhoneRing("event:" + ev.id, PhoneLine.AboutEvent, ev.id); return; }   // its organizer signs him up (PhoneTalk.Events.cs)
            UnityEngine.Events.UnityAction go = () =>
            {
                bool ok = Events.SignUp(S, ev, out string line);
                if (ok) PrintEventMaps(ev);   // round MENUS-1217: the track maps come off the printer
                LifeSimManager.Save();
                Rebuild();
                Toast(ok ? (PcSites.On ? line + " - TRACK MAPS PRINTED" + PrintsWhere : line) : line.ToUpperInvariant());
            };
            string warn = Events.NoEligibleCarLine(S, ev);
            if (warn == null) { go(); return; }
            ShowPopup("NO ELIGIBLE CAR", warn, "SIGN UP ANYWAY - " + MenuKit.Money(Events.FeeFor(S, ev)), go, "NOT NOW");
        }

        // =================== PHONE ===================

        void PhoneHangUp()
        {
            if (OverUp) { OverHang(); return; }
            if (PhoneLine.Now != null) { PhoneLine.HangUp(); return; }   // (the page he called from again: LifeHomeScreen.PhoneLine.cs)
            towStep = 0;
            towDest = null;
            phoneHoldShelf = HoldNotPicking;
            phonePlace = "";
            phoneFrom = "";
            phoneSaid = "";
            TalkDrop();
            Rebuild();
        }

        /// <summary>From a call that a web page's CALL made: that page again.</summary>
        void PhoneBackToPage()
        {
            if (PhoneLine.Now != null) { PhoneLine.HangUp(); return; }
            string id = phonePlace;
            phonePlace = "";
            phoneFrom = "";
            phoneSaid = "";
            TalkDrop();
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
            if (OverOutSays()) return;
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
                    YardHoldOptions(o);   // round MENU-OPEN: the hold (was a greyed row)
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
                        PhoneSay("\"No appointment. Bring the car in any block, or have it towed in, and order at the counter. A car left with us waits until you pick it up.\"")));
                    break;
                }
                case PlaceKind.Paint:
                {
                    o.Add(new PhoneOption("HOW MUCH FOR A REPAINT?", () =>
                        PhoneSay("\"It depends on the car and the color. The chart is at the counter, and so is the till: drive in, or take a cab (" + cab + ").\"")));
                    o.Add(new PhoneOption("DO I NEED TO BOOK THE BOOTH?", () =>
                        PhoneSay("\"No. Bring the car in, or have it towed in, and pick the color at the counter. It is back the next morning.\"")));
                    break;
                }
                case PlaceKind.Paper:
                {
                    // The paper's desk: every advert, and the player's own. A car is
                    // bought at the seller's, so an advert's page offers the visit.
                    o.Add(new PhoneOption("THE CLASSIFIEDS DESK - EVERY AD, AND YOUR OWN", () => { buyTarget = null; PhoneDoor("market"); }));
                    if (S.newspaper != null)
                        foreach (var l in S.newspaper)
                        {
                            if (o.Count >= 7) break;
                            var captured = l;
                            o.Add(new PhoneOption("ARRANGE TO SEE A CAR - " + MenuKit.Money(l.price),
                                () => { if (OverOutSays()) return; buyTarget = captured; phoneDoor = "market"; tab = "buy"; Rebuild(); }, l.displayName));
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
                    o.Add(new PhoneOption("THE CLUB'S PAGE - BOARD, PERKS, MATCHES",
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

        /// <summary>Which step of the tow call is on the phone (round MENUS-1217, owner 12-17: "Very unintuitive
        /// way to call tow truck. 1 cycles through cars ..., 3 cycles through tow locations, 4 sends driver"):
        /// 0 WHICH CAR? (every car, one row each, where it is and what is wrong), 1 WHAT / WHERE TO? (each place
        /// with its price, and fuel brought), 2 the summary and SEND THE TRUCK. BACK goes one step. Page state.</summary>
        int towStep;

        /// <summary>A tow call one step back (BACK / B). True when there was a step to go back to.</summary>
        bool TowStepBack()
        {
            var p = Places.ById(phonePlace);
            if (tab != "phone" && !OverUp || p == null || (p.kind != PlaceKind.Tow && p.kind != PlaceKind.Insurer) || towStep <= 0) return false;
            towStep--;
            phoneSaid = "";
            phoneOptPage = 0;
            Rebuild();
            return true;
        }

        /// <summary>What is wrong with a car, in the words of a tow call; null = nothing a truck is for.</summary>
        string TowTrouble(OwnedCar car)
        {
            if (CrashFates.Undrivable(car)) return "WON'T DRIVE";
            if (CarWhere.Away(S, car)) return CarWhere.BlockedReason(S, car);
            if (car.fuel < 10f) return "TANK NEARLY EMPTY (" + Mathf.RoundToInt(car.fuel) + "%)";
            return null;
        }

        /// <summary>A car's name on the tow call: with what tells it from another car of the player's that has the same name.</summary>
        string TowName(OwnedCar car) => PhoneTalk.CarTold(S.cars, car);

        void TowOptions(List<PhoneOption> o, bool insured)
        {
            var cars = S.cars;
            if (cars == null || cars.Count == 0) { o.Add(new PhoneOption("NO CAR ON FILE", null)); return; }
            var tc = S.FindCar(towCarId);
            if (tc == null) towStep = 0;
            string Back(string to) => "BACK - " + to;

            // ---- 1. WHICH CAR? One row each: the car, where it is, what is wrong. Cars in trouble first. ----
            if (towStep <= 0)
            {
                towStep = 0;
                if (string.IsNullOrEmpty(phoneSaid)) phoneSaid = "\"" + (insured ? HomeCalls.InsurerName + ", roadside claims" : HomeCalls.TowName) + ". Which car?\"";
                var order = new List<OwnedCar>(cars);
                order.Sort((a, b) => (TowTrouble(a) == null ? 1 : 0).CompareTo(TowTrouble(b) == null ? 1 : 0));
                // v36: he has just taken one to a shop - one press and the player tells them about it.
                var sent = PhoneTalkOn ? S.FindCar(towDoneCar) : null;
                var sentTo = sent != null ? CarWhere.StandPlace(S, sent) : null;
                if (PhoneTalk.Has(sentTo))
                    o.Add(new PhoneOption("CALL " + sentTo.name + " ABOUT IT", () => TalkThrough(sentTo, sent), "TELL THEM WHAT YOU WANT DONE"));
                foreach (var c in order)
                {
                    var car = c;
                    string where = CarWhere.Away(S, car) ? CarWhere.WhereName(S, car).ToUpperInvariant() : "AT HOME";
                    string wrong = TowTrouble(car);
                    o.Add(new PhoneOption(TowName(car).ToUpperInvariant(),
                        () => { towCarId = car.id; towDest = null; towStep = 1; phoneSaid = ""; phoneOptPage = 0; Rebuild(); },
                        where + "  -  " + (wrong != null ? wrong.ToUpperInvariant() : "NOTHING WRONG, FUEL " + Mathf.RoundToInt(car.fuel) + "%")));
                }
                if (PhoneTalkOn)
                {
                    // v36: their number only where a policy does cover it, and one press away
                    if (!insured && S.cars.Exists(c => c != null && HomeCalls.RoadsideRefusal(S, c) == null))
                        o.Add(new PhoneOption("CALL " + HomeCalls.InsurerName + " INSTEAD", () => DialOther("insurer"), "YOUR POLICY PAYS FOR THE TRUCK"));
                }
                else if (!insured)
                    o.Add(new PhoneOption("ON YOUR INSURANCE? RING " + HomeCalls.InsurerName, () =>
                        PhoneSay("\"If your policy covers roadside help, call them first: " + HomeCalls.InsurerName + ", " +
                                 (Places.ById("insurer")?.phone ?? "") + ". Otherwise you pay the driver.\"")));
                return;
            }

            string carName = TowName(tc);
            string cover = insured ? HomeCalls.RoadsideRefusal(S, tc) : null;
            string towPrice = insured ? "ON THE POLICY" : MenuKit.Money(HomeCalls.TowFee);

            // ---- 2. WHERE TO? Each place with its price; fuel brought where the car stands at home. ----
            if (towStep == 1)
            {
                if (string.IsNullOrEmpty(phoneSaid))
                    phoneSaid = "\"The " + TowName(tc) + ", " + (CarWhere.Away(S, tc) ? CarWhere.WhereName(S, tc) : "at your house") + ". Where to?\"" +
                                (insured ? "   " + (cover == null ? "Covered: " + HomeCalls.RoadsideLeft(S) + " of " + HomeCalls.RoadsideFreePerMonth + " call-outs left this month."
                                                                    : "Not covered: " + cover + ".") : "");
                foreach (var d in TowDests(tc))
                {
                    string dest = d;
                    string no = HomeCalls.TowRefusal(S, tc, dest, insured);
                    o.Add(new PhoneOption("TOW TO " + DestName(dest).ToUpperInvariant() + "  -  " + (no == null ? towPrice : no.ToUpperInvariant()),
                        no == null ? (UnityEngine.Events.UnityAction)(() => { towDest = dest; towStep = 2; phoneSaid = ""; phoneOptPage = 0; Rebuild(); }) : null));
                }
                string noFuel = !insured ? HomeCalls.FuelRefusal(S, tc)
                    : CarWhere.Away(S, tc) ? "the car is at a shop"
                    : tc.fuel >= 99.5f ? "the tank is full"
                    : cover;
                string fuelPrice = insured ? "ON THE POLICY" : MenuKit.Money(LifeRules.CallOutRefuelCost(tc));
                o.Add(new PhoneOption("BRING FUEL, TANK FILLED  -  " + (noFuel == null ? fuelPrice : noFuel.ToUpperInvariant()),
                    noFuel == null ? (UnityEngine.Events.UnityAction)(() => { towDest = "#fuel"; towStep = 2; phoneSaid = ""; phoneOptPage = 0; Rebuild(); }) : null));
                o.Add(new PhoneOption(Back("WHICH CAR?"), () => TowStepBack()));
                return;
            }

            // ---- 3. The summary and SEND THE TRUCK. ----
            bool fuelRun = towDest == "#fuel";
            string from = CarWhere.Away(S, tc) ? CarWhere.WhereName(S, tc) : "your house";
            if (fuelRun)
            {
                int cost = LifeRules.CallOutRefuelCost(tc);
                string price = insured ? "ON THE POLICY" : MenuKit.Money(cost);
                phoneSaid = "\"Fuel brought to the " + carName + " at " + from + ", tank filled. " +
                            (insured ? "It's on your policy.\"" : "You pay the driver " + price + " when the truck comes.\"");
                o.Add(new PhoneOption("SEND THE TRUCK, " + price, () =>
                {
                    string err = insured ? HomeCalls.BringFuelInsured(S, tc) : HomeCalls.BringFuel(S, tc);
                    LifeSimManager.Save();
                    towDest = null; towStep = 0; phoneSaid = "";
                    Rebuild();
                    Toast(err != null ? err.ToUpperInvariant()
                        : insured ? "TANK FILLED - ON THE INSURER" : "TANK FILLED - " + MenuKit.Money(cost) + " PAID TO THE DRIVER");
                }));
            }
            else
            {
                string dest = towDest ?? "";
                string noTow = HomeCalls.TowRefusal(S, tc, dest, insured);
                int owedThere = ShopTalk.BillOf(S, tc);   // v36: the shop is paid before the car leaves it
                phoneSaid = "\"The " + carName + " from " + from + " to " + (string.IsNullOrEmpty(dest) ? "your house" : DestName(dest)) + ". " +
                            (insured ? "It's on your policy." : "You pay the driver " + towPrice + " when the truck comes.") +
                            (owedThere > 0 ? " And " + from + " wants its " + MenuKit.Money(owedThere) + " first." : "") + "\"";
                o.Add(new PhoneOption(noTow == null ? "SEND THE TRUCK, " + towPrice : "SEND THE TRUCK - " + noTow.ToUpperInvariant(),
                    noTow == null ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        string err = HomeCalls.Tow(S, tc, dest, insured);
                        LifeSimManager.Save();
                        towDest = null; towStep = 0; phoneSaid = "";
                        if (err == null && PhoneTalkOn && PhoneTalk.Has(Places.ById(dest)))   // v36
                        {
                            towDoneCar = tc.id;
                            phoneSaid = "\"The " + carName + " is on the hook. They'll have it at " + PhoneTalk.Title(DestName(dest)) + " before you find your shoes.\"";
                        }
                        Rebuild();
                        Toast(err != null ? err.ToUpperInvariant()
                            : ShortCarName(tc).ToUpperInvariant() + " TOWED TO " + DestName(dest) + (insured ? " - ON THE INSURER" : " - " + towPrice + " TO THE DRIVER"));
                    }) : null));
            }
            o.Add(new PhoneOption(Back("WHERE TO?"), () => TowStepBack()));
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
            void Ride(string name, string page, System.Action before, string why = null)
            {
                o.Add(new PhoneOption(PhoneTalkOn ? "TO " + name : "TO " + name + " AND BACK - " + MenuKit.Money(HomeCalls.TaxiReturnFare) +
                                      (no == null ? ", ONE BLOCK" : " (SHORT)"),
                    no == null ? Timed("THE CAB THERE AND BACK", "GO ANYWAY", () =>
                    {
                        if (OverOutSays()) return;
                        string err = HomeCalls.TaxiTo(S, page, name);
                        if (err != null) { Toast(err); return; }
                        LifeSimManager.Save();
                        before?.Invoke();
                        phoneDoor = page;
                        tab = page;
                        Rebuild();
                        Toast("THE CAB SETS YOU DOWN AT " + name + " - " + MenuKit.Money(HomeCalls.TaxiReturnFare) + " THERE AND BACK");
                    }) : null, PhoneTalkOn ? why ?? "" : null));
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
                }, ShopTalk.CardState(S, place, out string why, out _) > 0 ? why : null);
            }
            foreach (var sp in Places.Listed(S)) if (PlaceShops.Is(sp.id)) { var shop = sp; Ride(shop.name, PlaceShops.PageOf(shop.id), () => HomeCalls.TaxiPlaceId = shop.id, PlaceShops.ClothesId == shop.id ? "CLOTHES" : "WHEELS"); }
            Ride(Junkyard.YardName, "junkyard", null, Junkyard.Held(S) != null ? "HOLDING A PART FOR YOU" : null);
            if (PhoneTalkOn && string.IsNullOrEmpty(phoneSaid))   // v36: the fare is said once
                phoneSaid = "\"" + PhoneTalk.Title(HomeCalls.TaxiName.TrimEnd('.')) + ". Where to? It's " + MenuKit.Money(HomeCalls.TaxiReturnFare) + " there and back, and I'll wait.\"" +
                            (no != null ? " You are short: " + no + "." : " It takes one block.");
            if (!PhoneTalkOn) o.Add(new PhoneOption("TO SEE A CAR FROM THE PAPER - NO CAB NEEDED, RING THE HERALD", null));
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
            PcPara("To a shop, or home from one: the hook-up, paid to the driver when the truck comes. On full coverage? Call your insurer first.", 20, px, ref y, pw, PcInk);
        }

        /// <summary>The insurer's web page (v32): the roadside cover, plainly.</summary>
        void SiteInsurer(ref float y, float px, float pw)
        {
            var rows = new List<string[]>
            {
                new[] { "FULL COVERAGE", "a tow or fuel brought, free, " + HomeCalls.RoadsideFreePerMonth + " a month" },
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
            PcPara(HomeCalls.RoadsideLeft(S) + " of " + HomeCalls.RoadsideFreePerMonth + " free service calls left this month. Call the number to send a truck.",
                20, px, ref y, pw, PcInk);
        }

        void SiteTaxi(ref float y, float px, float pw)
        {
            var fares = new List<string[]>();
            foreach (var name in new[] { CarWhere.DealerName, CarWhere.MechanicName, CarWhere.PaintName, Junkyard.YardName })
                fares.Add(new[] { PcDeskOn ? name : "YOUR HOUSE TO " + name + " AND BACK", MenuKit.Money(HomeCalls.TaxiReturnFare) });
            PcTable(ref y, px, pw, new[] { PcDeskOn ? "FROM YOUR HOUSE AND BACK, TO" : "RIDE", "FARE" }, new[] { 0.72f, 0.28f }, fares, new Color(0.20f, 0.20f, 0.20f, 1f), "");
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
