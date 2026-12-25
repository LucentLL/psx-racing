using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND COMPUTER 3 (2026-12-13): the owner's no-scroll rule over EVERY
    /// page this tool can open - "player should never have to scroll down to
    /// see options off screen". The same check as round 2 (NoScroll: a control
    /// a player can press outside the screen, or outside a mask, with the page
    /// at rest), over a career that reaches more pages: eight cars, a car at
    /// the mechanic's and one at the paint shop (their counters), a seller's
    /// viewing, a call-out on the rivals' board, a claim, a long parts shelf,
    /// every club and place known, the six SETUP pages, NEW GAME's pages.
    ///   HomePcPreview.CaptureNoScroll3 -> Screenshots/noscroll3; the log's
    ///   [NoScroll] LIST lines are the page / size pairs that still fail.
    /// It names no member of this round's code (fields are set by name), so the
    /// same file runs against the base for the BEFORE count.
    /// </summary>
    public static partial class HomePcPreview
    {
        public static void CaptureNoScroll3()
        {
            string outDir = Path.Combine(ShotsRoot, "noscroll3");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            fails = 0;
            noScrollFails.Clear();
            int pages = 0;
            var threw = new List<string>();
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline, nightWas = LifeHomeScreen.PcNight;
            try
            {
                HomeMenu.On = true;
                LifeHomeScreen.PcOnline = true;
                LifeHomeScreen.PcNight = false;
                // (PSX_SWEEP_ONLY = main,car_inspect: these pages alone, for a second look after a correction)
                string only = System.Environment.GetEnvironmentVariable("PSX_SWEEP_ONLY");
                void P(string label, string tab, (string, object)[] f = null, string calView = null, SetupPage? setup = null)
                {
                    if (!string.IsNullOrEmpty(only) && System.Array.IndexOf(only.Split(','), label) < 0) return;
                    pages++;
                    try
                    {
                        // (Round MENUS-1214: HomePcPreview.Frame.cs runs this same sweep at its sizes, with its probe as well.)
                        LifeHomePreview.Shoot(outDir, label, tab, sizes: sweepSizes ?? Sizes, fields: f, calView: calView, setupPage: setup,
                            probe: (sc, w) => { NoScroll(sc, w); sweepProbe?.Invoke(sc, w); });
                    }
                    catch (System.Exception ex)
                    {
                        // A page that throws is named and the sweep goes on (the base's mechanic page did, with spares on the shelf).
                        threw.Add(label);
                        Debug.LogError("[NoScroll] THREW " + label + ": " + (ex.InnerException != null ? ex.InnerException.Message : ex.Message));
                    }
                }

                // ================= 1. a day-one career, one car (round 2's 41 pages) =================
                var s = Computer2Career(false);
                var gc = s.ActiveCar != null ? F(("garageCarId", s.ActiveCar.id)) : null;
                P("main", "main");
                P("main_week", "main", null, "Week");
                P("main_month", "main", null, "Month");
                P("mycars", "garage");
                P("inventory", "inventory");
                P("computer_desktop", "computer", F(("pcView", "desktop")));
                P("computer_map", "computer", F(("pcView", "map")));
                P("computer_site_junkyard", "computer", F(("pcView", "site"), ("pcPlace", "junkyard")));
                // Round MENUS-1214 part B: the dealer's site. The same lot in every run (a seed that gives new cars and used).
                for (int seed = 1214; seed < 1260; seed++)
                {
                    s.dealerLot.Clear();
                    Random.InitState(seed);
                    CarMarket.RefreshLot(s);
                    int lotNew = 0;
                    foreach (var dl in s.dealerLot) if (dl.isNew) lotNew++;
                    if (lotNew >= 1 && lotNew <= 3 && s.dealerLot.Count == CarMarket.LotSlots) break;
                }
                LifeSimManager.Save();
                DealerPics.On = false;
                P("computer_dealer_table_switch_off", "computer", F(("pcView", "site"), ("pcPlace", "dealer")));
                DealerPics.On = true;
                P("computer_dealer_lineup", "computer", F(("pcView", "site"), ("pcPlace", "dealer")));
                P("computer_dealer_car", "computer", F(("pcView", "site"), ("pcPlace", "dealer"), ("pcCarShow", 0)));
                // ... and the paper's classifieds: the same cards in its own page, the same page for one car.
                P("computer_paper_cards", "computer", F(("pcView", "site"), ("pcPlace", "herald")));
                P("computer_paper_page2", "computer", F(("pcView", "site"), ("pcPlace", "herald"), ("pcPageScroll", 1f)));
                if (s.newspaper.Count > 0) P("computer_paper_car", "computer", F(("pcView", "site"), ("pcPlace", "herald"), ("pcCarShow", 0)));
                P("computer_events_board", "computer", F(("pcView", "site"), ("pcPlace", Places.BoardId)));
                P("computer_event_page", "computer", F(("pcView", "site"), ("pcPlace", "event:rookie")));
                P("popup_no_eligible_car", "computer", F(("pcView", "site"), ("pcPlace", "event:eucup"), ("popupPreviewEvent", "eucup")));
                P("phone", "phone");
                P("phone_call_tow", "phone", F(("phonePlace", "tow")));
                if (s.newspaper.Count > 0) P("advert", "buy", F(("buyTarget", s.newspaper[0]), ("buyFrom", "market"), ("phoneDoor", "market")));
                P("classifieds", "market", F(("phoneDoor", "market")));
                P("car_menu", "carmenu", gc);
                P("car_specs", "specs", gc);
                P("car_service", "service", gc);
                P("car_paint", "paint", gc);
                P("car_tune", "tune", gc);
                P("car_setup", "setup", gc);
                P("car_inspect", "inspect", s.ActiveCar != null ? F(("inspectCarId", s.ActiveCar.id)) : null);
                P("toolbox", "toolbox", gc);
                P("stored_parts", "parts");
                P("stored_wheels", "wheels");
                P("tape_shelf", "tapes");
                P("eat", "eat");
                P("bills", "bills");
                P("job", "jobs");
                P("options", "options");
                P("rivals", "rivals");
                P("calendar", "calendar");
                P("video_store", "videostore");
                P("drive", "drive");
                P("book_a_race", "prerace");
                P("events", "events");
                P("event", "events", F(("evView", "rookie")));
                P("clubs", "club", F(("clubView", "")));
                P("club", "club", F(("clubView", "japanese")));
                // Round MENUS-1214: DEBUG's ADD ANY CAR, each origin and each sort (a list with its own pages), and MY CARS' list with DEBUG on.
                foreach (string org in new[] { "", "jpn", "usa", "eur" })
                    foreach (bool hp in new[] { true, false })
                        P("debug_addcar_" + (org == "" ? "all" : org) + (hp ? "_power" : "_name"), "debugcars", F(("debugCarOrigin", org), ("debugCarByHp", hp)));
                s.debugMode = true;
                P("debug_mycars_list", "garage", F(("garageList", true)));
                P("debug_options", "options");
                s.debugMode = false;
                HomeCalls.TaxiTo(s, "dealer", CarWhere.DealerName);
                P("dealer_by_cab", "dealer", F(("phoneDoor", "dealer")));
                P("yard_by_cab", "junkyard", F(("phoneDoor", "junkyard")));
                HomeCalls.TaxiVisitOrd = -1;

                // ================= 2. the pages a day-one career cannot open =================
                // The six SETUP pages.
                foreach (SetupPage sp in System.Enum.GetValues(typeof(SetupPage)))
                    P("car_setup_" + sp.ToString().ToLowerInvariant(), "setup", gc, null, sp);
                // A seller's viewing, the walk-round done.
                if (CarCatalog.Ready && s.newspaper.Count > 0)
                {
                    CarListing worst = s.newspaper[0];
                    foreach (var l in s.newspaper) if (l.cond < worst.cond) worst = l;
                    var visit = Viewings.Open(s, worst, "paper");
                    Viewings.LookOver(s, visit);
                    s.activeViewing = visit.key;
                    LifeSimManager.Save();
                    P("viewing", "viewing");
                    s.activeViewing = "";
                }
                // A call-out on the rivals' board, and the road list it opens.
                s.blChallenge = new RankChallenge();
                Blacklist.ChallengeDown(s);
                s.blChallenge.themLegs = 1;
                LifeSimManager.Save();
                P("rivals_called_out", "rivals");
                P("rival_road", "rivalroad");
                s.blChallenge = null;

                // ================= 3. a career with a lot in it: the lists that grow =================
                s = Computer2Career(true);   // every club and place known
                var first = s.ActiveCar;
                int added = 0;
                foreach (var c in CarCatalog.All)
                {
                    if (added >= 7) break;
                    if (c.IsRaceCar || c.IsRallyCar || PSXRacing.OnFoot.CarShell.DefFor(c) == null) continue;
                    if (first != null && c.id == first.specId) continue;
                    var more = CarMarket.MakeOwnedCar(s, c, 70 + added * 3, 20000f + added * 9000f, c.price);
                    if (!s.cars.Contains(more)) s.cars.Add(more);
                    added++;
                }
                s.money = 60000;
                // Fourteen parts on the shelf.
                var rack = new List<YardPart>();
                foreach (var yp in s.junkyard) rack.Add(yp);
                string pickId = "";
                for (int i = 0; i < 14; i++)
                {
                    var src = rack.Count > 0 ? rack[i % rack.Count] : null;
                    if (src == null) break;   // (the yard's own parts: a made-up one has no fitting plan)
                    var sp2 = Spares.Shelve(s, src, first != null ? first.specId : "", "THE YARD'S RACK", 90 + i * 10);
                    if (sp2 != null && pickId == "") pickId = sp2.id;
                }
                LifeSimManager.Save();
                gc = first != null ? F(("garageCarId", first.id)) : null;
                P("long_mycars_8_cars", "garage");
                P("long_mycars_list_8_cars", "garage", F(("garageList", true)));
                P("long_car_menu", "carmenu", gc);
                P("long_stored_parts_14", "parts");
                // Fourteen sets of wheels on the rack (each car's own, as taking them off racks them).
                foreach (var oc in s.cars)
                {
                    var osp = CarCatalog.Get(oc.specId);
                    if (osp == null) continue;
                    s.wheelRack.Add(WheelSets.Current(oc, osp));
                    if (s.wheelRack.Count < 14) s.wheelRack.Add(WheelSets.Current(oc, osp));
                }
                LifeSimManager.Save();
                P("long_stored_wheels_" + s.wheelRack.Count, "wheels");
                if (pickId != "") P("long_part_fitting", "partfit", F(("sparePickId", pickId)));
                P("long_clubs_all_known", "club", F(("clubView", "")));
                P("long_phone_all_known", "phone");
                P("long_map_all_known", "computer", F(("pcView", "map")));
                P("long_start_places_all_known", "computer", F(("pcView", "desktop"), ("pcStart", true), ("pcStartSub", "places")));
                P("long_classifieds", "market", F(("phoneDoor", "market")));
                P("long_bills_8_cars", "bills");
                P("long_inventory", "inventory");
                // The mechanic's counter (a car towed in, the player there by cab), and the paint shop's.
                if (s.cars.Count > 1)
                {
                    var second = s.cars[1];
                    var g2 = F(("garageCarId", second.id));
                    if (HomeCalls.Tow(s, second, "mechanic") == null)
                    {
                        LifeSimManager.Save();
                        P("mycars_car_at_mechanic", "garage");
                        P("service_car_at_mechanic_from_home", "service", g2);
                        HomeCalls.TaxiToPlace(s, Places.ById("mechanic"), "service");
                        P("counter_mechanic", "service", g2);
                        HomeCalls.TaxiVisitOrd = -1;
                    }
                    second.standAt = "paint";
                    HomeCalls.TaxiToPlace(s, Places.ById("paint"), "paint");
                    P("counter_paint", "paint", g2);
                    HomeCalls.TaxiVisitOrd = -1;
                    second.standAt = "";
                    // A crash on the mechanic's bill: the claim page.
                    var crash = new CarFault
                    {
                        id = "panel_damage", label = "Crumpled front end", hidden = false, diagnosed = true, stat = "hp",
                        cost = 1900, days = 3, add = 25, cause = FaultCause.Impact, hitId = 41,
                    };
                    second.faults.Add(crash);
                    second.insCover = Insurance.Full;
                    LifeSimManager.Save();
                    P("claim", "claim", F(("claimCarId", second.id), ("claimFaultId", crash.id),
                        ("claimVenue", (int)FaultCatalog.Venue.Mechanic), ("claimBack", "service")));
                    P("service_with_a_crash", "service", g2);
                }

                // ================= 4. NEW GAME's pages =================
                LifeSimManager.DeleteSave();
                P("newgame_wizard", null);
                LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
                P("newgame_carpick", null);
                LifeHomeScreen.PreviewConfirmLane = 2;
                P("newgame_carconfirm", null);
                LifeHomeScreen.PreviewConfirmLane = -1;
            }
            finally
            {
                HomeMenu.On = menuWas;
                LifeHomeScreen.PcOnline = onlineWas;
                LifeHomeScreen.PcNight = nightWas;
                LifeHomeScreen.PreviewConfirmLane = -1;
                HomeCalls.TaxiVisitOrd = -1;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                RaceHandoff.ClearAll();
                Duty.lastNotice = null;
                Places.lastHeard = null;
            }
            var bad = new HashSet<string>();
            foreach (var l in noScrollFails) bad.Add(l.Substring(0, l.IndexOf('/')));
            Debug.Log("[HomePcPreview] NO-SCROLL 3 DONE: " + pages + " pages x " + Sizes.Length + " sizes = " + (pages * Sizes.Length) +
                      " pairs; FAILING PAIRS " + noScrollFails.Count + " over " + bad.Count + " pages; THREW " + threw.Count +
                      (threw.Count > 0 ? " (" + string.Join(", ", threw.ToArray()) + ")" : ""));
            foreach (var l in noScrollFails) Debug.Log("[NoScroll] LIST " + l);
        }
    }
}
