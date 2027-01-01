using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// Buying and selling cars, ported from RG2's market modules
    /// (usedPrice.ts, carLot.ts, newspaperGenerator.ts, startingCars.ts,
    /// carAds.ts, finance.ts, credit.ts).
    ///
    /// NOTE — three price formulas coexist here, and that is deliberate in the
    /// source, not an accident to be tidied up:
    ///   * <see cref="DepreciatedPrice"/> is the real depreciation model, used
    ///     ONLY for the starting-car lineup.
    ///   * <see cref="ListingPrice"/> is the simpler condition-scaled number the
    ///     classifieds and the dealer lot quote.
    ///   * <see cref="CarValue"/> is what an owned car is WORTH — it drives
    ///     resale, insurance and quick-sell.
    /// Collapsing them into one would quietly retune the whole economy.
    /// </summary>
    public static class CarMarket
    {
        public const int GameStartYear = 1999;
        public static int GameYear(int day) => GameStartYear + (day - 1) / 365;

        // ---- listings ----
        public const int NewspaperSlots = 5;
        public const float NewCarChance = 0.25f;
        public const float ProblemChance = 0.30f;
        static readonly string[] Problems =
        {
            "Engine knock", "Leaky radiator", "Worn brakes",
            "Bad transmission", "Oil leak", "Cracked windshield",
        };

        /// <summary>The problem a new advert discloses. R0b: only phrases that
        /// map to a row (FaultIds.AdProblems); PSX_FAULT_USEDIDS=0 the old list.</summary>
        static string AdProblem()
        {
            var list = FaultLeaks.UsedIdsOn ? FaultIds.AdProblems : Problems;
            return list[Random.Range(0, list.Length)];
        }

        /// <summary>
        /// What a DISCLOSED problem does to the advertised condition.
        ///
        /// It has to do something, and it did not. Condition was rolled off the
        /// odometer and the problem was rolled beside it, so the paper printed
        /// "10,694 mi, cond 100, Worn brakes" and "100 mi, cond 99, Engine
        /// knock" — reported in exactly those terms: "worn brakes means it
        /// can't be condition 100, and engine knock after 100 miles is
        /// absolutely not condition 99."
        ///
        /// The advert is not lying about anything else — the problem string IS
        /// a real fault, seeded onto the car by SeedHidden the moment it is
        /// bought — so the number beside it was the only part that was wrong.
        /// A named mechanical fault takes a third off and caps the car in the
        /// rough band, which is where a car somebody is disclosing a knock on
        /// actually sits.
        /// </summary>
        public static int CondWithProblem(int cond, bool hasProblem) =>
            hasProblem ? Mathf.Clamp(Mathf.Min(cond - 30, ProblemCondCeiling), 12, 100) : cond;

        /// <summary>Highest condition a car with a disclosed fault can advertise.
        /// A shade under the "rough / serviceable" line, so a problem car never
        /// reads as tidy however few miles it has done.</summary>
        public const int ProblemCondCeiling = 62;

        // ---- finance ----
        public const float UsedLoanApr = 0.105f;
        public const float NewLoanApr = 0.085f;

        /// <summary>Credit tier: label, APR adjustment, minimum score.</summary>
        public static (string name, float aprAdj) CreditTier(int score) =>
            score >= 720 ? ("EXCELLENT", -0.005f) :
            score >= 660 ? ("GOOD", 0f) :
            score >= 600 ? ("FAIR", 0.015f) :
            score >= 550 ? ("POOR", 0.030f) : ("BAD", 0.060f);

        /// <summary>Standard amortization. r == 0 degenerates to a plain split,
        /// which the closed form cannot express (it divides by zero).</summary>
        public static int LoanPayment(float principal, float apr, int months)
        {
            if (months <= 0) return Mathf.RoundToInt(principal);
            float r = apr / 12f;
            if (r <= 0.00001f) return Mathf.RoundToInt(principal / months);
            float p = Mathf.Pow(1f + r, months);
            return Mathf.RoundToInt(principal * (r * p) / (p - 1f));
        }

        // ================= price models =================

        /// <summary>
        /// Year-by-year depreciation: a car loses 20% in its first year, then
        /// 12% / 8% / 5% as it ages, with a mileage penalty measured against an
        /// expected 12k miles a year. Floors at 5% of MSRP so nothing is free.
        /// </summary>
        public static int DepreciatedPrice(int msrp, int modelYear, int gameYear,
                                           float cond, float mileage)
        {
            int age = Mathf.Max(0, gameYear - modelYear);
            float factor = 1f;
            for (int y = 1; y <= age; y++)
                factor *= y == 1 ? 0.80f : y <= 5 ? 0.88f : y <= 10 ? 0.92f : 0.95f;

            float expectedMiles = age * 12000f;
            float excess = Mathf.Max(0f, mileage - expectedMiles);
            float milePenalty = Mathf.Max(0.40f, 1f - 0.10f * (excess / 50000f));
            float condFactor = 0.35f + Mathf.Clamp01(cond / 100f) * 0.65f;

            int floor = Mathf.Max(300, Mathf.RoundToInt(msrp * 0.05f));
            return Mathf.Max(floor, Mathf.RoundToInt(msrp * factor * milePenalty * condFactor));
        }

        /// <summary>What a seller asks. Deliberately cruder than the
        /// depreciation model — sellers price off condition and a gut feel.</summary>
        public static int ListingPrice(int msrp, int cond, bool hasProblem)
        {
            float p = msrp * (0.3f + cond / 200f);
            if (hasProblem) p *= 0.55f;
            return Mathf.Max(200, Mathf.RoundToInt(p));
        }

        /// <summary>
        /// What an owned car is worth. Weighted toward engine and body (30%
        /// each) because those are what a buyer actually inspects; paint counts
        /// for 25%, which is why a cosmetic repair is a resale decision.
        /// </summary>
        public static int CarValue(OwnedCar car)
        {
            if (car == null) return 0;
            float condMult = (car.engine * 0.30f + car.tires * 0.15f +
                              car.carHP * 0.30f + car.paint * 0.25f) / 100f;
            float mileMult = Mathf.Max(0.20f, 1f - car.odoMiles / 200000f);
            int basePrice = car.catalogPrice > 0 ? car.catalogPrice : car.paidPrice;
            float whole = basePrice * condMult * mileMult;
            int worth = Mathf.RoundToInt(whole * DamageHomes.ValueMult(car) - VisualOnly.PriceOff(car, whole));   // R1a part 2: damage a buyer sees
            return Shells.StillDead(car) ? Mathf.Min(Mathf.RoundToInt(worth * Shells.DeadShare), car.shellIn) : worth;
        }

        public static int LoanPayoff(LifeState s, string carId)
        {
            int total = 0;
            foreach (var l in s.carLoans)
                if (l.carId == carId) total += l.monthlyPayment * l.monthsRemaining;
            return total;
        }

        /// <summary>Odometers that look like a real used car: roughly 10-14k
        /// miles a year with a wide spread, never a suspiciously round zero.</summary>
        public static float RollOdometer(int modelYear, int gameYear)
        {
            int age = Mathf.Max(0, gameYear - modelYear);
            float perYear = 10000f + Random.value * 4000f;
            float variance = 0.7f + Random.value * 0.6f;
            return Mathf.Max(100f, Mathf.Round(age * perYear * variance));
        }

        static float RollDeliveryMiles() => 2f + Mathf.Floor(Random.value * 48f);

        // ================= the classifieds =================

        /// <summary>
        /// Top the paper back up to five cars, dropping anything that expired.
        /// Called from the daily rollover, so the market turns over while the
        /// player is doing something else.
        /// </summary>
        public static void RefreshListings(LifeState s)
        {
            if (!CarCatalog.Ready) return;
            s.newspaper.RemoveAll(l => l.LastDay < s.day);
            // Race and rally cars leave the paper (owner, 2026-11-12, answer 9):
            // nothing that is not road legal is advertised, and an advert an
            // older build placed is withdrawn. A car already owned is kept.
            if (CarFacts.MarketOn) s.newspaper.RemoveAll(l => CarFacts.LeavesMarket(l.specId));

            var owned = new HashSet<string>();
            foreach (var c in s.cars) owned.Add(c.specId);
            var listed = new HashSet<string>();
            foreach (var l in s.newspaper) listed.Add(l.specId);

            int gameYear = GameYear(s.day);
            int guard = 0;
            while (s.newspaper.Count < NewspaperSlots && guard++ < 60)
            {
                var spec = CarCatalog.All[Random.Range(0, CarCatalog.All.Count)];
                if (owned.Contains(spec.id) || listed.Contains(spec.id)) continue;
                if (CarFacts.MarketOn && !CarFacts.CareerSells(spec)) continue;

                bool isNew = Random.value < NewCarChance && gameYear - spec.modelYear <= 2;
                float odo = isNew ? RollDeliveryMiles() : RollOdometer(spec.modelYear, gameYear);
                int cond = isNew ? 100
                    : Mathf.Clamp(Mathf.RoundToInt(100f - odo / 2500f + Random.Range(-10, 10)), 15, 100);
                bool hasProblem = !isNew && Random.value < ProblemChance;
                // The disclosed fault takes its bite out of the NUMBER too, not
                // just the price. See CondWithProblem.
                cond = CondWithProblem(cond, hasProblem);

                var l = new CarListing
                {
                    specId = spec.id,
                    displayName = spec.name,
                    price = isNew ? spec.price : ListingPrice(spec.price, cond, hasProblem),
                    cond = cond,
                    odoMiles = odo,
                    isNew = isNew,
                    problem = hasProblem ? AdProblem() : "",
                    expiresDay = s.day + 3 + Random.Range(0, 5),
                };
                Shells.InThePaper(s, l, spec);   // life152: now and then one that does not run
                s.newspaper.Add(l);
                listed.Add(spec.id);
            }
        }

        // ================= the dealership lot =================
        /// <summary>
        /// How many cars stand on the lot in town. RG2's generateCarLot, which
        /// keeps eight against the paper's five.
        /// </summary>
        public const int LotSlots = 8;
        /// <summary>New cars are rarer on a used lot than in the paper — a
        /// dealer's forecourt is mostly trade-ins. RG2: 0.15 against 0.25.</summary>
        public const float LotNewChance = 0.15f;

        /// <summary>
        /// Restock the dealership.
        ///
        /// Three deliberate differences from <see cref="RefreshListings"/>, and
        /// they are what make the two markets worth having both of:
        ///   * condition is a FLAT 40-90 roll rather than derived from mileage,
        ///     so a lot car's odometer tells you much less than a private
        ///     seller's does;
        ///   * nothing is disclosed — no `problem` string, ever. A dealer's
        ///     silence is not the same as a private seller admitting to a
        ///     knock, and the price does not carry the 45% discount either;
        ///   * nothing expires. The lot is a place, and a place is still there
        ///     tomorrow. It reshuffles slowly instead (one car a week).
        /// </summary>
        public static void RefreshLot(LifeState s)
        {
            if (!CarCatalog.Ready) return;
            if (s.dealerLot == null) s.dealerLot = new List<CarListing>();
            if (CarFacts.MarketOn) s.dealerLot.RemoveAll(l => CarFacts.LeavesMarket(l.specId));

            // A slow turnover rather than an expiry sweep: one car goes on a
            // Friday, which is enough to make coming back worth it and little
            // enough that a car you are saving for is still there next week.
            if (s.dealerLot.Count >= LotSlots && LifeRules.Dow(s.day) == 0)
                s.dealerLot.RemoveAt(Random.Range(0, s.dealerLot.Count));

            var seen = new HashSet<string>();
            foreach (var c in s.cars) seen.Add(c.specId);
            foreach (var l in s.dealerLot) seen.Add(l.specId);

            int gameYear = GameYear(s.day);
            int guard = 0;
            while (s.dealerLot.Count < LotSlots && guard++ < 90)
            {
                var spec = CarCatalog.All[Random.Range(0, CarCatalog.All.Count)];
                if (seen.Contains(spec.id)) continue;
                // A dealer does not have a Group C car out front. The race cars
                // are 23 of the 317 and they belong in the paper, where somebody
                // is selling one specific thing to somebody who came looking.
                // Since 2026-11-12 no race or rally car is sold in the career
                // at all (CarFacts.CareerSells); PSX_FACTS_MARKET=0 = race only.
                if (CarFacts.MarketOn ? !CarFacts.CareerSells(spec) : spec.IsRaceCar) continue;

                bool isNew = Random.value < LotNewChance && gameYear - spec.modelYear <= 2;
                float odo = isNew ? RollDeliveryMiles() : RollOdometer(spec.modelYear, gameYear);
                int cond = isNew ? 100 : 40 + Mathf.FloorToInt(Random.value * 50f);

                s.dealerLot.Add(new CarListing
                {
                    specId = spec.id,
                    displayName = spec.name,
                    price = isNew ? spec.price : ListingPrice(spec.price, cond, false),
                    cond = cond,
                    odoMiles = odo,
                    isNew = isNew,
                    problem = "",
                    // Never read on the lot, but a listing with an expiry in the
                    // past would be swept by anything that iterates both lists.
                    expiresDay = int.MaxValue,
                });
                seen.Add(spec.id);
            }

            EnsureNewStock(s, seen, gameYear);
        }

        /// <summary>Fewest NEW cars the forecourt ever shows. A dealership
        /// that sells "new and used" and rolls zero new for a fortnight is a
        /// used lot with a sign it cannot live up to.</summary>
        public const int LotMinNew = 2;

        /// <summary>
        /// Top the lot up to <see cref="LotMinNew"/> current-model-year cars.
        ///
        /// The 15% roll above is the right FLAVOUR — a forecourt is mostly
        /// trade-ins — but it is a coin that can come up tails eight times,
        /// and the showroom would then stand empty behind the glass. Swap a
        /// used car out rather than growing the lot: eight bays is eight bays.
        /// </summary>
        static void EnsureNewStock(LifeState s, HashSet<string> seen, int gameYear)
        {
            int haveNew = 0;
            foreach (var l in s.dealerLot) if (l.isNew) haveNew++;

            int guard = 0;
            while (haveNew < LotMinNew && guard++ < 90)
            {
                var spec = CarCatalog.All[Random.Range(0, CarCatalog.All.Count)];
                if (seen.Contains(spec.id)) continue;
                if (CarFacts.MarketOn ? !CarFacts.CareerSells(spec) : spec.IsRaceCar) continue;
                if (gameYear - spec.modelYear > 1) continue;

                // Make room by retiring a used car, oldest habit a lot has.
                if (s.dealerLot.Count >= LotSlots)
                {
                    int drop = -1;
                    for (int i = 0; i < s.dealerLot.Count; i++)
                        if (!s.dealerLot[i].isNew) { drop = i; break; }
                    if (drop < 0) break;
                    s.dealerLot.RemoveAt(drop);
                }

                s.dealerLot.Add(new CarListing
                {
                    specId = spec.id,
                    displayName = spec.name,
                    price = spec.price,
                    cond = 100,
                    odoMiles = RollDeliveryMiles(),
                    isNew = true,
                    problem = "",
                    expiresDay = int.MaxValue,
                });
                seen.Add(spec.id);
                haveNew++;
            }
        }

        // ================= buying =================

        public struct FinanceOption
        {
            public string label;
            public int downPayment;
            public int monthlyPayment;
            public int months;
            public float apr;
            public bool isCash;
        }

        public static List<FinanceOption> FinanceOptions(LifeState s, CarListing listing)
        {
            var opts = new List<FinanceOption>();
            opts.Add(new FinanceOption { label = "CASH", downPayment = listing.price, isCash = true });

            float aprAdj = CreditTier(s.creditScore).aprAdj;
            float apr = (listing.isNew ? NewLoanApr : UsedLoanApr) + aprAdj;
            float downPct = listing.isNew ? 0.10f : 0.15f;
            int months = listing.isNew ? 60 : 48;
            int down = Mathf.RoundToInt(listing.price * downPct);
            int financed = listing.price - down;
            opts.Add(new FinanceOption
            {
                label = "LOAN " + months + "mo @ " + (apr * 100f).ToString("0.0") + "%",
                downPayment = down,
                monthlyPayment = LoanPayment(financed, apr, months),
                months = months,
                apr = apr,
            });
            return opts;
        }

        /// <summary>Returns null on success, or the reason it was refused.</summary>
        public static string Buy(LifeState s, CarListing listing, FinanceOption opt)
        {
            // ALREADY BEEN TO SEE IT? Then that car — the one with the faults
            // rolled the day the player turned up, some of which they have
            // since found — is the car they are buying.
            //
            // Without this, an afternoon of inspecting and test-driving is
            // thrown away at the till: MakeOwnedCar builds a fresh car and
            // SeedHidden re-rolls its problems from scratch, so the thing the
            // player drove home is not the thing they looked at. Nothing
            // errors and nothing on screen says so.
            var seen = Viewings.Find(s, listing) ?? (listing != null && listing.shell ? Viewings.Open(s, listing, listing.yard ? "yard" : "paper") : null);
            if (seen != null) return Viewings.Adopt(s, seen, opt);

            if (s.cars.Count >= Room.GarageSlots(s))
                return "garage full (" + Room.GarageSlots(s) + ")";
            if (s.money < opt.downPayment) return "need " + MenuKit.Money(opt.downPayment);

            var spec = CarCatalog.Get(listing.specId);
            if (spec == null) return "unknown car";

            s.money -= opt.downPayment;
            var car = MakeOwnedCar(s, spec, listing.cond, listing.odoMiles, listing.price);

            if (!opt.isCash)
            {
                s.carLoans.Add(new CarLoan
                {
                    carId = car.id,
                    principal = listing.price - opt.downPayment,
                    monthlyPayment = opt.monthlyPayment,
                    monthsRemaining = opt.months,
                    apr = opt.apr,
                });
            }

            // A disclosed problem is a real fault, not flavour text: the buyer
            // knew, which is why the price was 45% off. It is also the ONE
            // fault in the game that arrives already diagnosed — faults are
            // hidden by default now, and leaving this one hidden would charge
            // the player 45% less for a problem the advert named and then never
            // show it to them.
            // R0b: the row the advert's words mean (FaultIds.ForProblem), not
            // a random row of a lane ("Worn brakes" used to roll a BODY fault).
            // PSX_FAULT_USEDIDS=0: the lane roll.
            if (!string.IsNullOrEmpty(listing.problem) && FaultLeaks.UsedIdsOn)
            {
                var told = FaultIds.Disclose(car, listing.problem, spec.origin, s.day);
                // "Leaky radiator": the core and hoses that phrase describes
                // (the seed reads the faults; MakeOwnedCar seeded before it).
                if (told != null && told.id == "cooling_fail") CoolingModel.Seed(car, listing.cond);
            }
            else if (!string.IsNullOrEmpty(listing.problem))
            {
                var f = FaultCatalog.RollWearFault(car, ProblemStat(listing.problem), false,
                                                  "wear", spec.origin);
                if (f != null)
                {
                    f.hidden = false; f.diagnosed = true;
                    FaultCause.Stamp(f, FaultCause.Seller, s.day, car.odoMiles, listing.problem);
                    car.faults.Add(f);
                }
            }

            // And the problems the seller did NOT disclose. These go on HIDDEN:
            // the car drives worse for them from the first race, and the only
            // way to learn why is to inspect it. That asymmetry is what makes a
            // cheap high-mileage car a gamble rather than a bargain.
            Inspection.SeedHidden(s, car, spec, listing.cond);

            s.newspaper.Remove(listing);
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": bought " + spec.name + " " +
                              MenuKit.Money(opt.downPayment) + " down");
            return null;
        }

        static string ProblemStat(string problem) =>
            problem.Contains("brake") || problem.Contains("windshield") ? "hp"
            : problem.Contains("transmission") || problem.Contains("Engine") ||
              problem.Contains("radiator") || problem.Contains("Oil") ? "engine" : "tires";

        public static OwnedCar MakeOwnedCar(LifeState s, CarSpec spec, int cond,
                                            float odoMiles, int paid)
        {
            var car = new OwnedCar
            {
                // The instance id has to be unique — a player can own two of the
                // same model, and every loan, fault and repair keys off it.
                id = spec.id + "#" + (s.day * 1000 + s.cars.Count + Random.Range(0, 999)),
                displayName = spec.name,
                specId = spec.id,
                catalogPrice = spec.price,
                paidPrice = paid,
                odoMiles = odoMiles,
                fuel = Random.Range(30f, 70f),
                engine = cond, tires = cond, carHP = cond, paint = cond,
            };
            // And a cooling system to match — see CoolingModel.Seed. Every door
            // a car comes through calls this; a car that skipped it would have
            // a radiator off the showroom floor with 150,000 miles under it.
            CoolingModel.Seed(car, cond);
            DamageBank.NewCar(s, car.id);   // DAMAGE-1224
            s.cars.Add(car);
            if (string.IsNullOrEmpty(s.activeCar)) s.activeCar = car.id;
            return car;
        }

        // ================= selling =================

        public static string QuickSell(LifeState s, OwnedCar car)
        {
            if (s.cars.Count <= 1) return "can't sell your only car";
            if (LifeRules.CarInShop(s, car)) return "car is at the shop";
            if (WheelKinds.NoCarSale(car) is string bare) return bare;
            int gross = Mathf.RoundToInt(CarValue(car) * 0.5f);
            int payoff = LoanPayoff(s, car.id);
            int net = gross - payoff;
            if (net < 0 && s.money < -net) return "upside down by " + MenuKit.Money(-net);

            s.money += net;
            s.carLoans.RemoveAll(l => l.carId == car.id);
            Spares.ReturnJobsToShelf(s, car);   // a spare going on is not sold with the car
            s.pendingParts.RemoveAll(p => p.carId == car.id);
            s.carAds.RemoveAll(a => a.carId == car.id);
            s.cars.Remove(car);
            Events.CheckEligibility(s);   // v31: an entered event may have lost its last eligible car
            if (s.activeCar == car.id) s.activeCar = s.cars[0].id;
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": sold " + car.displayName + " " +
                              MenuKit.Money(net));
            return null;
        }

        public static string ListForSale(LifeState s, OwnedCar car)
        {
            if (s.cars.Count <= 1) return "can't sell your only car";
            if (s.carAds.Exists(a => a.carId == car.id)) return "already listed";
            if (WheelKinds.NoCarSale(car) is string bare) return bare;
            s.carAds.Add(new CarAd
            {
                carId = car.id,
                askPrice = Mathf.RoundToInt(CarValue(car) * 0.9f),
            });
            return null;
        }

        /// <summary>
        /// Daily offer roll. The longer an ad sits the likelier a bite, which is
        /// what makes holding out for a better number a real decision. Weekends
        /// are dead, matching RG2.
        /// </summary>
        public static void GenerateOffers(LifeState s)
        {
            foreach (var ad in s.carAds)
            {
                var car = s.FindCar(ad.carId);
                if (car == null) continue;
                ad.daysListed++;
                if (LifeRules.IsWeekend(s.day)) continue;
                if (ad.offerAmount > 0) continue;      // one live offer at a time

                float chance = Mathf.Min(0.85f, 0.45f + ad.daysListed * 0.10f);
                if (Random.value > chance) continue;

                ad.offerAmount = Mathf.RoundToInt(CarValue(car) * (0.5f + Random.value * 0.45f));
                ad.offerDay = s.day;
                s.mail.Add(new MailItem
                {
                    day = s.day,
                    subject = "OFFER: " + car.displayName,
                    body = "A buyer offers " + MenuKit.Money(ad.offerAmount) +
                           " for your " + car.displayName + ".",
                });
            }
        }

        public static string AcceptOffer(LifeState s, CarAd ad)
        {
            var car = s.FindCar(ad.carId);
            if (car == null) return "car is gone";
            if (s.cars.Count <= 1) return "can't sell your only car";
            if (WheelKinds.NoCarSale(car) is string bare) return bare;
            int payoff = LoanPayoff(s, car.id);
            int net = ad.offerAmount - payoff;
            if (net < 0 && s.money < -net) return "upside down by " + MenuKit.Money(-net);

            s.money += net;
            s.carLoans.RemoveAll(l => l.carId == car.id);
            Spares.ReturnJobsToShelf(s, car);   // a spare going on is not sold with the car
            s.pendingParts.RemoveAll(p => p.carId == car.id);
            s.cars.Remove(car);
            Events.CheckEligibility(s);   // v31: an entered event may have lost its last eligible car
            s.carAds.Remove(ad);
            if (s.activeCar == car.id) s.activeCar = s.cars[0].id;
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": sold " + car.displayName + " " +
                              MenuKit.Money(net));
            return null;
        }

        // ================= starting lanes =================

        public class StartingLane
        {
            public string label, blurb;
            public CarSpec spec;
            public int cond, price, down, monthly, months;
            public float odoMiles;
            public bool financed;
        }

        /// <summary>
        /// The four ways a driver arrives at day one. RG2's backstory rule
        /// (H1287) is the important one: the down payment was paid BEFORE the
        /// game started, so picking a financed lane never touches your starting
        /// cash — only the monthly payment follows you.
        /// </summary>
        public static List<StartingLane> RollStartingLanes(int jobDailyPay, int creditScore)
        {
            var lanes = new List<StartingLane>();
            if (!CarCatalog.Ready) return lanes;

            int gameYear = GameStartYear;
            int targetMo = Mathf.Max(80, Mathf.RoundToInt(jobDailyPay * 20 * 0.25f));
            float aprAdj = CreditTier(creditScore).aprAdj;

            // THE OWNER'S STARTERS (2026-09-26): "make sure 240sx `96 and
            // Honda Civics that use the EG body model are available as starter
            // cars in varying conditions and mileage." The BEATER and USED
            // lanes are those two cars, one each, which way round is a coin
            // flip - so every new game offers both, one rough and high-mileage,
            // one tidier and financed. Chosen by BODY, not by name: whatever
            // wears the 240SX or the EG Civic shell is in the pool.
            PickStarters(out var starterRough, out var starterTidy);

            // BEATER — cash, high miles, rough, and it ships with a fault.
            var beaterPool = CarCatalog.InPriceBand(400, 3000);
            if (beaterPool.Count == 0) beaterPool = CarCatalog.InPriceBand(0, 8000);
            if (CarFacts.MarketOn) beaterPool.RemoveAll(c => !CarFacts.CareerSells(c));
            var beater = starterRough ?? CarCatalog.PickFromUpperHalf(beaterPool);
            if (beater != null)
            {
                int cond = Random.Range(15, 40);
                // (no more than 30,000 miles for each year it has been about: a one-year-old Civic stood here with 159,173)
                float most = 30000f * (Mathf.Max(0, gameYear - beater.modelYear) + 1);
                float odo = Random.Range(Mathf.Min(100000f, most * 0.6f), Mathf.Min(220000f, most));
                lanes.Add(new StartingLane
                {
                    label = "BEATER",
                    blurb = "Paid off. Runs. Mostly.",
                    spec = beater, cond = cond, odoMiles = odo,
                    price = DepreciatedPrice(beater.price, beater.modelYear, gameYear, cond, odo),
                });
            }

            // USED RELIABLE — 15% down, 48 months.
            var usedPool = CarCatalog.InPriceBand(Mathf.Max(4000, targetMo * 35),
                                                  Mathf.Max(10000, targetMo * 80), 7, gameYear);
            if (CarFacts.MarketOn) usedPool.RemoveAll(c => !CarFacts.CareerSells(c));
            var used = starterTidy ?? CarCatalog.PickFromUpperHalf(usedPool);
            if (used != null)
            {
                int cond = Random.Range(55, 75);
                float most = 20000f * (Mathf.Max(0, gameYear - used.modelYear) + 1);
                float odo = Random.Range(Mathf.Min(30000f, most * 0.6f), Mathf.Min(90000f, most));
                int price = DepreciatedPrice(used.price, used.modelYear, gameYear, cond, odo);
                int down = Mathf.RoundToInt(price * 0.15f);
                lanes.Add(new StartingLane
                {
                    label = "USED, RELIABLE",
                    blurb = "Sensible. Boring. Yours in four years.",
                    spec = used, cond = cond, odoMiles = odo, price = price,
                    down = down, months = 48, financed = true,
                    monthly = LoanPayment(price - down, UsedLoanApr + aprAdj, 48),
                });
            }

            // NEW — 10% down, 60 months, and a payment that hurts.
            var newPool = CarCatalog.InPriceBand(Mathf.Max(8000, targetMo * 60),
                                                 Mathf.Max(18000, targetMo * 150), 2, gameYear);
            // A well-paid start could be offered a new $40k rally car here.
            if (CarFacts.MarketOn) newPool.RemoveAll(c => !CarFacts.CareerSells(c));
            var fresh = CarCatalog.PickFromUpperHalf(newPool);
            if (fresh != null)
            {
                int down = Mathf.RoundToInt(fresh.price * 0.10f);
                lanes.Add(new StartingLane
                {
                    label = "NEW, ON FINANCE",
                    blurb = "Smells new. Costs new.",
                    spec = fresh, cond = 100, odoMiles = RollDeliveryMiles(), price = fresh.price,
                    down = down, months = 60, financed = true,
                    monthly = LoanPayment(fresh.price - down, NewLoanApr + aprAdj, 60),
                });
            }

            return lanes;
        }

        /// <summary>The bodies the starter lanes draw from (the owner's models).</summary>
        /// Each entry is one FAMILY, its shells separated by '|': since
        /// 2026-10-10 the 240SX `96 wears the late-face fastback_96, the S13
        /// Silvias the 180SX shell - one starter family still. 2026-11-16: the S13
        /// Silvias wear the owner's own S13 notchback (coupe_88), same family.
        public static readonly string[] StarterBodies = { "nissan_180sx|fastback_96|coupe_88", "civic_eg" };

        /// <summary>Which StarterBodies family a shell key belongs to, or -1.</summary>
        public static int StarterBodyOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return -1;
            for (int i = 0; i < StarterBodies.Length; i++)
                if (System.Array.IndexOf(StarterBodies[i].Split('|'), key) >= 0) return i;
            return -1;
        }

        /// <summary>The rows the starter lanes draw one of this family from. A starter is a car that IS this body, by its
        /// hand rule (KeyFor(c, false)) AND as 12-05 drew it (KeyBeforeFit). The first keeps out the rows 12-05's mapping only
        /// PLACED on these bodies (a supermini wearing the Civic as a placeholder is not an EG Civic); the second keeps out a
        /// row whose own shell was a first build and wore another body. That is the SILEIGHTY: on 12-22 it got its own body
        /// back, but in this list it would move the draw of every seeded career, so better bodies
        /// (CarModelLibrary.OwnFit) do not count here. With PSX_CARS_OWN=0 the two keys are one.</summary>
        public static List<CarSpec> StarterPool(int body)
        {
            var pool = new List<CarSpec>();
            foreach (var c in CarCatalog.All)
                if (!c.IsRaceCar && StarterBodyOf(CarModelLibrary.KeyFor(c, false)) == body
                                 && StarterBodyOf(CarModelLibrary.KeyBeforeFit(c)) == body) pool.Add(c);
            return pool;
        }

        /// <summary>One car off each starter body, in a random order: the
        /// first for the BEATER lane, the second for USED. Nulls when the
        /// catalog has neither, so the price-band picks take over.</summary>
        static void PickStarters(out CarSpec rough, out CarSpec tidy)
        {
            rough = tidy = null;
            var picks = new List<CarSpec>();
            for (int b = 0; b < StarterBodies.Length; b++)
            {
                var pool = StarterPool(b);
                if (pool.Count > 0) picks.Add(pool[Random.Range(0, pool.Count)]);
            }
            if (picks.Count == 0) return;
            if (picks.Count == 2 && Random.value < 0.5f) picks.Reverse();
            rough = picks[0];
            tidy = picks.Count > 1 ? picks[1] : null;
        }

        public static void ApplyStartingLane(LifeState s, StartingLane lane)
        {
            if (lane == null || lane.spec == null) return;
            var car = MakeOwnedCar(s, lane.spec, lane.cond, lane.odoMiles, lane.price);
            s.activeCar = car.id;

            // H1287: the down payment happened before day one. Only the loan follows.
            if (lane.financed)
            {
                s.carLoans.Add(new CarLoan
                {
                    carId = car.id,
                    principal = lane.price - lane.down,
                    monthlyPayment = lane.monthly,
                    monthsRemaining = lane.months,
                    apr = lane.spec.price > 0 ? UsedLoanApr : NewLoanApr,
                });
            }

            // Beater guarantee: a rough car arrives with something already
            // wrong, so the garage is part of the game from the first morning.
            //
            // Hidden, like everything else nobody has looked at — but the
            // calendar says the car is not right, because the point of this
            // fault is to send a new player into the garage on day one and a
            // fault with no symptom at all would not do that.
            if (lane.cond <= 55)
            {
                var f = FaultCause.Stamp(FaultCatalog.RollWearFault(car, "engine", false, "wear", lane.spec.origin),
                                         FaultCause.PreviousOwner, s.day, car.odoMiles, "the starter car");
                if (f != null)
                {
                    car.faults.Add(f);
                    // R0b: THE SYMPTOM ONLY ("the <car> idles up and down once
                    // it's warm") - never the part, never what to do about it.
                    s.calendarLog.Add(LifeRules.LogDate(s.day) + ": the " + car.displayName + " " +
                                      FaultSymptoms.StarterSymptom(f.id));
                }
            }
        }
    }
}
