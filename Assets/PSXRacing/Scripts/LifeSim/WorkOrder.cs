using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// ONE WORK ORDER (owner, 2026-12-30, slides 3 and 4: "I should be able to request multiple stages of work at once. Also,
    /// multiple different categories" and "Each request estimates cost for parts, labor. Combining jobs can reduce time vs doing one
    /// by one"). What he has picked for a car stands on the car (<see cref="OwnedCar.workPicks"/>) until he orders it or takes it
    /// off: any stages, any categories. It becomes one order: a line per category with its parts and its labor, one total, one day
    /// it is all ready.
    ///
    /// THE MONEY is the sum of the stages, as they always cost: a stage further up includes those under it.
    /// THE TIME: a day for the parts to come, then the longest job, and of every other job <see cref="Beside"/> of its time, because
    /// the car is up and half apart already. Work that needs no parts can begin while the parts are on their way. An order for a car
    /// they already have counts what they are still doing as one more job; what is booked keeps its price, its day and its content.
    ///
    /// The shop fits everything. Alone he fits what his skill reaches; a bolt-on part goes on the same day, as ever, and the parts
    /// that are work (Upgrades.Jobs: the interior out, the wheels, the panels, the pistons) take their days.
    /// </summary>
    public static class WorkOrder
    {
        /// <summary>What is left of a job's time when the car is in pieces for another one.</summary>
        public const float Beside = 0.4f;
        /// <summary>The shop's hand on a one-off part, on top of its price (a stage's own: Upgrades.ShopMult).</summary>
        public const float ShopLabor = 0.6f;

        public sealed class Item
        {
            public PartShop.Line line;
            /// <summary>The stage that is on it or booked, and the one he wants (a one-off part: 0 and 1).</summary>
            public int from, to;
            public int parts, labor, skill;
            public bool canDiy;
            /// <summary>Days in the workshop, one entry a job; the same by his own hands (none = it is on the car today).</summary>
            public readonly List<float> work = new List<float>(), own = new List<float>();
            public List<float> Work(bool shop) => shop ? work : own;
            public bool needsParts = true;
            /// <summary>The sheet of the engine it is for (a factory turbo's NA stages: the one without the turbo).</summary>
            public CarSpec sheet;
            public bool IsMod => line.mod.HasValue;
            public int Cost(bool shop) => shop ? parts + labor : parts;
            /// <summary>"STAGE 3", "STAGES 1 TO 3", or nothing for a one-off part.</summary>
            public string Stages => IsMod || line.choice ? "" : to - from > 1 ? "STAGES " + (from + 1) + " TO " + to : "STAGE " + to;
        }

        public struct Quote
        {
            public int parts, labor, total;
            /// <summary>The truck that fetches the car from home; 0 = it is there.</summary>
            public int tow;
            /// <summary>Days from today until all of it is ready; the same jobs one after the other.</summary>
            public int days, apart;
            /// <summary>Why it cannot be ordered this way now; null = it can. The line that is in the way, if it is one.</summary>
            public string no;
            public Item at;
        }

        // =================== what he has picked ===================

        /// <summary>The stage picked on a line, 0 = none.</summary>
        public static int Picked(OwnedCar car, PartShop.Line l)
        {
            if (car == null || l == null || car.workPicks == null) return 0;
            foreach (var p in car.workPicks) if (Read(p, out string key, out int stage) && key == l.key) return stage;
            return 0;
        }

        static bool Read(string p, out string key, out int stage)
        {
            key = ""; stage = 0;
            int cut = p != null ? p.IndexOf(':') : -1;
            if (cut <= 0 || !int.TryParse(p.Substring(cut + 1), out stage)) return false;
            key = p.Substring(0, cut);
            return stage > 0;
        }

        /// <summary>Put a line on the order at this stage (0 takes it off). What cannot be on one engine or one axle with it goes off:
        /// the name of that is returned, else null.</summary>
        public static string Pick(OwnedCar car, PartShop.Line l, int stage)
        {
            if (car == null || l == null) return null;
            if (car.workPicks == null) car.workPicks = new List<string>();
            string off = null;
            if (stage > 0)
                foreach (var o in PartShop.AllLines)
                    if (o != l && Clash(o, l) && Picked(car, o) > 0) { Drop(car, o); off = o.name; }
            Drop(car, l);
            if (stage > 0) car.workPicks.Add(l.key + ":" + Mathf.Min(stage, PartShop.MaxStage(l)));
            return off;
        }

        static void Drop(OwnedCar car, PartShop.Line l) => car.workPicks.RemoveAll(p => !Read(p, out string k, out _) || k == l.key);

        /// <summary>Two things that cannot both be on the car: two ways of the engine, a weld and a limited-slip.</summary>
        public static bool Clash(PartShop.Line a, PartShop.Line b)
        {
            bool Boost(PartShop.Line l) => l.kit || l.key == "engine_boost";
            bool Power(PartShop.Line l) => l.IsLadder && l.kind == Upgrades.Kind.Power;
            if (Power(a) && Power(b)) return true;
            if (a.mod == Upgrades.Mod.Supercharger && Boost(b) || b.mod == Upgrades.Mod.Supercharger && Boost(a)) return true;
            return a.mod == Upgrades.Mod.LimitedSlip && b.mod == Upgrades.Mod.WeldedDiff || a.mod == Upgrades.Mod.WeldedDiff && b.mod == Upgrades.Mod.LimitedSlip;
        }

        /// <summary>
        /// The list is for another car after all (life152, the page's ANOTHER CAR): what that one can have goes over to it, the
        /// rest comes off. Returns how many lines fell off.
        /// </summary>
        public static int Move(LifeState s, OwnedCar from, OwnedCar to)
        {
            if (from == null || to == null || from == to) return 0;
            var spec = CarCatalog.Get(to);
            int was = Items(s, from, CarCatalog.Get(from)).Count, now = 0;
            foreach (var l in PartShop.AllLines)
            {
                int st = Picked(from, l);
                if (st <= 0) continue;
                Pick(from, l, 0);
                if (spec != null && For(s, to, spec, l, st) != null) Pick(to, l, st);
            }
            foreach (var i in Items(s, to, spec)) if (i != null) now++;
            return Mathf.Max(0, was - now);
        }

        /// <summary>
        /// The shop an order for this car goes to: the one on the line, the one it stands at, the one he stands in, the town's.
        /// </summary>
        public static LifeSim.Place ShopFor(LifeState s, OwnedCar car, LifeSim.Place at = null)
        {
            if (at != null) return at;
            bool Fits(LifeSim.Place p) => p != null && CarWhere.VenueOfKind(p.kind) == CarWhere.VenueMechanic;
            var p1 = CarWhere.StandPlace(s, car);
            if (Fits(p1)) return p1;
            p1 = CarWhere.HerePlace(s);
            return Fits(p1) ? p1 : Places.ById(CarWhere.DefaultPlaceId(CarWhere.VenueMechanic));
        }

        /// <summary>
        /// THE TRUCK IS PART OF THE ORDER (life152): a car that stands at home does not get to the shop by itself. 0 when it is there
        /// already, or he has it with him outside. (It used to be at the shop for nothing, without a word.)
        /// </summary>
        public static int TowFor(LifeState s, OwnedCar car)
        {
            if (!HomeMenu.On || s == null || car == null || CarWhere.Away(s, car)) return 0;
            var here = CarWhere.HerePlace(s);
            return here != null && CarWhere.CarAt(s, car, here) ? 0 : HomeCalls.TowFee;
        }

        /// <summary>The stage a line has: fitted, or booked and on its way.</summary>
        public static int Have(LifeState s, OwnedCar car, CarSpec spec, PartShop.Line l)
        {
            int st = PartShop.StageOf(car, spec, l);
            var job = PartShop.PendingOf(s, car, spec, l);
            return job != null && !l.choice ? Mathf.Max(st, l.IsLadder ? job.upgradeStage : 1) : st;
        }

        /// <summary>One line from what the car has to this stage; null when there is nothing to do or the car cannot have it now.</summary>
        public static Item For(LifeState s, OwnedCar car, CarSpec spec, PartShop.Line l, int to)
        {
            if (s == null || car == null || spec == null || l == null || !PartShop.Offered(spec, l)) return null;
            int have = Have(s, car, spec, l);
            to = Mathf.Min(to, l.kit ? Upgrades.KitTop(s, car) : PartShop.MaxStage(l));
            if ((l.choice ? to < 1 || to == have : to <= have) || PartShop.PathRefusal(s, car, spec, l) != null) return null;
            var it = new Item { line = l, from = l.choice ? to - 1 : have, to = to, sheet = PartShop.SheetFor(spec, l) };
            if (l.mod.HasValue)
            {
                var o = Upgrades.OfferFor(s, car, it.sheet, l.mod.Value);
                if (!o.available) return null;
                it.parts = o.price; it.labor = o.labor; it.skill = o.skillReq;
                it.work.Add(ModDays(l.mod.Value));
                if (Upgrades.IsJob(l.mod.Value)) it.own.Add(l.mod == Upgrades.Mod.StripInterior ? 3f : ModDays(l.mod.Value));
                it.needsParts = l.mod != Upgrades.Mod.StripInterior;
            }
            else
            {
                for (int from = it.from; from < to; from++)
                {
                    var p = Upgrades.PlanFrom(s, car, it.sheet, l.kind, from, l.kit);
                    if (!p.valid) return null;
                    if (p.work <= 0f) continue;   // (a turbo stage this NA build makes already: nothing to buy)
                    it.parts += p.diyPrice; it.labor += p.shopPrice - p.diyPrice; it.skill = Mathf.Max(it.skill, p.skillReq);
                    it.work.Add(p.work); it.own.Add(p.work);
                }
                if (it.work.Count == 0) return null;
            }
            it.canDiy = s.mechSkill >= it.skill;
            return it;
        }

        /// <summary>The order as it stands: the lines he picked that the car can still have, in the shop's order.</summary>
        public static List<Item> Items(LifeState s, OwnedCar car, CarSpec spec)
        {
            var r = new List<Item>();
            if (car == null || spec == null || car.workPicks == null || car.workPicks.Count == 0) return r;
            foreach (var l in PartShop.AllLines)
            {
                int to = Picked(car, l);
                var it = to > 0 ? For(s, car, spec, l, to) : null;
                if (it != null) r.Add(it);
            }
            return r;
        }

        // =================== the time ===================

        /// <summary>A shop's days for a one-off part.</summary>
        public static float ModDays(Upgrades.Mod m) =>
            m == Upgrades.Mod.Supercharger || m == Upgrades.Mod.LightParts ? 2f : m == Upgrades.Mod.GearSet ? 1.5f
            : m == Upgrades.Mod.LowPistons ? 3f : m == Upgrades.Mod.CarbonPanels ? 4f : m == Upgrades.Mod.TrackWheels ? 0.5f
            : m == Upgrades.Mod.WeldedDiff || m == Upgrades.Mod.SwayBars || m == Upgrades.Mod.AeroKit ? 0.5f : 1f;

        /// <summary>Jobs done on one car at one time: the longest, and a part of every other.</summary>
        static float Together(List<float> jobs)
        {
            float most = 0f, sum = 0f;
            foreach (float j in jobs) { most = Mathf.Max(most, j); sum += j; }
            return most + Beside * (sum - most);
        }

        static int Whole(float days) => Mathf.Max(0, Mathf.CeilToInt(days - 0.001f));

        /// <summary>The days the place still needs for what it is doing on the car now.</summary>
        public static int Running(LifeState s, OwnedCar car, int venue)
        {
            int last = 0;
            if (s != null && car != null)
                foreach (var p in s.pendingParts) if (p != null && p.carId == car.id && p.venue == venue) last = Mathf.Max(last, p.readyDay - s.day);
            return last;
        }

        /// <summary>Whole days until all of it is ready.</summary>
        /// <param name="waiting">Jobs that need parts first.</param>
        /// <param name="ready">Jobs that can begin today.</param>
        public static int Days(LifeState s, OwnedCar car, int venue, List<float> waiting, List<float> ready)
        {
            var all = new List<float>(waiting);
            if (ready != null) all.AddRange(ready);
            if (all.Count == 0) return 0;
            float work = Together(all), own = waiting.Count > 0 ? Mathf.Max(1f + Together(waiting), work) : work;
            int running = Running(s, car, venue);
            if (running > 0) own = Mathf.Max(running, own) + Beside * Mathf.Min(running, work);
            return Whole(own);
        }

        static int DaysOf(LifeState s, OwnedCar car, List<Item> items, bool shop)
        {
            var waiting = new List<float>();
            var ready = new List<float>();
            foreach (var i in items) (i.needsParts ? waiting : ready).AddRange(i.Work(shop));   // (his own hands put a bolt-on part on today)
            return Days(s, car, shop ? CarWhere.VenueMechanic : CarWhere.VenueDiy, waiting, ready);
        }

        // =================== the quote and the order ===================

        public static Quote Of(LifeState s, OwnedCar car, CarSpec spec, List<Item> items, bool shop)
        {
            var q = new Quote();
            foreach (var i in items)
            {
                q.parts += i.parts;
                if (shop) q.labor += i.labor;
                foreach (float w in i.Work(shop)) q.apart += Whole((i.needsParts ? 1f : 0f) + w);
                if (q.no != null) continue;
                if (!i.IsMod && i.line.kind == Upgrades.Kind.Tires && car.noWheels) { q.no = "no wheels on the car"; q.at = i; }
                else if (i.line.kit && i.to > 1 && Upgrades.NaUnder(car) >= CarTune.HighComp && car.pistons == 0 && Upgrades.ModJob(s, car, Upgrades.Mod.LowPistons) == null
                         && !items.Exists(x => x.line.mod == Upgrades.Mod.LowPistons)) { q.no = "order the pistons with it"; q.at = i; }
                else if (!shop && !i.canDiy) { q.no = "needs skill " + i.skill + ", yours " + Mathf.FloorToInt(s.mechSkill); q.at = i; }
            }
            q.tow = shop && items.Count > 0 ? TowFor(s, car) : 0;
            q.total = q.parts + q.labor + q.tow;
            q.days = DaysOf(s, car, items, shop);
            q.apart = Mathf.Max(q.apart, q.days);
            if (items.Count == 0) q.no = "nothing on the order";
            // (a stage alone may be left at the shop from the house, so may an order: counter false, as Upgrades.Order)
            q.no = CarWhere.RefuseWork(s, car, shop ? CarWhere.VenueMechanic : CarWhere.VenueDiy, counter: false) ?? q.no;
            if (q.no == null && s.money < q.total) q.no = "you are " + MenuKit.Money(q.total - s.money) + " short";
            return q;
        }

        /// <summary>Order it, all of it or nothing: paid now, one day for all of it. Null, or why not.</summary>
        /// <param name="at">The shop it was ordered from on the phone; null: the one he stands in, or the town's.</param>
        public static string Place(LifeState s, OwnedCar car, CarSpec spec, List<Item> items, bool shop, LifeSim.Place at = null)
        {
            if (s == null || car == null || spec == null) return "no car";
            var q = Of(s, car, spec, items, shop);
            if (q.no != null) return q.no;
            s.money -= q.total;
            var said = new List<string>();
            foreach (var i in items)
            {
                bool off = i.sheet.TurboOff && (i.IsMod ? i.line.mod == Upgrades.Mod.Supercharger : i.line.kind == Upgrades.Kind.Power);
                if (!shop) for (int n = 0; n < i.work.Count; n++) s.mechSkill = Mathf.Min(100f, s.mechSkill + FaultCatalog.DiySkillGain(s.mechSkill, i.skill));
                string label = i.IsMod ? i.line.name : i.line.choice || i.line.kind == Upgrades.Kind.Power ? PartShop.StageName(spec, i.line, i.to)
                                                     : Upgrades.KindLabels[(int)i.line.kind] + " STAGE " + i.to;
                said.Add(label);
                if (i.IsMod && !shop && i.own.Count == 0)
                {
                    Upgrades.SetMod(car, i.line.mod.Value, true);
                    if (off) car.turboOff = true;
                    continue;
                }
                if (i.line.kit) Upgrades.StartKit(s, car, i.sheet);   // (the way is chosen when the kit is paid for: Upgrades.Order)
                s.pendingParts.Add(new PendingPart
                {
                    carId = car.id, faultId = "", label = label, stat = "engine", add = 0, readyDay = s.day + q.days,
                    venue = shop ? CarWhere.VenueMechanic : CarWhere.VenueDiy,
                    upgradeKind = i.IsMod ? Upgrades.ModKey(i.line.mod.Value) : Upgrades.UpgradeKindKey(i.line.kind),
                    upgradeStage = i.IsMod ? 1 : i.to, turboOff = off, used = i.own.Count > 0,
                });
            }
            foreach (var i in items) Pick(car, i.line, 0);
            if (q.tow > 0) s.calendarLog.Add(LifeRules.CarLine(s, car) + "towed to " + PhoneTalk.Sentence(ShopFor(s, car, at)?.name ?? CarWhere.MechanicName) + " - " + MenuKit.Money(q.tow));
            s.calendarLog.Add(LifeRules.CarLine(s, car) + (shop ? "booked " : "started on ") + string.Join(", ", said.ToArray()).ToLowerInvariant() +
                              " (" + MenuKit.Money(q.total - q.tow) + (q.days > 0 ? ", " + q.days + "d)" : ")"));
            if (shop) LifeRules.DropOff(s, car, CarWhere.VenueMechanic, at);
            return null;
        }
    }
}
