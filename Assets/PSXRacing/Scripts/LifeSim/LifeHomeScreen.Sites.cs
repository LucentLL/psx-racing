using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>LAB "pcsites" (round MENUS-1217): the desktop's pixel icons and logo, one home per job, the
    /// RANKINGS site with PRINT, printed pages in INVENTORY, the RIVALS tab off the strip. OFF = PC128.</summary>
    public static class PcSites
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_PCSITES") != "0";
    }

    /// <summary>A sheet of paper from the printer: this week's ranking (its lines as printed, a snapshot), or
    /// an event race's track map (drawn again from the venue when it is looked at). A LIST of these
    /// (JsonUtility).</summary>
    [System.Serializable]
    public class Printout
    {
        /// <summary>"rank" or "map".</summary>
        public string kind = "";
        public string title = "";
        public int day;
        public List<string> lines = new List<string>();
        public string ev = "";
        public int edition, race;
    }

    /// <summary>
    /// ROUND MENUS-1217 (owner, 2026-12-17, PC128 slides 4 and 6):
    ///  - 6: "Not a fan of icons or logo. Usage is very clunky and most 'apps' overlap features in other
    ///    menus (worse, it just goes to them instead of being accessible on PC)". The desktop keeps the
    ///    programs that DO their job on the CRT (CITY MAP, EVENTS BOARD, THE HERALD, and the new RANKINGS);
    ///    PHONE BOOK (= the PHONE tab), CALENDAR (= MAIN) and LOL (= CITY MAP again) go, and START keeps
    ///    SETTINGS and SHUT DOWN (its PROGRAMS repeated the icons, its PLACES the map's own list). The icons
    ///    and the logo are 48 x 48 pixel art drawn here, shown at a whole multiple of a screen pixel.
    ///  - 4: "Rivals 'Blacklist' should be website on computer ... List for each car club. List for each
    ///    race type ... Print out page of weekly ranking. Similar idea for printing out track 'map' after
    ///    signing up for race." The RANKINGS site: the ladder with CHALLENGE, a page per club, a page per
    ///    race type from the player's own results; PRINT puts a sheet in INVENTORY; signing up for an event
    ///    prints each race's map.
    /// </summary>
    public partial class LifeHomeScreen
    {
        bool pcSitesBuilt = true;
        /// <summary>The RANKINGS page on show: "ladder", "club:&lt;id&gt;", "type:&lt;kind&gt;".</summary>
        string pcRankPage = "ladder";
        /// <summary>The printed page open full screen (index in S.prints), and the list's page.</summary>
        int printOpen = -1, printListPage;

        public const int PrintsKept = 12;
        static readonly string[] RaceKinds = { "drag", "sprint", "circuit", "city", "mountain" };

        // =================== pixel art ===================

        static readonly Dictionary<string, Texture2D> pixCache = new Dictionary<string, Texture2D>();

        /// <summary>A 48 x 48 icon (or the logo), drawn once: flat fills, then a one-pixel black outline
        /// round every shape and light from the top left (a lit top-left rim, a shaded bottom-right one).
        /// Own art: no picture file, nobody's icon.</summary>
        static Texture2D PixArt(string id)
        {
            if (pixCache.TryGetValue(id, out var have) && have != null) return have;
            int N = id == "logo16" ? 16 : 48;
            var px = new Color32[N * N];   // row 0 = the TOP; flipped on upload
            Color32 C(int r, int g, int b) => new Color32((byte)r, (byte)g, (byte)b, 255);
            void Set(int x, int y, Color32 c) { if (x >= 0 && y >= 0 && x < N && y < N) px[y * N + x] = c; }
            void Box(int x0, int y0, int x1, int y1, Color32 c) { for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) Set(x, y, c); }
            void Disc(float cx, float cy, float r, Color32 c)
            {
                for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                    if ((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy) <= r * r) Set(x, y, c);
            }
            void Line(int x0, int y0, int x1, int y1, int w, Color32 c)
            {
                int n = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
                for (int i = 0; i <= n; i++)
                {
                    int x = Mathf.RoundToInt(Mathf.Lerp(x0, x1, n == 0 ? 0 : i / (float)n)), y = Mathf.RoundToInt(Mathf.Lerp(y0, y1, n == 0 ? 0 : i / (float)n));
                    Box(x, y, x + w - 1, y + w - 1, c);
                }
            }
            var paper = C(236, 232, 214); var ink = C(24, 24, 28); var grey = C(132, 132, 140);
            switch (id)
            {
                case "map":   // a folded street map, three panels, a river, a park and a red pin
                    Box(5, 9, 18, 41, C(226, 220, 190)); Box(19, 7, 31, 39, C(200, 194, 162)); Box(32, 9, 43, 41, C(226, 220, 190));
                    Box(8, 28, 15, 36, C(96, 160, 80));
                    Line(5, 22, 43, 30, 2, C(70, 120, 200));
                    Line(12, 10, 12, 40, 1, grey); Line(5, 17, 43, 15, 1, grey); Line(36, 10, 36, 40, 1, grey);
                    Disc(27, 17, 5.5f, C(214, 40, 30)); Box(26, 21, 28, 27, C(214, 40, 30)); Disc(27, 17, 2f, C(255, 236, 200));
                    break;
                case "events":   // a chequered flag on its pole, waving
                    Box(7, 5, 9, 44, C(120, 76, 40));
                    for (int x = 10; x <= 41; x++)
                    {
                        int dy = Mathf.RoundToInt(2.2f * Mathf.Sin((x - 10) * 0.21f));
                        for (int y = 7; y <= 28; y++)
                        {
                            bool dark = (((x - 10) / 5) + ((y - 7) / 5)) % 2 == 0;
                            Set(x, y + dy, dark ? ink : C(244, 244, 240));
                        }
                    }
                    Disc(8, 5, 2.5f, C(230, 200, 60));
                    break;
                case "herald":   // a folded newspaper: the masthead, a picture, the columns
                    Box(10, 8, 42, 42, C(206, 202, 186)); Box(6, 6, 38, 40, paper);
                    Box(9, 9, 35, 13, ink);
                    Box(9, 17, 20, 27, C(120, 140, 170)); Disc(15, 21, 2.5f, C(240, 220, 120));
                    for (int r = 0; r < 4; r++) Box(23, 17 + r * 3, 35, 17 + r * 3, grey);
                    for (int r = 0; r < 4; r++) { Box(9, 30 + r * 3, 20, 30 + r * 3, grey); Box(23, 30 + r * 3, 35, 30 + r * 3, grey); }
                    break;
                case "ranks":   // a gold cup on a dark plinth, a 1 on it
                    Disc(24, 12, 11f, C(236, 186, 40)); Box(13, 4, 35, 12, C(236, 186, 40));
                    Box(5, 7, 12, 9, C(236, 186, 40)); Box(5, 9, 7, 16, C(236, 186, 40)); Box(5, 16, 14, 18, C(236, 186, 40));
                    Box(36, 7, 43, 9, C(236, 186, 40)); Box(41, 9, 43, 16, C(236, 186, 40)); Box(34, 16, 43, 18, C(236, 186, 40));
                    Box(21, 23, 27, 31, C(200, 150, 30)); Box(16, 31, 32, 34, C(236, 186, 40));
                    Box(12, 35, 36, 44, C(70, 44, 30));
                    Box(23, 8, 25, 18, C(150, 100, 10)); Box(21, 9, 22, 10, C(150, 100, 10)); Box(21, 18, 27, 18, C(150, 100, 10));
                    Box(18, 38, 30, 41, C(220, 210, 180));
                    break;
                case "logo":   // WINDOORS: a door swung open on a warm room, the light spilling out over the step
                    Box(6, 4, 41, 7, C(60, 40, 110));                          // the lintel
                    Box(6, 4, 10, 40, C(60, 40, 110)); Box(37, 4, 41, 40, C(60, 40, 110));   // the jambs
                    Box(11, 8, 36, 40, C(255, 214, 92));                       // the lit opening
                    Box(11, 30, 36, 40, C(255, 168, 60));                      // the room's floor, warmer
                    for (int x = 4; x <= 44; x++)                             // the light on the step, widening
                        for (int y = 41; y <= 46; y++)
                            if (Mathf.Abs(x - 23.5f) <= 12.5f + (y - 41) * 1.6f) Set(x, y, C(255, 226, 130));
                    for (int x = 11; x <= 22; x++)
                    {
                        float t = (x - 11) / 11f;
                        int y0 = Mathf.RoundToInt(Mathf.Lerp(8, 2, t)), y1 = Mathf.RoundToInt(Mathf.Lerp(40, 46, t));
                        for (int y = y0; y <= y1; y++) Set(x, y, C(32, 138, 130));
                        if (x >= 13 && x <= 20) { Set(x, y0 + 4, C(20, 96, 92)); Set(x, (y0 + y1) / 2, C(20, 96, 92)); Set(x, y1 - 4, C(20, 96, 92)); }
                    }
                    Box(13, 13, 20, 20, C(150, 220, 240));                     // its window
                    Disc(20, 27, 1.6f, C(255, 236, 120));                      // the knob
                    break;
                case "logo16":   // the same open door at 16 x 16: title bars, START, the Start menu
                    Box(2, 1, 13, 2, C(60, 40, 110)); Box(2, 1, 3, 12, C(60, 40, 110)); Box(12, 1, 13, 12, C(60, 40, 110));
                    Box(4, 3, 11, 12, C(255, 214, 92)); Box(4, 9, 11, 12, C(255, 168, 60));
                    for (int x = 1; x <= 14; x++) Set(x, 13, C(255, 226, 130));
                    for (int x = 4; x <= 7; x++) { int y0 = 3 - (x - 4) / 2, y1 = 12 + (x - 4) / 2; for (int y = y0; y <= y1; y++) Set(x, y, C(32, 138, 130)); }
                    Set(5, 5, C(150, 220, 240)); Set(6, 5, C(150, 220, 240)); Set(7, 8, C(255, 236, 120));
                    break;
                case "print":   // the printer's sheet (INVENTORY rows)
                    Box(10, 4, 38, 44, paper);
                    for (int r = 0; r < 8; r++) Box(14, 9 + r * 4, r % 3 == 2 ? 26 : 34, 9 + r * 4, grey);
                    break;
            }
            // The outline and the light from the top left.
            var shaded = (Color32[])px.Clone();
            bool Filled(int x, int y) => x >= 0 && y >= 0 && x < N && y < N && px[y * N + x].a > 0;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    if (!Filled(x, y))
                    {
                        if (Filled(x - 1, y) || Filled(x + 1, y) || Filled(x, y - 1) || Filled(x, y + 1)) shaded[y * N + x] = C(0, 0, 0);
                        continue;
                    }
                    var c = px[y * N + x];
                    bool lit = !Filled(x - 1, y) || !Filled(x, y - 1), dark = !Filled(x + 1, y) || !Filled(x, y + 1);
                    if (lit) shaded[y * N + x] = Color32.Lerp(c, new Color32(255, 255, 255, 255), 0.35f);
                    else if (dark) shaded[y * N + x] = Color32.Lerp(c, new Color32(0, 0, 0, 255), 0.35f);
                }
            var flipped = new Color32[N * N];
            for (int y = 0; y < N; y++) System.Array.Copy(shaded, y * N, flipped, (N - 1 - y) * N, N);
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "PcPix_" + id, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            tex.SetPixels32(flipped);
            tex.Apply(false, false);
            pixCache[id] = tex;
            return tex;
        }

        /// <summary>The design units one screen pixel takes on the page being laid out.</summary>
        static float UnitsPerPixel()
        {
            float screenH = MenuKit.ScreenSizeOverride.y > 0f ? MenuKit.ScreenSizeOverride.y : Screen.height;
            return MenuKit.DesignHeight / Mathf.Max(1f, screenH);
        }

        /// <summary>The size in units of a 48-pixel picture shown at the whole multiple of a screen pixel
        /// nearest to <paramref name="wantUnits"/>.</summary>
        static float PixSize(float wantUnits)
        {
            float upp = UnitsPerPixel();
            int k = Mathf.Max(1, Mathf.RoundToInt(wantUnits / (48f * upp)));
            return 48f * k * upp;
        }

        /// <summary>The 16 x 16 logo at the whole multiple of a screen pixel nearest <paramref name="h"/> units (PcDoor).</summary>
        static void PixLogo16(Transform parent, float left, float top, float h)
        {
            float upp = UnitsPerPixel();
            float size = 16f * Mathf.Max(1, Mathf.RoundToInt(h / (16f * upp))) * upp;
            var ri = PixImage(parent, "logo16", left, top - (h - size) * 0.5f, size);
            ri.gameObject.name = "PcLogo16";
        }

        static RawImage PixImage(Transform parent, string id, float left, float top, float size)
        {
            var go = new GameObject("Pix_" + id, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var ri = go.AddComponent<RawImage>();
            ri.texture = PixArt(id);
            ri.raycastTarget = false;
            var rt = ri.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(left, top);
            rt.sizeDelta = new Vector2(size, size);
            return ri;
        }

        // =================== the desktop ===================

        List<PcProgram> PcProgramsNew()
        {
            var list = new List<PcProgram>();
            list.Add(new PcProgram { id = "map", label = "City Map", run = PcGoMap });
            var board = Places.ById(Places.BoardId);
            if (board != null && Places.IsKnown(S, board))
                list.Add(new PcProgram { id = "events", label = "Events Board", run = () => OpenSite(board) });
            list.Add(new PcProgram { id = "ranks", label = "Rankings", run = () => PcGoRanks("ladder") });
            var paper = Places.ById("herald");
            if (paper != null && Places.IsKnown(S, paper))
                list.Add(new PcProgram { id = "herald", label = "The Herald", run = () => OpenSite(paper) });
            return list;
        }

        /// <summary>The desktop (LAB pcsites): the logo and its name on the wallpaper, the icons in a column
        /// from the top left, each a picture with its name under it on the desktop's own colour.</summary>
        void BuildPcDesktopNew()
        {
            PcDesktop(null);
            float H = BodyH - PcTaskH;
            float logo = PixSize(Mathf.Min(H * 0.42f, 230f));
            float lx = ColR - logo - 90f, ly = -Mathf.Max(14f, (H - logo - 50f) * 0.5f);
            PixImage(body, "logo", lx, ly, logo);
            PcText("Windoors 98", 30, lx - 70f, ly - logo - 6f, logo + 140f, 40f, Color.white, TextAnchor.MiddleCenter, true);

            var progs = PcProgramsNew();
            float icon = PixSize(64f);
            const float CellW = 150f, Gap = 12f;
            float cellH = icon + 40f;
            int rows = Mathf.Max(1, Mathf.FloorToInt((H - 16f + Gap) / (cellH + Gap)));
            for (int i = 0; i < progs.Count; i++)
            {
                var pr = progs[i];
                int col = i / rows, row = i % rows;
                float left = ColL + 8f + col * (CellW + Gap), top = -12f - row * (cellH + Gap);
                var b = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(left, CellW), top),
                    new Vector2(CellW, cellH), () => pr.run(), 20, new Color(1f, 1f, 1f, 0f));
                b.gameObject.name = "Btn_icon_" + pr.id;
                var edge = b.transform.Find("Edge");
                if (edge != null) edge.gameObject.SetActive(false);
                PixImage(b.transform, pr.id, -icon * 0.5f, 0f, icon);
                FitNoCut(PcText(pr.label, 20, -CellW * 0.5f + 2f, -icon - 4f, CellW - 4f, 30f, Color.white,
                    TextAnchor.MiddleCenter, false, b.transform), CellW - 4f);
            }
        }

        // =================== the RANKINGS site ===================

        void PcGoRanks(string page)
        {
            pcStart = false;
            pcStartSub = "";
            pcRankPage = page;
            pcPageScroll = 0f;
            pcView = "ranks";
            tab = "computer";
            Rebuild();
        }

        static string RaceKindOf(TrackCatalog.TrackDef d)
        {
            if (d == null) return "";
            if (d.IsDragEvent) return "drag";
            if (d.city) return "city";
            if (d.stage) return "mountain";
            if (d.loop) return "circuit";
            return "sprint";
        }

        static string KindWord(string k) => k == "drag" ? "DRAG" : k == "sprint" ? "SPRINT" : k == "circuit" ? "CIRCUIT" : k == "city" ? "CITY" : "MOUNTAIN";

        struct RaceResult { public int day, place, prize; public string when, venue, ev; }

        /// <summary>The player's own finished event races of one kind, newest first, from the career's
        /// entries (closed entries are kept a few weeks: Events.Tick).</summary>
        List<RaceResult> ResultsOfKind(string kind)
        {
            var list = new List<RaceResult>();
            if (S.evEntries == null) return list;
            foreach (var e in S.evEntries)
            {
                var ev = Events.ById(e.id);
                if (ev == null) continue;
                for (int r = 0; r < e.place.Count && r < ev.races.Length; r++)
                {
                    int pl = e.place[r];
                    if (pl == Events.Pending || pl == Events.Withdrawn) continue;
                    int vi = Events.VenueOf(ev, r);
                    if (vi < 0) continue;
                    var def = TrackCatalog.At(vi);
                    if (RaceKindOf(def) != kind) continue;
                    list.Add(new RaceResult
                    {
                        day = Events.RaceDay(ev, e.edition, r), place = pl, prize = r < e.prize.Count ? e.prize[r] : 0,
                        when = LifeRules.DateLabel(Events.RaceDay(ev, e.edition, r)), venue = def.name, ev = ev.shortName,
                    });
                }
            }
            list.Sort((a, b) => b.day.CompareTo(a.day));
            return list;
        }

        static string PlaceWord(int pl) =>
            pl > 0 ? (pl == 1 ? "1ST" : pl == 2 ? "2ND" : pl == 3 ? "3RD" : pl + "TH")
            : pl == Events.NoShow ? "NO-SHOW" : pl == Events.Dnf ? "DNF" : pl == Events.WrongCar ? "WRONG CAR" : "-";

        string WeekLine() => "WEEK OF " + LifeRules.DateLabel(LifeRules.WeekStart(S.day)).ToUpperInvariant();

        /// <summary>The page's text as lines: what the site shows and what PRINT puts on paper.</summary>
        List<string> RankLines(string page, out string title)
        {
            var L = new List<string>();
            if (page.StartsWith("club:"))
            {
                var c = Clubs.ById(page.Substring(5));
                title = c != null ? c.name : "CLUB";
                if (c == null) return L;
                var st = Clubs.StandingOf(S, c);
                int crank = Events.StandingRank(S, c);
                L.Add("CARS: " + c.rule + "   -   CLUB POINTS RANK #" + crank + " OF " + Clubs.All.Length +
                      (Clubs.IsMember(S, c) ? "   -   YOU ARE A MEMBER" : ""));
                if (st == null || st.board == null || st.board.Count == 0)
                {
                    // Not joined yet: the club's members and what they drive (the club's own roster), no records to show.
                    L.Add("MEMBERS AND THEIR CARS (RECORDS ARE FOR MEMBERS ONLY)");
                    foreach (var a in Clubs.Roster(c))
                    {
                        var spec = Clubs.MemberCar(c, a);
                        L.Add(a + "|" + (spec != null ? ShortCar(spec.name) : "") + "|MEMBER");
                    }
                    return L;
                }
                for (int i = 0; i < st.board.Count; i++)
                {
                    var e = st.board[i];
                    L.Add("#" + (i + 1) + "  " + (e.IsPlayer ? S.playerName + " (YOU)" : e.alias) + "||" + e.wins + "W " + e.losses + "L");
                }
                return L;
            }
            if (page.StartsWith("type:"))
            {
                string k = page.Substring(5);
                title = KindWord(k) + " RACES";
                var res = ResultsOfKind(k);
                int wins = 0, pods = 0, best = 99, money = 0;
                foreach (var r in res) { if (r.place == 1) wins++; if (r.place >= 1 && r.place <= 3) pods++; if (r.place > 0) best = Mathf.Min(best, r.place); money += r.prize; }
                L.Add("YOU: " + res.Count + " STARTS, " + wins + " WINS, " + pods + " PODIUMS, BEST " +
                      (best < 99 ? PlaceWord(best) : "NONE") + ", " + MenuKit.Money(money) + " WON");
                if (res.Count == 0) L.Add("No " + KindWord(k).ToLowerInvariant() + " results yet. Sign up on the EVENTS BOARD.");
                foreach (var r in res) L.Add(r.when.ToUpperInvariant().Replace(" 199X", "") + "  " + r.ev + "|" + r.venue + "|" + PlaceWord(r.place) + (r.prize > 0 ? "  " + MenuKit.Money(r.prize) : ""));
                return L;
            }
            title = "THE BLACKLIST";
            var board = Blacklist.Board(S);
            for (int rank = 1; rank <= board.Count; rank++)
            {
                var e = board[rank - 1];
                string car = e.IsPlayer ? (S.ActiveCar != null ? S.ActiveCar.displayName : "no car") : Blacklist.CarName(Blacklist.ByAlias(e.alias));
                L.Add("#" + rank + "  " + (e.IsPlayer ? S.playerName + " (YOU)" : e.alias) + "|" + ShortCar(car) + "|" + e.wins + "W " + e.losses + "L");
            }
            return L;
        }

        void BuildPcRanks()
        {
            const string Site = "QUEEN CITY STREET LIST";
            PcDesktop("Street List");
            float H = BodyH - PcTaskH;
            float left = ColL, w = ColW, top = -4f, h = H - 8f;
            float y = PcWindow(Site + " - LOL Navigator", left, top, w, h, PcGoDesktop);
            float x0 = left + 10f, cw = w - 20f;
            const float PageBtn = 158f;
            float barY = y;
            float freeRight = PcToolbar(ref y, x0, cw, () => { if (pcRankPage != "ladder") PcGoRanks("ladder"); else PcGoDesktop(); }, false, null,
                "lol://members.lol/~qcstreet/" + pcRankPage.Replace(':', '_') + ".html", PageBtn * 2f + 12f);

            // The site's own menu: two rows, every page one press away, PRINT at the end.
            float bh = 36f, gap = 4f;
            var row1 = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("ladder", "LADDER") };
            foreach (var c in Clubs.All) row1.Add(new KeyValuePair<string, string>("club:" + c.id, c.shortName));
            var row2 = new List<KeyValuePair<string, string>>();
            foreach (var k in RaceKinds) row2.Add(new KeyValuePair<string, string>("type:" + k, KindWord(k)));
            void NavRow(List<KeyValuePair<string, string>> items, float extraW)
            {
                float bw = (cw - extraW - gap * (items.Count - 1)) / items.Count, x = x0;
                foreach (var it in items)
                {
                    string pg = it.Key;
                    bool on = pcRankPage == pg;
                    var nb = PcButton(it.Value, x, y, bw, bh, on ? null : (UnityEngine.Events.UnityAction)(() => PcGoRanks(pg)), 18,
                        on ? new Color(1f, 0.86f, 0.30f, 1f) : (Color?)null, on ? PcOnBright : (Color?)null);
                    nb.gameObject.name = "Btn_rank_" + pg;
                    if (on) PcChosen(nb);
                    x += bw + gap;
                }
            }
            NavRow(row1, 0f);
            y -= bh + gap;
            float printW = 170f;
            NavRow(row2, printW + gap);
            PcButton("PRINT PAGE", x0 + cw - printW, y, printW, bh, PrintRankPage, 18, new Color(1f, 0.93f, 0.45f, 1f), PcOnBright)
                .gameObject.name = "Btn_rank_print";
            y -= bh + 6f;

            // The page: a 1990s fan site, black with yellow, cut into screens (PAGE UP / PAGE DOWN).
            var paper = new Color(0.03f, 0.03f, 0.06f, 1f);
            Color head = new Color(1f, 0.90f, 0.25f, 1f), ink = new Color(0.88f, 0.92f, 1f, 1f), dim = new Color(0.55f, 0.85f, 0.55f, 1f);
            // The site's foot line is part of the frame, under the list's box: it never makes a screen of its own.
            float boxTop = y, boxH = boxTop - (top - h + 10f) - 30f;
            var box = PcRect(body, "PcPaper", x0, boxTop, cw, boxH, paper);
            FitNoCut(PcText("Results sent in by the members. Best viewed at 800 x 600.   You are visitor no. " +
                (4100 + S.day * 13).ToString("000000"), 18, x0 + 4f, boxTop - boxH - 2f, cw - 8f, 26f, PcDim), cw - 8f);
            var view = MenuKit.Stretch(box, "PcPageView", Vector2.zero, Vector2.one, 3f, 3f, 3f, -3f);
            var outer = body;
            var inner = MenuKit.ScrollBody(view);
            pcScroll = view.GetComponent<ScrollRect>();
            body = inner;
            float px = x0 + 14f, pw = cw - 28f, cy = -8f;
            var lines = RankLines(pcRankPage, out string title);
            FitNoCut(PcText(title + "   -   " + WeekLine(), 26, px, cy, pw, 36f, head, bold: true), pw);
            cy -= 40f;

            bool ladder = pcRankPage == "ladder";
            var ch = S.blChallenge;
            bool live = ch != null && ch.Live;
            var above = Blacklist.Above(S);
            if (ladder)
            {
                string note = !S.blInvited ? "You are not on the list. Somebody has to ask you first."
                    : live ? "YOUR SERIES WITH " + ch.alias + " IS ON. The legs are raced from the house: RIVALS on MAIN."
                    : above == null ? "The whole board is yours." : Blacklist.ChallengeRefusal(S) ?? ("Next up: " + above.alias + ". CHALLENGE is on the row.");
                FitNoCut(PcText(note, 20, px, cy, pw, 28f, dim), pw);
                cy -= 32f;
            }
            int first = ladder ? 0 : 1;
            if (!ladder && lines.Count > 0) { FitNoCut(PcText(lines[0], 20, px, cy, pw, 28f, dim, bold: true), pw); cy -= 32f; }
            var board = ladder ? Blacklist.Board(S) : null;
            const float RowH = 34f;
            for (int i = first; i < lines.Count; i++)
            {
                string[] parts = lines[i].Split('|');
                bool you = parts[0].Contains("(YOU)");
                float btnW = 0f;
                if (ladder && S.blInvited && !live && above != null && board != null && i < board.Count && board[i].alias == above.alias)
                {
                    btnW = 170f;
                    string stop = Blacklist.CanChallengeUp(S) ? (CarWhere.Available(S, S.ActiveCar) ? null : "NO CAR") : "NOT TAKING CALLS";
                    var alias = above.alias;
                    PcButton(stop ?? "CHALLENGE", px + pw - btnW, cy + 2f, btnW, RowH - 2f, stop != null ? null : (UnityEngine.Events.UnityAction)(() =>
                    {
                        Blacklist.ChallengeUp(S);
                        LifeSimManager.Save();
                        Rebuild();
                        Toast("BEST OF " + Blacklist.SeriesRaces + " vs " + alias + " — " + Blacklist.ChallengeDays + " DAYS");
                    }), 18, new Color(1f, 0.84f, 0.30f, 1f), PcOnBright).gameObject.name = "Btn_rank_challenge";
                }
                // Three columns (who | car or road | record), every word whole: a column too narrow takes a smaller type.
                Color rowInk = you ? head : ink;
                if (parts.Length >= 3)
                {
                    float recW = 150f, colA = pcRankPage.StartsWith("type:") ? pw * 0.30f : pw * 0.27f;
                    float colB = pw - colA - recW - btnW - 16f;
                    FitNoCut(PcText(parts[0], 20, px, cy, colA - 6f, RowH, rowInk, bold: you), colA - 6f);
                    FitNoCut(PcText(parts[1], 20, px + colA, cy, colB, RowH, rowInk, bold: you), colB);
                    FitNoCut(PcText(parts[2], 20, px + colA + colB + 6f, cy, recW, RowH, rowInk, TextAnchor.MiddleRight), recW);
                }
                else
                {
                    float recW = 220f, nameW = pw - recW - btnW - 12f;
                    FitNoCut(PcText(parts[0], 20, px, cy, nameW, RowH, rowInk, bold: you), nameW);
                    if (parts.Length > 1) FitNoCut(PcText(parts[1], 20, px + nameW + 4f, cy, recW, RowH, rowInk, TextAnchor.MiddleRight), recW);
                }
                cy -= RowH;
            }
            body = outer;
            float viewH = boxH - 6f;
            MenuKit.FitScrollContent(inner, viewH, 8f);
            PcBevel(box, false);
            box.GetComponent<Image>().raycastTarget = false;
            PcPageButtons(inner, viewH, freeRight, barY, PageBtn);
        }

        /// <summary>No word is ever cut (owner's rule): a line too long for its room takes a smaller type,
        /// down to 17; it is never ended with an ellipsis. True when it fits.</summary>
        static bool FitNoCut(Text t, float w)
        {
            if (t == null) return true;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            while (t.preferredWidth > w && t.fontSize > 17) t.fontSize--;
            return t.preferredWidth <= w;
        }

        /// <summary>A car's short name: make, model, year - the brackets (chassis codes, trims) left out, and
        /// words before the year dropped until it is 24 letters or fewer (never fewer than two words).</summary>
        static string ShortCar(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var sb = new System.Text.StringBuilder();
            int depth = 0;
            foreach (char ch in name) { if (ch == '(') depth++; else if (ch == ')') depth = Mathf.Max(0, depth - 1); else if (depth == 0) sb.Append(ch); }
            var words = new List<string>(sb.ToString().Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries));
            string year = words.Count > 0 && (words[words.Count - 1].StartsWith("`") || words[words.Count - 1].StartsWith("'")) ? words[words.Count - 1] : null;
            if (year != null) words.RemoveAt(words.Count - 1);
            while (words.Count > 2 && string.Join(" ", words.ToArray()).Length + (year != null ? year.Length + 1 : 0) > 24) words.RemoveAt(words.Count - 1);
            return string.Join(" ", words.ToArray()) + (year != null ? " " + year : "");
        }

        /// <summary>A chosen tab or button: dark words on its face, pressed in (a sunken bevel over the raised one).</summary>
        void PcChosen(Button b)
        {
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.color = PcOnBright;
            PcBevel((RectTransform)b.transform, false, 3f);
        }

        // =================== the printer ===================

        void AddPrint(Printout p)
        {
            if (S.prints == null) S.prints = new List<Printout>();
            S.prints.Add(p);
            while (S.prints.Count > PrintsKept) S.prints.RemoveAt(0);
        }

        void PrintRankPage()
        {
            var lines = RankLines(pcRankPage, out string title);
            AddPrint(new Printout { kind = "rank", title = title + "  -  " + WeekLine(), day = S.day, lines = lines });
            LifeSimManager.Save();
            Rebuild();
            Toast("PRINTED: " + title + " - IN YOUR INVENTORY");
        }

        /// <summary>Signing up for an event prints each of its races' maps (EventSignUp).</summary>
        void PrintEventMaps(EventDef ev)
        {
            if (!PcSites.On || ev == null) return;
            var e = Events.ActiveEntry(S, ev);
            int edition = e != null ? e.edition : Events.ShownEdition(S, ev);
            for (int r = 0; r < ev.races.Length; r++)
                AddPrint(new Printout { kind = "map", title = ev.name + "  -  RACE " + (r + 1) + " OF " + ev.races.Length, day = S.day, ev = ev.id, edition = edition, race = r });
        }

        // =================== INVENTORY: the printed pages ===================

        /// <summary>The printed pages in INVENTORY: one row each, newest first; one pager; a row opens the
        /// sheet full screen.</summary>
        void BuildPrints()
        {
            float y = -16f;
            PageHeader(ref y, "PRINTED PAGES");
            var list = S.prints ?? new List<Printout>();
            float footH = 50f, foot = -(BodyH - MenuKit.ScrollPad - 2f);
            float w = Mathf.Min(ColW, 900f), x = MenuKit.ColLeft(ColL, w);
            if (list.Count == 0)
                MenuKit.Label(body, "Nothing printed yet. PRINT on the computer's RANKINGS site, or sign up for an event.", MenuKit.Tiny,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Dim, ColW, height: 26f);
            const float RowH = 50f, Gap = 6f;
            int fit = Mathf.Max(1, Mathf.FloorToInt((y - (foot + footH + 10f) + Gap) / (RowH + Gap)));
            int pages = Mathf.Max(1, Mathf.CeilToInt(list.Count / (float)fit));
            printListPage = Mathf.Clamp(printListPage, 0, pages - 1);
            for (int k = 0; k < fit; k++)
            {
                int i = list.Count - 1 - (printListPage * fit + k);
                if (i < 0) break;
                var p = list[i];
                int idx = i;
                var b = MenuKit.Button(body, (p.kind == "map" ? "TRACK MAP:  " : "RANKING:  ") + p.title + "   (" + LifeRules.DateLabel(p.day) + ")",
                    new Vector2(0.5f, 1f), new Vector2(x, y), new Vector2(w, RowH), () => { printOpen = idx; invDoor = "print"; tab = "print"; Rebuild(); }, 18);
                b.gameObject.name = "Btn_print_" + idx;
                FitNoCut(b.GetComponentInChildren<Text>(), w - 20f);
                y -= RowH + Gap;
            }
            float bw = Mathf.Min(260f, (ColW - 20f) / 3f);
            MenuKit.Button(body, "BACK", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, bw), foot + footH), new Vector2(bw, footH),
                () => { invDoor = ""; tab = "inventory"; Rebuild(); }, 18);
            if (pages > 1)
            {
                MenuKit.Button(body, "< PREV PAGE", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL + bw + 10f, bw), foot + footH), new Vector2(bw, footH),
                    printListPage > 0 ? (UnityEngine.Events.UnityAction)(() => { printListPage--; Rebuild(); }) : null, 18);
                MenuKit.Button(body, "NEXT PAGE >  (" + (printListPage + 1) + "/" + pages + ")", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL + 2f * (bw + 10f), bw), foot + footH),
                    new Vector2(bw, footH), printListPage < pages - 1 ? (UnityEngine.Events.UnityAction)(() => { printListPage++; Rebuild(); }) : null, 18);
            }
        }

        /// <summary>One printed sheet, full screen: black on white paper. A ranking is its lines as printed;
        /// a track map is the venue's route from above (start white, finish red), and the facts.</summary>
        void BuildPrintSheet()
        {
            var list = S.prints ?? new List<Printout>();
            if (printOpen < 0 || printOpen >= list.Count) { tab = "prints"; BuildPrints(); return; }
            var p = list[printOpen];
            float foot = -(BodyH - MenuKit.ScrollPad - 2f), footH = 48f;
            float top = -6f, h = top - (foot + footH + 10f);
            float w = ColW, x = ColL;
            var sheet = MenuKit.Rect(body, "PrintSheet", new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(x, top), new Vector2(w, h), new Color(0.97f, 0.96f, 0.92f, 1f));
            sheet.GetComponent<Image>().raycastTarget = false;
            Color ink = new Color(0.08f, 0.08f, 0.10f, 1f), soft = new Color(0.35f, 0.35f, 0.38f, 1f);
            Text T(string s, int size, float lx, float ty, float tw, float th, Color c, TextAnchor a = TextAnchor.MiddleLeft, bool bold = false)
            {
                var t = MenuKit.Label(sheet, s, size, new Vector2(0f, 1f), new Vector2(a == TextAnchor.MiddleRight ? lx + tw : lx, ty), a, c, tw, th, bold);
                var ol = t.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                FitNoCut(t, tw);
                return t;
            }
            float m = 24f, cy = -16f;
            if (p.kind == "map")
            {
                var ev = Events.ById(p.ev);
                int vi = ev != null ? Events.VenueOf(ev, p.race) : -1;
                float size = Mathf.Min(h - 32f, w * 0.55f);
                float fx = m + size + 24f, fw = w - fx - m, fy = cy;
                T(p.title, 24, fx, fy, fw, 34f, ink, bold: true); fy -= 36f;
                T("Printed " + LifeRules.DateLabel(p.day), 18, fx, fy, fw, 24f, soft); fy -= 36f;
                if (ev == null || vi < 0) T("This race's road is not in this build.", 20, fx, fy, fw, 28f, ink);
                else
                {
                    var def = TrackCatalog.At(vi);
                    int cpCount = PaperMap.Build(sheet, def, m, cy, size);
                    void Fact(string k, string v) { T(k, 18, fx, fy, fw, 24f, soft); fy -= 24f; T(v, 22, fx, fy, fw, 30f, ink, bold: true); fy -= 38f; }
                    Fact("ROUTE", def.name.ToUpperInvariant() + "  -  " + RouteGeo.KindOf(def));
                    float km = def.LengthM / 1000f;
                    Fact("LENGTH", km > 0f ? (km * 0.621371f).ToString("0.0") + " MI  (" + km.ToString("0.0") + " KM)" + (def.loop && def.laps > 1 ? ", " + def.laps + " LAPS" : "") : "NOT MEASURED");
                    Fact("CHECKPOINTS", cpCount > 0 ? cpCount + ", NUMBERED ON THE MAP - ANY ROUTE BETWEEN THEM" : "NONE - FOLLOW THE ROUTE");
                    Fact("START / FINISH", def.loop ? "THE BLACK SQUARE, BOTH" : "BLACK SQUARE START, CHEQUERED FINISH");
                    Fact("DATE", Events.WhenLine(ev, p.edition, p.race).ToUpperInvariant());
                    Fact("ENTRY", MenuKit.Money(ev.fee) + " (PAID)" + (ev.street ? ", STREET, TRAFFIC ON" : ", SANCTIONED, ROADS CLOSED"));
                }
            }
            else
            {
                T(p.title, 26, m, cy, w - 2f * m, 34f, ink, bold: true);
                cy -= 36f;
                T("Queen City Street List, printed " + LifeRules.DateLabel(p.day), 18, m, cy, w - 2f * m, 24f, soft);
                cy -= 30f;
                float rowH = Mathf.Clamp((h + cy - 16f) / Mathf.Max(1, p.lines.Count), 18f, 30f);
                int size = rowH >= 28f ? 20 : 17;
                float inner = w - 2f * m, colA = inner * 0.32f, recW = 170f, colB = inner - colA - recW - 12f;
                foreach (var line in p.lines)
                {
                    var parts = line.Split('|');
                    bool you = parts[0].Contains("(YOU)");
                    if (parts.Length >= 3)
                    {
                        T(parts[0], size, m, cy, colA - 6f, rowH, ink, bold: you);
                        T(parts[1], size, m + colA, cy, colB, rowH, ink, bold: you);
                        T(parts[2], size, m + colA + colB + 12f, cy, recW, rowH, ink, TextAnchor.MiddleRight);
                    }
                    else
                    {
                        T(parts[0], size, m, cy, inner - recW - 12f, rowH, ink, bold: you);
                        if (parts.Length > 1) T(parts[1], size, w - m - recW, cy, recW, rowH, ink, TextAnchor.MiddleRight);
                    }
                    cy -= rowH;
                    if (cy < -h + 16f) break;
                }
            }
            float bw = Mathf.Min(300f, ColW * 0.3f);
            MenuKit.Button(body, "BACK TO PRINTED PAGES", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, bw), foot + footH), new Vector2(bw, footH),
                () => { printOpen = -1; invDoor = "prints"; tab = "prints"; Rebuild(); }, 18);
        }
    }

    /// <summary>
    /// THE PRINTED TRACK MAP (round MENUS-1217 r2): paper, not a screen - black and grey lines on white.
    /// The streets in grey (the venue's baked street picture), the route as a heavy black line, the start a
    /// black square, the finish a chequered one (both read without colour, with their words), the
    /// checkpoints in numbered rings from the route's checkpoint file, and the street a checkpoint stands on
    /// beside its ring where the words have room.
    /// </summary>
    public class PaperMap : MaskableGraphic
    {
        List<Vector2> route = new List<Vector2>();
        readonly List<Vector2> rings = new List<Vector2>();
        Vector2 start, finish;
        bool loop;
        float size;

        static readonly Color Ink = new Color(0.06f, 0.06f, 0.07f, 1f), Paper = new Color(0.97f, 0.96f, 0.92f, 1f);

        /// <summary>Draw the map, <paramref name="sz"/> units square, its top left at (left, top) of the sheet.
        /// Returns how many checkpoints it numbered.</summary>
        public static int Build(RectTransform sheet, TrackCatalog.TrackDef def, float left, float top, float sz)
        {
            var frame = MenuKit.Rect(sheet, "PaperMap", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(left, top), new Vector2(sz, sz), Ink);
            frame.GetComponent<Image>().raycastTarget = false;
            var ground = MenuKit.Stretch(frame, "Ground", Vector2.zero, Vector2.one, 2f, 2f, 2f, -2f, Color.white);
            ground.gameObject.AddComponent<RectMask2D>();
            if (def == null || !Edition.Ships(def)) return 0;
            var pts = TrackCatalog.Sample(def, TrackCatalog.Spacing);
            if (pts == null || pts.Count < 2) return 0;
            RouteGeo.Frame(def, pts, out var centre, out float span);
            float s = sz - 4f;
            Vector2 L(float x, float z) => new Vector2((x - centre.x) / span * s, (z - centre.y) / span * s);

            // the streets, grey
            string key = RouteGeo.StreetKey(def);
            var streets = key != null ? Resources.Load<Texture2D>("RouteMaps/" + key) : null;
            if (streets != null)
            {
                var go = new GameObject("Streets", typeof(RectTransform));
                go.transform.SetParent(ground, false);
                var img = go.AddComponent<RawImage>();
                img.texture = streets;
                img.color = new Color(0.62f, 0.62f, 0.64f, 1f);
                img.raycastTarget = false;
                img.rectTransform.anchorMin = Vector2.zero; img.rectTransform.anchorMax = Vector2.one;
                img.rectTransform.offsetMin = img.rectTransform.offsetMax = Vector2.zero;
            }

            var gGo = new GameObject("Route", typeof(RectTransform));
            gGo.transform.SetParent(ground, false);
            var g = gGo.AddComponent<PaperMap>();
            g.raycastTarget = false;
            g.color = Ink;
            g.rectTransform.anchorMin = g.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            g.rectTransform.sizeDelta = new Vector2(s, s);
            g.size = s;
            foreach (var p in pts) g.route.Add(L(p.x, p.z));
            var ends = RouteGeo.EndsOf(def, pts);
            g.loop = ends.finish < 0;
            g.start = g.route[Mathf.Clamp(ends.start, 0, g.route.Count - 1)];
            g.finish = g.loop ? g.start : g.route[Mathf.Clamp(ends.finish, 0, g.route.Count - 1)];

            // the checkpoints, from the route's own file
            int n = 0;
            var labels = new List<Rect>();
            Text Word(string t, Vector2 at, int fs, bool bold, TextAnchor a, float w)
            {
                var lab = MenuKit.Label(g.rectTransform, t, fs, new Vector2(0.5f, 0.5f), at, a, Ink, w, 24f, bold);
                var ol = lab.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                return lab;
            }
            bool Free(Rect r) { foreach (var o in labels) if (o.Overlaps(r)) return false; labels.Add(r); return true; }
            Word(g.loop ? "START / FINISH" : "START", g.start + new Vector2(0f, 22f), 18, true, TextAnchor.MiddleCenter, 200f);
            labels.Add(new Rect(g.start.x - 80f, g.start.y + 10f, 160f, 24f));
            if (!g.loop) { Word("FINISH", g.finish + new Vector2(0f, -22f), 18, true, TextAnchor.MiddleCenter, 120f); labels.Add(new Rect(g.finish.x - 50f, g.finish.y - 34f, 100f, 24f)); }
            if (def.IsCityRace && !string.IsNullOrEmpty(def.cityRoute))
            {
                var ch = PSXRacing.CheckpointFile.ChainFor(PSXRacing.CheckpointFile.Load(def.cityRoute), def.Reversed);
                if (ch != null && ch.cps != null)
                {
                    n = ch.loop != 0 ? ch.cps.Length : ch.cps.Length - 1;
                    for (int i = 0; i < n; i++)
                    {
                        var c = ch.cps[i];
                        var at = L(c.x, c.z);
                        g.rings.Add(at);
                        Word((i + 1).ToString(), at, 17, true, TextAnchor.MiddleCenter, 30f);
                        labels.Add(new Rect(at.x - 12f, at.y - 12f, 24f, 24f));
                    }
                    for (int i = 0; i < n; i++)
                    {
                        var c = ch.cps[i];
                        if (string.IsNullOrEmpty(c.name)) continue;
                        var at = g.rings[i];
                        float tw = c.name.Length * 9.5f + 8f;
                        var r = new Rect(at.x + 14f, at.y - 11f, tw, 22f);
                        if (r.xMax > s * 0.5f || r.yMin < -s * 0.5f || r.yMax > s * 0.5f || !Free(r)) continue;
                        Word(c.name.ToUpperInvariant(), new Vector2(at.x + 14f, at.y), 17, false, TextAnchor.MiddleLeft, tw);
                    }
                }
            }
            MenuKit.Label(ground, "N", 18, new Vector2(1f, 1f), new Vector2(-10f, -6f), TextAnchor.MiddleRight, Ink, 30f, height: 26f, bold: true)
                .rectTransform.pivot = new Vector2(1f, 1f);
            return n;
        }

        void Line(VertexHelper vh, Vector2 a, Vector2 b, float w, Color c)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-4f) return;
            var nrm = new Vector2(-d.y, d.x).normalized * (w * 0.5f);
            int i = vh.currentVertCount;
            vh.AddVert(a - nrm, c, Vector2.zero); vh.AddVert(a + nrm, c, Vector2.zero);
            vh.AddVert(b + nrm, c, Vector2.zero); vh.AddVert(b - nrm, c, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
        }

        void Box(VertexHelper vh, Vector2 c, float half, Color col) => Line(vh, c - new Vector2(half, 0f), c + new Vector2(half, 0f), half * 2f, col);

        void Ring(VertexHelper vh, Vector2 c, float r, float w, Color col, bool fill)
        {
            const int K = 20;
            for (int k = 0; k < K; k++)
            {
                float a0 = k * Mathf.PI * 2f / K, a1 = (k + 1) * Mathf.PI * 2f / K;
                var p0 = c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r;
                var p1 = c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r;
                if (fill) { int i = vh.currentVertCount; vh.AddVert(c, col, Vector2.zero); vh.AddVert(p0, col, Vector2.zero); vh.AddVert(p1, col, Vector2.zero); vh.AddTriangle(i, i + 1, i + 2); }
                else Line(vh, p0, p1, w, col);
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (route == null || route.Count < 2) return;
            float k = size / 400f;
            for (int i = 0; i + 1 < route.Count; i++) Line(vh, route[i], route[i + 1], 6f * k + 2f, Paper);   // a white halo over the streets
            for (int i = 0; i + 1 < route.Count; i++) Line(vh, route[i], route[i + 1], 3.2f * k + 1f, Ink);
            if (loop) Line(vh, route[route.Count - 1], route[0], 3.2f * k + 1f, Ink);
            foreach (var r in rings) { Ring(vh, r, 12f, 0f, Paper, true); Ring(vh, r, 12f, 2.5f, Ink, false); }
            Box(vh, start, 9f, Ink);
            if (!loop)
            {
                Box(vh, finish, 10f, Ink);
                for (int a = 0; a < 2; a++) for (int b = 0; b < 2; b++)
                    if ((a + b) % 2 == 0) Box(vh, finish + new Vector2((a - 0.5f) * 9f, (b - 0.5f) * 9f), 4.2f, Paper);
            }
        }
    }
}
