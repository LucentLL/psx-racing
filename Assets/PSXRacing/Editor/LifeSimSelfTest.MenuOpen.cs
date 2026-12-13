using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND MENU-OPEN (2026-12-13, save v34): the yard's hold, the swap at a
    /// counter, the insurer's cover on the road, the hidden shops by road -
    /// the rules, with both LAB rows ON and each OFF.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        static void TestMenuOpen()
        {
            Line("menu-open - the yard's hold (v34), the swap, the insurer on the road, the hidden shops by road:");
            bool onWas = HomeMenu.On, relWas = Relations.On;
            string destWas = Relations.DriveDest;
            var nowWas = Relations.NowOverride;
            int taxiWas = HomeCalls.TaxiVisitOrd;
            try
            {
                // ---- v34 ----
                var old = JsonUtility.FromJson<LifeState>("{\"saveVersion\":33,\"day\":40,\"junkyard\":[{\"label\":\"Radiator\",\"expiresDay\":45}]}");
                LifeSimManager.Migrate(old);
                Check(old.saveVersion == 34 && old.saveVersion == new LifeState().saveVersion, "a v33 save is stamped v34, the current version", old.saveVersion);
                Check(old.junkyard != null && old.junkyard.Count == 1 && old.junkyard[0].heldUntil == 0, "the v34 step: the yard's part is there and nothing is held");
                old.junkyard[0].heldUntil = 41;
                string once = JsonUtility.ToJson(old);
                LifeSimManager.Migrate(old);
                Check(JsonUtility.ToJson(old) == once, "a second pass changes nothing (a hold is kept)");
                LifeSimManager.MigrateToYardHold(null);
                Check(true, "the step throws nothing on a null");
                var v31 = JsonUtility.FromJson<LifeState>("{\"saveVersion\":31,\"day\":12}");
                LifeSimManager.Migrate(v31);
                Check(v31.saveVersion == 34 && v31.junkyard != null, "a v31 save comes through v32, v33 and v34", v31.saveVersion);

                // ---- a career ----
                HomeMenu.On = true;
                Relations.On = true;
                HomeCalls.TaxiVisitOrd = -1;
                Town.TownReturn.Clear();
                var s = LifeRules.SeedNewGame("OPEN", 30, LifeRules.DefaultJobIndex);
                s.money = 5000;
                Relations.NowOverride = s;
                CarSpec spec = null;
                foreach (var cs in CarCatalog.All) if (!cs.IsRaceCar && !cs.IsRallyCar) { spec = cs; break; }
                Check(spec != null, "a road car in the catalog");
                if (spec == null) return;
                s.cars.Clear();
                var carA = CarMarket.MakeOwnedCar(s, spec, 90, 5000f, spec.price);
                if (!s.cars.Contains(carA)) s.cars.Add(carA);
                var carB = CarMarket.MakeOwnedCar(s, spec, 80, 20000f, spec.price);
                if (!s.cars.Contains(carB)) s.cars.Add(carB);
                s.activeCar = carA.id;

                // ---- 1. the hold ----
                Junkyard.RefreshStock(s);
                Check(s.junkyard.Count >= 3, "the yard has parts racked", s.junkyard.Count);
                if (s.junkyard.Count < 3) return;
                var a = s.junkyard[0];
                var b = s.junkyard[1];
                int m0 = s.money;
                int priceBefore = Junkyard.RackKeepPrice(a);
                Check(Junkyard.Held(s) == null && Junkyard.HoldRefusal(s, a) == null, "nothing held: the yard will hold a listed part");
                Check(Junkyard.Hold(s, a) == null && Junkyard.IsHeld(s, a) && Junkyard.Held(s) == a && a.heldUntil == s.day + Junkyard.HoldDays && s.money == m0,
                      "a hold: held to the end of the next day, nothing paid on the phone", a.heldUntil - s.day);
                Check(Junkyard.RackKeepPrice(a) == priceBefore, "the held part's price is the yard's, as before", priceBefore);
                string second = Junkyard.Hold(s, b);
                Check(second != null && !Junkyard.IsHeld(s, b), "one hold at a time: a second is refused", second);
                Check(Junkyard.HoldRefusal(s, new YardPart { label = "ghost" }) != null, "a part not on the list cannot be held");
                a.expiresDay = s.day;   // its shelf day ends today
                int pts0 = Relations.Points(s, "junkyard");
                s.day += 1;
                Junkyard.RefreshStock(s);
                Check(s.junkyard.Contains(a) && Junkyard.IsHeld(s, a), "the next day: still listed and still held, though its shelf day has passed");
                Check(Relations.Points(s, "junkyard") == pts0, "and the standing is untouched while it is held");
                int logN = s.calendarLog.Count;
                s.day += 1;
                Junkyard.RefreshStock(s);
                Check(!Junkyard.IsHeld(s, a) && a.heldUntil == 0 && Junkyard.Held(s) == null, "the day after: the hold has lapsed");
                Check(Relations.Points(s, "junkyard") == pts0 + Junkyard.HoldLapsePoints, "a lapsed hold costs the standing with the yard " + Junkyard.HoldLapsePoints,
                      Relations.Points(s, "junkyard"));
                bool said = false;
                for (int i = logN; i < s.calendarLog.Count; i++) said |= s.calendarLog[i].Contains("lapsed");
                Check(said, "and the diary says the hold lapsed");
                Check(!s.junkyard.Contains(a), "the part, past its shelf day and no longer held, leaves the list");

                var c = s.junkyard[0];
                Check(Junkyard.Hold(s, c) == null, "a new hold after the lapse");
                int keep = Junkyard.RackKeepPrice(c);
                m0 = s.money;
                pts0 = Relations.Points(s, "junkyard");
                string buy = Junkyard.BuyToShelf(s, c);
                Check(buy == null && s.money == m0 - keep && !s.junkyard.Contains(c) && Junkyard.Held(s) == null,
                      "collected: paid at the yard, at the yard's price, and off the list", buy ?? keep.ToString());
                s.day += 2;
                Junkyard.RefreshStock(s);
                Check(Relations.Points(s, "junkyard") == pts0, "a collected hold never lapses");

                var d = s.junkyard[0];
                Junkyard.Hold(s, d);
                pts0 = Relations.Points(s, "junkyard");
                Check(Junkyard.DropHold(s) && !Junkyard.IsHeld(s, d) && s.junkyard.Contains(d) && Relations.Points(s, "junkyard") == pts0,
                      "let go by phone in time: back on the rack, no knock");
                Junkyard.Hold(s, d);
                HomeMenu.On = false;
                Check(!Junkyard.IsHeld(s, d) && Junkyard.Held(s) == null, "LAB homemenu OFF: no hold is read");
                d.expiresDay = s.day - 1;
                s.junkyard.RemoveAll(p => p == null || (p.expiresDay < s.day && !Junkyard.IsHeld(s, p)));
                Check(!s.junkyard.Contains(d), "and the list turns over as before");
                HomeMenu.On = true;
                Relations.On = false;
                var e = s.junkyard[0];
                Junkyard.Hold(s, e);
                int rel0 = Relations.Points(s, "junkyard");
                s.day += 3;
                Junkyard.RefreshStock(s);
                Check(!Junkyard.IsHeld(s, e) && Relations.Points(s, "junkyard") == rel0, "LAB relations OFF: a hold lapses with no knock");
                Relations.On = true;

                // ---- 2. the swap ----
                var shop = Places.ById("mechanic");
                carA.standAt = shop.id;   // waits there, its work done
                s.activeCar = carB.id;
                Check(CarWhere.WaitingAt(s, carA), "A waits at the mechanic's");
                Check(HomeCalls.SwapRefusal(s, carA, carB, shop) != null, "the swap is refused at home (nobody drove in)", HomeCalls.SwapRefusal(s, carA, carB, shop));
                Town.TownReturn.Pending = true;
                Town.TownReturn.VenueName = shop.name;
                Town.TownReturn.CarId = carB.id;
                Check(CarWhere.HerePlace(s) == shop && HomeCalls.SwapRefusal(s, carA, carB, shop) == null, "drove B to where A waits: the swap is offered");
                Check(HomeCalls.SwapRefusal(s, carA, carA, shop) != null && HomeCalls.SwapRefusal(s, carB, carB, shop) != null, "nobody drives two cars: a car is not swapped for itself");
                m0 = s.money;
                string sw = HomeCalls.SwapAndDriveHome(s, carA, carB, shop);
                Check(sw == null && carA.standAt == "" && carB.standAt == shop.id && s.activeCar == carA.id && !Town.TownReturn.Pending && s.money == m0,
                      "the swap: A is home and the car driven, B stands at the shop, nothing charged", sw);
                Check(CarWhere.WaitingAt(s, carB) && CarWhere.AwayJob(s, carB) == null && !CarWhere.Away(s, carA), "B waits there with no job; A is at home");
                Check(HomeCalls.TowRefusal(s, carB, "") == null, "B can be fetched later (the tow home is offered)", HomeCalls.TowRefusal(s, carB, ""));
                Check(HomeCalls.SwapAndDriveHome(s, carB, carA, shop) != null, "and the swap is not repeated from home");
                Town.TownReturn.Pending = true;
                Town.TownReturn.VenueName = shop.name;
                Town.TownReturn.CarId = carA.id;
                HomeMenu.On = false;
                Check(HomeCalls.SwapRefusal(s, carB, carA, shop) != null, "LAB homemenu OFF: no car stands anywhere, no swap");
                HomeMenu.On = true;
                Town.TownReturn.Clear();
                carB.standAt = "";

                // ---- 3. the insurer on the road ----
                carA.insCover = Insurance.Liability;
                Check(!HomeCalls.RoadCovered(s, carA), "liability cover: the road rows charge the seat");
                carA.insCover = Insurance.Full;
                s.roadsideMonth = 0;
                s.roadsideUsed = 0;
                if (Insurance.On)
                {
                    Check(HomeCalls.RoadCovered(s, carA) && HomeCalls.RoadCoverWords(s) == "COVERED - 2 OF 2 LEFT",
                          "full cover: the row says COVERED - 2 OF 2 LEFT", HomeCalls.RoadCoverWords(s));
                    m0 = s.money;
                    HomeCalls.UseRoadCover(s, "tow truck home");
                    Check(s.money == m0 && HomeCalls.RoadsideLeft(s) == 1 && HomeCalls.RoadCoverWords(s) == "COVERED - 1 OF 2 LEFT",
                          "a covered call-out: nothing paid, one off the month", HomeCalls.RoadCoverWords(s));
                    HomeCalls.UseRoadCover(s, "fuel truck call-out");
                    Check(!HomeCalls.RoadCovered(s, carA) && HomeCalls.RoadsideLeft(s) == 0, "none left this month: the price as before");
                    Check(HomeCalls.RoadsideRefusal(s, carA) != null, "and the insurer's phone line refuses too (one count for both)");
                    s.roadsideUsed = 0;
                    HomeMenu.On = false;
                    Check(!HomeCalls.RoadCovered(s, carA), "LAB homemenu OFF: the seat pays, as before");
                    HomeMenu.On = true;
                }
                else Check(!HomeCalls.RoadCovered(s, carA), "insurance off: no cover on the road");

                // ---- 4. the hidden shops by road ----
                var night = Places.ById(Relations.NightShiftId);
                var spray = Places.ById(Relations.SprayId);
                Check(night != null && spray != null && !Relations.Drivable(s, night) && Relations.DrivableShops(s).Count == 0,
                      "not known: no hidden shop is a destination");
                Places.Learn(s, Relations.NightShiftId, "test", quiet: true);
                Check(Relations.Drivable(s, night) && !Relations.Drivable(s, spray) && Relations.DrivableShops(s).Count == 1,
                      "THE NIGHT SHIFT known: it is a destination, UNIT 9 SPRAY is not");
                Check(!Relations.Drivable(s, Places.ById("mechanic")), "an ordinary shop is not a hidden destination (it has its forecourt)");
                Check(Relations.DoorIndex(Relations.NightShiftId, 8) == 7 && Relations.DoorIndex(Relations.SprayId, 8) == 6 && Relations.DoorIndex(Relations.SprayId, 0) == -1,
                      "the door is the address its deliveries use (the last house; unit 9 one before it on 8 doors)",
                      Relations.DoorIndex(Relations.NightShiftId, 8) + "/" + Relations.DoorIndex(Relations.SprayId, 8));
                // The door opens the counter with the car outside, like a forecourt.
                s.activeCar = carA.id;
                Town.TownReturn.Pending = true;
                Town.TownReturn.VenueName = night.name;
                Town.TownReturn.CarId = carA.id;
                Check(CarWhere.HerePlace(s) == night && CarWhere.CarAt(s, carA, night) && CarWhere.CounterRefusal(s, carA, CarWhere.VenueMechanic) == null,
                      "walked in at its door: at THE NIGHT SHIFT's counter with the car there", CarWhere.CounterRefusal(s, carA, CarWhere.VenueMechanic));
                Check(HomeCalls.PricePlaceFor(carA, CarWhere.VenueMechanic) == Relations.NightShiftId, "and its own price is quoted");
                Town.TownReturn.Clear();
                Relations.On = false;
                Check(!Relations.Drivable(s, night) && Relations.DrivableShops(s).Count == 0, "LAB relations OFF: no destination, no door");
                Relations.On = true;
                HomeMenu.On = false;
                Check(!Relations.Drivable(s, night), "LAB homemenu OFF: no counter to drive to");
                HomeMenu.On = true;
                // One more door on the departure screen still fits a phone's column.
                {
                    const float FirstY = -128f;
                    float phone = MenuKit.DesignHeightHandheld;
                    float panel = phone - PSXRacing.Town.DepartScreen.PanelInset;
                    int doors = PSXRacing.Town.DepartScreen.DoorCount(false, false, true, true) + 1;
                    float pitch = PSXRacing.Town.DepartScreen.PitchFor(doors, FirstY, phone);
                    float used = Mathf.Abs(FirstY) + doors * pitch + PSXRacing.Town.DepartScreen.WayOut;
                    Check(doors == 5 && used <= panel - PSXRacing.Town.DepartScreen.BottomMargin,
                          "the departure screen: five doors (the hidden shops' row) and the way out fit a phone's column", used + " of " + panel);
                }
            }
            finally
            {
                HomeMenu.On = onWas;
                Relations.On = relWas;
                Relations.DriveDest = destWas;
                Relations.NowOverride = nowWas;
                HomeCalls.TaxiVisitOrd = taxiWas;
                Town.TownReturn.Clear();
            }
        }
    }
}
