using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// ROUND COMPUTER 2 (owner, 2026-12-13, PC113): "Navigation on computer is
    /// extremely poor. Clicking Start Button does nothing. No desktop with
    /// icons. There should be light/dark mode for browser and desktop theme."
    /// "Phone is very unintuitive to use, with options off screen." "player
    /// should never have to scroll down to see options off screen."
    ///
    /// So:
    ///  - THE DESKTOP: a wallpaper and large icons, each of which does
    ///    something (the map, the events board, the paper, the phone book, the
    ///    calendar, KOL). A program is a window over it; X closes it back.
    ///  - START works: PROGRAMS, PLACES (every place the player knows, straight
    ///    to its page), SETTINGS (the theme), SHUT DOWN. A click or a tap; a
    ///    pad's Y / START; TAB.
    ///  - LIGHT AND DARK (PcNight, remembered): the desktop, the windows, the
    ///    taskbar, the Start menu and the ordinary places' pages.
    ///  - FINDING YOUR WAY: every browser window has BACK, HOME and MAP in the
    ///    same three places, and X.
    ///  - NO SCROLL FOR OPTIONS: every control of the computer and the phone
    ///    is on screen at once. A list that is longer than its room turns its
    ///    last cell into MORE; a page's read-only text scrolls in its own box
    ///    under the fixed bar (PAGE UP / PAGE DOWN for a pad).
    ///  - THE PHONE: who you can call as a grid of tiles; a call as who
    ///    answered, one line, and the numbered options in one or two columns,
    ///    HANG UP and BACK TO THE WEB PAGE fixed at the foot.
    /// </summary>
    public partial class LifeHomeScreen
    {
        // ---------------- the theme ----------------
        const string PcNightKey = "psx.pc.night";
        static int pcNight = -1;

        /// <summary>The DARK theme of the computer. A preference (PlayerPrefs),
        /// not a save field; a test run neither reads the owner's nor writes it.</summary>
        public static bool PcNight
        {
            get
            {
                if (pcNight < 0) pcNight = Application.isBatchMode ? 0 : PlayerPrefs.GetInt(PcNightKey, 0);
                return pcNight == 1;
            }
            set
            {
                pcNight = value ? 1 : 0;
                if (Application.isPlaying && !Application.isBatchMode)
                {
                    PlayerPrefs.SetInt(PcNightKey, pcNight);
                    PlayerPrefs.Save();
                }
            }
        }

        // ---------------- state ----------------
        /// <summary>The Start menu is open, and which of its menus ("" = its first).</summary>
        bool pcStart;
        string pcStartSub = "";
        /// <summary>Which page of a list longer than its room (MORE turns it).</summary>
        int pcStartPage, pcListPage, phoneListPage, phoneOptPage;
        /// <summary>Where BACK from a place's page goes: "map" or "desktop".</summary>
        string pcSiteFrom = "map";
        /// <summary>How far down its text the open page is (0 = the top).</summary>
        float pcPageScroll;
        ScrollRect pcScroll;

        void PcToggleStart()
        {
            if (tab != "computer" || PcBooting || PcLeaned) return;   // (leaned back, the screen's own keys are out of reach)
            pcAddrOpen = false;
            pcStart = !pcStart;
            pcStartSub = "";
            pcStartPage = 0;
            Rebuild();
        }

        void PcGoDesktop()
        {
            if (PcDeskOn) { PcClose(pcLive); return; }   // desktop-1224: X closes this window; the others stay
            pcStart = false;
            pcStartSub = "";
            pcView = "desktop";
            tab = "computer";
            Rebuild();
        }

        void PcGoMap()
        {
            pcStart = false;
            pcStartSub = "";
            if (!PcOnline) { pcDialStart = -1f; pcDialStep = 0; }
            pcView = "map";
            tab = "computer";
            Rebuild();
        }

        /// <summary>BACK on a place's page: an event's page to the board it came
        /// off, anything else to where it was opened from.</summary>
        void PcSiteBack()
        {
            var at = Places.ById(pcPlace);
            // (round MENUS-1214 part B) a dealer's car page goes back to the line-up, on the screen that holds the car
            if (pcCarShow >= 0 && at != null && (at.kind == PlaceKind.Dealer || at.kind == PlaceKind.Paper) && DealerPics.On)
            {
                pcLotFocus = pcCarShow;
                pcCarShow = -1;
                Rebuild();
                return;
            }
            pcPageScroll = 0f;
            if (pcFromBoard && at != null && at.onBoard) { pcFromBoard = false; pcPlace = Places.BoardId; }
            else pcView = pcSiteFrom == "map" ? "map" : "desktop";
            Rebuild();
        }

        // ---------------- fitting a list into its room ----------------

        struct PcFitGrid
        {
            public int cols, rows, perPage, pages, page;
            public float cellW;
            /// <summary>Longer than the room: the last cell of each page is MORE.</summary>
            public bool paged;
        }

        /// <summary>
        /// A list of <paramref name="n"/> cells in a room: as few columns as
        /// hold it, never more rows than fit. When it still does not fit, each
        /// page keeps its last cell for MORE (the owner's rule: no list runs
        /// off the bottom).
        /// </summary>
        static PcFitGrid PcFit(int n, float areaW, float areaH, float minCellW, float cellH, float gap, int maxCols, ref int page)
        {
            var g = new PcFitGrid();
            int rowsFit = Mathf.Max(1, Mathf.FloorToInt((areaH + gap) / (cellH + gap)));
            int colsFit = Mathf.Clamp(Mathf.FloorToInt((areaW + gap) / (minCellW + gap)), 1, Mathf.Max(1, maxCols));
            g.cols = Mathf.Clamp(Mathf.CeilToInt(n / (float)rowsFit), 1, colsFit);
            g.rows = rowsFit;
            g.paged = n > g.cols * g.rows;
            g.perPage = Mathf.Max(1, g.cols * g.rows - (g.paged ? 1 : 0));
            g.pages = Mathf.Max(1, Mathf.CeilToInt(n / (float)g.perPage));
            page = ((page % g.pages) + g.pages) % g.pages;
            g.page = page;
            g.cellW = (areaW - gap * (g.cols - 1)) / g.cols;
            return g;
        }

        // ---------------- the programs ----------------

        struct PcProgram
        {
            public string id, label;
            public System.Action run;
        }

        /// <summary>What the desktop's icons and START > PROGRAMS open. Every one does something.</summary>
        List<PcProgram> PcPrograms()
        {
            var list = new List<PcProgram>();
            list.Add(new PcProgram { id = "map", label = "CITY MAP", run = PcGoMap });
            var board = Places.ById(Places.BoardId);
            if (board != null && Places.IsKnown(S, board))
                list.Add(new PcProgram { id = "events", label = "EVENTS BOARD", run = () => OpenSite(board) });
            var paper = Places.ById("herald");
            if (paper != null && Places.IsKnown(S, paper))
                list.Add(new PcProgram { id = "herald", label = "THE HERALD", run = () => OpenSite(paper) });
            list.Add(new PcProgram
            {
                id = "phonebook", label = "PHONE BOOK",
                run = () => { pcStart = false; pcStartSub = ""; if (OverOn) { Rebuild(); PhoneTakeOut(); return; } phonePlace = ""; phoneFrom = ""; phoneSaid = ""; phoneListPage = 0; tab = "phone"; Rebuild(); },
            });
            list.Add(new PcProgram
            {
                id = "calendar", label = "CALENDAR",
                run = () => { pcStart = false; pcStartSub = ""; calView = CalView.Week; calWeekDay = S.day; tab = "main"; Rebuild(); },
            });
            // KOL: the connect moment (once a session), then the map.
            list.Add(new PcProgram { id = "lol", label = KolNet.Name + (PcOnline ? "  (ONLINE)" : "  (CONNECT)"), run = PcGoMap });
            return list;
        }

        /// <summary>An icon, drawn from rectangles: no picture file, nobody's logo.</summary>
        void PcIcon(Transform p, string id, float l, float t, float s)
        {
            Color paperC = new Color(0.96f, 0.96f, 0.93f, 1f), ink = new Color(0.10f, 0.10f, 0.12f, 1f);
            switch (id)
            {
                case "map":
                    PcRect(p, "Ic", l, t, s, s, new Color(0.34f, 0.60f, 0.36f, 1f));
                    PcRect(p, "Ic", l, t - s * 0.44f, s, s * 0.13f, new Color(0.90f, 0.88f, 0.78f, 1f));
                    PcRect(p, "Ic", l + s * 0.56f, t, s * 0.13f, s, new Color(0.90f, 0.88f, 0.78f, 1f));
                    PcRect(p, "Ic", l + s * 0.14f, t - s * 0.12f, s * 0.22f, s * 0.22f, new Color(0.92f, 0.20f, 0.15f, 1f));
                    break;
                case "events":
                    PcRect(p, "Ic", l, t, s, s, paperC);
                    for (int r = 0; r < 4; r++)
                        for (int c = 0; c < 4; c++)
                            if ((r + c) % 2 == 0) PcRect(p, "Ic", l + c * s * 0.25f, t - r * s * 0.25f, s * 0.25f, s * 0.25f, ink);
                    break;
                case "herald":
                    PcRect(p, "Ic", l, t, s, s, paperC);
                    PcRect(p, "Ic", l + s * 0.10f, t - s * 0.10f, s * 0.80f, s * 0.18f, ink);
                    for (int r = 0; r < 4; r++)
                        PcRect(p, "Ic", l + s * 0.10f, t - s * (0.38f + r * 0.14f), s * (r == 3 ? 0.5f : 0.80f), s * 0.05f, new Color(0.45f, 0.45f, 0.48f, 1f));
                    break;
                case "phonebook":
                    PcRect(p, "Ic", l, t, s, s, new Color(0.98f, 0.82f, 0.20f, 1f));
                    PcRect(p, "Ic", l, t, s * 0.16f, s, ink);
                    for (int r = 0; r < 3; r++)
                        for (int c = 0; c < 3; c++)
                            PcRect(p, "Ic", l + s * (0.30f + c * 0.22f), t - s * (0.20f + r * 0.22f), s * 0.13f, s * 0.13f, ink);
                    break;
                case "calendar":
                    PcRect(p, "Ic", l, t, s, s, paperC);
                    PcRect(p, "Ic", l, t, s, s * 0.24f, new Color(0.82f, 0.16f, 0.14f, 1f));
                    for (int r = 0; r < 2; r++)
                        for (int c = 0; c < 3; c++)
                            PcRect(p, "Ic", l + s * (0.12f + c * 0.28f), t - s * (0.36f + r * 0.28f), s * 0.20f, s * 0.20f,
                                r == 0 && c == 1 ? new Color(0.82f, 0.16f, 0.14f, 1f) : new Color(0.62f, 0.64f, 0.70f, 1f));
                    break;
                default:
                    PcRect(p, "Ic", l, t, s, s, new Color(0f, 0f, 0.50f, 1f));
                    PcText(KolNet.Name, 20, l, t - s * 0.25f, s, s * 0.5f, new Color(1f, 0.90f, 0.30f, 1f), TextAnchor.MiddleCenter, true, p);
                    break;
            }
        }

        // ---------------- the desktop ----------------

        /// <summary>
        /// The Windoors 98 desktop: the wallpaper (a door, the name) and the
        /// icons, large, in columns from the left. Each opens its program.
        /// </summary>
        void BuildPcDesktop()
        {
            if (PcSites.On) { BuildPcDesktopNew(); return; }
            PcDesktop(null);
            float H = BodyH - PcTaskH;
            if (!PcDrawWallpaper(MenuKit.HalfWidth * 2f, H))
            {
                float doorH = Mathf.Min(H - 96f, 250f), doorW = Mathf.Round(doorH * 0.64f);
                float dx = ColR - doorW - 70f, dy = -Mathf.Max(14f, (H - doorH - 44f) * 0.5f);
                PcDoor(body, dx, dy, doorH);
                PcText("Windoors 98", 30, dx - 60f, dy - doorH - 6f, doorW + 120f, 38f, Color.white, TextAnchor.MiddleCenter, true);
            }

            var progs = PcPrograms();
            const float CellW = 176f, Gap = 10f, Glyph = 56f;
            int rows = Mathf.Max(1, Mathf.FloorToInt((H - 16f + Gap) / (112f + Gap)));
            float cellH = Mathf.Min(128f, (H - 16f - Gap * (rows - 1)) / rows);
            Color tile = PcNight ? new Color(0.10f, 0.17f, 0.22f, 1f) : new Color(0.02f, 0.42f, 0.44f, 1f);
            for (int i = 0; i < progs.Count; i++)
            {
                var pr = progs[i];
                int col = i / rows, row = i % rows;
                float left = ColL + 8f + col * (CellW + Gap), top = -8f - row * (cellH + Gap);
                var b = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(left, CellW), top),
                    new Vector2(CellW, cellH), () => pr.run(), 20, tile);
                b.gameObject.name = "Btn_icon_" + pr.id;
                var edge = b.transform.Find("Edge");
                if (edge != null) edge.gameObject.SetActive(false);
                float gy = -Mathf.Max(8f, (cellH - Glyph - 30f) * 0.5f);
                PcIcon(b.transform, pr.id, -Glyph * 0.5f, gy, Glyph);
                MenuKit.FitOneLine(PcText(pr.label, 20, -CellW * 0.5f + 4f, gy - Glyph - 2f, CellW - 8f, 28f, Color.white,
                    TextAnchor.MiddleCenter, true, b.transform), CellW - 8f);
            }
        }

        // ---------------- the Start menu ----------------

        struct PcMenuItem
        {
            public string name, label;
            public UnityEngine.Events.UnityAction act;
            public PcMenuItem(string name, string label, UnityEngine.Events.UnityAction act) { this.name = name; this.label = label; this.act = act; }
        }

        /// <summary>
        /// START's menu, over the wallpaper: PROGRAMS, PLACES, SETTINGS, SHUT
        /// DOWN. Each of the first three opens in the menu's own place with a
        /// way back. A pad walks it up and down; B closes one level.
        /// </summary>
        void BuildPcStart()
        {
            PcDesktop(pcView == "map" ? PcWebName : pcView == "site" && Places.ById(pcPlace) != null ? Places.ById(pcPlace).name : null);
            float H = BodyH - PcTaskH;
            var items = new List<PcMenuItem>();
            string title = "";
            void Sub(string s) { pcStartSub = s; pcStartPage = 0; Rebuild(); }
            switch (pcStartSub)
            {
                case "programs":
                    title = "PROGRAMS";
                    foreach (var pr in PcPrograms())
                    {
                        var run = pr.run;
                        items.Add(new PcMenuItem("Btn_start_prog_" + pr.id, pr.label, () => run()));
                    }
                    break;
                case "places":
                    title = "PLACES";
                    foreach (var pl in Places.Listed(S))
                    {
                        var captured = pl;
                        items.Add(new PcMenuItem("Btn_start_place_" + pl.id, pl.name, () => OpenSite(captured)));
                    }
                    break;
                case "settings":
                    title = "SETTINGS";
                    for (int i = 0; i < PcDeskArt.PaperCount; i++)
                    {
                        int pick = PcDeskArt.PaperAt(i);
                        string label = pick == PcDeskArt.Hill ? "GRASSY HILL" : PcDeskArt.Papers[pick];
                        items.Add(new PcMenuItem("Btn_paper_" + pick, (PcPaperPick == pick ? "(X)  " : "( )  ") + label + " WALLPAPER",
                            () => { PcPaperPick = pick; Rebuild(); }));
                    }
                    items.Add(new PcMenuItem("Btn_start_light", (PcNight ? "( )" : "(X)") + "  LIGHT THEME - 1990s GRAY", () => { PcNight = false; Rebuild(); }));
                    items.Add(new PcMenuItem("Btn_start_dark", (PcNight ? "(X)" : "( )") + "  DARK THEME", () => { PcNight = true; Rebuild(); }));
                    break;
                default:
                    pcStartSub = "";
                    // round MENUS-1217 (LAB pcsites): PROGRAMS repeated the desktop's icons and PLACES the map's own list: one home each.
                    if (!PcSites.On) {
                    items.Add(new PcMenuItem("Btn_start_programs", "PROGRAMS   >", () => Sub("programs")));
                    items.Add(new PcMenuItem("Btn_start_places", "PLACES   >", () => Sub("places")));
                    }
                    items.Add(new PcMenuItem("Btn_start_settings", "SETTINGS   >", () => Sub("settings")));
                    items.Add(new PcMenuItem("Btn_start_shutdown", "SHUT DOWN", () => { pcStart = false; tab = "main"; Rebuild(); }));
                    break;
            }
            bool root = pcStartSub == "";
            // The last row, always there: back to START's first menu, or close it.
            var last = root ? new PcMenuItem("Btn_start_close", "CLOSE THIS MENU", () => { pcStart = false; Rebuild(); })
                            : new PcMenuItem("Btn_start_back", "<   START MENU", () => Sub(""));

            const float RowH = 46f, Gap = 6f, HeadH = 40f, Pad = 8f, MinW = 330f;
            float areaH = H - 8f - HeadH - Pad * 2f - (RowH + Gap);
            var g = PcFit(items.Count, ColW - Pad * 2f, areaH, MinW, RowH, Gap, 4, ref pcStartPage);
            float cellW = Mathf.Min(g.cellW, 400f);
            float w = g.cols * cellW + (g.cols - 1) * Gap + Pad * 2f;
            int shown = Mathf.Min(g.perPage, items.Count - g.page * g.perPage);
            int cells = shown + (g.paged ? 1 : 0);
            int rowsUsed = Mathf.CeilToInt(cells / (float)g.cols);
            float h = HeadH + Pad * 2f + (rowsUsed + 1) * RowH + rowsUsed * Gap;
            float left = ColL, top = -(H - 2f - h);

            var panel = PcRect(body, "PcStartMenu", left, top, w, h, PcFace);
            PcBevel(panel, true, 3f);
            PcRect(body, "PcStartHead", left + 4f, top - 4f, w - 8f, HeadH - 6f, PcNavy);
            PcDoor(body, left + 12f, top - 8f, 26f);
            MenuKit.FitOneLine(PcText("Windoors 98" + (title.Length > 0 ? "   -   " + title : ""), 20, left + (PcSites.On ? 46f : 40f), top - 4f, w - (PcSites.On ? 58f : 52f), HeadH - 6f,
                Color.white, bold: true), w - 52f);
            float y0 = top - HeadH - Pad;
            for (int k = 0; k < cells; k++)
            {
                int col = k % g.cols, row = k / g.cols;
                float x = left + Pad + col * (cellW + Gap), y = y0 - row * (RowH + Gap);
                if (g.paged && k == cells - 1)
                {
                    PcButton("MORE   (" + (g.page + 1) + " / " + g.pages + ")", x, y, cellW, RowH, () => { pcStartPage++; Rebuild(); })
                        .gameObject.name = "Btn_start_more";
                    break;
                }
                var it = items[g.page * g.perPage + k];
                PcButton(it.label, x, y, cellW, RowH, it.act).gameObject.name = it.name;
            }
            PcButton(last.label, left + Pad, y0 - rowsUsed * (RowH + Gap), cellW, RowH, last.act).gameObject.name = last.name;
        }

        // ---------------- a phone's screen: the computer takes the header's room ----------------

        /// <summary>
        /// MENUS-1222. On a handheld the house's header (AT HOME, the date, the money) and the window's title bar took a
        /// third of the screen before a page on the computer began, so the events board and an event's page needed two
        /// screens. There the computer has the header's height as well: the tab strip stands at the top edge, the money
        /// goes to the tray (as on the modelled PC), and a browser window has no title bar - the taskbar names the page
        /// and its X is at the end of the browser's bar.
        /// </summary>
        static bool pcCompact;

        /// <summary>The header shown or not, the strip under it or at the top edge: for the page about to be built.</summary>
        void ChromeFit()
        {
            pcCompact = HomeMenu.On && !deviceLayout && CdTight && (tab == "computer" || (tab == "popup" && popupReturn == "computer"));
            if (canvas == null || deviceLayout) return;
            var header = canvas.transform.Find("Header") as RectTransform;
            var bar = canvas.transform.Find("Tabs") as RectTransform;
            if (header != null)
            {
                header.offsetMin = new Vector2(header.offsetMin.x, -FullHeaderH);
                if (header.gameObject.activeSelf == pcCompact) header.gameObject.SetActive(!pcCompact);
            }
            if (bar != null)
            {
                bar.offsetMin = new Vector2(bar.offsetMin.x, -(HeaderH + TabH));
                bar.offsetMax = new Vector2(bar.offsetMax.x, -HeaderH);
            }
        }

        /// <summary>A browser's window: the frame with its title bar (PcWindow), or the frame alone on a phone. Returns the y of its bar.</summary>
        float PcBrowser(string title, float left, float top, float w, float h)
        {
            if (!pcCompact) return PcWindow(title, left, top, w, h, PcGoDesktop);
            pcFrame = PcRect(body, "PcWindow", left, top, w, h, PcFace);
            PcBevel(pcFrame, true, 3f);
            return top - 8f;
        }

        // ---------------- a browser window's bar ----------------

        /// <summary>
        /// The bar under a browser window's title: BACK, HOME, MAP, always in
        /// those three places; then CALL when the place has a number; then the
        /// address to read (never to type) where there is room. Returns the
        /// right edge it left free (PAGE UP / PAGE DOWN stand there).
        /// </summary>
        float PcToolbar(ref float y, float x0, float cw, UnityEngine.Events.UnityAction back, bool onMap, Place call, string address, float keepRight)
        {
            if (PcSetOn && pcDrawing != null) return PcAddressBar(ref y, x0, cw, call, address, keepRight);   // desk144-1225
            const float BH = 40f;
            float x = x0;
            if (pcCompact)   // no title bar: its X stands at the end of this one
            {
                PcButton("X", x0 + cw - 48f, y, 48f, BH, PcGoDesktop).gameObject.name = "Btn_X";
                cw -= 54f;
            }
            bool win = pcDrawing != null;   // desktop-1224: a window has its X, so no HOME; BACK only where there is a page to go back to
            if (!win || back != null)
            {
                PcButton("< BACK", x, y, 112f, BH, back).gameObject.name = "Btn_< BACK";
                x += 118f;
            }
            if (!win)
            {
                PcButton("HOME", x, y, 96f, BH, PcGoDesktop).gameObject.name = "Btn_HOME";
                x += 102f;
            }
            if (!win || !onMap)
            {
                PcButton("MAP", x, y, 84f, BH, onMap ? null : (UnityEngine.Events.UnityAction)PcGoMap).gameObject.name = "Btn_MAP";
                x += 90f;
            }
            if (call != null)
            {
                float cb = Mathf.Min(228f, cw * 0.28f);
                PcButton("CALL  " + call.phone, x, y, cb, BH, () => PcCall(call), 20, new Color(1f, 0.93f, 0.45f, 1f), PcOnBright)
                    .gameObject.name = "Btn_CALL " + call.id;
                x += cb + 6f;
            }
            float lw = x0 + cw - keepRight - x;
            if (lw > 150f && !string.IsNullOrEmpty(address))
            {
                var loc = PcRect(body, "PcLocation", x, y - 5f, lw, 30f, PcField);
                PcBevel(loc, false);
                var t = PcText(address, 20, x + 8f, y - 5f, lw - 16f, 30f, PcInk);
                // An address that does not fit is left out: the title bar has the name.
                if (t.preferredWidth > lw - 16f) { t.gameObject.SetActive(false); loc.gameObject.SetActive(false); }
            }
            y -= BH + 6f;
            return x0 + cw - keepRight;
        }

        // ---------------- the city map ----------------

        /// <summary>
        /// The city map in the browser: the game's own picture of Charlotte's
        /// roads (CityMapTiles), one numbered marker per place the player
        /// knows, and the same places as a numbered list beside it - as many
        /// as fit; MORE turns the list. A place nobody has named is not there.
        /// </summary>
        void BuildPcMap()
        {
            PcDesktop(PcWebName);
            var known = Places.Listed(S).FindAll(k => !k.offMap);
            PcBox(out float left, out float w, out float top, out float h);
            float y = PcBrowser(PcWebName + " - Charlotte City Map", left, top, w, h);
            float x0 = left + 10f, cw = w - 20f;
            if (pcDrawing == null || pcCompact || PcSetOn)   // (a window has its X and its title: the map takes the bar's room; desk144-1225: but for the address)
            PcToolbar(ref y, x0, cw, pcDrawing != null ? null : (UnityEngine.Events.UnityAction)PcGoDesktop, true, null, PcSetOn ? PcAddrFor("map").url : KolNet.Scheme + "maps/charlotte      " + known.Count + " places you know", 0f);

            PcMapLegend(x0, ref y, cw);   // the standing's colours and marks (round RELATIONS)
            const float RowGap = 2f;
            float areaTop = y, areaH = Mathf.Max(120f, areaTop - (top - h + 10f));
            float colW = Relations.On ? 356f : 324f;
            // The handheld layout (a phone, the owner's wide window): a design unit is a pixel and a half or more,
            // so a lower row is still a finger's target, and the list's heading gives its line to one more row.
            bool compact = MenuKit.DesignHeight < 700f;
            float RowH = compact ? 32f : 40f, headH = compact ? 0f : 28f;
            // A short, very wide window gives the list two columns; otherwise the map keeps the width.
            int maxCols = areaH < 300f && cw > 1000f ? 2 : 1;
            // A list one or two rows too long for its room takes a slightly lower row before it takes a second page.
            int fit40 = Mathf.FloorToInt((areaH - headH + RowGap) / (40f + RowGap)) * maxCols, fit36 = Mathf.FloorToInt((areaH - headH + RowGap) / (36f + RowGap)) * maxCols;
            if (!compact && known.Count > fit40 && known.Count <= fit36) RowH = 36f;
            var g = PcFit(known.Count, maxCols * colW + (maxCols - 1) * 6f, areaH - headH, colW, RowH, RowGap, maxCols, ref pcListPage);
            float listW = g.cols * colW + (g.cols - 1) * 6f;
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
            // The picture is drawn as large as it must be for its land to reach both sides of the frame (no bare strip there).
            float zoom = 1f, midX = 0.5f;
            if (CityMapTiles.Enabled)
            {
                float see = mapW / side;
                zoom = Mathf.Max(1f, see / (CityMapTiles.LandEast - CityMapTiles.LandWest));
                see /= zoom;
                midX = Mathf.Clamp(0.5f, CityMapTiles.LandWest + see * 0.5f, Mathf.Max(CityMapTiles.LandWest + see * 0.5f, CityMapTiles.LandEast - see * 0.5f));
                float screenH = MenuKit.ScreenSizeOverride.y > 0f ? MenuKit.ScreenSizeOverride.y : Screen.height;
                CityMapTiles.BeginCard();
                CityMapTiles.Place(sq, CityMapTiles.CityCentre + new Vector2((midX - 0.5f) * CityMapTiles.CitySpan, 0f), CityMapTiles.CitySpan / zoom,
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
            // The square is as large as the map's longer side: a spot near the shorter side's edge stands just inside it.
            float inX = Mathf.Max(0f, (mapW - Mark) * 0.5f - 4f), inY = Mathf.Max(0f, (areaH - Mark) * 0.5f - 4f);
            for (int i = 0; i < known.Count; i++)
            {
                var p = known[i];
                var m = MenuKit.Rect(sq, "PcMarker_" + p.id, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(Mathf.Clamp((p.at.x - midX) * zoom * side, -inX, inX), Mathf.Clamp((p.at.y - 0.5f) * zoom * side, -inY, inY)), new Vector2(Mark, Mark), PcMarkerColor(p));
                PcBevel(m, true);
                // A finger's target, wider than the marker where its neighbours leave room.
                float reach = Mathf.Max(0f, (Mathf.Min(48f, side * 0.06f) - Mark) * 0.5f);
                m.GetComponent<Image>().raycastPadding = new Vector4(-reach, -reach, -reach, -reach);
                var num = MenuKit.Label(m, (i + 1).ToString(), 20, new Vector2(0.5f, 0.5f), Vector2.zero,
                    TextAnchor.MiddleCenter, PcOnBright, Mark, Mark, bold: true);
                var ol = num.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                var captured = p;
                PcMarkerPips(m, p, Mark);
                m.gameObject.AddComponent<PcClick>().act = () => OpenSite(captured);
                if (p.kind == PlaceKind.Strip) StripMark(sq, m.anchoredPosition, Mark, p);   // (its name stands beside it: LifeHomeScreen.DragPage.cs)
            }
            PcBevel(frame, false);

            // ---- the same places, as a list a pad can walk: what fits, and MORE ----
            float lx = x0 + mapW + 10f, ly = areaTop;
            if (headH > 0f) MenuKit.FitOneLine(PcText(g.paged ? "PLACES YOU KNOW   " + (g.page + 1) + " / " + g.pages : "PLACES YOU KNOW", 20, lx, ly, listW, 26f, PcInk, bold: true), listW);
            ly -= headH;
            int first = g.page * g.perPage, shown = Mathf.Min(g.perPage, known.Count - first);
            int cells = shown + (g.paged ? 1 : 0);
            for (int k = 0; k < cells; k++)
            {
                // Down each column, then the next (a list reads down).
                int rowsHere = Mathf.CeilToInt(cells / (float)g.cols);
                int col = k / rowsHere, row = k % rowsHere;
                float cx = lx + col * (colW + 6f), cy = ly - row * (RowH + RowGap);
                if (g.paged && k == cells - 1)
                {
                    PcButton("MORE PLACES   (" + (g.page + 1) + " / " + g.pages + ")", cx, cy, colW, RowH, () => { pcListPage++; Rebuild(); }).gameObject.name = "Btn_places_more";
                    break;
                }
                int i = first + k;
                var p = known[i];
                var captured = p;
                var b = PcButton(Relations.On ? "" : (i + 1) + "  " + p.name, cx, cy, colW, RowH, () => OpenSite(captured));
                b.gameObject.name = "Btn_place_" + p.id;
                PcPlaceRow(b, p, i + 1, colW, RowH);
            }
        }

        // ---------------- a place's web page ----------------

        /// <summary>
        /// A place's web page in the browser window. The bar is fixed: BACK,
        /// HOME, MAP, CALL. Under it the page itself - its name on a banner,
        /// what it has and what it costs out of the game's own data - is text
        /// to read in its own box: when it is longer than the box it scrolls
        /// there (a wheel, a drag, or PAGE UP / PAGE DOWN on the bar), and no
        /// control ever leaves the screen. Nothing on it is bought or booked.
        /// </summary>
        void BuildPcSite(Place p)
        {
            PcDesktop(p.name);
            PcBox(out float left, out float w, out float top, out float h);
            // A posted event's page came off the board, and goes back to it.
            bool offBoard = p.onBoard && pcFromBoard;
            float y = PcBrowser(p.name + " - " + PcWebName, left, top, w, h);
            float x0 = left + 10f, cw = w - 20f;
            bool isEvent = p.kind == PlaceKind.Event;
            bool evLook = isEvent || p.kind == PlaceKind.EventBoard;
            float PageBtn = PcPageBtn;
            float barY = y;
            float freeRight = PcToolbar(ref y, x0, cw, pcDrawing != null && !PcHasBack() ? null : (UnityEngine.Events.UnityAction)PcSiteBack, false, !isEvent && p.HasPhone ? p : null,
                KolNet.Url("www." + p.site), p.kind == PlaceKind.EventBoard ? 0f : PageBtn * 2f + 12f);

            // THE EVENTS BOARD AND AN EVENT'S PAGE are dark graphic pages of their own
            // (owner, 2026-12-13: "looks like a spreadsheet"): LifeHomeScreen.EventLook.cs.
            if (evLook)
            {
                // (round COMPUTER 3: an event's page is in its own box under the bar; PAGE UP / PAGE DOWN when it is the longer)
                var evInner = BuildPcEventLook(p, x0, y, cw, top - h, PcSiteBack, offBoard, out float evViewH);
                if (evInner != null) PcPageButtons(evInner, evViewH, freeRight, barY, PageBtn);
                return;
            }

            Color paper = Color.white, ink = PcInk, bannerBg = new Color(0f, 0f, 0.50f, 1f), bannerInk = Color.white;
            switch (p.kind)
            {
                case PlaceKind.Junkyard: paper = new Color(1f, 0.98f, 0.80f, 1f); bannerBg = PcDark; bannerInk = new Color(1f, 0.88f, 0.20f, 1f); break;
                case PlaceKind.Paper: paper = new Color(0.96f, 0.94f, 0.88f, 1f); bannerBg = PcPaper(new Color(0.96f, 0.94f, 0.88f, 1f)); bannerInk = PcInk; break;
                case PlaceKind.Mechanic: paper = new Color(0.90f, 0.90f, 0.90f, 1f); bannerBg = new Color(0.55f, 0.08f, 0.06f, 1f); break;
                case PlaceKind.Paint: paper = new Color(1f, 0.93f, 1f, 1f); bannerBg = new Color(0.45f, 0.10f, 0.55f, 1f); break;
                case PlaceKind.Club: paper = new Color(0.92f, 1f, 0.92f, 1f); bannerBg = new Color(0.05f, 0.30f, 0.10f, 1f); bannerInk = new Color(1f, 0.95f, 0.50f, 1f); break;
                case PlaceKind.Hidden: paper = new Color(0.82f, 0.82f, 0.82f, 1f); bannerBg = PcDark; bannerInk = new Color(0.45f, 1f, 0.50f, 1f); break;
                case PlaceKind.Magazine: paper = p.id == RaceFootage.LegalMagId ? new Color(0.97f, 0.96f, 0.92f, 1f) : new Color(0.90f, 0.91f, 0.95f, 1f); bannerBg = p.id == RaceFootage.LegalMagId ? new Color(0.62f, 0.10f, 0.08f, 1f) : new Color(0.10f, 0.10f, 0.16f, 1f); bannerInk = p.id == RaceFootage.LegalMagId ? Color.white : new Color(1f, 0.80f, 0.25f, 1f); break;
                case PlaceKind.Tow: paper = new Color(0.95f, 0.93f, 0.86f, 1f); bannerBg = new Color(0.62f, 0.24f, 0.04f, 1f); break;
                case PlaceKind.Strip: paper = new Color(0.95f, 0.94f, 0.92f, 1f); bannerBg = new Color(0.10f, 0.11f, 0.13f, 1f); bannerInk = new Color(1f, 0.72f, 0.20f, 1f); break;
                case PlaceKind.Dyno: paper = new Color(0.94f, 0.94f, 0.92f, 1f); bannerBg = new Color(0.13f, 0.16f, 0.19f, 1f); bannerInk = new Color(1f, 0.66f, 0.14f, 1f); break;
                case PlaceKind.Clothes: paper = new Color(0.95f, 0.93f, 0.90f, 1f); bannerBg = new Color(0.36f, 0.13f, 0.17f, 1f); bannerInk = new Color(1f, 0.93f, 0.80f, 1f); break;
                case PlaceKind.Wheels: paper = new Color(0.93f, 0.94f, 0.95f, 1f); bannerBg = new Color(0.11f, 0.15f, 0.20f, 1f); bannerInk = new Color(0.84f, 0.90f, 0.96f, 1f); break;
                case PlaceKind.Taxi: paper = new Color(1f, 0.98f, 0.86f, 1f); bannerBg = new Color(1f, 0.84f, 0.10f, 1f); bannerInk = PcOnBright; break;
            }
            bool hiddenShop = PcHiddenShopLook(p, ref paper, ref bannerBg, ref bannerInk);   // round RELATIONS
            paper = PcPaper(paper);   // the page's dark form keeps a tint of its own colour

            // THE DEALER'S SITE (round MENUS-1214 part B): a line-up of cards with pictures and a page for
            // one car at a time, neither of which scrolls (LifeHomeScreen.DealerSite.cs). LAB "dealerpics".
            if ((p.kind == PlaceKind.Dealer || (p.kind == PlaceKind.Paper && pcCarShow >= 0 && pcCarShow < PaperLot().Count)) && DealerPics.On && !hiddenShop)
            {
                BuildPcDealer(p, x0, y, cw, top - h, freeRight, barY, PageBtn, paper, bannerBg, bannerInk);
                return;
            }

            // The page's box: from under the bar to the window's foot.
            float boxTop = y, boxH = boxTop - (top - h + 10f);
            var box = PcRect(body, "PcPaper", x0, boxTop, cw, boxH, paper);
            var view = MenuKit.Stretch(box, "PcPageView", Vector2.zero, Vector2.one, 3f, 3f, 3f, -3f);
            var outer = body;
            var inner = MenuKit.ScrollBody(view);
            pcScroll = view.GetComponent<ScrollRect>();
            body = inner;
            float pw = cw - 28f, px = -pw * 0.5f;   // (from the middle of its own box: a window need not stand in the desk's middle)
            float cy = -10f;
            PcRect(body, "PcBanner", px, cy, pw, 54f, bannerBg);
            MenuKit.FitOneLine(PcText(p.name, 32, px + 12f, cy, pw - 24f, 54f, bannerInk, bold: true), pw - 24f);
            cy -= 62f;
            PcPara(p.blurb, 20, px, ref cy, pw, ink, bold: true);
            cy -= 4f;
            PcStandingLine(p, ref cy, px, pw);   // the player's standing with it, in words (round RELATIONS)

            if (hiddenShop) SiteHiddenShop(p, ref cy, px, pw);
            else switch (p.kind)
            {
                case PlaceKind.Junkyard: SiteJunkyard(ref cy, px, pw); break;
                case PlaceKind.Dealer: SiteDealer(ref cy, px, pw); break;
                case PlaceKind.Paper: SitePaper(ref cy, px, pw); break;
                case PlaceKind.Mechanic: SiteMechanic(ref cy, px, pw); break;
                case PlaceKind.Paint: SitePaint(ref cy, px, pw); break;
                case PlaceKind.Club: SiteClub(ref cy, px, pw, p.club); break;
                case PlaceKind.Tow: SiteTow(ref cy, px, pw); break;
                case PlaceKind.Taxi: SiteTaxi(ref cy, px, pw); break;
                case PlaceKind.Insurer: SiteInsurer(ref cy, px, pw); break;
                case PlaceKind.Magazine: SiteMagazine(p, ref cy, px, pw); break;   // 2026-12-25: LifeHomeScreen.Footage.cs
                case PlaceKind.Dyno: SiteDyno(ref cy, px, pw); break;   // LifeHomeScreen.DynoShop.cs
                case PlaceKind.Clothes: SiteClothes(ref cy, px, pw); break;   // LifeHomeScreen.ClothesShop.cs
                case PlaceKind.Wheels: SiteWheels(ref cy, px, pw); break;   // LifeHomeScreen.WheelShop.cs
                case PlaceKind.Strip: SiteDragStrip(ref cy, px, pw); break;   // LifeHomeScreen.DragPage.cs
                default: PcPara("UNDER CONSTRUCTION. Come back later.", 20, px, ref cy, pw, ink); break;
            }

            PcRect(body, "PcRule", px, cy, pw, 2f, PcShade);
            cy -= 10f;
            PcPara(p.HasPhone ? "To ask, or to make an appointment: CALL " + p.phone + " (the button on the bar). Nothing is sold on this page - you pay in person."
                              : "Nothing is sold on this page.", 20, px, ref cy, pw, ink, bold: true);
            // (the counter only where it fits: it was a second screen by itself)
            if (-cy + 34f <= boxH - 6f)
            {
                MenuKit.FitOneLine(PcText("You are visitor no. " + (1200 + (S.day * 37 + p.site.Length * 211) % 8800).ToString("000000"),
                    20, px, cy, pw, 26f, PcDim), pw);
                cy -= 30f;
            }
            body = outer;
            // desktop-1224: a short page's window ends under its text (what is behind it shows)
            if (pcDrawing != null && !pcDrawing.max && !pcCompact && -cy + 14f < boxH)
            {
                boxH = -cy + 14f;
                box.sizeDelta = new Vector2(cw, boxH);
                PcFrameEnd(boxTop - boxH - 10f);
            }
            float viewH = boxH - 6f;
            MenuKit.FitScrollContent(inner, viewH, 8f);
            PcBevel(box, false);
            box.GetComponent<Image>().raycastTarget = false;

            PcPageButtons(inner, viewH, freeRight, barY, PageBtn);
        }

        /// <summary>A page's text longer than its box: PAGE UP and PAGE DOWN on the bar, for a pad and for a finger.</summary>
        void PcPageButtons(RectTransform inner, float viewH, float freeRight, float barY, float PageBtn)
        {
            // Round MENUS-1214 (owner, 2026-12-14: "The information should cycle without move the viewing
            // area"): the page's box does not scroll. Its rows are cut into screens of whole rows
            // (CutRows, LifeHomeScreen.Pager.cs) and PAGE UP / PAGE DOWN on the bar turn them; so do the
            // shoulders, the PAGE keys and the wheel. pcPageScroll holds the screen's number.
            int page = Mathf.RoundToInt(pcPageScroll);
            int pages = CutRows(inner, viewH, ref page);
            pcPageScroll = page;
            inner.sizeDelta = new Vector2(0f, viewH);
            inner.anchoredPosition = Vector2.zero;
            var sr = inner.parent != null ? inner.parent.GetComponent<ScrollRect>() : null;
            if (sr != null) { sr.vertical = false; sr.enabled = false; }
            PcPagerButtons(page, pages, freeRight, barY, PageBtn, "PAGE UP", "PAGE DOWN",
                d => { pcPageScroll = Mathf.RoundToInt(pcPageScroll) + d; Rebuild(); });
        }

        /// <summary>The browser bar's two pager buttons, always in the same two places: the page's ONE
        /// pager (a page's screens, a line-up's pages, a lot's cars). None when there is one screen.</summary>
        void PcPagerButtons(int page, int pages, float freeRight, float barY, float PageBtn, string upLabel, string downLabel,
                            System.Action<int> turn)
        {
            if (pages < 2) return;
            bool up = page > 0, down = page < pages - 1;
            pagerTurnAct = turn;
            pagerHasPrev = up;
            pagerHasNext = down;
            PcButton(upLabel, freeRight + 6f, barY, PageBtn, 40f,
                up ? (UnityEngine.Events.UnityAction)(() => PagerStep(-1)) : null).gameObject.name = "Btn_PAGE UP";
            PcButton(downLabel, freeRight + 12f + PageBtn, barY, PageBtn, 40f,
                down ? (UnityEngine.Events.UnityAction)(() => PagerStep(1)) : null).gameObject.name = "Btn_PAGE DOWN";
        }
        // ---------------- the advert, on one screen ----------------

        /// <summary>
        /// A car in the paper (the owner's third screenshot: GO AND SEE IT and
        /// BACK sat under the picture, below the fold). One screen: the car on
        /// the left, as tall as the page; on the right what the advert says,
        /// and at the column's foot, fixed, GO AND SEE IT and BACK. The car is
        /// bought at the seller's, so there is no till here.
        /// </summary>
        void BuildAdvertOneScreen()
        {
            var listing = buyTarget;
            var spec = CarCatalog.Get(listing.specId);
            if (Showroom.On) { BuildAdvertCards(listing, spec); return; }   // MENUS-1222: LifeHomeScreen.SmallPages.cs
            float budget = BodyH - MenuKit.ScrollPad - 2f;
            float lw = Mathf.Floor(ColW * 0.56f), gap = 22f;
            float rx = ColL + lw + gap, rw = ColW - lw - gap;
            float y = -10f;

            // ---- left: the car ----
            bool stage = false;
            if (spec != null)
            {
                Viewer.Show(spec);
                Viewer.Dress(VisitCar());   // a car already looked over: as the visit holds it
                var def = Viewer.Shown;
                if (Showroom.On && def != null)
                {
                    var card = Showroom.From(spec, spec.name, def, Paint.FactorySkin(spec, def));
                    Showroom.Build(body, Viewer, card, ColL, lw, y, budget + y, 0, 1, null);
                    stage = true;
                }
                else CarViewPanel(spec, ColL + lw * 0.5f, y, lw, Mathf.Min(budget + y, 320f));
            }

            // ---- right: what the advert says ----
            float ry = y;
            void Line(string s, Color c, bool bold = false)
            {
                MenuKit.Para(body, s, 20, new Vector2(0.5f, 1f), new Vector2(rx, ry), out float h, TextAnchor.UpperLeft, c, rw, bold);
                ry -= h + 6f;
            }
            if (!stage) Line(listing.displayName, MenuKit.Accent, true);
            else Line("FOR SALE IN THE HERALD", MenuKit.Accent, true);
            if (spec != null)
            {
                Line(CarSpec.ToHp(spec.hp) + " hp  ·  " + Upgrades.WeightText(spec.kg) + "  ·  " + spec.drv + " · " + DriveSide.Label(spec.id) +
                     "  ·  " + spec.gears + "-speed  ·  " + spec.modelYear + "  ·  " +
                     Mathf.RoundToInt(SpeedUnits.FromKmh(spec.topSpeedMps * 3.6f)) + SpeedUnits.Suffix, Color.white);
                string boost = spec.IsTurbo ? "turbo" : spec.IsSupercharged ? "supercharged" : "naturally aspirated";
                string engine = string.IsNullOrEmpty(spec.eType) ? "engine" : spec.eType;
                Line(engine + (spec.dispCc > 0 ? "  ·  " + spec.dispCc + "cc" : "") + "  ·  " + boost +
                     (spec.IsBuiltToTune ? "  ·  " + Upgrades.AlreadyBuilt(spec).ToLowerInvariant()
                                         : "  ·  builds to " + CarSpec.ToHp(spec.builtHp) + " hp"), MenuKit.Dim);
            }
            Line(listing.odoMiles.ToString("N0") + " miles  ·  condition " + listing.cond + "  ·  asking " + MenuKit.Money(listing.price), Color.white);
            if (listing.problem.Length > 0)
                Line("! SELLER DISCLOSES: " + Viewings.AdSays(listing) + (listing.shell ? "." : " - priced 45% under book, and you will be fixing it."), MenuKit.Bad);
            if (S.cars.Count >= Room.GarageSlots(S))
                Line("Garage is full (" + Room.GarageSlots(S) + "). Sell something first.", MenuKit.Bad);
            string seenAt = AdvertAddress(listing, true);
            Line(seenAt != null ? "SEE IT AT  " + seenAt : "You buy it at the seller's, in person.", MenuKit.Accent);

            // ---- the column's foot, fixed: the visit, and the way back ----
            float backTop = -(budget - 46f), goTop = backTop + 56f;
            bool paper = S.newspaper.Contains(listing);
            if (paper)
            {
                var target = listing;
                MenuKit.Button(body, "GO AND SEE IT  (an afternoon)", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(rx, rw), goTop),
                    new Vector2(rw, 50f), () => DriveToSeller(target), 18, GoBg);
            }
            MenuKit.Button(body, "BACK", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(rx, rw), backTop), new Vector2(rw, 46f),
                () => { buyTarget = null; tab = buyFrom; Rebuild(); }, 18);
        }

        // ---------------- the phone ----------------

        static string PlaceKindWord(Place p)
        {
            switch (p.kind)
            {
                case PlaceKind.Paper: return "THE PAPER";
                case PlaceKind.Dealer: return "CAR DEALER";
                case PlaceKind.Junkyard: return "SALVAGE YARD";
                case PlaceKind.Mechanic: return "MECHANIC";
                case PlaceKind.Paint: return "PAINT SHOP";
                case PlaceKind.Club: return "CAR CLUB";
                case PlaceKind.Tow: return "TOW TRUCK";
                case PlaceKind.Taxi: return "TAXI";
                case PlaceKind.Insurer: return "INSURER";
                case PlaceKind.Boss: return "YOUR JOB";
                case PlaceKind.Rival: return "ON THE LIST";
                case PlaceKind.Seller: return "PRIVATE SELLER";
                case PlaceKind.Buyer: return "ABOUT YOUR AD";
                case PlaceKind.Event: return "ORGANIZER";
                default: return "";
            }
        }

        /// <summary>What kind of place it is, and its number: "MECHANIC  ·  555-0142", or the number alone.</summary>
        static string PlaceKindLine(Place p)
        {
            string kind = PlaceKindWord(p);
            return kind == "" ? p.phone : string.IsNullOrEmpty(p.phone) ? kind : kind + "  ·  " + p.phone;
        }

        /// <summary>
        /// THE PHONE, on one screen (owner, 2026-12-13: "very unintuitive to
        /// use, with options off screen"). First WHO: every number the player
        /// knows as a tile - the name, the number, what kind of place. Then
        /// WHAT: who answered and their line at the top; the numbered options
        /// in one column (up to four) or two; HANG UP and BACK TO THE WEB PAGE
        /// fixed at the foot. More options than fit: the last cell is MORE.
        /// The game's look, not the desktop's: the phone is on the wall.
        /// What a number offers is PhoneOptions' business, as before.
        /// </summary>
        void BuildPhone()
        {
            if (PhoneTalkOn) { BuildPhoneTalk(); return; }   // LAB phonetalk: LifeHomeScreen.PhoneTalk.cs
            var p = Places.ById(phonePlace);
            if (p != null && (!Places.IsKnown(S, p) || !p.HasPhone)) { p = null; phonePlace = ""; phoneFrom = ""; }
            // The page's foot, with the scroll page's own slack left free under it.
            float foot = -(BodyH - MenuKit.ScrollPad - 2f);
            float W = ColW, L = ColL;

            if (p == null)
            {
                MenuKit.Label(body, "PHONE", MenuKit.Head, new Vector2(0.5f, 1f), new Vector2(L, -8f),
                    TextAnchor.MiddleLeft, MenuKit.Accent, 150f, 40f, bold: true);
                MenuKit.FitOneLine(MenuKit.Label(body, "1. Pick who to call.   2. Pick what you want.", 20,
                    new Vector2(0.5f, 1f), new Vector2(L + 160f, -8f), TextAnchor.MiddleLeft, MenuKit.Dim, W - 160f, 40f), W - 160f);
                var list = new List<Place>();
                foreach (var k in Places.Listed(S)) if (k.HasPhone) list.Add(k);
                bool debugRow = S.debugMode && !Places.IsKnown(S, Places.TestPlaceId);
                float top = -54f, areaH = top - foot - (debugRow ? 50f : 0f);
                // A tile is two lines; when the numbers would run to a second page it gives up its slack first.
                float TileH = 66f, Gap = 8f;
                var g = PcFit(list.Count, W, areaH, 344f, TileH, Gap, 4, ref phoneListPage);
                if (g.paged)
                {
                    var tight = PcFit(list.Count, W, areaH, 344f, 58f, 6f, 4, ref phoneListPage);
                    if (tight.pages < g.pages) { g = tight; TileH = 58f; Gap = 6f; }
                }
                int first = g.page * g.perPage, shown = Mathf.Min(g.perPage, list.Count - first);
                int cells = shown + (g.paged ? 1 : 0);
                for (int c = 0; c < cells; c++)
                {
                    int col = c % g.cols, row = c / g.cols;
                    float x = L + col * (g.cellW + Gap), y = top - row * (TileH + Gap);
                    if (g.paged && c == cells - 1)
                    {
                        MenuKit.Button(body, "MORE NUMBERS   (" + (g.page + 1) + " / " + g.pages + ")", new Vector2(0.5f, 1f),
                            new Vector2(MenuKit.ColLeft(x, g.cellW), y), new Vector2(g.cellW, TileH), () => { phoneListPage++; Rebuild(); }, 18, GoBg)
                            .gameObject.name = "Btn_phone_more";
                        break;
                    }
                    var k = list[first + c];
                    var captured = k;
                    var tile = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(x, g.cellW), y),
                        new Vector2(g.cellW, TileH), () => { phonePlace = captured.id; phoneFrom = ""; towStep = 0; phoneSaid = ""; phoneOptPage = 0; Rebuild(); }, 18);
                    tile.gameObject.name = "Btn_phone_" + k.id;
                    // The mark: the place's colour on the map (its standing, or its kind).
                    var mark = MenuKit.Rect(tile.transform, "Mark", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(10f, 0f),
                        new Vector2(12f, TileH - 20f), PcMarkerColor(k));
                    mark.GetComponent<Image>().raycastTarget = false;
                    float tw = g.cellW - 44f;
                    MenuKit.FitOneLine(MenuKit.Label(tile.transform, k.name, 20, new Vector2(0f, 0.5f), new Vector2(32f, 14f),
                        TextAnchor.MiddleLeft, Color.white, tw, 28f, bold: true), tw);
                    MenuKit.FitOneLine(MenuKit.Label(tile.transform, k.phone + "   " + PlaceKindWord(k), 20, new Vector2(0f, 0.5f), new Vector2(32f, -14f),
                        TextAnchor.MiddleLeft, MenuKit.Accent, tw, 26f), tw);
                }
                // DEBUG: the one hidden place of round 1, so the unlock can be watched.
                if (debugRow)
                    MenuKit.Button(body, "DEBUG - HEAR ABOUT A HIDDEN PLACE", new Vector2(0.5f, 1f),
                        new Vector2(MenuKit.ColLeft(L, Mathf.Min(W, 520f)), foot + 44f), new Vector2(Mathf.Min(W, 520f), 44f), () =>
                        {
                            Places.Learn(S, Places.TestPlaceId, "debug");
                            LifeSimManager.Save();
                            Rebuild();
                        }, 18, new Color(0.26f, 0.14f, 0.34f, 1f));
                return;
            }

            // ---- a call ----
            float numW = 170f;
            MenuKit.FitOneLine(MenuKit.Label(body, p.name, MenuKit.Body, new Vector2(0.5f, 1f), new Vector2(L, -8f),
                TextAnchor.MiddleLeft, Color.white, W - numW - 10f, 36f, bold: true), W - numW - 10f);
            MenuKit.Label(body, p.phone, MenuKit.Body, new Vector2(0.5f, 1f), new Vector2(L + W, -8f),
                TextAnchor.MiddleRight, MenuKit.Accent, numW, 36f, bold: true);
            float yy = -48f;
            // round MENUS-1217: a tow call's step writes its own line (WHICH CAR? / WHERE TO? / the summary) before it is drawn.
            if (p.kind == PlaceKind.Tow || p.kind == PlaceKind.Insurer) PhoneOptions(p);
            MenuKit.Para(body, string.IsNullOrEmpty(phoneSaid) ? PhoneGreeting(p) : phoneSaid, 20, new Vector2(0.5f, 1f),
                new Vector2(L, yy), out float saidH, TextAnchor.UpperLeft, MenuKit.Dim, W);
            yy -= saidH + 10f;

            // The foot, fixed: HANG UP, and the way back to the page the call came from.
            const float FootH = 48f;
            bool fromPage = phoneFrom == "computer";
            float fw = fromPage ? (W - 10f) * 0.5f : Mathf.Min(W, 420f);
            MenuKit.Button(body, "0   HANG UP", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(L, fw), foot + FootH), new Vector2(fw, FootH),
                PhoneHangUp, 18);
            phoneZero = PhoneHangUp;
            if (fromPage)
                MenuKit.Button(body, "9   BACK TO THE WEB PAGE", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(L + fw + 10f, fw), foot + FootH),
                    new Vector2(fw, FootH), PhoneBackToPage, 18, GoBg);

            // The options: one column up to four, two beyond; what does not fit waits behind MORE.
            if (p.kind != PlaceKind.Junkyard) phoneHoldShelf = HoldNotPicking;
            var opts = p.kind == PlaceKind.Junkyard && YardHoldPicking ? YardHoldPickOptions() : PhoneOptions(p);
            const float OGap = 6f;
            float optTop = yy, optH = optTop - (foot + FootH + 10f);
            int cols = opts.Count > 4 ? 2 : 1;
            if (cols == 1 && opts.Count > Mathf.Max(1, Mathf.FloorToInt((optH + OGap) / (44f + OGap)))) cols = 2;
            float ow = cols == 2 ? (W - 10f) * 0.5f : Mathf.Min(W, 820f);
            // A label too long for its cell goes on two lines (never cut): the cells are then all two lines high.
            bool tall = false;
            for (int i = 0; i < opts.Count; i++)
                if (!string.IsNullOrEmpty(opts[i].sub) || EvTextW("8   " + opts[i].label, 20, true) > ow - 28f) tall = true;
            float minH = tall ? 56f : 44f;
            int rowsFit = Mathf.Max(1, Mathf.FloorToInt((optH + OGap) / (minH + OGap)));
            int capacity = Mathf.Min(cols * rowsFit, 8);
            bool paged = opts.Count > capacity;
            int perPage = Mathf.Max(1, capacity - (paged ? 1 : 0));
            int pages = Mathf.Max(1, Mathf.CeilToInt(opts.Count / (float)perPage));
            phoneOptPage = ((phoneOptPage % pages) + pages) % pages;
            int firstOpt = phoneOptPage * perPage, shownOpt = Mathf.Min(perPage, opts.Count - firstOpt);
            int cellsOpt = shownOpt + (paged ? 1 : 0);
            int rowsUsed = Mathf.Max(1, Mathf.CeilToInt(cellsOpt / (float)cols));
            float oh = Mathf.Clamp((optH - OGap * (rowsUsed - 1)) / rowsUsed, minH, 62f);
            for (int c = 0; c < cellsOpt; c++)
            {
                int col = c % cols, row = c / cols;
                float x = L + col * (ow + 10f), y = optTop - row * (oh + OGap);
                Vector2 pos = new Vector2(MenuKit.ColLeft(x, ow), y), size = new Vector2(ow, oh);
                if (paged && c == cellsOpt - 1)
                {
                    var more = MenuKit.Button(body, (c + 1) + "   MORE OPTIONS   (" + (phoneOptPage + 1) + " / " + pages + ")", new Vector2(0.5f, 1f),
                        pos, size, () => { phoneOptPage++; Rebuild(); }, 18, GoBg);
                    more.gameObject.name = "Btn_phoneopt_more";
                    phoneActs.Add(() => { phoneOptPage++; Rebuild(); });
                    break;
                }
                var o = opts[firstOpt + c];
                string line1 = (c + 1) + "   " + o.label, line2 = o.sub;
                if (string.IsNullOrEmpty(line2) && EvTextW(line1, 20, true) > ow - 28f)
                {
                    // Break where the label breaks itself (a bracket, a dash, a question); failing
                    // that, at the last space the first line has room for.
                    int cut = -1;
                    foreach (var sep in new[] { "  (", " (", " - ", "? " })
                    {
                        int at = line1.LastIndexOf(sep, System.StringComparison.Ordinal);
                        if (at <= 4) continue;
                        int end = sep == "? " ? at + 1 : at;   // the mark stays on the first line
                        if (EvTextW(line1.Substring(0, end), 20, true) <= ow - 28f) { cut = end; break; }
                    }
                    if (cut < 0)
                        for (int i = line1.Length - 1; i > 4; i--)
                            if (line1[i] == ' ' && EvTextW(line1.Substring(0, i), 20, true) <= ow - 28f) { cut = i; break; }
                    if (cut > 0) { line2 = line1.Substring(cut).Trim(' ', '-'); line1 = line1.Substring(0, cut).TrimEnd(' ', '-', ','); }
                }
                bool twoLine = !string.IsNullOrEmpty(line2);
                var b = MenuKit.Button(body, twoLine ? "" : line1, new Vector2(0.5f, 1f), pos, size, o.act, 18,
                    o.act != null ? (Color?)null : MenuKit.BtnBgDisabled);
                b.gameObject.name = "Btn_phoneopt_" + (firstOpt + c + 1);
                if (twoLine)
                {
                    // Two lines in one button: what the option does, and the rest of it (a long car name, a price).
                    Color c1 = o.act != null ? Color.white : MenuKit.Dim;
                    MenuKit.FitOneLine(MenuKit.Label(b.transform, line1, 20, new Vector2(0.5f, 0.5f), new Vector2(0f, 13f),
                        TextAnchor.MiddleCenter, c1, ow - 24f, 26f, bold: true), ow - 24f);
                    MenuKit.FitOneLine(MenuKit.Label(b.transform, line2, MenuKit.Tiny, new Vector2(0.5f, 0.5f), new Vector2(0f, -13f),
                        TextAnchor.MiddleCenter, o.act != null ? MenuKit.Accent : MenuKit.Dim, ow - 24f, 24f), ow - 24f);
                }
                phoneActs.Add(o.act);
            }
            if (fromPage)
            {
                while (phoneActs.Count < 8) phoneActs.Add(null);
                phoneActs.Add(PhoneBackToPage);
            }
        }
    }
}
