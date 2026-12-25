using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE CITY EDITION'S FRONT END — the Charlotte test page's whole menu.
    ///
    /// The owner, 2026-09-28: "Charlotte map and Charlotte tracks should be in
    /// their own version until being united." That version (see
    /// <see cref="Edition"/>) is the city and its races and nothing else — no
    /// house, no calendar, no money, no town, no mountains — so it cannot use
    /// MAIN's front end, which is a career from its first line. This is the
    /// small one in its place, in the same GT2 amber-on-charcoal chrome
    /// (MenuKit): FREE ROAM, the Charlotte races, a car picker over the whole
    /// catalog, the hour and the weather, and the same OPTIONS rows MAIN has
    /// (the settings menu, SettingsPanel over SettingsCatalog — one list).
    ///
    /// NOTHING HERE TOUCHES A CAREER. LifeSimManager.State creates one on
    /// first touch, and the city has none: a race or a drive hands the scene a
    /// factory-fresh loaner of the picked car, the result comes back HERE and
    /// is shown and dropped (LifeRules.ApplyRaceResult never runs), and the
    /// only things remembered are the picks, in PlayerPrefs — which the test
    /// page keeps in its own save database (/idbfs-city).
    ///
    /// Built by LifeHomeScreen.Start when the edition has no career, in the
    /// same LifeHome scene, so the CITY build ships no scene of its own for
    /// it. <see cref="Open"/> is the entry point (not Start) so the menu
    /// preview can build a page with no play mode, as it does MAIN's.
    /// </summary>
    public class CityFrontEnd : MonoBehaviour
    {
        /// <summary>A page to open on instead of FREE ROAM — the menu
        /// preview's way in, read once and cleared (LifeHomeScreen.PendingTab's
        /// contract).</summary>
        public static string PendingPage;
        /// <summary>For the preview's make page: which make to list.</summary>
        public static string PendingMake;

        // The picks, per viewer. PlayerPrefs, and on the test page that is its
        // own IndexedDB (see tools\build-and-publish.ps1 -PagesDir).
        const string PrefCar = "psx.city.car";
        const string PrefHour = "psx.city.hour";

        /// <summary>What the data on this page is, and whose. ODbL requires the
        /// OpenStreetMap line wherever the map is shown; the race HUD carries
        /// it in the drive, this carries it at the door. NOT written here: it
        /// is the CITY row of Resources/psx_credits_line.txt, which
        /// tools/city/credits.mjs makes from the Credits table of
        /// tools/city/SOURCES.md (the "short" column of every row CITY
        /// ships), so the door names the sources the city is actually built
        /// from - since R1 the USGS 3DEP ground, not the SRTM a hard-coded
        /// line here once claimed - and agrees with the CREDITS page and the
        /// LICENSES.txt beside the build. CITY's by name, not the editor's
        /// ALL: this page is only ever the CITY edition's door, and the menu
        /// preview builds it in an editor that is ALL.</summary>
        public static string Credits => CreditsPanel.Line(EditionKind.City);

        Canvas canvas;
        RectTransform bodyViewport;
        RectTransform body;
        string page = "drive";
        string carMake;
        /// <summary>The race the card is showing (catalog index).</summary>
        int eventVenue = -1;
        /// <summary>Where the car picker goes back to: the door, or the race
        /// card it was opened from.</summary>
        string carBack = "drive";
        Text statusText;
        float toastExpires;

        // The last result, shown on the result page and then dropped.
        string resultHead, resultSub;
        readonly List<string> resultLines = new List<string>();
        int resultVenue = -1;
        bool resultRoam;

        // ---- layout: the same column rules as LifeHomeScreen ----
        static float HeaderH => MenuKit.DesignHeight * 0.133f;
        static float BodyH => MenuKit.DesignHeight - HeaderH;
        static float ColL => -MenuKit.HalfWidth * 0.95f;
        static float ColR => MenuKit.HalfWidth * 0.95f;
        static float ColW => ColR - ColL;
        const float Gutter = 22f;
        static float HalfW => Mathf.Min(470f, (ColW - Gutter) * 0.5f);
        static float LeftX => -(HalfW * 2f + Gutter) * 0.5f;
        static float RightX => LeftX + HalfW + Gutter;

        // =================== entry ===================
        /// <summary>Build the front end. Banks nothing: a result waiting in
        /// the handoff is read into the result page and cleared.</summary>
        public void Open()
        {
            MenuKit.EnsureEventSystem();
            canvas = MenuKit.Canvas(transform, "CityCanvas", 10);
            screenWatch = new MenuKit.ScreenWatch();
            MenuKit.Panel(canvas.transform, "Backdrop", MenuKit.Bg);
            MenuKit.GridBackdrop(canvas.transform);
            MenuKit.Scanlines(canvas.transform);

            if (RaceHandoff.ResultReady) { TakeResult(); page = "result"; }
            // Whatever came back — a finish, a quit, a free-roam exit — the
            // request is spent. The CalendarDay the scenes read stays 0: the
            // city has no calendar, so it is the fall the scenes were baked as.
            RaceHandoff.ClearAll();
            if (!string.IsNullOrEmpty(PendingPage))
            {
                page = PendingPage;
                PendingPage = null;
                // "event:<id>" opens one race's card (the door tour and the
                // menu preview go straight to it).
                if (page.StartsWith("event:"))
                {
                    eventVenue = TrackCatalog.TryIndexOf(page.Substring(6), out int ev) ? ev : -1;
                    page = "event";
                }
            }
            if (!string.IsNullOrEmpty(PendingMake)) { carMake = PendingMake; PendingMake = null; }

            BuildChrome();
            Rebuild();
        }

        void BuildChrome()
        {
            var header = MenuKit.Stretch(canvas.transform, "Header",
                new Vector2(0f, 1f), new Vector2(1f, 1f), 0f, 0f, -HeaderH, 0f,
                new Color(0.03f, 0.03f, 0.07f, 1f));
            MenuKit.Label(header, "CHARLOTTE", MenuKit.Head, new Vector2(0f, 0.5f),
                new Vector2(30f, 18f), TextAnchor.MiddleLeft, MenuKit.Accent, 360f, bold: true);
            MenuKit.Label(header, "CHARLOTTE TEST  ·  THE CITY AND ITS RACES", MenuKit.Small,
                new Vector2(0f, 0.5f), new Vector2(30f, -22f), TextAnchor.MiddleLeft, MenuKit.Dim, 560f);
            MenuKit.Label(header, "CITY EDITION", MenuKit.Small, new Vector2(1f, 0.5f),
                new Vector2(-30f, 18f), TextAnchor.MiddleRight, MenuKit.Dim, 240f, bold: true);
            // The hard rule under the chrome, as the tab strip draws one.
            MenuKit.Stretch(header, "Rule", new Vector2(0f, 0f), new Vector2(1f, 0f),
                0f, 0f, 0f, 2f, MenuKit.Line);
        }

        void Rebuild()
        {
            // The showroom stage is only on a make's page (no camera rendering into nothing).
            if (viewer != null) { viewer.SetVisible(false); viewer.LeaveStudio(); }
            if (bodyViewport != null) Destroy(bodyViewport.gameObject);
            bodyViewport = MenuKit.Stretch(canvas.transform, "Body",
                new Vector2(0f, 0f), new Vector2(1f, 1f), 0f, 0f, 0f, -HeaderH);
            body = MenuKit.ScrollBody(bodyViewport);

            switch (page)
            {
                case "car": BuildCarPage(); break;
                case "carmake": BuildMakePage(); break;
                case "options": BuildOptions(); break;
                case "conditions": BuildConditions(); break;
                case "result": BuildResult(); break;
                case "event": BuildEvent(); break;
                default: page = "drive"; BuildDrive(); break;
            }

            MenuKit.FitScrollContent(body, BodyH);
            WireNavigation();
        }

        void Go(string to)
        {
            page = to;
            Rebuild();
        }

        // =================== the door: FREE ROAM, the races, the car ===================
        void BuildDrive()
        {
            float lx = LeftX, rx = RightX, w = HalfW;

            // ---- left: where ----
            float y = -14f;
            Section(ref y, lx, w, "FREE ROAM");
            bool roamHere = TrackCatalog.TryIndexOfShipped("Charlotte", out int roam);
            // Plain ASCII and the middle dot only in anything the player
            // reads: the player's built-in font (LegacyRuntime) has no em dash
            // or ellipsis, and a WebGL build simply drops them - "FREE ROAM
            // CHARLOTTE" with a hole in it. The editor's font falls back to
            // the OS and hides this, so the menu preview cannot see it.
            Named(MenuKit.Button(body, "FREE ROAM  ·  CHARLOTTE", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(lx, w), y), new Vector2(w, 56f),
                roamHere ? (UnityEngine.Events.UnityAction)(() => StartFreeRoam()) : null, 22), "roam");
            y -= 62f;
            MenuKit.Para(body, "The whole city at 1:1, uptown out to the 485 belt. Nothing is scored.",
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(lx, y), out float ph,
                TextAnchor.UpperLeft, MenuKit.Dim, w);
            y -= ph + 14f;

            Section(ref y, lx, w, "CITY RACES  ·  SEVEN RIVALS");
            int shown = 0;
            for (int i = 0; i < TrackCatalog.Count; i++)
            {
                var t = TrackCatalog.At(i);
                if (!t.IsCityRace || t.IsDeckRun || !TrackCatalog.Offered(i)) continue;
                RaceRow(ref y, lx, w, i, t);
                shown++;
            }
            if (shown == 0)
            {
                MenuKit.Para(body, "No city races in this build.", MenuKit.Tiny, new Vector2(0.5f, 1f),
                    new Vector2(lx, y), out float nh, TextAnchor.UpperLeft, MenuKit.Dim, w);
                y -= nh;
            }

            // The parking decks: each one a race against three rivals or a
            // run alone against the clock, its best on the button.
            bool deckHead = false;
            for (int i = 0; i < TrackCatalog.Count; i++)
            {
                var t = TrackCatalog.At(i);
                if (!t.IsDeckRun || t.deckLeg != 0 || !TrackCatalog.Offered(i)) continue;
                if (!deckHead) { y -= 8f; Section(ref y, lx, w, "DECK RUNS  ·  RACE OR TIME TRIAL"); deckHead = true; }
                // per deck: UP, DOWN, then the whole run (UP & DOWN); each
                // opens its card, where RACE and TIME TRIAL are
                foreach (int leg in DeckLegOrder)
                    for (int j = 0; j < TrackCatalog.Count; j++)
                    {
                        var u = TrackCatalog.At(j);
                        if (u.IsDeckRun && u.deckWay == t.deckWay && u.deckLeg == leg && TrackCatalog.Offered(j))
                            RaceRow(ref y, lx, w, j, u);
                    }
            }

            // ---- right: in what, and when ----
            float ry = -14f;
            Section(ref ry, rx, w, "YOUR CAR");
            var spec = Car();
            var carBtn = Named(MenuKit.Button(body, " ", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(rx, w), ry), new Vector2(w, 56f),
                () => { carMake = null; carBack = "drive"; Go("car"); }, 20), "car");
            var carName = carBtn.GetComponentInChildren<Text>();
            carName.text = spec != null ? spec.name.ToUpperInvariant() : "PICK A CAR";
            carName.fontSize = 22;
            MenuKit.FitOneLine(carName, w - 24f);
            ry -= 62f;
            var stats = MenuKit.Label(body, spec != null ? CarLine(spec) : "no catalog",
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(rx, ry), TextAnchor.MiddleLeft,
                MenuKit.Dim, w, height: 26f);
            MenuKit.FitOneLine(stats, w);
            ry -= 36f;

            Section(ref ry, rx, w, "WHEN");
            Named(MenuKit.Button(body, "HOUR:  " + TimeOfDay.Label(Hour), new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(rx, w), ry), new Vector2(w, 48f),
                () => { SetHour((Hour + 1) % TimeOfDay.Count); Rebuild(); }, 20), "hour");
            ry -= 54f;
            ConditionsDoor(ref ry, rx, w);
            Named(MenuKit.Button(body, "OPTIONS", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(rx, w), ry), new Vector2(w, 48f),
                () => Go("options"), 20), "options");
            ry -= 60f;
            MenuKit.Para(body, Credits, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(rx, ry),
                out float ch, TextAnchor.UpperLeft, MenuKit.Dim, w);
        }

        /// <summary>One race: its name on the left of the button and how far
        /// it is on the right, so four of them fit a phone with no scroll.
        /// Pressing it opens the race's CARD - the view from above and START -
        /// rather than starting it (owner, 2026-10-19: "When selecting races,
        /// I want it to show a view from above").</summary>
        void RaceRow(ref float y, float x, float w, int index, TrackCatalog.TrackDef t)
        {
            int captured = index;
            var b = Named(MenuKit.Button(body, " ", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(x, w), y), new Vector2(w, 50f),
                () => OpenEvent(captured), 20), "open_" + t.id);
            var caption = b.GetComponentInChildren<Text>();
            caption.text = "";
            string km = SpeedUnits.Distance(t.RaceMeters).ToUpperInvariant() +
                        (t.laps > 1 ? "  ·  " + t.laps + " LAPS" : "");
            var num = MenuKit.Label(b.transform, km, 20, new Vector2(1f, 0.5f), new Vector2(-12f, 0f),
                TextAnchor.MiddleRight, MenuKit.Dim, 200f, height: 30f);
            // The numbers take what they need; the name gets the rest, cut
            // at a word if it has to be (no text may clip).
            float numW = Mathf.Ceil(num.preferredWidth) + 4f;
            num.rectTransform.sizeDelta = new Vector2(numW, 30f);
            float nameW = w - numW - 40f;
            var name = MenuKit.Label(b.transform, t.name, 20, new Vector2(0f, 0.5f), new Vector2(12f, 0f),
                TextAnchor.MiddleLeft, Color.white, nameW, height: 30f, bold: true);
            MenuKit.FitOneLine(name, nameW);
            y -= 56f;
        }

        static readonly int[] DeckLegOrder = { PSXRacing.City.DeckRun.Up, PSXRacing.City.DeckRun.Down, PSXRacing.City.DeckRun.Full };

        void OpenEvent(int venue)
        {
            eventVenue = venue;
            Go("event");
        }

        // =================== the conditions ===================
        /// <summary>The five layers of the weather, as this front end remembers them.</summary>
        static readonly ConditionsPage.Kept conditions = new ConditionsPage.Kept("psx.city");
        /// <summary>The page the conditions were opened from.</summary>
        string condBack = "drive";

        void ConditionsDoor(ref float y, float x, float w)
        {
            var b = Named(MenuKit.Button(body, "CONDITIONS:  " + conditions.Line("Charlotte", Hour), new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(x, w), y), new Vector2(w, 48f), () => { condBack = page; Go("conditions"); }, 20), "weather");
            ConditionsPage.Door(b, w - 20f, conditions, "Charlotte", Hour);
            y -= 54f;
        }

        void BuildConditions()
        {
            float y = -14f;
            PageHeader(ref y, "CONDITIONS", () => { focusAfter = "Btn_weather"; Go(condBack); });
            if (string.IsNullOrEmpty(focusAfter)) focusAfter = "Btn_cond_season";
            ConditionsPage.Build(body, ColL, ColW, y, BodyH + y - MenuKit.ScrollPad,
                conditions.HostFor("Charlotte", Hour, () => { focusAfter = MenuNav.Selected(body)?.name; Rebuild(); }));
        }

        // =================== the race card ===================
        /// <summary>
        /// ONE RACE, FROM ABOVE (owner, 2026-10-19, with NFS 2015's event card
        /// as the reference: the map, then what kind of event, its name, what
        /// it is). Left: the route over the streets round it (RouteMap). Right:
        /// the kind and the facts, START, DRIVE TO THE START (free roam, put
        /// down just short of this race's line, where the gate starts it), the
        /// hour, the weather, the car, and the race's own words.
        /// </summary>
        void BuildEvent()
        {
            if (!TrackCatalog.Offered(eventVenue)) { page = "drive"; BuildDrive(); return; }
            var t = TrackCatalog.At(eventVenue);
            int venue = eventVenue;
            float y = -14f;
            PageHeader(ref y, t.name, () => Go("drive"));
            float lx = LeftX, rx = RightX, w = HalfW;

            // ---- left: the view from above, as big as the column allows ----
            const float LegendH = 30f;
            float mapSize = Mathf.Clamp(BodyH + y - LegendH - MenuKit.ScrollPad - 4f, 220f, w);
            float mx = lx + (w - mapSize) * 0.5f;
            RouteMap.Build(body, t, new Vector2(0.5f, 1f), new Vector2(mx, y), mapSize);
            var legend = MenuKit.Label(body, RouteMap.LegendFor(t), MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(lx + w * 0.5f, y - mapSize - 2f), TextAnchor.MiddleCenter, MenuKit.Dim, w, height: 26f);
            MenuKit.FitOneLine(legend, w);

            // ---- right: the card ----
            float ry = y;
            Section(ref ry, rx, w, RouteGeo.KindOf(t) + (t.IsDeckRun ? "  ·  RACE OR TIME TRIAL" : "  ·  SEVEN RIVALS"));
            var facts = MenuKit.Label(body, EventFacts(t), MenuKit.Small, new Vector2(0.5f, 1f), new Vector2(rx, ry),
                TextAnchor.MiddleLeft, Color.white, w, height: 28f, bold: true);
            MenuKit.FitOneLine(facts, w);
            ry -= 36f;

            if (t.IsDeckRun)
            {
                float half = (w - 8f) * 0.5f;
                Named(MenuKit.Button(body, "RACE  ·  3 RIVALS", new Vector2(0.5f, 1f),
                    new Vector2(rx + half * 0.5f, ry), new Vector2(half, 56f),
                    () => StartRace(venue), 20, RaceBg), "race_" + t.id);
                float best = PSXRacing.City.DeckRun.Best(t.deckWay, t.deckLeg);
                var trial = Named(MenuKit.Button(body, best > 0f ? "TRIAL  ·  BEST " + PSXRacing.City.DeckRun.Clock(best) : "TIME TRIAL",
                    new Vector2(0.5f, 1f), new Vector2(rx + half * 1.5f + 8f, ry), new Vector2(half, 56f),
                    () => StartRace(venue, true), 20), "trial_" + t.id);
                MenuKit.FitOneLine(trial.GetComponentInChildren<Text>(), half - 12f);
                ry -= 62f;
            }
            else
            {
                Named(MenuKit.Button(body, "START RACE  >>", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(rx, w), ry), new Vector2(w, 56f),
                    () => StartRace(venue), 22, RaceBg), "race_" + t.id);
                ry -= 62f;
            }
            // The other way in: drive there. A deck's line is inside the deck,
            // so a deck has no gate on the street (yet).
            bool gate = !t.IsDeckRun && RouteGeo.StartPose(t, out _, out _);
            if (gate)
            {
                Named(MenuKit.Button(body, "DRIVE TO THE START", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(rx, w), ry), new Vector2(w, 48f),
                    () => StartFreeRoam(venue), 20), "drive_" + t.id);
                ry -= 54f;
            }
            Named(MenuKit.Button(body, "HOUR:  " + TimeOfDay.Label(Hour), new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(rx, w), ry), new Vector2(w, 48f),
                () => { SetHour((Hour + 1) % TimeOfDay.Count); Rebuild(); }, 20), "hour");
            ry -= 54f;
            ConditionsDoor(ref ry, rx, w);
            var spec = Car();
            var carBtn = Named(MenuKit.Button(body, "CAR:  " + (spec != null ? spec.name.ToUpperInvariant() : "PICK A CAR"),
                new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(rx, w), ry), new Vector2(w, 48f),
                () => { carMake = null; carBack = "event"; Go("car"); }, 20), "car");
            MenuKit.FitOneLine(carBtn.GetComponentInChildren<Text>(), w - 20f);
            ry -= 58f;
            if (!string.IsNullOrEmpty(t.blurb))
                MenuKit.Para(body, SpeedUnits.Prose(t.blurb), MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(rx, ry),
                    out float bh, TextAnchor.UpperLeft, MenuKit.Dim, w);
        }

        /// <summary>The numbers line under the kind: how far, how many laps
        /// or where it ends, and a deck's best.</summary>
        static string EventFacts(TrackCatalog.TrackDef t)
        {
            string km = SpeedUnits.Distance(t.RaceMeters).ToUpperInvariant();
            if (t.IsDeckRun)
            {
                float best = PSXRacing.City.DeckRun.Best(t.deckWay, t.deckLeg);
                return km + (best > 0f ? "  ·  BEST " + PSXRacing.City.DeckRun.Clock(best) : "  ·  NO BEST YET");
            }
            return km + "  ·  " + (t.loop && !t.IsSprintVariant ? t.laps + (t.laps == 1 ? " LAP" : " LAPS") : "POINT TO POINT") + CheckpointFile.CardFacts(t);
        }

        /// <summary>The gold of a button that starts a race, as MAIN's START
        /// wears it.</summary>
        static readonly Color RaceBg = new Color(0.62f, 0.48f, 0.12f, 1f);

        void Section(ref float y, float x, float w, string text)
        {
            var l = MenuKit.Label(body, text, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(x, y),
                TextAnchor.MiddleLeft, MenuKit.Accent, w, height: 26f, bold: true);
            MenuKit.FitOneLine(l, w);
            y -= 32f;
        }

        static string CarLine(CarSpec c) =>
            CarSpec.ToHp(c.hp) + " HP  ·  " + Upgrades.WeightText(c.kg).ToUpperInvariant() + "  ·  " + c.drv +
            " · " + DriveSide.Label(c.id) +
            (c.modelYear > 0 ? "  ·  " + c.modelYear : "");

        // =================== the car picker ===================
        /// <summary>The catalog as an index of makes — 317 rows is a list
        /// nobody scrolls with a thumbstick; four dozen makes is a page. The
        /// same index the debug bench's CAR page uses (DebugCarOps.Makes).</summary>
        void BuildCarPage()
        {
            float y = -14f;
            PageHeader(ref y, "PICK A CAR", () => Go(carBack));
            var spec = Car();
            var now = MenuKit.Label(body, "DRIVING  " + (spec != null ? spec.name.ToUpperInvariant() : "-"),
                MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft,
                MenuKit.Dim, ColW, height: 26f);
            MenuKit.FitOneLine(now, ColW);
            y -= 34f;

            var makes = DebugCarOps.Makes();
            int cols = Mathf.Clamp(Mathf.FloorToInt((ColW + 10f) / 250f), 2, 6);
            const float Gap = 10f, CellH = 46f;
            float cellW = (ColW - Gap * (cols - 1)) / cols;
            string mine = spec != null ? DebugCarOps.MakeOf(spec) : null;
            for (int i = 0; i < makes.Count; i++)
            {
                string make = makes[i].Key;
                int col = i % cols;
                if (i > 0 && col == 0) y -= CellH + Gap;
                var b = Named(MenuKit.Button(body, make + "  (" + makes[i].Value + ")", new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColL + col * (cellW + Gap), cellW), y),
                    new Vector2(cellW, CellH), () => { carMake = make; Go("carmake"); }, 20), "make_" + make);
                MenuKit.FitOneLine(b.GetComponentInChildren<Text>(), cellW - 16f);
                if (make == mine) MenuKit.MarkTab(b, true);
            }
            y -= CellH + 20f;
        }

        CarViewer viewer;
        CarViewer Viewer => viewer != null ? viewer : viewer = gameObject.AddComponent<CarViewer>();
        int cityShow;
        string cityShowMake, focusAfter;

        /// <summary>The make's cars on the showroom stage, one at a time;
        /// DRIVE THIS ONE picks it as a tap on its row does.</summary>
        void CityHero(List<CarSpec> models, string mine, ref float y)
        {
            if (cityShowMake != carMake)
            {
                cityShowMake = carMake;
                cityShow = Mathf.Max(0, models.FindIndex(c => c.id == mine));
            }
            int n = models.Count;
            cityShow = (cityShow % n + n) % n;
            var spec = models[cityShow];
            Viewer.Show(spec);
            var def = Viewer.Shown;
            if (def == null) return;
            var card = Showroom.From(spec, spec.name, def, Paint.FactorySkin(spec, def));
            bool driving = spec.id == mine;
            card.tag = driving ? "YOUR CAR" : null;
            card.tagColor = MenuKit.Good;
            card.priceLabel = "NEW PRICE";
            card.price = spec.price > 0 ? MenuKit.Money(spec.price) : null;
            card.note = DriveSide.Label(spec.id);
            var captured = spec;
            card.actions.Add(new Showroom.Action(driving ? "DRIVING THIS ONE" : "DRIVE THIS ONE",
                () => { SetCar(captured.id); Go(carBack); Toast(captured.name.ToUpperInvariant()); },
                new Color(0.62f, 0.48f, 0.12f, 1f)));
            // The name, the stage and the band all on the first screen.
            float h = Showroom.Build(body, Viewer, card, ColL, ColW, y,
                BodyH + y - 4f, cityShow, n, d =>
                {
                    cityShow = (cityShow + d + n) % n;
                    focusAfter = d > 0 ? "Btn_>" : "Btn_<";
                    if (viewer != null) viewer.ResetStudioAngle();
                    Rebuild();
                });
            y -= h + 12f;
        }

        /// <summary>One make's cars. Tap one and it is the car.</summary>
        void BuildMakePage()
        {
            if (string.IsNullOrEmpty(carMake)) { page = "car"; BuildCarPage(); return; }
            float y = -14f;
            var models = DebugCarOps.ModelsOf(carMake);
            PageHeader(ref y, carMake + "  ·  " + models.Count + (models.Count == 1 ? " CAR" : " CARS"),
                () => Go("car"));
            string mine = PlayerPrefs.GetString(PrefCar, "");
            // THE SHOWROOM (2026-11-15): the make's cars one at a time on the
            // stage, LEFT / RIGHT through them; the list stays under it.
            if (Showroom.On && models.Count > 0) CityHero(models, mine, ref y);
            float rowW = Mathf.Min(ColW, 900f);
            float x = -rowW * 0.5f;
            foreach (var c in models)
            {
                var captured = c;
                var b = Named(MenuKit.Button(body, " ", new Vector2(0.5f, 1f),
                    new Vector2(0f, y), new Vector2(rowW, 48f),
                    () => { SetCar(captured.id); Go(carBack); Toast(captured.name.ToUpperInvariant()); },
                    20), "model_" + c.id);
                b.GetComponentInChildren<Text>().text = "";
                string nums = CarSpec.ToHp(c.hp) + " HP  ·  " + c.drv + " · " + DriveSide.Label(c.id);
                var num = MenuKit.Label(b.transform, nums, 20, new Vector2(1f, 0.5f), new Vector2(-12f, 0f),
                    TextAnchor.MiddleRight, MenuKit.Dim, 200f, height: 30f);
                float numW = Mathf.Ceil(num.preferredWidth) + 4f;
                num.rectTransform.sizeDelta = new Vector2(numW, 30f);
                float nameW = rowW - numW - 40f;
                var name = MenuKit.Label(b.transform, c.name.ToUpperInvariant(), 20, new Vector2(0f, 0.5f),
                    new Vector2(12f, 0f), TextAnchor.MiddleLeft, Color.white, nameW,
                    height: 30f, bold: true);
                MenuKit.FitOneLine(name, nameW);
                if (c.id == mine) MenuKit.MarkTab(b, true);
                y -= 54f;
            }
        }

        // =================== options ===================
        void BuildOptions()
        {
            float y = -14f;
            PageHeader(ref y, "OPTIONS", () => Go("drive"));
            float w = Mathf.Min(ColW, 460f);
            // One door to the settings menu: the same one the pause menu opens.
            Named(MenuKit.Button(body, "GAME SETTINGS", new Vector2(0.5f, 1f), new Vector2(0f, y),
                new Vector2(w, 52f), () => OpenSettings((SettingsTab)0), MenuKit.Small), "options");
            y -= 66f;
            // This edition has no career to keep a debug flag in, so it has a
            // switch of its own (2026-10-02): the pause menu then carries the
            // DEBUG BENCH's WORLD (hour, weather, date) and MAP (jump anywhere).
            Named(MenuKit.Button(body, "DEBUG MODE:  " + (DebugCarOps.CityDebug ? "ON" : "OFF"), new Vector2(0.5f, 1f),
                new Vector2(0f, y), new Vector2(w, 48f), () => { DebugCarOps.CityDebug = !DebugCarOps.CityDebug; Rebuild(); }, 18),
                "opt_debug");
            y -= 46f;
            MenuKit.Para(body, "In a drive, the SETTINGS page then has the DEBUG BENCH - hour, weather, date, and a map to jump anywhere in the city.",
                MenuKit.MinLabelSize, new Vector2(0.5f, 1f), new Vector2(ColL, y), out float dh,
                TextAnchor.UpperLeft, MenuKit.Dim, ColW);
            y -= dh + 10f;
        }

        // The settings menu (2026-10-04): its own page over this one.
        SettingsPanel settings;

        void OpenSettings(SettingsTab at)
        {
            if (settings == null)
            {
                settings = gameObject.AddComponent<SettingsPanel>();
                settings.onClosed = () =>
                {
                    if (this == null || body == null) return;
                    var b = body.Find("Btn_options");
                    if (b != null) MenuNav.Select(b.GetComponent<Selectable>());
                };
            }
            settings.Open(at);
        }

        // =================== the result ===================
        /// <summary>
        /// Read what the scene handed back — a finish, or a free-roam exit —
        /// into lines for the result page. Nothing is banked: there is no
        /// career to bank it into. A race QUIT from the pause menu carries no
        /// result (PauseMenu clears it) and lands on the door instead.
        /// </summary>
        void TakeResult()
        {
            resultLines.Clear();
            resultRoam = RaceHandoff.FreeRoam;
            resultVenue = RaceHandoff.TrackIndex;
            if (resultRoam)
            {
                resultHead = "FREE ROAM";
                resultSub = "CHARLOTTE";
                resultLines.Add(SpeedUnits.Distance(RaceHandoff.MetersDriven).ToUpperInvariant() + " DRIVEN  ·  " +
                                Clock(RaceHandoff.RaceTimeSeconds));
                if (RaceHandoff.DriftSeconds > 0.5f)
                    resultLines.Add(RaceHandoff.DriftSeconds.ToString("0.0") + " S SIDEWAYS");
            }
            else
            {
                var t = resultVenue >= 0 && resultVenue < TrackCatalog.Count ? TrackCatalog.At(resultVenue) : null;
                resultSub = t != null ? t.name : "THE RACE";
                int pos = RaceHandoff.FinishPos, field = RaceHandoff.FieldSize;
                resultHead = pos > 0 ? "P" + pos + (field > 0 ? " OF " + field : "") : "FINISHED";
                resultLines.Add("TIME  " + Clock(RaceHandoff.RaceTimeSeconds));
                if (RaceHandoff.BestLapSeconds > 0f && t != null && t.loop && t.laps > 1)
                    resultLines.Add("BEST LAP  " + Clock(RaceHandoff.BestLapSeconds));
            }
            if (RaceHandoff.HardHits > 0)
                resultLines.Add(RaceHandoff.HardHits + (RaceHandoff.HardHits == 1 ? " HARD HIT" : " HARD HITS"));
        }

        void BuildResult()
        {
            if (string.IsNullOrEmpty(resultHead)) { page = "drive"; BuildDrive(); return; }
            float y = -14f;
            PageHeader(ref y, "RESULT", () => Go("drive"));
            float w = Mathf.Min(ColW, 640f);
            float x = -w * 0.5f;
            var sub = MenuKit.Label(body, resultSub, MenuKit.Small, new Vector2(0.5f, 1f), new Vector2(x, y),
                TextAnchor.MiddleLeft, MenuKit.Dim, w, height: 30f, bold: true);
            MenuKit.FitOneLine(sub, w);
            y -= 36f;
            MenuKit.Label(body, resultHead, MenuKit.Title, new Vector2(0.5f, 1f), new Vector2(x, y),
                TextAnchor.MiddleLeft, MenuKit.Accent, w, height: 52f, bold: true);
            y -= 60f;
            foreach (var line in resultLines)
            {
                var l = MenuKit.Label(body, line, MenuKit.Body, new Vector2(0.5f, 1f), new Vector2(x, y),
                    TextAnchor.MiddleLeft, Color.white, w, height: 34f);
                MenuKit.FitOneLine(l, w);
                y -= 38f;
            }
            y -= 12f;
            int venue = resultVenue;
            bool again = resultRoam ? TrackCatalog.TryIndexOfShipped("Charlotte", out _)
                                    : TrackCatalog.Offered(venue);
            Named(MenuKit.Button(body, resultRoam ? "DRIVE AGAIN" : "RACE AGAIN", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(x, 300f), y), new Vector2(300f, 52f),
                again ? (UnityEngine.Events.UnityAction)(() =>
                {
                    if (resultRoam) StartFreeRoam(); else StartRace(venue);
                }) : null, 22), "again");
            Named(MenuKit.Button(body, "BACK TO CHARLOTTE", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(x + 320f, Mathf.Max(200f, w - 320f)), y),
                new Vector2(Mathf.Max(200f, w - 320f), 52f), () => Go("drive"), 20), "back");
        }

        static string Clock(float seconds)
        {
            if (seconds <= 0f) return "0:00.00";
            int m = Mathf.FloorToInt(seconds / 60f);
            float s = seconds - m * 60f;
            return m + ":" + s.ToString("00.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        // =================== launching ===================
        /// <param name="atVenue">A race whose start line the drive begins
        /// just short of (DRIVE TO THE START), or -1 for the usual spawn.</param>
        void StartFreeRoam(int atVenue = -1)
        {
            if (!FillFreeRoam(CarId(), Hour, conditions.Picks, conditions.Day, out int scene))
            {
                Toast("CHARLOTTE IS NOT IN THIS BUILD");
                return;
            }
            RaceHandoff.RoamAtVenue = atVenue;
            if (!TrackCatalog.TryLoadScene(scene, "Charlotte")) Toast("CHARLOTTE IS NOT IN THIS BUILD");
        }

        void StartRace(int venue, bool trial = false)
        {
            if (!FillRace(venue, CarId(), Hour, conditions.Picks, conditions.Day, out int scene))
            {
                Toast("THAT RACE IS NOT IN THIS BUILD");
                return;
            }
            // A TIME TRIAL is the same run with the field retired (Solo).
            if (trial) RaceHandoff.Solo = true;
            if (!TrackCatalog.TryLoadScene(scene, TrackCatalog.At(venue).id))
                Toast("THAT RACE IS NOT IN THIS BUILD");
        }

        /// <summary>
        /// The request for a drive round the city, written into the handoff,
        /// with nothing loaded. PUBLIC because the city play check launches
        /// through it under the CITY edition, so the test drives the front
        /// end's own request rather than a copy of it.
        /// </summary>
        public static bool FillFreeRoam(string specId, int hour, int weather, out int scene) =>
            FillFreeRoam(specId, hour, WordOf(weather), 0, out scene);

        /// <summary>The choices a one-word weather means (a tool's request); -1 = all on AUTO.</summary>
        static WeatherPicks WordOf(int weather) => weather < 0 ? default : WeatherLayers.FromWord(Mathf.Clamp(weather, 0, 3));

        public static bool FillFreeRoam(string specId, int hour, in WeatherPicks picks, int climateDay, out int scene)
        {
            scene = -1;
            if (!TrackCatalog.TryIndexOfShipped("Charlotte", out int roam)) return false;
            scene = TrackCatalog.SceneIndex(roam);
            if (!TrackCatalog.SceneShipped(scene)) return false;
            FillCar(specId, hour, picks, climateDay);
            RaceHandoff.FreeRoam = true;
            RaceHandoff.TrackIndex = roam;
            return true;
        }

        /// <summary>The request for one of the city races, with a field
        /// drawn around the picked car. Nothing loaded; see
        /// <see cref="FillFreeRoam"/>.</summary>
        public static bool FillRace(int venue, string specId, int hour, int weather, out int scene) =>
            FillRace(venue, specId, hour, WordOf(weather), 0, out scene);

        public static bool FillRace(int venue, string specId, int hour, in WeatherPicks picks, int climateDay, out int scene)
        {
            scene = -1;
            if (!TrackCatalog.Offered(venue)) return false;
            scene = TrackCatalog.SceneIndex(venue);
            if (!TrackCatalog.SceneShipped(scene)) return false;
            FillCar(specId, hour, picks, climateDay);
            RaceHandoff.TrackIndex = venue;
            var spec = CarCatalog.Get(specId);
            // The career's draw, around this car at its sticker price and a
            // middle street tier. False leaves the scene's own field standing:
            // a worse race, never a broken one.
            LifeRules.FillOpponentFieldFor(spec, spec != null ? spec.price : 15000, 1);
            return true;
        }

        /// <summary>A LOANER: the catalog car, factory fresh, full tank, no
        /// parts and no faults — which is exactly what ClearAll leaves every
        /// car field at. FromLifeSim so the scene applies the car and a finish
        /// comes back to this scene; nothing on the far side asks for a career
        /// (Edition.HasCareer guards the fuel truck, the bench and the engine).</summary>
        static void FillCar(string specId, int hour, in WeatherPicks picks, int climateDay)
        {
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.CarId = "";
            RaceHandoff.CarSpecId = specId ?? "";
            RaceHandoff.StartFuelPct = 100f;
            RaceHandoff.TimeOfDayIndex = Mathf.Clamp(hour, 0, TimeOfDay.Count - 1);
            RaceHandoff.Picks = picks; RaceHandoff.ClimateDay = climateDay;
            RaceHandoff.CalendarDay = 0;
        }

        // =================== the picks ===================
        /// <summary>The picked car's catalog id, or the default one.</summary>
        public static string CarId()
        {
            string id = PlayerPrefs.GetString(PrefCar, "");
            if (!string.IsNullOrEmpty(id) && CarCatalog.Get(id) != null) return id;
            return DefaultCarId();
        }

        static CarSpec Car() => CarCatalog.Get(CarId());

        static void SetCar(string id)
        {
            PlayerPrefs.SetString(PrefCar, id ?? "");
            PlayerPrefs.Save();
        }

        /// <summary>A street car for a street city: the first Silvia, else the
        /// first 240SX, else the first car in the catalog.</summary>
        public static string DefaultCarId()
        {
            if (!CarCatalog.Ready) return "";
            foreach (var want in new[] { "SILVIA", "240SX", "SKYLINE" })
                foreach (var c in CarCatalog.All)
                    if (c.name != null && c.name.ToUpperInvariant().Contains(want)) return c.id;
            return CarCatalog.All[0].id;
        }

        static int Hour => Mathf.Clamp(PlayerPrefs.GetInt(PrefHour, TimeOfDay.Sunset), 0, TimeOfDay.Count - 1);
        static void SetHour(int h) { PlayerPrefs.SetInt(PrefHour, h); PlayerPrefs.Save(); }

        // =================== chrome bits ===================
        void PageHeader(ref float y, string title, UnityEngine.Events.UnityAction back)
        {
            var t = MenuKit.Label(body, title, MenuKit.Head, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                TextAnchor.MiddleLeft, MenuKit.Accent, ColW - 170f, height: 40f, bold: true);
            MenuKit.FitOneLine(t, ColW - 170f);
            Named(MenuKit.Button(body, "<  BACK", new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColRight(ColR, 140f), y - 1f), new Vector2(140f, 38f), back, 16), "back_hdr");
            y -= 52f;
        }

        static Button Named(Button b, string name)
        {
            if (b != null) b.gameObject.name = "Btn_" + name;
            return b;
        }

        void WireNavigation()
        {
            // No tab strip here: the page is the whole menu. Creation order
            // first (live on the frame it appears), the geometric graph a
            // frame later, as every MenuKit page does (see MenuNav).
            var rows = MenuNav.Collect(body);
            MenuNav.Column(rows);
            var none = new List<Selectable>();
            Selectable first = rows.Count > 0 ? rows[0] : null;
            // A browse rebuilt the page: the cursor stays on the arrow it used.
            if (!string.IsNullOrEmpty(focusAfter))
            {
                foreach (var r in rows) if (r != null && r.gameObject.name == focusAfter) { first = r; break; }
                focusAfter = null;
            }
            MenuNav.Select(first);
            var watch = MenuNav.Watch(gameObject, first);
            MenuNav.Defer(watch, none, rows, null);
            // The showroom's arrows: DOWN to its band's buttons (beside the stage too).
            Showroom.AfterGrid(watch, body);
        }

        void Toast(string msg)
        {
            if (statusText != null) Destroy(statusText.transform.parent.gameObject);
            var box = MenuKit.Rect(canvas.transform, "Toast",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 24f), new Vector2(780f, 52f), new Color(0f, 0f, 0f, 0.78f));
            statusText = MenuKit.Label(box, msg, 18, new Vector2(0.5f, 0.5f),
                Vector2.zero, TextAnchor.MiddleCenter, MenuKit.Accent, 760f, bold: true);
            statusText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            MenuKit.FitOneLine(statusText, 750f);
            toastExpires = Time.unscaledTime + 4f;
        }

        // =================== the screen changing size ===================
        // The same fix as LifeHomeScreen.TickScreenWatch: the WebGL canvas
        // settles its size after the first frame, and this page's columns
        // are fractions of the width it had when they were built.
        MenuKit.ScreenWatch screenWatch;

        internal bool TickScreenWatch()
        {
            if (screenWatch == null || canvas == null || !screenWatch.Settled()) return false;
            MenuKit.Rescale(canvas);
            KillNow(canvas.transform.Find("Header"));
            KillNow(bodyViewport);
            bodyViewport = null;
            BuildChrome();
            Rebuild();
            canvas.transform.Find("Toast")?.SetAsLastSibling();
            return true;
        }

        static void KillNow(Component c)
        {
            if (c == null) return;
            if (Application.isPlaying) { c.gameObject.SetActive(false); Destroy(c.gameObject); }
            else DestroyImmediate(c.gameObject);
        }

        void Update()
        {
            TickScreenWatch();
            // The settings menu owns the keys while it is up, and for the
            // frame it closed on (B / Escape would also walk this page back).
            if (settings != null && (settings.IsOpen || settings.ClosedFrame == Time.frameCount)) return;
            // The showroom turns on the right stick and , . as the career's does.
            if (viewer != null && viewer.Visible && viewer.Studio)
            {
                float turn = CarViewer.TurnInput();
                if (turn != 0f) viewer.Nudge(-turn * 200f * Time.unscaledDeltaTime);
            }
            if (statusText != null && Time.unscaledTime >= toastExpires)
            {
                Destroy(statusText.transform.parent.gameObject);
                statusText = null;
            }
            var pad = UnityEngine.InputSystem.Gamepad.current;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            bool cancel = (pad != null && pad.buttonEast.wasPressedThisFrame) ||
                          (kb != null && kb.escapeKey.wasPressedThisFrame);
            if (!cancel) return;
            // B / Escape walks back towards the door, as MAIN's does.
            if (page == "carmake") Go("car");
            else if (page == "car") Go(carBack);
            else if (page == "conditions") { focusAfter = "Btn_weather"; Go(condBack); }
            else if (page != "drive") Go("drive");
        }
    }
}
