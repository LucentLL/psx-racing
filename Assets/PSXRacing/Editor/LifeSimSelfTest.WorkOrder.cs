using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ONE WORK ORDER (life151; owner, 2026-12-30, slides 3 and 4): any stages, any categories, parts and labor a line, one total, one
    /// day, less time together; from the phone too. The rules, an older save, the pages pressed in three window shapes. Part of RunOwner1230.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        static PartShop.Line WoLine(string key) => PartShop.Find(key);
        static void WoTick(LifeState s) => typeof(LifeRules).GetMethod("TickPendingParts", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { s });

        static void TestWorkOrderRules()
        {
            Line("ONE WORK ORDER (owner, 12-30, slides 3 and 4)");
            string world = BenchWorld(100f);
            var s = BenchLoad(world, out var car);
            var spec = CarCatalog.Get(car);
            s.money = 200000;
            s.pendingParts.Clear();
            PartShop.Line brakes = WoLine("brakes"), carbon = WoLine("carbon_panels"), lsd = WoLine("lsd"), weld = WoLine("welded_diff"), na = WoLine("engine_na"), kit = WoLine("turbo_kit"), blower = WoLine("supercharger"), tires = WoLine("tires");

            // ---- picks ----
            Check(WorkOrder.Items(s, car, spec).Count == 0, "nothing picked: nothing on it");
            WorkOrder.Pick(car, brakes, 3); WorkOrder.Pick(car, carbon, 1); WorkOrder.Pick(car, lsd, 1); WorkOrder.Pick(car, na, 4);
            var items = WorkOrder.Items(s, car, spec);
            Check(items.Count == 4 && WorkOrder.Picked(car, brakes) == 3 && WorkOrder.Picked(car, na) == 4, "four categories on one order, stage 3 and stage 4 among them", string.Join(", ", car.workPicks));
            Check(WorkOrder.Pick(car, weld, 1) == lsd.name && WorkOrder.Picked(car, lsd) == 0, "a weld takes the limited-slip off it, and says so");
            Check(WorkOrder.Pick(car, lsd, 1) == weld.name && WorkOrder.Pick(car, kit, 2) == na.name && WorkOrder.Pick(car, na, 4) == kit.name, "and back; two ways of one engine cannot both be on it");
            WorkOrder.Pick(car, blower, 1);
            Check(WorkOrder.Picked(car, na) == 4 && WorkOrder.Pick(car, kit, 1) != null && WorkOrder.Picked(car, blower) == 0, "a blower stands beside the NA stages, not beside a turbo");
            WorkOrder.Pick(car, na, 4);

            // ---- the money ----
            items = WorkOrder.Items(s, car, spec);
            int parts = 0, shop = 0;
            foreach (var (l, n) in new[] { (brakes, 3), (na, 4) })
                for (int f = 0; f < n; f++) { var p = Upgrades.PlanFrom(s, car, spec, l.kind, f, false); parts += p.diyPrice; shop += p.shopPrice; }
            int lp = Upgrades.OfferFor(s, car, spec, Upgrades.Mod.LimitedSlip).price;
            var cp = Upgrades.OfferFor(s, car, spec, Upgrades.Mod.CarbonPanels);
            parts += cp.price; shop += cp.price + cp.labor;
            var own = WorkOrder.Of(s, car, spec, items, false);
            var q = WorkOrder.Of(s, car, spec, items, true);
            Check(own.total == parts + lp && own.labor == 0 && q.parts == own.parts && q.total == shop + lp + Mathf.RoundToInt(lp * WorkOrder.ShopLabor), "the price is the sum of the stages, parts and labor apart", own.total + ", " + q.parts + " + " + q.labor + " = " + q.total);
            Check(items.Sum(i => i.Cost(true)) == q.total, "and the sum of the lines on the page");
            Check(q.days < q.apart && own.days < own.apart && q.days >= 2, "together it takes less time than one by one", q.days + " days, one by one " + q.apart);

            // ---- not without the skill, not without the money: all of it or nothing ----
            float skill = s.mechSkill; int cash = s.money;
            s.mechSkill = 0f;
            items = WorkOrder.Items(s, car, spec);
            var no = WorkOrder.Of(s, car, spec, items, false);
            Check(no.no != null && no.at != null && WorkOrder.Place(s, car, spec, items, false) != null && s.pendingParts.Count == 0 && s.money == cash && car.workPicks.Count == 4, "too little skill: which line, and nothing is ordered or paid", no.no + " (" + no.at?.line.name + ")");
            Check(WorkOrder.Of(s, car, spec, items, true).no == null, "the shop needs none of yours");
            s.money = q.total - 1;
            Check(WorkOrder.Place(s, car, spec, items, true) != null && s.pendingParts.Count == 0 && s.money == q.total - 1, "a dollar short: nothing", WorkOrder.Of(s, car, spec, items, true).no);
            s.money = cash; s.mechSkill = skill;

            // ---- the order ----
            items = WorkOrder.Items(s, car, spec);
            Check(WorkOrder.Place(s, car, spec, items, true) == null && s.money == cash - q.total, "ordered and paid once", cash - s.money);
            Check(s.pendingParts.Count == 4 && s.pendingParts.All(p => p.readyDay == s.day + q.days && p.venue == CarWhere.VenueMechanic && p.carId == car.id), "four jobs, one day they are ready", s.pendingParts.Count + " on day " + s.pendingParts[0].readyDay);
            Check(car.workPicks.Count == 0 && CarWhere.Away(s, car), "the shop has the car, the order's page is empty");
            Check(Upgrades.PendingFor(s, car, Upgrades.Kind.Brakes)?.upgradeStage == 3 && WorkOrder.Have(s, car, spec, brakes) == 3 && Upgrades.GetStage(car, Upgrades.Kind.Brakes) == 0, "booked to stage 3, not on it yet");
            Check(WorkOrder.For(s, car, spec, brakes, 3) == null && WorkOrder.For(s, car, spec, brakes, 4)?.from == 3 && WorkOrder.For(s, car, spec, lsd, 1) == null, "nothing can be bought twice; stage 4 goes on from there");

            // ---- more work while they have it ----
            int ready = s.pendingParts[0].readyDay;
            var more = new List<WorkOrder.Item> { WorkOrder.For(s, car, spec, tires, 2) };
            var alone = WorkOrder.Of(s, car, spec, more, true);
            Check(alone.no == null, "they take more work on it while it stands there", alone.no);
            Check(WorkOrder.Place(s, car, spec, more, true) == null, "ordered");
            var tj = Upgrades.PendingFor(s, car, Upgrades.Kind.Tires);
            Check(s.pendingParts.Take(4).All(p => p.readyDay == ready), "what was booked keeps its day", ready);
            Check(tj.readyDay >= ready && tj.readyDay <= ready + alone.apart, "the new job is ready with it or after, never later than one by one", tj.readyDay + ", the others " + ready);

            // ---- done ----
            s.day = tj.readyDay;
            WoTick(s);
            Check(s.pendingParts.Count == 0 && Upgrades.GetStage(car, Upgrades.Kind.Brakes) == 3 && Upgrades.GetStage(car, Upgrades.Kind.Weight) == 1 && Upgrades.Bought(car, Upgrades.Mod.CarbonPanels) && Upgrades.GetStage(car, Upgrades.Kind.Power) == 4 && Upgrades.GetStage(car, Upgrades.Kind.Tires) == 2 && car.lsd,
                  "the day comes: every stage and the limited-slip are on the car", "brakes " + Upgrades.GetStage(car, Upgrades.Kind.Brakes) + ", weight " + Upgrades.GetStage(car, Upgrades.Kind.Weight) + ", power " + Upgrades.GetStage(car, Upgrades.Kind.Power) + ", lsd " + car.lsd);

            // ---- a blower at the shop, and what it shuts ----
            s = BenchLoad(world, out car);
            s.money = 200000; s.pendingParts.Clear(); s.mechSkill = 0f;
            Upgrades.SetStage(car, Upgrades.Kind.Power, 0); car.turbo = car.supercharged = false;
            WorkOrder.Pick(car, blower, 1);
            Check(WorkOrder.Place(s, car, spec, WorkOrder.Items(s, car, spec), true) == null && !car.supercharged && s.pendingParts.Count == 1, "the shop fits a blower for a man who cannot");
            Check(Upgrades.TurboKitRefuses(s, car, spec) != null && WorkOrder.For(s, car, spec, kit, 1) == null, "with a blower booked no turbo kit is sold", Upgrades.TurboKitRefuses(s, car, spec));
            s.day = s.pendingParts[0].readyDay;
            WoTick(s);
            Check(car.supercharged && s.pendingParts.Count == 0, "and it is on the car on its day");

            // ---- the time, by itself ----
            s = BenchLoad(world, out car);
            s.pendingParts.Clear();
            int D(float[] wait, float[] now) => WorkOrder.Days(s, car, CarWhere.VenueDiy, wait.ToList(), now.ToList());
            Check(D(new float[0], new float[0]) == 0 && D(new[] { 1f }, new float[0]) == 2 && D(new float[0], new[] { 3f }) == 3, "a job waits a day for its parts; work without parts begins today");
            Check(D(new[] { 1f }, new[] { 3f }) == 4 && D(new[] { 3f }, new[] { 1f }) == 4 && D(new[] { 3f, 1f }, new float[0]) == 5, "work without parts goes on while the parts are on their way", D(new[] { 1f }, new[] { 3f }) + ", " + D(new[] { 3f }, new[] { 1f }));

            // ---- every car, orders by the hundred: never longer than one by one, never shorter than the longest job ----
            var rnd = new System.Random(1230);
            string longer = null, shorter = null, sum = null;
            int asked = 0;
            foreach (var c in CarCatalog.All)
            {
                if (c.price <= 0) continue;
                var o = new OwnedCar { id = "wo", specId = c.id, displayName = c.name };
                foreach (var l in PartShop.AllLines) if (rnd.Next(3) > 0) WorkOrder.Pick(o, l, 1 + rnd.Next(4));
                var its = WorkOrder.Items(s, o, c);
                if (its.Count == 0) continue;
                asked++;
                foreach (bool at in new[] { false, true })
                {
                    var w = WorkOrder.Of(s, o, c, its, at);
                    int most = its.Where(i => at || i.own.Count > 0).Select(i => WorkOrder.Of(s, o, c, new List<WorkOrder.Item> { i }, at).days).DefaultIfEmpty(0).Max();
                    if (w.days > w.apart) longer = longer ?? c.id + " " + w.days + " > " + w.apart;
                    if (w.days < most) shorter = shorter ?? c.id + " " + w.days + " < " + most;
                    if (w.total != its.Sum(i => i.Cost(at))) sum = sum ?? c.id;
                }
            }
            Check(longer == null && shorter == null && sum == null && asked > 250, "every car, any order: between its longest job and one by one, the lines make the total", longer ?? shorter ?? sum ?? asked + " cars");
        }

        /// <summary>A career from before the work order, with a job booked at the shop: it keeps its price, its day and what it is.</summary>
        static void TestWorkOrderOldSave()
        {
            Line("AN OLDER CAREER WITH A JOB BOOKED");
            var s = BenchLoad(BenchWorld(100f), out var car);
            s.pendingParts.Clear();
            s.money = 5000;
            Upgrades.SetStage(car, Upgrades.Kind.Brakes, 1);
            s.pendingParts.Add(new PendingPart { carId = car.id, faultId = "", label = "BRAKES STAGE 2", stat = "engine", readyDay = s.day + 4, venue = CarWhere.VenueMechanic, upgradeKind = "brakes", upgradeStage = 2 });
            string old = System.Text.RegularExpressions.Regex.Replace(JsonUtility.ToJson(s), "\"workPicks\":\\[[^\\]]*\\],?", "");
            Check(!old.Contains("workPicks"), "(the save has never heard of a work order)");
            s = BenchLoad(old, out car);
            var spec = CarCatalog.Get(car);
            var job = Upgrades.PendingFor(s, car, Upgrades.Kind.Brakes);
            Check(job != null && job.readyDay == s.day + 4 && job.upgradeStage == 2 && s.money == 5000 && WorkOrder.Items(s, car, spec).Count == 0, "it loads: the job, its day, the money; nothing on the order");
            s.money = 50000;
            WorkOrder.Pick(car, WoLine("strip"), 1);
            Check(WorkOrder.Place(s, car, spec, WorkOrder.Items(s, car, spec), true) == null && job.readyDay == s.day + 4 && job.upgradeStage == 2, "more work beside it: the old job stays as it was");
            s.day = Mathf.Max(job.readyDay, s.pendingParts.Max(p => p.readyDay));
            WoTick(s);
            Check(Upgrades.GetStage(car, Upgrades.Kind.Brakes) == 2 && Upgrades.GetStage(car, Upgrades.Kind.Weight) == 1, "and both come on");
            var back = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s));
            WorkOrder.Pick(back.FindCar(car.id), WoLine("tires"), 3);
            back = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(back));
            Check(WorkOrder.Picked(back.FindCar(car.id), WoLine("tires")) == 3, "what is picked and not ordered is kept in the save");
        }

        static void TestWorkOrderPage()
        {
            string world = BenchWorld(100f);
            foreach (var (what, size) in HandSizes)
            {
                Line("THE WORK ORDER, " + what + " window");
                var s = BenchLoad(world, out var car);
                var spec = CarCatalog.Get(car);
                s.money = 200000; s.mechSkill = 100f; s.pendingParts.Clear();
                Upgrades.SetStage(car, Upgrades.Kind.Power, 0); car.turbo = car.supercharged = false;
                using (var p = new PageHand("tune", size, ("garageCarId", car.id)))
                {
                    Check(p.Has("WORK ORDER") && p.Says("NOTHING ON IT YET") && p.Overlap("ADVANCED TUNING", "REPAIRS", "WORK ORDER", "ENGINE") == null, what + ": the shop: a third door, nothing on it yet", p.Overlap("ADVANCED TUNING", "REPAIRS", "WORK ORDER", "ENGINE") ?? p.Buttons());
                    Check(p.Press("BRAKES") && p.Has("stage3") && p.Press("stage3") && p.Has("BUY") && p.Has("toorder") && p.Says("STAGES 1 TO 3") && !p.Says("FIRST"), what + ": stage 3 at once, stages 1 to 3 in one price", p.Words().Replace('\n', '|'));
                    int three = 0; for (int f = 0; f < 3; f++) three += Upgrades.PlanFrom(s, car, spec, Upgrades.Kind.Brakes, f, false).diyPrice;
                    Check(p.Says(MenuKit.Money(three)), what + ": the price of all three", MenuKit.Money(three));
                    string over = p.Overlap("stage1", "stage2", "stage3", "stage4", "way_diy", "way_shop", "BUY", "toorder");
                    Check(over == null, what + ": none on another", over);
                    Check(p.Press("toorder") && WorkOrder.Picked(car, WoLine("brakes")) == 3 && p.Says("TAKE IT OFF THE ORDER") && p.Has("workorder"), what + ": ADD TO THE ORDER: it is on it, and the button at the title says so", p.Buttons());
                    p.Call("GoBack");
                    Check(p.Get<string>("tab") == "tune" && p.Says("ON THE ORDER") && p.Says("1 JOB, PARTS " + MenuKit.Money(three)), what + ": BACK: the tile says it", p.Get<string>("tab"));
                    Check(p.Press("ENGINE") && p.Press("way_natural") && p.Press("stage4") && p.Press("toorder"), what + ": the engine's NA build to stage 4 beside it", p.Buttons());
                    foreach (var (key, n) in new[] { ("strip", 1), ("tires", 2), ("suspension", 3), ("seat", 1), ("sway_bars", 1), ("steering_rack", 1), ("lsd", 1), ("final_drive", 1), ("gear_set", 1) }) WorkOrder.Pick(car, WoLine(key), n);
                    int all = WorkOrder.Items(s, car, spec).Count;
                    Check(p.Press("workorder") && p.Get<string>("tab") == "workorder", what + ": the button leads to the order", p.Get<string>("tab"));
                    Check(all >= 9 && p.Says(all + " JOBS") || p.Has("off_engine_na"), what + ": every line of it", all);
                    var q = WorkOrder.Of(s, car, spec, WorkOrder.Items(s, car, spec), false);
                    Check(p.Has("way_diy") && p.Has("way_shop") && p.Says(MenuKit.Money(q.total)) && p.Says("READY") && (what == "a phone's" || p.Says("ALL TOGETHER SAVES") && p.Says(q.apart - q.days + " DAYS")), what + ": both ways, the total, the day, and how long it would take one by one", q.total + ", " + q.days + " days, " + q.apart + ", " + q.no);
                    var names = p.Names("off_").Concat(p.Names("line_")).Concat(new[] { "way_diy", "way_shop", "BUY" }).ToArray();
                    Check(names.Length > 8 && p.Overlap(names) == null, what + ": none on another", p.Overlap(names) ?? names.Length + " buttons");
                    Check(p.Has("off_engine_na") && p.Press("off_engine_na") && WorkOrder.Picked(car, WoLine("engine_na")) == 0 && p.Get<string>("tab") == "workorder", what + ": X takes a line off, the page stays");
                    string first = p.Names("line_").FirstOrDefault() ?? "line_none";
                    Check(p.Press(first) && p.Get<string>("tab") == "partline" && "line_" + p.Get<string>("partLine") == first && p.Says("TAKE IT OFF"), what + ": a line leads to its own page", first + ", " + p.Get<string>("tab"));
                    Check(p.Press("workorder") && p.Press("way_diy"), what + ": back at the order, MYSELF");
                    int cash = s.money;
                    q = WorkOrder.Of(s, car, spec, WorkOrder.Items(s, car, spec), false);
                    Check(p.Press("BUY") && s.money == cash - q.total && car.workPicks.Count == 0 && car.lsd && Upgrades.PendingFor(s, car, Upgrades.Kind.Brakes)?.upgradeStage == 3, what + ": ordered: paid, the one-off parts on today, the stages booked", cash - s.money);
                    Check(p.Get<string>("tab") == "tune" && p.Says("READY"), what + ": the shop again, the tiles say when", p.Get<string>("tab"));
                    Check(p.Press("BRAKES") && p.Says("ON ITS WAY") && p.Press("stage4") && p.Has("BUY"), what + ": stage 4 can be had while stage 3 is on its way", p.Buttons());
                }

                // the phone: they wait on the line
                s = BenchLoad(world, out car);
                s.money = 200000; s.pendingParts.Clear(); s.slotIndex = 2; s.day = 40;
                var mech = Places.ById("mechanic");
                using (var p = new PageHand("main", size))
                {
                    p.Call("PartsCallOpen", mech, car);
                    Check(p.Get<string>("tab") == "tune" && p.Get<string>("partsCall") == "mechanic" && p.Says("ON THE PHONE") && p.Says("BACK TO THE CALL"), what + ": PARTS AND TUNING on the phone: the shop's pages, they are on the line", p.Get<string>("tab"));
                    Check(p.Press("BRAKES") && p.Press("stage2") && !p.Has("BUY") && !p.Has("way_diy") && p.Has("way_shop") && p.Has("toorder"), what + ": there is only what they do, and only the order", p.Buttons());
                    Check(p.Press("toorder") && p.Says("TELL THEM: 1 JOB"), what + ": picked: TELL THEM", p.Buttons());
                    Check(p.Press("workorder") && p.Press("BUY"), what + ": the order: told");
                    var job = Upgrades.PendingFor(s, car, Upgrades.Kind.Brakes);
                    Check(job != null && job.upgradeStage == 2 && job.venue == CarWhere.VenueMechanic && CarWhere.Away(s, car), what + ": booked at their shop");
                    Check(p.Get<string>("partsCall") == "" && PhoneLine.Now != null && PhoneLine.Now.matter == PhoneTalk.AboutParts && PhoneLine.Now.id.StartsWith("yes|"), what + ": and the talk goes on: they have written it down", PhoneLine.Now?.id ?? "no call");
                    PhoneLine.HangUp();
                    Check(p.Get<string>("tab") == "main", what + ": hung up: the page he called from", p.Get<string>("tab"));
                    p.Call("PartsCallOpen", mech, car);
                    p.Call("GoBack");
                    Check(p.Get<string>("partsCall") == "" && PhoneLine.Now != null && PhoneLine.Now.id.StartsWith("no|"), what + ": BACK without an order: the talk again, too", PhoneLine.Now?.id ?? "no call");
                    PhoneLine.HangUp();
                    p.Call("PartsCallOpen", mech, car);
                    p.Set("tab", "garage");
                    p.Call("Rebuild");
                    Check(p.Get<string>("partsCall") == "", what + ": another page: he has hung up");
                    PhoneLine.HangUp();
                }
            }
        }

        /// <summary>The answer PARTS AND TUNING in the talk, and what they say after it.</summary>
        static void TestPartsAnswer()
        {
            Line("PARTS AND TUNING ON THE PHONE (owner, 12-30, slide 3)");
            bool onWas = ShopTalk.On, relWas = Relations.On, menuWas = HomeMenu.On; var nowWas = Relations.NowOverride; int taxiWas = HomeCalls.TaxiVisitOrd;
            try
            {
                Relations.On = ShopTalk.On = HomeMenu.On = true;   // (without HomeMenu a car stands nowhere but at home)
                PtCareer(20000);
                var t = PhoneTalk.Call(ptS, ptShop);
                Check(t.node == "shop.hello" && Offered(t, "parts"), "nothing of his is there: the answer stands in the greeting", Offers(t));
                Check(Say(t, "parts") && t.node == "parts.which" && t.Answers().Count(a => a.key == "car") == 2, "two cars at home: which one", Offers(t));
                Check(Say(t, "car") && t.door == "parts" && t.car != null, "and the parts shop opens for it", t.door);
                ptS.cars.Remove(ptOther);
                t = PhoneTalk.Call(ptS, ptShop);
                Check(Say(t, "parts") && t.door == "parts" && t.car == ptCar, "one car: at once");
                PtCareer(20000, "ball_joint");
                string tow = HomeCalls.Tow(ptS, ptCar, "mechanic");
                Check(tow == null, "(the car is towed there)", tow);
                t = PhoneTalk.Call(ptS, ptShop);
                Check(t.node == "shop.here" && Offered(t, "parts") && Say(t, "parts") && t.node == "parts.which" && Say(t, "car") && t.door == "parts" && t.car == ptCar, "one there, one at home: which one (life152), the one that stands there first", Offers(t));
                ptS.cars.Remove(ptOther);
                t = PhoneTalk.Call(ptS, ptShop);
                Check(Say(t, "parts") && t.door == "parts" && t.car == ptCar, "his only car stands there: parts for that one", Offers(t));
                WorkOrder.Pick(ptCar, WoLine("brakes"), 2);
                Check(WorkOrder.Place(ptS, ptCar, CarCatalog.Get(ptCar), WorkOrder.Items(ptS, ptCar, CarCatalog.Get(ptCar)), true, ptShop) == null, "booked there");
                t = PhoneTalk.Call(ptS, ptShop);
                Check(t.node == "shop.working" && Offered(t, "parts") && Say(t, "parts") && t.door == "parts" && t.car == ptCar, "calling again while it is on the lift: more parts can go on it", t.node + ": " + Offers(t));
                foreach (var (id, node) in new[] { ("yes|" + ptCar.id, "parts.booked"), ("no|" + ptCar.id, "parts.none") })
                {
                    var c = PhoneTalk.Open(ptS, new PhoneCall { place = ptShop.id, matter = PhoneTalk.AboutParts, id = id });
                    Check(c != null && c.node == node && !c.Said.Contains("{") && c.Said.Length > 10, node + ": they say", c?.Said);
                    Check(Offered(c, "thanks") && Offered(c, "parts.more"), node + ": the answers", Offers(c));
                }
                foreach (var p in Places.All) if (p.kind == PlaceKind.Dealer) { PtCareer(9000); Check(!Offered(PhoneTalk.Call(ptS, p), "parts"), "a car dealer builds no engines: " + p.name); break; }
            }
            finally
            {
                ShopTalk.On = onWas; Relations.On = relWas; HomeMenu.On = menuWas; Relations.NowOverride = nowWas; ShopTalk.FullDayOverride = -1; ShopTalk.Ringing = null; ShopTalk.lastNews = ShopTalk.lastBill = null;
                Town.TownReturn.Clear(); HomeCalls.TaxiVisitOrd = taxiWas; ptS = null; ptCar = ptOther = null;
            }
        }
    }
}
