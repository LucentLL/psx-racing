using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE OTHER PEOPLE ON THE PHONE (owner, 2026-12-24: "Most of the dialogue options are not useful"), as nodes like the shops':
    /// Tony, the seller of a car in the paper, the buyer of yours, the name above you on the list, the clubs, the insurer, the
    /// yard, the paint shop. RULE: an answer is here only if it changes something in the game or tells the player something he
    /// can act on. Nothing is bought or paid over the phone but the entry to an event; the rest is paid at a counter, or a
    /// buyer pays at the door. The effects are the game's own functions; what somebody already said yes to is a fact in the
    /// phone book (ShopTalk.Note), so nobody can be asked the same favor twice.
    /// </summary>
    public static partial class PhoneTalk
    {
        // ---------------- the numbers ----------------
        /// <summary>[PIZZA] with Tony: this many deliveries in a row on time and intact.</summary>
        public const int BossRun = 8;
        /// <summary>[REGULAR] with Tony: this many shifts worked and none missed.</summary>
        public const int BossShifts = 6;
        /// <summary>Days Tony wants to stay mad before he talks about the Saturday nobody wants.</summary>
        public const int SulkDays = 2;
        /// <summary>What cash in hand takes off a private seller's price over the phone, and how many in ten will not move.</summary>
        public const float SellerCashOff = 0.08f;
        public const int SellerFirmInTen = 3;
        /// <summary>A seller keeps the car this many days past the end of the ad.</summary>
        public const int SellerHoldDays = 2;
        /// <summary>What talk adds to a buyer's offer (never past what the player asks).</summary>
        public const float BuyerMore = 0.05f, BuyerMech = 0.08f, BuyerStreet = 0.06f;
        /// <summary>A club lets one thing slide, and passes one word on, this often (days).</summary>
        public const int ClubSkipDays = 14, ClubWordDays = 7;
        /// <summary>The yard pulls one as a favor this often (days).</summary>
        public const int YardPullDays = 7;

        public const string BossId = "tonys", RivalId = "rival", SellerId = "seller", BuyerId = "buyer";

        static Place Person(string id) => Places.ById(id);

        /// <summary>Who runs on nodes besides the shops.</summary>
        static bool HasMore(PlaceKind k) =>
            k == PlaceKind.Boss || k == PlaceKind.Rival || k == PlaceKind.Seller || k == PlaceKind.Buyer || k == PlaceKind.Paper ||
            k == PlaceKind.Club || k == PlaceKind.Insurer || k == PlaceKind.Junkyard || k == PlaceKind.Paint || k == PlaceKind.Dyno || k == PlaceKind.Clothes || k == PlaceKind.Wheels;

        /// <summary>Where a call to one of them begins, or null for a shop.</summary>
        static string MoreStart(Talk t)
        {
            var s = t.s;
            switch (t.place.kind)
            {
                case PlaceKind.Boss:
                    return !WorkSchedule.Employed(s) ? "boss.nojob" : !s.laidOff ? "boss.hello" : s.callBackOffered ? "boss.opening" : "boss.laidoff";
                case PlaceKind.Rival: return Blacklist.Opponent(s) != null ? "rival.live" : "rival.hello";
                case PlaceKind.Seller: return "seller.hello";
                case PlaceKind.Buyer:
                    t.offer = BestOffer(s);
                    t.car = t.offer != null ? s.FindCar(t.offer.carId) : null;
                    return t.car != null ? "buyer.hello" : "buyer.gone";
                case PlaceKind.Paper: return "paper.hello";
                case PlaceKind.Club: return "club.hello";
                case PlaceKind.Insurer: return "ins.hello";
                case PlaceKind.Dyno: return DynoStart(t);
                case PlaceKind.Clothes: return "clothes.hello";
                case PlaceKind.Wheels: return "wheels.hello";
                case PlaceKind.Junkyard: return "yard.hello";
                case PlaceKind.Paint:
                    // life148: a car of his that is there, or that they expect, is talked about the way every shop talks (BodyShop)
                    if (ShopTalk.IsBody(t.place) && ShopTalk.On)
                    {
                        if (t.car != null && ShopTalk.CarState(s, t.car, t.place, out _) > 0) return null;
                        if (ShopTalk.CardState(s, t.place, out _, out var there) > 0) { t.car = there; return null; }
                    }
                    t.car = CarWhere.FirstAt(s, t.place) ?? s.ActiveCar;
                    return "paint.hello";
            }
            return null;
        }

        /// <summary>The best live offer on a car of the player's, or null.</summary>
        public static CarAd BestOffer(LifeState s)
        {
            CarAd best = null;
            if (s != null && s.carAds != null)
                foreach (var a in s.carAds) if (a != null && a.offerAmount > 0 && s.FindCar(a.carId) != null && (best == null || a.offerAmount > best.offerAmount)) best = a;
            return best;
        }

        /// <summary>The name this number belongs to today: whoever is in a series with the player, or the one above him.</summary>
        public static BlacklistRival TheRival(LifeState s) => s == null || !s.blInvited ? null : Blacklist.Opponent(s) ?? Blacklist.Above(s);

        // ---------------- small questions ----------------

        static string Say(Talk t, string line, string node) { t.say = line; return node; }
        /// <summary>"a Skyline", "an Integra", "an RX-7", "a 240SX".</summary>
        public static string An(string name)
        {
            if (string.IsNullOrEmpty(name)) return "a car";
            string w = name.Split(' ', '-')[0];
            bool spelled = w == w.ToUpperInvariant() && char.IsLetter(w[0]) && (w.Length <= 3 || w.IndexOfAny("0123456789".ToCharArray()) >= 0);
            bool an = spelled ? "AEFHILMNORSX".IndexOf(w[0]) >= 0 : "AEIO".IndexOf(char.ToUpperInvariant(w[0])) >= 0 && !w.StartsWith("Eu", StringComparison.Ordinal) || w[0] == '8';
            return (an ? "an " : "a ") + name;
        }

        static bool Noted(Talk t, string key) => ShopTalk.FactDay(t.s, key) > 0;
        static bool NotedWithin(Talk t, string key, int days) { int d = ShopTalk.FactDay(t.s, key); return d > 0 && t.s.day - d < days; }
        static int GoodRun(LifeState s) => Relations.On && s.relations != null ? s.relations.goodRun : 0;
        static bool BossPizza(LifeState s) => GoodRun(s) >= BossRun;
        static bool BossSteady(LifeState s)
        {
            if (WorkSchedule.MissesInWindow(s, s.day) > 0) return false;
            int n = 0;
            if (s.dutyLog != null) foreach (var r in s.dutyLog) if (r != null && r.kind == Duty.KindShift) { if (r.IsMiss) return false; if (r.outcome == Duty.Done) n++; }
            return n >= BossShifts;
        }

        /// <summary>The shift that would be given off: the next one that has not begun.</summary>
        static bool OffShift(LifeState s, out int day, out int slot) =>
            WorkSchedule.NextShift(s, out day, out slot) && Duty.Ord(day, slot) > Duty.NowOrd(s);

        static string GiveOff(Talk t, string line)
        {
            if (!OffShift(t.s, out int day, out int slot)) return Say(t, "boss.off.none", "boss.hello");
            t.day = Duty.Ord(day, slot);
            if (day == t.s.extraShiftDay) t.s.extraShiftDay = 0;
            else Duty.Excuse(t.s, new Duty.Obligation { kind = Duty.KindShift, day = day, slot = slot, span = WorkSchedule.SpanFrom(slot), club = "" });
            return Say(t, t.machine ? "shop.tape" : line, "boss.bye");
        }

        static int NextSaturday(LifeState s) { int d = s.day + 1; while (LifeRules.WeekCol(d) != WorkSchedule.Sat) d++; return d; }

        static ClubDef AskableClub(LifeState s) { foreach (var c in Clubs.All) if (Clubs.CanBeAskedIn(s, c)) return c; return null; }

        static bool Knowing(Talk t) => ShopTalk.Knows(t.s);

        /// <summary>A fault nobody has named on the car in the ad that somebody who knows cars could ask about, or null.</summary>
        static CarFault Unsaid(Talk t)
        {
            if (t.visit == null || t.visit.car == null) return null;
            foreach (var f in t.visit.car.faults)
                if (f != null && !FaultView.Known(f) && !(t.visit.felt != null && t.visit.felt.Contains(f.id)) && !string.IsNullOrEmpty(FaultSymptoms.StarterSymptom(f.id))) return f;
            return null;
        }

        /// <summary>The same seller is the same person on every call.</summary>
        static int SellerDie(Talk t, int sides)
        {
            int h = 17;
            foreach (char c in t.visit != null ? t.visit.key : "") unchecked { h = h * 31 + c; }
            return (h & 0x7fffffff) % sides;
        }

        static void OpenAd(Talk t, CarListing ad)
        {
            t.ad = ad;
            t.visit = Viewings.Open(t.s, ad, "paper");
            t.told = false;
            t.place = Person(SellerId);
            t.machine = false;
        }

        static int CashOffer(Talk t) => t.visit == null ? 0 : Mathf.Max(200, Mathf.RoundToInt(t.visit.offerPrice * (1f - SellerCashOff) / 10f) * 10);

        static string OfferKey(Talk t, string what) => what + ":" + (t.offer != null ? t.offer.carId + "@" + t.offer.offerDay : "");

        /// <summary>He comes up by this share, or he does not: never past what the player asks.</summary>
        static string BuyerUp(Talk t, string what, float share, string line)
        {
            ShopTalk.Note(t.s, OfferKey(t, what));
            int ask = Mathf.Max(t.offer.askPrice, t.offer.offerAmount), to = Mathf.Min(ask, Mathf.RoundToInt(t.offer.offerAmount * (1f + share) / 10f) * 10);
            if (to <= t.offer.offerAmount) return Say(t, "buyer.firm", "buyer.hello");
            t.offer.offerAmount = to;
            return Say(t, line, "buyer.hello");
        }

        static bool KnownTrouble(OwnedCar car)
        {
            if (car == null || car.engineBlown || CrashFates.Undrivable(car)) return true;
            foreach (var f in car.faults) if (f != null && !f.hidden) return true;
            return false;
        }

        /// <summary>The club's next meet or race that is owed and has not begun, inside two weeks.</summary>
        static bool NextClubDuty(Talk t, out Duty.Obligation duty)
        {
            for (int d = t.s.day; d < t.s.day + 14; d++)
                foreach (var o in Duty.StartingOn(t.s, d))
                    if (o.club == t.place.club.id && o.kind != Duty.KindShift && Duty.Ord(o.day, o.slot) > Duty.NowOrd(t.s) && Duty.RecordFor(t.s, o) == null) { duty = o; return true; }
            duty = default(Duty.Obligation);
            return false;
        }

        static string ClubInvite(Talk t, string line)
        {
            Clubs.Invite(t.s, t.place.club, "They have heard of you. They run " + t.place.club.rule.ToLowerInvariant() + " cars.");
            return Say(t, line, "club.hello");
        }

        static bool ClubMember(Talk t) => Clubs.IsMember(t.s, t.place.club);
        static bool ClubAsked(Talk t) { var st = Clubs.StandingOf(t.s, t.place.club); return st != null && st.invited && !st.member; }

        /// <summary>One car's premium if its cover or its deductible were another.</summary>
        static int PremiumIf(LifeState s, OwnedCar car, int cover, int ded)
        {
            int c0 = car.insCover, d0 = car.insDeductible;
            car.insCover = cover; car.insDeductible = ded;
            int p = Insurance.MonthlyPremium(s, car);
            car.insCover = c0; car.insDeductible = d0;
            return p;
        }

        static bool Full(Talk t) => t.car != null && Insurance.CoverOf(t.s, t.car) == Insurance.Full;

        static int PartPrice(LifeState s, YardPart part)
        {
            var car = s.ActiveCar;
            var q = Junkyard.GetQuote(s, car, car != null ? CarCatalog.Get(car) : null, part);
            return q.available ? q.price : Junkyard.RackKeepPrice(part);
        }

        /// <summary>The rack's tags the way somebody says them.</summary>
        static readonly Dictionary<string, string> PartSaid = new Dictionary<string, string>
        {
            { "PART-WORN PAIR", "part-worn pair of tires" }, { "MATCHED SET + TYRES", "matched set of wheels and tires" },
            { "EXHAUST, CAT BACK", "cat-back exhaust" }, { "BUMPER, UNCRACKED", "uncracked bumper" },
            { "PANEL SET, RESPRAYED", "repainted panel set" }, { "DONOR ENGINE, RUNNING", "running engine" },
            { "GEARBOX, LOW MILES", "low-mileage transmission" }, { "SHELL PANELS, WHOLE CAR", "full set of body panels" },
            { "RATTLE CAN + PRIMER", "spray can and primer" }, { "COIL + LEADS", "coil and plug wires" },
        };
        public static string PartName(YardPart part) =>
            part == null ? "part" : PartSaid.TryGetValue(part.label ?? "", out var said) ? said : Shown.Of(part.label).ToLowerInvariant().Replace(" + ", " and ");

        /// <summary>What is on the racks that goes on the car he drives, the most useful first.</summary>
        static List<YardPart> Fits(LifeState s)
        {
            var l = new List<YardPart>();
            var car = s.ActiveCar;
            var spec = car != null ? CarCatalog.Get(car) : null;
            if (spec == null || s.junkyard == null) return l;
            var worth = new Dictionary<YardPart, int>();
            foreach (var p in s.junkyard)
            {
                if (p == null) continue;
                var q = Junkyard.GetQuote(s, car, spec, p);
                if (!q.available) continue;
                l.Add(p);
                worth[p] = q.isUpgrade ? 60 + p.grade / 4 : q.add * 2;
            }
            l.Sort((a, b) => worth[b].CompareTo(worth[a]));
            return l;
        }

        static string HoldPart(Talk t, YardPart part)
        {
            t.part = part;
            string err = Junkyard.Hold(t.s, part);
            return Say(t, err != null ? "yard.gone" : "yard.hold.ok", "yard.hello");
        }

        /// <summary>"Blue Ridge Parkway", "Beech Gap, NC 215": a road the way somebody says it.</summary>
        public static string RoadName(int track)
        {
            string name = Blacklist.VenueName(track).Replace(" \u2014 ", ", ");
            bool back = track >= 0 && track < TrackCatalog.Count && TrackCatalog.At(track).Reversed;
            if (back && name.EndsWith(" II", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 3);
            var words = name.Split(' ');
            for (int i = 0; i < words.Length; i++)
            {
                string bare = words[i].Trim(',');
                if (bare == "NC" || bare == "US" || bare == "II" || bare == "III" || words[i].IndexOfAny("0123456789".ToCharArray()) >= 0) continue;
                words[i] = Title(words[i]);
            }
            return string.Join(" ", words) + (back ? ", the other way" : "");
        }

        /// <summary>The policy pays the truck, not the shop the car is standing at: a car leaves a shop with its bill paid, and
        /// the answer that sends it off says how much that is.</summary>
        static string ShopFirst(Talk t)
        {
            int bill = ShopTalk.BillOf(t.s, t.car);
            var at = CarWhere.StandPlace(t.s, t.car);
            return bill > 0 && at != null ? "YOU PAY " + at.name + " " + MenuKit.Money(bill) : null;
        }

        /// <summary>Sixty roads are too many to read down a phone line: four parts of the state, then the road, then which way.</summary>
        static readonly string[] RoadAreas = { "city", "mountains", "lake", "beach" };
        static string RoadArea(int track)
        {
            string n = Blacklist.VenueName(track);
            bool At(params string[] heads) { foreach (var h in heads) if (n.StartsWith(h, StringComparison.Ordinal)) return true; return false; }
            return At("LAKE LURE", "CHIMNEY ROCK") ? "lake" : At("EMERALD", "LANGSTON", "ATLANTIC") ? "beach" :
                   At("BLUE RIDGE", "BLOWING", "LITTLE SWITZ", "MOUNT ", "BEECH", "GILLESPIE", "NC 226") ? "mountains" : "city";
        }
        /// <summary>The roads of one part that may still be named, each once: the way everybody runs it, or the other way where that is what is left.</summary>
        static List<int> RoadsIn(LifeState s, string area)
        {
            var l = new List<int>();
            var all = Blacklist.RoadChoices(s);
            foreach (int i in all)
                if (RoadArea(i) == area && !(TrackCatalog.At(i).Reversed && all.Contains(Blacklist.TwinOf(i)))) l.Add(i);
            return l;
        }
        static string NameRoad(Talk t, int road) { Blacklist.PickRoad(t.s, road); return Say(t, "rival.road.ok", "rival.live"); }

        /// <summary>Why the sale cannot go through, as a sentence of the page's own.</summary>
        static string WhyNoSale(LifeState s, CarAd ad, string err)
        {
            if (s.cars.Count <= 1) return "it's the only car you have";
            int owed = ad != null ? CarMarket.LoanPayoff(s, ad.carId) - ad.offerAmount : 0;
            return owed > 0 ? "you owe the bank " + MenuKit.Money(owed) + " more than that" : err;
        }

        static PendingPart Booth(Talk t) => t.car == null || CarWhere.FirstAt(t.s, t.place) != t.car ? null : CarWhere.AwayJob(t.s, t.car);

        static string FullWeekday(int day) => Weekday[LifeRules.Dow(day)];
        /// <summary>"today", "tomorrow", "Thursday", "next Thursday".</summary>
        static string DaySay(LifeState s, int day)
        {
            int d = day - s.day;
            return d <= 0 ? "today" : d == 1 ? "tomorrow" : d < 7 ? FullWeekday(day) : d < 14 ? "next " + FullWeekday(day) : LifeRules.LogDate(day);
        }

        // =================== the words in braces ===================

        static string MoreWord(Talk t, string w)
        {
            string organizer = EventWord(t, w);
            if (organizer != null) return organizer;
            string hungry = OrderWord(t, w);
            if (hungry != null) return hungry;
            var s = t.s;
            var ch = s.blChallenge;
            var riv = TheRival(s);
            var club = t.place != null ? t.place.club : null;
            switch (w)
            {
                // ---- Tony ----
                case "run": return GoodRun(s).ToString();
                case "shift": return WorkSchedule.NextShift(s, out int sd, out int ss) ? WhenSay(s, Duty.Ord(sd, ss)) : "nothing";
                case "that": return WhenSay(s, t.day);
                case "extra": return s.extraShiftDay > 0 ? DaySay(s, s.extraShiftDay) : DaySay(s, WorkSchedule.ExtraDay(s));
                case "days": { int n = Mathf.Max(1, s.callBackDay - s.day); return n == 1 ? "a day" : n < 4 ? "a couple of days" : "about a week"; }
                case "askclub": { var c = AskableClub(s); return c != null ? Title(c.name).Replace("The ", "the ") : "car club"; }
                // ---- an ad ----
                case "ad": return t.ad != null ? CarWord(t.ad.displayName) : "car";
                case "price": return MenuKit.Money(t.ad != null ? t.ad.price : 0);
                case "miles": return t.ad != null ? Mathf.RoundToInt(t.ad.odoMiles).ToString("N0") : "0";
                case "until": return t.ad != null ? DaySay(s, t.ad.LastDay) : "";
                case "problem": return t.ad != null ? t.ad.problem.ToLowerInvariant() : "";
                case "sellersymptom": { var f = Unsaid(t); return f == null ? "runs fine" : FaultSymptoms.StarterSymptom(f.id); }
                case "cashoffer": return MenuKit.Money(CashOffer(t));
                case "offer": return MenuKit.Money(t.offer != null ? t.offer.offerAmount : t.visit != null ? t.visit.offerPrice : 0);
                case "ask": return MenuKit.Money(t.offer != null ? t.offer.askPrice : 0);
                case "ads": { int n = s.newspaper != null ? s.newspaper.Count : 0; return n == 1 ? "one car" : n + " cars"; }
                // ---- the name on the list ----
                case "rival": return riv != null ? Title(riv.alias) : "Nobody";
                case "list": return Blacklist.SiteName + ", " + Blacklist.SiteShort;
                case "rrank": return riv != null ? Blacklist.RankOf(s, riv.alias).ToString() : "1";
                case "myrank": return Blacklist.PlayerRank(s).ToString();
                case "rcar": return CarWord(Blacklist.CarName(riv));
                case "arcar": return An(CarWord(Blacklist.CarName(riv)));
                case "rhp": { var spec = Blacklist.ResolveCar(riv); return spec != null ? spec.hp.ToString() : "enough"; }
                case "roadpick": return RoadName(t.road);
                case "road": return ch != null && ch.trackIndex >= 0 ? RoadName(ch.trackIndex) : "wherever you say";
                case "deadline": return ch != null ? DaySay(s, ch.deadlineDay) : "";
                case "leg": return ch != null ? (ch.LegNumber == 1 ? "one" : ch.LegNumber == 2 ? "two" : "three") : "one";
                case "bet": return MenuKit.Money(ch != null && ch.bet > 0 ? ch.bet : Blacklist.SideBet(s));
                case "purse": return MenuKit.Money(Blacklist.Purse(Mathf.Max(1, Blacklist.StakeRank(s))));
                case "rematch": return DaySay(s, s.blRematchDay);
                // ---- a club ----
                case "meet": return club != null ? SayWhen(club.MeetWhen) : "";
                case "race": return club != null ? SayWhen(club.RaceWhen) : "";
                case "where": return Title(CarMeets.PlaceName).Replace("The ", "the ");
                case "rule": return club != null ? char.ToUpperInvariant(club.rule[0]) + club.rule.Substring(1).ToLowerInvariant() : "";
                case "rank": return club != null ? Clubs.PlayerRank(s, club).ToString() : "";
                case "clubroad":   // (said the same way as the list's roads)
                {
                    int d = s.day;
                    while (club != null && d < s.day + 8 && (!club.RaceOn(d) || Duty.Ord(d, club.raceSlot) <= Duty.NowOrd(s))) d++;
                    return club != null ? RoadName(Clubs.RaceVenue(s, club, d)) : "";
                }
                case "duty": return NextClubDuty(t, out var o) ? (o.kind == Duty.KindMeet ? "the meet" : "the race") + " " + WhenSay(s, Duty.Ord(o.day, o.slot)) : "it";
                case "event": return t.ev != null ? Title(t.ev.name).Replace("The ", "the ") : "";
                case "eventwhen": return t.ev != null ? DaySay(s, Events.RaceDay(t.ev, Events.OpenEdition(t.ev, Duty.NowOrd(s)), 0)) : "";
                case "eventno": return t.ev != null ? Events.SignUpRefusal(s, t.ev) ?? "" : "";
                case "eventrule": return t.ev != null ? Events.RuleWords(t.ev).ToLowerInvariant() : "";
                // ---- the dyno ----
                case "dynowhen": return DynoShop.Booked(s) ? WhenSay(s, Duty.Ord(DynoShop.Of(s).day, DynoShop.Of(s).slot)) : "";
                case "dynoprice": return MenuKit.Money(DynoShop.Price);
                // ---- the insurer ----
                case "mycars": { int n = s.cars.Count; return n == 1 ? "one car" : n + " cars"; }
                case "permonth": return MenuKit.Money(Insurance.MonthlyTotal(s));
                case "premium": return MenuKit.Money(Insurance.MonthlyPremium(s, t.car));
                case "ded": return MenuKit.Money(Insurance.DeductibleOf(t.car));
                case "nextded": return MenuKit.Money(Insurance.NextDeductible(t.car));
                case "points": { int n = Insurance.Points(s); return n == 1 ? "one point" : n + " points"; }
                case "clear": return LifeRules.DateLabel(Insurance.NextClearDay(s)).ToLowerInvariant();
                case "free": { int n = HomeCalls.RoadsideLeft(s); return n == 1 ? "one free truck" : n + " free trucks"; }
                // ---- the yard and the booth ----
                case "parts": return (s.junkyard != null ? s.junkyard.Count : 0).ToString();
                case "mycar": return CarWord(s.ActiveCar);
                case "part": return PartName(t.part ?? Junkyard.Held(s));
                case "partprice": { var p = t.part ?? Junkyard.Held(s); return p != null ? MenuKit.Money(PartPrice(s, p)) : ""; }
                case "partgrade": { var p = t.part ?? Junkyard.Held(s); return p != null ? Junkyard.GradeWord(p.grade).ToLowerInvariant() : ""; }
                case "helduntil": { var p = Junkyard.Held(s); return p != null ? DaySay(s, p.heldUntil) : ""; }
                case "paint": return MenuKit.Money(BodyShop.PaintPrice(s, t.car ?? s.ActiveCar));   // (what the page takes, a club's perk in it)
                case "color": return ColorName(t);
            }
            return null;
        }

        /// <summary>What the panel beside the talk says about somebody who is not a shop: the numbers one calls about.</summary>
        public static bool Facts(LifeState s, Place p, Talk t, out string title, List<string[]> rows)
        {
            title = null;
            if (p == null) return false;
            void R(string a, string b) => rows.Add(new[] { a, b });
            if (t != null && t.order != null) { title = "THE ORDER"; OrderFacts(t, rows); return true; }
            switch (p.kind)
            {
                case PlaceKind.Event:
                    if (t == null || t.ev == null) return false;
                    title = "THE EVENT";
                    EventFacts(t, rows);
                    return true;
                case PlaceKind.Boss:
                    title = "YOU AND THE SHOP";
                    R("ON TIME, IN A ROW", GoodRun(s).ToString());
                    R("SHIFTS MISSED", WorkSchedule.MissesInWindow(s, s.day) + " OF " + WorkSchedule.LayoffMisses);
                    R("SHIFTS TAKEN OFF", WorkSchedule.DaysOff(s).ToString());
                    if (WorkSchedule.OnRoster(s) && WorkSchedule.NextShift(s, out int d, out int sl)) R("NEXT SHIFT", LifeRules.WeekDayNames[LifeRules.WeekCol(d)] + " " + LifeRules.SlotNames[sl]);
                    if (s.extraShiftDay >= s.day) R("EXTRA SHIFT", LifeRules.WeekDayNames[LifeRules.WeekCol(s.extraShiftDay)]);
                    return true;
                case PlaceKind.Rival:
                {
                    var r = TheRival(s);
                    if (r == null) return false;
                    title = "THE LIST";
                    R("THEIR SPOT", "#" + Blacklist.RankOf(s, r.alias));
                    R("YOUR SPOT", "#" + Blacklist.PlayerRank(s));
                    var ch = s.blChallenge;
                    if (Blacklist.Opponent(s) != null)
                    {
                        R("RACES", ch.youLegs + "-" + ch.themLegs);
                        R("RUN IT BY", LifeRules.WeekDayNames[LifeRules.WeekCol(ch.deadlineDay)] + " " + LifeRules.LogDate(ch.deadlineDay));
                        if (ch.bet > 0) R("SIDE BET", MenuKit.Money(ch.bet));
                    }
                    R("WINNER GETS", MenuKit.Money(Blacklist.Purse(Mathf.Max(1, Blacklist.StakeRank(s) > 0 ? Blacklist.StakeRank(s) : Blacklist.RankOf(s, r.alias)))));
                    R("EVERYBODY'S SPOT", "ON " + KolNet.Name);
                    return true;
                }
                case PlaceKind.Seller:
                    if (t == null || t.ad == null) return false;
                    title = "THE AD";
                    R("ASKING", MenuKit.Money(t.ad.price));
                    if (t.visit != null && t.visit.offerPrice < t.ad.price) R("WILL TAKE", MenuKit.Money(t.visit.offerPrice));
                    R("MILES", Mathf.RoundToInt(t.ad.odoMiles).ToString("N0"));
                    R("CONDITION", t.ad.cond + "%");
                    R(t.ad.heldUntil >= s.day ? "HELD UNTIL" : "GONE AFTER", LifeRules.WeekDayNames[LifeRules.WeekCol(t.ad.LastDay)] + " " + LifeRules.LogDate(t.ad.LastDay));
                    return true;
                case PlaceKind.Buyer:
                    if (t == null || t.offer == null) return false;
                    title = "YOUR AD";
                    R("YOU ASK", MenuKit.Money(t.offer.askPrice));
                    R("THE OFFER", MenuKit.Money(t.offer.offerAmount));
                    if (t.car != null && Insurance.HasLoan(s, t.car)) R("STILL OWED ON IT", MenuKit.Money(CarMarket.LoanPayoff(s, t.car.id)));
                    R("DAYS LISTED", t.offer.daysListed.ToString());
                    return true;
                case PlaceKind.Insurer:
                    title = "YOUR POLICY";
                    R("CARS", s.cars.Count.ToString());
                    R("EVERY MONTH", MenuKit.Money(Insurance.MonthlyTotal(s)));
                    R("POINTS", Insurance.Points(s).ToString());
                    R("FREE TRUCKS LEFT", s.cars.Exists(c => c != null && Insurance.CoverOf(s, c) == Insurance.Full) ? HomeCalls.RoadsideLeft(s).ToString() : "NONE");
                    return true;
                case PlaceKind.Club:
                    title = "THE CLUB";
                    R("THEY TAKE", p.club.rule);
                    R("MEETS", p.club.MeetWhen);
                    R("RACES", p.club.RaceWhen);
                    if (Clubs.IsMember(s, p.club)) { R("YOUR SPOT", "#" + Clubs.PlayerRank(s, p.club)); R("STRIKES", Clubs.MissesInWindow(s, p.club, s.day) + " OF " + Clubs.MissesToDrop); }
                    return true;
            }
            return false;
        }

        // =================== the nodes ===================

        /// <summary>[PIZZA] the car is in the booth and nothing of the body work is left: dry by the next block. (life148: also said while the shop has it as a case.)</summary>
        static bool CanPaintSoon(Talk t) { var j = Booth(t); return j != null && BodyShop.MetalDay(t.s, t.car) <= t.s.day && Duty.Ord(j.readyDay, j.readySlot) > Duty.NowOrd(t.s) + 1 && ShopTalk.Pizza(t.s, t.place) && !NotedWithin(t, "paintsoon", 7); }
        static TalkAnswer PaintSoon => new TalkAnswer
        {
            key = "paint.soon", tag = Pizza, live = true, when = CanPaintSoon,
            go = t => { int o = Duty.NowOrd(t.s) + 1; var j = Booth(t); j.readyDay = o / LifeRules.SlotCount; j.readySlot = o % LifeRules.SlotCount; ShopTalk.Note(t.s, "paintsoon"); return Say(t, "paint.soon.ok", t.node); }
        };

        static void BuildMore(Action<TalkNode> N)
        {
            var never = new TalkAnswer { key = "never", go = t => null, spare = 1 };
            var thanks = new TalkAnswer { key = "thanks", go = t => null };

            // ------------------------------------------------ TONY
            string ShiftUnder(Talk t) => OffShift(t.s, out int d, out int sl) ? WhenSay(t.s, Duty.Ord(d, sl)).ToUpperInvariant() : null;
            N(new TalkNode
            {
                id = "boss.hello",
                line = t => CrashFates.WorkRefusal(t.s) != null ? "boss.hurt" : WorkSchedule.MissesInWindow(t.s, t.s.day) > 0 ? "boss.hello.cold" : BossPizza(t.s) ? "boss.hello.friend" : "boss.hello",
                note = t => t.machine ? "note.tape" : WorkSchedule.ExtraAhead(t.s) ? "note.boss.extra" : WorkSchedule.NextShift(t.s, out _, out _) ? "note.boss.shift" : null,
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "boss.off", when = t => OffShift(t.s, out _, out _) && !NotedWithin(t, "boss.offno", 1), under = ShiftUnder,
                        go = t => { if (WorkSchedule.DaysOff(t.s) == 0) return GiveOff(t, "boss.off.ok"); ShopTalk.Note(t.s, "boss.offno"); return t.machine ? Say(t, "boss.tape.no", "boss.bye") : "boss.offno"; },
                    },
                    new TalkAnswer
                    {
                        key = "boss.extra", live = true, when = t => WorkSchedule.ExtraDay(t.s) > 0 && CrashFates.WorkRefusal(t.s) == null && !NotedWithin(t, "boss.extrano", 1),
                        under = t => WhenSay(t.s, Duty.Ord(WorkSchedule.ExtraDay(t.s), LifeRules.AfternoonSlot)).ToUpperInvariant(),
                        go = t =>
                        {
                            if (WorkSchedule.MissesInWindow(t.s, t.s.day) > 0) { ShopTalk.Note(t.s, "boss.extrano"); return Say(t, "boss.extra.no", "boss.hello"); }
                            WorkSchedule.BookExtra(t.s, WorkSchedule.ExtraDay(t.s));
                            return Say(t, "boss.extra.ok", "boss.hello");
                        },
                    },
                    new TalkAnswer
                    {
                        key = "boss.clubs", tag = Pizza, live = true, when = t => BossPizza(t.s) && string.IsNullOrEmpty(t.s.nextMeetOrderClub) && AskableClub(t.s) != null,
                        go = t => { Clubs.QueueMeetOrder(t.s, AskableClub(t.s)); return Say(t, "boss.clubs.ok", "boss.bye"); },
                    },
                    never,
                },
            });
            N(new TalkNode
            {
                id = "boss.offno", line = t => WorkSchedule.DaysOff(t.s) >= 2 ? "boss.off.enough" : "boss.off.no",
                answers = new[]
                {
                    new TalkAnswer { key = "boss.off.pizza", tag = Pizza, live = true, when = t => WorkSchedule.DaysOff(t.s) < 2 && BossPizza(t.s), under = ShiftUnder, go = t => GiveOff(t, "boss.off.pizza.ok") },
                    new TalkAnswer { key = "boss.off.regular", tag = Regular, live = true, when = t => WorkSchedule.DaysOff(t.s) < 2 && BossSteady(t.s), under = ShiftUnder, go = t => GiveOff(t, "boss.off.regular.ok") },
                    new TalkAnswer { key = "boss.coming", go = t => null },
                },
            });
            N(new TalkNode { id = "boss.bye", line = t => "boss.bye", answers = new[] { thanks } });
            N(new TalkNode { id = "boss.nojob", line = t => "boss.nojob", answers = new[] { thanks } });
            N(new TalkNode
            {
                id = "boss.laidoff", line = t => "boss.laidoff",
                answers = new[]
                {
                    new TalkAnswer { key = "boss.when", live = true, go = t => Say(t, "boss.when", t.node) },
                    new TalkAnswer
                    {
                        key = "boss.back.pizza", tag = Pizza, live = true, when = t => BossPizza(t.s) && t.s.callBackDay > t.s.day + 1,
                        go = t => { t.s.callBackDay = t.s.day + 1; return Say(t, "boss.back.pizza.ok", "boss.bye"); },
                    },
                    new TalkAnswer
                    {
                        // the job back now, for the Saturday nobody wants: miss that and the first strike is already there
                        key = "boss.back.sat", live = true, when = t => t.s.day >= t.s.layoffDay + SulkDays, under = t => WhenSay(t.s, Duty.Ord(NextSaturday(t.s), LifeRules.AfternoonSlot)).ToUpperInvariant(),
                        go = t =>
                        {
                            t.s.callBackOffered = true;
                            WorkSchedule.AcceptCallBack(t.s);
                            WorkSchedule.BookExtra(t.s, NextSaturday(t.s));
                            return Say(t, "boss.back.sat.ok", "boss.bye");
                        },
                    },
                    never,
                },
            });
            N(new TalkNode
            {
                id = "boss.opening", line = t => "boss.opening", note = t => t.machine ? "note.tape" : null,
                answers = new[]
                {
                    new TalkAnswer { key = "boss.take", under = t => WorkSchedule.RosterShort(t.s.playerJob), go = t => { WorkSchedule.AcceptCallBack(t.s); return Say(t, t.machine ? "shop.tape" : "boss.take.ok", "boss.bye"); } },
                    new TalkAnswer { key = "boss.notyet", go = t => null },
                },
            });

            // ------------------------------------------------ THE PAPER, AND THE PEOPLE IN IT
            N(new TalkNode
            {
                id = "paper.hello", line = t => t.s.newspaper != null && t.s.newspaper.Count > 0 ? "paper.hello" : "paper.empty",
                note = t => t.s.newspaper != null && t.s.newspaper.Count > 0 ? "note.paper" : null,
                more = t =>
                {
                    var l = new List<TalkAnswer>();
                    if (t.s.newspaper != null)
                        foreach (var x in t.s.newspaper)
                        {
                            if (l.Count >= MaxAnswers - 1) break;
                            var ad = x;
                            l.Add(new TalkAnswer
                            {
                                key = "ad", words = _ => ad.displayName, under = _ => MenuKit.Money(ad.price) + (ad.heldUntil >= t.s.day ? "  ·  HELD FOR YOU" : ""),
                                go = tt => { OpenAd(tt, ad); return "seller.hello"; },
                            });
                        }
                    return l;
                },
                answers = new[] { new TalkAnswer { key = "paper.desk", go = t => { t.door = "market"; return t.node; } } },
            });
            N(new TalkNode
            {
                id = "seller.hello", line = t => t.ad.heldUntil >= t.s.day ? "seller.held" : "seller.hello",
                note = t => t.note ?? "note.seller",
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "seller.wrong", spare = 2, when = t => !Noted(t, "truth:" + t.visit.key),
                        go = t =>
                        {
                            ShopTalk.Note(t.s, "truth:" + t.visit.key);
                            bool honest = SellerDie(t, 2) == 0;
                            var f = Unsaid(t);
                            t.told = f != null && honest && string.IsNullOrEmpty(t.ad.problem);
                            if (f != null && !honest && Knowing(t)) t.note = "note.seller.pause";
                            return Say(t, !string.IsNullOrEmpty(t.ad.problem) ? "seller.wrong.ad" : f == null ? "seller.wrong.none" : honest ? "seller.wrong.honest" : "seller.wrong.lie", t.node);
                        },
                    },
                    new TalkAnswer
                    {
                        // He asks what a car like that does by now. True: the seller owns up, and the price follows it (Viewings).
                        key = "seller.mech", tag = Mechanic, words = t => Fill(t, PhoneTexts.Get(t.place, t.told ? "ask.seller.mech.known" : "ask.seller.mech", 0)), when = t => Knowing(t) && Unsaid(t) != null && !Noted(t, "mech:" + t.visit.key),
                        go = t =>
                        {
                            ShopTalk.Note(t.s, "mech:" + t.visit.key);
                            t.note = null;
                            var f = Unsaid(t);
                            int was = Viewings.Reprice(t.visit);
                            if (t.visit.felt == null) t.visit.felt = new List<string>();
                            t.visit.felt.Add(f.id);
                            Viewings.ComeDown(t.visit, was);
                            return Say(t, "seller.mech.ok", t.node);
                        },
                    },
                    new TalkAnswer
                    {
                        key = "seller.cash", tag = Cash, when = t => !Noted(t, "cash:" + t.visit.key) && t.s.money >= CashOffer(t),
                        go = t =>
                        {
                            ShopTalk.Note(t.s, "cash:" + t.visit.key);
                            t.note = null;
                            if (SellerDie(t, 10) < SellerFirmInTen) return Say(t, "seller.cash.no", t.node);
                            t.visit.offerPrice = CashOffer(t);
                            return Say(t, "seller.cash.ok", t.node);
                        },
                    },
                    new TalkAnswer
                    {
                        key = "seller.hold", when = t => t.ad.heldUntil < t.s.day, under = t => DaySay(t.s, t.ad.expiresDay + SellerHoldDays).ToUpperInvariant(),
                        go = t => { t.ad.heldUntil = t.ad.expiresDay + SellerHoldDays; return Say(t, "seller.hold.ok", t.node); },
                    },
                    new TalkAnswer { key = "seller.come", under = t => "TAKES ONE BLOCK", go = t => { t.door = "seller"; return t.node; } },
                    new TalkAnswer { key = "seller.no", spare = 1, go = t => null },
                },
            });

            // ------------------------------------------------ SOMEBODY WANTS YOUR CAR
            N(new TalkNode
            {
                id = "buyer.hello", line = t => "buyer.hello", note = t => t.offer != null && t.offer.offerAmount < t.offer.askPrice ? "note.buyer" : null,
                answers = new[]
                {
                    new TalkAnswer { key = "buyer.yes", go = t => "buyer.sure", under = t => t.offer != null ? MenuKit.Money(t.offer.offerAmount) : null },
                    new TalkAnswer { key = "buyer.more", when = t => t.offer != null && t.offer.offerAmount < t.offer.askPrice && !Noted(t, OfferKey(t, "more")), go = t => BuyerUp(t, "more", (t.offer.carId.Length + t.offer.offerAmount) % 5 < 2 ? 0f : BuyerMore, "buyer.more.ok") },
                    new TalkAnswer { key = "buyer.mech", tag = Mechanic, when = t => t.offer != null && t.offer.offerAmount < t.offer.askPrice && Knowing(t) && !KnownTrouble(t.car) && !Noted(t, OfferKey(t, "mech")), go = t => BuyerUp(t, "mech", BuyerMech, "buyer.mech.ok") },
                    new TalkAnswer { key = "buyer.street", tag = Street, when = t => t.offer != null && t.offer.offerAmount < t.offer.askPrice && ShopTalk.Street(t.s) && !Noted(t, OfferKey(t, "street")), go = t => BuyerUp(t, "street", BuyerStreet, "buyer.street.ok") },
                    new TalkAnswer { key = "buyer.no", go = t => { t.offer.offerAmount = 0; t.offer = null; t.car = null; return "buyer.bye"; } },
                    new TalkAnswer { key = "think", go = t => null },
                },
            });
            N(new TalkNode
            {
                id = "buyer.sure", line = t => "buyer.sure",
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "buyer.sell", under = t => t.offer != null ? MenuKit.Money(t.offer.offerAmount) : null,
                        go = t =>
                        {
                            string err = CarMarket.AcceptOffer(t.s, t.offer);
                            if (err != null) { t.why = WhyNoSale(t.s, t.offer, err); return "buyer.cant"; }
                            t.offer = null; t.car = null;
                            return Say(t, "buyer.sold", "buyer.bye");
                        },
                    },
                    new TalkAnswer { key = "buyer.wait", go = t => "buyer.hello" },
                },
            });
            N(new TalkNode { id = "buyer.cant", line = t => "buyer.cant", note = t => "note.why", answers = new[] { new TalkAnswer { key = "think", go = t => null } } });
            N(new TalkNode { id = "buyer.bye", line = t => "buyer.bye", answers = new[] { thanks } });
            N(new TalkNode { id = "buyer.gone", line = t => "buyer.gone", answers = new[] { thanks } });

            // ------------------------------------------------ THE NAME ABOVE YOU
            string Bet(Talk t) => t.s.blChallenge != null && t.s.blChallenge.bet > 0 ? "AND THE " + MenuKit.Money(t.s.blChallenge.bet) + " BET" : null;
            var rcar = new TalkAnswer { key = "rival.car", spare = 1, when = t => !Noted(t, "rcar:" + TheRival(t.s)?.alias), go = t => { ShopTalk.Note(t.s, "rcar:" + TheRival(t.s).alias); return Say(t, "rival.car", t.node); } };
            N(new TalkNode
            {
                id = "rival.hello", line = t => TheRival(t.s) == null ? "rival.nobody" : Blacklist.ChallengeRefusal(t.s) != null ? "rival.cooling" : "rival.hello", note = t => TheRival(t.s) == null ? null : "note.rival",
                answers = new[]
                {
                    new TalkAnswer { key = "rival.call", when = t => Blacklist.CanChallengeUp(t.s), go = t => { Blacklist.ChallengeUp(t.s); return Say(t, "rival.called", "rival.live"); } },
                    new TalkAnswer
                    {
                        key = "rival.call.street", tag = Street, when = t => Blacklist.CanChallengeUp(t.s) && ShopTalk.Street(t.s),
                        go = t => { Blacklist.ChallengeUp(t.s); Blacklist.LetYouPick(t.s); ShopTalk.Note(t.s, "rpick:" + t.s.blChallenge.alias + t.s.blChallenge.openedDay); return Say(t, "rival.called.pick", "rival.live"); },
                    },
                    rcar, never,
                },
            });
            N(new TalkNode
            {
                id = "rival.live", line = t => Blacklist.AwaitingYourPick(t.s) ? (t.s.blChallenge.incoming && t.s.blChallenge.LegsRun == 0 ? "rival.incoming" : "rival.pick") : "rival.live",
                note = t => "note.rival.live",
                answers = new[]
                {
                    new TalkAnswer { key = "rival.where", when = t => Blacklist.AwaitingYourPick(t.s), go = t => "rival.roads" },
                    new TalkAnswer
                    {
                        // Once a series, on the word of somebody they have heard of.
                        key = "rival.mine", tag = Street,
                        when = t => !Blacklist.AwaitingYourPick(t.s) && !t.s.blChallenge.yourPick && !t.s.blChallenge.legInFlight && ShopTalk.Street(t.s) && !Noted(t, "rpick:" + t.s.blChallenge.alias + t.s.blChallenge.openedDay),
                        go = t => { ShopTalk.Note(t.s, "rpick:" + t.s.blChallenge.alias + t.s.blChallenge.openedDay); Blacklist.LetYouPick(t.s); return Say(t, "rival.mine.ok", "rival.roads"); },
                    },
                    new TalkAnswer
                    {
                        key = "rival.bet", tag = Cash, when = t => t.s.blChallenge.bet == 0 && t.s.blChallenge.LegsRun == 0 && t.s.money >= Blacklist.SideBet(t.s), under = t => "WINNER KEEPS IT",
                        go = t => { t.s.blChallenge.bet = Blacklist.SideBet(t.s); return Say(t, "rival.bet.ok", t.node); },
                    },
                    rcar,
                    new TalkAnswer { key = "rival.quit", under = Bet, go = t => "rival.sure" },
                    new TalkAnswer { key = "rival.there", go = t => null },
                },
            });
            N(new TalkNode
            {
                id = "rival.roads", line = t => "rival.roads",
                more = t =>
                {
                    var l = new List<TalkAnswer>();
                    foreach (var where in RoadAreas)
                    {
                        string area = where;
                        int n = RoadsIn(t.s, area).Count;
                        if (n > 0) l.Add(new TalkAnswer { key = "rival.area." + area, under = _ => n + (n == 1 ? " ROAD" : " ROADS"), go = tt => { tt.area = area; return "rival.area"; } });
                    }
                    return l;
                },
            });
            N(new TalkNode
            {
                id = "rival.area", line = t => "rival.which",
                more = t =>
                {
                    var l = new List<TalkAnswer>();
                    var roads = RoadsIn(t.s, t.area);
                    int fit = roads.Count > MaxAnswers - 1 ? MaxAnswers - 2 : MaxAnswers - 1, pages = Mathf.Max(1, (roads.Count + fit - 1) / fit), first = t.page % pages * fit;
                    for (int i = first; i < roads.Count && l.Count < fit; i++)
                    {
                        int road = roads[i];
                        l.Add(new TalkAnswer
                        {
                            key = "road", words = _ => RoadName(road),
                            go = tt =>
                            {
                                if (!Blacklist.RoadChoices(tt.s).Contains(Blacklist.TwinOf(road))) return NameRoad(tt, road);
                                tt.road = road;
                                return "rival.way";
                            },
                        });
                    }
                    if (pages > 1) l.Add(new TalkAnswer { key = "rival.roads.more", under = tt => (tt.page % pages + 1) + " OF " + pages, go = tt => { tt.page++; return tt.node; } });
                    l.Add(new TalkAnswer { key = "rival.roads.back", go = tt => "rival.roads" });
                    return l;
                },
            });
            N(new TalkNode
            {
                id = "rival.way", line = t => "rival.way",
                answers = new[]
                {
                    new TalkAnswer { key = "rival.way.on", go = t => NameRoad(t, t.road) },
                    new TalkAnswer { key = "rival.way.back", go = t => NameRoad(t, Blacklist.TwinOf(t.road)) },
                    new TalkAnswer { key = "rival.roads.back", go = t => "rival.roads" },
                },
            });
            N(new TalkNode
            {
                id = "rival.sure", line = t => "rival.sure",
                answers = new[]
                {
                    new TalkAnswer { key = "rival.out", under = Bet, go = t => { Blacklist.Decline(t.s); return Say(t, "rival.quit", "rival.bye"); } },
                    new TalkAnswer { key = "rival.stay", go = t => "rival.live" },
                },
            });
            N(new TalkNode { id = "rival.bye", line = t => "rival.quit", answers = new[] { new TalkAnswer { key = "rival.hang", go = t => null } } });

            // ------------------------------------------------ A CLUB
            N(new TalkNode
            {
                id = "club.hello", line = t => ClubMember(t) ? "club.member" : ClubAsked(t) ? "club.invited" : t.place.club.elite ? "club.elite" : "club.hello",
                note = t => ClubAsked(t) && Clubs.JoinRefusal(t.s, t.place.club) != null ? "note.club.nocar" : ClubMember(t) && NextClubDuty(t, out _) ? "note.club.next" : "club.when",
                answers = new[]
                {
                    new TalkAnswer { key = "club.yes", when = t => ClubAsked(t) && Clubs.JoinRefusal(t.s, t.place.club) == null, go = t => { Clubs.Join(t.s, t.place.club); return Say(t, "club.joined", t.node); } },
                    new TalkAnswer { key = "club.street", tag = Street, when = t => Clubs.CanBeAskedIn(t.s, t.place.club) && ShopTalk.Street(t.s), go = t => ClubInvite(t, "club.street.ok") },
                    new TalkAnswer { key = "club.track", tag = Track, when = t => Clubs.CanBeAskedIn(t.s, t.place.club) && ShopTalk.Track(t.s), go = t => ClubInvite(t, "club.track.ok") },
                    new TalkAnswer { key = "club.where", when = ClubMember, go = t => Say(t, "club.where", t.node) },
                    new TalkAnswer
                    {
                        key = "club.skip", when = t => ClubMember(t) && NextClubDuty(t, out _),
                        under = t => NextClubDuty(t, out var o) ? Duty.Word(o) + "  ·  " + LifeRules.WeekDayNames[LifeRules.WeekCol(o.day)] : null,
                        go = t =>
                        {
                            string key = "skip:" + t.place.club.id;
                            if (NotedWithin(t, key, ClubSkipDays)) return Say(t, "club.skip.no", t.node);
                            NextClubDuty(t, out var o);
                            t.day = Duty.Ord(o.day, o.slot);
                            Duty.Excuse(t.s, o);
                            ShopTalk.Note(t.s, key);
                            return Say(t, "club.skip.ok", t.node);
                        },
                    },
                    new TalkAnswer
                    {
                        key = "club.word", when = t => ClubMember(t) && Events.On && Events.NextUnheard(t.s, t.place.club) != null && !NotedWithin(t, "word:" + t.place.club.id, ClubWordDays),
                        go = t =>
                        {
                            ShopTalk.Note(t.s, "word:" + t.place.club.id);
                            t.ev = Events.NextUnheard(t.s, t.place.club);
                            Events.Hear(t.s, t.ev, "the phone");
                            return "club.event";
                        },
                    },
                    new TalkAnswer { key = "club.page", spare = 1, go = t => { t.door = "club"; return t.node; } },
                    never,
                },
            });
            N(new TalkNode
            {
                id = "club.event", line = t => "club.event",
                note = t => Events.SignUpRefusal(t.s, t.ev) != null ? EventNoNote(t) : Events.NoEligibleCarLine(t.s, t.ev) != null ? "note.event.nocar" : "note.event",
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "club.sign", when = t => Events.SignUpRefusal(t.s, t.ev) == null, under = t => "ENTRY " + MenuKit.Money(Events.FeeFor(t.s, t.ev)),
                        go = t => { Events.SignUp(t.s, t.ev, out _); return Say(t, "club.sign.ok", "club.hello"); },
                    },
                    new TalkAnswer { key = "club.event.later", go = t => null },
                },
            });

            // ------------------------------------------------ THE INSURER
            N(new TalkNode
            {
                id = "ins.hello", line = t => t.s.cars.Count == 0 ? "ins.nocar" : "ins.hello", note = t => t.s.cars.Exists(c => c != null && HomeCalls.RoadsideRefusal(t.s, c) == null) ? "note.ins.free" : null,
                more = t =>
                {
                    var l = new List<TalkAnswer>();
                    int fit = t.s.cars.Count > 4 ? 3 : 4, pages = Mathf.Max(1, (t.s.cars.Count + fit - 1) / fit), first = t.page % pages * fit;
                    for (int i = first; i < t.s.cars.Count && l.Count < fit; i++)
                    {
                        var car = t.s.cars[i];
                        l.Add(new TalkAnswer { key = "ins.about", words = tt => PhoneTexts.Get(tt.place, "ask.ins.about", 0).Replace("{car}", CarTold(tt.s.cars, car)), under = tt => Insurance.CoverOf(tt.s, car) == Insurance.Full ? "FULL COVERAGE" : "LIABILITY ONLY", go = tt => { tt.car = car; return "ins.car"; } });
                    }
                    if (pages > 1) l.Add(new TalkAnswer { key = "ins.more", go = tt => { tt.page++; return tt.node; } });
                    return l;
                },
                answers = new[]
                {
                    new TalkAnswer { key = "ins.record", go = t => Say(t, Insurance.Points(t.s) == 0 ? "ins.record.none" : "ins.record", t.node) },
                    never,
                },
            });
            N(new TalkNode
            {
                id = "ins.car", line = t => Full(t) ? "ins.car.full" : "ins.car.liab", note = t => Insurance.HasLoan(t.s, t.car) ? "note.ins.loan" : null,
                answers = new[]
                {
                    new TalkAnswer { key = "ins.truck", when = t => HomeCalls.RoadsideRefusal(t.s, t.car) == null && CarWhere.AwayJob(t.s, t.car) == null, under = t => "YOUR POLICY PAYS", go = t => "ins.where" },
                    new TalkAnswer
                    {
                        key = "ins.gas", when = t => HomeCalls.RoadsideRefusal(t.s, t.car) == null && !CarWhere.Away(t.s, t.car) && t.car.fuel < 50f, under = t => "YOUR POLICY PAYS",
                        go = t => Say(t, HomeCalls.BringFuelInsured(t.s, t.car) == null ? "ins.gas.ok" : "ins.cant", t.node),
                    },
                    new TalkAnswer
                    {
                        key = "ins.full", when = t => !Full(t), under = t => MenuKit.Money(PremiumIf(t.s, t.car, Insurance.Full, Insurance.DeductibleOf(t.car))) + " A MONTH",
                        go = t => { Insurance.SetCover(t.s, t.car, Insurance.Full); return Say(t, "ins.changed", t.node); },
                    },
                    new TalkAnswer
                    {
                        key = "ins.ded", when = Full, under = t => MenuKit.Money(PremiumIf(t.s, t.car, Insurance.Full, Insurance.NextDeductible(t.car))) + " A MONTH",
                        go = t => { t.car.insDeductible = Insurance.NextDeductible(t.car); return Say(t, "ins.changed", t.node); },
                    },
                    new TalkAnswer
                    {
                        key = "ins.drop", when = t => Full(t) && !Insurance.HasLoan(t.s, t.car), under = t => MenuKit.Money(PremiumIf(t.s, t.car, Insurance.Liability, Insurance.DeductibleOf(t.car))) + " A MONTH",
                        go = t => { Insurance.SetCover(t.s, t.car, Insurance.Liability); return Say(t, "ins.changed", t.node); },
                    },
                    new TalkAnswer { key = "ins.back", go = t => { t.car = null; return Say(t, "ins.else", "ins.hello"); } },
                    new TalkAnswer { key = "thanks", spare = 1, go = t => null },
                },
            });
            N(new TalkNode
            {
                id = "ins.where", line = t => "ins.where", note = t => ShopFirst(t) != null ? "note.ins.bill" : null,
                more = t =>
                {
                    var l = new List<TalkAnswer>();
                    void To(string dest, string name)
                    {
                        if (l.Count >= MaxAnswers - 1 || HomeCalls.TowRefusal(t.s, t.car, dest, true) != null) return;
                        l.Add(new TalkAnswer
                        {
                            key = "dest", words = _ => name, under = ShopFirst,
                            go = tt =>
                            {
                                if (HomeCalls.Tow(tt.s, tt.car, dest, true) != null) return Say(tt, "ins.cant", "ins.car");
                                return Say(tt, dest == "" ? "ins.tow.home" : "ins.tow.ok", "ins.towed");
                            },
                        });
                    }
                    To("", "Home.");
                    foreach (var p in Places.Listed(t.s)) if (CarWhere.IsServicePlace(p)) To(p.id, Title(p.name) + ".");
                    return l;
                },
                answers = new[] { never },
            });
            N(new TalkNode
            {
                id = "ins.towed", line = t => "ins.tow.ok",
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "ins.through", when = t => ShopTalk.Talks(CarWhere.StandPlace(t.s, t.car)), under = t => CarWhere.StandPlace(t.s, t.car)?.name,
                        go = t => { t.place = CarWhere.StandPlace(t.s, t.car); t.machine = !ShopTalk.AnswersNow(t.s, t.place); if (t.machine) t.say = "shop.closed"; return StartNode(t); },
                    },
                    thanks,
                },
            });

            // ------------------------------------------------ THE YARD
            var yardCab = new TalkAnswer { key = "cab", when = t => HomeCalls.TaxiRefusal(t.s) == null, under = t => MenuKit.Money(HomeCalls.TaxiReturnFare) + " FARE  ·  ONE BLOCK", go = t => { t.door = "cab"; return t.node; } };
            N(new TalkNode
            {
                id = "yard.hello", line = t => Junkyard.Held(t.s) != null ? "yard.held" : t.s.junkyard != null && t.s.junkyard.Count > 0 ? "yard.hello" : "yard.empty",
                note = t => t.machine ? null : Junkyard.Held(t.s) != null ? "note.yard.held" : null,
                answers = new[]
                {
                    new TalkAnswer { key = "yard.fit", live = true, when = t => Junkyard.Held(t.s) == null && Fits(t.s).Count > 0, go = t => { t.shelf = -1; return "yard.parts"; } },
                    new TalkAnswer { key = "yard.racks", live = true, when = t => Junkyard.Held(t.s) == null && t.s.junkyard != null && t.s.junkyard.Count > 0, go = t => "yard.shelf" },
                    new TalkAnswer
                    {
                        key = "yard.pull", tag = Pizza, live = true, when = t => Junkyard.Held(t.s) == null && ShopTalk.Pizza(t.s, t.place) && !NotedWithin(t, "yardpull", YardPullDays),
                        go = t => { t.part = Junkyard.PullGood(t.s); if (t.part == null) return t.node; ShopTalk.Note(t.s, "yardpull"); return Say(t, "yard.pull.ok", t.node); },
                    },
                    new TalkAnswer
                    {
                        key = "yard.longer", tag = Pizza, live = true, when = t => Junkyard.Held(t.s) != null && ShopTalk.Pizza(t.s, t.place) && !NotedWithin(t, "yardlonger", 3),
                        go = t => { Junkyard.HoldLonger(t.s); ShopTalk.Note(t.s, "yardlonger"); return Say(t, "yard.longer.ok", t.node); },
                    },
                    new TalkAnswer { key = "yard.drop", live = true, when = t => Junkyard.Held(t.s) != null, go = t => { t.part = null; Junkyard.DropHold(t.s); return Say(t, "yard.drop.ok", t.node); } },
                    yardCab, never,
                },
            });
            N(new TalkNode
            {
                id = "yard.shelf", line = t => "yard.shelf",
                more = t =>
                {
                    var l = new List<TalkAnswer>();
                    for (int i = 0; i < Junkyard.ShelfNames.Length; i++)
                    {
                        int shelf = i, n = Junkyard.OnShelf(t.s, (Junkyard.Shelf)i).Count;
                        if (n > 0) l.Add(new TalkAnswer { key = "yard.shelf" + i, under = _ => n + (n == 1 ? " PART" : " PARTS"), go = tt => { tt.shelf = shelf; return "yard.parts"; } });
                    }
                    return l;
                },
                answers = new[] { never },
            });
            N(new TalkNode
            {
                id = "yard.parts", line = t => t.shelf < 0 ? "yard.fits" : "yard.which", note = t => "note.yard.hold",
                more = t =>
                {
                    var l = new List<TalkAnswer>();
                    var parts = t.shelf < 0 ? Fits(t.s) : Junkyard.OnShelf(t.s, (Junkyard.Shelf)t.shelf);
                    int fit = parts.Count > MaxAnswers - 1 ? MaxAnswers - 2 : MaxAnswers - 1, pages = Mathf.Max(1, (parts.Count + fit - 1) / fit), first = t.page % pages * fit;
                    for (int i = first; i < parts.Count && l.Count < fit; i++)
                    {
                        var part = parts[i];
                        l.Add(new TalkAnswer
                        {
                            key = "yard.part", words = tt => PhoneTexts.Get(tt.place, "ask.yard.part", 0).Replace("{part}", PartName(part)),
                            under = tt => Junkyard.GradeWord(part.grade).ToUpperInvariant() + "  ·  " + MenuKit.Money(PartPrice(tt.s, part)), go = tt => HoldPart(tt, part),
                        });
                    }
                    if (pages > 1) l.Add(new TalkAnswer { key = "yard.more", go = tt => { tt.page++; return tt.node; } });
                    return l;
                },
                answers = new[] { never },
            });

            // ------------------------------------------------ THE PAINT SHOP
            N(new TalkNode
            {
                id = "paint.hello", line = t => t.car == null ? "paint.nocar" : Booth(t) != null ? "paint.working" : CarWhere.FirstAt(t.s, t.place) == t.car ? "paint.here" : "paint.hello",
                note = t => t.car != null && Booth(t) == null && CarWhere.FirstAt(t.s, t.place) == t.car ? "note.paint.here" : null,
                answers = new[]
                {
                    PaintSoon,
                    ColorHello,
                    new TalkAnswer
                    {
                        key = "paint.tow", when = t => t.car != null && Booth(t) == null && CarWhere.FirstAt(t.s, t.place) != t.car && HomeCalls.TowRefusal(t.s, t.car, t.place.id) == null,
                        under = t => HomeCalls.TowName + "  ·  " + MenuKit.Money(HomeCalls.TowFee), go = t => { t.door = "tow"; return t.node; },
                    },
                    // life148: more than paint
                    new TalkAnswer
                    {
                        key = "paint.body", when = t => ShopTalk.IsBody(t.place) && ShopTalk.On && AtHome(t.s).Count > 0,
                        go = t => { var h = AtHome(t.s); if (h.Count == 1) { t.car = h[0]; return "shop.how"; } return "shop.which"; },
                    },
                    new TalkAnswer { key = "paint.cab", when = t => Booth(t) == null && HomeCalls.TaxiRefusal(t.s) == null, under = t => MenuKit.Money(HomeCalls.TaxiReturnFare) + " FARE  ·  ONE BLOCK", go = t => { t.door = "cab"; return t.node; } },
                    new TalkAnswer
                    {
                        key = "towhome", when = t => t.car != null && CarWhere.FirstAt(t.s, t.place) == t.car && CarWhere.WaitingAt(t.s, t.car), under = t => HomeCalls.TowName + "  ·  " + MenuKit.Money(HomeCalls.TowFee),
                        go = t => { t.door = "tow:home"; return t.node; },
                    },
                    new TalkAnswer { key = "paint.fine", go = t => null },
                },
            });
        }
    }
}
