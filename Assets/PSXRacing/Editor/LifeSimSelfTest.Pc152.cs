using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The owner's evening of 2026-12-31 (PC151): the order that went onto the wrong Chevrolet (slide 7), the paint color on the phone (6),
    /// the dyno sheet in the session's price (8), shells (9). PSX_PC152_SAVE = a COPY of his career: the first one is run with it too.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        public static void RunPc152()
        {
            log = new StringBuilder();
            failures = 0;
            var editionWas = Edition.Simulated;
            Edition.Simulate(EditionKind.All);
            try { RunPc152Tests(); Guard(nameof(TestPartsAnswer), TestPartsAnswer); }
            finally { LifeSimManager.UseCareerSave(); Edition.Simulate(editionWas); }
            Line(failures == 0 ? "PC152 SELF-TEST OK" : "PC152 SELF-TEST FAILED (" + failures + ")");
            Debug.Log(log.ToString());
            File.WriteAllText(Path.Combine(Application.dataPath, "../PSXRacing_selftest_pc152.txt"), log.ToString());
        }

        static void RunPc152Tests()
        {
            LifeSimManager.UseScratchSave("selftest.pc152");
            bool onWas = ShopTalk.On, relWas = Relations.On, menuWas = HomeMenu.On; var nowWas = Relations.NowOverride; int taxiWas = HomeCalls.TaxiVisitOrd;
            Relations.On = ShopTalk.On = HomeMenu.On = true;
            BenchWorld(50f);   // (a career is on the disk: without one the pages are NEW GAME)
            try
            {
                Guard(nameof(TestOrderNamesTheCar), TestOrderNamesTheCar);
                Guard(nameof(TestColorOnThePhone), TestColorOnThePhone);
                Guard(nameof(TestDynoOnePrice), TestDynoOnePrice);
                Guard(nameof(TestShells), TestShells);
                Guard(nameof(TestShellWholeWay), TestShellWholeWay);
                Guard(nameof(TestShellSoldDead), TestShellSoldDead);
                Guard(nameof(TestShellMoney), TestShellMoney);
            }
            finally
            {
                ShopTalk.On = onWas; Relations.On = relWas; HomeMenu.On = menuWas; Relations.NowOverride = nowWas; ShopTalk.FullDayOverride = -1; ShopTalk.Ringing = null; ShopTalk.lastNews = ShopTalk.lastBill = null;
                Town.TownReturn.Clear(); HomeCalls.TaxiVisitOrd = taxiWas; ptS = null; ptCar = ptOther = null;
            }
        }

        static void TestOrderNamesTheCar()
        {
            Line("WHOSE ORDER IS IT (owner, 12-31, slide 7: $64,142 of parts for the Camaro went onto the Corvette)");
            string his = System.Environment.GetEnvironmentVariable("PSX_PC152_SAVE");
            var worlds = new List<(string name, LifeState s, OwnedCar there, OwnedCar home)>();
            PtCareer(120000);
            var other = CarCatalog.All.First(c => !c.IsRaceCar && !c.IsRallyCar && c.origin == "usa" && c.id != ptCar.specId);
            ptOther.specId = other.id; ptOther.displayName = other.name; ptOther.catalogPrice = other.price;
            worlds.Add(("two cars", ptS, ptCar, ptOther));
            if (!string.IsNullOrEmpty(his) && File.Exists(his))
            {
                var s = BenchLoad(File.ReadAllText(his), out _);
                var vette = s.cars.Find(c => c.displayName.Contains("Corvette")); var camaro = s.cars.Find(c => c.displayName.Contains("Camaro SS `69"));
                Check(vette != null && camaro != null, "his career: the Corvette and the Camaro '69 are in it", string.Join(", ", s.cars.Select(c => c.displayName)));
                if (vette != null && camaro != null) worlds.Add(("his career", s, vette, camaro));
            }
            else Line("  (no copy of his career given: PSX_PC152_SAVE)");
            foreach (var (name, s, there, home) in worlds)
            {
                ptS = s; ptCar = there; ptOther = home;
                Playing(s);
                s.money = 120000; s.slotIndex = 1; PhoneLine.HangUp();
                Relations.NowOverride = null;
                foreach (var c in s.cars) c.workPicks?.Clear();
                if (CarWhere.StandPlace(s, there)?.id != "mechanic") { string t0 = HomeCalls.Tow(s, there, "mechanic"); Check(t0 == null, name + ": (one car is at Delmar)", t0); }
                if (CarWhere.Away(s, home)) { home.standAt = ""; s.pendingParts.RemoveAll(p => p.carId == home.id); }
                var talk = PhoneTalk.Call(s, ptShop);
                Check(Offered(talk, "parts") && Say(talk, "parts") && talk.node == "parts.which", name + ": parts, on the phone: which car, they ask", Offers(talk));
                var cars = talk.Answers().Where(a => a.key == "car").ToList();
                Check(cars.Count >= 2 && cars.Count <= PhoneTalk.MaxAnswers - 1, name + ": his cars are the answers", cars.Count);
                var mine = cars.FirstOrDefault(a => a.words(talk) == PhoneTalk.CarToldFirst(s.cars, home));
                if (mine == null && Say(talk, "pick.more")) mine = talk.Answers().FirstOrDefault(a => a.key == "car" && a.words(talk) == PhoneTalk.CarToldFirst(s.cars, home));   // (six cars: a second page)
                Check(mine != null && mine.under != null && mine.under(talk).Contains("AT HOME"), name + ": the one at home says so, and what the truck costs", mine?.under?.Invoke(talk));
                if (mine != null) { talk.Choose(mine); Check(talk.door == "parts" && talk.car == home, name + ": that car's parts"); }

                var spec = CarCatalog.Get(home);
                var line = PartShop.Find("brakes");
                using (var p = new PageHand("main", new Vector2(2572, 1447)))
                {
                    p.Call("PartsCallOpen", ptShop, there);     // (the mistake he made: the list for the car that stands there)
                    Check(p.Has("othercar"), name + ": the shop's first page: ANOTHER CAR", p.Buttons());
                    WorkOrder.Pick(there, line, 1);
                    p.Set("tab", "workorder"); p.Call("Rebuild");
                    Check(p.Says("FOR YOUR " + there.displayName) && p.Has("othercar") && (p.Has("BUY") || WorkOrder.Items(s, there, CarCatalog.Get(there)).Count == 0), name + ": the order says whose it is before he pays", p.Words().Split('\n').FirstOrDefault(w => w.Contains("FOR YOUR")));
                    Check(p.Press("othercar") && p.Get<string>("tab") == "workcar" && p.Has("for_" + home.id) && p.Press("for_" + home.id), name + ": ANOTHER CAR: his cars, one press", p.Buttons());
                    Check(p.Get<string>("tab") == "workorder" && p.Says("FOR YOUR " + home.displayName) && WorkOrder.Picked(home, line) == 1 && WorkOrder.Picked(there, line) == 0, name + ": the list went with him");
                    var items = WorkOrder.Items(s, home, spec);
                    var q = WorkOrder.Of(s, home, spec, items, true);
                    int cash = s.money, tow = WorkOrder.TowFor(s, home), log0 = s.calendarLog.Count, vetteJobs = s.pendingParts.Count(x => x.carId == there.id);
                    Check(tow > 0 && q.tow == tow && q.total == q.parts + q.labor + tow && p.Says("THE TRUCK THERE"), name + ": it stands at home: the truck is on the bill", MenuKit.Money(tow));
                    Check(p.Press("BUY") && s.money == cash - q.total, name + ": told", cash - s.money);
                    Check(s.pendingParts.Exists(x => x.carId == home.id && x.upgradeKind == "brakes") && s.pendingParts.Count(x => x.carId == there.id) == vetteJobs, name + ": on that car, nothing on the other");
                    Check(CarWhere.StandPlace(s, home)?.id == "mechanic" || CarWhere.Away(s, home), name + ": and that car is at the shop now", home.standAt);
                    var lines = s.calendarLog.Skip(log0).ToList();
                    string told = PhoneTalk.CarTold(s.cars, home);
                    Check(lines.Count > 0 && lines.All(l => l.Contains(told)), name + ": every line of the diary names it", string.Join(" / ", lines));
                    PhoneLine.HangUp();
                }
                var call = PhoneTalk.Open(s, new PhoneCall { place = ptShop.id, matter = PhoneTalk.AboutParts, id = "yes|" + home.id });
                Check(call != null && Offered(call, "parts.other") && Say(call, "parts.other") && call.node == "parts.which", name + ": and the other car, in the same call", call != null ? Offers(call) : "no call");
            }
            Relations.NowOverride = null;
        }

        static void Playing(LifeState s) => typeof(LifeSimManager).GetField("state", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, s);

        static void TestColorOnThePhone()
        {
            Line("THE PAINT COLOR ON THE PHONE (owner, 12-31, slide 6)");
            var shop = BodyShop.Shop;
            PtCareer(9000);
            s_Known(shop);
            var car = ptCar;
            // ---- the car at home ----
            var t = PhoneTalk.Call(ptS, shop);
            Check(Offered(t, "paint.color"), "nothing of his is there: ANOTHER COLOR is an answer", Offers(t));
            Check(Say(t, "paint.color") && t.node == "color.which" && Say(t, "car") && t.door == "color" && t.car != null, "for which car, then the colors", t.door);
            var def = Paint.DefFor(CarCatalog.Get(car));
            int red = PaintMix.Code(new Color32(170, 24, 20, 255)), was = Paint.SkinFor(car);
            t = PhoneTalk.Open(ptS, new PhoneCall { place = shop.id, matter = PhoneTalk.AboutColor, id = car.id + "|" + red });
            Check(t != null && t.node == "color.home" && t.Said.ToLowerInvariant().Contains(Paint.LabelOf(def, red).ToLowerInvariant()) && !t.Said.Contains("{"), "they say the color back", t?.Said);
            int cash = ptS.money, price = BodyShop.PaintPrice(ptS, car);
            Check(Offered(t, "paint.send") && Offered(t, "drive") && Offered(t, "paint.color.again") && Say(t, "paint.send"), "the truck, or he drives it over", Offers(t));
            Check(ptS.money == cash - HomeCalls.TowFee && ShopTalk.BillOf(ptS, car) == price && Paint.InBooth(ptS, car) != null, "sent and booked in one call: the truck now, the shop's own price when it is done", cash - ptS.money + " now, bill " + ShopTalk.BillOf(ptS, car));
            Check(CarWhere.StandPlace(ptS, car) == shop, "it is at the paint shop");
            for (int i = 0; i < 12 && Paint.InBooth(ptS, car) != null; i++) LifeRules.SpendActivitySlot(ptS, LifeRules.ActSleep);
            Check(Paint.InBooth(ptS, car) == null && car.paintSkin == PaintMix.SaveName(red), "the next day it wears that color", car.paintSkin);

            // ---- a car that stands there: another color, the sliders, back ----
            PtCareer(9000); s_Known(shop); car = ptCar; ptS.cars.Remove(ptOther); Playing(ptS);
            Check(HomeCalls.Tow(ptS, car, shop.id) == null, "(the car is towed to them)");
            t = PhoneTalk.Call(ptS, shop);
            Check(Offered(t, "paint.color"), "it stands there: ANOTHER COLOR", Offers(t));
            using (var p = new PageHand("main", new Vector2(2572, 1447)))
            {
                p.Call("ColorCallOpen", shop, car);
                Check(p.Get<string>("tab") == "paint" && p.Says("ON THE PHONE") && p.Has("SPRAY") && p.Says("THIS COLOR"), "the paint page's own colors, they are on the line", p.Buttons());
                p.Set("paintPick", red); p.Call("Rebuild");
                Check(p.Press("SPRAY") && PhoneLine.Now != null && PhoneLine.Now.matter == PhoneTalk.AboutColor && PhoneLine.Now.id == car.id + "|" + red && p.Get<string>("tab") == "main", "THIS COLOR: the talk again, the color in it", PhoneLine.Now?.id);
                t = PhoneTalk.Open(ptS, PhoneLine.Now);
                PhoneLine.HangUp();
                Check(t != null && t.node == "color.here" && ShopTalk.CaseOf(ptS, car)?.paintPick == red, "it is on their card", t != null ? Offers(t) + " / " + t.Said : "no talk");
                p.Call("ColorCallOpen", shop, car);
                p.Call("GoBack");
                Check(PhoneLine.Now != null && PhoneLine.Now.id.EndsWith("|" + PhoneTalk.NoColor), "BACK without one: the talk again", PhoneLine.Now?.id);
                PhoneLine.HangUp();
            }
            cash = ptS.money; price = BodyShop.PaintPrice(ptS, car);
            Check(Say(t, "paint.only") && cash - ptS.money + ShopTalk.BillOf(ptS, car) == price && Paint.InBooth(ptS, car) != null, "just paint it: the counter's price, and it is in the booth", ShopTalk.BillOf(ptS, car));
            for (int i = 0; i < 12 && Paint.InBooth(ptS, car) != null; i++) LifeRules.SpendActivitySlot(ptS, LifeRules.ActSleep);
            Check(car.paintSkin == PaintMix.SaveName(red) && Paint.SkinFor(car) != was, "painted", car.paintSkin);
        }

        static void s_Known(Place p) { if (!Places.IsKnown(ptS, p.id)) Places.Learn(ptS, p.id, "the check", true); }

        static void TestDynoOnePrice()
        {
            Line("THE DYNO SHEET IS IN THE PRICE (owner, 12-31, slide 8)");
            foreach (bool pull in new[] { true, false })
            {
                PtCareer(900);
                var v = DynoShop.Of(ptS);
                v.state = 1; v.carId = ptCar.id; v.price = DynoShop.Price; v.day = ptS.day; v.slot = ptS.slotIndex;
                DynoShop.Arrive(ptS);
                Check(ptS.money == 900 - DynoShop.Price && DynoShop.Of(ptS).paid, "strapped down: the session is paid", ptS.money);
                if (!pull) { DynoShop.Leave(ptS); Check(ptS.money == 900 && !DynoShop.There(ptS), "off again without a pull: his money back", ptS.money); continue; }
                DynoShop.Of(ptS).pulls.Add(Dyno.Measure(ptS, ptCar));
                int before = ptS.money;
                var sheet = DynoShop.Done(ptS);
                Check(sheet != null && ptS.money == before && ptS.dynoRuns.Count == 1 && !DynoShop.There(ptS), "done: the sheet and the file, and nothing more to pay", before - ptS.money);
                Check(ptS.calendarLog[ptS.calendarLog.Count - 1].Contains(MenuKit.Money(DynoShop.Price)), "the diary: the session's price", ptS.calendarLog[ptS.calendarLog.Count - 1]);
            }
        }

        static void TestShells()
        {
            Line("SHELLS (owner, 12-31, slide 9)");
            int ads = 0, shells = 0, yards = 0; string bad = null; var sample = new StringBuilder();
            PtCareer(60000);
            var s = ptS;
            s.newspaper.Clear();
            for (int d = 0; d < 420; d++)
            {
                s.day = 40 + d;
                var had = new HashSet<CarListing>(s.newspaper);
                CarMarket.RefreshListings(s);
                foreach (var l in s.newspaper)
                {
                    if (had.Contains(l)) continue;
                    ads++;
                    if (l.shell) { shells++; bad = bad ?? ShellFault(s, l, sample, shells <= 4); }
                }
                int n = s.yardShells.Count;
                Shells.AtTheYard(s);
                if (n == 0 && s.yardShells.Count == 1) { yards++; bad = bad ?? ShellFault(s, s.yardShells[0], sample, yards <= 4); s.yardShells.Clear(); }
            }
            Line(sample.ToString().TrimEnd());
            // Every car of the catalog, from the paper and from the yard, at four ages: the draw above meets only some of them.
            var make = typeof(Shells).GetMethod("Make", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            int tried = 0, made = 0, pressed = 0; string over = null, cheap = null;
            foreach (var spec in CarCatalog.All)
                foreach (float miles in new[] { 41000f, 88000f, 152000f, 260000f })
                    foreach (bool yard in new[] { false, true })
                    {
                        var l = new CarListing { specId = spec.id, displayName = spec.name, price = spec.price / 2, cond = 50, odoMiles = miles + tried % 97, yard = yard, problem = "", expiresDay = s.day + 5 };
                        tried++;
                        if (!(bool)make.Invoke(null, new object[] { s, l, spec })) continue;
                        made++; over = over ?? ShellFault(s, l, sample, false);
                        // he finds everything and presses as hard as one can, before the finds and after them
                        var v = new Viewing { shell = true, car = Shells.Car(s, l, "x"), askPrice = l.price, offerPrice = l.price, leverage = 3 };
                        if (tried % 3 == 0) Viewings.Haggle(s, v);
                        int was = Viewings.Reprice(v);
                        foreach (var f in v.car.faults) { f.hidden = false; f.diagnosed = true; }
                        Viewings.ComeDown(v, was);
                        v.haggled = false; Viewings.Haggle(s, v);
                        v.car.paidPrice = v.offerPrice; pressed += v.offerPrice < l.price ? 1 : 0;
                        float left = Shells.Done(spec, l.odoMiles) * 0.9f - v.offerPrice - Shells.Work(s, v.car, false, true);
                        if (left > Shells.MostEarned + 60) cheap = cheap ?? l.displayName + ": " + MenuKit.Money(l.price) + " down to " + MenuKit.Money(v.offerPrice) + " leaves " + left;
                    }
            Check(made > 200 && over == null, "the whole catalog, paper and yard, four ages: each of them as well", over ?? made + " shells of " + tried);
            Check(pressed > made / 2 && cheap == null, "everything found and haggled as hard as one can: still never more than the set sum to earn", cheap ?? pressed + " of " + made + " came down");
            Check(bad == null, "every one: dead engine, worth finishing, and never more than the set sum to earn", bad);
            Check(shells > 5 && shells < ads / 6 && yards > 15 && yards < 50, "now and then: in 420 days", shells + " of " + ads + " adverts, " + yards + " of 60 weeks at the yard");

            // ---- one from the yard without wheels, all the way to the road ----
            PtCareer(60000); s = ptS; s.garageSlots = 6; s.yardShells.Clear();
            CarListing ad = null;
            for (int i = 0; i < 400 && ad == null; i++)
            {
                var l = Shells.Roll(s, new System.Random(i), s.day + 5);
                if (l != null && Shells.Car(s, l, "x").noWheels && Shells.Car(s, l, "x").faults.Exists(f => f.id == DamageModel.PanelId)) ad = l; else s.yardShells.Clear();
            }
            Check(ad != null, "a yard shell with no wheels and a crushed panel");
            if (ad == null) return;
            var view = Viewings.Open(s, ad, "yard");
            Check(Viewings.TowOnly(view) != null && view.offerPrice == ad.price && !Viewings.AskTestDrive(s, view) && Viewings.FinanceFor(s, view).All(o => o.isCash), "no test drive, cash only, the price as it stands");
            int cash = s.money;
            Check(Viewings.Adopt(s, view, Viewings.FinanceFor(s, view)[0]) == null && s.money == cash - ad.price && s.yardShells.Count == 0, "bought", ad.displayName + " " + MenuKit.Money(ad.price));
            var car = view.car;
            Check(s.cars.Contains(car) && car.engineBlown && car.noWheels && Toolbox.RaiseOf(s, car) != Toolbox.Raise.Ground && LifeRules.DriveRefusal(s, car) != null, "it stands on stands at home and does not drive", LifeRules.DriveRefusal(s, car));
            Check(s.calendarLog.Exists(l => l.Contains("a truck brought it home")), "the diary says how it came");
            Check(CarMarket.CarValue(car) < ad.price, "sold on as it lies it brings less than it cost", MenuKit.Money(CarMarket.CarValue(car)));
            Check(Shells.NeedsWheels(s) == car && Shells.BuyWheelSet(s, car) == null && s.wheelRack.Count == 1 && WheelSets.CanFit(s, car), "a used set of wheels from the yard");
            WheelSets.Fit(s, car, CarCatalog.Get(car), s.wheelRack[0]);
            Check(!car.noWheels && Shells.NeedsWheels(s) == null, "they are on");
            Toolbox.SetRaise(s, car, Toolbox.Raise.Ground);
            Check(HomeCalls.Tow(s, car, "mechanic") == null, "towed to the shop");
            void At(string id) { HomeCalls.TaxiVisitOrd = Duty.NowOrd(s); HomeCalls.TaxiPlaceId = id; }   // (he goes there with it, by cab)
            At("mechanic");
            string engine = LifeRules.OrderEngineJob(s, car, LifeRules.JobRebuild);
            Check(engine == null, "the engine is rebuilt", engine);
            void Wait() { for (int i = 0; i < 200 && s.pendingParts.Exists(p => p.carId == car.id); i++) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep); }
            Wait();
            foreach (var f in car.faults) { f.hidden = false; f.diagnosed = true; }   // (found: the looking is TestShellWholeWay's)
            foreach (var f in car.faults.ToList())
            {
                if (f.hidden || !car.faults.Contains(f)) continue;
                var venue = BodyShop.VenueFor(f.id);
                string at = venue == FaultCatalog.Venue.Paint ? BodyShop.Shop.id : "mechanic";
                if (CarWhere.StandPlace(s, car)?.id != at) HomeCalls.Tow(s, car, at);
                At(at);
                string no = LifeRules.OrderRepair(s, car, f, venue);
                Check(no == null, "repaired: " + f.label, no);
                Wait();
            }
            if (CarWhere.StandPlace(s, car)?.id != BodyShop.Shop.id) HomeCalls.Tow(s, car, BodyShop.Shop.id);
            At(BodyShop.Shop.id); string full = BodyShop.Book(s, car, BodyShop.Index(BodyShop.Full)); Wait();
            At(BodyShop.Shop.id); string paint = Paint.Respray(s, car, 0); Wait();
            Check(full == null && paint == null && car.paint > 90f && car.carHP > 60f, "body work and paint", full ?? paint ?? car.carHP + " / " + car.paint);
            HomeCalls.Tow(s, car, "");
            car.fuel = 50f; car.coolant = Mathf.Max(car.coolant, 80f);
            Check(!car.engineBlown && LifeRules.DriveRefusal(s, car) == null && !Viewings.WontPullAway(car), "and it drives", LifeRules.DriveRefusal(s, car) ?? "engine " + car.engine);
            Line("    all of it: " + MenuKit.Money(cash - s.money) + "; the page said " + MenuKit.Money(Shells.Done(CarCatalog.Get(car), car.odoMiles)) + "; worth " + MenuKit.Money(CarMarket.CarValue(car)));
        }

        static string ShellFault(LifeState s, CarListing l, StringBuilder say, bool tell)
        {
            var spec = CarCatalog.Get(l.specId);
            var car = Shells.Car(s, l, "x");
            int run = Shells.Done(spec, l.odoMiles), swap = Shells.Work(s, car, true, true), work = Shells.Work(s, car, false, true);
            if (tell) say.AppendLine("    " + (l.yard ? "yard:  " : "paper: ") + l.displayName + " " + MenuKit.Money(l.price) + ", work " + MenuKit.Money(swap) + " to " + MenuKit.Money(work) + ", done " + MenuKit.Money(run) + " | " +
                                  string.Join(", ", car.faults.Select(f => f.hidden ? "(" + f.label + ")" : f.label)) + (car.noWheels ? ", no wheels" : ""));
            return !car.engineBlown ? l.displayName + ": its engine runs" : run * 0.9f - l.price - work > Shells.MostEarned + 60 ? l.displayName + ": earns " + (run * 0.9f - l.price - work)
                 : l.price + swap > run * 0.9f + 60 ? l.displayName + ": " + (l.price + swap) + " in all, done " + run : l.price < Room.ScrapValue(car) ? l.displayName + ": cheaper than its scrap" : null;
        }
    }
}
