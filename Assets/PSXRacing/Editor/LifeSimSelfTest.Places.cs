using System.Collections.Generic;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE HOUSE MENU's known places (2026-12-13, <see cref="Places"/>, save
    /// v31): what is public from day one, what is only there once learned, the
    /// saved set and its toast, and the v31 step for a career from before it.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        static void TestPlaces()
        {
            Line("house menu - known places (v31):");
            string heardWas = Places.lastHeard;
            string noticeWas = Duty.lastNotice;
            int taxiWas = HomeCalls.TaxiVisitOrd;
            try
            {
                Places.lastHeard = null;
                var s = new LifeState { day = 3, slotIndex = LifeRules.NoonSlot };

                // ---- the catalog ----
                var ids = new HashSet<string>();
                var phones = new HashSet<string>();
                bool spotsOk = true, namesOk = true;
                foreach (var p in Places.All)
                {
                    ids.Add(p.id);
                    phones.Add(p.phone);
                    if (!p.offMap && p.kind != PlaceKind.Strip && (p.at.x < 0.05f || p.at.x > 0.95f || p.at.y < 0.34f || p.at.y > 0.66f)) spotsOk = false;
                    if (string.IsNullOrEmpty(p.name) || string.IsNullOrEmpty(p.site) || string.IsNullOrEmpty(p.phone) ||
                        !p.phone.StartsWith("555-01")) namesOk = false;
                }
                Check(ids.Count == Places.All.Length && phones.Count == Places.All.Length,
                      "every place has its own id and its own number", ids.Count + "/" + phones.Count + " of " + Places.All.Length);
                Check(namesOk, "every place has a name, a web address and a 555-01xx number");
                Check(spotsOk, "every spot is inside the band of the city the widest phone shows (0.34 to 0.66 north-south)");
                // No two markers touch: the spots are 6% of the map apart or more, a marker 5.5% across at most.
                float worst = 999f;
                string worstPair = "";
                for (int i = 0; i < Places.All.Length; i++)
                    for (int j = i + 1; j < Places.All.Length; j++)
                    {
                        if (Places.All[i].offMap || Places.All[j].offMap) continue;   // an address without a marker
                        var d = Places.All[i].at - Places.All[j].at;
                        float gap = Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y));
                        if (gap < worst) { worst = gap; worstPair = Places.All[i].id + " / " + Places.All[j].id; }
                    }
                Check(worst >= 0.06f, "no two markers touch (spots 6% of the map apart or more)", worst.ToString("0.000") + ", " + worstPair);
                // The drag strip stands where it is, north of the band a wide phone shows: there its mark is held at the edge, and it must not come to lie on another one on the way.
                var strip = System.Array.Find(Places.All, p => p.kind == PlaceKind.Strip); string onIt = "";
                if (strip != null) foreach (var p in Places.All) if (p != strip && !p.offMap && Mathf.Abs(p.at.x - strip.at.x) < 0.06f && p.at.y > 0.60f) onIt += " " + p.id;
                Check(strip != null && strip.at.x > 0.05f && strip.at.x < 0.95f && onIt == "", "the drag strip's mark touches no other, wherever a wide map holds it", onIt);
                int offMap = System.Array.FindAll(Places.All, p => p.offMap).Length, mags = RaceFootage.Up ? 2 : 0, dyno = Dyno.Up && ShopTalk.On ? 1 : 0, drag = DragVisit.InMenu ? 1 : 0;   // LAB "footage", "dyno", "dragstrip"
                int drags = System.Array.FindAll(Events.All, e => e.drag).Length;
                Check(offMap == 2 + drags && System.Array.TrueForAll(Places.All, p => p.ev == null || p.ev.drag == p.offMap), "two addresses have no marker, the magazines (RaceFootage), and the drag events, which are held at the strip's", offMap);
                Check(Places.All.Length == 11 + Clubs.All.Length + Events.All.Length + 1 + Relations.HiddenIds.Length + 2 + 2,   // (and the clothing shop and the wheel shop, PlaceShops)
                      "the paper, the dealer, the yard, the mechanic, the paint shop, the events board, the tow truck, the taxi, the insurer, the drag strip, the dyno, every club, every event, one test place, the two hidden shops (round RELATIONS) and the two magazines",
                      Places.All.Length);

                // ---- day one: what is public ----
                foreach (var id in new[] { "herald", "dealer", "junkyard", "mechanic", "paint", "tow", "taxi", "insurer", Places.BoardId })
                    Check(Places.IsKnown(s, id), id + " is public from the start");
                int sanctioned = 0, sanctionedKnown = 0, streetKnown = 0, clubsKnown = 0;
                foreach (var p in Places.All)
                {
                    if (p.kind == PlaceKind.Event && !p.ev.street) { sanctioned++; if (Places.IsKnown(s, p)) sanctionedKnown++; }
                    if (p.kind == PlaceKind.Event && p.ev.street && Places.IsKnown(s, p)) streetKnown++;
                    if (p.kind == PlaceKind.Club && Places.IsKnown(s, p)) clubsKnown++;
                }
                Check(sanctioned > 0 && sanctionedKnown == sanctioned, "every sanctioned event is public from the start", sanctionedKnown + "/" + sanctioned);
                Check(streetKnown == 0, "no street event is known on day one", streetKnown);
                Check(clubsKnown == 0, "no car club is known on day one", clubsKnown);
                Check(!Places.IsKnown(s, Places.TestPlaceId), "the hidden test place is not known");
                Check(Places.Known(s).Count == 9 + dyno + drag + sanctioned + mags, "the public places only are known", Places.Known(s).Count);
                Check(Places.Listed(s).FindAll(p => !p.offMap).Count == 9 + dyno + drag && Places.Listed(s).Count == 9 + dyno + drag + mags, "the map has nine markers (v32: the insurer), one more each with the dyno and the drag strip: the sanctioned events are posted on the board, not one marker each", Places.Listed(s).Count);
                int withPhone = 0;
                foreach (var lp in Places.Listed(s)) if (lp.HasPhone) withPhone++;
                Check(withPhone == 8 + dyno && !Places.ById(Places.BoardId).HasPhone && !Places.ById("event:rookie").HasPhone,
                      "the phone list has eight numbers (v32: the insurer), nine with the dyno: an event has no number (it is signed up for on its page)", withPhone);

                // ---- the game's own ways of passing things on are read, not copied ----
                var listed = System.Array.Find(Events.All, e => e.street && e.listed);
                var whisper = System.Array.Find(Events.All, e => e.street && !e.listed);
                if (listed != null)
                {
                    s.streetRep = Events.StreetListRep;
                    Check(Places.IsKnown(s, Places.Of(listed)), "a listed street event appears with the street rep, as on the EVENTS page", listed.id);
                    s.streetRep = 0f;
                }
                if (whisper != null)
                {
                    Check(!Places.IsKnown(s, Places.Of(whisper)), "a word-of-mouth event is not known before it is passed on", whisper.id);
                    Events.Hear(s, whisper, "the self-test");
                    Check(Places.IsKnown(s, Places.Of(whisper)), "and is known once the game passes it on (Events.Hear)");
                }
                var jp = Clubs.ById("japanese");
                Clubs.Invite(s, jp, "self-test");
                Check(Places.IsKnown(s, Places.Of(jp)), "a club that asked the player in is known");
                Check(!Places.Learned(s, "club:japanese"), "and that came from the club's own state, not from the saved set");

                // ---- the saved set ----
                Places.lastHeard = null;
                int logWas = s.calendarLog.Count;
                Check(Places.Learn(s, Places.TestPlaceId, "a friend"), "learning the hidden place says it was new");
                Check(Places.IsKnown(s, Places.TestPlaceId) && Places.Learned(s, Places.TestPlaceId), "it is known, and in the saved set");
                Check(Places.lastHeard == "YOU HEARD ABOUT THE BACK ROOM", "the toast line is waiting", Places.lastHeard);
                Check(s.calendarLog.Count == logWas + 1 && s.calendarLog[s.calendarLog.Count - 1].Contains("a friend"),
                      "the diary has the line, with who said it");
                var rec = s.knownPlaces.Find(k => k.id == Places.TestPlaceId);
                Check(rec != null && rec.day == 3 && rec.reason == "a friend", "saved with the day and the reason");
                int n = s.knownPlaces.Count;
                Check(!Places.Learn(s, Places.TestPlaceId, "again") && s.knownPlaces.Count == n, "learning it twice writes nothing");
                Check(!Places.Learn(s, "dealer", "x") && s.knownPlaces.Count == n, "a public place is never written to the set");
                Check(!Places.Learn(s, "no-such-place", "x") && s.knownPlaces.Count == n, "an unknown id is refused");
                Check(!Places.Learn(null, Places.TestPlaceId, "x"), "a null career is refused, nothing thrown");
                var back = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s));
                Check(Places.IsKnown(back, Places.TestPlaceId) && back.knownPlaces.Count == n, "the set survives a save and a load", back.knownPlaces.Count);

                // ---- at the lot ----
                var lot = new LifeState { day = 1, slotIndex = LifeRules.NightSlot };
                for (int d = 1; d <= 7 && Clubs.MeetingAt(lot.day, lot.slotIndex).Count == 0; d++) lot.day = d;
                var meeting = Clubs.MeetingAt(lot.day, lot.slotIndex);
                if (meeting.Count > 0)
                {
                    Places.lastHeard = null;
                    Clubs.ArrivedAtLot(lot);
                    bool all = true;
                    foreach (var c in meeting) if (!c.elite && !Places.IsKnown(lot, Places.Of(c))) all = false;
                    Check(all, "a club seen meeting at the lot is known from then on", meeting[0].id);
                    int was = lot.knownPlaces.Count;
                    Clubs.ArrivedAtLot(lot);
                    Check(lot.knownPlaces.Count == was, "a second arrival the same night adds nothing", lot.knownPlaces.Count);
                }
                else Check(false, "a club meets on a night of the first week");

                // ---- v31: a career from before the house menu ----
                var old = JsonUtility.FromJson<LifeState>("{\"saveVersion\":30,\"day\":50}");
                Places.lastHeard = null;
                LifeSimManager.Migrate(old);
                int ordinary = 0, ordinaryKnown = 0;
                bool eliteKnown = false;
                foreach (var c in Clubs.All)
                {
                    if (c.elite) { eliteKnown |= Places.IsKnown(old, Places.Of(c)); continue; }
                    ordinary++;
                    if (Places.IsKnown(old, Places.Of(c))) ordinaryKnown++;
                }
                Check(old.saveVersion >= 31 && old.saveVersion == new LifeState().saveVersion, "a v30 save comes through the v31 step to the current version", old.saveVersion);
                Check(ordinaryKnown == ordinary && !eliteKnown,
                      "it knows every ordinary club (the paper printed them) and not the elite one", ordinaryKnown + "/" + ordinary);
                Check(Places.lastHeard == null, "and nothing is toasted for it");
                string once = JsonUtility.ToJson(old);
                LifeSimManager.Migrate(old);
                Check(JsonUtility.ToJson(old) == once, "a second pass changes nothing");
                var born = new LifeState();
                Check(born.saveVersion >= 31 && born.knownPlaces != null && born.knownPlaces.Count == 0,
                      "a new career is born at v31 or later with nothing learned", born.saveVersion);
                // The save guard's re-run: a career born with the house menu, stamped back and migrated again.
                var seeded = LifeRules.SeedNewGame("PLACES", 30, LifeRules.DefaultJobIndex);
                Check(seeded.placesSeededAt == 31 && seeded.knownPlaces.Count == 0, "a new game is marked as born with the house menu, knowing no club", seeded.placesSeededAt);
                seeded.saveVersion = 30;
                LifeSimManager.Migrate(seeded);
                Check(seeded.saveVersion >= 31 && seeded.knownPlaces.Count == 0, "the v31 step run again on it hands it no club", seeded.knownPlaces.Count);
                Check(old.placesSeededAt == 31, "and an old career is marked once the step has given it the clubs", old.placesSeededAt);
                LifeSimManager.MigrateToHouseMenu(null);
                Check(true, "the step throws nothing on a null");

                // ---- the switch ----
                var row = LabSwitches.Rows().Find(r => r.id == "homemenu");
                Check(row != null && row.Present && row.Default, "LAB has the HOUSE MENU row, NEW by default", row != null ? row.name : "none");

                // ---- events: sign up without the car; the last eligible car gone (owner, 2026-12-13) ----
                Line("house menu - events: no eligible car at sign-up, and the last eligible car gone:");
                var noticesWas = new List<string>(Events.lostCarNotices);
                Events.lostCarNotices.Clear();
                try
                {
                    var es = LifeRules.SeedNewGame("ELIG", 30, LifeRules.DefaultJobIndex);
                    es.cars.Clear(); es.activeCar = ""; es.money = 5000; es.day = 1; es.slotIndex = LifeRules.DawnSlot;
                    var rk = Events.ById("rookie");
                    Check(!Events.HasEligibleCar(es, rk) && Events.SignUpRefusal(es, rk) == null,
                          "with no eligible car the sign-up is open", Events.SignUpRefusal(es, rk));
                    string warn = Events.NoEligibleCarLine(es, rk);
                    Check(warn != null && warn.Contains(rk.name) && warn.Contains(Events.RuleWords(rk)) && warn.Contains("still sign up"),
                          "the pop-up's words name the event and its restriction, and say the sign-up is still open", warn);
                    bool okE = Events.SignUp(es, rk, out string el);
                    var ee = Events.ActiveEntry(es, rk);
                    Check(okE && ee != null && !ee.hadCar && es.money == 5000 - rk.fee, "signed up without the car: the fee paid", el);
                    Check(ee != null && Events.RaceAt(es, Events.RaceDay(rk, ee.edition, 0), Events.RaceSlot(rk, 0)).entry == ee,
                          "and the race is in the calendar");
                    Check(Events.CheckEligibility(es) == 0 && Events.lostCarNotices.Count == 0,
                          "never having had the car, nothing is said about losing it");
                    CarSpec elig = null, other = null;
                    foreach (var c in CarCatalog.All)
                    {
                        if (c.IsRaceCar || c.IsRallyCar) continue;
                        bool takes = Events.RuleRefusal(rk, c, CarSpec.ToHp(c.hp)) == null;
                        if (takes && elig == null) elig = c;
                        if (!takes && other == null) other = c;
                    }
                    Check(elig != null && other != null && ee != null, "a car the ROOKIE CUP takes and one it does not", elig?.name + " / " + other?.name);
                    if (elig != null && other != null && ee != null)
                    {
                        var keep = CarMarket.MakeOwnedCar(es, other, 90, 1000f, other.price);
                        var mine = CarMarket.MakeOwnedCar(es, elig, 90, 1000f, elig.price);
                        if (!es.cars.Contains(keep)) es.cars.Add(keep);
                        if (!es.cars.Contains(mine)) es.cars.Add(mine);
                        es.activeCar = mine.id;
                        Check(Events.CheckEligibility(es) == 0 && ee.hadCar && Events.NoEligibleCarLine(es, rk) == null,
                              "an eligible car in the garage: noted, nothing said");
                        CarMarket.QuickSell(es, mine);
                        Check(!es.cars.Contains(mine), "the eligible car is sold (the game's own sale)");
                        string first = Events.lostCarNotices.Count > 0 ? Events.lostCarNotices[0] : "";
                        Check(Events.lostCarNotices.Count == 1 && ee.warnedNoCar &&
                              first.StartsWith("You no longer have an eligible car for the " + rk.name + " on "),
                              "the sale itself queues the pop-up: You no longer have an eligible car for X on DATE", first);
                        Check(first.Contains(Events.WhenLine(rk, ee.edition, 0)), "with the race's day and block", Events.WhenLine(rk, ee.edition, 0));
                        Check(Events.CheckEligibility(es) == 0 && Events.lostCarNotices.Count == 1, "asked again, nothing more is queued");
                        var again = CarMarket.MakeOwnedCar(es, elig, 90, 1000f, elig.price);
                        if (!es.cars.Contains(again)) es.cars.Add(again);
                        Events.CheckEligibility(es);
                        es.cars.Remove(again);
                        Check(Events.CheckEligibility(es) == 0 && Events.lostCarNotices.Count == 1,
                              "another eligible car bought and lost: still one pop-up for the event (once an event)");
                        Check(Events.ActiveEntry(es, rk) == ee && !ee.withdrawn && !ee.closed, "it only warns: the entry stands");
                        var saved = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(es));
                        var se = Events.ActiveEntry(saved, rk);
                        Check(se != null && se.hadCar && se.warnedNoCar && Events.CheckEligibility(saved) == 0,
                              "saved and loaded, the event is not warned about again");
                    }
                }
                finally
                {
                    Events.lostCarNotices.Clear();
                    Events.lostCarNotices.AddRange(noticesWas);
                }

                // ---- the tow truck and the taxi on the phone (HomeCalls) ----
                Line("house menu - the tow truck and the taxi (HomeCalls):");
                var t = new LifeState { day = 5, slotIndex = LifeRules.NoonSlot, money = HomeCalls.TaxiReturnFare - 1 };
                Check(HomeCalls.TaxiRefusal(t) != null && HomeCalls.TaxiToDealer(t) != null &&
                      t.money == HomeCalls.TaxiReturnFare - 1 && t.slotIndex == LifeRules.NoonSlot && !HomeCalls.ByTaxi(t),
                      "the cab refuses a player who is short of the fare, and takes nothing", HomeCalls.TaxiRefusal(t));
                t.money = 500;
                int ordWas = Duty.NowOrd(t), logWas2 = t.calendarLog.Count;
                Check(HomeCalls.TaxiToDealer(t) == null && t.money == 500 - HomeCalls.TaxiReturnFare,
                      "the cab to the dealership and back: the fare is paid", MenuKit.Money(500 - t.money));
                Check(Duty.NowOrd(t) == ordWas + 1, "and the trip took one block", LifeRules.SlotNames[t.slotIndex]);
                Check(t.calendarLog.Count > logWas2, "the diary has the ride");
                Check(HomeCalls.ByTaxi(t), "at the lot by cab: the trade-in rows are held back");
                LifeRules.SpendActivitySlot(t, LifeRules.ActErrand);
                Check(!HomeCalls.ByTaxi(t), "a block later the cab's visit is over");
                CarSpec fuelSpec = null;
                foreach (var c in CarCatalog.All) if (!c.IsRaceCar && !c.IsRallyCar) { fuelSpec = c; break; }
                if (fuelSpec != null)
                {
                    var fc = CarMarket.MakeOwnedCar(t, fuelSpec, 80, 20000f, fuelSpec.price);
                    if (!t.cars.Contains(fc)) t.cars.Add(fc);
                    fc.fuel = 20f;
                    int cost = LifeRules.CallOutRefuelCost(fc), had = t.money;
                    Check(HomeCalls.FuelRefusal(t, fc) == null && HomeCalls.BringFuel(t, fc) == null && fc.fuel == 100f &&
                          t.money == had - cost && cost >= LifeRules.FuelCallOutFee,
                          "fuel by phone: the tank is filled at the game's own call-out price", MenuKit.Money(cost));
                    Check(HomeCalls.BringFuel(t, fc) != null && t.money == had - cost, "a full tank is refused and nothing is charged",
                          HomeCalls.FuelRefusal(t, fc));
                    fc.fuel = 5f;
                    t.money = 0;
                    Check(HomeCalls.BringFuel(t, fc) != null && fc.fuel == 5f, "no money, no fuel", HomeCalls.FuelRefusal(t, fc));
                }
                else Check(false, "a car for the fuel call-out test");
                Check(Places.ById("tow").name == HomeCalls.TowName && Places.ById("taxi").name == HomeCalls.TaxiName,
                      "the two numbers carry the tow company's and the cab company's names");
            }
            finally
            {
                HomeCalls.TaxiVisitOrd = taxiWas;
                Places.lastHeard = heardWas;
                Duty.lastNotice = noticeWas;
            }
        }
    }
}
