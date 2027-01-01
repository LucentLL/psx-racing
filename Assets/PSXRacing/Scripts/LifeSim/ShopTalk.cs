using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    // =================== WHAT IS SAVED (LifeState.phone, v36) ===================

    /// <summary>One line of a shop's bill (a price, or what is taken off it).</summary>
    [Serializable]
    public class BillLine
    {
        public string what = "";
        public int price;
    }

    /// <summary>One car at one shop, from the first word about it to the keys (see <see cref="ShopTalk"/>).</summary>
    [Serializable]
    public class ShopCase
    {
        public string place = "", carId = "";
        /// <summary>ShopTalk.Here .. ShopTalk.Ready.</summary>
        public int state;
        /// <summary>The block (Duty.Ord) it came to this state in, and the one the shop calls back in.</summary>
        public int since, due;
        /// <summary>The fault the player pointed them at ([MECHANIC]): found for certain.</summary>
        public string hint = "";
        /// <summary>"Do whatever it needs": they decide and start, then call.</summary>
        public bool blank;
        /// <summary>Prices have been said; the crash damage goes on the policy; they go through all of it ([TRACK]).</summary>
        public bool priced, claim, thorough;
        /// <summary>They have looked it over (the look is on the bill when nothing is ordered).</summary>
        public bool looked;
        /// <summary>The work they named, most urgent first (ShopTalk's codes: f:id, cool:n, svc:n, eng, paint).</summary>
        public List<string> jobs = new List<string>();
        /// <summary>Of those, what the car does not need (a shop that does not like you).</summary>
        public List<string> padding = new List<string>();
        /// <summary>What the player took off or left out when picking.</summary>
        public List<string> leftOut = new List<string>();
        /// <summary>What was asked for and could not be ordered, and why: they always say so.</summary>
        public List<string> dropped = new List<string>();
        public string dropWhy = "";
        /// <summary>The favors asked on this visit (ShopTalk.Deal*).</summary>
        public List<string> deals = new List<string>();
        public List<BillLine> bill = new List<BillLine>();
        /// <summary>Work was ordered on this visit: the look is free.</summary>
        public bool ordered;
        /// <summary>They have asked once what to do with a car nobody ordered work on.</summary>
        public bool nudged;
        /// <summary>life148: "when you're done, send it on": the place the truck takes it to (the paint shop's id), or empty.</summary>
        public string sendOn = "";
        /// <summary>life148: the color picked at the paint shop's counter for the paint after the body work; -1 the one it wears.</summary>
        public int paintPick = -1;
        /// <summary>life152: that color was given to them on the phone: a look at the car does not forget it, and the paint is on the list.</summary>
        public bool colorAsked;
    }

    /// <summary>What the player has had done at a place, and how the bills were paid.</summary>
    [Serializable]
    public class ShopCount
    {
        public string place = "";
        public int jobs, spent, paidFull, paidLate;
    }

    /// <summary>A call that came in: answered, or on the answering machine.</summary>
    [Serializable]
    public class PhoneMessage
    {
        public string place = "", carId = "", kind = "";
        public int ord;
        public bool heard;
    }

    /// <summary>Something said on the phone that is not said twice: what, and the day.</summary>
    [Serializable]
    public class PhoneFact
    {
        public string key = "";
        public int day;
    }

    [Serializable]
    public class PhoneBook
    {
        public List<PhoneFact> facts = new List<PhoneFact>();
        public List<ShopCase> cases = new List<ShopCase>();
        public List<ShopCount> counts = new List<ShopCount>();
        public List<PhoneMessage> messages = new List<PhoneMessage>();
    }

    /// <summary>
    /// THE SHOP KNOWS (owner, 2026-12-24, playing PC141: "I had a car towed to the mechanic, called them, and they didn't
    /// acknowledge it or give an option to work on it").
    ///
    /// WHY THEY DID NOT: the tow does put the car there (OwnedCar.standAt), and it hands the keys to another car
    /// (CarWhere.HandOver). The phone's page for the mechanic only ever read the car being DRIVEN and had three fixed
    /// questions; it never asked who stands in the shop. And every job is refused away from the counter
    /// (CarWhere.CounterRefusal), so there was nothing it could have offered.
    ///
    /// Now a car at a mechanic's or the dealer's has a CASE: it waits for orders, they look at it, they CALL BACK (the phone
    /// rings at home; nobody home, the answering machine), the player answers, the work is ordered and the bill is paid when
    /// the car is collected.
    ///
    /// NO SECOND SET OF RULES: the look is Inspection.ProLook, the work is LifeRules.OrderRepair / BuyService /
    /// BuyCoolingService / OrderEngineJob at the counter's own prices. All of them pay through <see cref="Pay"/>, and while a
    /// case is <see cref="Tab"/> its price is a line of the bill instead of cash.
    /// </summary>
    public static class ShopTalk
    {
        /// <summary>LAB "phonetalk" (PSX_PHONETALK=0: the old page, and no shop calls back).</summary>
        public static bool On = Environment.GetEnvironmentVariable("PSX_PHONETALK") != "0";

        // ---- a case's states ----
        public const int Here = 0;       // it stands there and waits for orders
        public const int Expected = 1;   // the player said it is coming
        public const int Looking = 2;    // they are looking it over
        public const int Estimate = 3;   // they have called: what is it to be?
        public const int Working = 4;    // ordered
        public const int Ready = 5;      // done, or left as it is: collect it

        // ---- the messages ----
        public const string MsgEstimate = "estimate", MsgBlank = "blank", MsgReady = "ready", MsgOrders = "orders", MsgMore = "more";

        // ---- the favors ----
        public const string DealLookNow = "looknow", DealRush = "rush", DealPrice = "price", DealTrack = "track";
        /// <summary>The same two, paid for: not a favor.</summary>
        public const string DealLookCash = "lookcash", DealRushCash = "rushcash";

        // =================== the numbers, in one place ===================
        /// <summary>A car nobody has ordered work on: they call after this many blocks.</summary>
        public const int NudgeBlocks = 3;
        /// <summary>A car the player said he would bring is expected this many days.</summary>
        public const int ExpectDays = 5;
        /// <summary>One day in this many the shop is full: the look waits for the next morning.</summary>
        public const int FullDayOneIn = 4;
        /// <summary>[CASH]: to have it looked at while you hold.</summary>
        public const int LookNowCash = 20;
        /// <summary>[CASH]: a day sooner costs this share of the bill, between these two.</summary>
        public const float RushShare = 0.15f;
        public const int RushMin = 40, RushMax = 250;
        /// <summary>[REGULAR]: this many jobs, every bill paid in full; and what is taken off.</summary>
        public const int RegularJobs = 3;
        public const float RegularOff = 0.10f;
        /// <summary>[PIZZA]: good deliveries to the place, and the standing GOOD or better.</summary>
        public const int PizzaDrops = 2;
        /// <summary>[MECHANIC]: the skill it takes to talk shop (a new game starts at 15).</summary>
        public const int KnowSkill = 25;
        /// <summary>[STREET] / [TRACK]: the reputation it takes to be known (StreetTier KNOWN; the same for the track).</summary>
        public const int StreetNeeds = 25, TrackNeeds = 25, StreetWordNeeds = 50;
        /// <summary>A bill the player could not pay in full costs this much standing.</summary>
        public const int LatePoints = -2;
        /// <summary>From this score on, a job "can't wait".</summary>
        public const int UrgentAt = 450;

        // =================== the book ===================

        public static PhoneBook Book(LifeState s)
        {
            if (s.phone == null) s.phone = new PhoneBook();
            if (s.phone.cases == null) s.phone.cases = new List<ShopCase>();
            if (s.phone.counts == null) s.phone.counts = new List<ShopCount>();
            if (s.phone.messages == null) s.phone.messages = new List<PhoneMessage>();
            if (s.phone.facts == null) s.phone.facts = new List<PhoneFact>();
            return s.phone;
        }

        const int FactsKept = 80;
        /// <summary>The last day this was said yes (or no) to, or 0.</summary>
        public static int FactDay(LifeState s, string key)
        {
            if (s == null || s.phone == null || s.phone.facts == null) return 0;
            foreach (var f in s.phone.facts) if (f != null && f.key == key) return f.day;
            return 0;
        }
        public static void Note(LifeState s, string key)
        {
            var l = Book(s).facts;
            l.RemoveAll(f => f == null || f.key == key);
            l.Add(new PhoneFact { key = key, day = Mathf.Max(1, s.day) });
            while (l.Count > FactsKept) l.RemoveAt(0);
        }

        public static ShopCase CaseOf(LifeState s, OwnedCar car)
        {
            if (s == null || car == null || s.phone == null || s.phone.cases == null) return null;
            foreach (var c in s.phone.cases) if (c != null && c.carId == car.id) return c;
            return null;
        }

        public static ShopCount CountOf(LifeState s, string place)
        {
            if (s == null || s.phone == null || s.phone.counts == null) return null;
            foreach (var c in s.phone.counts) if (c != null && c.place == place) return c;
            return null;
        }

        static ShopCount Count(LifeState s, string place)
        {
            var c = CountOf(s, place);
            if (c != null) return c;
            c = new ShopCount { place = place };
            Book(s).counts.Add(c);
            return c;
        }

        /// <summary>Do they take a car in and call about it? The mechanics, the dealer's workshop and (life148) the paint shops.</summary>
        public static bool Talks(Place p) => p != null && (p.kind == PlaceKind.Mechanic || p.kind == PlaceKind.Dealer || IsBody(p));
        /// <summary>life148: a paint shop that does body work (<see cref="BodyShop"/>).</summary>
        public static bool IsBody(Place p) => p != null && p.kind == PlaceKind.Paint && BodyShop.On;

        static ShopCase Open(LifeState s, OwnedCar car, string place, int state)
        {
            var b = Book(s);
            b.cases.RemoveAll(x => x == null || x.carId == car.id);
            var c = new ShopCase { place = place, carId = car.id, state = state, since = Duty.NowOrd(s) };
            b.cases.Add(c);
            return c;
        }

        static void Close(LifeState s, ShopCase c)
        {
            if (c == null) return;
            var b = Book(s);
            b.cases.Remove(c);
            b.messages.RemoveAll(m => m == null || m.carId == c.carId);
            if (Ringing != null && Ringing.carId == c.carId) Ringing = null;
            if (Unheard(s) == 0) lastNews = null;
        }

        static void To(LifeState s, ShopCase c, int state) { c.state = state; c.since = Duty.NowOrd(s); }

        // =================== opening hours, on the phone ===================
        // Only the phone has them: a counter serves whenever the player stands at it, as before. Closed is never a dead end:
        // word left on their machine does the same as saying it.

        /// <summary>Does somebody pick up at this place in this block?</summary>
        public static bool Answers(Place p, int slot)
        {
            if (p == null) return false;
            slot = ((slot % LifeRules.SlotCount) + LifeRules.SlotCount) % LifeRules.SlotCount;
            if (Relations.IsHiddenShop(p.id)) return slot >= 4 || slot == 0;          // EVENING, NIGHT, DAWN
            switch (p.kind)
            {
                case PlaceKind.Mechanic:
                case PlaceKind.Dealer:
                case PlaceKind.Paint:
                case PlaceKind.Dyno:
                case PlaceKind.Clothes:
                case PlaceKind.Wheels:
                case PlaceKind.Junkyard:
                case PlaceKind.Paper: return slot >= 1 && slot <= 4;                  // MORNING to EVENING
                case PlaceKind.Boss: return LifeRules.ShiftSlot(slot);                // while the shop is open
                default: return true;
            }
        }

        public static bool AnswersNow(LifeState s, Place p) => s != null && Answers(p, s.slotIndex);

        /// <summary>The first block after now that somebody is in (on a later day when asked).</summary>
        static int NextOpen(LifeState s, Place p, bool laterDay)
        {
            int now = Duty.NowOrd(s);
            for (int o = now + 1; o < now + 3 * LifeRules.SlotCount; o++)
            {
                if (laterDay && o / LifeRules.SlotCount <= s.day) continue;
                if (Answers(p, o % LifeRules.SlotCount)) return o;
            }
            return now + 1;
        }

        /// <summary>Is the shop full today? The same answer all day; about one day in <see cref="FullDayOneIn"/>.</summary>
        public static bool FullDay(LifeState s, Place p)
        {
            if (FullDayOverride >= 0) return FullDayOverride == 1;
            if (s == null || p == null) return false;
            int h = s.day * 7919 + p.id.Length * 104729 + p.id[0] * 31;
            h ^= h >> 7;
            return (h & 0x7fffffff) % FullDayOneIn == 0;
        }
        /// <summary>Tests and previews only: 0 never, 1 always.</summary>
        public static int FullDayOverride = -1;

        // =================== the till ===================

        /// <summary>The case whose work goes on the bill right now (only inside <see cref="Order"/>).</summary>
        public static ShopCase Tab { get; private set; }

        /// <summary>Is this car's work being ordered over the phone, on its shop's bill?</summary>
        public static bool OnAccount(OwnedCar car) => Tab != null && car != null && Tab.carId == car.id;

        /// <summary>
        /// THE ONE TILL for work at a shop (the rules in LifeRules call it where they used to take the money): cash at the
        /// counter, or a line of the bill while the work is ordered by phone. The reason it was refused, or null.
        /// </summary>
        public static string Pay(LifeState s, OwnedCar car, int venue, int price, string what)
        {
            if (OnAccount(car))
            {
                Tab.bill.Add(new BillLine { what = what ?? "", price = price });
                if (venue == CarWhere.VenuePaint) Shells.PutIn(car, price);
                return null;
            }
            if (s.money < price) return "need " + MenuKit.Money(price);
            s.money -= price;
            if (venue > CarWhere.VenueDiy) CountPaid(s, HomeCalls.PricePlaceFor(car, venue), 1, price, true);
            if (venue == CarWhere.VenuePaint) Shells.PutIn(car, price);
            return null;
        }

        /// <summary>Jobs done and money paid at a place (what makes a regular).</summary>
        public static void CountPaid(LifeState s, string place, int jobs, int paid, bool inFull)
        {
            if (s == null || string.IsNullOrEmpty(place) || paid <= 0) return;
            var c = Count(s, place);
            c.jobs += jobs;
            c.spent += paid;
            if (inFull) c.paidFull++; else c.paidLate++;
        }

        public static int BillOf(ShopCase c)
        {
            int t = 0;
            if (c != null && c.bill != null) foreach (var l in c.bill) if (l != null) t += l.price;
            return Mathf.Max(0, t);
        }

        /// <summary>What a car's shop will want when it is collected (0: nothing is owed).</summary>
        public static int BillOf(LifeState s, OwnedCar car)
        {
            var c = CaseOf(s, car);
            return BillOf(c) + (c != null && c.state == Estimate ? LookFee(s, c) : 0);   // looked at, called, never answered: the look
        }

        /// <summary>Every open bill of the player's.</summary>
        public static int OpenBills(LifeState s)
        {
            int t = 0;
            if (s != null && s.phone != null && s.phone.cases != null) foreach (var c in s.phone.cases) t += BillOf(c);
            return t;
        }

        /// <summary>"DELMAR AUTO PAID $612", for the next toast to carry (read once, like LifeRules.lastCarBack).</summary>
        public static string lastBill;

        /// <summary>
        /// The car leaves its shop, by whatever way (driven home, on the truck, swapped, sold): the bill is paid and the case
        /// is closed. What the wallet does not cover goes on a payment plan, the way a hospital's does (Insurance.Charge), and
        /// the shop remembers it.
        /// </summary>
        public static void Leaving(LifeState s, OwnedCar car)
        {
            var c = CaseOf(s, car);
            if (c == null || c.state == Expected) return;   // (on its way there: that is not leaving)
            AddLookFee(s, c);
            Settle(s, c);
            Close(s, c);
        }

        static void Settle(LifeState s, ShopCase c)
        {
            int total = BillOf(c);
            if (total <= 0) return;
            var p = Places.ById(c.place);
            string name = p != null ? p.name : "the shop";
            int jobs = 0;
            foreach (var l in c.bill) if (l != null && l.price > 0 && l.what != LookedAt && l.what != LookedNow && l.what != PutAhead) jobs++;
            int owed = Insurance.Charge(s, total, PhoneTalk.Sentence(name) + "'s bill");
            CountPaid(s, c.place, jobs, total, owed <= 0);
            if (owed > 0) Relations.Knock(s, c.place, LatePoints);
            lastBill = owed <= 0 ? name + " PAID " + MenuKit.Money(total)
                                 : name + ": " + MenuKit.Money(total) + " BILL, " + MenuKit.Money(owed) + " OF IT ON A PAYMENT PLAN";
            s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": paid " + PhoneTalk.Sentence(name) + " " + MenuKit.Money(total - owed) +
                              (owed > 0 ? " of " + MenuKit.Money(total) + ", the rest on a payment plan" : ""));
            c.bill.Clear();
        }

        // =================== a car arrives ===================

        /// <summary>A car was towed, driven or left at a place without work booked. They know it is there.</summary>
        public static void Arrived(LifeState s, OwnedCar car)
        {
            if (!On || s == null || car == null) return;
            var p = CarWhere.StandPlace(s, car);
            if (!Talks(p)) return;
            var c = CaseOf(s, car);
            if (c != null && c.state == Expected && c.place == p.id)
            {
                // They were told what it is for: straight to the lift.
                StartLook(s, car, p, false);
                return;
            }
            if (c == null || c.place != p.id) Open(s, car, p.id, Here);
        }

        /// <summary>Work was booked at the counter (LifeRules.DropOff): it is on the lift, whatever they were asked before.</summary>
        public static void Booked(LifeState s, OwnedCar car)
        {
            if (!On || s == null || car == null || OnAccount(car)) return;
            var p = CarWhere.StandPlace(s, car);
            if (!Talks(p)) return;
            var c = OnTheLift(s, car, p);
            if (c.state != Working) To(s, c, Working);
            Heard(s, c);
        }

        /// <summary>The player calls about a car whose work was booked and paid at the counter.</summary>
        public static ShopCase OnTheLift(LifeState s, OwnedCar car, Place p) => CaseOf(s, car) ?? Open(s, car, p.id, Working);

        /// <summary>"I'm bringing one in."</summary>
        public static ShopCase Expect(LifeState s, OwnedCar car, Place p, string hint, bool blank)
        {
            var c = Open(s, car, p.id, Expected);
            c.hint = hint ?? "";
            c.blank = blank;
            return c;
        }

        public static void NotComing(LifeState s, OwnedCar car)
        {
            var c = CaseOf(s, car);
            if (c != null && c.state == Expected) Close(s, c);
        }

        /// <summary>They will look it over and call (the case, with the block they call in).</summary>
        public static ShopCase StartLook(LifeState s, OwnedCar car, Place p, bool waitForMorning)
        {
            var c = CaseOf(s, car) ?? Open(s, car, p.id, Here);
            To(s, c, Looking);
            c.due = NextOpen(s, p, waitForMorning && AnswersNow(s, p));
            return c;
        }

        // =================== the look ===================

        static Inspection.Pro Who(Place p) => p != null && p.kind == PlaceKind.Dealer ? Inspection.Pro.Dealer : Inspection.Pro.Mechanic;
        static int VenueOf(Place p) => p == null || CarWhere.VenueOfKind(p.kind) == CarWhere.VenueDiy ? CarWhere.VenueMechanic : CarWhere.VenueOfKind(p.kind);
        static FaultCatalog.Venue FaultVenue(Place p) => (FaultCatalog.Venue)VenueOf(p);

        /// <summary>They have looked: what they found is known (Inspection.ProLook: the counter's own inspection), and the
        /// case is an estimate.</summary>
        public static List<string> Look(LifeState s, ShopCase c)
        {
            var car = s.FindCar(c.carId);
            var p = Places.ById(c.place);
            var found = IsBody(p) ? BodyShop.Look(s, car) : Inspection.ProLook(s, car, Who(p), c.hint);
            c.looked = true;
            c.priced = false;
            if (!c.colorAsked) c.paintPick = -1;
            NameTheWork(s, c);
            To(s, c, Estimate);
            return found;
        }

        /// <summary>life148: he stands at the counter with the car outside: they walk round it with him (a free estimate), and the
        /// page has the same list the phone has. Work under way: null, nothing is looked at again.</summary>
        public static ShopCase AtCounter(LifeState s, OwnedCar car, Place p)
        {
            var c = CaseOf(s, car);
            if (c == null || c.place != p.id) c = Open(s, car, p.id, Here);
            else if (c.state == Working && CarWhere.AwayJob(s, car) != null) return null;
            BodyShop.Look(s, car);
            c.looked = c.priced = true;
            NameTheWork(s, c);   // (the case stays what it was: he may just walk out again)
            Heard(s, c);
            return c;
        }

        /// <summary>"Just fix what I know is wrong": the list without a look (what they have not seen they do not name).</summary>
        public static void KnownWork(LifeState s, ShopCase c)
        {
            c.looked = false;
            c.priced = false;
            NameTheWork(s, c);
            To(s, c, Estimate);
        }

        /// <summary>The list they read out: every known fault this shop can do, the worn cooling parts, worn tires, the engine.
        /// Most urgent first. A shop that does not like you adds what the car does not need, unless you told them where to look.</summary>
        public static void NameTheWork(LifeState s, ShopCase c)
        {
            var car = s.FindCar(c.carId);
            var p = Places.ById(c.place);
            c.jobs.Clear();
            c.padding.Clear();
            c.leftOut.Clear();
            c.dropped.Clear();
            c.dropWhy = "";
            if (car == null || p == null) return;
            if (IsBody(p)) { c.jobs.AddRange(BodyShop.Jobs(s, car)); BodyShop.AddColor(s, car, c); c.jobs.Sort((a, b) => Urgency(car, b).CompareTo(Urgency(car, a))); return; }
            bool mech = p.kind == PlaceKind.Mechanic;
            bool engine = mech && LifeRules.EngineJobOffered(car) && !s.pendingParts.Exists(x => x.carId == car.id && x.IsEngineJob);
            if (engine) c.jobs.Add("eng");
            foreach (var f in car.faults)
            {
                if (f == null || f.hidden || c.jobs.Contains("f:" + f.id)) continue;
                if (engine && FaultClass.ClearedByEngineJob(f)) continue;             // the engine job does it
                if (car.noWheels && f.stat == "tires") continue;
                if (s.pendingParts.Exists(x => x.carId == car.id && x.faultId == f.id)) continue;
                if (!FaultCatalog.GetQuote(s, car, f, FaultVenue(p)).available) continue;
                c.jobs.Add("f:" + f.id);
            }
            if (mech && c.looked)
            {
                bool cooling = c.jobs.Contains("f:cooling_fail"), leak = c.jobs.Contains("f:radiator_leak");
                for (int i = 0; i < LifeRules.CoolingServices.Length; i++)
                {
                    var part = LifeRules.CoolingServices[i].part;
                    if (LifeRules.CoolPartCond(car, part) >= Inspection.CoolPartWornBelow) continue;
                    if (cooling && (part == LifeRules.CoolPart.Radiator || part == LifeRules.CoolPart.Hoses || part == LifeRules.CoolPart.Coolant)) continue;
                    if (leak && part == LifeRules.CoolPart.Radiator) continue;
                    if (engine && (part == LifeRules.CoolPart.Hoses || part == LifeRules.CoolPart.Coolant)) continue;
                    c.jobs.Add("cool:" + i);
                }
                if (!car.noWheels && car.tires < 45f && !c.jobs.Contains("f:tire_wear")) c.jobs.Add("svc:" + ServiceIndex("NEW TIRES"));
            }
            c.jobs.Sort((a, b) => Urgency(car, b).CompareTo(Urgency(car, a)));
            if (mech && c.looked && string.IsNullOrEmpty(c.hint) && Relations.On && Relations.Level(s, p.id) <= 1)
            {
                // What a car in good shape gets sold: real work at the real price that changes next to nothing.
                if (!engine && car.engine >= 70f && !Doubles(s, c, "ENGINE TUNE-UP")) Pad(c, "svc:" + ServiceIndex("ENGINE TUNE-UP"));
                if (!engine && car.coolant >= 80f && !c.jobs.Contains("f:cooling_fail")) Pad(c, "cool:3");
                if (c.padding.Count == 0 && car.tires >= 70f && !car.noWheels) Pad(c, "svc:" + ServiceIndex("TIRE ROTATION"));
            }
        }

        /// <summary>Is the part this service replaces on the list already, or booked? He may pad a bill, not bill one part twice.</summary>
        static bool Doubles(LifeState s, ShopCase c, string service)
        {
            foreach (var id in FaultClass.ServiceClearsIds(service))
                if (c.jobs.Contains("f:" + id) || s.pendingParts.Exists(x => x.carId == c.carId && x.faultId == id)) return true;
            return false;
        }

        static void Pad(ShopCase c, string code) { c.jobs.Add(code); c.padding.Add(code); }

        static int ServiceIndex(string name)
        {
            for (int i = 0; i < LifeRules.MechanicServices.Length; i++) if (LifeRules.MechanicServices[i].name == name) return i;
            return 0;
        }

        static CarFault FaultOf(OwnedCar car, string code)
        {
            if (car == null || code == null || !code.StartsWith("f:", StringComparison.Ordinal)) return null;
            string id = code.Substring(2);
            foreach (var f in car.faults) if (f != null && !f.hidden && f.id == id) return f;
            return null;
        }

        static int IndexOf(string code) => int.TryParse(code.Substring(code.IndexOf(':') + 1), out int n) ? n : 0;

        /// <summary>How soon it has to be done (from <see cref="UrgentAt"/> on: "can't wait"), read off what the fault really does.</summary>
        public static int Urgency(OwnedCar car, string code)
        {
            if (string.IsNullOrEmpty(code) || car == null) return 0;
            if (code.StartsWith("eng", StringComparison.Ordinal)) return 1000;
            if (code == BodyShop.PaintCode) return 5;   // last: it goes on when the metal is done
            if (code.StartsWith("cool:", StringComparison.Ordinal))
            {
                var part = LifeRules.CoolingServices[Mathf.Clamp(IndexOf(code), 0, LifeRules.CoolingServices.Length - 1)].part;
                float cond = LifeRules.CoolPartCond(car, part);
                return cond < 35f ? 720 : cond < 55f ? 300 : 150;
            }
            if (code.StartsWith("svc:", StringComparison.Ordinal)) return IndexOf(code) == ServiceIndex("NEW TIRES") ? (car.tires < 30f ? 620 : 260) : IndexOf(code) == ServiceIndex(BodyShop.Full) ? 60 : 20;
            return Urgency(FaultOf(car, code));
        }

        /// <summary>The same for a fault, named yet or not.</summary>
        static int Urgency(CarFault f)
        {
            if (f == null) return 0;
            if (CrashFates.IsFailRow(f.id)) return 950;
            var e = FaultCatalog.Effect(f.id);
            if (f.id == "cooling_fail" || f.id == "radiator_leak") return 820;
            if (f.id == "timing_belt" || f.id == "timing_chain" || f.id == FaultIds.UsedEngineWorn) return 700;
            if (e.brakeMult < 0.95f) return 760;
            if (f.id == "ball_joint" || f.id == "lamp_out") return 600;
            if (e.gripMult < 0.86f || Mathf.Abs(e.steerPull) > 0.05f) return 560;
            if (e.engineWearMult > 1.25f) return 540;
            if (e.accelMult < 0.86f || e.shiftMult > 1.5f) return 480;
            var k = FaultClass.Of(f.id);
            bool looks = k == FaultClassKind.PaintFinish || k == FaultClassKind.Body;
            return (looks ? 20 : 200) + Mathf.Min(90, f.cost / 10);
        }

        public static bool Urgent(OwnedCar car, string code) => Urgency(car, code) >= UrgentAt;

        // =================== what it is called and what it costs ===================

        /// <summary>The line on the work order: the job's name in the game (the fault's own, or the service's).</summary>
        public static string JobName(OwnedCar car, string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            if (code.StartsWith("cool:", StringComparison.Ordinal)) return LifeRules.CoolingServices[Mathf.Clamp(IndexOf(code), 0, LifeRules.CoolingServices.Length - 1)].name;
            if (code.StartsWith("svc:", StringComparison.Ordinal)) return LifeRules.MechanicServices[Mathf.Clamp(IndexOf(code), 0, LifeRules.MechanicServices.Length - 1)].name;
            if (code == "eng") return car != null && car.engineBlown ? "THE ENGINE IS GONE" : "THE ENGINE IS WORN OUT";
            if (code == BodyShop.PaintCode) return "NEW PAINT, SAME COLOR";
            if (code == "eng:" + LifeRules.JobRebuild) return "ENGINE REBUILD";
            if (code == "eng:" + LifeRules.JobSwap) return "USED ENGINE, INSTALLED";
            var f = FaultOf(car, code);
            return f != null ? Shown.Of(f.label).ToUpperInvariant() : "";
        }

        /// <summary>What this shop asks for it: the counter's own price. (The engine has two: see EngineJobs.)</summary>
        public static int JobPrice(LifeState s, ShopCase c, string code)
        {
            var car = s.FindCar(c.carId);
            if (car == null || string.IsNullOrEmpty(code)) return 0;
            if (code.StartsWith("cool:", StringComparison.Ordinal))
                return Clubs.MechanicPrice(s, car, LifeRules.ServiceCost(car, LifeRules.CoolingServices[Mathf.Clamp(IndexOf(code), 0, LifeRules.CoolingServices.Length - 1)].cost));
            if (code.StartsWith("svc:", StringComparison.Ordinal))
                return BodyShop.Price(s, car, Mathf.Clamp(IndexOf(code), 0, LifeRules.MechanicServices.Length - 1));
            if (code == BodyShop.PaintCode) return BodyShop.PaintPrice(s, car);
            if (code == "eng") return LifeRules.EngineJobPrice(car, LifeRules.JobSwap);
            if (code.StartsWith("eng:", StringComparison.Ordinal)) return LifeRules.EngineJobPrice(car, code.Substring(4));
            var f = FaultOf(car, code);
            return f == null ? 0 : FaultCatalog.GetQuote(s, car, f, FaultVenue(Places.ById(c.place))).price;
        }

        /// <summary>The jobs still on the list: named, and not left out by the player.</summary>
        public static List<string> Listed(ShopCase c)
        {
            var l = new List<string>();
            foreach (var j in c.jobs) if (!c.leftOut.Contains(j)) l.Add(j);
            return l;
        }

        public static List<string> UrgentOf(LifeState s, ShopCase c)
        {
            var car = s.FindCar(c.carId);
            var l = new List<string>();
            foreach (var j in Listed(c)) if (Urgent(car, j)) l.Add(j);
            return l;
        }

        /// <summary>Is there crash damage on the list the policy would pay for (Insurance.ClaimOffered)?</summary>
        public static bool ClaimOffered(LifeState s, ShopCase c)
        {
            var car = s.FindCar(c.carId);
            var v = FaultVenue(Places.ById(c.place));
            foreach (var j in Listed(c)) if (Insurance.ClaimOffered(s, car, FaultOf(car, j), v) && OnClaim(s, c, j, true)) return true;
            return false;
        }

        public static bool OnClaim(LifeState s, ShopCase c, string code, bool asIf = false)
        {
            if (!c.claim && !asIf) return false;
            var car = s.FindCar(c.carId);
            var f = FaultOf(car, code);
            if (f == null || !Insurance.ClaimOffered(s, car, f, FaultVenue(Places.ById(c.place)))) return false;
            return Insurance.RepairPay(s, car, JobPrice(s, c, code), f.hitId).insurerPaid > 0;
        }

        /// <summary>What these jobs come to for the player: the shop's prices, less what the policy pays when the crash damage
        /// is on it. The same sums ordering them does, in the same order.</summary>
        public static int Total(LifeState s, ShopCase c, List<string> codes)
        {
            var car = s.FindCar(c.carId);
            int t = 0;
            var met = new List<int>();
            foreach (var j in Ordered(s, c, codes))
            {
                int price = JobPrice(s, c, j);
                if (OnClaim(s, c, j))
                {
                    int hit = FaultOf(car, j).hitId;
                    if (met.Contains(hit)) continue;
                    var pay = Insurance.RepairPay(s, car, price, hit);
                    if (pay.insurerPaid > 0) met.Add(hit);
                    price = pay.playerOwes;
                }
                t += price;
            }
            return t;
        }

        /// <summary>Dearest crash row first, so the deductible is met once; the rest as they are.</summary>
        static List<string> Ordered(LifeState s, ShopCase c, List<string> codes)
        {
            var l = new List<string>(codes);
            if (c.claim) l.Sort((a, b) => (OnClaim(s, c, b) ? JobPrice(s, c, b) : -1).CompareTo(OnClaim(s, c, a) ? JobPrice(s, c, a) : -1));
            if (l.Remove(BodyShop.PaintCode)) l.Add(BodyShop.PaintCode);   // (booked last: it is ready a day after the metal)
            return l;
        }

        /// <summary>The look, when nothing was ordered (the counter's inspection price); 0 when it is waived, and at a body shop, whose estimates are free.</summary>
        public static int LookFee(LifeState s, ShopCase c)
        {
            var car = s.FindCar(c.carId);
            return c.looked && !IsBody(Places.ById(c.place)) && !c.ordered && car != null ? Inspection.ProCost(car, Who(Places.ById(c.place))) : 0;
        }

        // =================== ordering the work ===================

        /// <summary>Will they start on this much work, paid when the car is collected? Cash in hand for it and every other open
        /// bill, or they know you: a regular, or TRUSTED.</summary>
        public static bool GoodForIt(LifeState s, Place p, int total) =>
            s.money - OpenBills(s) >= total || Regular(s, p) || Relations.Level(s, p.id) >= 4;

        /// <summary>
        /// THE PLAYER SAYS YES: every job through the rule the counter uses, its price on the bill, the car on the lift until
        /// the last one is done. Null, or why nothing could be ordered.
        /// </summary>
        public static string Order(LifeState s, ShopCase c, List<string> codes)
        {
            var car = s.FindCar(c.carId);
            var p = Places.ById(c.place);
            if (car == null || p == null) return "no car";
            if (!CarWhere.WaitingAt(s, car) && CarWhere.AwayJob(s, car) == null && CarWhere.CounterRefusal(s, car, VenueOf(p)) != null) return "it is not here";   // (life148: or he stands at the counter with it outside)
            string first = null;
            int done = 0;
            c.dropped.Clear();
            c.dropWhy = "";
            Tab = c;
            try
            {
                foreach (var j in Ordered(s, c, codes))
                {
                    string err = OrderOne(s, c, car, p, j);
                    if (err == null) { done++; continue; }
                    if (first == null) first = err;
                    if (err == AlreadyDone) continue;   // another job on the list did it
                    c.dropped.Add(j);
                    if (c.dropWhy == "") c.dropWhy = err;
                }
            }
            finally { Tab = null; }
            if (done > 0) c.ordered = true;
            LifeRules.lastDropOff = null;   // (the diary has it; no toast about leaving a car that was there already)
            if (done == 0) return first ?? "nothing to do";
            To(s, c, Working);
            return null;
        }

        const string AlreadyDone = "it is done";
        static string OrderOne(LifeState s, ShopCase c, OwnedCar car, Place p, string code)
        {
            if (code == "eng") code = "eng:" + LifeRules.JobSwap;
            if (code.StartsWith("eng:", StringComparison.Ordinal)) return LifeRules.OrderEngineJob(s, car, code.Substring(4));
            if (code.StartsWith("svc:", StringComparison.Ordinal))
            {
                int i = IndexOf(code);
                string err = LifeRules.BuyService(s, car, i);
                if (err == null && !BodyShop.Service(LifeRules.MechanicServices[i].name)) KeepOnLift(s, car, p, LifeRules.MechanicServices[i].name);
                return err;
            }
            if (code.StartsWith("cool:", StringComparison.Ordinal))
            {
                int i = IndexOf(code);
                string err = LifeRules.BuyCoolingService(s, car, i);
                if (err == null) KeepOnLift(s, car, p, LifeRules.CoolingServices[i].name);
                return err;
            }
            if (code == BodyShop.PaintCode) return BodyShop.Repaint(s, car, c.paintPick);
            var f = FaultOf(car, code);
            if (f == null) return AlreadyDone;
            if (!OnClaim(s, c, code)) return LifeRules.OrderRepair(s, car, f, FaultVenue(p));
            // The policy pays its part: Insurance's own rule puts the insurer's money in the player's hand for the counter to
            // take; here nobody pays yet, so it comes straight off the bill.
            int before = s.money;
            string no = Insurance.OrderRepairOnClaim(s, car, f, FaultVenue(p));
            int cheque = s.money - before;
            if (no == null && cheque > 0)
            {
                s.money -= cheque;
                c.bill.Add(new BillLine { what = HomeCalls.InsurerName + " PAYS", price = -cheque });
            }
            return no;
        }

        /// <summary>While-you-wait work, and nobody is waiting: the car stays on the lift until the next block.</summary>
        static void KeepOnLift(LifeState s, OwnedCar car, Place p, string label)
        {
            CarWhere.NextBlock(s, out int day, out int slot);
            s.pendingParts.Add(new PendingPart
            {
                carId = car.id, faultId = "", label = label, stat = "engine", add = 0,
                readyDay = day, readySlot = slot, venue = VenueOf(p),
            });
        }

        /// <summary>They stop here: the look on the bill when there was one, and the car is out front.</summary>
        public static void LeaveAsIs(LifeState s, ShopCase c)
        {
            AddLookFee(s, c);
            To(s, c, Ready);
            Heard(s, c);
        }

        public const string LookedAt = "LOOKED IT OVER", LookedNow = "LOOKED AT RIGHT AWAY", PutAhead = "PUT AHEAD OF THE LINE";

        static void AddLookFee(LifeState s, ShopCase c)
        {
            if (c.state != Estimate || c.bill.Exists(l => l != null && l.what == LookedAt)) return;
            int fee = LookFee(s, c);
            if (fee > 0) c.bill.Add(new BillLine { what = LookedAt, price = fee });
        }

        // =================== "do whatever it needs" ===================

        /// <summary>
        /// They decide. Who likes you does what the car needs and stops at what you have; who does not know you does the whole
        /// list but the looks of it; who holds a grudge does everything he can write down, whatever you have.
        /// </summary>
        public static List<string> Decide(LifeState s, ShopCase c)
        {
            var car = s.FindCar(c.carId);
            var p = Places.ById(c.place);
            int level = Relations.On && p != null ? Relations.Level(s, p.id) : 2;
            var pick = new List<string>();
            int left = s.money - OpenBills(s);
            foreach (var raw in Listed(c))
            {
                string j = raw;
                if (j == "eng")
                {
                    bool cheap = car.catalogPrice < 9000;
                    j = "eng:" + (level <= 1 || !cheap ? LifeRules.JobRebuild : LifeRules.JobSwap);
                    if (level >= 2 && JobPrice(s, c, j) > left) j = "eng:" + LifeRules.JobSwap;
                }
                int price = JobPrice(s, c, j);
                if (level <= 1) { pick.Add(j); continue; }
                if (IsBody(p)) { if (price <= left) { pick.Add(j); left -= price; } continue; }   // life148: "straight and painted" is what he asked for
                bool take = Urgent(car, raw) || (level == 2 ? Urgency(car, raw) >= 150 : Urgency(car, raw) >= 150 && price <= 150);
                if (!take || price > left) continue;
                pick.Add(j);
                left -= price;
            }
            // An honest man whose customer cannot cover any of it does the first thing anyway only when he trusts him.
            if (pick.Count == 0 && c.jobs.Count > 0 && level >= 4) pick.Add(c.jobs[0] == "eng" ? "eng:" + LifeRules.JobSwap : c.jobs[0]);
            return pick;
        }

        // =================== the favors ===================
        // Shown only to a player who has it; each does something different; nobody rolls for it.

        static PlaceStanding Standing(LifeState s, Place p) => p == null ? null : Relations.Find(s, p.id);

        public static bool Pizza(LifeState s, Place p)
        {
            var st = Standing(s, p);
            return Relations.On && st != null && st.good >= PizzaDrops && Relations.LevelOfPoints(st.points) >= 3;
        }

        public static bool Regular(LifeState s, Place p)
        {
            var c = p == null ? null : CountOf(s, p.id);
            return c != null && c.jobs >= RegularJobs && c.paidLate == 0;
        }

        public static bool Street(LifeState s) => s != null && s.streetRep >= StreetNeeds;
        public static bool Track(LifeState s) => s != null && s.racingRep >= TrackNeeds;
        public static bool Knows(LifeState s) => s != null && s.mechSkill >= KnowSkill;

        public static bool Asked(ShopCase c, string deal) => c != null && c.deals.Contains(deal);

        /// <summary>One favor a visit; what was paid for in cash is not one.</summary>
        public static bool FavorUsed(ShopCase c) => c != null && c.deals.Exists(d => d != DealLookCash && d != DealRushCash);

        /// <summary>The fault a player who knows cars would point them at: the worst one a driver can feel that nobody has named
        /// yet, or null. What is SAID is what the car does (FaultSymptoms), never the part.</summary>
        public static CarFault Suspect(LifeState s, OwnedCar car)
        {
            if (!Knows(s) || car == null) return null;
            CarFault best = null;
            int score = 0;
            foreach (var f in car.faults)
            {
                if (f == null || !f.hidden || FaultSymptoms.CuesOf(f.id).Count == 0) continue;
                int u = Urgency(f);
                if (best == null || u > score) { best = f; score = u; }
            }
            return best;
        }

        /// <summary>"The front end", "the ignition": where on the car, no further.</summary>
        public static string SystemWord(string faultId)
        {
            switch (faultId)
            {
                case "rotor_warp": case "sport_brake_wear": return "the brakes";
                case "ps_leak": return "the power steering";
                case "exhaust_rust": case "exhaust_rot": case "exhaust_damage": return "the exhaust";
                case "trim_rattle": return "the inside";
                case "spark_plugs": case "cam_sensor": case "electrical_sensor": case "o2_sensor": return "the ignition";
                case "intake_manifold": case "carbon_buildup": return "the intake";
            }
            switch (FaultClass.Of(faultId))
            {
                case FaultClassKind.EngineInternal: return "the engine, inside";
                case FaultClassKind.LongBlock: return "the engine";
                case FaultClassKind.Gearbox: return "the transmission";
                case FaultClassKind.Charging: case FaultClassKind.Electrical: return "the electrics";
                case FaultClassKind.Sensors: return "the sensors";
                case FaultClassKind.Cooling: return "the cooling system";
                case FaultClassKind.Chassis: return "the front end";
                default: return "underneath";
            }
        }

        /// <summary>What a day sooner costs in cash.</summary>
        public static int RushPrice(ShopCase c) =>
            Mathf.Clamp(Mathf.RoundToInt(BillOf(c) * RushShare / 5f) * 5, RushMin, RushMax);

        /// <summary>Can this job be done sooner at all?</summary>
        public static bool CanRush(LifeState s, ShopCase c)
        {
            var car = s.FindCar(c.carId);
            var job = car != null ? CarWhere.AwayJob(s, car) : null;
            if (job == null || Asked(c, DealRush) || Asked(c, DealRushCash)) return false;
            return Duty.Ord(job.readyDay, job.readySlot) > SoonestOrd(s, c, job);
        }

        /// <summary>The block it would be done in then.</summary>
        public static int RushOrd(LifeState s, ShopCase c)
        {
            var job = CarWhere.AwayJob(s, s.FindCar(c.carId));
            return job == null ? Duty.NowOrd(s) : SoonestOrd(s, c, job);
        }

        static int SoonestOrd(LifeState s, ShopCase c, PendingPart job)
        {
            int day = Duty.Ord(job.readyDay - 1, LifeRules.MorningSlot);
            return Mathf.Max(day, NextOpen(s, Places.ById(c.place), false));
        }

        /// <summary>A day sooner (never sooner than the next block they are open).</summary>
        public static void Rush(LifeState s, ShopCase c, int cash)
        {
            var car = s.FindCar(c.carId);
            var last = CarWhere.AwayJob(s, car);
            if (last == null) return;
            int ord = SoonestOrd(s, c, last);
            foreach (var j in s.pendingParts)
                if (j != null && j.carId == car.id && j.venue > CarWhere.VenueDiy && Duty.Ord(j.readyDay, j.readySlot) > ord)
                {
                    j.readyDay = ord / LifeRules.SlotCount;
                    j.readySlot = ord % LifeRules.SlotCount;
                }
            if (cash > 0) c.bill.Add(new BillLine { what = PutAhead, price = cash });
            c.deals.Add(cash > 0 ? DealRushCash : DealRush);
        }

        /// <summary>What a regular gets off this bill (5 dollar steps, never nothing).</summary>
        public static int RegularCut(ShopCase c) => Mathf.Max(5, Mathf.RoundToInt(BillOf(c) * RegularOff / 5f) * 5);

        public static void TakeOff(ShopCase c)
        {
            c.bill.Add(new BillLine { what = "REGULAR CUSTOMER", price = -RegularCut(c) });
            c.deals.Add(DealPrice);
        }

        // =================== the clock ===================

        /// <summary>What the last block went on (LifeRules.RecordAct): at home means asleep or on the bench.</summary>
        public static string LastAct = "";
        static bool WasHome => LastAct == LifeRules.ActSleep || LastAct == LifeRules.ActInspect || LastAct == ""
                               || PhoneLine.On && LastAct != LifeRules.ActRace && LastAct != LifeRules.ActWork;   // (he has it on him; at work and in a race he does not hear it)
        /// <summary>Where a call that nobody took is kept: the tape at home, or the phone's own number.</summary>
        public static string MachineName => PhoneLine.On ? "VOICE MAIL" : "ANSWERING MACHINE";

        /// <summary>The phone is ringing now (the menu shows it once; what is not picked up is on the machine).</summary>
        public static PhoneMessage Ringing;

        /// <summary>"1 NEW MESSAGE ON THE MACHINE", for the next toast (read once).</summary>
        public static string lastNews;

        static void Call(LifeState s, ShopCase c, string kind)
        {
            var b = Book(s);
            b.messages.RemoveAll(m => m == null || (m.carId == c.carId && !m.heard) || (m.heard && b.messages.Count > 12));
            var msg = new PhoneMessage { place = c.place, carId = c.carId, kind = kind, ord = Duty.NowOrd(s) };
            b.messages.Add(msg);
            string where = PhoneLine.On ? " ON YOUR VOICE MAIL" : " ON THE ANSWERING MACHINE";
            if (WasHome) Ringing = msg;
            else lastNews = Unheard(s) == 1 ? "A NEW MESSAGE" + where : Unheard(s) + " NEW MESSAGES" + where;
        }

        public static List<PhoneMessage> UnheardOf(LifeState s)
        {
            var l = new List<PhoneMessage>();
            if (s != null && s.phone != null && s.phone.messages != null)
                foreach (var m in s.phone.messages) if (m != null && !m.heard) l.Add(m);
            return l;
        }

        public static int Unheard(LifeState s) => UnheardOf(s).Count;

        /// <summary>The player has it: nothing about this car is waiting on the machine.</summary>
        public static void Heard(LifeState s, ShopCase c)
        {
            if (s == null || c == null || s.phone == null || s.phone.messages == null) return;
            foreach (var m in s.phone.messages) if (m != null && m.carId == c.carId) m.heard = true;
            if (Ringing != null && Ringing.carId == c.carId) Ringing = null;
        }

        /// <summary>
        /// Every block the clock moves (the end of LifeRules.TickPendingParts): cars that turned up, looks that are done, work
        /// that is finished, and the calls about them.
        /// </summary>
        public static void Tick(LifeState s)
        {
            if (s == null) return;
            // Off: nothing new begins, but what was ordered is finished and its bill is still owed.
            if (On && s.cars != null)
                foreach (var car in s.cars)
                {
                    if (car == null || CaseOf(s, car) != null || !Talks(CarWhere.StandPlace(s, car))) continue;
                    if (CarWhere.WaitingAt(s, car)) Arrived(s, car);
                    else OnTheLift(s, car, CarWhere.StandPlace(s, car));   // life148: in the booth since a build whose paint shop had no phone: it is READY when it is done, not a car nobody has asked for anything
                }
            if (s.phone == null || s.phone.cases == null) return;
            int now = Duty.NowOrd(s);
            foreach (var c in new List<ShopCase>(s.phone.cases))
            {
                if (c == null) { s.phone.cases.Remove(c); continue; }
                var car = s.FindCar(c.carId);
                var p = Places.ById(c.place);
                if (car == null || p == null) { Settle(s, c); Close(s, c); continue; }   // sold, scrapped: the bill stands
                var at = CarWhere.StandPlace(s, car);
                bool job = CarWhere.AwayJob(s, car) != null;
                if (c.state == Expected)
                {
                    if (at != null && at.id == c.place && !job) Arrived(s, car);
                    else if (job || now - c.since > ExpectDays * LifeRules.SlotCount) Close(s, c);
                    continue;
                }
                if (at == null || at.id != c.place) { Settle(s, c); Close(s, c); continue; }   // it is not there any more
                switch (c.state)
                {
                    case Here:
                        if (job) { To(s, c, Working); break; }                                // booked in at the counter
                        if (On && !c.nudged && now - c.since >= NudgeBlocks && Answers(p, s.slotIndex)) { c.nudged = true; Call(s, c, MsgOrders); }
                        break;
                    case Looking:
                        if (job) { To(s, c, Working); break; }
                        if (now < c.due) break;
                        Look(s, c);
                        if (c.blank)
                        {
                            var pick = Decide(s, c);
                            if (pick.Count > 0 && Order(s, c, pick) == null) { Call(s, c, MsgBlank); break; }
                        }
                        Call(s, c, MsgEstimate);
                        break;
                    case Estimate:
                        if (job) { To(s, c, Working); Heard(s, c); }
                        break;
                    case Working:
                        if (job) break;
                        if (c.thorough)
                        {
                            // [TRACK]: they went over all of it while it was up.
                            c.thorough = false;
                            if (Inspection.ProLook(s, car, Who(p), "", true).Count > 0)
                            {
                                NameTheWork(s, c);
                                if (c.jobs.Count > 0) { c.priced = false; To(s, c, Estimate); Call(s, c, MsgMore); break; }
                            }
                        }
                        // life148: the truck takes it on to the paint shop, and they call about it
                        if (!string.IsNullOrEmpty(c.sendOn) && BodyShop.On)
                        {
                            string to = c.sendOn;
                            c.sendOn = "";
                            if (BodyShop.SendOn(s, car, to) == null) break;
                        }
                        To(s, c, Ready);
                        Call(s, c, MsgReady);
                        break;
                }
            }
        }

        // =================== what a card says ===================

        /// <summary>What is going on with a car that stands at a shop with no work under way (CarWhere.ReadyLabel), or null.</summary>
        public static string WaitLabel(LifeState s, OwnedCar car)
        {
            var c = On ? CaseOf(s, car) : null;
            if (c == null) return null;
            switch (c.state)
            {
                case Here: return "NO ORDERS YET";
                case Looking: return "BEING LOOKED AT";
                case Estimate: return "ESTIMATE READY, CALL THEM";
                default: return BillOf(c) > 0 ? "READY FOR PICKUP, " + MenuKit.Money(BillOf(c)) : null;
            }
        }

        /// <summary>The state of a place's business with the player, in a few capitals, most pressing first; and how pressing
        /// (0 nothing). The contact list is ordered by it.</summary>
        public static int CardState(LifeState s, Place p, out string line, out OwnedCar about)
        {
            line = null;
            about = null;
            int best = 0;
            if (s == null || p == null || s.cars == null || CarWhere.VenueOfKind(p.kind) <= CarWhere.VenueDiy) return 0;
            foreach (var car in s.cars)
            {
                if (car == null) continue;
                int rank = CarState(s, car, p, out string l);
                if (rank > best) { best = rank; line = l; about = car; }
            }
            return best;
        }

        /// <summary>The same for one car at one place.</summary>
        public static int CarState(LifeState s, OwnedCar car, Place p, out string line)
        {
            line = null;
            var c = CaseOf(s, car);
            if (c != null && c.place != p.id) c = null;
            string name = LifeRules.ShortName(car);
            bool here = CarWhere.StandPlace(s, car) == p || (CarWhere.StandPlace(s, car) == null && CarWhere.AwayJob(s, car) != null && CarWhere.CarAt(s, car, p));
            if (c != null && c.state == Expected) { line = "EXPECTING YOUR " + name; return 20; }
            if (!here) return 0;
            var job = CarWhere.AwayJob(s, car);
            int bill = BillOf(c);
            if (c != null && c.state == Estimate) { line = "ESTIMATE READY: " + name; return 90; }
            if (job != null) { line = name + ": " + CarWhere.ReadyLabel(s, car); return 40; }
            if (c != null && c.state == Looking) { line = "LOOKING AT YOUR " + name; return 50; }
            if (c == null && !Talks(p)) { line = "YOUR " + name + " IS HERE"; return 60; }
            if (c != null && c.state == Ready) { line = name + " IS READY" + (bill > 0 ? ": " + MenuKit.Money(bill) : ""); return 70; }
            line = "YOUR " + name + " IS HERE, NO ORDERS YET";
            return 80;
        }
    }
}
