using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE OTHER PEOPLE ON THE PHONE (PC143): Tony, the sellers in the paper, the buyer of your car, the name above you, the
    /// clubs, the insurer, the yard, the paint shop. Every answer that says it does something is checked for what it does in the
    /// game; then a few thousand calls at random. And the three faults the review of PC142's repair orders found.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        static Talk PmCall(string id) => PhoneTalk.Call(ptS, Places.ById(id));

        /// <summary>A career on the roster: the shifts count from today, a Monday morning.</summary>
        static void PmHired(int money = 3000)
        {
            PtCareer(money);
            var s = ptS;
            while (LifeRules.WeekCol(s.day) != WorkSchedule.Mon) s.day++;
            s.slotIndex = LifeRules.NoonSlot;
            s.jobFrom = Duty.Ord(s.day, 0);
            s.dutyLog.Clear();
            s.laidOff = false;
            s.workedToday = false;
            s.extraShiftDay = 0;
        }

        static void TestPhoneMore()
        {
            Line("the other people on the phone (PC143), and the review's three:");
            bool onWas = ShopTalk.On, relWas = Relations.On, evWas = Events.On;
            int taxiWas = HomeCalls.TaxiVisitOrd;
            var rnd = Random.state;
            var nowWas = Relations.NowOverride;
            try
            {
                Random.InitState(143);
                Relations.On = true;
                Events.On = true;
                ShopTalk.On = true;
                PmReview();
                PmBoss();
                PmLaidOff();
                PmPaper();
                PmBuyer();
                PmRival();
                PmClub();
                PmInsurer();
                PmYardAndPaint();
                PmBook();
                PmEvents();
                PmOrders();
                PmEveryCall();
            }
            finally
            {
                ShopTalk.On = onWas;
                Relations.On = relWas;
                Events.On = evWas;
                Relations.NowOverride = nowWas;
                ShopTalk.FullDayOverride = -1;
                ShopTalk.Ringing = null;
                ShopTalk.lastNews = ShopTalk.lastBill = null;
                Town.TownReturn.Clear();
                HomeCalls.TaxiVisitOrd = taxiWas;
                Random.state = rnd;
                ptS = null; ptCar = ptOther = null;
            }
        }

        /// <summary>The three faults the review found in PC142's repair orders (2026-12-25).</summary>
        static void PmReview()
        {
            // 1. a customer they know, crash damage on the policy, no cash in his pocket
            if (Insurance.On)
            {
                PtEstimate(9000, "ball_joint", "strut_wear");
                ptCar.insCover = Insurance.Full;
                var hit = ptCar.faults.Find(f => f.id == "strut_wear");
                hit.cause = FaultCause.Impact; hit.hitId = 7; hit.cost = 1500;
                ShopTalk.CountPaid(ptS, "mechanic", ShopTalk.RegularJobs, 900, true);
                var c = PtCase;
                c.claim = true;
                ptS.money = 12;
                bool on = ShopTalk.OnClaim(ptS, c, "f:strut_wear");
                int total = ShopTalk.Total(ptS, c, new List<string>(c.jobs));
                Check(on && ShopTalk.GoodForIt(ptS, ptShop, total), "REVIEW 1: a regular may order on the bill with $12 in his pocket");
                string err = ShopTalk.Order(ptS, c, new List<string>(c.jobs));
                Check(err == null && c.dropped.Count == 0 && ptS.pendingParts.Exists(p => p.carId == ptCar.id && p.faultId == "strut_wear"), "the claim job is booked too, nothing is left out", err ?? string.Join(",", c.dropped) + " " + c.dropWhy);
                Check(ptS.money == 12 && ShopTalk.BillOf(ptS, ptCar) > 0, "his share is on the bill and no money moved", MenuKit.Money(ShopTalk.BillOf(ptS, ptCar)));
            }
            // a job they cannot order is said, never dropped in silence
            PtEstimate(9000, "ball_joint", "alternator");
            ptS.pendingParts.Add(new PendingPart { carId = ptCar.id, faultId = "alternator", label = "Alternator", stat = "engine", readyDay = ptS.day + 1, readySlot = 1, venue = CarWhere.VenueMechanic });
            var t = PhoneTalk.Call(ptS, ptShop, ptCar);
            if (t.node == "shop.estimate" && Say(t, "all"))
                Check(PtCase.dropped.Contains("f:alternator") && (t.Said + " " + t.Note).ToLowerInvariant().Contains("alternator"), "a job that could not be ordered is named by the mechanic", t.Said + " / " + t.Note);
            else Check(false, "REVIEW 1b: the estimate can be ordered", Offers(t));
            // 2. one set of plugs, one price
            int found = 0, twice = 0, padded = 0;
            for (int i = 0; i < 60; i++)
            {
                PtCareer(9000, "spark_plugs");
                ptCar.engine = 88f;
                Relations.Knock(ptS, "mechanic", -8);
                var st = Relations.Find(ptS, "mechanic");
                if (st != null) st.points = -10;
                HomeCalls.Tow(ptS, ptCar, "mechanic");
                ShopTalk.StartLook(ptS, ptCar, ptShop, false);
                PtShowAll();
                ShopTalk.Look(ptS, PtCase);
                int tune = System.Array.FindIndex(LifeRules.MechanicServices, x => x.name == "ENGINE TUNE-UP");
                bool plugs = PtCase.jobs.Contains("f:spark_plugs"), up = PtCase.jobs.Contains("svc:" + tune);
                if (plugs) found++;
                if (PtCase.padding.Count > 0) padded++;
                if (plugs && up) twice++;
            }
            Check(found > 0 && padded > 0 && twice == 0, "REVIEW 2: a mechanic who pads the bill never sells the same plugs twice", found + " with plugs, " + padded + " padded, " + twice + " twice");
            PtCareer(9000, "spark_plugs");
            PtShowAll();
            {
                int tune = System.Array.FindIndex(LifeRules.MechanicServices, x => x.name == "ENGINE TUNE-UP");
                HomeCalls.Tow(ptS, ptCar, "mechanic");
                bool was = ShopTalk.On;
                ShopTalk.On = false;   // (the counter, cash)
                HomeCalls.TaxiToPlace(ptS, ptShop, "service");
                int full = Clubs.MechanicPrice(ptS, ptCar, LifeRules.ServiceCost(ptCar, LifeRules.MechanicServices[tune].cost)), m0 = ptS.money;
                string e1 = LifeRules.OrderRepair(ptS, ptCar, ptCar.faults.Find(f => f.id == "spark_plugs"), FaultCatalog.Venue.Mechanic);
                int paid = m0 - ptS.money, m1 = ptS.money;
                string e2 = e1 == null ? LifeRules.BuyService(ptS, ptCar, tune) : "no";
                ShopTalk.On = was;
                if (e1 != null || e2 != null) Line("    (the counter pair could not be ordered here: " + (e1 ?? e2) + ")");
                else Check(paid > 0 && m1 - ptS.money == Mathf.Max(0, full - paid), "AT THE COUNTER: booked plugs come off the tune-up that replaces them", MenuKit.Money(full) + " - " + MenuKit.Money(paid) + " = " + MenuKit.Money(m1 - ptS.money));
            }
            // 3. the driving block with the driven car standing at a shop and no job on it
            PtCareer(3000, "ball_joint");
            ptS.cars.Remove(ptOther);
            HomeCalls.Tow(ptS, ptCar, "mechanic");
            ptS.activeCar = ptCar.id;
            var thrown = PmDrivingBlock();
            Check(CarWhere.Away(ptS, ptCar) && CarWhere.AwayJob(ptS, ptCar) == null && thrown == null, "REVIEW 3: the driving block stands with a car at the shop and no job on it", thrown ?? "drawn");
        }

        /// <summary>LifeHomeScreen.BuildDrivingBlock on this career; what it threw, or null.</summary>
        static string PmDrivingBlock()
        {
            var any = BindingFlags.NonPublic | BindingFlags.Instance;
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var before = new HashSet<GameObject>(scene.GetRootGameObjects());
            var state = typeof(LifeSimManager).GetField("state", BindingFlags.NonPublic | BindingFlags.Static);
            var held = state.GetValue(null);
            BenchHoldSaves(true);
            MenuKit.ScreenSizeOverride = new Vector2(1920, 1080);
            try
            {
                state.SetValue(null, ptS);
                var host = new GameObject("DrivingBlockHome");
                var screen = host.AddComponent<LifeHomeScreen>();
                typeof(LifeHomeScreen).GetField("tab", any)?.SetValue(screen, "jobs");
                typeof(LifeHomeScreen).GetMethod("Start", any | BindingFlags.Public)?.Invoke(screen, null);
                var m = typeof(LifeHomeScreen).GetMethod("BuildDrivingBlock", any);
                if (m == null) return "no BuildDrivingBlock";
                var ps = m.GetParameters();
                var args = new object[ps.Length];
                for (int i = 0; i < ps.Length; i++)
                    args[i] = ps[i].ParameterType == typeof(float) || ps[i].ParameterType.GetElementType() == typeof(float) ? (object)0f :
                              ps[i].ParameterType == typeof(OwnedCar) ? ptCar : ps[i].HasDefaultValue ? ps[i].DefaultValue : null;
                m.Invoke(screen, args);
                return null;
            }
            catch (System.Exception e) { var x = e.InnerException ?? e; return x.GetType().Name + " " + x.Message + " " + (x.StackTrace ?? "").Split('\n')[0].Trim(); }
            finally
            {
                state.SetValue(null, held);
                BenchHoldSaves(false);
                MenuKit.ScreenSizeOverride = Vector2.zero;
                foreach (var go in scene.GetRootGameObjects()) if (!before.Contains(go)) Object.DestroyImmediate(go);
            }
        }

        static void PmBoss()
        {
            PmHired();
            var s = ptS;
            s.slotIndex = LifeRules.AfternoonSlot - 1;
            var t = PmCall(PhoneTalk.BossId);
            Check(t.node == "boss.hello" && !t.machine && Offered(t, "boss.off") && Offered(t, "boss.extra"), "TONY picks up, and there is a day off and an extra shift to ask for", Offers(t));
            Say(t, "boss.off");
            Check(WorkSchedule.IsOff(s, s.day) && t.node == "boss.bye", "today's shift is off", t.Said);
            s.slotIndex = LifeRules.AfternoonSlot;
            Check(WorkSchedule.ClockOnRefusal(s) == "you have the day off", "and there is nothing to clock on to", WorkSchedule.ClockOnRefusal(s));
            int day = s.day;
            while (s.day == day) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
            Check(WorkSchedule.MissesInWindow(s, s.day) == 0 && !s.laidOff, "the day goes by and it is not a miss", WorkSchedule.MissesInWindow(s, s.day));
            s.slotIndex = LifeRules.AfternoonSlot - 1;
            t = PmCall(PhoneTalk.BossId);
            Say(t, "boss.off");
            Check(t.node == "boss.offno" && !Offered(t, "boss.off.pizza") && !Offered(t, "boss.off.regular") && !WorkSchedule.IsOff(s, s.day), "a second one the same week: no, and nothing else to say without a name", Offers(t));
            Say(t, "boss.coming");
            Relations.Knock(s, "mechanic", 0);
            s.relations.goodRun = PhoneTalk.BossRun;
            t = PmCall(PhoneTalk.BossId);
            Check(t.Said.Contains(PhoneTalk.BossRun.ToString()) && !Offered(t, "boss.off"), "a run of good deliveries: he says so, and does not hear the same question twice in a day", t.Said);
            ShopTalk.Book(s).facts.RemoveAll(f => f.key == "boss.offno");
            t = PmCall(PhoneTalk.BossId);
            Say(t, "boss.off");
            Check(Say(t, "boss.off.pizza") && WorkSchedule.IsOff(s, s.day), "[PIZZA] the second day off is given", t.Said);
            s.day++;
            ShopTalk.Book(s).facts.Clear();
            t = PmCall(PhoneTalk.BossId);
            Say(t, "boss.off");
            Check(t.node == "boss.offno" && !Offered(t, "boss.off.pizza") && t.Answers().Count == 1, "a third one is never given", t.Said);
            // an extra shift
            PmHired();
            s = ptS;
            int extra = WorkSchedule.ExtraDay(s);
            t = PmCall(PhoneTalk.BossId);
            Say(t, "boss.extra");
            Check(s.extraShiftDay == extra && LifeRules.WeekCol(extra) == WorkSchedule.Fri, "AN EXTRA SHIFT on Friday is booked", t.Said);
            s.day = extra; s.slotIndex = LifeRules.AfternoonSlot;
            Check(WorkSchedule.ClockOnRefusal(s) == null && WorkSchedule.BlocksToSpend(s) == WorkSchedule.SpanFrom(LifeRules.AfternoonSlot), "and he can clock on that Friday", WorkSchedule.ClockOnRefusal(s) ?? "yes");
            s.dutyLog.Clear();
            s.dutyFrom = Duty.Ord(extra, 0);   // (the test jumped over the days before it)
            day = s.day;
            while (s.day == day) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
            Check(WorkSchedule.MissesInWindow(s, s.day) == 1, "slept through, it counts like any other", WorkSchedule.MissesInWindow(s, s.day));
            t = PmCall(PhoneTalk.BossId);
            if (Offered(t, "boss.extra"))
            {
                Say(t, "boss.extra");
                Check(!WorkSchedule.ExtraAhead(s), "and Tony gives no extra ones to somebody who misses", t.Said);
            }
            // the club order
            PmHired();
            s = ptS;
            Relations.Knock(s, "mechanic", 0);
            s.relations.goodRun = PhoneTalk.BossRun;
            s.nextMeetOrderClub = "";
            t = PmCall(PhoneTalk.BossId);
            Check(Say(t, "boss.clubs") && !string.IsNullOrEmpty(s.nextMeetOrderClub), "[PIZZA] the next club order is his", t.Said);
        }

        static void PmLaidOff()
        {
            PmHired();
            var s = ptS;
            s.laidOff = true; s.layoffDay = s.day; s.callBackDay = s.day + 7; s.callBackOffered = false;
            var t = PmCall(PhoneTalk.BossId);
            Check(t.node == "boss.laidoff" && Offered(t, "boss.when") && !Offered(t, "boss.back.sat"), "LAID OFF: he is still mad today", Offers(t));
            s.day += PhoneTalk.SulkDays;
            Relations.Knock(s, "mechanic", 0);
            s.relations.goodRun = PhoneTalk.BossRun;
            t = PmCall(PhoneTalk.BossId);
            Check(Offered(t, "boss.back.pizza") && Offered(t, "boss.back.sat"), "two days later there are two ways back", Offers(t));
            Say(t, "boss.back.pizza");
            Check(s.callBackDay == s.day + 1 && s.laidOff, "[PIZZA] the call comes tomorrow", t.Said);
            t = PmCall(PhoneTalk.BossId);
            Say(t, "boss.back.sat");
            Check(!s.laidOff && LifeRules.WeekCol(s.extraShiftDay) == WorkSchedule.Sat && s.extraShiftDay > s.day, "or the job back now for a Saturday", t.Said);
        }

        static void PmPaper()
        {
            // every car there is has a name somebody can say
            string[] half = { "Cars", "Romeo", "Martin", "Super", "Motor", "M", "A" };
            var odd = CarCatalog.All.Select(c => PhoneTalk.CarWord(c.name)).Where(w => { var p = w.Split(' '); return w.Contains("`") || half.Contains(p[p.Length - 1]) || p.Length > 1 && p[0] == p[1]; }).Distinct().ToList();
            Check(odd.Count == 0, "every car in the catalog is called something a person would say (" + PhoneTalk.CarWord("AC Cars 427 S/C `66") + ", " + PhoneTalk.CarWord("Mazda Mazda 323F `93") + ", " + PhoneTalk.CarWord("MGF `97") + ")", odd.Count == 0 ? "yes" : string.Join(", ", odd.Take(8)));
            PtCareer(9000);
            var s = ptS;
            s.mechSkill = 60f;
            CarMarket.RefreshListings(s);
            var t = PmCall("herald");
            Check(t != null && t.node == "paper.hello", "THE PAPER has its ads", t?.Said);
            if (t == null) return;
            int ads = s.newspaper.Count;
            Check(ads > 0 && t.Answers().Count(a => a.key == "ad") == Mathf.Min(ads, PhoneTalk.MaxAnswers - 1), "an answer for each of them", Offers(t));
            Say(t, "ad");
            Check(t.node == "seller.hello" && t.place.id == PhoneTalk.SellerId && t.ad != null, "and the seller picks up", t.Said);
            var ad = t.ad;
            int price0 = t.visit.offerPrice, cash0 = s.money, last = ad.LastDay;
            Say(t, "seller.hold");
            Check(ad.LastDay == last + PhoneTalk.SellerHoldDays, "he holds the car two days past the ad", t.Said);
            var key = ad;
            int end = ad.expiresDay + 1;
            while (s.day < end) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
            Check(s.newspaper.Contains(key), "the day after the ad ran out it is still there");
            while (s.day <= key.LastDay) LifeRules.SpendActivitySlot(s, LifeRules.ActSleep);
            Check(!s.newspaper.Contains(key), "and not a day longer");
            // the price: cash, and somebody who knows cars; over a lot of ads
            int down = 0, firm = 0, owned = 0, lie = 0, honest = 0, up = 0;
            for (int i = 0; i < 80; i++)
            {
                PtCareer(60000);
                s = ptS;
                s.mechSkill = 60f;
                s.day = 40 + i;
                CarMarket.RefreshListings(s);
                foreach (var x in new List<CarListing>(s.newspaper))
                {
                    t = PmCall("herald");
                    foreach (var a in t.Answers()) if (a.key == "ad" && PhoneTalk.Words(t, a) == x.displayName) { t.Choose(a); break; }
                    if (t.ad != x) continue;
                    int m0 = s.money, p0 = t.visit.offerPrice;
                    if (Say(t, "seller.wrong")) { if (t.Said.Contains("California")) lie++; else honest++; }
                    if (Say(t, "seller.mech")) { if (t.visit.offerPrice < p0) owned++; else if (t.visit.offerPrice > p0) up++; }
                    int p1 = t.visit.offerPrice;
                    if (Say(t, "seller.cash")) { if (t.visit.offerPrice < p1) down++; else if (t.visit.offerPrice == p1) firm++; else up++; }
                    if (s.money != m0) up += 1000;
                    if (Offered(t, "seller.cash") || Offered(t, "seller.mech") || Offered(t, "seller.wrong")) up += 100000;
                }
            }
            Check(down > firm && firm > 0 && owned > 0 && lie > 0 && honest > 0 && up == 0, "sellers: some lie, most take cash, the price never goes up, nothing is asked twice, no money moves", "cash " + down + " yes " + firm + " no, owned up " + owned + ", lied " + lie + ", told " + honest + ", wrong " + up);
        }

        static void PmBuyer()
        {
            PtCareer(3000);
            var s = ptS;
            Check(Places.OnPhone(s).All(p => p.kind != PlaceKind.Buyer), "no offer, no buyer in the list");
            CarMarket.ListForSale(s, ptCar);
            var ad = s.carAds[0];
            ad.offerAmount = ad.askPrice / 2; ad.offerDay = s.day;
            s.mechSkill = 60f; s.streetRep = 60f;
            Check(Places.OnPhone(s).Any(p => p.kind == PlaceKind.Buyer), "AN OFFER on his car: the buyer is in the list");
            var t = PmCall(PhoneTalk.BuyerId);
            int o0 = ad.offerAmount;
            Check(t.node == "buyer.hello" && Say(t, "buyer.mech") && ad.offerAmount > o0 && ad.offerAmount <= ad.askPrice, "[MECHANIC] the offer goes up, never past the asking price", MenuKit.Money(o0) + " to " + MenuKit.Money(ad.offerAmount));
            Say(t, "buyer.street"); Say(t, "buyer.more");
            Check(!Offered(t, "buyer.mech") && !Offered(t, "buyer.street") && !Offered(t, "buyer.more"), "each of them once", Offers(t));
            int offer = ad.offerAmount, m0 = s.money, cars = s.cars.Count;
            Say(t, "buyer.yes");
            Check(s.cars.Count == cars, "asked twice before it is gone", t.Said);
            Say(t, "buyer.sell");
            Check(s.cars.Count == cars - 1 && s.money == m0 + offer && s.carAds.Count == 0, "sold for what was said", MenuKit.Money(s.money - m0));
            // the only car stays
            CarMarket.ListForSale(s, s.cars[0]);
            s.carAds.Clear();
            s.carAds.Add(new CarAd { carId = s.cars[0].id, askPrice = 5000, offerAmount = 4000, offerDay = s.day });
            t = PmCall(PhoneTalk.BuyerId);
            Say(t, "buyer.yes"); Say(t, "buyer.sell");
            Check(t.node == "buyer.cant" && s.cars.Count == 1 && !t.Note.Contains("{"), "the only car cannot be sold, and the page says why", t.Note);
        }

        static void PmRival()
        {
            PtCareer(9000);
            var s = ptS;
            Check(Places.OnPhone(s).All(p => p.kind != PlaceKind.Rival), "not on the list: nobody's number");
            s.streetRep = 60f;
            for (int i = 0; i < 3 && !s.blInvited; i++) Blacklist.CheckInvite(s);
            if (!s.blInvited) { s.blInvited = true; Blacklist.SeedBoard(s); }
            var up = Blacklist.Above(s);
            var t = PmCall(PhoneTalk.RivalId);
            Check(up != null && t != null && t.node == "rival.hello" && Offered(t, "rival.call") && Offered(t, "rival.call.street"), "ON THE LIST: the name above answers", t != null ? t.Said + " / " + Offers(t) : "nobody");
            if (up == null || t == null) return;
            Say(t, "rival.car");
            Check(t.Said.Contains("horsepower") && !Offered(t, "rival.car"), "what he brings, once", t.Said);
            Say(t, "rival.call.street");
            Check(Blacklist.AwaitingYourPick(s) && t.node == "rival.live", "[STREET] called out, and the first road is the player's", t.Said);
            int m0 = s.money, bet = Blacklist.SideBet(s);
            Check(Say(t, "rival.bet") && s.blChallenge.bet == bet && s.money == m0 && !Offered(t, "rival.bet"), "[CASH] a side bet stands and no money moves yet", MenuKit.Money(bet));
            Say(t, "rival.where");
            var seen = new HashSet<string>();
            int twoWays = 0, most = 0;
            foreach (var area in t.Answers().Select(a => a.key).ToList())
            {
                Say(t, area);
                for (int page = 0; page < 20; page++)
                {
                    int had = seen.Count;
                    foreach (var a in t.Answers()) if (a.key == "road") seen.Add(PhoneTalk.Words(t, a));
                    most = Mathf.Max(most, page + 1);
                    if (seen.Count == had || !Say(t, "rival.roads.more")) break;
                }
                Say(t, "rival.roads.back");
            }
            var choices = Blacklist.RoadChoices(s);
            var names = new HashSet<string>(choices.Where(i => !(TrackCatalog.At(i).Reversed && choices.Contains(Blacklist.TwinOf(i)))).Select(PhoneTalk.RoadName));
            twoWays = choices.Count - names.Count;
            Check(seen.SetEquals(names) && names.Count > 10 && twoWays > 0, "every road there is can be named, and " + twoWays + " of them the other way", seen.Count + " of " + names.Count + ", " + most + " pages at most");
            var both = new HashSet<string>(choices.Where(i => !TrackCatalog.At(i).Reversed && choices.Contains(Blacklist.TwinOf(i))).Select(PhoneTalk.RoadName));
            foreach (var area in t.Answers().Select(a => a.key).ToList())
            {
                Say(t, area);
                for (int page = 0; page < 20 && t.node == "rival.area"; page++)
                {
                    var road = t.Answers().FirstOrDefault(a => a.key == "road" && both.Contains(PhoneTalk.Words(t, a)));
                    if (road != null) t.Choose(road);
                    else if (!Say(t, "rival.roads.more")) break;
                }
                if (t.node == "rival.way") break;
                Say(t, "rival.roads.back");
            }
            Check(t.node == "rival.way" && Say(t, "rival.way.back"), "a road that runs both ways is asked about", t.Said);
            Check(TrackCatalog.At(s.blChallenge.trackIndex).Reversed && t.Said.Contains("other way"), "the other way is the other way", t.Said);
            Check(!Blacklist.AwaitingYourPick(s) && t.node == "rival.live" && !Offered(t, "rival.mine"), "a road is named; the favor is not given twice", t.Said);
            string alias = s.blChallenge.alias;
            int purse = Blacklist.Purse(Mathf.Max(1, Blacklist.StakeRank(s)));
            m0 = s.money;
            Blacklist.RecordLeg(s, alias, true);
            if (s.blChallenge.Live) Blacklist.RecordLeg(s, alias, true);
            Check(!s.blChallenge.Live && s.money == m0 + purse + bet, "two races won: the purse and the bet", MenuKit.Money(s.money - m0));
            // lost: the bet is paid, never below zero
            s.blRematchAlias = ""; s.blRematchDay = 0;
            t = PmCall(PhoneTalk.RivalId);
            if (t != null && Say(t, "rival.call"))
            {
                s.money = 4000;
                bool on = Say(t, "rival.bet");
                bet = s.blChallenge.bet;
                m0 = s.money;
                alias = s.blChallenge.alias;
                Blacklist.RecordLeg(s, alias, false);
                if (s.blChallenge.Live) Blacklist.RecordLeg(s, alias, false);
                Check(on && !s.blChallenge.Live && s.money <= m0 - bet + 1 && s.money >= 0, "two races lost: the bet is gone", MenuKit.Money(m0 - s.money));
                t = PmCall(PhoneTalk.RivalId);
                Check(!Offered(t, "rival.call") && t.Said.Contains("beat you"), "and he takes no call-out for now", t.Said);
            }
            else Check(false, "a second call-out", t != null ? Offers(t) : "nobody");
            // giving up is asked twice
            s.blRematchAlias = ""; s.blRematchDay = 0; s.blChallenge = new RankChallenge();
            t = PmCall(PhoneTalk.RivalId);
            Say(t, "rival.call"); Say(t, "rival.quit");
            Check(t.node == "rival.sure" && s.blChallenge.Live, "giving it up is asked twice", t.Said);
            Say(t, "rival.out");
            Check(!s.blChallenge.Live, "and then it is over", t.Said);
        }

        static void PmClub()
        {
            PtCareer(9000);
            var s = ptS;
            s.jobFrom = Duty.Ord(400, 0);
            s.playerJob = "";
            var club = Clubs.All.First(c => !c.elite && Clubs.OwnsQualifying(s, c));
            string id = "club:" + club.id;
            var t = PmCall(id);
            Check(t != null && t.node == "club.hello" && !Offered(t, "club.street") && !Offered(t, "club.yes"), "A CLUB does not sign up a stranger", t != null ? Offers(t) : "no number");
            if (t == null) return;
            s.streetRep = 60f;
            t = PmCall(id);
            Check(Say(t, "club.street") && Offered(t, "club.yes"), "[STREET] the door opens", t.Said);
            Say(t, "club.yes");
            Check(Clubs.IsMember(s, club) && !Offered(t, "club.yes"), "and he is in", t.Said);
            LifeRules.SpendActivitySlot(s, LifeRules.ActErrand);
            t = PmCall(id);
            Say(t, "club.where");
            Check(Clubs.All.Any(c => t.Said.Length > 20) && !t.Said.Contains("{"), "where the next race is", t.Said);
            Check(Offered(t, "club.skip") && Say(t, "club.skip"), "he can beg off one thing", t.Said);
            var rec = s.dutyLog.LastOrDefault(r => r.club == club.id && r.outcome == Duty.DayOff);
            Check(rec != null && !rec.IsMiss, "it is written down as excused, not as a miss");
            int until = rec != null ? rec.day + 1 : s.day + 1;
            // (a later duty in the window may be missed; only this one is excused)
            int misses0 = s.dutyLog.Count(r => r.club == club.id && r.IsMiss && rec != null && r.day == rec.day && r.slot == rec.slot);
            while (s.day < until) LifeRules.SpendActivitySlot(s, LifeRules.ActErrand);
            Check(rec != null && s.dutyLog.Count(r => r.club == club.id && r.IsMiss && r.day == rec.day && r.slot == rec.slot) == misses0, "and it stays that way when the day has gone by");
            if (Clubs.IsMember(s, club))
            {
                t = PmCall(id);
                if (Offered(t, "club.skip")) { Say(t, "club.skip"); Check(t.Said.Contains("strike"), "a second one inside two weeks: no", t.Said); }
            }
            // a word that is not on the calendar
            PtCareer(9000);
            s = ptS;
            s.streetRep = 95f; s.racingRep = 95f;
            Clubs.Invite(s, club, "test");
            Clubs.Join(s, club);
            t = PmCall(id);
            var ev = Events.NextUnheard(s, club);
            if (ev != null)
            {
                Check(Say(t, "club.word") && t.node == "club.event" && Events.Heard(s, ev), "WORD OF MOUTH: an event nobody advertises", t.Said + " / " + t.Note);
                int m0 = s.money;
                if (Offered(t, "club.sign"))
                {
                    Say(t, "club.sign");
                    Check(s.money == m0 - ev.fee && Events.ActiveEntry(s, ev) != null, "signed up by phone, the entry paid", MenuKit.Money(m0 - s.money));
                }
                else Check(t.Note.Contains("sign up yet"), "or the page says why not", t.Note);
                t = PmCall(id);
                Check(!Offered(t, "club.word"), "one word a week", Offers(t));
            }
        }

        static void PmInsurer()
        {
            if (!Insurance.On) return;
            PtCareer(5000);
            var s = ptS;
            ptCar.insCover = Insurance.Liability;
            var t = PmCall("insurer");
            Check(t.node == "ins.hello" && t.Answers().Count(a => a.key == "ins.about") == s.cars.Count, "THE INSURER has a line for each car", Offers(t));
            var about = t.Answers().First(a => a.key == "ins.about" && PhoneTalk.Words(t, a).Contains(PhoneTalk.CarWord(ptCar)));
            t.Choose(about);
            var full = t.Answers().First(a => a.key == "ins.full");
            string promised = full.under(t);
            Check(!Offered(t, "ins.truck") && !Offered(t, "ins.drop"), "liability only: no free truck", Offers(t));
            int m0 = s.money;
            t.Choose(full);
            Check(Insurance.CoverOf(s, ptCar) == Insurance.Full && promised.StartsWith(MenuKit.Money(Insurance.MonthlyPremium(s, ptCar))) && s.money == m0, "full coverage from now on, for the price that was said", promised);
            int ded = Insurance.DeductibleOf(ptCar);
            Say(t, "ins.ded");
            Check(Insurance.DeductibleOf(ptCar) != ded, "another deductible", t.Said);
            if (Offered(t, "ins.truck"))
            {
                Say(t, "ins.truck");
                var there = t.Answers().FirstOrDefault(a => a.key == "dest" && PhoneTalk.Words(t, a) != "Home.");
                t.Choose(there);
                Check(CarWhere.StandPlace(s, ptCar) != null && s.money == m0 && t.node == "ins.towed", "the policy's truck takes it to a shop for nothing", t.Said);
                if (Say(t, "ins.through")) Check(ShopTalk.Talks(t.place) && (t.node.StartsWith("shop.")) && t.car == ptCar, "and they put him through: the shop knows about the car", t.place.name + " " + t.node);
                else Check(!ShopTalk.Talks(CarWhere.StandPlace(s, ptCar)), "a shop that has no talk is not put through");
                // out of a shop with an open bill: the answer says it, and that is what is paid
                var shop = Places.Listed(s).First(ShopTalk.Talks);
                ptCar.standAt = shop.id;
                ShopTalk.Arrived(s, ptCar);
                var sc = ShopTalk.CaseOf(s, ptCar);
                sc.bill.Add(new BillLine { what = "f:alternator", price = 240 });
                sc.ordered = true;
                int owed = ShopTalk.BillOf(s, ptCar);
                t = PmCall("insurer");
                t.Choose(t.Answers().First(a => a.key == "ins.about" && PhoneTalk.Words(t, a).Contains(PhoneTalk.CarWord(ptCar))));
                Say(t, "ins.truck");
                var home = t.Answers().FirstOrDefault(a => a.key == "dest" && PhoneTalk.Words(t, a) == "Home.");
                string says = home?.under?.Invoke(t) ?? "nothing", tells = t.Note ?? "";
                if (home != null) t.Choose(home);
                Check(owed >= 240 && says.EndsWith(MenuKit.Money(owed)) && tells.Contains("bill is yours") && s.money == m0 - owed && CarWhere.StandPlace(s, ptCar) == null, "THE INSURER'S TRUCK out of a shop says what the shop is paid", says + " / " + tells + " / " + MenuKit.Money(m0 - s.money));
                m0 = s.money;
            }
            else Check(false, "a car with full coverage has its truck", Offers(t));
            t = PmCall("insurer");
            t.Choose(t.Answers().First(a => a.key == "ins.about" && PhoneTalk.Words(t, a).Contains(PhoneTalk.CarWord(ptCar))));
            if (Say(t, "ins.drop")) Check(Insurance.CoverOf(s, ptCar) == Insurance.Liability, "and back to liability");
        }

        static void PmYardAndPaint()
        {
            PtCareer(5000);
            var s = ptS;
            Junkyard.RefreshStock(s);
            s.activeCar = ptCar.id;
            var yard = Places.Listed(s).First(p => p.kind == PlaceKind.Junkyard);
            while (!ShopTalk.AnswersNow(s, yard)) LifeRules.SpendActivitySlot(s, LifeRules.ActErrand);
            var t = PmCall(yard.id);
            Check(t.node == "yard.hello" && Offered(t, "yard.racks"), "THE YARD", t.Said);
            Say(t, "yard.racks"); 
            t.Choose(t.Answers()[0]);
            Check(t.node == "yard.parts" && Say(t, "yard.part") && Junkyard.Held(s) != null, "a part goes behind the counter", t.Said);
            t = PmCall(yard.id);
            Check(t.Said.Contains(PhoneTalk.PartName(Junkyard.Held(s))), "and he knows it on the next call", t.Said);
            var st0 = Junkyard.Held(s).heldUntil;
            Relations.Knock(s, yard.id, 0);
            var st = Relations.Find(s, yard.id) ;
            if (st == null) { Relations.Knock(s, yard.id, 1); st = Relations.Find(s, yard.id); }
            if (st != null) { st.points = 8; st.good = 6; }
            t = PmCall(yard.id);
            Check(Say(t, "yard.longer") && Junkyard.Held(s).heldUntil == st0 + 1 && !Offered(t, "yard.longer"), "[PIZZA] one more day, once", t.Said);
            Say(t, "yard.drop");
            Check(Junkyard.Held(s) == null, "and back on the shelf", t.Said);
            int m0 = s.money;
            Check(Say(t, "yard.pull") && Junkyard.Held(s) != null && Junkyard.Held(s).grade >= Junkyard.PullGoodGrade && s.money == m0, "[PIZZA] a good one is pulled and held, nothing paid", t.Said);
            Junkyard.DropHold(s);
            t = PmCall(yard.id);
            Check(!Offered(t, "yard.pull"), "one a week", Offers(t));
            // the paint shop
            var paint = Places.ById("paint");
            if (paint == null) return;
            PtCareer(5000);
            s = ptS;
            while (!ShopTalk.AnswersNow(s, paint)) LifeRules.SpendActivitySlot(s, LifeRules.ActErrand);
            HomeCalls.Tow(s, ptCar, paint.id);
            t = PmCall(paint.id);
            Check(t.car == ptCar && (t.Said.Contains("out front") || t.Said.Contains("your ")), "THE PAINT SHOP knows the car that stands there", t.Said);
            s.pendingParts.Add(new PendingPart { carId = ptCar.id, label = "Paint", stat = "paint", readyDay = s.day + 2, readySlot = 1, venue = CarWhere.VenuePaint, paintSkin = "x" });
            t = PmCall(paint.id);
            Check(t.Said.Contains("booth") && !Offered(t, "paint.soon"), "and the car in the booth", t.Said);
            Relations.Knock(s, paint.id, 1);
            st = Relations.Find(s, paint.id);
            if (st != null) { st.points = 8; st.good = 6; }
            t = PmCall(paint.id);
            int due = Duty.Ord(s.day + 2, 1);
            var job = s.pendingParts[s.pendingParts.Count - 1];
            Check(Say(t, "paint.soon") && Duty.Ord(job.readyDay, job.readySlot) == Duty.NowOrd(s) + 1 && Duty.NowOrd(s) + 1 < due, "[PIZZA] dry by the next block", t.Said + " | " + Offers(t));
        }

        /// <summary>The list itself: who is in it, and in what order.</summary>
        static void PmBook()
        {
            PmHired();
            var s = ptS;
            var l = Places.OnPhone(s);
            Check(l.Count > 0 && l[0].id == PhoneTalk.BossId, "Tony is the first number of somebody with a job");
            Check(l.All(p => !string.IsNullOrEmpty(p.phone) && p.kind != PlaceKind.Hidden) && l.Select(p => p.id).Distinct().Count() == l.Count && l.Select(p => p.phone).Distinct().Count() == l.Count, "every number is a number, and only once", string.Join(" ", l.Select(p => p.id)));
            foreach (var p in l)
            {
                Talk t = PhoneTalk.Has(p) ? PhoneTalk.Call(s, p) : null;
                if (p.kind == PlaceKind.Tow || p.kind == PlaceKind.Taxi) continue;
                Check(t != null, p.name + " talks", t != null ? t.node : "nothing");
            }
            // an older save has none of this
            var old = JsonUtility.FromJson<LifeState>("{\"saveVersion\":36,\"day\":40,\"money\":900,\"playerJob\":\"" + LifeRules.DeliveryJobName + "\",\"cars\":[{\"id\":\"a\",\"displayName\":\"A\"}],\"activeCar\":\"a\"}");
            LifeSimManager.Migrate(old);
            ptS = old;
            var o = PmCall(PhoneTalk.BossId);
            Check(o != null && old.extraShiftDay == 0 && (old.phone.facts == null || old.phone.facts.Count == 0) && !o.Said.Contains("{"), "A SAVE FROM PC142 has the new numbers too", o?.Said);
        }

        /// <summary>A few thousand calls at random to everybody: never a dead end, never more than six answers, never a brace.</summary>
        static void PmEveryCall()
        {
            var nodes = new HashSet<string>();
            var asked = new HashSet<string>();
            var bad = new List<string>();
            int calls = 0, longest = 0, longestAsk = 0, longestNote = 0, under = 0;
            string longSaid = "", longAsk = "", longNote = "", longUnder = "";
            var money = new HashSet<string> { "buyer.sell", "club.sign", "rival.out" };   // (giving up a series with a bet on it costs the bet)
            for (int g = 0; g < 220 && bad.Count < 8; g++)
            {
                PtCareer(Random.Range(0, 4) == 0 ? Random.Range(60, 500) : Random.Range(500, 12000), Random.value < 0.5f ? new[] { "ball_joint" } : new string[0]);
                var s = ptS;
                s.day = Random.Range(20, 200);
                s.slotIndex = Random.Range(0, LifeRules.SlotCount);
                s.jobFrom = Random.value < 0.8f ? 0 : s.jobFrom;
                if (Random.value < 0.1f) s.playerJob = "";
                s.mechSkill = Random.Range(0, 80); s.streetRep = Random.Range(0, 80); s.racingRep = Random.Range(0, 80);
                Relations.Knock(s, "mechanic", 0);
                s.relations.goodRun = Random.Range(0, 14);
                if (Random.value < 0.25f) { s.laidOff = true; s.layoffDay = s.day - Random.Range(0, 4); s.callBackDay = s.day + Random.Range(1, 6); s.callBackOffered = Random.value < 0.4f; }
                if (Random.value < 0.5f) ptCar.insCover = Insurance.Full;
                ptCar.fuel = Random.Range(2, 100);
                CarMarket.RefreshListings(s);
                Junkyard.RefreshStock(s);
                Places.Learn(s, Relations.NightShiftId, "test");
                if (s.streetRep > 30f) { s.blInvited = true; Blacklist.SeedBoard(s); }
                if (Random.value < 0.5f) { CarMarket.ListForSale(s, ptCar); if (s.carAds.Count > 0) { s.carAds[0].offerAmount = Mathf.RoundToInt(s.carAds[0].askPrice * Random.Range(0.5f, 1.1f)); s.carAds[0].offerDay = s.day; } }
                if (Random.value < 0.15f) s.cars.Remove(ptOther);
                foreach (var c in Clubs.All) { float r = Random.value; if (Random.value < 0.5f) Places.Learn(s, "club:" + c.id, "test"); if (r < 0.6f) Clubs.Invite(s, c, "test"); if (r < 0.35f && Clubs.JoinRefusal(s, c) == null) Clubs.Join(s, c); }
                foreach (var p in Places.OnPhone(s)) { Relations.Knock(s, p.id, 1); var st = Relations.Find(s, p.id); if (st != null) { st.points = Random.Range(-10, 11); st.good = Random.Range(0, 7); } }
                for (int c = 0; c < 26 && bad.Count < 8; c++)
                {
                    var list = Places.OnPhone(s).Where(PhoneTalk.Has).ToList();
                    if (list.Count == 0) break;
                    var place = list[Random.Range(0, list.Count)];
                    Talk t;
                    try { t = PhoneTalk.Call(s, place); }
                    catch (System.Exception e) { bad.Add("a call to " + place.id + " threw " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Split('\n')[0].Trim()); break; }
                    if (t == null) { bad.Add(place.id + " does not pick up"); break; }
                    calls++;
                    for (int step = 0; step < 16; step++)
                    {
                        nodes.Add(t.node);
                        List<TalkAnswer> l;
                        string said, note;
                        try { l = t.Answers(); said = t.Said; note = t.Note ?? ""; }
                        catch (System.Exception e) { bad.Add(t.node + " threw " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Split('\n')[0].Trim()); break; }
                        if (l.Count == 0 || l.Count > PhoneTalk.MaxAnswers) bad.Add(t.node + " has " + l.Count + " answers");
                        if (string.IsNullOrWhiteSpace(said) || said.Contains("{") || note.Contains("{") || said.Contains("  ") || said.Contains(" .") || said.Contains("..")) bad.Add(t.node + " says " + said + " / " + note);
                        if (said.Length > longest) { longest = said.Length; longSaid = said; }
                        if (note.Length > longestNote) { longestNote = note.Length; longNote = note; }
                        foreach (var a in l)
                        {
                            string w = PhoneTalk.Words(t, a), u = a.under?.Invoke(t) ?? "";
                            if (string.IsNullOrWhiteSpace(w) || w.Contains("{") || u.Contains("{")) bad.Add(t.node + "/" + a.key + ": " + w);
                            if (w.Length > longestAsk) { longestAsk = w.Length; longAsk = w; }
                            if (u.Length > under) { under = u.Length; longUnder = u; }
                        }
                        if (l.Count == 0) break;
                        var ch = l[Random.Range(0, l.Count)];
                        asked.Add(ch.key);
                        int cash = s.money, owes = ch.key == "dest" ? ShopTalk.BillOf(s, t.car) : 0;
                        if (owes > 0 && !(ch.under?.Invoke(t) ?? "").EndsWith(MenuKit.Money(owes))) bad.Add(t.node + "/dest does not say the shop's bill of " + owes);
                        bool on;
                        try { on = t.Choose(ch); }
                        catch (System.Exception e) { bad.Add(t.node + "/" + ch.key + " threw " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Split('\n')[0].Trim()); break; }
                        if (s.money != cash && !money.Contains(ch.key) && !(owes > 0 && s.money >= cash - owes)) bad.Add(t.node + "/" + ch.key + " moved money on the phone");
                        if (t.door != null) { t.door = null; break; }
                        if (!on) break;
                    }
                    if (s.cars.Count == 0) break;
                    if (Random.value < 0.35f) LifeRules.SpendActivitySlot(s, Random.value < 0.5f ? LifeRules.ActSleep : LifeRules.ActErrand);
                }
            }
            Check(bad.Count == 0, calls + " calls at random to everybody: always a way on, six answers at most, every word filled", bad.Count == 0 ? "ok" : string.Join(" | ", bad.Take(6)));
            var mine = PhoneTalk.Nodes.Select(x => x.id).Where(i => !i.StartsWith("shop.") && !i.StartsWith("ev.") && !i.StartsWith("order.") && i != "boss.nojob" && i != "buyer.gone"
                                                       && i != "parts.booked" && i != "parts.none" && i != "color.here" && i != "color.home" && i != "boss.offno").ToList();   // (nojob and gone answer a number that is out of the list by then; the parts' two come back from the parts pages, which this caller never opens: TestWorkOrder; the color's two from the paint page: TestColorOnThePhone; a second day off is asked for by name above, by chance once in a few hundred)
            var never = mine.Where(i => !nodes.Contains(i)).ToList();
            Check(never.Count == 0, "every moment of these calls was reached (" + mine.Count + ")", never.Count == 0 ? "all" : string.Join(" ", never));
            var keys = new HashSet<string>();
            foreach (var n in PhoneTalk.Nodes) if (!n.id.StartsWith("shop.") && !n.id.StartsWith("ev.") && !n.id.StartsWith("order.") && n.answers != null) foreach (var a in n.answers) keys.Add(a.key);
            Line("    answers never picked in these calls: " + string.Join(", ", keys.Where(k => !asked.Contains(k))));
            Line("    the longest line (" + longest + "): " + longSaid);
            Line("    the longest note (" + longestNote + "): " + longNote);
            Line("    the longest answer (" + longestAsk + "): " + longAsk);
            Line("    the longest second line (" + under + "): " + longUnder);
        }
    }
}
