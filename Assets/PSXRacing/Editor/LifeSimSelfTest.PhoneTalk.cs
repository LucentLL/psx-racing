using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE PHONE AS CONVERSATIONS (owner, 2026-12-24: "I had a car towed to the mechanic, called them, and they didn't
    /// acknowledge it or give an option to work on it"). The cause, then the whole path: the tow, the call, the call back at
    /// home and on the machine, every answer, the job done, the bill at pickup, money and standing, a save in the middle, an old
    /// save; the answers in brackets; every line of the table there and short enough.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        /// <summary>Where two saves differ first ("none").</summary>
        static string FirstDifference(string a, string b)
        {
            int i = 0;
            while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
            if (i == a.Length && i == b.Length) return "none";
            int from = Mathf.Max(0, i - 60);
            return a.Substring(from, Mathf.Min(110, a.Length - from)) + "  =>  " + b.Substring(from, Mathf.Min(110, b.Length - from));
        }

        static LifeState ptS;
        static OwnedCar ptCar, ptOther;
        static Place ptShop;

        /// <summary>A career with two cars, one of them with these faults (hidden), some money, nothing at the shop.</summary>
        static void PtCareer(int money, params string[] faults)
        {
            var s = LifeRules.SeedNewGame("PHONE", 30, LifeRules.DefaultJobIndex);
            s.money = money;
            s.day = 40;
            s.slotIndex = 1;
            s.jobFrom = Duty.Ord(400, 0);
            CarSpec spec = CarCatalog.All.First(c => !c.IsRaceCar && !c.IsRallyCar && c.origin == "jpn");
            s.cars.Clear();
            s.pendingParts.Clear();
            ptCar = CarMarket.MakeOwnedCar(s, spec, 90, 5000f, spec.price);
            if (!s.cars.Contains(ptCar)) s.cars.Add(ptCar);
            ptOther = CarMarket.MakeOwnedCar(s, spec, 90, 5000f, spec.price);
            if (!s.cars.Contains(ptOther)) s.cars.Add(ptOther);
            foreach (var c in s.cars)
            {
                c.faults.Clear();
                c.engine = c.tires = c.coolant = 95f;
                c.fuel = 80f;
                c.insCover = Insurance.Liability;
            }
            foreach (var id in faults)
            {
                var f = FaultCatalog.MakeById(id, "jpn");
                if (f == null) { Check(false, "the catalog has " + id); continue; }
                f.hidden = true;
                ptCar.faults.Add(f);
            }
            s.activeCar = ptCar.id;
            ptS = s;
            ptShop = Places.ById("mechanic");
            Relations.NowOverride = s;
            ShopTalk.FullDayOverride = 0;
            ShopTalk.Ringing = null;
            ShopTalk.lastNews = null;
            ShopTalk.lastBill = null;
            HomeCalls.TaxiVisitOrd = -1;
            Town.TownReturn.Clear();
        }

        static ShopCase PtCase => ShopTalk.CaseOf(ptS, ptCar);

        /// <summary>The player says this; false when it is not on the page.</summary>
        static bool Say(Talk t, string key)
        {
            foreach (var a in t.Answers()) if (a.key == key) { t.Choose(a); return true; }
            return false;
        }
        static bool Offered(Talk t, string key) => t.Answers().Exists(a => a.key == key);
        static string Offers(Talk t) => t.node + ": " + string.Join(", ", t.Answers().Select(a => a.key));

        /// <summary>Blocks go by (asleep = the player is at home when they end).</summary>
        static int PtWait(System.Func<bool> until, bool home, int max = 40)
        {
            int n = 0;
            while (!until() && n < max) { LifeRules.SpendActivitySlot(ptS, home ? LifeRules.ActSleep : LifeRules.ActWork); n++; }   // (away: at work, where he does not hear it - with the phone on him an errand is no longer away)
            return n;
        }

        static void PtShowAll() { foreach (var f in ptCar.faults) f.hidden = false; }

        static void TestPhoneTalk()
        {
            // a line of capitals written as a sentence keeps its names (the diary, the refusal lines)
            foreach (var (caps, said) in new[] {
                ("AN INVITATION FROM THE JAPANESE CLUB", "an invitation from the Japanese Club"), ("JAPANESE-BUILT", "Japanese-built"), ("1979 OR OLDER", "1979 or older"),
                ("FRONT DRIVE CUP", "Front Drive Cup"), ("US 74 BIG BLOCK NIGHT", "US 74 Big Block Night"), ("FF · MAX 200 HP", "FF · max 200 hp"), ("FUTURE MEET - WRONG CAR", "future meet - wrong car"),
                ("I-277 MIDNIGHT", "I-277 Midnight"), ("Y2K RUN", "Y2K Run"), (CarWhere.MechanicName, "Delmar Auto") })
                Check(PhoneTalk.Sentence(caps) == said, "\"" + caps + "\" is written \"" + said + "\"", PhoneTalk.Sentence(caps));
            Line("the phone as conversations (v36): the towed car, the call back, the answers, the bill:");
            bool onWas = ShopTalk.On, relWas = Relations.On;
            int taxiWas = HomeCalls.TaxiVisitOrd;
            var rnd = Random.state;
            var nowWas = Relations.NowOverride;
            try
            {
                Random.InitState(1224);
                Relations.On = true;
                PtCause();
                ShopTalk.On = true;
                PtWholePath();
                PtMachine();
                PtAnswers();
                PtWhatever();
                PtNoAnswer();
                PtBring();
                PtTags();
                PtClosed();
                PtClaim();
                PtEngine();
                PtDealer();
                PtOldSave();
                PtTexts();
                PtEveryScreen();
            }
            finally
            {
                ShopTalk.On = onWas;
                Relations.On = relWas;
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

        /// <summary>Why they did not acknowledge it: what the old page looked at, after his tow.</summary>
        static void PtCause()
        {
            ShopTalk.On = false;
            PtCareer(3000, "ball_joint");
            Check(HomeCalls.Tow(ptS, ptCar, "mechanic") == null && ptCar.standAt == "mechanic", "THE CAUSE: the tow does put the car at the mechanic's");
            Check(ptS.ActiveCar == ptOther, "the keys go to another car, and the old page asked only about the car being driven", ptS.ActiveCar?.id);
            PtShowAll();
            string no = LifeRules.OrderRepair(ptS, ptCar, ptCar.faults[0], FaultCatalog.Venue.Mechanic);
            Check(no != null, "and every job on it is refused from home, so there was nothing it could have offered", no);
            Check(PtCase == null, "OLD: nobody at the shop has a word about it");
        }

        static void PtWholePath()
        {
            PtCareer(6000, "ball_joint", "alternator", "exhaust_rust");
            var s = ptS;
            int m0 = s.money;
            Check(HomeCalls.Tow(s, ptCar, "mechanic") == null, "NEW: towed to the mechanic");
            int fee = m0 - s.money;
            Check(PtCase != null && PtCase.state == ShopTalk.Here && PtCase.place == "mechanic", "the shop knows it is there");
            int rank = ShopTalk.CardState(s, ptShop, out string card, out var about);
            Check(rank >= 50 && about == ptCar && card.Contains("NO ORDERS"), "their card says so before the call", card);
            Check(CarWhere.ReadyLabel(s, ptCar) == "NO ORDERS YET", "and so does MY CARS", CarWhere.ReadyLabel(s, ptCar));

            var t = PhoneTalk.Call(s, ptShop);
            Check(t.node == "shop.here" && t.car == ptCar && t.Said.Contains(PhoneTalk.CarWord(ptCar)), "they pick up and name the car", t.Said);
            Check(Offered(t, "look") && Offered(t, "whatever") && Offered(t, "asis"), "look it over / whatever it needs / leave it", Offers(t));
            Check(Say(t, "look") && PtCase.state == ShopTalk.Looking && PtCase.due > Duty.NowOrd(s), "LOOK IT OVER: they will call", t.Said);
            Check(s.money == m0 - fee, "nothing is paid for it");
            Check(PhoneTalk.Call(s, ptShop).node == "shop.looking", "calling again: it is next in line");

            // ---- save and load in the middle ----
            string json = JsonUtility.ToJson(s);
            var back = JsonUtility.FromJson<LifeState>(json);
            LifeSimManager.Migrate(back);
            Check(JsonUtility.ToJson(back) == json, "a save in the middle comes back the same");
            ptS = s = back; Relations.NowOverride = s;
            ptCar = s.FindCar(ptCar.id); ptOther = s.FindCar(ptOther.id);

            foreach (var f in ptCar.faults) f.hidden = f.id == "exhaust_rust";   // (what they find rolls; the two that matter are found here, the rust is seen or not)
            int n = PtWait(() => PtCase.state != ShopTalk.Looking, true);
            Check(PtCase.state == ShopTalk.Estimate && n <= 2, "they looked and have an estimate, a block or two later", n);
            var ring = ShopTalk.Ringing;
            Check(ring != null && ring.kind == ShopTalk.MsgEstimate && ring.carId == ptCar.id, "the player is at home: THE PHONE RINGS");
            Check(ShopTalk.CardState(s, ptShop, out card, out _) == 90 && card.StartsWith("ESTIMATE READY"), "the card: ESTIMATE READY", card);
            t = PhoneTalk.PickUp(s, ring);
            Check(t != null && t.node == "shop.estimate" && ShopTalk.Unheard(s) == 0, "picked up: the estimate, nothing left on the machine");
            Check(t.Said.Contains("ball joint") && t.Said.IndexOf("ball joint", System.StringComparison.OrdinalIgnoreCase) < (t.Said.Contains("alternator") ? t.Said.IndexOf("alternator") : 999),
                  "they say what they found, the dangerous thing first", t.Said);
            Check(PtCase.jobs.Count >= 2 && PtCase.jobs[0] == "f:ball_joint" && ShopTalk.Urgent(ptCar, "f:ball_joint") && !ShopTalk.Urgent(ptCar, "f:exhaust_rust"), "the work order, most urgent first", string.Join(" ", PtCase.jobs));
            Check(Offered(t, "all") && Offered(t, "urgent") && Offered(t, "much") && Offered(t, "whatever") && Offered(t, "asis.estimate"), "all / only the urgent / how much / whatever / as it is", Offers(t));

            // ---- the prices are the counter's ----
            Say(t, "much");
            int want = 0;
            foreach (var j in PtCase.jobs)
            {
                int q = FaultCatalog.GetQuote(s, ptCar, ptCar.faults.Find(f => "f:" + f.id == j), FaultCatalog.Venue.Mechanic).price;
                Check(ShopTalk.JobPrice(s, PtCase, j) == q, "the price of " + j + " is the counter's own", q);
                want += q;
            }
            Check(PtCase.priced && t.Said.Contains(MenuKit.Money(want)) && Offered(t, "pick"), "HOW MUCH IS EACH: said, with the total, and now one can pick", t.Said);

            // ---- all of it ----
            int cash = s.money;
            Check(Say(t, "all") && t.node == "shop.ordered" && PtCase.state == ShopTalk.Working, "GO AHEAD: ordered", t.Said);
            Check(s.money == cash && ShopTalk.BillOf(s, ptCar) == want && t.Said.Contains(MenuKit.Money(want)), "nothing is taken now; the bill is said", MenuKit.Money(ShopTalk.BillOf(s, ptCar)));
            var job = CarWhere.AwayJob(s, ptCar);
            Check(job != null && job.venue == CarWhere.VenueMechanic, "the car is in the workshop, a job like any other", CarWhere.ReadyLabel(s, ptCar));
            Check(PhoneTalk.Call(s, ptShop).node == "shop.working", "calling again: it is on the lift");

            json = JsonUtility.ToJson(s);
            back = JsonUtility.FromJson<LifeState>(json);
            LifeSimManager.Migrate(back);
            Check(JsonUtility.ToJson(back) == json && ShopTalk.BillOf(back, back.FindCar(ptCar.id)) == want, "saved with the job under way: the bill is still owed");

            PtWait(() => PtCase.state != ShopTalk.Working, true);
            Check(PtCase.state == ShopTalk.Ready && ShopTalk.Ringing != null && ShopTalk.Ringing.kind == ShopTalk.MsgReady, "the work is done and they call");
            Check(!ptCar.faults.Exists(f => f.id == "ball_joint" || f.id == "alternator"), "both faults are off the car");
            Check(CarWhere.ReadyLabel(s, ptCar).Contains(MenuKit.Money(want)), "MY CARS: ready, and what it costs", CarWhere.ReadyLabel(s, ptCar));
            t = PhoneTalk.PickUp(s, ShopTalk.Ringing);
            Check(t.node == "shop.ready" && t.Said.Contains(MenuKit.Money(want)) && Offered(t, "cab") && Offered(t, "towhome"), "it is ready: a cab, a truck, later", Offers(t));

            // ---- collected: paid ----
            Check(HomeCalls.TaxiToPlace(s, ptShop, "service") == null, "a cab there");
            cash = s.money;
            Check(HomeCalls.CollectAndDriveHome(s, ptCar) == null && s.money == cash - want, "driven home: the bill is paid then", MenuKit.Money(cash - s.money));
            Check(PtCase == null && !CarWhere.Away(s, ptCar) && ShopTalk.lastBill != null, "the case is closed, the car is home", ShopTalk.lastBill);
            var count = ShopTalk.CountOf(s, "mechanic");
            Check(count != null && count.jobs >= 2 && count.spent == want && count.paidLate == 0, "they remember the jobs and that they were paid", count == null ? "none" : count.jobs + " jobs");
        }

        static void PtMachine()
        {
            PtCareer(6000, "ball_joint", "alternator");
            HomeCalls.Tow(ptS, ptCar, "mechanic");
            Say(PhoneTalk.Call(ptS, ptShop), "look");
            PtShowAll();
            PtWait(() => PtCase.state != ShopTalk.Looking, false);   // out all day
            Check(ShopTalk.Ringing == null && ShopTalk.Unheard(ptS) == 1 && ShopTalk.lastNews != null, "NOBODY HOME: it is on the answering machine", ShopTalk.lastNews);
            var m = ShopTalk.UnheardOf(ptS)[0];
            string words = PhoneTalk.MessageText(ptS, m);
            Check(words.Contains("ball joint") && !words.Contains("{"), "the tape says what they found", words);
            var back = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(ptS));
            Check(ShopTalk.Unheard(back) == 1 && PhoneTalk.MessageText(back, ShopTalk.UnheardOf(back)[0]) == words, "a message is saved with the game");
            while (!ShopTalk.AnswersNow(ptS, ptShop)) LifeRules.SpendActivitySlot(ptS, LifeRules.ActSleep);
            var t = PhoneTalk.Call(ptS, ptShop, ptCar);
            Check(t.node == "shop.estimate" && Say(t, "urgent") && PtCase.state == ShopTalk.Working, "called back: ONLY WHAT CAN'T WAIT is ordered", t.Said);
            Check(ptS.pendingParts.Exists(j => j.faultId == "ball_joint") && !ptS.pendingParts.Exists(j => j.faultId == "alternator") && ShopTalk.Unheard(ptS) == 0,
                  "the ball joint and nothing else, and the message is dealt with");
        }

        /// <summary>To the estimate with these faults known, a shop that is open, and the player on the line.</summary>
        static Talk PtEstimate(int money, params string[] faults)
        {
            PtCareer(money, faults);
            HomeCalls.Tow(ptS, ptCar, "mechanic");
            ptS.money = money;
            ShopTalk.StartLook(ptS, ptCar, ptShop, false);
            PtShowAll();
            ShopTalk.Look(ptS, PtCase);
            return PhoneTalk.Call(ptS, ptShop, ptCar);
        }

        static void PtAnswers()
        {
            // ---- pick ----
            var t = PtEstimate(6000, "ball_joint", "alternator", "exhaust_rust");
            Say(t, "much");
            Check(Say(t, "pick") && t.Answers().Count == 4, "LET ME PICK: one row a job, and DO THE ONES ON THE LIST", Offers(t));
            t.Choose(t.Answers()[1]);
            Check(PtCase.leftOut.Count == 1 && t.Answers()[1].under(t) == "NO", "a press takes one off", PhoneTalk.Words(t, t.Answers()[1]));
            int want = ShopTalk.Total(ptS, PtCase, ShopTalk.Listed(PtCase));
            Check(Say(t, "pick.done") && ShopTalk.BillOf(ptS, ptCar) == want && ptS.pendingParts.Count(j => j.carId == ptCar.id) == 2, "the other two are ordered", MenuKit.Money(want));

            // ---- as it is ----
            t = PtEstimate(6000, "ball_joint");
            int fee = Inspection.ProCost(ptCar, Inspection.Pro.Mechanic);
            Check(ShopTalk.BillOf(ptS, ptCar) == fee, "looked at and not answered: the look is what they would charge", MenuKit.Money(fee));
            Check(Say(t, "asis.estimate") && PtCase.state == ShopTalk.Ready && ShopTalk.BillOf(ptS, ptCar) == fee, "I'LL PICK IT UP AS IT IS: the counter's inspection price, once", t.Said);
            int cash = ptS.money;
            Check(HomeCalls.Tow(ptS, ptCar, "") == null && ptS.money == cash - fee - HomeCalls.TowFee && !CarWhere.Away(ptS, ptCar), "fetched by the truck: the look and the truck are paid", MenuKit.Money(cash - ptS.money));

            // ---- nothing found ----
            t = PtEstimate(6000);
            Check(ShopTalk.Listed(PtCase).Count == 0 && t.Answers().Count >= 1 && !Offered(t, "whatever") && t.Said.Length > 10, "nothing wrong with it: they say so", t.Said);

            // ---- a lot of jobs: the list turns ----
            t = PtEstimate(60000, "ball_joint", "alternator", "exhaust_rust", "strut_wear", "rotor_warp", "spark_plugs", "ps_leak");
            Say(t, "much");
            Say(t, "pick");
            var seen = new HashSet<string>();
            for (int i = 0; i < 4; i++) { foreach (var a in t.Answers()) if (a.key == "job") seen.Add(PhoneTalk.Words(t, a)); Say(t, "pick.more"); }
            Check(PtCase.jobs.Count >= 7 && seen.Count == PtCase.jobs.Count && t.Answers().Count <= PhoneTalk.MaxAnswers, "seven jobs: MORE turns to the rest", seen.Count + " of " + PtCase.jobs.Count);

            // ---- not enough money ----
            t = PtEstimate(200, "ball_joint", "exhaust_rust");
            Check(ShopTalk.Total(ptS, PtCase, PtCase.jobs) > 200 && Say(t, "all") && t.node == "shop.short" && PtCase.state == ShopTalk.Estimate && ptS.pendingParts.Count == 0,
                  "not enough in hand: they do not start on a promise", t.Said);
            Check(t.Answers().Count >= 2 && t.Answers().Count <= 6, "and there is a way on", Offers(t));
            ShopTalk.CountPaid(ptS, "mechanic", 5, 2000, true);
            t = PhoneTalk.Call(ptS, ptShop, ptCar);
            Check(Say(t, "all") && t.node == "shop.ordered", "a regular is good for it");
            want = ShopTalk.BillOf(ptS, ptCar);
            PtWait(() => CarWhere.AwayJob(ptS, ptCar) == null, true);
            ptS.money = 100;
            int points = Relations.Points(ptS, "mechanic");
            HomeCalls.TaxiVisitOrd = -1;
            ptS.money += HomeCalls.TowFee;
            Check(HomeCalls.Tow(ptS, ptCar, "") == null && ptS.money >= 0, "fetched without the money for it: never below zero", MenuKit.Money(ptS.money));
            Check(ShopTalk.CountOf(ptS, "mechanic").paidLate == 1 && Relations.Points(ptS, "mechanic") == points + ShopTalk.LatePoints && !ShopTalk.Regular(ptS, ptShop),
                  "the rest is on a payment plan, the standing drops, no regular any more", ShopTalk.lastBill);
        }

        static void PtWhatever()
        {
            foreach (int level in new[] { 0, 2, 4 })
            {
                PtCareer(8000, "ball_joint", "alternator", "exhaust_rust");
                int pts = level == 0 ? -10 : level == 4 ? 10 : 0;
                Relations.Knock(ptS, "mechanic", pts);
                if (level == 4) { var st = Relations.Find(ptS, "mechanic"); if (st != null) st.points = 10; }
                HomeCalls.Tow(ptS, ptCar, "mechanic");
                Check(Relations.Level(ptS, "mechanic") == level || Relations.Find(ptS, "mechanic") == null, "standing " + Relations.LevelNames[level], Relations.LevelName(ptS, "mechanic"));
                Check(Say(PhoneTalk.Call(ptS, ptShop), "whatever") && PtCase.blank, "DO WHATEVER YOU NEED TO DO (" + Relations.LevelNames[level] + ")");
                PtShowAll();
                int cash = ptS.money;
                PtWait(() => PtCase.state != ShopTalk.Looking, true);
                Check(PtCase.state == ShopTalk.Working && ptS.money == cash && ShopTalk.Ringing != null && ShopTalk.Ringing.kind == ShopTalk.MsgBlank,
                      "they start on their own and call to say so", PhoneTalk.MessageText(ptS, ShopTalk.UnheardOf(ptS).FirstOrDefault() ?? new PhoneMessage()));
                bool ball = ptS.pendingParts.Exists(j => j.faultId == "ball_joint"), rust = ptS.pendingParts.Exists(j => j.faultId == "exhaust_rust");
                int bill = ShopTalk.BillOf(ptS, ptCar);
                if (level == 0) { Check(ball && rust && PtCase.padding.Count > 0, "a shop with a grudge does all of it and more", MenuKit.Money(bill) + ", extra: " + string.Join(" ", PtCase.padding)); ptGrudge = bill; }
                else if (level == 4) Check(ball && !rust && PtCase.padding.Count == 0 && bill < ptGrudge, "one that trusts you does what matters", MenuKit.Money(bill) + " against " + MenuKit.Money(ptGrudge));
                else Check(ball && !rust && bill < ptGrudge, "one that does not know you: the list without its looks", MenuKit.Money(bill));
            }
        }
        static int ptGrudge;

        static void PtNoAnswer()
        {
            PtCareer(3000, "ball_joint");
            HomeCalls.Tow(ptS, ptCar, "mechanic");
            int n = PtWait(() => ShopTalk.Unheard(ptS) > 0, false, 12);
            Check(n >= ShopTalk.NudgeBlocks && n < 9 && ShopTalk.UnheardOf(ptS)[0].kind == ShopTalk.MsgOrders, "nobody called them: after a while THEY call and ask", n + " blocks");
            PtWait(() => false, false, 12);
            Check(ShopTalk.Unheard(ptS) == 1, "once");
            Check(HomeCalls.Tow(ptS, ptCar, "") == null && PtCase == null && ShopTalk.Unheard(ptS) == 0, "fetched: the case and its message are gone");
        }

        static void PtBring()
        {
            // ---- "I'm bringing one in", with the truck ----
            PtCareer(6000, "ball_joint");
            var t = PhoneTalk.Call(ptS, ptShop);
            Check(t.node == "shop.hello" && Say(t, "bring") && t.node == "shop.which", "I WANT TO BRING A CAR IN: which one", t.Said);
            Check(t.Answers().Count == 3, "both cars at home, and NEVER MIND", Offers(t));
            Check(t.Answers().Select(a => PhoneTalk.Words(t, a)).Distinct().Count() == 3, "and the two read differently, though they are the same model", Offers(t));
            t.Choose(t.Answers().First(a => a.key == "car" && PhoneTalk.Words(t, a).Contains(PhoneTalk.CarWord(ptCar))));
            t.car = ptCar;   // (both are the same model here)
            Check(t.node == "shop.what" && Say(t, "lookover") && t.node == "shop.how" && Say(t, "truck") && t.door == "tow", "look it over, the truck brings it", t.Said);
            Check(PtCase != null && PtCase.state == ShopTalk.Expected && ShopTalk.CardState(ptS, ptShop, out string card, out _) == 20, "they expect it");
            Check(HomeCalls.Tow(ptS, ptCar, "mechanic") == null && PtCase != null && PtCase.state == ShopTalk.Looking, "it arrives and goes straight on the lift: they were told what it is for", PtCase?.state);
            // ---- and not coming after all ----
            PtCareer(6000, "ball_joint");
            ShopTalk.Expect(ptS, ptCar, ptShop, "", false);
            t = PhoneTalk.Call(ptS, ptShop, ptCar);
            Check(t.node == "shop.expected" && Say(t, "notcoming") && PtCase == null, "NOT BRINGING IT AFTER ALL: forgotten", t.Said);
            ShopTalk.Expect(ptS, ptCar, ptShop, "", false);
            PtWait(() => PtCase == null, false, 60);
            Check(PtCase == null, "a car that never came is forgotten by itself");
            // ---- driven there and left ----
            PtCareer(6000, "ball_joint");
            ShopTalk.Expect(ptS, ptCar, ptShop, "", true);
            Town.TownReturn.Pending = true;
            Town.TownReturn.VenueName = CarWhere.MechanicName;
            Town.TownReturn.CarId = ptCar.id;
            Check(HomeCalls.LeaveAndCabHome(ptS, ptCar, ptShop) == null && PtCase != null && PtCase.state >= ShopTalk.Looking && PtCase.blank && ptCar.standAt == "mechanic", "driven there and left: the same", PtCase?.state);
        }

        static void PtTags()
        {
            // nobody has anything: no answer in brackets but the money's
            PtCareer(6000, "ball_joint");
            ptS.mechSkill = 10f; ptS.streetRep = 0f; ptS.racingRep = 0f;
            HomeCalls.Tow(ptS, ptCar, "mechanic");
            var t = PhoneTalk.Call(ptS, ptShop);
            Check(t.Answers().TrueForAll(a => a.tag == null || a.tag == PhoneTalk.Cash), "a stranger gets no answer in brackets but [CASH]", Offers(t));

            // [MECHANIC]: what the car does, and they look there first
            ptS.mechSkill = 40f;
            Check(Offered(t, "hint"), "[MECHANIC] shows when he knows cars", Offers(t));
            string words = PhoneTalk.Words(t, t.Answers().Find(a => a.key == "hint"));
            Check(!words.ToLowerInvariant().Contains("ball joint") && !words.Contains("{"), "it says what the car does, never the part", words);
            Say(t, "hint");
            Check(PtCase.hint == "ball_joint" && PtCase.state == ShopTalk.Looking, "they start there");
            int found = 0;
            for (int i = 0; i < 20; i++)
            {
                ptCar.faults[0].hidden = true;
                Inspection.ProLook(ptS, ptCar, Inspection.Pro.Mechanic, PtCase.hint);
                if (!ptCar.faults[0].hidden) found++;
            }
            Check(found == 20, "and find it every time", found + " of 20");

            // [MECHANIC]: the bill cannot be padded
            PtCareer(6000, "ball_joint");
            Relations.Knock(ptS, "mechanic", -10);
            HomeCalls.Tow(ptS, ptCar, "mechanic");
            ShopTalk.StartLook(ptS, ptCar, ptShop, false);
            PtShowAll();
            ShopTalk.Look(ptS, PtCase);
            ptS.mechSkill = 10f;
            t = PhoneTalk.Call(ptS, ptShop);
            Check(PtCase.padding.Count > 0 && !Offered(t, "strike"), "a shop that does not like you pads the list; who knows nothing about cars is not told", string.Join(" ", PtCase.padding));
            ptS.mechSkill = 40f;
            t = PhoneTalk.Call(ptS, ptShop);
            int before = ShopTalk.Listed(PtCase).Count;
            Check(Offered(t, "strike") && Say(t, "strike") && ShopTalk.Listed(PtCase).Count == before - PtCase.padding.Count, "[MECHANIC] IT DOESN'T NEED THAT: off the list", t.Said);

            // [PIZZA]: up the line; [CASH]: the same for money; one favor a visit
            t = PtEstimate(9000, "ball_joint", "trans_slip");
            var st = Relations.Find(ptS, "mechanic");
            if (st == null) { Relations.Knock(ptS, "mechanic", 1); st = Relations.Find(ptS, "mechanic"); }
            st.points = 5; st.good = 3;
            ShopTalk.CountPaid(ptS, "mechanic", 4, 1500, true);
            Say(t, "all");
            Check(Offered(t, "rush.pizza") && Offered(t, "rush.cash") && Offered(t, "price"), "[PIZZA], [CASH] and [REGULAR] on an order", Offers(t));
            int ready = Duty.Ord(CarWhere.AwayJob(ptS, ptCar).readyDay, CarWhere.AwayJob(ptS, ptCar).readySlot), bill = ShopTalk.BillOf(ptS, ptCar);
            Say(t, "rush.pizza");
            var job = CarWhere.AwayJob(ptS, ptCar);
            Check(Duty.Ord(job.readyDay, job.readySlot) < ready && ShopTalk.BillOf(ptS, ptCar) == bill, "[PIZZA] MOVE ME UP: ready sooner, nothing on the bill", t.Said);
            Check(!Offered(t, "price") && !Offered(t, "rush.pizza"), "one favor a visit", Offers(t));

            t = PtEstimate(9000, "ball_joint", "trans_slip");
            ShopTalk.CountPaid(ptS, "mechanic", 4, 1500, true);
            Say(t, "all");
            bill = ShopTalk.BillOf(ptS, ptCar);
            job = CarWhere.AwayJob(ptS, ptCar);
            ready = Duty.Ord(job.readyDay, job.readySlot);
            Say(t, "price");
            int cut = bill - ShopTalk.BillOf(ptS, ptCar);
            Check(cut > 0 && cut >= bill * 0.08f && cut <= bill * 0.12f, "[REGULAR] HOW ABOUT A BREAK: a tenth off", MenuKit.Money(cut) + " of " + MenuKit.Money(bill));
            int rush = ShopTalk.RushPrice(PtCase);
            Check(Say(t, "rush.cash") && ShopTalk.BillOf(ptS, ptCar) == bill - cut + rush && Duty.Ord(CarWhere.AwayJob(ptS, ptCar).readyDay, CarWhere.AwayJob(ptS, ptCar).readySlot) < ready,
                  "[CASH] still counts beside it: sooner, on the bill", MenuKit.Money(rush));
            Check(!Offered(t, "rush.cash"), "once");

            // [TRACK]: over every bolt
            t = PtEstimate(9000, "ball_joint");
            ptS.racingRep = 40f;
            var late = FaultCatalog.MakeById("alternator", "jpn");
            late.hidden = true;
            ptCar.faults.Add(late);
            Say(t, "all.one");
            Check(Offered(t, "track") && Say(t, "track") && PtCase.thorough, "[TRACK] GO OVER IT LIKE IT'S YOURS", t.Said);
            PtWait(() => PtCase.state != ShopTalk.Working, true);
            Check(!late.hidden && PtCase.state == ShopTalk.Estimate && ShopTalk.Ringing != null && ShopTalk.Ringing.kind == ShopTalk.MsgMore, "they found what the look had missed, and call about it", ShopTalk.Ringing?.kind);
            bill = ShopTalk.BillOf(PtCase);
            t = PhoneTalk.PickUp(ptS, ShopTalk.Ringing);
            Say(t, "asis.estimate");
            Check(ShopTalk.BillOf(ptS, ptCar) == bill && bill > 0, "leaving that: no look on the bill, the first job still is", MenuKit.Money(bill));

            // [STREET]: the word about the Night Shift, and the late night there
            PtCareer(6000, "ball_joint");
            ptS.streetRep = 60f;
            t = PhoneTalk.Call(ptS, ptShop);
            Check(!Places.Learned(ptS, Relations.NightShiftId) && Offered(t, "street") && Say(t, "street") && Places.Learned(ptS, Relations.NightShiftId), "[STREET] WHO DO THE STREET CARS GO TO: the Night Shift's number", t.Said);
            Check(!Offered(t, "street"), "asked once");
            var night = Places.ById(Relations.NightShiftId);
            if (night != null && HomeCalls.Tow(ptS, ptCar, night.id) == null)
            {
                PtShowAll();
                ptCar.faults.Add(FaultCatalog.MakeById("trans_slip", "jpn"));
                PtShowAll();
                while (!ShopTalk.AnswersNow(ptS, night)) LifeRules.SpendActivitySlot(ptS, LifeRules.ActErrand);
                ShopTalk.StartLook(ptS, ptCar, night, false);
                ShopTalk.Look(ptS, PtCase);
                t = PhoneTalk.Call(ptS, night, ptCar);
                Check(Say(t, "all") || Say(t, "all.one"), "work ordered at the Night Shift", Offers(t));
                Check(Offered(t, "rush.street") && Say(t, "rush.street"), "[STREET] STAY LATE", t.Said);
            }
            else Check(false, "the Night Shift takes a car in");
        }

        static void PtClosed()
        {
            PtCareer(6000, "ball_joint");
            HomeCalls.Tow(ptS, ptCar, "mechanic");
            ptS.slotIndex = 5;
            var t = PhoneTalk.Call(ptS, ptShop);
            Check(t.machine && t.Said.Contains("closed") && t.node == "shop.here", "AT NIGHT their machine answers", t.Said);
            Check(t.Answers().TrueForAll(a => !a.live) && Offered(t, "look"), "it takes a message, it does not haggle", Offers(t));
            Say(t, "look");
            Check(PtCase.state == ShopTalk.Looking && t.Told, "the message does the same as saying it", t.Said);
            PtWait(() => PtCase.state != ShopTalk.Looking, true);
            Check(PtCase.state == ShopTalk.Estimate && ptS.slotIndex >= 1 && ptS.slotIndex <= 4, "they looked in the morning", ptS.slotIndex);
            // a full day
            PtCareer(6000, "ball_joint");
            HomeCalls.Tow(ptS, ptCar, "mechanic");
            ShopTalk.FullDayOverride = -1;
            foreach (var where in new[] { "mechanic", "dealer", Relations.NightShiftId })
            {
                int full = 0;
                for (int d = 1; d <= 120; d++) { ptS.day = d; if (ShopTalk.FullDay(ptS, Places.ById(where))) full++; }
                Check(full >= 15 && full <= 45, where + " is full about one day in " + ShopTalk.FullDayOneIn, full + " of 120");
            }
            ptS.day = 40;
            ShopTalk.FullDayOverride = 1;
            t = PhoneTalk.Call(ptS, ptShop);
            Say(t, "look");
            Check(t.node == "shop.full" && Offered(t, "tomorrow") && Offered(t, "looknow.cash"), "FULL TODAY: tomorrow, or [CASH]", Offers(t));
            var c = PtCase;
            Say(t, "looknow.cash");
            Check(c.state == ShopTalk.Estimate && ShopTalk.BillOf(c) == ShopTalk.LookNowCash, "[CASH]: they walk out there while you hold", t.Said);
            PtCareer(6000, "ball_joint");
            HomeCalls.Tow(ptS, ptCar, "mechanic");
            ShopTalk.FullDayOverride = 1;
            t = PhoneTalk.Call(ptS, ptShop);
            Say(t, "look"); Say(t, "tomorrow");
            Check(PtCase.due / LifeRules.SlotCount == ptS.day + 1, "TOMORROW IS FINE: tomorrow", PhoneTalk.WhenSay(ptS, PtCase.due));
        }

        static void PtClaim()
        {
            if (!Insurance.On) return;
            var t = PtEstimate(9000, "ball_joint", "strut_wear");
            ptCar.insCover = Insurance.Full;
            var hit = ptCar.faults.Find(f => f.id == "strut_wear");
            hit.cause = FaultCause.Impact; hit.hitId = 7;
            hit.cost = 1500;
            t = PhoneTalk.Call(ptS, ptShop, ptCar);
            bool can = ShopTalk.ClaimOffered(ptS, PtCase);
            Check(can && Offered(t, "claim"), "crash damage and full cover: it can go on the insurance", Offers(t));
            if (!can) return;
            int full = ShopTalk.Total(ptS, PtCase, PtCase.jobs);
            Say(t, "claim");
            int mine = ShopTalk.Total(ptS, PtCase, PtCase.jobs), cash = ptS.money;
            Check(mine < full, "my share is less than the whole", MenuKit.Money(mine) + " of " + MenuKit.Money(full));
            Say(t, "all");
            Check(ptS.money == cash && ShopTalk.BillOf(ptS, ptCar) == mine, "ordered: the insurer's part is off the bill, no money moved", MenuKit.Money(ShopTalk.BillOf(ptS, ptCar)));
        }

        static void PtEngine()
        {
            PtCareer(20000, "alternator");
            ptCar.engineBlown = true;
            ptCar.engine = 0f;
            HomeCalls.Tow(ptS, ptCar, "mechanic");
            ShopTalk.StartLook(ptS, ptCar, ptShop, false);
            PtShowAll();
            ShopTalk.Look(ptS, PtCase);
            var t = PhoneTalk.Call(ptS, ptShop, ptCar);
            Check(t.node == "shop.engine" && Offered(t, "rebuild") && Offered(t, "swap") && Offered(t, "much"), "A BLOWN ENGINE: rebuild or a used one", t.Said);
            int price = LifeRules.EngineJobPrice(ptCar, LifeRules.JobSwap);
            Say(t, "much");
            Check(t.Said.Contains(MenuKit.Money(price)), "both prices said, the counter's own", t.Said);
            Say(t, "swap");
            if (t.node == "shop.estimate") Say(t, "all");
            Check(PtCase.state == ShopTalk.Working && ptS.pendingParts.Exists(j => j.carId == ptCar.id && j.IsEngineJob) && ShopTalk.BillOf(ptS, ptCar) >= price, "a used one goes in, on the bill", MenuKit.Money(ShopTalk.BillOf(ptS, ptCar)));
            PtWait(() => PtCase.state != ShopTalk.Working, true, 60);
            Check(!ptCar.engineBlown && PtCase.state == ShopTalk.Ready, "and the car runs");
        }

        static void PtDealer()
        {
            PtCareer(9000, "alternator");
            var dealer = Places.ById("dealer");
            Check(dealer != null && HomeCalls.Tow(ptS, ptCar, dealer.id) == null && PtCase != null && PtCase.place == dealer.id, "THE DEALER takes one in the same way");
            var t = PhoneTalk.Call(ptS, dealer);
            Check(t.node == "shop.here" && Say(t, "look"), "and looks it over", t.Said);
            PtShowAll();
            PtWait(() => PtCase.state != ShopTalk.Looking, true);
            t = PhoneTalk.PickUp(ptS, ShopTalk.Ringing);
            int q = FaultCatalog.GetQuote(ptS, ptCar, ptCar.faults[0], FaultCatalog.Venue.Dealer).price;
            Check(ShopTalk.JobPrice(ptS, PtCase, "f:alternator") == q && Say(t, "all.one"), "at the dealer's prices", MenuKit.Money(q));
            PtWait(() => PtCase.state != ShopTalk.Working, true);
            Check(PtCase.state == ShopTalk.Ready && ptCar.faults.Count == 0, "done, and they call", PtCase.state);
        }

        static void PtOldSave()
        {
            var old = JsonUtility.FromJson<LifeState>("{\"saveVersion\":35,\"day\":40,\"money\":900,\"cars\":[{\"id\":\"a\",\"displayName\":\"A\",\"standAt\":\"mechanic\"},{\"id\":\"b\",\"displayName\":\"B\"}],\"activeCar\":\"b\"}");
            LifeSimManager.Migrate(old);
            Check(old.saveVersion == new LifeState().saveVersion && old.saveVersion >= 36 && old.phone != null && old.phone.cases != null, "A v35 SAVE comes through the v36 step", old.saveVersion);
            var car = old.FindCar("a");
            Check(car.standAt == "mechanic" && old.money == 900, "with its car still at the shop and its money");
            ptS = old; ptCar = car;
            var t = PhoneTalk.Call(old, Places.ById("mechanic"));
            Check(t.node == "shop.here" && t.car == car, "and the shop knows about a car that was towed before the update", t.Said);
            string once = JsonUtility.ToJson(old);
            LifeSimManager.Migrate(old);
            Check(JsonUtility.ToJson(old) == once, "a second pass changes nothing");
            LifeSimManager.MigrateToPhone(null);
            // the switch off with a bill open: it is still owed
            PtCareer(5000, "ball_joint");
            HomeCalls.Tow(ptS, ptCar, "mechanic");
            ShopTalk.StartLook(ptS, ptCar, ptShop, false); PtShowAll(); ShopTalk.Look(ptS, PtCase);
            ShopTalk.Order(ptS, PtCase, ShopTalk.Listed(PtCase));
            int bill = ShopTalk.BillOf(ptS, ptCar);
            ShopTalk.On = false;
            PtWait(() => CarWhere.AwayJob(ptS, ptCar) == null, true);
            int cash = ptS.money;
            Check(HomeCalls.Tow(ptS, ptCar, "") == null && ptS.money == cash - bill - HomeCalls.TowFee && bill > 0, "LAB phonetalk OFF with a bill open: the work is finished and still paid for", MenuKit.Money(bill));
            ShopTalk.On = true;
        }

        /// <summary>Every fault, service and answer has its words; nothing is longer than the page holds.</summary>
        static void PtTexts()
        {
            var missing = new List<string>();
            foreach (var id in FaultCatalog.AllIds()) foreach (var k in new[] { "say.", "noun." }) if (!PhoneTexts.Has(k + id)) missing.Add(k + id);
            for (int i = 0; i < LifeRules.CoolingServices.Length; i++) { if (!PhoneTexts.Has("say.cool:" + i)) missing.Add("say.cool:" + i); if (!PhoneTexts.Has("noun.cool:" + i)) missing.Add("noun.cool:" + i); }
            for (int i = 0; i < LifeRules.MechanicServices.Length; i++) { if (!PhoneTexts.Has("say.svc:" + i)) missing.Add("say.svc:" + i); if (!PhoneTexts.Has("noun.svc:" + i)) missing.Add("noun.svc:" + i); }
            Check(missing.Count == 0, "every fault and service has its words", missing.Count == 0 ? "all" : string.Join(" ", missing.Take(12)));
            var keys = new HashSet<string>();
            foreach (var n in PhoneTalk.Nodes) if (n.answers != null) foreach (var a in n.answers) if (a.words == null) keys.Add("ask." + a.key);
            missing = keys.Where(k => !PhoneTexts.Has(k)).ToList();
            Check(missing.Count == 0, "every answer has its words (" + keys.Count + ")", missing.Count == 0 ? "all" : string.Join(" ", missing));
            var longs = new List<string>();
            foreach (var k in PhoneTexts.Keys)
                foreach (var w in PhoneTexts.All(k))
                    if (w.Length > (k.StartsWith("ask.") ? 62 : 175)) longs.Add(k + " " + w.Length);
            Check(longs.Count == 0, "no line is longer than the page holds", longs.Count == 0 ? "ok" : string.Join(", ", longs.Take(8)));
            var odd = new List<string>();
            foreach (var k in PhoneTexts.Keys) foreach (var w in PhoneTexts.All(k)) foreach (var ch in w) if (ch > 126 || ch < 32) { odd.Add(k); break; }
            Check(odd.Count == 0, "plain letters only (the game's font has them all)", odd.Count == 0 ? "ok" : string.Join(" ", odd.Take(8)));
        }

        /// <summary>A few thousand calls at random: never a dead end, never more than six answers, never a brace, never money made.</summary>
        static void PtEveryScreen()
        {
            var ids = FaultCatalog.AllIds().Where(i => !CrashFates.IsFailRow(i)).ToList();
            var nodes = new HashSet<string>();
            var asked = new HashSet<string>();
            int calls = 0, longest = 0, longestAsk = 0;
            string longSaid = "", longAsk = "";
            var bad = new List<string>();
            for (int g = 0; g < 160 && bad.Count < 8; g++)
            {
                var pick = new List<string>();
                int nf = Random.Range(0, 7);
                for (int i = 0; i < nf; i++) { var id = ids[Random.Range(0, ids.Count)]; if (!pick.Contains(id) && FaultCatalog.MakeById(id, "jpn") != null) pick.Add(id); }
                PtCareer(Random.Range(0, 4) == 0 ? Random.Range(60, 500) : Random.Range(500, 12000), pick.ToArray());
                ptS.day = Random.Range(20, 200);
                ptS.mechSkill = Random.Range(0, 80); ptS.streetRep = Random.Range(0, 80); ptS.racingRep = Random.Range(0, 80);
                ShopTalk.FullDayOverride = g % 10 == 9 ? 1 : -1;   // (now and then the day IS full: left to chance alone, that moment was missed)
                if (Random.value < 0.15f) { ptCar.engineBlown = true; ptCar.engine = 0f; }
                if (Random.value < 0.3f) ptCar.insCover = Insurance.Full;
                if (Random.value < 0.4f) foreach (var f in ptCar.faults) if (Random.value < 0.5f) { f.cause = FaultCause.Impact; f.hitId = 3; }
                Places.Learn(ptS, Relations.NightShiftId, "test"); Places.Learn(ptS, Relations.SprayId, "test");
                string where = new[] { "mechanic", "mechanic", "dealer", Relations.NightShiftId, "paint", "paint", Relations.SprayId }[Random.Range(0, 7)];
                var place = Places.ById(where) ?? ptShop;
                Relations.Knock(ptS, place.id, Random.Range(-8, -1));
                var st = Relations.Find(ptS, place.id);
                if (st != null) { st.points = Random.Range(-10, 11); st.good = Random.Range(0, 5); }
                if (Random.value < 0.4f) ShopTalk.CountPaid(ptS, place.id, 4, 900, true);
                if (Random.value < 0.7f) HomeCalls.Tow(ptS, ptCar, place.id);
                for (int c = 0; c < 14; c++)
                {
                    Talk t = null;
                    try { t = ShopTalk.Ringing != null && Random.value < 0.6f ? PhoneTalk.PickUp(ptS, ShopTalk.Ringing) : PhoneTalk.Call(ptS, place); }
                    catch (System.Exception e) { bad.Add("a call threw " + e.Message); break; }
                    if (t == null) { ShopTalk.Ringing = null; continue; }
                    calls++;
                    for (int step = 0; step < 14; step++)
                    {
                        nodes.Add(t.node);
                        var l = t.Answers();
                        if (l.Count == 0 || l.Count > PhoneTalk.MaxAnswers) bad.Add(t.node + " has " + l.Count + " answers");
                        if (string.IsNullOrWhiteSpace(t.Said) || t.Said.Contains("{") || (t.Note ?? "").Contains("{")) bad.Add(t.node + " says " + t.Said + " / " + t.Note);
                        if (t.Said.Length > longest) { longest = t.Said.Length; longSaid = t.Said; }
                        foreach (var a in l)
                        {
                            string w = PhoneTalk.Words(t, a), u = a.under?.Invoke(t);
                            if (string.IsNullOrWhiteSpace(w) || w.Contains("{") || (u ?? "").Contains("{")) bad.Add(t.node + "/" + a.key + ": " + w);
                            if (w.Length > longestAsk) { longestAsk = w.Length; longAsk = w; }
                        }
                        if (l.Count == 0) break;
                        var ch = l[Random.Range(0, l.Count)];
                        asked.Add(ch.key);
                        int cash = ptS.money;
                        bool on;
                        try { on = t.Choose(ch); }
                        catch (System.Exception e) { bad.Add(t.node + "/" + ch.key + " threw " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Split('\n')[0].Trim()); break; }
                        if (ptS.money != cash) bad.Add(t.node + "/" + ch.key + " moved money on the phone");
                        if (t.door != null) { if (t.door.StartsWith("tow")) HomeCalls.Tow(ptS, t.car, t.door == "tow:home" ? "" : t.door.Length > 4 ? t.door.Substring(4) : place.id); t.door = null; break; }
                        if (!on) break;
                    }
                    PtWait(() => false, Random.value < 0.5f, Random.Range(1, 6));
                    if (ptS.money < 0) bad.Add("money below zero");
                }
            }
            Check(bad.Count == 0, calls + " calls at random: always a way on, six answers at most, every word filled, no money moved on the phone", bad.Count == 0 ? "ok" : string.Join(" | ", bad.Take(6)));
            var never = PhoneTalk.Nodes.Select(x => x.id).Where(i => i.StartsWith("shop.") && !nodes.Contains(i)).ToList();
            Check(never.Count == 0, "every moment of a call was reached (" + nodes.Count + ")", never.Count == 0 ? "all" : string.Join(" ", never));
            var keys = new HashSet<string>();
            foreach (var n in PhoneTalk.Nodes) if (n.id.StartsWith("shop.") && n.answers != null) foreach (var a in n.answers) keys.Add(a.key);
            Line("    answers never picked in these calls: " + string.Join(", ", keys.Where(k => !asked.Contains(k))));
            Line("    the longest line (" + longest + "): " + longSaid);
            Line("    the longest answer (" + longestAsk + "): " + longAsk);
        }
    }
}
