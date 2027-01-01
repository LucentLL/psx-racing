using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND MENUS-1222's pictures and numbers (EDITOR, outside play mode): THE JOB, BILLS and every card behind them,
    /// CHANGE PLATE, an event's page and the race pages with the NOW card, the plate on the menu cars; then the sweep of
    /// every page the house menu can open (CaptureNoScroll3) with the pages counted.
    ///   PSX_MENU_PART = changed | sweep | before (comma list; before = the sweep at the owner's window with the old
    ///   phone-size column, LAB "deskmenus" off) -> Screenshots/menus1222, PSXRacing_menus1222.txt
    /// </summary>
    public static partial class HomePcPreview
    {
        static readonly (string name, int w, int h)[] M1222Sizes = { ("4k", 3840, 2160), ("1080", 1920, 1080), ("phone", 2400, 1080) };
        static readonly (string name, int w, int h)[] M1222Sweep = { ("1080", 1920, 1080), ("phone", 2400, 1080) };
        static readonly (string name, int w, int h)[] M1222His = { ("his", 1920, 1027) };
        static readonly StringBuilder m1222 = new StringBuilder();
        static readonly Dictionary<string, string> m1222Pages = new Dictionary<string, string>();

        static void M1222Log(string s)
        {
            m1222.AppendLine(s);
            Debug.Log("[Menus1222] " + s);
            File.WriteAllText(Path.Combine(shotsRoot ?? Directory.GetParent(Application.dataPath).FullName, "PSXRacing_menus1222.txt"), m1222.ToString());
        }

        public static void CaptureMenus1222()
        {
            string part = System.Environment.GetEnvironmentVariable("PSX_MENU_PART") ?? "changed";
            string root = Directory.GetParent(Application.dataPath).FullName;
            m1222.Clear();
            bool deskWas = MenuKit.DesktopColumn;
            Application.logMessageReceived += M1222Hear;
            try
            {
                if (part.Contains("changed")) M1222Changed(Path.Combine(root, "Screenshots", "menus1222"));
                if (part.Contains("shells")) M1222Shells(Path.Combine(root, "Screenshots", "menus1222"));
                if (part.Contains("sweep")) M1222SweepAll("AFTER", M1222Sweep);
                if (part.Contains("before")) { MenuKit.DesktopColumn = false; M1222SweepAll("OLD COLUMN", M1222His); }
            }
            finally
            {
                MenuKit.DesktopColumn = deskWas;
                Application.logMessageReceived -= M1222Hear;
                sweepSizes = null; sweepProbe = null;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                RaceHandoff.ClearAll();
            }
            M1222Log("DONE");
        }

        /// <summary>The page checks' own complaints (clipped text, unreachable controls), in this round's log as well.</summary>
        static void M1222Hear(string msg, string stack, LogType type)
        {
            if (msg.StartsWith("[Menus1222]")) return;
            if (msg.Contains("] CLIP ") || msg.Contains("UNREACHABLE") || msg.Contains("THREW") || type == LogType.Exception)
            { m1222.AppendLine("  ! " + msg); }
        }

        /// <summary>How many pages the pager cut, and how far down the page's lowest thing stands (1 = the foot of the screen).</summary>
        static void M1222Probe(LifeHomeScreen screen, string where)
        {
            const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            int pages = (int)typeof(LifeHomeScreen).GetField("pagerPages", Any).GetValue(screen);
            var body = typeof(LifeHomeScreen).GetField("body", Any).GetValue(screen) as RectTransform;
            float bodyH = (float)typeof(LifeHomeScreen).GetProperty("BodyH", Any).GetValue(null);
            float low = 0f;
            if (body != null)
                foreach (RectTransform rt in body)
                    if (rt.gameObject.activeSelf && rt.anchorMin.y > 0.99f && rt.anchorMax.y > 0.99f)
                        low = Mathf.Min(low, rt.anchoredPosition.y - rt.sizeDelta.y * rt.pivot.y);
            int cut = where.LastIndexOf('/');
            string page = where.Substring(0, cut), size = where.Substring(cut + 1);
            FpsOverlay.PhoneForTools = size == "phone";
            string fps = FpsPlaceCheck.Touches();
            if (fps != null) m1222.AppendLine("  ! " + where + " stands where the FPS line does: " + fps);
            // PSX_MENU_FPS=1: the line itself in every picture, to judge how it reads
            if (System.Environment.GetEnvironmentVariable("PSX_MENU_FPS") == "1") FpsPlaceCheck.Stage(GameObject.Find("PreviewCam")?.GetComponent<Camera>());
            FpsOverlay.PhoneForTools = null;
            m1222Pages.TryGetValue(page, out string was);
            m1222Pages[page] = (was == null ? "" : was + "  ") + size + " " + pages + "p " + Mathf.RoundToInt(-low / bodyH * 100f) + "%";
            // the car turned round, as a drag turns it: its plate
            if (page.EndsWith("_rear"))
                foreach (var v in Object.FindObjectsByType<CarViewer>())
                    typeof(CarViewer).GetField("yaw", Any).SetValue(v, 25f);
        }

        static void M1222SweepAll(string head, (string name, int w, int h)[] sizes)
        {
            m1222Pages.Clear();
            sweepSizes = sizes;
            sweepProbe = M1222Probe;
            try { CaptureNoScroll3(); }
            finally { sweepSizes = null; sweepProbe = null; }
            M1222Log("==== SWEEP " + head + " ====   (pages, and how full the page in view is)");
            foreach (var kv in m1222Pages) M1222Log("  " + kv.Key.PadRight(44) + kv.Value);
        }

        /// <summary>MY CARS with a car on each of the evening's new shells, front and back, at 1080
        /// (PSX_MENU_SHELLS = other shell keys): a sheet on the wrong shell shows here at once.</summary>
        static void M1222Shells(string outDir)
        {
            Directory.CreateDirectory(outDir);
            string list = System.Environment.GetEnvironmentVariable("PSX_MENU_SHELLS");
            if (string.IsNullOrEmpty(list))
                list = "gt_coupe_92,lux_coupe_97,gt_liftback_88,midship_coupe,flatsix_coupe,flatsix_coupe_87,rx7_fd_93,rx7_fd_99,rx7_fd_nowing,sedan_98";
            bool menuWas = HomeMenu.On;
            HomeMenu.On = true;
            m1222Pages.Clear();
            try
            {
                foreach (var key in list.Split(','))
                {
                    var spec = CarCatalog.All.FirstOrDefault(c => !c.IsRaceCar && !c.IsRallyCar && CarModelLibrary.KeyFor(c) == key)
                            ?? CarCatalog.All.FirstOrDefault(c => CarModelLibrary.KeyFor(c) == key);
                    if (spec == null) { M1222Log("  " + key.PadRight(20) + "no car of the catalog wears it"); continue; }
                    var s = M1222Career(1);
                    var car = CarMarket.MakeOwnedCar(s, spec, 90, 20000f, spec.price);
                    if (!s.cars.Contains(car)) s.cars.Add(car);
                    foreach (var back in new[] { "", "_rear" })
                    {
                        Duty.lastNotice = null; Places.lastHeard = null;
                        try
                        {
                            LifeHomePreview.Shoot(outDir, "shell_" + key + back, "garage", sizes: new[] { ("1080", 1920, 1080) },
                                                  fields: new (string, object)[] { ("garageShowId", car.id) }, probe: M1222Probe);
                        }
                        catch (System.Exception ex) { M1222Log("THREW shell_" + key + back + ": " + (ex.InnerException ?? ex)); }
                    }
                    M1222Log("  " + key.PadRight(20) + spec.id);
                }
            }
            finally { HomeMenu.On = menuWas; }
        }

        static int M1222Day(int from, int col)
        {
            for (int d = from; d < from + 8; d++) if (LifeRules.WeekCol(d) == col) return d;
            return from;
        }

        /// <summary>The owner's kind of career: seven cars, two of them on loans, a hospital bill on a plan, a full month behind it.</summary>
        static LifeState M1222Career(int cars)
        {
            var s = Computer2Career(true);
            s.healthPlan = "standard"; s.healthAsked = true;
            s.housingType = "house3g";
            s.monthlyHousingCost = Room.RentOf("house3g");
            int added = 1;
            foreach (var c in CarCatalog.All)
            {
                if (added >= cars) break;
                if (c.IsRaceCar || c.IsRallyCar || PSXRacing.OnFoot.CarShell.DefFor(c) == null || s.cars.Exists(o => o.specId == c.id)) continue;
                var more = CarMarket.MakeOwnedCar(s, c, 70 + added * 3, 20000f + added * 9000f, c.price);
                more.fuel = 60f + added * 4f;
                if (!s.cars.Contains(more)) s.cars.Add(more);
                added++;
            }
            s.money = 6420;
            s.pendingSalary = 288;
            s.creditScore = 688;
            s.calendarLog.Add("JAN 1: bills paid — $1,012");
            return s;
        }

        static readonly string[] M1222In4K = { "bills", "job_now", "plate", "carmenu", "event_now", "main", "service", "viewing" };

        delegate void M1222Page(string label, string tab, params (string, object)[] f);

        static void M1222Sales(LifeState s, M1222Page P)
        {
            var car = s.ActiveCar;
            s.dutyFrom = s.jobFrom = Duty.Ord(s.day + 40, 0);
            s.slotIndex = LifeRules.MorningSlot;
            s.money = 6420;
            P("main", "main");
            P("mycars", "garage");
            P("mycars_list", "garage", ("garageList", true));
            P("inventory", "inventory");
            P("stored_parts_none", "parts");
            P("options", "options");
            if (s.newspaper.Count > 0) P("advert", "buy", ("buyTarget", s.newspaper[0]));
            P("rivals", "rivals");
            {
                var was = s.blChallenge;
                s.blChallenge = new RankChallenge();
                if (Blacklist.ChallengeDown(s) == null) Blacklist.ChallengeUp(s);   // (nobody under the last name)
                s.blChallenge.themLegs = 1;   // in a call-out, and a race down
                P("rivals_called_out", "rivals");
                s.blChallenge = was;
            }
            P("toolbox", "toolbox", ("garageCarId", car.id));
            P("specs", "specs", ("garageCarId", car.id));
            P("paint", "paint", ("garageCarId", car.id));
            P("service", "service", ("garageCarId", car.id));
            P("classifieds", "market", ("phoneDoor", "market"));
            P("events_list", "events");
            P("events_street", "events", ("evList", "street"));
            P("events_results", "events", ("evList", "results"));
            P("events_board", "computer", ("pcView", "site"), ("pcPlace", Places.BoardId));

            // parts and wheels in store, an advert running with an offer on it
            int n = 0;
            foreach (var yp in s.junkyard) if (n++ < 9) Spares.Shelve(s, yp, car.specId, "THE YARD'S RACK", 90 + n * 10);
            foreach (var oc in s.cars) { var sp = CarCatalog.Get(oc.specId); if (sp != null) s.wheelRack.Add(WheelSets.Current(oc, sp)); }
            CarMarket.ListForSale(s, s.cars[2]);
            CarMarket.ListForSale(s, s.cars[3]);
            if (s.carAds.Count > 1) { s.carAds[1].offerAmount = s.carAds[1].askPrice - 300; s.carAds[0].daysListed = 4; }
            P("inventory_full", "inventory");
            P("stored_parts", "parts");
            P("stored_wheels", "wheels");
            P("service_own_part", "service", ("garageCarId", car.id));
            P("service_spares", "service", ("garageCarId", car.id), ("serviceView", "spares"));
            var second = s.cars[1];
            if (HomeCalls.Tow(s, second, "mechanic") == null)
            {
                P("service_from_home", "service", ("garageCarId", second.id));
                HomeCalls.TaxiToPlace(s, Places.ById("mechanic"), "service");
                P("service_counter", "service", ("garageCarId", second.id));
                P("service_tools", "service", ("garageCarId", second.id), ("serviceView", "tools"));
                // a crash on the mechanic's bill: the claim's two ways
                var crash = new CarFault
                {
                    id = "panel_damage", label = "Crumpled front end", hidden = false, diagnosed = true, stat = "hp",
                    cost = 1900, days = 3, add = 25, cause = FaultCause.Impact, hitId = 41,
                };
                var cover = second.insCover;
                second.faults.Add(crash);
                second.insCover = Insurance.Full;
                P("claim", "claim", ("claimCarId", second.id), ("claimFaultId", crash.id), ("claimVenue", (int)FaultCatalog.Venue.Mechanic), ("claimBack", "service"));
                P("service_crash", "service", ("garageCarId", second.id));
                second.faults.Remove(crash);
                second.insCover = cover;
                HomeCalls.TaxiVisitOrd = -1;
                second.standAt = "";
            }

            // a car in the paper: just arrived, walked round and driven, the ten answers, the hand on the door
            if (s.newspaper.Count > 0)
            {
                var worst = s.newspaper[0];
                foreach (var l in s.newspaper) if (l.cond < worst.cond) worst = l;
                var v = Viewings.Open(s, worst, "paper");
                s.activeViewing = v.key;
                P("viewing_new", "viewing");
                foreach (var k in new[] { "valve_cover_gasket", "oil_leak", "timing_belt", "alignment" })
                {
                    var f = FaultCatalog.MakeById(k, "jpn");
                    if (f == null) continue;
                    f.hidden = false;
                    v.car.faults.Add(f);
                }
                Viewings.LookOver(s, v);
                v.testDrove = true; v.driveDay = s.day; v.leverage = 1;
                v.offerPrice = Mathf.RoundToInt(v.askPrice * 0.88f);
                P("viewing", "viewing");
                P("viewing_felt", "viewing", ("viewFelt", v.key));
                P("viewing_leave", "viewing", ("walkAwayArmed", v.key));
                P("classifieds_open", "market", ("phoneDoor", "market"));
                // GET UNDER IT: a find there, and what the seller takes off for it
                var sub = Workbench.SubOf("ball_joint", out var comp);
                var bad = FaultCatalog.MakeById("ball_joint", "jpn");
                bad.hidden = true;
                v.car.faults.RemoveAll(f => f.hidden);   // (the picture's own find only)
                v.car.faults.Add(bad);
                v.offerPrice = Viewings.Reprice(v);
                if (!s.tools.Contains(Toolbox.Jack)) s.tools.Add(Toolbox.Jack);
                Toolbox.SetRaise(s, v.car, Toolbox.Raise.Stands);
                Inspection.Enter(s, v.car);
                var dice = Workbench.D100; var slip = Workbench.Slip;
                Workbench.D100 = () => 1; Workbench.Slip = () => 0.99f;
                try
                {
                    var roll = Workbench.DoCheck(s, v.car, comp, sub);
                    M1222Log("  viewing_under: " + roll.outcome + ", " + roll.priceOff + " off, to " + v.offerPrice);
                    P("viewing_under", "inspect", ("inspectCarId", v.car.id), ("benchCarId", v.car.id), ("inspectComp", comp), ("benchSubKey", sub.key), ("benchRoll", roll));
                }
                finally { Workbench.D100 = dice; Workbench.Slip = slip; }
                P("viewing_after_under", "viewing");
                s.activeViewing = "";
            }
            // the same on the dealer's lot, with the player's car appraised for part exchange
            if (s.dealerLot.Count > 0)
            {
                s.money = 60000;
                Room.Appraise(s, car);
                var v = Viewings.Open(s, s.dealerLot[0], "lot");
                s.activeViewing = v.key;
                P("viewing_lot_trade", "viewing");
                s.activeViewing = "";
            }
        }

        static void M1222Changed(string outDir)
        {
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            string only = System.Environment.GetEnvironmentVariable("PSX_MENU_ONLY");   // a re-check of some pages
            string skip = System.Environment.GetEnvironmentVariable("PSX_MENU_SKIP");
            var sizes = M1222Sizes;
            if (System.Environment.GetEnvironmentVariable("PSX_MENU_SMALL") == "1") sizes = M1222Sweep;
            if (surveySizes != null) sizes = surveySizes;
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline;
            HomeMenu.On = true;
            LifeHomeScreen.PcOnline = true;
            m1222Pages.Clear();
            void P(string label, string tab, params (string, object)[] f)
            {
                if (!string.IsNullOrEmpty(only) && !System.Array.Exists(only.Split(','), o => label.Contains(o))) return;
                if (!string.IsNullOrEmpty(skip) && System.Array.Exists(skip.Split(','), o => label == o)) return;
                Duty.lastNotice = null; Places.lastHeard = null;
                // (a 4K screen has the 1080p one's shape, so the same layout: a few pages at 4K are enough)
                var at = sizes == M1222Sizes && System.Array.IndexOf(M1222In4K, label) < 0 ? M1222Sweep : sizes;
                try { LifeHomePreview.Shoot(outDir, label, tab, sizes: at, fields: f, probe: (sc, w) => { Overlaps(sc, w); M1222Probe(sc, w); }); }
                catch (System.Exception ex) { M1222Log("THREW " + label + ": " + (ex.InnerException ?? ex)); }
            }
            try
            {
                // ---- a new career ----
                var s = Computer2Career(false);
                P("bills_new", "bills");
                P("job_new", "jobs");

                // ---- the owner's kind of career ----
                s = M1222Career(7);
                var a = s.ActiveCar;
                int mon = M1222Day(s.day + 7, 1);
                s.dutyFrom = s.jobFrom = Duty.Ord(mon - 8, 0);
                s.day = mon + 1; s.slotIndex = LifeRules.MorningSlot;   // TUE morning, the shift later today
                P("bills", "bills");
                P("bills_ins", "bills", ("billsView", "ins"));
                P("bills_rent", "bills", ("billsView", "rent"));
                P("bills_bank", "bills", ("billsView", "bank"));
                P("bills_plans_none", "bills", ("billsView", "plans"));
                if (s.cars.Count > 2)
                {
                    s.carLoans.Add(new CarLoan { carId = s.cars[1].id, principal = 7200, monthlyPayment = 236, monthsRemaining = 31, apr = 0.105f });
                    s.carLoans.Add(new CarLoan { carId = s.cars[2].id, principal = 4100, monthlyPayment = 141, monthsRemaining = 22, apr = 0.12f });
                    s.bankLoans.Add(new BankLoan { principal = 1900, monthlyPayment = 159, monthsRemaining = 9 });
                }
                int dayWas = s.day, moneyWas = s.money;
                s.day += LifeRules.DaysInMonth(s.day) - LifeRules.DayOfMonth(s.day) - 2;   // three days before the 1st, and short
                s.money = 640; s.missedPayments = 1; s.creditScore = 612;
                s.calendarLog.Add("FEB 1: MISSED BILLS ($1,391) — strike 1");
                P("bills_short", "bills");
                P("bills_loans", "bills", ("billsView", "loans"));
                P("bills_bank_short", "bills", ("billsView", "bank"));
                s.day = dayWas; s.money = moneyWas;
                P("job_later_today", "jobs");
                P("job_rules", "jobs", ("jobView", "rules"));
                P("job_health", "jobs", ("jobView", "health"));
                s.slotIndex = LifeRules.AfternoonSlot;
                P("job_now", "jobs");
                float fuel = a.fuel;
                foreach (var c in s.cars) c.fuel = 2f;
                P("job_walk", "jobs");
                foreach (var c in s.cars) c.fuel = 60f;
                a.fuel = fuel;
                s.laidOff = true; s.layoffDay = s.day - 3;
                P("job_laid_off", "jobs");
                s.callBackOffered = true;
                P("job_called_back", "jobs");
                s.laidOff = s.callBackOffered = false;
                s.healthAsked = false; s.healthPlan = "";
                P("job_health_pick", "jobs", ("jobView", "health"));
                s.healthAsked = true; s.healthPlan = "standard";

                // ---- the plate ----
                a.plate = "PSX RACE";
                P("plate", "plate", ("garageCarId", a.id));
                P("carmenu", "carmenu", ("garageCarId", a.id));
                P("carmenu_rear", "carmenu", ("garageCarId", a.id));
                var sick = s.cars[s.cars.Count - 1];
                foreach (var k in new[] { "valve_cover_gasket", "oil_leak", "timing_belt", "alignment", "cooling_fail" })
                {
                    var f = FaultCatalog.MakeById(k, "jpn");
                    if (f == null) continue;
                    f.hidden = false;
                    sick.faults.Add(f);
                }
                P("carmenu_faults", "carmenu", ("garageCarId", sick.id));
                P("repairs_home", "repairs", ("garageCarId", sick.id));
                // the same faults with nobody having looked: the page must read as if there were none
                foreach (var f in sick.faults) f.hidden = true;
                CoolingModel.Seed(sick, 80f);
                P("carmenu_unfound", "carmenu", ("garageCarId", sick.id));
                sick.faults.Clear();
                CoolingModel.Seed(sick, 80f);

                // ---- the race pages ----
                s.slotIndex = LifeRules.MorningSlot;
                P("race_pick", "prerace");
                LifeRules.Book(s, s.day, s.slotIndex, s.trackIndex, false, -1, -1);
                P("race_booked", "prerace");
                LifeRules.Unbook(s, s.day);
                P("drive", "drive");
                var jp = Clubs.ById("japanese");
                Clubs.Join(s, jp);
                for (int d = s.day; d < s.day + 8; d++)
                    if (jp.RaceOn(d)) { s.day = d; s.slotIndex = jp.raceSlot; break; }
                P("race_club", "prerace");
                P("club_japanese", "club", ("clubView", "japanese"));
                for (int d = s.day; d < s.day + 8; d++)
                    if (jp.MeetOn(d)) { s.day = d; s.slotIndex = jp.meetSlot; break; }
                P("club_meet_now", "club", ("clubView", "japanese"));
                P("clubs", "club", ("clubView", ""));

                // ---- the sweep's pages: the hub, the mechanic, the classifieds, a car for sale, the inventory ----
                M1222Sales(s, P);

                // ---- an event: open, signed up, on now, on now in the wrong car ----
                s = Computer2Career(true);
                var ev = Events.ById("rookie");
                P("event_open", "events", ("evView", "rookie"));
                // the same on the computer: this window, a phone, and the modelled PC's own screen
                void Site(string label, string id)
                {
                    var f = new (string, object)[] { ("pcView", "site"), ("pcPlace", id), ("pcFromBoard", true) };
                    P(label, "computer", f);
                    bool modelWas = PcModel.On, layoutWas = PcModel.LayoutOnly;
                    PcModel.On = true; PcModel.LayoutOnly = true;
                    try { sizes = CrtSizes; P(label + "_crt", "computer", f); }
                    finally { PcModel.On = modelWas; PcModel.LayoutOnly = layoutWas; sizes = surveySizes ?? (System.Environment.GetEnvironmentVariable("PSX_MENU_SMALL") == "1" ? M1222Sweep : M1222Sizes); }
                }
                Site("event_site_open", "event:rookie");
                Site("event_site_three", "event:frcup");
                Events.SignUp(s, ev, out _);
                P("event_signed", "events", ("evView", "rookie"));
                Site("event_site_signed", "event:rookie");
                Site("event_site_board", Places.BoardId);
                P("pc_desktop", "computer", ("pcView", "desktop"));
                P("pc_map", "computer", ("pcView", "map"));
                P("pc_ranks", "computer", ("pcView", "ranks"));
                P("pc_site", "computer", ("pcView", "site"), ("pcPlace", "mechanic"));
                var due = Events.ActiveEntry(s, ev);
                if (due != null)
                {
                    s.day = Events.RaceDay(ev, due.edition, 0); s.slotIndex = Events.RaceSlot(ev, 0);
                    s.dutyFrom = s.jobFrom = Duty.Ord(s.day + 30, 0);
                    P("event_now", "events", ("evView", "rookie"));
                    P("event_now_site", "computer", ("pcView", "site"), ("pcPlace", "event:rookie"), ("pcFromBoard", true));
                    P("race_event", "prerace");
                    foreach (var c in Clubs.All)
                        if (c.RaceOn(s.day) && c.raceSlot == s.slotIndex) { Clubs.Join(s, c); s.dutyFrom = 0; P("race_event_clash", "prerace", ("evOverClubOrd", Duty.NowOrd(s))); s.dutyFrom = Duty.Ord(s.day + 30, 0); Clubs.Leave(s, c); break; }
                    foreach (var c in CarCatalog.All)
                        if (!c.IsRaceCar && CarSpec.ToHp(c.hp) > 300 && PSXRacing.OnFoot.CarShell.DefFor(c) != null)
                        {
                            var big = CarMarket.MakeOwnedCar(s, c, 88, 9000f, c.price);
                            if (!s.cars.Contains(big)) s.cars.Add(big);
                            s.activeCar = big.id;
                            break;
                        }
                    P("event_now_wrong_car", "events", ("evView", "rookie"));
                }
                P("dealer", "dealer", ("phoneDoor", "dealer"));
            }
            finally
            {
                HomeMenu.On = menuWas;
                LifeHomeScreen.PcOnline = onlineWas;
            }
            M1222Log("==== CHANGED PAGES ====   (pages, and how full)");
            foreach (var kv in m1222Pages) M1222Log("  " + kv.Key.PadRight(28) + kv.Value);
        }
    }
}
