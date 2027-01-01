using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A car that does not run, the whole way (life152, slide 9): seen before and after he looks, bought at the yard and out of the
    /// paper, trucked home, every repair by the shops' own doors until it drives; the dead ends on the way; and what it earns.
    /// On a COPY of the owner's career when PSX_PC152_SAVE names one.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        static readonly Vector2 ShellScreen = new Vector2(2572, 1447);

        static LifeState HisCopy()
        {
            string his = System.Environment.GetEnvironmentVariable("PSX_PC152_SAVE");
            if (!string.IsNullOrEmpty(his) && File.Exists(his)) { ptS = BenchLoad(File.ReadAllText(his), out _); ptCar = ptS.ActiveCar; }
            else { PtCareer(20000); ptS.garageSlots = 6; }
            ptS.newspaper.RemoveAll(l => l.shell); ptS.yardShells.Clear();
            ptS.slotIndex = 1; ptS.jobFrom = Duty.Ord(ptS.day + 400, 0); ptS.debugMode = false;   // (what a player reads, not the bench)
            Relations.NowOverride = null; ShopTalk.Ringing = null; PhoneLine.HangUp(); HomeCalls.TaxiVisitOrd = -1; Town.TownReturn.Clear();
            Playing(ptS);
            return ptS;
        }

        /// <summary>A shell for sale: the yard's own, or one written into the paper as RefreshListings writes it.</summary>
        static CarListing ShellFor(LifeState s, bool yard, System.Func<OwnedCar, bool> want)
        {
            if (yard)
            {
                for (int i = 0; i < 900; i++)
                {
                    s.yardShells.Clear();
                    var l = Shells.Roll(s, new System.Random(i), s.day + 5);
                    if (l != null && want(Shells.Car(s, l, "x"))) return l;
                }
                s.yardShells.Clear();
                return null;
            }
            var r = new System.Random(77);
            for (int i = 0; i < 6000; i++)
            {
                var spec = CarCatalog.All[r.Next(CarCatalog.All.Count)];
                if (!CarFacts.CareerSells(spec) || spec.modelYear > 1994) continue;
                var l = new CarListing { specId = spec.id, displayName = spec.name, odoMiles = 50000 + r.Next(110000), cond = 40, price = CarMarket.ListingPrice(spec.price, 40, false), problem = "", expiresDay = s.day + 6 };
                Shells.InThePaper(s, l, spec);
                if (l.shell && want(Shells.Car(s, l, "x"))) { s.newspaper.Add(l); return l; }
            }
            return null;
        }

        static void TestShellWholeWay()
        {
            ShellDoors();
            foreach (bool yard in new[] { true, false })
            {
                Line("A SHELL, THE WHOLE WAY: " + (yard ? "FROM THE YARD" : "OUT OF THE PAPER"));
                var s = HisCopy();
                var ad = ShellFor(s, yard, c => c.noWheels == yard && c.faults.Count(f => f.hidden) >= 3 && c.faults.Exists(f => f.id == DamageModel.PanelId));
                Check(ad != null, "one is for sale");
                if (ad == null) continue;
                var v = Viewings.Open(s, ad, yard ? "yard" : "paper");
                var car = v.car;
                s.activeViewing = v.key;

                // ---- BEFORE he looks ----
                var hid = car.faults.Where(f => f.hidden).Select(f => f.label).ToList();
                Line("    " + ad.displayName + " " + MenuKit.Money(ad.price) + "; to see: " + string.Join(", ", car.faults.Where(f => !f.hidden).Select(f => f.label)) + (car.noWheels ? ", no wheels" : "") + "; not told: " + string.Join(", ", hid));
                Check(car.faults.All(f => f.hidden != (Workbench.InPlainView(f) || BodyShop.Sends(f.id) || f.id == DamageModel.LampId)), "told: what anybody sees; not told: what is inside", string.Join(", ", car.faults.Select(f => f.id + (f.hidden ? " hidden" : ""))));
                using (var p = new PageHand("buy", ShellScreen, ("buyTarget", ad)))
                    Check(p.Says("NOT RUN") && !p.Says("OF WORK") && !p.Says("Seized") && hid.All(h => !p.Says(h)), "the advert: it does not run, and no sum of work", p.Words().Replace("\n", " | "));
                using (var p = new PageHand("viewing", ShellScreen))
                    Check(p.Says("NOT LOOKED AT IT YET") && p.Says("they do not know why") && !p.Says("Seized") && !p.Says("FOUND SO FAR") && !p.Says(MenuKit.Money(LifeRules.EngineJobPrice(car, LifeRules.JobRebuild))) && hid.All(h => !p.Says(h)),
                          "the car's page before he looks: no engine price, no sum, nothing hidden", p.Words().Replace("\n", " | "));

                // ---- not enough money, a full garage ----
                int had = s.money;
                s.money = Mathf.Max(0, v.offerPrice - 1);
                using (var p = new PageHand("viewing", ShellScreen)) Check(!p.Press("PAY_CASH") && p.Says("YOU HAVE") && Viewings.Adopt(s, v, Viewings.FinanceFor(s, v)[0]) != null && s.cars.IndexOf(car) < 0, "a dollar short: not sold");
                s.money = Mathf.Max(had, 60000);
                int slots = Room.GarageSlots(s), extra = 0;
                while (s.cars.Count < slots) { CarMarket.MakeOwnedCar(s, CarCatalog.All.First(c => CarFacts.CareerSells(c)), 60, 90000, 1000); extra++; }
                using (var p = new PageHand("viewing", ShellScreen)) Check(!p.Press("PAY_CASH") && p.Says("GARAGE IS FULL (" + slots + ")") && Viewings.Adopt(s, v, Viewings.FinanceFor(s, v)[0]) != null && s.money >= 60000, "the garage full (" + slots + "): not sold, nothing paid");
                while (s.cars.Count >= slots) s.cars.RemoveAt(s.cars.Count - 1);

                // ---- he looks: the walk-round, then under it ----
                int ask = v.offerPrice;
                using (var p = new PageHand("viewing", ShellScreen))
                {
                    Check(p.Press("VIEW_LOOK") && p.Says("Seized engine") && p.Says("FOUND SO FAR"), "LOOK IT OVER: why it does not run, and what is known so far");
                    Check(car.faults.Where(f => f.hidden).All(f => !p.Says(f.label)), "what he missed is not on the page", string.Join(", ", car.faults.Where(f => f.hidden).Select(f => f.label)));
                }
                for (int day = 0; day < 4 && car.faults.Exists(f => f.hidden); day++)
                {
                    car.inspectDay = s.day; car.inspectedSubs.Clear();
                    foreach (var c in Inspection.Order) foreach (var sub in Inspection.SubsOf(c)) Inspection.Check(s, car, c, sub);
                }
                Check(car.faults.Count(f => f.hidden) < hid.Count && v.offerPrice < ask && v.offerPrice >= Mathf.FloorToInt(ask * 0.34f), "GET UNDER IT: more is found, and it comes off the price", MenuKit.Money(ask) + " to " + MenuKit.Money(v.offerPrice) + ", still hidden " + car.faults.Count(f => f.hidden));
                foreach (var f in car.faults) if (hid.Contains(f.label) && f.id != "trans_slip") { f.hidden = f.id == "cooling_fail"; f.diagnosed = !f.hidden; }   // (one that he missed goes home with it)
                int price = v.offerPrice, cash = s.money, day0 = s.day;
                using (var p = new PageHand("viewing", ShellScreen)) Check(p.Press("PAY_CASH") && p.Get<string>("tab") == "garage" && s.cars.Contains(car) && s.money == cash - price, "bought on the page, the truck home in the price", MenuKit.Money(cash - s.money));
                if (!s.cars.Contains(car)) continue;
                if (!yard) { s.cars.RemoveAll(c => c != car); s.pendingParts.RemoveAll(p => p.carId != car.id); }   // (out of the paper: his ONLY car)
                s.activeCar = car.id;

                // ---- at home, dead: nothing starts with it ----
                ShellGoesNowhere(s, car, "at home");
                using (var p = new PageHand("carmenu", ShellScreen, ("garageCarId", car.id)))
                    Check(p.Says("DESTROYED") && !p.Says("let go out on the road") && !p.Says(car.faults.First(f => f.hidden).label), "MY CARS: the engine is dead, and what he did not find is not told", p.Words().Replace("\n", " | "));
                if (!yard)
                {
                    Check(CarMarket.QuickSell(s, car) != null && Room.JunkIt(s, car) != null && s.cars.Count == 1, "his only car: not sold and not junked away");
                    s.laidOff = false; s.jobFrom = Duty.NowOrd(s); for (int i = 0; i < 80 && !WorkSchedule.CanClockOn(s); i++) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
                    int owed = s.pendingSalary, m0 = s.money;
                    using (var p = new PageHand("jobs", ShellScreen))
                    {
                        bool walk = p.Press("JOB_WALK"); if (walk && !s.workedToday) p.Call("DoWork");
                        Check(walk && s.workedToday && (s.pendingSalary > owed || s.money > m0), "he walks to work and is paid: a dead car is no end of the career", p.Buttons());
                    }
                    s.jobFrom = Duty.Ord(s.day + 400, 0);
                    Check(HomeCalls.TaxiToPlace(s, Places.ById("junkyard") ?? ptShop, "junkyard") == null, "a cab takes him where he wants");
                    HomeCalls.TaxiVisitOrd = -1;
                    CarMarket.RefreshListings(s);
                    var other = s.newspaper.Find(l => !l.shell);
                    if (other != null) using (var p = new PageHand("buy", ShellScreen, ("buyTarget", other))) Check(p.Has("SEE_IT") && !(bool)p.Call("SeeItInCharlotte", other), "and he can still go to see another car (not in this one)");
                }

                // ---- wheels ----
                if (yard)
                {
                    Check(Shells.NeedsWheels(s) == car || s.wheelRack.Count > 0, "the yard has a set for it");
                    if (s.wheelRack.Count == 0) Shells.BuyWheelSet(s, car); else car.tires = Mathf.Max(car.tires, 45f);
                    Check(WheelSets.CanFit(s, car), "it stands on stands: they go on");
                    WheelSets.Fit(s, car, CarCatalog.Get(car), s.wheelRack[0]);
                    Toolbox.SetRaise(s, car, Toolbox.Raise.Ground);
                    ShellGoesNowhere(s, car, "with wheels on");
                }

                // ---- the shops by phone; the yard's one sees the paint shop first ----
                ptS = s; ptCar = car;
                if (yard) { ShellBody(s, car, true); car = ptCar; s = ptS; }
                ShellEngine(s, car); s = ptS; car = ptCar;
                if (!yard) { ShellBody(s, car, false); s = ptS; car = ptCar; }

                // ---- home, looked over, the rest repaired, gas ----
                if (CarWhere.StandPlace(s, car) != null) { string no = HomeCalls.Tow(s, car, ""); Check(no == null, "home again on the truck", no); }
                int looks = 0;
                if (!s.tools.Contains(Toolbox.Jack)) s.tools.Add(Toolbox.Jack);   // (he has bought the jack and its stands)
                for (; looks < 40 && car.faults.Exists(f => f.hidden); looks++)
                {
                    Toolbox.SetRaise(s, car, Toolbox.Raise.Stands);
                    Inspection.Enter(s, car);
                    foreach (var c in Inspection.Order) foreach (var sub in Inspection.SubsOf(c)) Inspection.Check(s, car, c, sub);
                    LifeRules.Sleep(s);
                }
                Check(!car.faults.Exists(f => f.hidden), "what was still hidden is found at home by looking", looks + " looks");
                foreach (var f in car.faults.ToList())
                {
                    if (!car.faults.Contains(f)) continue;
                    var venue = BodyShop.VenueFor(f.id); string at = venue == FaultCatalog.Venue.Paint ? BodyShop.Shop.id : "mechanic";
                    if (CarWhere.StandPlace(s, car)?.id != at) HomeCalls.Tow(s, car, at);
                    HomeCalls.TaxiVisitOrd = Duty.NowOrd(s); HomeCalls.TaxiPlaceId = at;
                    string no = LifeRules.OrderRepair(s, car, f, venue);
                    Check(no == null, "repaired: " + f.label, no);
                    for (int i = 0; i < 200 && s.pendingParts.Exists(x => x.carId == car.id); i++) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
                }
                HomeCalls.TaxiVisitOrd = -1;
                if (CarWhere.StandPlace(s, car) != null) HomeCalls.Tow(s, car, "");
                Toolbox.SetRaise(s, car, Toolbox.Raise.Ground);
                if (car.fuel <= 5f) Check(HomeCalls.BringFuel(s, car) == null, "gas brought to the house");
                s.activeCar = car.id;
                Check(LifeRules.DriveRefusal(s, car) == null && !Viewings.WontPullAway(car) && car.faults.Count == 0 && !car.engineBlown, "it runs, nothing is wrong with it", LifeRules.DriveRefusal(s, car) ?? string.Join(", ", car.faults.Select(f => f.label)));
                using (var p = new PageHand("main", ShellScreen))
                {
                    Check((bool)p.Call("CarIsHere"), "the last gate before a drive lets it through");
                    RaceHandoff.ClearAll();
                    s.trackIndex = TrackCatalog.All.ToList().FindIndex(t => !t.city && TrackCatalog.Offered(System.Array.IndexOf(TrackCatalog.All, t)));
                    try { p.Call("StartRace", true, null, 1, -1); } catch (System.Exception) { }   // (the editor does not load the scene; all before that has happened)
                    if (!RaceHandoff.FromLifeSim) try { p.Call("StartRace", true, null, 1, -1); } catch (System.Exception) { }
                    Check(RaceHandoff.FromLifeSim && RaceHandoff.CarId == car.id, "a drive starts with it", RaceHandoff.CarId);
                    RaceHandoff.ClearAll();
                }
                using (var p = new PageHand("carmenu", ShellScreen, ("garageCarId", car.id)))
                    Check(!p.Says("DESTROYED") && p.Says("NO KNOWN FAULTS") && p.Says(LifeRules.ConditionLabel(car.engine)) && p.Says(LifeRules.ConditionLabel(car.tires)), "MY CARS: what it is worth now", p.Words().Replace("\n", " | "));
                Line("    " + (s.day - day0) + " days, " + MenuKit.Money(cash - s.money) + " in all; engine " + car.engine.ToString("0") + ", tires " + car.tires.ToString("0") + ", body " + car.carHP.ToString("0") + ", paint " + car.paint.ToString("0") + "; worth " + MenuKit.Money(CarMarket.CarValue(car)));
            }
            ShellHalfDone();
        }

        /// <summary>Every page that starts a drive asks the one gate first; only a seller's test drive has its own (TowOnly).</summary>
        static void ShellDoors()
        {
            Line("NO DRIVE STARTS WITH A CAR THAT DOES NOT RUN");
            var open = new List<string>(); int n = 0;
            foreach (var file in Directory.GetFiles(Path.Combine(Application.dataPath, "PSXRacing/Scripts/LifeSim"), "LifeHomeScreen*.cs"))
            {
                string src = File.ReadAllText(file);
                foreach (Match m in Regex.Matches(src, @"RaceHandoff\.FromLifeSim = true"))
                {
                    int from = src.LastIndexOf("\n        void ", m.Index), other = src.LastIndexOf("\n        bool ", m.Index);
                    from = Mathf.Max(from, other); n++;
                    string body = src.Substring(from, m.Index - from), name = body.Trim().Split('(')[0];
                    if (!body.Contains("CarIsHere()") && !name.EndsWith("StartTestDrive")) open.Add(Path.GetFileName(file) + " " + name);
                }
            }
            Check(n >= 9 && open.Count == 0, n + " starts, every one asks CarIsHere", string.Join(", ", open));
        }

        static void ShellGoesNowhere(LifeState s, OwnedCar car, string where)
        {
            using (var p = new PageHand("main", ShellScreen))
            {
                RaceHandoff.ClearAll();
                string drives = s.activeCar; s.activeCar = car.id;
                foreach (var (m, args) in new[] { ("StartFreeRoam", new object[] { null }), ("StartWork", new object[0]), ("StartTown", new object[0]), ("StartRace", new object[] { false, null, -1, -1 }), ("StartRace", new object[] { true, null, 1, -1 }) })
                    try { p.Call(m, args); } catch (System.Exception e) { Check(false, where + ": " + m, e.Message.Split('\n')[0]); }
                Check(!(bool)p.Call("CarIsHere") && !RaceHandoff.FromLifeSim && LifeRules.DriveRefusal(s, car) != null, where + ": no free roam, no drive to work, no race with it", LifeRules.DriveRefusal(s, car));
                s.activeCar = drives;
            }
            var others = s.cars.ToList(); s.cars.RemoveAll(c => c != car);
            var jobs = s.pendingParts.ToList(); s.pendingParts.RemoveAll(p => p.IsEngineJob);
            if (car.engineBlown) Check(!Events.All.Any(e => Events.HasEligibleCar(s, e)), where + ": it is no car for an event");
            s.cars.Clear(); s.cars.AddRange(others); s.pendingParts.Clear(); s.pendingParts.AddRange(jobs);
        }

        /// <summary>Save, and load what was saved, as closing the game and opening it does; the car is the same.</summary>
        static void ShellSaved(ref LifeState s, ref OwnedCar car, string when)
        {
            string id = car.id, was = JsonUtility.ToJson(car); int jobs = s.pendingParts.Count, rack = s.wheelRack.Count;
            BenchHoldSaves(false);
            LifeSimManager.Save();
            s = LifeSimManager.Reload();
            car = s.FindCar(id); ptS = s; ptCar = car;
            Check(car != null && JsonUtility.ToJson(car) == was && s.pendingParts.Count == jobs && s.wheelRack.Count == rack, "saved and loaded " + when + ": the same car, the same jobs", s.pendingParts.Count + " of " + jobs);
        }

        static Talk ShellSend(LifeState s, OwnedCar car, Place shop, string first)
        {
            var at = CarWhere.StandPlace(s, car);
            var t = PhoneTalk.Call(s, shop);
            if (at == null)
            {
                Check(Say(t, first), "on the phone to " + shop.name + ": he brings one in", Offers(t));
                if (t.node == "shop.which") { var a = t.Answers().FirstOrDefault(x => x.key == "car" && (x.under == null || x.under(t) == "WON'T DRIVE")); Check(a != null, "the dead one is among the cars they ask about", Offers(t)); if (a != null) t.Choose(a); t.car = car; }
                if (t.node == "shop.what") Say(t, "lookover");
                Check(t.car == car && t.node == "shop.how" && !Offered(t, "drive") && Say(t, "truck") && t.door != null && t.door.StartsWith("tow"), "it does not run: only the truck is offered", Offers(t));
            }
            string no = HomeCalls.Tow(s, car, shop.id);
            Check(no == null && CarWhere.StandPlace(s, car) == shop, "the truck brings it to " + shop.name, no);
            return PhoneTalk.Call(s, shop);
        }

        static void ShellEngine(LifeState s, OwnedCar car)
        {
            var shop = Places.ById("mechanic");
            ShellSend(s, car, shop, "bring");
            for (int i = 0; i < 40 && PtCase != null && PtCase.state != ShopTalk.Estimate; i++) { if (PtCase.state == ShopTalk.Here) ShopTalk.StartLook(s, car, shop, false); LifeRules.SpendActivitySlot(s, LifeRules.ActSleep); }
            var t = PhoneTalk.Call(s, shop, car);
            Check(t.node == "shop.engine" && Offered(t, "rebuild") && Offered(t, "swap"), "they looked: the engine, rebuilt or a used one", t.node + " " + Offers(t));
            Say(t, "rebuild"); if (t.node == "shop.estimate") { if (!Say(t, "all") && !Say(t, "all.two")) Say(t, "all.one"); }
            Check(PtCase != null && PtCase.state == ShopTalk.Working && s.pendingParts.Exists(p => p.carId == car.id && p.IsEngineJob), "ordered on the phone", PtCase?.state.ToString());
            ShellGoesNowhere(s, car, "on the lift");
            Check(CarMarket.QuickSell(s, car) != null && Room.JunkIt(s, car) != null, "not sold and not junked from the lift");
            ShellSaved(ref s, ref car, "with the engine out");
            int day = s.day; for (int i = 0; i < 12 && s.day < day + 2; i++) LifeRules.Sleep(s);
            Check(s.day > day && car.engineBlown, "two days slept away: the engine is not in yet");
            PtWait(() => PtCase == null || PtCase.state != ShopTalk.Working, true, 80);
            Check(!car.engineBlown && car.engine > 90f, "the engine is in", car.engine.ToString("0"));
        }

        static void ShellBody(LifeState s, OwnedCar car, bool dead)
        {
            var shop = BodyShop.Shop;
            s_Known(shop);
            var t = ShellSend(s, car, shop, "paint.body");
            if (t.node == "shop.here") Say(t, "look");
            for (int i = 0; i < 40 && PtCase != null && PtCase.state != ShopTalk.Estimate; i++) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
            t = PhoneTalk.Call(s, shop, car);
            Check(t.node == "shop.estimate" && PtCase.jobs.Contains("svc:" + BodyShop.Index(BodyShop.Full)) && PtCase.jobs.Contains(BodyShop.PaintCode), "they walk round it: body work and paint", t.node + " " + (PtCase != null ? string.Join(" ", PtCase.jobs) : ""));
            if (!Say(t, "all") && !Say(t, "all.two")) Say(t, "all.one");
            Check(PtCase != null && PtCase.state == ShopTalk.Working, "ordered", PtCase?.state.ToString());
            ShellSaved(ref s, ref car, "at the paint shop");
            PtWait(() => PtCase == null || PtCase.state == ShopTalk.Ready, true, 80);
            Check(car.carHP >= BodyShop.Straight - 0.5f && car.paint >= 99f && !car.faults.Exists(f => f.id == DamageModel.PanelId), "straight and painted", car.carHP + " / " + car.paint);
            if (!dead) return;
            // it stands there ready and does not run: he cannot fetch it, only the truck can
            HomeCalls.TaxiVisitOrd = Duty.NowOrd(s); HomeCalls.TaxiPlaceId = shop.id;
            Check(HomeCalls.CollectAndDriveHome(s, car) != null && CarWhere.StandPlace(s, car) == shop, "ready, and still no engine: he cannot drive it away");
            HomeCalls.TaxiVisitOrd = -1;
            t = PhoneTalk.Call(s, shop);
            Check(!Offered(t, "cab") && Offered(t, "towhome"), "no cab to fetch it, the truck brings it", Offers(t));
        }

        /// <summary>Half finished and given up: sold, junked, advertised; nothing of it stays behind.</summary>
        static void ShellHalfDone()
        {
            Line("HALF FINISHED AND GIVEN UP");
            foreach (string how in new[] { "sell", "ad", "junk" })
            {
                var s = HisCopy(); s.money = 60000;
                if (s.cars.Count < 2) CarMarket.MakeOwnedCar(s, CarCatalog.All.First(c => CarFacts.CareerSells(c)), 60, 90000, 1000);
                while (s.cars.Count >= Room.GarageSlots(s)) s.cars.RemoveAt(s.cars.Count - 1);
                var ad = ShellFor(s, true, c => c.noWheels);
                var v = Viewings.Open(s, ad, "yard");
                Viewings.Adopt(s, v, Viewings.FinanceFor(s, v)[0]);
                var car = v.car; ptS = s; ptCar = car;
                HomeCalls.Tow(s, car, BodyShop.Shop.id);
                HomeCalls.TaxiVisitOrd = Duty.NowOrd(s); HomeCalls.TaxiPlaceId = BodyShop.Shop.id;
                Paint.Respray(s, car, 0);
                for (int i = 0; i < 80 && s.pendingParts.Exists(p => p.carId == car.id); i++) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
                HomeCalls.TaxiVisitOrd = -1;
                HomeCalls.Tow(s, car, "");
                for (int i = 0; i < 30; i++) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
                Check(car.engineBlown && car.noWheels, how + ": five days on it stands as it stood");
                int cash = s.money, worth = CarMarket.CarValue(car); string no = null;
                if (how == "sell") no = CarMarket.QuickSell(s, car);
                else if (how == "junk") no = Room.JunkIt(s, car);
                else
                {
                    no = CarMarket.ListForSale(s, car);
                    for (int i = 0; i < 120 && !s.carAds.Exists(a => a.carId == car.id && a.offerAmount > 0); i++) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
                    var offer = s.carAds.Find(a => a.carId == car.id); cash = s.money;
                    no = no ?? (offer != null ? CarMarket.AcceptOffer(s, offer) : "no advert");
                }
                Check(no == null && !s.cars.Contains(car) && s.money > cash && !s.pendingParts.Exists(p => p.carId == car.id) && !s.carAds.Exists(a => a.carId == car.id) && s.activeCar != car.id,
                      how + ": it is gone, he is paid, nothing of it is left", no ?? MenuKit.Money(s.money - cash) + " of a worth of " + MenuKit.Money(worth));
            }
        }

        // =================== painted and sold with its engine dead ===================

        /// <summary>A car's worth as PC151 has it (6dd7da92, CarMarket.CarValue), written out again.</summary>
        static int WorthPc151(OwnedCar car)
        {
            float cond = (car.engine * 0.30f + car.tires * 0.15f + car.carHP * 0.30f + car.paint * 0.25f) / 100f, miles = Mathf.Max(0.20f, 1f - car.odoMiles / 200000f);
            float whole = (car.catalogPrice > 0 ? car.catalogPrice : car.paidPrice) * cond * miles;
            return Mathf.RoundToInt(whole * DamageHomes.ValueMult(car) - VisualOnly.PriceOff(car, whole));
        }

        static void AtTheShop(LifeState s, OwnedCar car, Place shop, System.Action order)
        {
            HomeCalls.Tow(s, car, shop.id);
            HomeCalls.TaxiVisitOrd = Duty.NowOrd(s); HomeCalls.TaxiPlaceId = shop.id;
            order();
            for (int i = 0; i < 120 && s.pendingParts.Exists(p => p.carId == car.id); i++) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
            HomeCalls.TaxiVisitOrd = -1;
            HomeCalls.Tow(s, car, "");
            for (int i = 0; i < 12 && CarWhere.Away(s, car); i++) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
        }

        /// <summary>The coordinator's rule of 12-31: a car bought as a shell that has not run since brings half of its share at most and
        /// never more than was paid for it and its body and paint work; once it runs, and for every other car, all is as in PC151.</summary>
        static void TestShellSoldDead()
        {
            Line("PAINTED AND SOLD WITH ITS ENGINE DEAD");
            Line("    car | paid, body and paint | worth in PC151's way, now | dealer, trade-in, the best of 200 offers");
            string M(float n) => MenuKit.Money(Mathf.RoundToInt(n));
            var make = typeof(Shells).GetMethod("Make", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            foreach (var (name, miles) in new[] { ("Chevrolet Camaro Z28 302 `69", 373000f), ("Mitsubishi FTO GR `94", 79000f), ("Mitsubishi FTO GPX `94", 49000f), ("NISMO 270R `94", 48000f), ("Nissan SKYLINE GT-R N1 (R33) `95", 50000f) })
            {
                var spec = CarCatalog.All.FirstOrDefault(c => c.name == name);
                Check(spec != null, "in the catalog", name); if (spec == null) continue;
                var s = HisCopy(); s.money = 300000; Room.ForgetQuotes();
                if (s.cars.Count < 2) CarMarket.MakeOwnedCar(s, CarCatalog.All.First(c => CarFacts.CareerSells(c)), 60, 90000, 1000);
                while (s.cars.Count >= Room.GarageSlots(s)) s.cars.RemoveAt(s.cars.Count - 1);
                var l = new CarListing { specId = spec.id, displayName = spec.name, price = spec.price / 2, cond = 50, odoMiles = miles, yard = true, problem = "", expiresDay = s.day + 5 };
                Check((bool)make.Invoke(null, new object[] { s, l, spec }), "a shell of it", name);
                s.yardShells.Add(l);
                var v = Viewings.Open(s, l, "yard"); int cash = s.money;
                string no = Viewings.Adopt(s, v, Viewings.FinanceFor(s, v)[0]);
                var car = v.car; ptS = s; ptCar = car;
                int paid = cash - s.money, body = 0;
                Check(no == null && car.shellIn == paid && Shells.StillDead(car), name + ": bought, and marked", no ?? M(car.shellIn));
                AtTheShop(s, car, BodyShop.Shop, () => { int c = s.money; no = LifeRules.BuyService(s, car, BodyShop.Index(BodyShop.Full)) ?? Paint.Respray(s, car, 0); body = c - s.money; });
                int was = WorthPc151(car), now = CarMarket.CarValue(car);
                Check(no == null && body > 0 && car.carHP >= BodyShop.Straight - 0.5f && car.paint > 99f && car.engineBlown && car.shellIn == paid + body, "straight, painted, dead; what he has in it", no ?? M(car.shellIn) + " = " + M(paid) + " + " + M(body));
                Check(now > 0 && now <= was / 2 + 1 && now <= paid + body, "worth half of its share at most, and no more than he has in it", M(now) + " of " + M(was));

                // three ways to sell it, each on the career saved and loaded
                int Sold(string how)
                {
                    var c = BenchLoad(JsonUtility.ToJson(s), out _); var x = c.FindCar(car.id); Playing(c);
                    if (x == null || x.shellIn != paid + body || CarMarket.CarValue(x) != now) { Check(false, how + ": saved and loaded, the mark is there", x?.shellIn.ToString()); return 0; }
                    int from = c.money; string why;
                    if (how == "dealer") why = CarMarket.QuickSell(c, x);
                    else if (how == "trade") { Room.ForgetQuotes(); Room.Appraise(c, x); why = Room.TradeIn(c, x); }
                    else
                    {
                        why = CarMarket.ListForSale(c, x); var ad = c.carAds.Find(a => a.carId == x.id); int best = 0;
                        for (int i = 0; i < 400 && ad != null; i++) { ad.offerAmount = 0; c.day += LifeRules.IsWeekend(c.day) ? 1 : 0; CarMarket.GenerateOffers(c); best = Mathf.Max(best, ad.offerAmount); }
                        if (ad != null) { ad.offerAmount = best; why = CarMarket.AcceptOffer(c, ad); }
                    }
                    Check(why == null && !c.cars.Contains(x), how + ": sold", why);
                    return c.money - from;
                }
                int dealer = Sold("dealer"), trade = Sold("trade"), offer = Sold("offer");
                Playing(s);
                Line("    " + name + " | " + M(paid) + ", " + M(body) + " | " + M(was) + ", " + M(now) + " | " + M(dealer) + ", " + M(trade) + ", " + M(offer));
                Check(dealer > 0 && trade > 0 && offer > 0 && Mathf.Max(dealer, trade, offer) <= paid + body, "no way of selling it dead brings back more than he put in", M(Mathf.Max(dealer, trade, offer)) + " of " + M(paid + body));

                if (!name.Contains("R33")) continue;
                // ---- the last one gets its engine ----
                AtTheShop(s, car, Places.ById(CarWhere.DefaultPlaceId(CarWhere.VenueMechanic)), () => no = LifeRules.OrderEngineJob(s, car, LifeRules.JobRebuild));
                Check(no == null && !car.engineBlown && car.shellIn == 0 && CarMarket.CarValue(car) == WorthPc151(car) && CarMarket.CarValue(car) > was, "its engine runs: the normal worth, and the mark is gone", no ?? M(CarMarket.CarValue(car)));
                int full = CarMarket.CarValue(car);
                { var c = BenchLoad(JsonUtility.ToJson(s), out _); int from = c.money; string why = CarMarket.QuickSell(c, c.FindCar(car.id)); Check(why == null && c.money - from == Mathf.RoundToInt(full * 0.5f), "finished and sold to the dealer: half of it, as in PC151", why ?? M(c.money - from)); Playing(s); }
                car.engineBlown = true; car.engine = 0f;
                Check(CarMarket.CarValue(car) == WorthPc151(car), "it lets go again later: a car like any other", M(CarMarket.CarValue(car)));
            }

            // ---- his own cars, each with its engine dead ----
            var his = HisCopy(); string off = null; int cars = 0;
            foreach (var c in his.cars)
            {
                if (c.shellIn != 0 || CarMarket.CarValue(c) != WorthPc151(c)) off = off ?? c.displayName + " as it stands";
                c.engineBlown = true; c.engine = 0f; cars++;
                if (CarMarket.CarValue(c) != WorthPc151(c)) off = off ?? c.displayName + ": " + CarMarket.CarValue(c) + ", in PC151 " + WorthPc151(c);
                BodyShopPay(his, c);
                if (c.shellIn != 0) off = off ?? c.displayName + " was marked by a paint job";
            }
            Check(cars > 0 && off == null, "his own cars, sound and with a dead engine: the same worth as in PC151", off ?? cars + " cars");
        }

        static void BodyShopPay(LifeState s, OwnedCar c) { s.money += 5000; ShopTalk.Pay(s, c, CarWhere.VenuePaint, 500, "REPAINT"); }

        // =================== what it earns ===================

        class ShellSum { public string name; public int buy, best, rebuild, swap, worthR, worthS, halfCost, halfWorth, floor; }

        /// <summary>How long an advert stands until an offer of at least this share comes, and what it is: the game's own offers.</summary>
        static (float days, float share) OfferAfter(float least)
        {
            PtCareer(1000); var s = ptS; float days = 0f, share = 0f; const int N = 300;
            for (int i = 0; i < N; i++)
            {
                s.carAds.Clear(); s.mail.Clear(); s.day = 40 + i % 7;
                CarMarket.ListForSale(s, ptCar);
                var ad = s.carAds[0]; int from = s.day; float worth = CarMarket.CarValue(ptCar);
                do { ad.offerAmount = 0; s.day++; CarMarket.GenerateOffers(s); } while (ad.offerAmount <= 0 || ad.offerAmount < worth * least);
                days += s.day - from; share += ad.offerAmount / worth;
            }
            return (days / N, share / N);
        }

        /// <summary>Hundreds of shells worked out: what one costs, what the work costs, and what each way of selling pays.</summary>
        static void TestShellMoney()
        {
            Line("WHAT A SHELL EARNS");
            var wait = OfferAfter(0.85f); var first = OfferAfter(0f);
            const int Work = 10;   // days: paint shop 2 + 1, the engine 5, a day each way
            Line("    an offer of 85 % or more comes after " + wait.days.ToString("0.0") + " days on average and is " + (wait.share * 100f).ToString("0") + " %; the first one after " + first.days.ToString("0.0") + " days, " + (first.share * 100f).ToString("0") + " %; the work takes about " + Work + " days");
            PtCareer(100000);
            var s = ptS; var yard = new List<ShellSum>(); var paper = new List<ShellSum>();
            int tows = 3 * HomeCalls.TowFee;   // (to the paint shop, to Delmar, home)
            void One(CarListing l, List<ShellSum> into)
            {
                var car = Shells.Car(s, l, "x");
                int found = car.faults.Where(f => f.hidden).Sum(f => f.cost), best = Mathf.Min(l.price, Mathf.Max(200, l.price - found, Mathf.RoundToInt(l.price * 0.35f)));
                int engR = LifeRules.EngineJobPrice(car, LifeRules.JobRebuild), engS = LifeRules.EngineJobPrice(car, LifeRules.JobSwap), rest = Shells.Work(s, car, false, true) - engR;
                int half = BodyShop.Price(s, car, BodyShop.Index(BodyShop.Full)) + Paint.Cost(car) + 2 * HomeCalls.TowFee;
                float tires = car.noWheels ? 45f : car.tires;
                int Worth(float engine) { var c = JsonUtility.FromJson<OwnedCar>(JsonUtility.ToJson(car)); c.engine = engine; c.engineBlown = engine <= 0f; c.shellIn = engine <= 0f ? best + half - 2 * HomeCalls.TowFee : 0; c.tires = tires; c.carHP = Mathf.Max(BodyShop.Straight, c.carHP); c.paint = 100f; c.faults.Clear(); return CarMarket.CarValue(c); }
                into.Add(new ShellSum { name = l.displayName + ", " + (l.odoMiles / 1000f).ToString("0") + "k mi, " + (l.yard ? "yard" : "paper"), buy = l.price, best = best, floor = Shells.Floor(car), rebuild = engR + rest + tows, swap = engS + rest + tows,
                                        worthR = Worth(100f), worthS = Worth(68f), halfCost = half, halfWorth = Worth(0f) });
            }
            for (int i = 0; i < 260; i++) { s.yardShells.Clear(); var l = Shells.Roll(s, new System.Random(i * 31 + 5), s.day + 5); if (l != null) One(l, yard); }
            s.newspaper.Clear(); int ads = 0;
            for (int d = 0; d < 1500; d++)
            {
                s.day = 40 + d % 300; var had = new HashSet<CarListing>(s.newspaper); CarMarket.RefreshListings(s);
                foreach (var l in s.newspaper) { if (had.Contains(l)) continue; ads++; if (l.shell) One(l, paper); }
            }
            s.day = 40;
            string M(float n) => n < 0f ? "-" + MenuKit.Money(Mathf.RoundToInt(-n)) : MenuKit.Money(Mathf.RoundToInt(n));
            // the better of rebuild and used engine, everything found before he bought
            int Left(ShellSum a, float share) => Mathf.Max(Mathf.RoundToInt(a.worthR * share) - a.rebuild, Mathf.RoundToInt(a.worthS * share) - a.swap) - a.best;
            int Half(ShellSum a, float share) => Mathf.RoundToInt(a.halfWorth * share) - a.best - a.halfCost;
            var all = yard.Concat(paper).ToList();
            var by = all.OrderBy(a => a.worthR).ToList();
            Line("    car | asked, after a good look | work with a rebuild and trucks | worth done | sold: dealer 50 %, trade-in 60 %, first offer, good offer | left at best, a day");
            foreach (float q in new[] { 0.05f, 0.3f, 0.55f, 0.8f, 0.97f })
            {
                var a = by[Mathf.RoundToInt(q * (by.Count - 1))]; int left = Left(a, wait.share);
                Line("    " + a.name + " | " + M(a.buy) + ", " + M(a.best) + " | " + M(a.rebuild) + " | " + M(a.worthR) + " | " + M(a.worthR * 0.5f) + ", " + M(a.worthR * Room.TradeInShare) + ", " + M(a.worthR * first.share) + ", " + M(a.worthR * wait.share) + " | " + M(left) + ", " + M(left / (Work + wait.days)));
            }
            int mostADay = 0;
            void Tell(string word, List<ShellSum> l, System.Func<ShellSum, int> f, float days)
            {
                var p = l.Select(f).OrderBy(x => x).ToList(); if (p.Count == 0) return;
                Line("    " + word + ": " + p.Count(x => x > 0) * 100 / p.Count + " % of " + p.Count + " earn; the middle one " + M(p[p.Count / 2]) + ", the best tenth from " + M(p[p.Count * 9 / 10]) + ", the best " + M(p[p.Count - 1]) + " (" + M(p[p.Count - 1] / days) + " a day)");
                mostADay = Mathf.Max(mostADay, Mathf.RoundToInt(p[p.Count - 1] / days));
            }
            Tell("yard, all found, a good offer", yard, a => Left(a, wait.share), Work + wait.days);
            Tell("paper, all found, a good offer", paper, a => Left(a, wait.share), Work + wait.days);
            Tell("all, and haggled down as far as it goes (32 %)", all, a => Left(a, wait.share) + a.best - Mathf.Min(a.best, Mathf.Max(200, Mathf.RoundToInt(a.best * 0.68f), a.floor)), Work + wait.days);
            Tell("all, the first offer", all, a => Left(a, first.share), Work + first.days);
            Tell("all, to the dealer", all, a => Left(a, 0.5f), Work);
            int finished = mostADay; mostADay = 0;
            Tell("all, not looked at, a good offer", all, a => Left(a, wait.share) + a.best - a.buy, Work + wait.days);
            mostADay = 0;
            // the engine left dead: body and paint only, five days; the best offer there is (95 %)
            Tell("engine left dead, painted and sold", all, a => Mathf.RoundToInt(a.halfWorth * 0.95f) - a.best - a.halfCost, 4 + wait.days);
            Check(all.TrueForAll(a => a.halfWorth * 0.95f < a.best + a.halfCost), "nobody earns by painting one and selling it dead");
            Line("    a street race won " + string.Join(" / ", LifeRules.WinPrize.Select(w => MenuKit.Money(w))) + ", a club race " + MenuKit.Money(Clubs.RacePurse) + " / " + MenuKit.Money(Clubs.FixturePurse) + ", Blacklist " + MenuKit.Money(Blacklist.Purse(Blacklist.BoardSize)) + " to " + MenuKit.Money(Blacklist.Purse(1)));
            Check(yard.Count > 200 && paper.Count > ads / 40, "there are enough of them", yard.Count + " at the yard, " + paper.Count + " of " + ads + " adverts");
            Check(finished < LifeRules.WinPrize[0], "no finished shell pays as much a day as one street race won", M(finished) + " of " + MenuKit.Money(LifeRules.WinPrize[0]));
        }
    }
}
