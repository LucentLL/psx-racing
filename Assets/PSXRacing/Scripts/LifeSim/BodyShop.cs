using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE PAINT SHOP DOES BODY WORK (life148; owner, 2026-12-28, picture 02, a Renault back from Delmar Auto with a new engine
    /// and every panel still bent: "paint shop needs to be able to do body work as well. Currently, they only paint").
    ///
    /// WHOSE WORK IS WHOSE. The paint shops (COLORWORKS, UNIT 9) straighten or replace what a crash bent, the bumpers, the
    /// glass, the lamps, cut out the rust, and paint it. The mechanic keeps what makes the car go and SAYS that the body is not
    /// his (<see cref="Left"/>, the {body} word on the phone, the door on his page). The dealer does all of it, dear. At home
    /// nothing changes.
    ///
    /// NO SECOND REPAIR SYSTEM: a dented door is the row the crash left (FaultCatalog's hit rows), quoted by
    /// FaultCatalog.GetQuote and ordered by LifeRules.OrderRepair; tired bodywork is the BODY PATCH and FULL BODY WORK that were
    /// on the mechanic's list; the paint is Paint.Respray. The phone, the estimate, the bill at pickup are ShopTalk's, as at any
    /// other shop. The dents a car shows are drawn from its rows (CrashShape): the row gone, the panel is straight.
    /// PSX_BODYSHOP=0: as it was, the paint shop only paints.
    /// </summary>
    public static class BodyShop
    {
        public static bool On = Environment.GetEnvironmentVariable("PSX_BODYSHOP") != "0";

        /// <summary>What the mechanic sends to the paint shop.</summary>
        static readonly HashSet<string> Body = new HashSet<string>
        {
            DamageModel.PanelId, DamageModel.BarId, DamageModel.GlassId, VisualOnly.PanelId, VisualOnly.LampId, VisualOnly.GlassId,
            "bumper_dent", "bumper_crack", "minor_rust", "panel_rust", "paint_bubble", "paint_fade",
        };
        /// <summary>What either of them does: a lamp, the rust under the car, a frame on the rack, a roof cut and welded.</summary>
        static readonly HashSet<string> Both = new HashSet<string> { DamageModel.LampId, "frame_rust", "frame_bent", "roof_crushed" };

        /// <summary>The job in ShopTalk's list that is the paint: the whole car, in the color it wears.</summary>
        public const string PaintCode = "paint";
        public const string Patch = "BODY PATCH", Full = "FULL BODY WORK", TouchUp = "PAINT TOUCH-UP";

        // =================== the numbers, in one place ===================
        /// <summary>FULL BODY WORK leaves the body at least here; more of it than the list's own +50 costs in proportion.</summary>
        public const float Straight = 92f;
        /// <summary>Under these a car on the estimate gets the big job, or the small one.</summary>
        public const float WantsFull = 65f, WantsPatch = 85f;
        /// <summary>Paint worse than this is on the estimate, and so is any car whose panels are worked on.</summary>
        public const float WantsPaint = 80f;
        public const int FullDays = 2, PatchDays = 1;

        // =================== whose work ===================

        /// <summary>Does the paint shop repair this?</summary>
        public static bool Does(string id) => On && id != null && (Body.Contains(id) || Both.Contains(id));
        /// <summary>Is it no longer the mechanic's?</summary>
        public static bool Sends(string id) => On && id != null && Body.Contains(id);
        /// <summary>The shop an ordinary car's row is quoted at when nobody has said where (write-offs, what a dent takes off the price).</summary>
        public static FaultCatalog.Venue VenueFor(string id) => Sends(id) ? FaultCatalog.Venue.Paint : FaultCatalog.Venue.Mechanic;

        /// <summary>Is it one of the services that are bodywork?</summary>
        public static bool Service(string name) => On && (name == Patch || name == Full || name == TouchUp);
        public static int VenueOf(string service) => Service(service) ? CarWhere.VenuePaint : CarWhere.VenueMechanic;

        public static int Index(string service)
        {
            for (int i = 0; i < LifeRules.MechanicServices.Length; i++) if (LifeRules.MechanicServices[i].name == service) return i;
            return -1;
        }

        // =================== what is wrong with the body ===================

        /// <summary>The known rows a paint shop would do on this car, one an id, worst first.</summary>
        public static List<CarFault> Known(LifeState s, OwnedCar car)
        {
            var l = new List<CarFault>();
            if (!On || car == null || car.faults == null) return l;
            foreach (var f in car.faults)
                if (f != null && !f.hidden && Does(f.id) && !l.Exists(x => x.id == f.id) && (s == null || !s.pendingParts.Exists(p => p.carId == car.id && p.faultId == f.id))) l.Add(f);
            return l;
        }

        /// <summary>Is the metal bent or the glass broken where anybody sees it? Then paint alone is paint on a dent.</summary>
        public static bool Dented(LifeState s, OwnedCar car)
        {
            foreach (var f in Known(s, car))
                if (f.id != "paint_fade" && f.id != "frame_rust" && f.id != "frame_bent") return true;
            return false;
        }

        /// <summary>Does the car still want work the mechanic does not do? (What he says, and the way on to the paint shop.)</summary>
        public static bool Left(LifeState s, OwnedCar car)
        {
            if (!On || car == null || car.faults == null) return false;
            foreach (var f in Known(s, car)) if (Sends(f.id)) return true;
            return car.carHP < 40f || car.paint < 25f;
        }

        // =================== the services ===================

        /// <summary>What the service puts back on its lane of this car.</summary>
        public static int Adds(OwnedCar car, int service)
        {
            var svc = LifeRules.MechanicServices[service];
            return On && svc.name == Full && car != null ? Mathf.RoundToInt(Mathf.Clamp(Straight - car.carHP, svc.add, 100f)) : svc.add;
        }

        /// <summary>What a service costs at the shop that does it: the list price by the car, that place's factor, a club's perk.</summary>
        public static int Price(LifeState s, OwnedCar car, int service)
        {
            var svc = LifeRules.MechanicServices[service];
            if (!Service(svc.name)) return Clubs.MechanicPrice(s, car, LifeRules.ServiceCost(car, svc.cost));
            int list = LifeRules.ServiceListCost(car, Mathf.RoundToInt(svc.cost * Adds(car, service) / (float)svc.add));
            return Clubs.PaintPrice(s, car, HomeCalls.PlacePrice(HomeCalls.PricePlaceFor(car, CarWhere.VenuePaint), list));
        }

        public static bool Booked(LifeState s, OwnedCar car, string service) =>
            s != null && car != null && s.pendingParts.Exists(p => p != null && p.carId == car.id && p.service == service);

        /// <summary>
        /// BODY PATCH and FULL BODY WORK: hammer, filler and new metal, so they keep the car (the mechanic did them while he
        /// waited). The shop's own rows that it does as well come off the price when they were booked before it.
        /// </summary>
        public static string Book(LifeState s, OwnedCar car, int service)
        {
            if (car == null) return "no car";
            var svc = LifeRules.MechanicServices[service];
            if (Booked(s, car, svc.name)) return "already booked";
            string elsewhere = CarWhere.RefuseWork(s, car, CarWhere.VenuePaint);
            if (elsewhere != null) return elsewhere;
            int price = Price(s, car, service), adds = Adds(car, service), days = svc.name == Full ? FullDays : PatchDays;
            foreach (var p in s.pendingParts)
                if (p.carId == car.id && !p.IsUpgrade && !p.IsYardPart && !p.IsEngineJob && FaultClass.ServiceClears(svc.name, p.faultId)) price = Mathf.Max(0, price - p.paid);
            string unpaid = ShopTalk.Pay(s, car, CarWhere.VenuePaint, price, svc.name);
            if (unpaid != null) return unpaid;
            s.pendingParts.RemoveAll(p => p.carId == car.id && !p.IsUpgrade && !p.IsYardPart && !p.IsEngineJob && FaultClass.ServiceClears(svc.name, p.faultId));
            s.pendingParts.Add(new PendingPart
            {
                carId = car.id, faultId = "", service = svc.name, label = svc.name, stat = svc.stat, add = adds, paid = price,
                readyDay = s.day + days, readySlot = LifeRules.MorningSlot, venue = CarWhere.VenuePaint,
            });
            Dry(s, car);
            s.calendarLog.Add(LifeRules.CarLine(s, car) + "booked " + PhoneTalk.Sentence(svc.name) + " (" + MenuKit.Money(price) + ", " + days + "d)");
            LifeRules.DropOff(s, car, CarWhere.VenuePaint);
            return null;
        }

        /// <summary>The day the last of the body work is done; today when there is none.</summary>
        public static int MetalDay(LifeState s, OwnedCar car)
        {
            int day = s.day;
            if (On)
                foreach (var p in s.pendingParts)
                    if (p != null && p.carId == car.id && p.venue == CarWhere.VenuePaint && !p.IsRespray) day = Mathf.Max(day, p.readyDay);
            return day;
        }

        /// <summary>Paint goes on when the metal is done: a repaint booked first waits for the body work that was booked after it.</summary>
        public static void Dry(LifeState s, OwnedCar car)
        {
            if (!On) return;
            var booth = Paint.InBooth(s, car);
            if (booth != null) booth.readyDay = Mathf.Max(booth.readyDay, MetalDay(s, car) + Paint.ResprayDays);
        }

        /// <summary>A job of the paint shop is done: the rows its service cuts out go too, and a panel without a row has no dent left.</summary>
        public static void Done(OwnedCar car, PendingPart p)
        {
            if (car == null || p == null) return;
            if (!string.IsNullOrEmpty(p.service)) car.faults.RemoveAll(f => f != null && FaultClass.ServiceClears(p.service, f.id));
            CrashShape.Prune(car);
        }

        // =================== the estimate ===================

        /// <summary>
        /// A body man walks round a car once and sees what a crash and the weather did to it: every row that is his. What is
        /// under the hood he does not look at. Free, as an estimate is.
        /// </summary>
        public static List<string> Look(LifeState s, OwnedCar car)
        {
            var found = new List<string>();
            foreach (var f in car.faults)
            {
                if (f == null || !f.hidden || !Does(f.id)) continue;
                f.hidden = false;
                f.diagnosed = true;
                found.Add(f.label);
            }
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": body shop estimate on " + car.displayName + " — " + (found.Count == 0 ? "nothing new" : string.Join(", ", found)));
            return found;
        }

        /// <summary>
        /// The estimate, in ShopTalk's codes: the rows that are theirs, the service a tired body wants (its own rows are in it, so
        /// they are not on the list twice), and the paint last.
        /// </summary>
        public static List<string> Jobs(LifeState s, OwnedCar car)
        {
            var l = new List<string>();
            var known = Known(s, car);
            float hp = car.carHP;
            foreach (var f in known) if (Array.IndexOf(FaultClass.ServiceClearsIds(Full), f.id) < 0) hp += f.add;
            string service = Booked(s, car, Full) || Booked(s, car, Patch) ? null : hp < WantsFull ? Full : hp < WantsPatch ? Patch : null;
            // three of its rows by themselves cost more than the job that does them all
            if (service != Full && known.FindAll(f => FaultClass.ServiceClears(Full, f.id)).Count >= 3 && !Booked(s, car, Full)) service = Full;
            foreach (var f in known) if (!FaultClass.ServiceClears(service, f.id) && f.id != "paint_fade") l.Add("f:" + f.id);
            if (service != null) l.Add("svc:" + Index(service));
            bool metal = l.Exists(j => j != "f:" + VisualOnly.LampId && j != "f:" + DamageModel.LampId && j != "f:" + DamageModel.BarId) || MetalDay(s, car) > s.day;
            if (Paint.InBooth(s, car) == null && CanPaint(car) && (metal || car.paint < WantsPaint || known.Exists(f => f.id == "paint_fade"))) l.Add(PaintCode);
            else if (known.Exists(f => f.id == "paint_fade") && Paint.InBooth(s, car) == null) l.Add("f:paint_fade");   // (a shell with no book of colors)
            return l;
        }

        /// <summary>life152: he asked for a color, so the paint is on the list whatever the old one looks like.</summary>
        public static void AddColor(LifeState s, OwnedCar car, ShopCase c)
        {
            if (c.colorAsked && !c.jobs.Contains(PaintCode) && CanPaint(car) && Paint.InBooth(s, car) == null) c.jobs.Add(PaintCode);
        }

        public static bool CanPaint(OwnedCar car)
        {
            var def = car != null ? Paint.DefFor(CarCatalog.Get(car)) : null;
            return def != null && def.SkinCount > 0;
        }

        /// <summary>"New paint, the color it wears": what it costs here.</summary>
        public static int PaintPrice(LifeState s, OwnedCar car) => Clubs.PaintPrice(s, car, Paint.Cost(car));

        /// <summary>The whole car sprayed: the color picked at the counter, or (-1) the one it wears.</summary>
        public static string Repaint(LifeState s, OwnedCar car, int pick) => Paint.Respray(s, car, pick >= 0 ? pick : Skin(car));

        /// <summary>How long one job of the estimate keeps the car.</summary>
        public static int Days(LifeState s, OwnedCar car, string code)
        {
            if (code == PaintCode) return Paint.ResprayDays;
            if (code == "svc:" + Index(Full)) return FullDays;
            if (code.StartsWith("svc:", StringComparison.Ordinal)) return PatchDays;
            var f = car.faults.Find(x => x != null && "f:" + x.id == code);
            return f != null ? FaultCatalog.GetQuote(s, car, f, FaultCatalog.Venue.Paint).days : 1;
        }

        /// <summary>The day the car is ready when these are ordered now: the metal side by side, the paint after it.</summary>
        public static int ReadyDay(LifeState s, OwnedCar car, List<string> codes)
        {
            int metal = MetalDay(s, car);
            foreach (var j in codes) if (j != PaintCode) metal = Mathf.Max(metal, s.day + Days(s, car, j));
            return metal + (codes.Contains(PaintCode) ? Paint.ResprayDays : 0);
        }

        static int Skin(OwnedCar car)
        {
            var spec = CarCatalog.Get(car);
            return Paint.SkinFor(car, spec, Paint.DefFor(spec));
        }

        /// <summary>The paint shop a car is sent to from here: the one the player knows best is always the one with the sign.</summary>
        public static Place Shop => Places.ById(CarWhere.DefaultPlaceId(CarWhere.VenuePaint));

        /// <summary>
        /// "SEND IT ON WHEN YOU'RE DONE": the mechanic has finished; the truck takes the car to the paint shop, his bill is paid as
        /// the car leaves (ShopTalk.Leaving), and they look at it and call. Why it did not go, or null.
        /// </summary>
        public static string SendOn(LifeState s, OwnedCar car, string to)
        {
            var p = Places.ById(to);
            string no = HomeCalls.Tow(s, car, to);
            if (no != null) return no;
            if (ShopTalk.On && ShopTalk.CaseOf(s, car) != null) ShopTalk.StartLook(s, car, p, false);
            return null;
        }
    }
}
