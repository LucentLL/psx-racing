using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE PAINT SHOP DOES BODY WORK (life148, BodyShop.cs; owner, 2026-12-28, picture 02). His wreck: the Renault 5 Turbo of
    /// 1980, a new engine wanted, no paint left, eight known faults, dents in front and on the side.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        static readonly string[] BodyRows = { DamageModel.PanelId, DamageModel.BarId, DamageModel.GlassId, VisualOnly.PanelId, "paint_bubble", DamageModel.LampId };

        /// <summary>His car, wrecked, in the career of the phone tests (ptS, ptCar).</summary>
        internal static OwnedCar BsWreck(int money, bool engine = true)
        {
            PtCareer(money);
            var car = BsWreckIn(ptS, engine);
            ptS.cars.Remove(ptCar);
            return ptCar = car;
        }

        /// <summary>The wreck, in this career.</summary>
        internal static OwnedCar BsWreckIn(LifeState s, bool engine)
        {
            var spec = CarCatalog.All.First(c => c.name.StartsWith("Renault 5 Turbo"));
            var car = CarMarket.MakeOwnedCar(s, spec, 55, 3000f, spec.price);
            if (!s.cars.Contains(car)) s.cars.Add(car);
            s.activeCar = car.id;
            car.faults.Clear(); car.history.Clear();
            car.engine = 40f; car.radiator = car.tires = 80f;
            BsHit(s, car, 71, DamageModel.ZFront, 0, DamageModel.PanelId, DamageModel.BarId, DamageModel.LampId);
            BsHit(s, car, 72, DamageModel.ZSide, 1, VisualOnly.PanelId, DamageModel.GlassId);
            string family = FaultCatalog.FamilyOf(car);
            foreach (var id in new[] { "paint_bubble", "alternator", "spark_plugs" }) { var f = FaultCatalog.MakeById(id, family); f.hidden = false; car.faults.Add(f); }
            car.carHP = 38f; car.paint = 0f;
            if (engine) { car.engineBlown = true; car.engine = 0f; }
            return car;
        }

        /// <summary>A crash as the ledger writes it: its rows, each with its place, and the dent it left.</summary>
        static void BsHit(LifeState s, OwnedCar car, int hit, int zone, int side, params string[] rows)
        {
            string family = FaultCatalog.FamilyOf(car);
            foreach (var id in rows)
            {
                var f = FaultCatalog.MakeById(id, family);
                f.hidden = false; f.diagnosed = true; f.cause = FaultCause.Impact; f.hitId = hit; f.zone1 = zone; f.hitSide = side; f.stage = 3f; f.mag = 6f;
                car.faults.Add(f);
            }
            var e = new CarEvent { day = s.day, kind = DamageModel.KHit, zone1 = zone, corner1 = -1, dv = 9f, hitId = hit };
            e.dents.Add(new Dent { p = zone == DamageModel.ZFront ? new Vector3(0f, 0.1f, 1.7f) : new Vector3(0.8f, 0.1f, 0f), d = zone == DamageModel.ZFront ? Vector3.back : Vector3.left, depth = 0.22f, a = 0.5f, b = 0.3f });
            car.history.Add(e);
        }

        static int BsDents(OwnedCar car)
        {
            var l = new List<Dent>();
            CrashShape.DentsOf(car, null, float.MaxValue, new Vector3(0.85f, 0.6f, 1.8f), l);
            return l.Count;
        }

        static string BsList(OwnedCar car) => string.Join(", ", car.faults.Select(f => f.id));
        static bool BsBent(OwnedCar car) => car.faults.Any(f => BodyRows.Contains(f.id));

        static void TestBodyShop()
        {
            Line("the paint shop does body work (life148): his wreck, from the mechanic to the paint shop and home:");
            string cabWas = HomeCalls.TaxiPlaceId; bool onWas = BodyShop.On, talkWas = ShopTalk.On; int taxiWas = HomeCalls.TaxiVisitOrd; int dayWas = ShopTalk.FullDayOverride;
            BodyShop.On = true; ShopTalk.On = true; ShopTalk.FullDayOverride = 0;
            try
            {
                BsMechanic();
                BsPhone();
                BsPaintOnly();
                BsCounter();
                BsClaim();
                BsServices();
                BsOff();
            }
            finally { BodyShop.On = onWas; ShopTalk.On = talkWas; HomeCalls.TaxiVisitOrd = taxiWas; HomeCalls.TaxiPlaceId = cabWas; ShopTalk.FullDayOverride = dayWas; ShopTalk.Ringing = null; ptS = null; ptCar = null; }
        }

        /// <summary>His slide: "do whatever needs to be fixed" at Delmar. The engine is his, the body is not, and he says so.</summary>
        static void BsMechanic()
        {
            var car = BsWreck(60000);
            var s = ptS;
            var mech = Places.ById("mechanic");
            Check(car.faults.Count == 8 && BsDents(car) >= 2, "his wreck: eight known faults, dents in front and on the side", car.faults.Count + " faults, " + BsDents(car) + " dents");
            Check(BodyShop.Left(s, car), "the body wants work the mechanic does not do");
            Check(HomeCalls.Tow(s, car, mech.id) == null && PtCase != null, "towed to the mechanic");
            var t = PhoneTalk.Call(s, mech);
            Check(Say(t, "whatever"), "\"do whatever it needs\"", Offers(t));
            PtWait(() => PtCase == null || PtCase.state >= ShopTalk.Working, true);
            Check(PtCase != null && PtCase.state >= ShopTalk.Working && PtCase.jobs.All(j => !j.StartsWith("f:") || !BodyShop.Sends(j.Substring(2))), "no body row is on his list", PtCase != null ? string.Join(" ", PtCase.jobs) : "no case");
            t = PhoneTalk.Call(s, mech);
            string heard = t.Said + " / " + t.Note;
            Check(heard.Contains("COLORWORKS") || heard.Contains("Colorworks"), "he says whose work the body is", heard);
            Check(Say(t, "sendon") && PtCase.sendOn == "paint", "\"when you're done, send it on\"", Offers(t));
            int bill = ShopTalk.BillOf(PtCase), had = s.money;
            PtWait(() => PtCase == null || PtCase.place == "paint", true);
            Check(PtCase != null && PtCase.place == "paint" && PtCase.state >= ShopTalk.Looking, "the truck takes it on, and they look at it", PtCase != null ? PtCase.place + " " + PtCase.state : "no case");
            Check(had - s.money >= bill && had - s.money <= bill + 2 * HomeCalls.TowFee, "Delmar's bill is paid as it leaves, and the truck", (had - s.money) + " of " + bill);
            Check(!car.engineBlown && BsBent(car) && BsDents(car) >= 2, "a new engine, and every panel still bent: as he had it", BsList(car));

            // the other way: it stands done at the mechanic's
            car = BsWreck(60000); s = ptS;
            HomeCalls.Tow(s, car, mech.id);
            t = PhoneTalk.Call(s, mech); Say(t, "whatever");
            PtWait(() => PtCase == null || PtCase.state == ShopTalk.Ready, true, 80);
            t = PtCase != null && ShopTalk.Ringing != null ? PhoneTalk.PickUp(s, ShopTalk.Ringing) : PhoneTalk.Call(s, mech);
            Check(t.node == "shop.ready" && t.Said.ToLowerInvariant().Contains("body"), "ready, and he says it again", t.Said);
            Check(Say(t, "tobody") && t.door == "tow:paint", "\"send it to them\": the truck's own door", t.door);
        }

        /// <summary>The whole way on the phone: estimate, the order, the days, the bill at pickup, the car straight and painted.</summary>
        static void BsPhone()
        {
            var car = BsWreck(60000, engine: false);
            var s = ptS;
            var shop = Places.ById("paint");
            var t = PhoneTalk.Call(s, shop);
            Check(t.node == "paint.hello" && Say(t, "paint.body"), "called from home: \"it needs body work too\"", Offers(t));
            Check(HomeCalls.Tow(s, car, shop.id) == null && PtCase != null && PtCase.place == "paint", "towed to COLORWORKS, and they know it", s.calendarLog.LastOrDefault());
            t = PhoneTalk.Call(s, shop);
            Check(t.node == "shop.here" && Offered(t, "look") && Offered(t, "whatever") && Offered(t, "paint.only") && !Offered(t, "known"), "they ask: the body, the paint, or both", Offers(t));
            int m0 = s.money;
            Check(Say(t, "look") && t.node == "shop.estimate", "they walk round it at once: the estimate is free", t.node + ": " + t.Said);
            var c = PtCase;
            Check(new[] { "f:" + DamageModel.PanelId, "f:" + DamageModel.BarId, "f:" + DamageModel.GlassId, "f:" + VisualOnly.PanelId }.All(c.jobs.Contains) && c.jobs.Exists(j => j.StartsWith("svc:")) && c.jobs[c.jobs.Count - 1] == BodyShop.PaintCode && !c.jobs.Exists(j => j == "f:alternator" || j == "f:spark_plugs"),
                  "the list: every bent row, the tired body, the paint last; nothing of the mechanic's", string.Join(" ", c.jobs));
            int sum = c.jobs.Sum(j => ShopTalk.JobPrice(s, c, j));
            Check(sum > 0 && ShopTalk.Total(s, c, c.jobs) == sum, "its total is the sum of its prices", MenuKit.Money(sum));
            Check(Say(t, "all") || Say(t, "all.two") || Say(t, "all.one"), "\"go ahead\"", Offers(t));
            Check(c.state == ShopTalk.Working && s.money == m0, "ordered on the phone, nothing paid yet", c.state + " " + (m0 - s.money));
            var paint = s.pendingParts.Find(p => p.carId == car.id && p.IsRespray);
            int metal = s.pendingParts.Where(p => p.carId == car.id && !p.IsRespray).Max(p => p.readyDay);
            Check(paint != null && paint.readyDay == metal + Paint.ResprayDays, "the paint goes on when the metal is done", paint != null ? "metal " + (metal - s.day) + " d, paint " + (paint.readyDay - s.day) + " d" : "no paint booked");
            int bill = ShopTalk.BillOf(c);
            Check(Mathf.Abs(bill - sum) <= 2, "the bill is the estimate", bill + " / " + sum);
            PtWait(() => PtCase == null || PtCase.state == ShopTalk.Ready, true, 80);
            Check(PtCase != null && PtCase.state == ShopTalk.Ready, "they call when it is dry", PtCase != null ? PtCase.state.ToString() : "no case");
            Check(!BsBent(car) && BsDents(car) == 0 && car.history.All(e => e.dents.Count == 0), "no bent row, no dent, no broken glass is left", BsList(car) + " / " + BsDents(car));
            Check(car.paint >= 99f && car.carHP >= BodyShop.Straight - 0.5f, "straight and painted", "body " + car.carHP + ", paint " + car.paint);
            Check(car.faults.Any(f => f.id == "alternator") && car.faults.Any(f => f.id == "spark_plugs"), "what is the mechanic's is still to do", BsList(car));
            m0 = s.money;
            Check(HomeCalls.Tow(s, car, "") == null && m0 - s.money >= bill, "the bill is paid as it leaves", (m0 - s.money).ToString());

            // "make it straight and paint it", from the tape at night too
            car = BsWreck(60000, engine: false); s = ptS;
            HomeCalls.Tow(s, car, shop.id);
            s.slotIndex = LifeRules.NightSlot;
            t = PhoneTalk.Call(s, shop);
            if (t.machine)
            {
                Check(Say(t, "whatever"), "on their tape: make it straight and paint it", Offers(t));
                PtWait(() => PtCase == null || PtCase.state >= ShopTalk.Working, true);
                Check(PtCase != null && PtCase.state >= ShopTalk.Working && s.pendingParts.Exists(p => p.IsRespray && p.carId == car.id), "they start in the morning, paint and all", PtCase != null ? PtCase.state.ToString() : "no case");
            }
        }

        /// <summary>Only paint on a dented car: told first, done if he still wants it, and the dents stay.</summary>
        static void BsPaintOnly()
        {
            var car = BsWreck(60000, engine: false);
            var s = ptS;
            var shop = Places.ById("paint");
            HomeCalls.Tow(s, car, shop.id);
            var t = PhoneTalk.Call(s, shop);
            Check(Say(t, "paint.only") && t.node == "shop.dents" && Offered(t, "paint.first") && Offered(t, "paint.just") && s.pendingParts.Count == 0, "\"just paint it\" on a dented car: they say the dents stay, and offer the body first", t.Said + " | " + Offers(t));
            int dents = BsDents(car), before = car.faults.Count;
            Check(Say(t, "paint.just") && s.pendingParts.Count == 1 && s.pendingParts[0].IsRespray, "\"just paint it\": only the paint is booked", string.Join(", ", s.pendingParts.Select(p => p.label)));
            PtWait(() => PtCase == null || PtCase.state == ShopTalk.Ready, true, 40);
            Check(car.paint >= 99f && BsDents(car) == dents && car.faults.Any(f => f.id == DamageModel.PanelId), "painted, and every dent is still in it", BsDents(car) + " dents, " + car.faults.Count + " of " + before + " faults");

            // a straight car hears nothing of dents
            car = BsWreck(60000, engine: false); s = ptS;
            car.faults.Clear(); car.history.Clear(); car.carHP = 95f; car.paint = 40f;
            HomeCalls.Tow(s, car, shop.id);
            t = PhoneTalk.Call(s, shop);
            Check(Say(t, "paint.only") && t.node != "shop.dents" && s.pendingParts.Exists(p => p.IsRespray), "a straight car is just painted", t.node);
            // ... and one with nothing to do is sent home
            car = BsWreck(60000, engine: false); s = ptS;
            car.faults.Clear(); car.history.Clear(); car.carHP = 95f; car.paint = 95f;
            HomeCalls.Tow(s, car, shop.id);
            t = PhoneTalk.Call(s, shop);
            Say(t, "look");
            Check(ShopTalk.Listed(PtCase).Count == 0 && t.Said.Contains("straight"), "nothing to do: they say so", t.Said);
        }

        /// <summary>The counter: the same list as on the phone, and leaving out a job leaves it out.</summary>
        static void BsCounter()
        {
            var car = BsWreck(60000, engine: false);
            var s = ptS;
            var shop = Places.ById("paint");
            HomeCalls.Tow(s, car, shop.id);
            HomeCalls.TaxiVisitOrd = Duty.NowOrd(s); HomeCalls.TaxiPlaceId = shop.id;
            var c = ShopTalk.AtCounter(s, car, shop);
            Check(c != null && c.priced && c.jobs.Count > 1, "at the counter: the same list, with prices", c != null ? string.Join(" ", c.jobs) : "none");
            c.leftOut.Add(BodyShop.PaintCode);
            Check(ShopTalk.Order(s, c, ShopTalk.Listed(c)) == null && !s.pendingParts.Exists(p => p.IsRespray), "paint left out: only the body is booked", string.Join(", ", s.pendingParts.Select(p => p.label)));
            Check(ShopTalk.AtCounter(s, car, shop) == null, "under way: nothing is looked at again");
            int jobs = s.pendingParts.Count;
            HomeCalls.TaxiVisitOrd = Duty.NowOrd(s); HomeCalls.TaxiPlaceId = shop.id;
            string no = Paint.Respray(s, car, 0);
            Check(no == null && s.pendingParts.Count == jobs + 1 && s.pendingParts.Find(p => p.IsRespray).readyDay == BodyShop.MetalDay(s, car) + Paint.ResprayDays, "a color picked afterwards waits for the metal, and takes no job away", no ?? s.pendingParts.Count + " jobs");
        }

        static void BsClaim()
        {
            var car = BsWreck(60000, engine: false);
            var s = ptS;
            car.insCover = Insurance.Full;
            var row = car.faults.Find(f => f.id == DamageModel.PanelId);
            Check(Insurance.ClaimOffered(s, car, row, FaultCatalog.Venue.Paint) && !Insurance.ClaimOffered(s, car, row, FaultCatalog.Venue.Mechanic) && Insurance.ClaimOffered(s, car, row, FaultCatalog.Venue.Dealer),
                  "a crash row goes on the insurance at the paint shop or the dealer, not at the mechanic who does not do it");
        }

        /// <summary>Whose work is whose, over every fault of the game.</summary>
        static void BsServices()
        {
            var car = BsWreck(60000, engine: false);
            var s = ptS;
            string family = FaultCatalog.FamilyOf(car);
            var nobody = new List<string>(); int body = 0, both = 0;
            foreach (var id in FaultCatalog.AllIdsWithUsed())
            {
                var f = FaultCatalog.MakeById(id, family) ?? FaultCatalog.MakeById(id, "jpn") ?? FaultCatalog.MakeById(id, "usa");
                if (f == null) continue;
                bool m = FaultCatalog.GetQuote(s, car, f, FaultCatalog.Venue.Mechanic).available, p = FaultCatalog.GetQuote(s, car, f, FaultCatalog.Venue.Paint).available;
                if (!m && !p && FaultCatalog.GetQuote(s, car, f, FaultCatalog.Venue.Dealer).available && BodyShop.Does(id)) nobody.Add(id);
                if (p && !m) body++; else if (p) both++;
                if (p && FaultCatalog.GetQuote(s, car, f, FaultCatalog.Venue.Paint).price <= 0) nobody.Add(id + " has no price");
            }
            Check(nobody.Count == 0 && body >= 8, "every body row has a shop and a price: " + body + " the paint shop's, " + both + " either's", string.Join(", ", nobody));
            Check(BodyShop.VenueFor("alternator") == FaultCatalog.Venue.Mechanic && BodyShop.VenueFor(DamageModel.PanelId) == FaultCatalog.Venue.Paint, "an alternator is the mechanic's, a fender is not");
            int patch = BodyShop.Price(s, car, BodyShop.Index(BodyShop.Patch)), full = BodyShop.Price(s, car, BodyShop.Index(BodyShop.Full));
            Check(full > patch && patch > 0, "FULL BODY WORK costs more than a patch", patch + " / " + full);
            // the write-off's estimate and what a dent takes off the price ask the shop that does it
            Check(CrashFates.RepairEstimate(s, car) > 0, "the write-off rule has an estimate for a bent car", CrashFates.RepairEstimate(s, car));
        }

        static void BsOff()
        {
            var car = BsWreck(60000, engine: false);
            var s = ptS;
            BodyShop.On = false;
            try
            {
                var row = car.faults.Find(f => f.id == DamageModel.PanelId);
                Check(FaultCatalog.GetQuote(s, car, row, FaultCatalog.Venue.Mechanic).available && !ShopTalk.Talks(Places.ById("paint")) && !BodyShop.Left(s, car), "PSX_BODYSHOP=0: the mechanic does it, the paint shop only paints");
            }
            finally { BodyShop.On = true; }
        }
    }
}
