using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE HOUSE MENU's pictures (2026-12-13): the new tab strip on MAIN, the
    /// INVENTORY page, the COMPUTER (the dial-up, the city map, a web page of
    /// each kind) and the PHONE (the list, a call from a web page, an event
    /// sign-up), then the calendar with the booking the phone made - at a wide
    /// phone, 16:9, 4:3 and the owner's 2000x1077 window. Every picture logs
    /// its clipped text and pad reach (LifeHomePreview's reports) and its
    /// control overlaps (NavScrollPreview's check).
    ///   menu: PSX Racing/Preview House Menu -> Screenshots/homepc
    /// </summary>
    public static partial class HomePcPreview
    {
        static readonly (string name, int w, int h)[] Sizes =
        {
            ("phone_wide", 1998, 891),
            ("landscape_16x9", 1280, 720),
            ("tablet_4x3", 1024, 768),
            ("owner_2000x1077", 2000, 1077),
        };

        static int fails;
        static void Fail(string s) { fails++; Debug.LogError("[HomePcPreview] FAIL " + s); }

        static void Overlaps(LifeHomeScreen screen, string where)
        {
            var body = typeof(LifeHomeScreen).GetField("body", BindingFlags.NonPublic | BindingFlags.Instance)
                ?.GetValue(screen) as RectTransform;
            if (body == null) { Fail(where + " no body"); return; }
            if (NavScrollPreview.ReportControlOverlap(body.root, where) > 0) Fail(where + " a control or text over a control");
            // THE OWNER'S RULE (2026-12-13, round COMPUTER 2): no control off screen with the page at rest.
            // Every picture this tool takes is held to it (HomePcPreview.Computer2.cs); a page shot scrolled
            // (its name ends _end) is the same page again and is not counted twice.
            if (!where.Contains("_end/") && NoScroll(screen, where) > 0) Fail(where + " a control off screen at rest (the no-scroll rule)");
        }

        static void Shoot(string outDir, string label, string tab, (string, object)[] fields = null, float scrollTo = 1f) =>
            LifeHomePreview.Shoot(outDir, label, tab, scrollTo: scrollTo, sizes: Sizes, fields: fields, probe: Overlaps);

        [MenuItem("PSX Racing/Preview House Menu")]
        public static void Capture()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Path.Combine(root, "Screenshots", "homepc");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            fails = 0;
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline;
            try
            {
                HomeMenu.On = true;
                LifeSimManager.DeleteSave();
                LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
                var s = LifeSimManager.State;
                CarSpec spec = null;
                foreach (var c in CarCatalog.All)
                    if (!c.IsRaceCar && !c.IsRallyCar && c.origin == "jpn" && CarSpec.ToHp(c.hp) <= 170 &&
                        PSXRacing.OnFoot.CarShell.DefFor(c) != null) { spec = c; break; }
                if (spec == null) { Fail("no car"); return; }
                s.cars.Clear();
                var car = CarMarket.MakeOwnedCar(s, spec, 92, 3000f, spec.price);
                car.fuel = 95f;
                s.activeCar = car.id;
                s.money = 9000;
                s.racingRep = 12f;
                s.blInvited = false;
                Junkyard.RefreshStock(s);
                CarMarket.RefreshListings(s);
                CarMarket.RefreshLot(s);
                var jp = Clubs.ById("japanese");
                Clubs.Invite(s, jp, "preview");
                Places.Learn(s, Clubs.ById("american"), "preview");
                Events.Post(s, 1, "US74 R1: BUCK (AMERICAN) WINS");
                Clubs.Post(s, 1, "JAPANESE CLUB: KENJI TAKES THE BOARD");
                Duty.lastNotice = null;
                Places.lastHeard = null;
                LifeSimManager.Save();
                Debug.Log("[HomePcPreview] career: " + car.displayName + ", knows " + Places.Known(s).Count + " places");

                // ---- the house menu's strip, and the inventory ----
                LifeHomePreview.Shoot(outDir, "house_main", "main", mustFit: true, sizes: Sizes, probe: Overlaps);
                Shoot(outDir, "house_inventory", "inventory");
                Shoot(outDir, "house_mycars", "garage");
                Shoot(outDir, "house_mycars_end", "garage", null, 0f);
                // The old tabs (the switch OFF) on the same career at the same moment: the OLD side of the sheets.
                HomeMenu.On = false;
                LifeHomePreview.Shoot(outDir, "old_main_switch_off", "main", mustFit: true, sizes: Sizes, probe: Overlaps);
                LifeHomePreview.Shoot(outDir, "old_mycars_switch_off", "garage", sizes: Sizes, probe: Overlaps);
                LifeHomePreview.Shoot(outDir, "old_mycars_switch_off_end", "garage", scrollTo: 0f, sizes: Sizes, probe: Overlaps);
                LifeHomePreview.Shoot(outDir, "old_news_switch_off", "news", sizes: Sizes, probe: Overlaps);
                HomeMenu.On = true;

                // ---- the computer ----
                LifeHomeScreen.PcOnline = false;
                Shoot(outDir, "pc_dial", "computer", new (string, object)[] { ("pcDialStep", 1) });
                LifeHomeScreen.PcOnline = true;
                Shoot(outDir, "pc_map", "computer", new (string, object)[] { ("pcView", "map") });
                Shoot(outDir, "pc_map_end", "computer", new (string, object)[] { ("pcView", "map") }, scrollTo: 0f);
                s.racingRep = 100f;   // every cup open, so the board's pages show their SIGN UP
                foreach (var id in new[] { "junkyard", "dealer", "herald", "mechanic", "paint", "tow", "taxi", "club:japanese",
                                           Places.BoardId, "event:rookie", "event:eucup" })
                {
                    string tag = id.Replace(":", "_");
                    Shoot(outDir, "pc_site_" + tag, "computer", new (string, object)[] { ("pcView", "site"), ("pcPlace", id) });
                    Shoot(outDir, "pc_site_" + tag + "_end", "computer",
                        new (string, object)[] { ("pcView", "site"), ("pcPlace", id) }, scrollTo: 0f);
                }

                // ---- the phone ----
                Shoot(outDir, "phone_list", "phone");
                Shoot(outDir, "phone_list_end", "phone", scrollTo: 0f);
                Shoot(outDir, "phone_junkyard_from_web", "phone",
                    new (string, object)[] { ("phonePlace", "junkyard"), ("phoneFrom", "computer") });
                Shoot(outDir, "phone_mechanic", "phone", new (string, object)[] { ("phonePlace", "mechanic") });
                Shoot(outDir, "phone_herald", "phone", new (string, object)[] { ("phonePlace", "herald") });
                Shoot(outDir, "phone_club_invited", "phone", new (string, object)[] { ("phonePlace", "club:japanese") });
                Shoot(outDir, "phone_dealer", "phone", new (string, object)[] { ("phonePlace", "dealer") });
                // The tow truck and the taxi (HomeCalls), and the counters as the cab leaves the player at them.
                Shoot(outDir, "phone_tow", "phone", new (string, object)[] { ("phonePlace", "tow") });
                Shoot(outDir, "phone_taxi", "phone", new (string, object)[] { ("phonePlace", "taxi") });
                HomeCalls.TaxiVisitOrd = Duty.NowOrd(s);
                Shoot(outDir, "dealer_by_taxi", "dealer", new (string, object)[] { ("phoneDoor", "dealer") });
                Shoot(outDir, "yard_by_taxi", "junkyard", new (string, object)[] { ("phoneDoor", "junkyard") });
                HomeCalls.TaxiVisitOrd = -1;
                // The paper's advert at home: a visit to arrange, no till.
                if (s.newspaper.Count > 0)
                    Shoot(outDir, "advert_at_home", "buy", new (string, object)[] { ("buyTarget", s.newspaper[0]), ("phoneDoor", "market") });

                // ---- the two pop-ups ----
                Shoot(outDir, "popup_no_eligible_car", "computer",
                    new (string, object)[] { ("pcView", "site"), ("pcPlace", "event:eucup"), ("popupPreviewEvent", "eucup") });
                Events.lostCarNotices.Clear();
                foreach (var size in Sizes)
                {
                    Events.lostCarNotices.Add("You no longer have an eligible car for the ROOKIE CUP on " +
                                              Events.WhenLine(Events.ById("rookie"), 0, 0) + ". It takes: " + Events.RuleWords(Events.ById("rookie")) +
                                              ". The entry stands: without a car it takes that day, it is a no-show.");
                    LifeHomePreview.Shoot(outDir, "popup_lost_eligible_car", "main", sizes: new[] { size }, probe: Overlaps);
                }
                Events.lostCarNotices.Clear();

                // ---- a sign-up on the event's page, and the calendar that has it ----
                bool ok = Events.SignUp(s, Events.ById("rookie"), out string line);
                Debug.Log("[HomePcPreview] sign-up, as the page's button does it: " + ok + " - " + line);
                if (!ok) Fail("the ROOKIE CUP sign-up was refused: " + line);
                Duty.lastNotice = null;
                LifeSimManager.Save();
                Shoot(outDir, "pc_site_event_rookie_signed", "computer", new (string, object)[] { ("pcView", "site"), ("pcPlace", "event:rookie") });
                Shoot(outDir, "pc_site_events_signed", "computer", new (string, object)[] { ("pcView", "site"), ("pcPlace", Places.BoardId) });
                LifeHomePreview.Shoot(outDir, "calendar_week_after_signup", "main", calView: "Week", sizes: Sizes, probe: Overlaps);

                // ---- THE SHOPS (round SHOPS, v32): the counter, the tow both ways, the insurer ----
                var gc = new (string, object)[] { ("garageCarId", car.id) };
                // OLD side: the switch OFF, the mechanic and the paint shop take the money at home.
                HomeMenu.On = false;
                LifeHomePreview.Shoot(outDir, "shops_old_service_at_home", "service", sizes: Sizes, fields: gc, probe: Overlaps);
                LifeHomePreview.Shoot(outDir, "shops_old_paint_at_home", "paint", sizes: Sizes, fields: gc, probe: Overlaps);
                HomeMenu.On = true;
                Shoot(outDir, "shops_service_at_home", "service", gc);
                Shoot(outDir, "shops_service_at_home_end", "service", gc, scrollTo: 0f);
                Shoot(outDir, "shops_paint_at_home", "paint", gc);
                Shoot(outDir, "shops_paint_at_home_end", "paint", gc, scrollTo: 0f);
                Shoot(outDir, "shops_carmenu_at_home", "carmenu", gc);
                Shoot(outDir, "shops_pc_site_insurer", "computer", new (string, object)[] { ("pcView", "site"), ("pcPlace", "insurer") });
                car.insCover = Insurance.Liability;
                Shoot(outDir, "shops_phone_insurer_not_covered", "phone", new (string, object)[] { ("phonePlace", "insurer") });
                car.insCover = Insurance.Full;
                Shoot(outDir, "shops_phone_insurer_covered", "phone", new (string, object)[] { ("phonePlace", "insurer") });
                // Towed to the mechanic: MY CARS says where; the phone offers it home; the cab to the counter.
                string towErr = HomeCalls.Tow(s, car, "mechanic");
                if (towErr != null) Fail("the tow to the mechanic was refused: " + towErr);
                LifeSimManager.Save();
                Shoot(outDir, "shops_mycars_car_at_mechanic", "garage");
                Shoot(outDir, "shops_service_car_at_mechanic", "service", gc);
                Shoot(outDir, "shops_phone_tow_car_at_mechanic", "phone", new (string, object)[] { ("phonePlace", "tow"), ("towCarId", car.id) });
                HomeCalls.TaxiToPlace(s, Places.ById("mechanic"), "service");
                Shoot(outDir, "shops_service_at_counter", "service", gc);
                Shoot(outDir, "shops_service_at_counter_end", "service", gc, scrollTo: 0f);
                HomeCalls.TaxiVisitOrd = -1;
                // Driven to the paint shop: the counter with LEAVE IT HERE.
                car.standAt = "";
                Town.TownReturn.Pending = true;
                Town.TownReturn.VenueName = CarWhere.PaintName;
                Town.TownReturn.CarId = car.id;
                Shoot(outDir, "shops_paint_at_counter_driven", "paint", gc);
                Shoot(outDir, "shops_paint_at_counter_driven_end", "paint", gc, scrollTo: 0f);
                Town.TownReturn.Clear();
                // Left at the paint shop and the cab back to collect it.
                car.standAt = "paint";
                HomeCalls.TaxiToPlace(s, Places.ById("paint"), "paint");
                Shoot(outDir, "shops_paint_ready_to_collect", "paint", gc);
                HomeCalls.TaxiVisitOrd = -1;
                car.standAt = "";
                // integrate1: THE NIGHT SHIFT known (as a special delivery leaves it): the mechanic's page
                // at home names it; its web page; the car towed in and its counter at its own price.
                if (Relations.On)
                {
                    Relations.JudgeDelivery(s, Relations.NightShiftId, true,
                        new LifeRules.DeliveryOutcome { seconds = 40f, parSeconds = 90f, condition = 1f, quoted = 30, tip = 30 }, 1f);
                    Places.lastHeard = null;
                    LifeSimManager.Save();
                    Shoot(outDir, "shops_service_at_home_nightshift_known", "service", gc);
                    Shoot(outDir, "shops_pc_site_nightshift", "computer", new (string, object)[] { ("pcView", "site"), ("pcPlace", Relations.NightShiftId) });
                    Shoot(outDir, "shops_pc_site_nightshift_end", "computer", new (string, object)[] { ("pcView", "site"), ("pcPlace", Relations.NightShiftId) }, scrollTo: 0f);
                    Shoot(outDir, "shops_phone_nightshift", "phone", new (string, object)[] { ("phonePlace", Relations.NightShiftId) });
                    if (HomeCalls.Tow(s, car, Relations.NightShiftId) != null) Fail("the tow to THE NIGHT SHIFT was refused");
                    Shoot(outDir, "shops_service_car_at_nightshift", "service", gc);
                    HomeCalls.TaxiToPlace(s, Places.ById(Relations.NightShiftId), "service");
                    Shoot(outDir, "shops_service_at_nightshift_counter", "service", gc);
                    HomeCalls.TaxiVisitOrd = -1;
                    car.standAt = "";
                }
                LifeSimManager.Save();

                // ---- the unlock ----
                Places.Learn(s, Places.TestPlaceId, "debug");
                Places.lastHeard = null;
                LifeSimManager.Save();
                Shoot(outDir, "pc_map_unlocked", "computer", new (string, object)[] { ("pcView", "map") });

            }
            finally
            {
                HomeMenu.On = menuWas;
                LifeHomeScreen.PcOnline = onlineWas;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                Town.TownReturn.Clear();
                HomeCalls.TaxiVisitOrd = -1;
                RaceHandoff.ClearAll();
                Duty.lastNotice = null;
                Places.lastHeard = null;
            }
            Debug.Log("[HomePcPreview] DONE, " + fails + " FAIL(s)");
        }
    }
}
