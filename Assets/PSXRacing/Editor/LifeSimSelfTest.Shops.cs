using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE SHOPS (round SHOPS, 2026-12-13, save v32): a car stands at a place;
    /// the counter takes the money there and not at home; the tow truck both
    /// ways; the insurer's line, covered and not; the v32 step.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        static void TestShops()
        {
            Line("house menu - the shops (v32): a car at a place, the counter, the tow, the insurer:");
            bool onWas = HomeMenu.On;
            int taxiWas = HomeCalls.TaxiVisitOrd;
            string taxiVenueWas = HomeCalls.TaxiVenue, taxiPlaceWas = HomeCalls.TaxiPlaceId;
            try
            {
                // ---- v32 ----
                var old = JsonUtility.FromJson<LifeState>("{\"saveVersion\":31,\"day\":40,\"cars\":[{\"id\":\"a\",\"displayName\":\"A\"},{\"id\":\"b\",\"displayName\":\"B\"}]}");
                LifeSimManager.Migrate(old);
                Check(old.saveVersion >= 32 && old.saveVersion == new LifeState().saveVersion, "a v31 save comes through the v32 step to the current version", old.saveVersion);
                bool home = old.cars.Count == 2;
                foreach (var c in old.cars) home &= c.standAt == "" && !CarWhere.Away(old, c);
                Check(home, "the v32 step: every car starts at home");
                Check(old.roadsideUsed == 0 && old.roadsideMonth == 0, "and no roadside call-out is used");
                string once = JsonUtility.ToJson(old);
                LifeSimManager.Migrate(old);
                Check(JsonUtility.ToJson(old) == once, "a second pass changes nothing");
                LifeSimManager.MigrateToShops(null);
                Check(true, "the step throws nothing on a null");

                // ---- the house menu ON ----
                HomeMenu.On = true;
                HomeCalls.TaxiVisitOrd = -1;
                var s = LifeRules.SeedNewGame("SHOPS", 30, LifeRules.DefaultJobIndex);
                s.money = 5000;
                CarSpec spec = null;
                foreach (var cs in CarCatalog.All) if (!cs.IsRaceCar && !cs.IsRallyCar) { spec = cs; break; }
                Check(spec != null, "a road car in the catalog");
                if (spec == null) return;
                s.cars.Clear();
                var car = CarMarket.MakeOwnedCar(s, spec, 90, 5000f, spec.price);
                if (!s.cars.Contains(car)) s.cars.Add(car);
                s.activeCar = car.id;
                var second = spec != null ? CarMarket.MakeOwnedCar(s, spec, 80, 20000f, spec.price) : null;
                if (second != null && !s.cars.Contains(second)) s.cars.Add(second);

                // AT HOME: the shop's work is not paid for here.
                int m0 = s.money;
                string atHome = LifeRules.BuyService(s, car, 0);
                Check(atHome != null && atHome.Contains("counter") && s.money == m0,
                      "at home: a mechanic service is refused (done at the counter) and nothing is taken", atHome);
                Check(Inspection.BookPro(s, car, Inspection.Pro.Mechanic) != null && s.money == m0,
                      "at home: the professional inspection is refused too");
                Check(CarWhere.RefuseWork(s, car, CarWhere.VenueMechanic, counter: false) == null,
                      "a shop-fitted upgrade is still ordered from home (counter: false)");

                // THE TOW TO THE MECHANIC.
                Check(HomeCalls.TowRefusal(s, car, "") != null, "towing a car at home to home is refused", HomeCalls.TowRefusal(s, car, ""));
                int m1 = s.money;
                Check(HomeCalls.Tow(s, car, "mechanic") == null && s.money == m1 - CareerDrive.TowHookUp,
                      "towed to the mechanic: the hook-up paid to the driver", MenuKit.Money(m1 - s.money));
                Check(CarWhere.Away(s, car) && CarWhere.PlaceOf(s, car) == CarPlace.Mechanic && !CarWhere.HomeOrder(s).Contains(car),
                      "the car is away: at the mechanic, not at home", CarWhere.BlockedReason(s, car));
                Check(CarWhere.BlockedReason(s, car) == "AT " + CarWhere.MechanicName + " — " + (ShopTalk.On ? "NO ORDERS YET" : "READY TO COLLECT"),   // (v36: LifeSimSelfTest.PhoneTalk.cs)
                      "MY CARS says where it is", CarWhere.BlockedReason(s, car));
                Check(second == null || s.activeCar == second.id, "the keys go to the car still at home");
                Check(HomeCalls.Tow(s, car, "mechanic") != null, "towing it there again is refused");
                Check(LifeRules.BuyService(s, car, 0) != null, "still at home: no service on it");

                // THE CAB TO THE COUNTER, AND THE SERVICE PAID THERE.
                var mech = Places.ById("mechanic");
                Check(HomeCalls.TaxiToPlace(s, mech, "service") == null && CarWhere.HerePlace(s) == mech,
                      "a cab to the mechanic: the player stands at its counter");
                Check(CarWhere.CounterRefusal(s, car, CarWhere.VenueMechanic) == null, "with the car there, the counter takes the work");
                Check(CarWhere.CounterRefusal(s, car, CarWhere.VenuePaint) != null, "and the paint shop's work is not done here");
                int price = Clubs.MechanicPrice(s, car, LifeRules.ServiceCost(car, LifeRules.MechanicServices[0].cost));
                int m2 = s.money;
                Check(LifeRules.BuyService(s, car, 0) == null && s.money == m2 - price,
                      "a service ordered and paid at the counter, at the game's own price", MenuKit.Money(price));
                Check(HomeCalls.PlacePrice("mechanic", 123) == 123, "the one counter price is the base price today");

                // A JOB THAT KEEPS THE CAR, then waiting to be collected.
                CarWhere.NextBlock(s, out int rd, out int rs);
                s.pendingParts.Add(new PendingPart { carId = car.id, label = "TEST JOB", stat = "engine", add = 0, readyDay = rd + 1, readySlot = 0, venue = CarWhere.VenueMechanic });
                LifeRules.DropOff(s, car, CarWhere.VenueMechanic);
                Check(CarWhere.AwayJob(s, car) != null && car.standAt == "mechanic", "a job booked at the counter: the car is in the workshop");
                for (int i = 0; i < 16 && CarWhere.AwayJob(s, car) != null; i++) LifeRules.SpendActivitySlot(s, LifeRules.ActErrand);
                Check(CarWhere.AwayJob(s, car) == null && CarWhere.WaitingAt(s, car) && CarWhere.Away(s, car),
                      "on its day the job is done and the car WAITS at the shop", CarWhere.BlockedReason(s, car));
                Check(HomeCalls.CollectAndDriveHome(s, car) != null && CarWhere.Away(s, car), "it cannot be collected from home");
                Check(HomeCalls.TaxiToPlace(s, mech, "service") == null && HomeCalls.CollectAndDriveHome(s, car) == null &&
                      !CarWhere.Away(s, car) && s.activeCar == car.id,
                      "a cab there, and it is driven home: at home, the keys in hand");

                // DRIVEN TO THE PAINT SHOP AND LEFT (the forecourt, simulated).
                HomeCalls.TaxiVisitOrd = -1;
                Town.TownReturn.Pending = true;
                Town.TownReturn.VenueName = CarWhere.PaintName;
                Town.TownReturn.CarId = car.id;
                var paint = Places.ById("paint");
                Check(CarWhere.HerePlace(s) == paint && CarWhere.CounterRefusal(s, car, CarWhere.VenuePaint) == null,
                      "driven to the paint shop: its counter takes the work for the car outside");
                int m3 = s.money;
                Check(HomeCalls.LeaveAndCabHome(s, car, paint) == null && car.standAt == "paint" &&
                      s.money == m3 - HomeCalls.TaxiOneWayFare && !Town.TownReturn.Pending,
                      "left there, cab home: the one-way fare paid, the car at the paint shop", MenuKit.Money(m3 - s.money));
                Check(HomeCalls.Tow(s, car, "") == null && car.standAt == "" && !CarWhere.Away(s, car),
                      "towed home from where it stands");

                // THE INSURER: covered and not covered.
                Check(Places.IsKnown(s, "insurer") && Places.ById("insurer").name == HomeCalls.InsurerName, "the insurer has a number");
                car.insCover = Insurance.Liability;
                bool loan = Insurance.HasLoan(s, car);
                if (!loan)
                {
                    string not = HomeCalls.RoadsideRefusal(s, car);
                    Check(not != null && not.Contains("liability"), "liability cover: the line says plainly it is not covered", not);
                    Check(HomeCalls.Tow(s, car, "mechanic", insured: true) != null && !CarWhere.Away(s, car), "and sends no truck");
                }
                car.insCover = Insurance.Full;
                int m4 = s.money;
                if (Insurance.On)
                {
                    Check(HomeCalls.RoadsideLeft(s) == HomeCalls.RoadsideFreePerMonth, "full cover: the month's free call-outs", HomeCalls.RoadsideLeft(s));
                    Check(HomeCalls.Tow(s, car, "mechanic", insured: true) == null && s.money == m4 && CarWhere.Away(s, car),
                          "full cover: towed to the mechanic on the insurer, nothing paid");
                    car.fuel = 10f;
                    Check(HomeCalls.Tow(s, car, "", insured: true) == null && HomeCalls.BringFuelInsured(s, car) != null,
                          "towed home on the second call-out; a third this month is refused", HomeCalls.RoadsideRefusal(s, car));
                    Check(car.fuel == 10f && s.money == m4, "and nothing was charged or filled for it");
                }
                else Check(HomeCalls.RoadsideRefusal(s, car) != null, "insurance off: no roadside cover");

                // ---- the house menu OFF: as before ----
                HomeMenu.On = false;
                Town.TownReturn.Clear();
                HomeCalls.TaxiVisitOrd = -1;
                car.standAt = "mechanic";
                Check(!CarWhere.Away(s, car), "OFF: a stored place is ignored, the car is at home");
                int m5 = s.money;
                Check(LifeRules.BuyService(s, car, 0) == null && s.money < m5, "OFF: MY CARS takes the money for a service at home, as before");
                car.standAt = "";
            }
            finally
            {
                HomeMenu.On = onWas;
                Town.TownReturn.Clear();
                HomeCalls.TaxiVisitOrd = taxiWas;
                HomeCalls.TaxiVenue = taxiVenueWas;
                HomeCalls.TaxiPlaceId = taxiPlaceWas;
            }
        }
    }
}
