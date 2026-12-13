using System.IO;
using UnityEditor;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND EVENTS-LOOK's pictures (2026-12-13): the events board as cards
    /// (nothing signed; one event signed up with one race won), an event's
    /// page (open, shut, signed up, the WITHDRAW second press, a street
    /// event's with the longest name), both eligibility pop-ups over it,
    /// MAIN > EVENTS, and the two small fixes (the counter's standing line
    /// and the header's AT <PLACE>) - at the house menu's four sizes, with
    /// its three reports (clipped text, pad reach, control overlaps).
    ///   menu: PSX Racing/Preview Events Look -> Screenshots/eventslook
    /// </summary>
    public static partial class HomePcPreview
    {
        [MenuItem("PSX Racing/Preview Events Look")]
        public static void CaptureEvents()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Path.Combine(root, "Screenshots", "eventslook");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            fails = 0;
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline, relWas = Relations.On;
            try
            {
                HomeMenu.On = true;
                Relations.On = true;
                LifeHomeScreen.PcOnline = true;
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
                s.racingRep = 12f;   // some cups open, some shut for want of rep
                s.blInvited = false;
                Junkyard.RefreshStock(s);
                CarMarket.RefreshLot(s);
                Duty.lastNotice = null;
                Places.lastHeard = null;
                LifeSimManager.Save();
                (string, object)[] Site(string id) => new (string, object)[] { ("pcView", "site"), ("pcPlace", id) };
                (string, object)[] SiteOffBoard(string id) => new (string, object)[] { ("pcView", "site"), ("pcPlace", id), ("pcFromBoard", true) };

                // ---- the board: nothing signed ----
                Shoot(outDir, "board_open", "computer", Site(Places.BoardId));
                Shoot(outDir, "board_open_end", "computer", Site(Places.BoardId), scrollTo: 0f);

                // ---- an event's page: open, shut, the longest names ----
                foreach (var id in new[] { "rookie", "ffcup", "awdcup", "uscup" })   // ffcup: the road with the longest name
                {
                    if (Events.ById(id) == null) { Fail("no event " + id); continue; }
                    Shoot(outDir, "event_" + id + "_open", "computer", SiteOffBoard("event:" + id));
                    Shoot(outDir, "event_" + id + "_open_end", "computer", SiteOffBoard("event:" + id), scrollTo: 0f);
                }
                // A street event the player has heard of: the longest name, a club's chip, the night's traffic.
                EventDef street = null;
                foreach (var e in Events.All) if (e.street && (street == null || e.name.Length > street.name.Length)) street = e;
                if (street != null)
                {
                    Events.Hear(s, street, "preview");
                    Duty.lastNotice = null;   // the word-of-mouth mail is a toast of its own: not this page's
                    Places.lastHeard = null;
                    Shoot(outDir, "event_street_longest_name", "computer", Site("event:" + street.id));
                    Shoot(outDir, "event_street_longest_name_end", "computer", Site("event:" + street.id), scrollTo: 0f);
                }

                // ---- the two pop-ups over the new page ----
                Shoot(outDir, "popup_no_eligible_car", "computer",
                    new (string, object)[] { ("pcView", "site"), ("pcPlace", "event:eucup"), ("popupPreviewEvent", "eucup") });
                Events.lostCarNotices.Clear();
                foreach (var size in Sizes)
                {
                    Events.lostCarNotices.Add("You no longer have an eligible car for the ROOKIE CUP on " +
                                              Events.WhenLine(Events.ById("rookie"), 0, 0) + ". It takes: " + Events.RuleWords(Events.ById("rookie")) +
                                              ". The entry stands: without a car it takes that day, it is a no-show.");
                    LifeHomePreview.Shoot(outDir, "popup_lost_eligible_car", "computer", sizes: new[] { size }, fields: SiteOffBoard("event:rookie"), probe: Overlaps);
                }
                Events.lostCarNotices.Clear();

                // ---- signed up: the stamp, WITHDRAW and its second press; then one race won ----
                var rookie = Events.ById("rookie");
                bool ok = Events.SignUp(s, rookie, out string line);
                if (!ok) Fail("the ROOKIE CUP sign-up was refused: " + line);
                Duty.lastNotice = null;
                LifeSimManager.Save();
                Shoot(outDir, "event_rookie_signed", "computer", SiteOffBoard("event:rookie"));
                Shoot(outDir, "event_rookie_signed_withdraw_asked", "computer",
                    new (string, object)[] { ("pcView", "site"), ("pcPlace", "event:rookie"), ("pcFromBoard", true), ("evConfirmWithdraw", true) });
                var entry = Events.ActiveEntry(s, rookie);
                if (entry != null && entry.place != null && entry.place.Count > 0)
                {
                    entry.place[0] = 1;   // PREVIEW ONLY: the first race won, as the results would record it
                    if (entry.prize != null && entry.prize.Count > 0) entry.prize[0] = rookie.prizes[0];
                }
                Shoot(outDir, "board_signed_one_won", "computer", Site(Places.BoardId));
                Shoot(outDir, "board_signed_one_won_end", "computer", Site(Places.BoardId), scrollTo: 0f);
                Shoot(outDir, "event_rookie_signed_one_won", "computer", SiteOffBoard("event:rookie"));
                Shoot(outDir, "event_rookie_signed_one_won_end", "computer", SiteOffBoard("event:rookie"), scrollTo: 0f);

                // ---- MAIN > EVENTS (the older pages) ----
                Shoot(outDir, "main_events_list", "events", new (string, object)[] { ("evView", "") });
                Shoot(outDir, "main_events_list_end", "events", new (string, object)[] { ("evView", "") }, scrollTo: 0f);
                Shoot(outDir, "main_events_street_list", "events", new (string, object)[] { ("evView", ""), ("evList", "street") });
                Shoot(outDir, "main_events_rookie", "events", new (string, object)[] { ("evView", "rookie") });
                Shoot(outDir, "main_events_rookie_end", "events", new (string, object)[] { ("evView", "rookie") }, scrollTo: 0f);

                // ---- the two small fixes: the counter's standing line, and AT <PLACE> in the header ----
                var gc = new (string, object)[] { ("garageCarId", car.id) };
                Relations.JudgeDelivery(s, Relations.NightShiftId, true,
                    new LifeRules.DeliveryOutcome { seconds = 40f, parSeconds = 90f, condition = 1f, quoted = 30, tip = 30 }, 1f);
                Places.lastHeard = null;
                if (HomeCalls.Tow(s, car, Relations.NightShiftId) != null) Fail("the tow to THE NIGHT SHIFT was refused");
                HomeCalls.TaxiToPlace(s, Places.ById(Relations.NightShiftId), "service");
                Shoot(outDir, "counter_nightshift_standing_line", "service", gc);
                HomeCalls.TaxiVisitOrd = -1;
                car.standAt = "";
                HomeCalls.TaxiTo(s, "junkyard", Junkyard.YardName);
                Shoot(outDir, "yard_by_cab_header", "junkyard", new (string, object)[] { ("phoneDoor", "junkyard") });
                HomeCalls.TaxiVisitOrd = -1;
                HomeCalls.TaxiToDealer(s);
                Shoot(outDir, "dealer_by_cab_header", "dealer", new (string, object)[] { ("phoneDoor", "dealer") });
                HomeCalls.TaxiVisitOrd = -1;
                LifeHomePreview.Shoot(outDir, "home_header_at_home", "main", mustFit: true, sizes: Sizes, probe: Overlaps);
            }
            finally
            {
                HomeMenu.On = menuWas;
                Relations.On = relWas;
                LifeHomeScreen.PcOnline = onlineWas;
                HomeCalls.TaxiVisitOrd = -1;
                Events.lostCarNotices.Clear();
                MenuKit.ScreenSizeOverride = Vector2.zero;
                RaceHandoff.ClearAll();
                Duty.lastNotice = null;
                Places.lastHeard = null;
            }
            Debug.Log("[HomePcPreview] EVENTS LOOK DONE, " + fails + " FAIL(s)");
        }
    }
}
