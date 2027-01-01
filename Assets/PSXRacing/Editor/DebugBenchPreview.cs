using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Photographs the debug bench — both pages, and the pause menu that opens
    /// it — at the three aspects the menus are played at, without play mode.
    ///
    /// Same reason <see cref="LifeHomePreview"/> exists: the page is built
    /// entirely at runtime, so nothing about it is visible in the scene view
    /// and a compile proves nothing about whether forty two-line switches fit
    /// a cell, or whether the button beside RESUME is on the canvas at 4:3.
    /// And the same two rules for a preview that does not lie: tell MenuKit
    /// what device it is imitating BEFORE anything is built, and pin every
    /// canvas's scale factor by hand, because Screen still reports the
    /// batchmode window.
    ///
    /// It also walks the pad graph — the geometric one the player actually
    /// uses — and fails loudly on a control nothing points at, which is the
    /// one thing about a page like this a picture can never show.
    /// </summary>
    public static partial class DebugBenchPreview
    {
        static readonly (string name, int w, int h)[] Sizes =
        {
            ("phone_wide", 1998, 891),
            ("landscape_16x9", 1280, 720),
            ("tablet_4x3", 1024, 768),
        };

        [MenuItem("PSX Racing/Preview Debug Bench")]
        public static void Capture()
        {
            string outDir = Path.Combine(
                Directory.GetParent(Application.dataPath).FullName, "Screenshots");
            Directory.CreateDirectory(outDir);

            // A debug career with a real catalog car in it: an NA road car, so
            // the blower is offered and the wing is refused — both states on
            // one page.
            LifeSimManager.DeleteSave();
            LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
            var st = LifeSimManager.State;
            LifeRules.EnableDebug(st);
            CarSpec spec = null;
            foreach (var c in CarCatalog.All)
                if (!c.IsForcedInduction && !c.IsBuiltToTune && c.builtHp > c.hp) { spec = c; break; }
            if (spec == null) { Debug.LogError("[BenchPreview] no NA road car in the catalog"); return; }
            var car = new OwnedCar
            {
                id = "bench_preview", specId = spec.id, displayName = spec.name,
                catalogPrice = spec.price, paidPrice = spec.price, odoMiles = 88000f,
            };
            st.cars.Add(car);
            st.activeCar = car.id;

            Shoot(outDir, "bench_faults_clean", car, DebugCarPanel.Page.Faults);

            // The state the page spends its life in: some switches thrown, a
            // build half done. Includes the longest effect line in the data
            // (trans_slip) and one of the not-simulated ones (ps_leak).
            foreach (var id in new[] { "trans_slip", "rotor_warp", "alignment", "ps_leak", "display_failure" })
                DebugCarOps.SetFault(car, spec, id, true);
            // R1a's hit rows, stamped like the owner's 11-13 tree (41 m/s into the
            // front): the ON THIS CAR list must show them, cause and all.
            foreach (var id in new[] { "radiator_leak", "bumper_bar", "lamp_out", "panel_damage" })
            {
                DebugCarOps.SetFault(car, spec, id, true);
                var hf = car.faults.Find(x => x.id == id);
                if (hf == null) continue;
                hf.cause = "impact"; hf.zone1 = 1; hf.hitSide = -1; hf.hitMps = 41.2f; hf.stage = 2f; hf.bornDay = st.day;
            }
            // One FOUND, so both captions are in the picture.
            if (car.faults.Count > 0) { car.faults[0].hidden = false; car.faults[0].diagnosed = true; }
            DebugCarOps.SetStage(car, Upgrades.Kind.Power, 3);
            DebugCarOps.SetStage(car, Upgrades.Kind.Suspension, 4);
            DebugCarOps.SetStage(car, Upgrades.Kind.Seat, 2);
            DebugCarOps.SetMod(car, spec, Upgrades.Mod.Supercharger, true);
            DebugCarOps.SetMod(car, spec, Upgrades.Mod.WeldedDiff, true);

            Shoot(outDir, "bench_faults", car, DebugCarPanel.Page.Faults);
            Shoot(outDir, "bench_faults_end", car, DebugCarPanel.Page.Faults, scrollTo: 0f);
            Shoot(outDir, "bench_parts", car, DebugCarPanel.Page.Parts);
            Shoot(outDir, "bench_parts_end", car, DebugCarPanel.Page.Parts, scrollTo: 0f);

            // The two pages only a drive has. A forced sky, so the WORLD page
            // is photographed with a switch thrown on both rows; the CAR page
            // at its index of makes and inside the longest-named make's list.
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Night;
            // the owner's own example (2026-11-04): a partly cloudy sky over
            // a road still wet from a shower - a switch thrown on every row
            RaceHandoff.WeatherOverride = (int)Weather.Clear;
            RaceHandoff.SkyOverride = (int)SkyKind.PartlyCloudy;
            RaceHandoff.RoadOverride = (int)SurfaceKind.Wet;
            Shoot(outDir, "bench_world", car, DebugCarPanel.Page.World);
            // the date rows (2026-10-02), on a spring day, at the page's foot
            RaceHandoff.CalendarDay = DebugWorldOps.DayIn(Season.Spring);
            Shoot(outDir, "bench_world_end", car, DebugCarPanel.Page.World, scrollTo: 0f);
            RaceHandoff.CalendarDay = 0;
            RaceHandoff.WeatherOverride = -1;
            RaceHandoff.SkyOverride = RaceHandoff.RoadOverride = -1;
            // THE MAP (2026-10-02): a debug career's drive in Charlotte, and the
            // Charlotte edition's own bench - no career, WORLD and MAP only.
            Shoot(outDir, "bench_map", car, DebugCarPanel.Page.Map, map: true);
            Edition.Simulate(EditionKind.City);
            RaceHandoff.CarSpecId = car != null ? car.specId : "";
            Shoot(outDir, "bench_city_world", null, DebugCarPanel.Page.World, map: true);
            Shoot(outDir, "bench_city_map", null, DebugCarPanel.Page.Map, map: true);
            Edition.Simulate(null);
            Shoot(outDir, "bench_car", car, DebugCarPanel.Page.Car);
            Shoot(outDir, "bench_car_end", car, DebugCarPanel.Page.Car, scrollTo: 0f);
            string longest = null; int longestLen = 0;
            foreach (var c in CarCatalog.All)
                if (c.name != null && c.name.Length > longestLen)
                { longestLen = c.name.Length; longest = DebugCarOps.MakeOf(c); }
            Shoot(outDir, "bench_car_make", car, DebugCarPanel.Page.Car, make: longest);

            ShootPause(outDir, "bench_pause");
            ShootPause(outDir, "settings_gameplay", SettingsTab.Gameplay);
            ShootPause(outDir, "settings_visuals", SettingsTab.Visuals);
            ShootPause(outDir, "settings_audio", SettingsTab.Audio);
            ShootPause(outDir, "settings_settings", SettingsTab.System);
            ShootCredits(outDir, "bench_credits");

            RaceHandoff.ClearAll();
            MenuKit.ScreenSizeOverride = Vector2.zero;
            Debug.Log("[BenchPreview] done");
        }

        /// <summary>(12-25) The pause menu of a car that is out (CarOut), in a debug career and in a real one (the truck),
        /// at every size: nothing cut, nothing off the canvas. Writes Screenshots/carout/.</summary>
        public static void CaptureOut()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "carout");
            Directory.CreateDirectory(outDir);
            LifeSimManager.UseScratchSave("carout");
            LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
            CarOut.Preview = true;
            try
            {
                LifeRules.EnableDebug(LifeSimManager.State);
                ShootPause(outDir, "pause_out_debug");
                LifeSimManager.State.debugMode = false;
                ShootPause(outDir, "pause_out_career");
            }
            finally { CarOut.Preview = false; RaceHandoff.ClearAll(); MenuKit.ScreenSizeOverride = Vector2.zero; LifeSimManager.UseCareerSave(); }
            ShootPause(outDir, "pause_today");
            MenuKit.ScreenSizeOverride = Vector2.zero;
            Debug.Log("[BenchPreview] done (out)");
        }

        /// <summary>(music-1222) OPTIONS, AUDIO alone with the soundtrack's four rows, at the three sizes of the rules,
        /// from a drive's pause menu and from the front end. Writes Screenshots/music/.</summary>
        public static void CaptureAudio()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "music");
            Directory.CreateDirectory(outDir);
            var three = new[] { ("4k", 3840, 2160), ("hd", 1920, 1080), ("phone", 2400, 1080) };
            ShootPause(outDir, "audio_pause", SettingsTab.Audio, sizes: three);
            ShootPause(outDir, "audio_front", SettingsTab.Audio, frontEnd: true, sizes: three);
            MenuKit.ScreenSizeOverride = Vector2.zero;
            RaceHandoff.ClearAll();
        }

        /// <summary>(wet-look-1217) the WORLD page alone with LIGHT RAIN chosen, at his window and a phone held
        /// both ways: every weather a button, the reach / overflow / clip lines as in Capture.
        /// Writes Screenshots/wetlook/.</summary>
        public static void CaptureWorld()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "wetlook");
            Directory.CreateDirectory(outDir);
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            DebugWorldOps.SetWeather((int)Weather.Rain, -1, 0.45f);
            Debug.Log("[BenchPreview] light rain forced: index " + DebugWorldOps.ForcedWeatherIndex + " road water " + Seasons.Now.road.water.ToString("0.00"));
            for (int sub = 0; sub < 3; sub++)
            {
                DebugCarPanel.worldSub = sub;
                Shoot(outDir, "world" + sub + "_lightrain", null, DebugCarPanel.Page.World,
                      sizes: new[] { ("owner_2000x1077", 2000, 1077), ("phone_wide", 1998, 891) });
            }
            DebugCarPanel.worldSub = 0;
            RaceHandoff.ClearAll();
            MenuKit.ScreenSizeOverride = Vector2.zero;
        }

        /// <summary>(weatherlayers-1223) the bench's CONDITIONS screen as the handoff stands.</summary>
        internal static void ShootConditions(string outDir, string label, (string name, int w, int h)[] sizes)
        {
            DebugCarPanel.worldSub = 1;
            Shoot(outDir, label, null, DebugCarPanel.Page.World, sizes: sizes);
            DebugCarPanel.worldSub = 0;
        }

        /// <summary>The four sizes the owner judges a page at (rules of 12-13):
        /// his own window, a wide phone, 16:9 and 4:3.</summary>
        static readonly (string name, int w, int h)[] OwnerSizes =
        {
            ("owner_2000x1077", 2000, 1077),
            ("phone_wide", 1998, 891),
            ("landscape_16x9", 1280, 720),
            ("tablet_4x3", 1024, 768),
        };

        /// <summary>The RULES page with VEHICLE DAMAGE on ON, VISUAL ONLY and OFF (owner, 2026-12-26), in a drive, at the four
        /// sizes. A career of its own: no player's save is opened. Writes Screenshots/damagerule/.</summary>
        public static void CaptureDamageRule()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "damagerule");
            Directory.CreateDirectory(outDir);
            LifeSimManager.UseScratchSave("benchpreview");
            try
            {
                LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex, LifeRules.NewGameDay);
                var st = LifeSimManager.State;
                LifeRules.EnableDebug(st);
                LifeRules.SeedFallbackCar(st);
                foreach (var name in new[] { "on", "visual", "off" })
                {
                    Debug.Log("[BenchPreview] VEHICLE DAMAGE: " + DebugCarOps.RuleWord(st, DebugCarOps.RuleDamage) + " | " + DebugCarOps.RuleText(st, DebugCarOps.RuleDamage));
                    Shoot(outDir, "rules_" + name, st.ActiveCar, DebugCarPanel.Page.Rules, sizes: OwnerSizes);
                    DebugCarOps.NextRule(st, DebugCarOps.RuleDamage);
                }
            }
            finally { RaceHandoff.ClearAll(); MenuKit.ScreenSizeOverride = Vector2.zero; LifeSimManager.UseCareerSave(); }
        }

        /// <summary>
        /// race-flow (2026-12-13): the bench's RULES page (DEATH, CONCUSSION,
        /// VEHICLE DAMAGE) in a drive (six tabs) and in the garage (three),
        /// all on and with two off, and every home page that prints the date
        /// (the header, the week, the month) on 1 June of a new career, over
        /// a year end and in the second year - the year is 199X on all of
        /// them. Four sizes; the bench's pad-reach, overflow and clipped-text
        /// lines print as in Capture. Writes Screenshots/raceflow/.
        /// </summary>
        public static void CaptureRules()
        {
            string outDir = Path.Combine(
                Directory.GetParent(Application.dataPath).FullName, "Screenshots", "raceflow");
            Directory.CreateDirectory(outDir);
            LifeSimManager.UseScratchSave("benchpreview");   // (12-26: it emptied whatever save was the current one)
            LifeSimManager.DeleteSave();
            // the wizard's own start: 1 June
            LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex, LifeRules.NewGameDay);
            var st = LifeSimManager.State;
            LifeRules.EnableDebug(st);
            LifeRules.SeedFallbackCar(st);
            var car = st.ActiveCar;
            Debug.Log("[BenchPreview] a new career stands on " + LifeRules.DateLabel(st.day) + " (day " + st.day + ")");

            Shoot(outDir, "rules_drive_on", car, DebugCarPanel.Page.Rules, sizes: OwnerSizes);
            DebugCarOps.SetRule(st, DebugCarOps.RuleDeath, false);
            DebugCarOps.SetRule(st, DebugCarOps.RuleDamage, false);
            Shoot(outDir, "rules_drive_off", car, DebugCarPanel.Page.Rules, sizes: OwnerSizes);
            Shoot(outDir, "rules_garage_off", car, DebugCarPanel.Page.Rules, sizes: OwnerSizes, drive: false);
            // the worst case for the tab strip: a Charlotte drive's six tabs, faults on the car, a rule off
            foreach (var id in new[] { "rotor_warp", "alignment", "ps_leak" })
            {
                var nf = FaultCatalog.MakeById(id, "jpn");
                if (nf != null) car.faults.Add(nf);
            }
            Shoot(outDir, "rules_drive_map_off", car, DebugCarPanel.Page.Rules, sizes: OwnerSizes, map: true);
            Shoot(outDir, "rules_faults_tab", car, DebugCarPanel.Page.Faults, sizes: OwnerSizes, map: true);
            car.faults.Clear();
            DebugCarOps.SetRule(st, DebugCarOps.RuleDeath, true);
            DebugCarOps.SetRule(st, DebugCarOps.RuleDamage, true);

            // the year, on every home page that prints it
            LifeHomePreview.Shoot(outDir, "year_home", "main", sizes: OwnerSizes);
            LifeHomePreview.Shoot(outDir, "year_week", "main", calView: "Week", sizes: OwnerSizes);
            LifeHomePreview.Shoot(outDir, "year_month", "main", calView: "Month", sizes: OwnerSizes);
            // a week that runs over the year end, and the second year
            st.day = LifeRules.DayNumber(new System.DateTime(1999, 12, 30));
            LifeHomePreview.Shoot(outDir, "yearend_home", "main", sizes: OwnerSizes);
            LifeHomePreview.Shoot(outDir, "yearend_week", "main", calView: "Week", sizes: OwnerSizes);
            st.day = LifeRules.DayNumber(new System.DateTime(2000, 1, 3));
            LifeHomePreview.Shoot(outDir, "year2_home", "main", sizes: OwnerSizes);
            LifeHomePreview.Shoot(outDir, "year2_month", "main", calView: "Month", sizes: OwnerSizes);

            ShootRaceFlow(outDir);

            RaceHandoff.ClearAll();
            MenuKit.ScreenSizeOverride = Vector2.zero;
            LifeSimManager.UseCareerSave();
            Debug.Log("[BenchPreview] rules done");
        }

        /// <summary>race-flow (12-13): the race's loading screen (part way, with the longest venue name
        /// the catalog has) and the overview's STARTING GRID card (eight rows, the catalog's longest car
        /// names) at the four sizes, over the tool's grey stage. Layout only: the play check films them
        /// over a race.</summary>
        static void ShootRaceFlow(string outDir)
        {
            string longestVenue = "UPTOWN LOOP";
            for (int i = 0; i < TrackCatalog.Count; i++)
            {
                var d = TrackCatalog.All[i];
                if (d != null && d.name != null && d.name.Length > longestVenue.Length) longestVenue = d.name.ToUpperInvariant();
            }
            var names = new List<string>();
            foreach (var c in CarCatalog.All) if (c != null && !string.IsNullOrEmpty(c.name)) names.Add(c.name.ToUpperInvariant());
            names.Sort((a, b) => b.Length.CompareTo(a.Length));
            var rows = new List<(string text, bool you)>();
            for (int i = 0; i < RaceFlow.MaxRows; i++)
                rows.Add(((i + 1) + "   " + (i == 3 ? "YOU - " : "") + (i < names.Count ? names[i] : "CAR"), i == 3));
            foreach (var size in OwnerSizes)
            {
                foreach (var which in new[] { "load", "grid" })
                {
                    var cam = NewStage(size.w, size.h, out var rt);
                    MenuKit.ScreenSizeOverride = new Vector2(size.w, size.h);
                    var host = new GameObject("RaceFlowPreview");
                    if (which == "load")
                    {
                        RaceFlow.BuildLoadScreen(host.transform, longestVenue, "8 CARS", out var fill, out var status);
                        fill.rectTransform.anchorMax = new Vector2(0.62f, 1f);
                        status.text = "BUILDING THE COURSE   131 / 210 TILES";
                    }
                    else RaceFlow.BuildGridCard(host.transform, longestVenue, rows);
                    Repoint(cam, size.w, size.h);
                    string where = "raceflow_" + which + "/" + size.name;
                    CheckOverflow(host.transform, where);
                    LifeHomePreview.ReportClippedText(cam, where, size.w, size.h);
                    Snap(cam, rt, size.w, size.h, Path.Combine(outDir, "raceflow_" + which + "_" + size.name + ".png"));
                }
            }
        }

        /// <summary>(loadheights 12-24) Charlotte's own loading screen (SceneGate) as it stands in the first frame, while
        /// the road heights are read, while they are worked out (no file) and while the scene comes up. Writes
        /// Screenshots/cityload/.</summary>
        public static void CaptureCityLoad()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "cityload");
            Directory.CreateDirectory(outDir);
            var states = new[] { ("1_first_frame", 0.01f, "READING THE MAP"), ("2_heights_read", 0.42f, "READING THE ROAD HEIGHTS"),
                ("2_heights_solved", 0.36f, "WORKING OUT THE ROAD HEIGHTS"), ("3_lanes", 0.72f, "PAINTING THE LANES"),
                ("4_skyline", 0.87f, "BUILDING THE SKYLINE"), ("5_traffic", 0.895f, "SENDING OUT THE TRAFFIC"), ("6_scene", 0.95f, "OPENING THE ROADS") };
            foreach (var size in OwnerSizes)
                foreach (var (name, done, line) in states)
                {
                    var cam = NewStage(size.w, size.h, out var rt);
                    MenuKit.ScreenSizeOverride = new Vector2(size.w, size.h);
                    var host = new GameObject("CityLoadPreview");
                    RaceFlow.BuildLoadScreen(host.transform, "CHARLOTTE", "FREE ROAM", out var fill, out var status);
                    fill.rectTransform.anchorMax = new Vector2(done, 1f);
                    status.text = line;
                    Repoint(cam, size.w, size.h);
                    string where = "cityload_" + name + "/" + size.name;
                    CheckOverflow(host.transform, where);
                    LifeHomePreview.ReportClippedText(cam, where, size.w, size.h);
                    Snap(cam, rt, size.w, size.h, Path.Combine(outDir, name + "_" + size.name + ".png"));
                }
            MenuKit.ScreenSizeOverride = Vector2.zero;
            Debug.Log("[BenchPreview] city load done");
        }

        /// <summary>The PARTS page's DRIVE SIDE row (2026-10-16) at the
        /// bench's aspects: an EG Civic in a debug career, flipped to LHD by
        /// the bench's own rule (two switch cells, LHD marked), and an R32,
        /// sold one way, which shows its side and no choice. Writes
        /// Screenshots/driveside/.</summary>
        public static void CaptureDriveSide()
        {
            string outDir = Path.Combine(
                Directory.GetParent(Application.dataPath).FullName, "Screenshots", "driveside");
            Directory.CreateDirectory(outDir);
            LifeSimManager.DeleteSave();
            LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
            var st = LifeSimManager.State;
            LifeRules.EnableDebug(st);
            var eg = CarCatalog.Get("honda_civic_sir_ii__eg___91");
            var r32 = CarCatalog.Get("nissan_skyline_gt_r__r32___89");
            if (eg == null || r32 == null) { Debug.LogError("[BenchPreview] drive side: catalog rows missing"); return; }
            var egCar = new OwnedCar
            {
                id = "ds_eg", specId = eg.id, displayName = eg.name,
                catalogPrice = eg.price, paidPrice = eg.price, odoMiles = 88000f,
            };
            var r32Car = new OwnedCar
            {
                id = "ds_r32", specId = r32.id, displayName = r32.name,
                catalogPrice = r32.price, paidPrice = r32.price, odoMiles = 61000f,
            };
            st.cars.Add(egCar);
            st.cars.Add(r32Car);
            st.activeCar = egCar.id;
            DebugCarOps.SetDriveSide(st, egCar, false);
            Shoot(outDir, "ds_bench_eg", egCar, DebugCarPanel.Page.Parts);
            Shoot(outDir, "ds_bench_r32", r32Car, DebugCarPanel.Page.Parts);
            Shoot(outDir, "ds_bench_car", egCar, DebugCarPanel.Page.Car);
            Debug.Log("[BenchPreview] done (drive side)");
        }

        static void Shoot(string outDir, string label, OwnedCar car, DebugCarPanel.Page page,
                          float scrollTo = 1f, string make = null, bool map = false,
                          (string name, int w, int h)[] sizes = null, bool drive = true)
        {
            foreach (var size in sizes ?? Sizes)
            {
                var cam = NewStage(size.w, size.h, out var rt);
                MenuKit.ScreenSizeOverride = new Vector2(size.w, size.h);

                var host = new GameObject("Bench");
                var panel = host.AddComponent<DebugCarPanel>();
                panel.target = car;
                // No drive under an edit-mode page, so the two drive-only
                // pages are asked for outright.
                panel.forceDrivePages = drive;
                panel.forceMapPage = map;
                panel.PreviewMake(make);
                // Chosen BEFORE Open, not by turning the page after it: the
                // page is only ever built once that way, so nothing depends on
                // a teardown having happened.
                panel.Show(page);
                panel.Open();

                Repoint(cam, size.w, size.h);

                var sr = Object.FindAnyObjectByType<ScrollRect>();
                if (sr != null)
                {
                    if (scrollTo < 1f)
                    {
                        sr.verticalNormalizedPosition = Mathf.Clamp01(scrollTo);
                        Canvas.ForceUpdateCanvases();
                    }
                    float contentH = sr.content != null ? sr.content.sizeDelta.y : 0f;
                    float viewH = sr.viewport != null ? sr.viewport.rect.height : 0f;
                    var g = sr.GetComponent<Graphic>();
                    Debug.Log("[BenchPreview] " + label + "/" + size.name + " content " +
                              contentH.ToString("0") + " vs view " + viewH.ToString("0") +
                              (g != null && g.raycastTarget ? "  drag-catcher OK" : "  NO DRAG CATCHER"));
                }

                CheckReach(host.transform, label + "/" + size.name);
                CheckOverflow(host.transform, label + "/" + size.name);
                LifeHomePreview.ReportClippedText(cam, label + "/" + size.name, size.w, size.h);
                Snap(cam, rt, size.w, size.h, Path.Combine(outDir, label + "_" + size.name + ".png"));
            }
        }

        /// <summary>The pause screen and the four pages of the settings menu
        /// (2026-10-04) at the bench's three aspects plus two phones held in
        /// landscape - every control on the canvas, every one reachable by
        /// pad, no caption past its button, no glyph clipped or printed over
        /// another.</summary>
        static readonly (string name, int w, int h)[] PauseSizes =
        {
            // The owner's own window (2026-11-14): 1.86:1, a handheld column.
            ("owner_2000x1077", 2000, 1077),
            ("phone_wide", 1998, 891),
            ("landscape_16x9", 1280, 720),
            ("tablet_4x3", 1024, 768),
            ("phone_640x360", 640, 360),
            ("phone_780x340", 780, 340),
        };

        /// <summary>A debug career mid-drive: the pause screen, or (with a
        /// tab) the settings menu open over it at that page.</summary>
        /// <summary>
        /// The CONTROLS tab and the four WHEEL SETUP pages (2026-10-26), at the
        /// pause sizes, with a simulated wheel set up so every row shows the
        /// value it would on a real one - and one shot mid-capture. Also the
        /// pause screen and GAMEPLAY, whose strips now hold five pages.
        /// Writes Screenshots/controls/.
        /// </summary>
        /// <summary>The settings lists that turn by page (12-24): VISUALS, LAB > WORLD with two rows changed, LAB > CARS,
        /// and a tab of one page, at his window, a small monitor and a phone. Writes Screenshots/settings_pages/.
        /// PSX_SETTINGS_SHOTS: only the labels with this in them.</summary>
        [MenuItem("PSX Racing/Preview Settings Pages")]
        public static void CaptureSettingsPages()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "settings_pages");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            var sizes = new[] { ("window_2572x1447", 2572, 1447), ("1280x720", 1280, 720), ("phone_1998x891", 1998, 891) };
            LabSwitches.Boot(true);
            string only = System.Environment.GetEnvironmentVariable("PSX_SETTINGS_SHOTS") ?? "";
            void Shot(string label, SettingsTab tab, int lab, int turns)
            {
                if (only.Length > 0 && !label.Contains(only)) return;
                foreach (var p in new[] { SettingsPages.Main, LabCatalog.Pages }) p.Forget();
                ShootPause(outDir, label, tab, lab, sub: lab >= 0 ? LabCatalog.Pages : null, frontEnd: true, sizes: sizes, turns: turns);
            }
            try
            {
                Shot("gameplay", SettingsTab.Gameplay, -1, 0);
                Shot("visuals_1", SettingsTab.Visuals, -1, 0);
                Shot("visuals_2", SettingsTab.Visuals, -1, 1);
                Shot("lab_keep_1", SettingsTab.System, (int)LabGroup.Keep, 0);
                Shot("lab_keep_2", SettingsTab.System, (int)LabGroup.Keep, 1);
                Shot("lab_keep_3", SettingsTab.System, (int)LabGroup.Keep, 2);
                Shot("lab_rain", SettingsTab.System, (int)LabGroup.Rain, 0);
                Shot("lab_world_1", SettingsTab.System, (int)LabGroup.World, 0);
                LabSwitches.Set(LabSwitches.Find("farhaze2"), false, false);
                LabSwitches.Set(LabSwitches.Find("snowsun"), false, false);
                Shot("lab_world_changed", SettingsTab.System, (int)LabGroup.World, 0);
                Shot("lab_world_11", SettingsTab.System, (int)LabGroup.World, 10);
                Shot("lab_world_last", SettingsTab.System, (int)LabGroup.World, 99);
                Shot("lab_cars_1", SettingsTab.System, (int)LabGroup.Cars, 0);
            }
            finally
            {
                LabSwitches.ResetAll(false);
                LabSwitches.ApplyPending();
                foreach (var p in new[] { SettingsPages.Main, LabCatalog.Pages }) p.Forget();
                RaceHandoff.ClearAll();
                MenuKit.ScreenSizeOverride = Vector2.zero;
            }
            Debug.Log("[BenchPreview] done");
        }

        [MenuItem("PSX Racing/Preview Controls Pages")]
        public static void CaptureControls()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "controls");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            string saved = PlayerPrefs.GetString("psx.wheel", "");
            var pad = new RawPad { id = "SIM WHEEL BASE (Vendor: 346e Product: 0002)",
                                   axes = new float[] { 0.25f, 0.2f, 1f, 0f }, buttons = new float[32] };
            RawPads.Override = new List<RawPad> { pad };
            try
            {
                WheelConfig.ResetAll();
                var d = WheelConfig.Data;
                d.steer = new WheelSteerBinding { dev = pad.id, index = 0, left = -1f, right = 1f, centre = 0f };
                d.throttle = new WheelBinding { dev = pad.id, index = 1, rest = -1f, full = 1f };
                d.brake = new WheelBinding { dev = pad.id, index = 2, rest = 1f, full = -1f };
                d.shiftUp = new WheelBinding { dev = pad.id, index = 4, button = true };
                d.shiftDown = new WheelBinding { dev = pad.id, index = 5, button = true };
                d.handbrake = new WheelBinding { dev = pad.id, index = 3, rest = 0f, full = 1f };
                ShootPause(outDir, "bench_pause");
                ShootPause(outDir, "settings_gameplay", SettingsTab.Gameplay);
                ShootPause(outDir, "settings_controls", SettingsTab.Controls);
                ShootPause(outDir, "settings_controls_2", SettingsTab.Controls, turns: 1);
                foreach (int t in new[] { 0, 1, 2 })
                    ShootPause(outDir, "buttons_" + new[] { "gamepad", "keyboard", "touch" }[t], SettingsTab.Controls, t, sub: ButtonsCatalog.Pages);
                ShootPause(outDir, "buttons_gamepad_2", SettingsTab.Controls, 0, sub: ButtonsCatalog.Pages, turns: 1);
                if (System.Environment.GetEnvironmentVariable("PSX_CONTROLS_ONLY") == "buttons") return;
                for (int p = 0; p < WheelSetupCatalog.TabNames.Length; p++)
                    ShootPause(outDir, "wheel_" + WheelSetupCatalog.TabNames[p].ToLowerInvariant(), SettingsTab.Controls, p);
                WheelSetupCatalog.Capture.Begin(WheelCapture.Target.Steer);
                ShootPause(outDir, "wheel_steer_capture", SettingsTab.Controls, 0);
                WheelSetupCatalog.Capture.Cancel();
            }
            finally
            {
                RawPads.Override = null;
                PlayerPrefs.SetString("psx.wheel", saved);
                WheelConfig.ForgetCache();
                RaceHandoff.ClearAll();
                MenuKit.ScreenSizeOverride = Vector2.zero;
            }
            Debug.Log("[BenchPreview] done");
        }

        /// <summary>
        /// THE LAB PAGE (2026-11-23) at the pause sizes: SETTINGS with its LAB row from the pause menu and from a
        /// front end's OPTIONS; every LAB tab from both; the WORLD tab scrolled to its end and walked by a pad; the
        /// pause screen with two rows changed (its LAB line). Writes Screenshots/lab/. Rows are flipped in memory
        /// only (a test run: nothing saved) and put back.
        /// </summary>
        /// (<see cref="CaptureSettingsPages"/>: the pager, at his window's size.)
        [MenuItem("PSX Racing/Preview Lab Page")]
        public static void CaptureLab()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "lab");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            LabSwitches.Boot(true);
            // a debug career, as Capture: the drive's SETTINGS page with its DEBUG BENCH row
            LifeSimManager.DeleteSave();
            LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
            LifeRules.EnableDebug(LifeSimManager.State);
            try
            {
                ShootPause(outDir, "settings_settings", SettingsTab.System);
                ShootPause(outDir, "front_settings", SettingsTab.System, frontEnd: true);
                for (int p = 0; p < LabCatalog.TabNames.Length; p++)
                {
                    string tn = LabCatalog.TabNames[p].ToLowerInvariant();
                    ShootPause(outDir, "lab_" + tn, SettingsTab.System, p, sub: LabCatalog.Pages);
                    ShootPause(outDir, "front_lab_" + tn, SettingsTab.System, p, sub: LabCatalog.Pages, frontEnd: true);
                }
                // two rows changed: the values, the SETTINGS summary and the pause screen's line
                LabSwitches.Set(LabSwitches.Find("night3"), false, false);
                LabSwitches.Set(LabSwitches.Find("farhaze2"), false, false);
                if (LabSwitches.Find("spray2") != null) LabSwitches.Set(LabSwitches.Find("spray2"), false, false);
                ShootPause(outDir, "lab_changed_pause");
                ShootPause(outDir, "lab_changed_lights", SettingsTab.System, (int)LabGroup.Lights, sub: LabCatalog.Pages);
                ShootPause(outDir, "lab_changed_rain", SettingsTab.System, (int)LabGroup.Rain, sub: LabCatalog.Pages);
                Debug.Log("[BenchPreview] lab line: " + LabSwitches.ChangedLine);
            }
            finally
            {
                LabSwitches.ResetAll(false);
                LabSwitches.ApplyPending();
                RaceHandoff.ClearAll();
                MenuKit.ScreenSizeOverride = Vector2.zero;
            }
            Debug.Log("[BenchPreview] done");
        }

        /// <param name="scrollTo">Where to leave the settings rows' scroll (1 = top).</param>
        /// <param name="padWalk">Walk a pad DOWN the rows (NavScrollPreview) and
        /// photograph where it ends.</param>
        /// <param name="arcade">An arcade session (its DAMAGE row).</param>
        internal static void ShootPause(string outDir, string label, SettingsTab? tab = null, int wheelPage = -1,
                                        float scrollTo = 1f, bool padWalk = false, bool arcade = false,
                                        SettingsPages sub = null, bool frontEnd = false, (string name, int w, int h)[] sizes = null,
                                        int turns = 0)
        {
            foreach (var size in sizes ?? PauseSizes)
            {
                var cam = NewStage(size.w, size.h, out var rt);
                MenuKit.ScreenSizeOverride = new Vector2(size.w, size.h);
                RaceHandoff.ClearAll();
                RaceHandoff.FromLifeSim = true;
                if (arcade) ArcadeMode.Simulate(true);

                var host = new GameObject("GameSystems");
                if (frontEnd)
                {
                    // (lab) a front end's OPTIONS: the settings page alone, no drive (host null)
                    var fp = host.AddComponent<SettingsPanel>();
                    fp.Open(tab ?? SettingsTab.System);
                }
                else
                {
                var menu = host.AddComponent<PauseMenu>();
                // The fuel row is a car's; there is no car here, so ask for it
                // outright - the screen is photographed at its tallest.
                PauseMenu.PreviewFuelRow = true;
                // BuildUI rather than Start: Start closes the panel again on
                // its last line, and a photograph of a closed menu is a
                // photograph of the MENU button.
                var build = typeof(PauseMenu).GetMethod("BuildUI",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                if (build == null) { Debug.LogError("[BenchPreview] no PauseMenu.BuildUI"); return; }
                build.Invoke(menu, null);
                menu.TellWeather();
                if (CarOut.Preview) menu.ShowOut(true);
                PauseMenu.PreviewFuelRow = false;
                if (tab.HasValue) menu.OpenSettings(tab.Value);
                }
                SettingsPanel wheel = null;
                if (wheelPage >= 0)
                {
                    var main = host.GetComponent<SettingsPanel>();
                    wheel = main != null ? main.OpenSub(sub ?? WheelSetupCatalog.Pages, wheelPage) : null;
                    if (wheel != null) wheel.RefreshValues();
                }
                if (turns > 0)
                {
                    var paged = wheel != null ? wheel : host.GetComponent<SettingsPanel>();
                    for (int i = 0; i < turns; i++) paged.TurnPage(1, SettingsPanel.PageCursor.First);
                }

                Repoint(cam, size.w, size.h);
                string where = label + "/" + size.name;
                if (tab.HasValue && (scrollTo < 1f || padWalk))
                    NavScrollPreview.SettingsProbe(host.transform, where, scrollTo, padWalk);

                // EVERY control and every line of text on the canvas: a layout
                // in fixed steps is a question about the aspect, and the
                // footer and the BACK button, being lowest, are what falls off
                // a phone first. A row in the settings' scroll list is a scroll
                // away, not off the canvas (the clip report judges it against
                // its list).
                var offCanvas = new List<string>();
                foreach (var b in host.GetComponentsInChildren<Selectable>(false))
                    if (MenuNav.ScrollOf(b.transform) == null && !Inside((RectTransform)b.transform)) offCanvas.Add(b.name);
                foreach (var t in host.GetComponentsInChildren<Text>(false))
                    if (!string.IsNullOrEmpty(t.text) && MenuNav.ScrollOf(t.transform) == null &&
                        !InsideY((RectTransform)t.transform))
                        offCanvas.Add("\"" + t.text + "\"");
                if (offCanvas.Count > 0)
                    Debug.LogError("[BenchPreview] " + where + " OFF THE CANVAS — " + string.Join(", ", offCanvas));
                else Debug.Log("[BenchPreview] " + where + " every control and line is on the canvas");

                bool Has(string name)
                {
                    foreach (var b in host.GetComponentsInChildren<Selectable>(false))
                        if (b.name == name) return true;
                    return false;
                }
                if (!tab.HasValue)
                {
                    if (!Has("Btn_options"))
                        Debug.LogError("[BenchPreview] " + where + " NO CONTROLS - no OPTIONS door on the pause screen");
                }
                else
                {
                    var sp = host.GetComponent<SettingsPanel>();
                    if (sp == null || !sp.IsOpen)
                        Debug.LogError("[BenchPreview] " + where + " NO CONTROLS - the settings menu did not open");
                    if (tab.Value == SettingsTab.System && !frontEnd && wheelPage < 0 && !Has("Btn_DEBUG BENCH"))
                        Debug.LogError("[BenchPreview] " + where + " NO BENCH BUTTON in a debug career's SETTINGS page");
                    if (tab.Value == SettingsTab.System && wheelPage < 0 && !Has("Btn_LAB"))
                        Debug.LogError("[BenchPreview] " + where + " NO CONTROLS - no LAB row on SETTINGS");
                    if (tab.Value == SettingsTab.Gameplay && !Has("Slider_STEERING"))
                        Debug.LogError("[BenchPreview] " + where + " NO CONTROLS - no STEERING slider on GAMEPLAY");
                    if (tab.Value == SettingsTab.Controls && wheelPage < 0 && !Has("Btn_WHEEL SETUP"))
                        Debug.LogError("[BenchPreview] " + where + " NO CONTROLS - no WHEEL SETUP row on CONTROLS");
                    if (wheelPage >= 0 && (wheel == null || !wheel.IsOpen))
                        Debug.LogError("[BenchPreview] " + where + " NO CONTROLS - the wheel setup page did not open");
                }

                CheckReach(host.transform, where);
                CheckOverflow(host.transform, where);
                LifeHomePreview.ReportClippedText(cam, where, size.w, size.h);
                Snap(cam, rt, size.w, size.h, Path.Combine(outDir, label + "_" + size.name + ".png"));
                if (arcade) ArcadeMode.Simulate(false);
            }
        }

        /// <summary>The drag strip's time slip (DragSlip), with the longest car names there are, a red light and a run that never finished.</summary>
        internal static void ShootSlip(string outDir, string label, bool visit, (string name, int w, int h)[] sizes)
        {
            string a = "", b = "";
            foreach (var c in CarCatalog.All) if (c != null && c.name != null && c.name.Length > a.Length) { b = a; a = c.name; }
            foreach (var size in sizes)
            {
                var cam = NewStage(size.w, size.h, out var rt);
                MenuKit.ScreenSizeOverride = new Vector2(size.w, size.h);
                var host = new GameObject("DragSlipHost");
                var page = host.AddComponent<DragSlip>();
                page.again = page.toLine = page.toPits = () => { };
                page.leave = visit ? (System.Action)(() => { }) : null;
                var s = new DragSlip.Sheet { mine = 1, won = visit };
                s.car[0] = a.ToUpperInvariant(); s.car[1] = (b.Length > 0 ? b : a).ToUpperInvariant();
                s.row[0] = new[] { visit ? "-0.312 RED" : "0.512", "2.104", "5.920", "9.187", "78.45", "12.310", "14.862", "93.27" };
                s.row[1] = visit ? new[] { "0.487", "2.204", "6.120", "9.387", "76.45", "12.510", "15.162", "91.27" } : new[] { "1.204", "3.310", "8.914", "14.020", "61.12", "-", "-", "-" };
                s.Verdict = visit ? "15.162 AT 91.3 MPH\nYOU WIN - RED LIGHT IN THE OTHER LANE" : "YOU LOSE - CROSSED THE CENTER LINE";
                page.Open(s);
                Repoint(cam, size.w, size.h);
                string where = label + "/" + size.name;
                var off = new List<string>();
                foreach (var x in host.GetComponentsInChildren<Selectable>(false)) if (!Inside((RectTransform)x.transform)) off.Add(x.name);
                foreach (var t in host.GetComponentsInChildren<Text>(false)) if (!string.IsNullOrEmpty(t.text) && !InsideY((RectTransform)t.transform)) off.Add("\"" + t.text + "\"");
                if (off.Count > 0) Debug.LogError("[BenchPreview] " + where + " OFF THE CANVAS - " + string.Join(", ", off));
                int n = 0; foreach (var x in host.GetComponentsInChildren<Button>(false)) n++;
                if (n != 4) Debug.LogError("[BenchPreview] " + where + " " + n + " buttons on the slip, not 4");
                CheckReach(host.transform, where);
                CheckOverflow(host.transform, where);
                LifeHomePreview.ReportClippedText(cam, where, size.w, size.h);
                Snap(cam, rt, size.w, size.h, Path.Combine(outDir, label + "_" + size.name + ".png"));
            }
        }

        /// <summary>The ladder sheet of a drag event (DragBoard) as it stands, at each size.</summary>
        internal static void ShootLadder(string outDir, string label, DragMeet m, (string name, int w, int h)[] sizes)
        {
            foreach (var size in sizes)
            {
                var cam = NewStage(size.w, size.h, out var rt); MenuKit.ScreenSizeOverride = new Vector2(size.w, size.h); var host = new GameObject("DragBoardHost"); var page = host.AddComponent<DragBoard>();
                page.next = page.home = page.stay = () => { }; page.slip = m.Round > 0 || !m.Live ? () => { } : (System.Action)null; page.Open(m); Repoint(cam, size.w, size.h); string where = label + "/" + size.name; var off = new List<string>();
                foreach (var x in host.GetComponentsInChildren<Selectable>(false)) if (!Inside((RectTransform)x.transform)) off.Add(x.name);
                foreach (var t in host.GetComponentsInChildren<Text>(false)) if (!string.IsNullOrEmpty(t.text) && (!Inside((RectTransform)t.transform) || t.text.Contains("…"))) off.Add("\"" + t.text + "\"");
                if (off.Count > 0) Debug.LogError("[BenchPreview] " + where + " OFF THE CANVAS - " + string.Join(", ", off)); int n = host.GetComponentsInChildren<Button>(false).Length; if (n < 2) Debug.LogError("[BenchPreview] " + where + " " + n + " buttons on the ladder");
                CheckReach(host.transform, where); CheckOverflow(host.transform, where); LifeHomePreview.ReportClippedText(cam, where, size.w, size.h); Snap(cam, rt, size.w, size.h, Path.Combine(outDir, label + "_" + size.name + ".png"));
            }
        }

        static bool Inside(RectTransform r)
        {
            var corners = new Vector3[4];
            r.GetWorldCorners(corners);
            var cc = new Vector3[4];
            ((RectTransform)r.GetComponentInParent<Canvas>().transform).GetWorldCorners(cc);
            return corners[0].x >= cc[0].x - 0.01f && corners[2].x <= cc[2].x + 0.01f &&
                   corners[0].y >= cc[0].y - 0.01f && corners[2].y <= cc[2].y + 0.01f;
        }

        /// <summary>Vertically only: a centred line's box is wider than its words.</summary>
        static bool InsideY(RectTransform r)
        {
            var corners = new Vector3[4];
            r.GetWorldCorners(corners);
            var cc = new Vector3[4];
            ((RectTransform)r.GetComponentInParent<Canvas>().transform).GetWorldCorners(cc);
            return corners[0].y >= cc[0].y - 0.01f && corners[2].y <= cc[2].y + 0.01f;
        }

        /// <summary>The CREDITS page the pause menu opens (plan critic C17):
        /// the generated credit lines wrapped to the column at every aspect,
        /// BACK on the canvas and reachable, no glyph clipped.</summary>
        static void ShootCredits(string outDir, string label)
        {
            foreach (var size in Sizes)
            {
                var cam = NewStage(size.w, size.h, out var rt);
                MenuKit.ScreenSizeOverride = new Vector2(size.w, size.h);
                var host = new GameObject("Credits");
                var panel = host.AddComponent<CreditsPanel>();
                panel.Open();
                Repoint(cam, size.w, size.h);
                bool back = false;
                foreach (var b in host.GetComponentsInChildren<Button>(true))
                {
                    if (!b.name.Contains("BACK")) continue;
                    back = true;
                    var corners = new Vector3[4];
                    ((RectTransform)b.transform).GetWorldCorners(corners);
                    var cc = new Vector3[4];
                    ((RectTransform)b.GetComponentInParent<Canvas>().transform).GetWorldCorners(cc);
                    bool inside = corners[0].x >= cc[0].x - 0.01f && corners[2].x <= cc[2].x + 0.01f &&
                                  corners[0].y >= cc[0].y - 0.01f && corners[2].y <= cc[2].y + 0.01f;
                    if (!inside) Debug.LogError("[BenchPreview] " + label + "/" + size.name + " OFF THE CANVAS - BACK");
                    else Debug.Log("[BenchPreview] " + label + "/" + size.name + " BACK is on the canvas");
                }
                if (!back) Debug.LogError("[BenchPreview] " + label + "/" + size.name + " NO CONTROLS - the credits page has no BACK");
                CheckReach(host.transform, label + "/" + size.name);
                CheckOverflow(host.transform, label + "/" + size.name);
                LifeHomePreview.ReportClippedText(cam, label + "/" + size.name, size.w, size.h);
                Snap(cam, rt, size.w, size.h, Path.Combine(outDir, label + "_" + size.name + ".png"));
                panel.Close();
            }
        }

        // ------------------------------------------------------------------

        static Camera NewStage(int w, int h, out RenderTexture rt)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camGO = new GameObject("PreviewCam");
            var cam = camGO.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            // Not black: the bench's backdrop is 94% opaque over a RACE, and a
            // mid-grey behind it shows what bleeds through.
            cam.backgroundColor = new Color(0.35f, 0.42f, 0.50f);
            cam.orthographic = true;
            rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            cam.targetTexture = rt;
            return cam;
        }

        /// <summary>
        /// Point every overlay canvas at the preview camera and pin its scale.
        ///
        /// TWO scalers are in play and they are not the same: MenuKit canvases
        /// match HEIGHT against the device's design column, and the pause
        /// menu's matches a 50/50 blend against 1280x720. Each is reproduced
        /// from its own settings, read off the component, so the picture is of
        /// the layout the player gets and not of one this tool invented.
        /// </summary>
        static void Repoint(Camera cam, int w, int h)
        {
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include))
            {
                if (c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = cam;
                c.planeDistance = 10f + c.sortingOrder * 0.001f;
                var cs = c.GetComponent<CanvasScaler>();
                if (cs == null) continue;
                var reference = cs.referenceResolution;
                float match = cs.matchWidthOrHeight;
                float logW = Mathf.Log(w / reference.x, 2f), logH = Mathf.Log(h / reference.y, 2f);
                cs.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                cs.scaleFactor = Mathf.Pow(2f, Mathf.Lerp(logW, logH, match));
            }
            Canvas.ForceUpdateCanvases();
        }

        static void Snap(Camera cam, RenderTexture rt, int w, int h, string path)
        {
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            ShotSidecar.WritePng(path, tex.EncodeToPNG());
            Debug.Log("[BenchPreview] wrote " + path);
            Object.DestroyImmediate(tex);
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            MenuKit.ScreenSizeOverride = Vector2.zero;
        }

        /// <summary>Flood the geometric pad graph from the first control and
        /// name anything it never reaches — see LifeHomePreview.CheckNavReach,
        /// which this is, without a tab strip to join.</summary>
        static void CheckReach(Transform root, string where)
        {
            var rows = MenuNav.Collect(root);
            if (rows.Count == 0) { Debug.LogError("[BenchPreview] " + where + " nav: NO CONTROLS"); return; }
            if (!MenuNav.RectsResolved(rows))
            {
                Debug.LogError("[BenchPreview] " + where + " nav: rects unresolved, NOT CHECKED");
                return;
            }
            MenuNav.Grid(rows);

            var seen = new HashSet<Selectable>();
            var queue = new Queue<Selectable>();
            seen.Add(rows[0]); queue.Enqueue(rows[0]);
            while (queue.Count > 0)
            {
                var nav = queue.Dequeue().navigation;
                foreach (var next in new[] { nav.selectOnUp, nav.selectOnDown,
                                             nav.selectOnLeft, nav.selectOnRight })
                    if (next != null && seen.Add(next)) queue.Enqueue(next);
            }
            var lost = new List<string>();
            foreach (var s in rows) if (!seen.Contains(s)) lost.Add(s.name);
            if (lost.Count > 0)
                Debug.LogError("[BenchPreview] " + where + " nav: UNREACHABLE BY PAD — " +
                               string.Join(", ", lost));
            else
                Debug.Log("[BenchPreview] " + where + " nav: all " + rows.Count + " controls reachable");
        }

        /// <summary>
        /// Does any caption run out of the button it is written on?
        ///
        /// MenuKit text OVERFLOWS rather than clips, so a line one word too
        /// long is drawn across the neighbouring cell — legible in neither.
        /// preferredWidth is the width the text WANTS; compared with the rect
        /// it was given, per aspect, this is the check that the 46-character
        /// clip on an effect line is actually the right number.
        /// </summary>
        static void CheckOverflow(Transform root, string where)
        {
            int bad = 0; string first = null;
            foreach (var b in root.GetComponentsInChildren<Button>(false))
            {
                var t = b.GetComponentInChildren<Text>();
                if (t == null) continue;
                // (wet-look-1217) a caption cut short with an ellipsis is a clip too, however well it fits
                if (t.text != null && (t.text.EndsWith("…") || t.text.EndsWith("...")))
                {
                    bad++;
                    if (first == null) first = b.name + " cut to \"" + t.text + "\"";
                    continue;
                }
                float room = ((RectTransform)t.transform).rect.width;
                if (room <= 1f || t.preferredWidth <= room + 0.5f) continue;
                bad++;
                if (first == null)
                    first = b.name + " wants " + t.preferredWidth.ToString("0") + " in " + room.ToString("0");
            }
            if (bad > 0)
                Debug.LogError("[BenchPreview] " + where + " TEXT OVERFLOWS its button on " + bad +
                               " control(s) — first: " + first);
            else Debug.Log("[BenchPreview] " + where + " every caption fits its button");
        }
    }
}
