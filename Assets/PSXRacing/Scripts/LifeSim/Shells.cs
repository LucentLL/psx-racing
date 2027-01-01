using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// SHELLS (life152; owner, 2026-12-31, slide 9: "There should be opportunities to buy 'shells' from junkyard or Classifieds.
    /// Cars that do not run and need to be fixed up, parts replaced (or added) and body repaired and painted").
    ///
    /// Now and then a used car in the paper, and in about half the weeks one behind the salvage yard, is a car whose engine is
    /// dead. It leaves on a truck, whoever sells it. Everything wrong with it is something the game already knows and already
    /// repairs: the engine (a rebuild or a swap at the shop), the cooling, brakes, a worn-out gearbox, crushed ends with their
    /// lamps, a caved-in roof with its glass, rust, bare primer, and at the yard often no wheels (a used set is sold there).
    /// NOT in it, because nothing in the game could put them back: a missing gearbox, seats, doors.
    /// THE PRICE starts from what THIS car is worth when it is done, with its miles (<see cref="Done"/>): less the work anybody can see
    /// from outside, a third of it at most, but never so little that finishing it earns more than <see cref="MostEarned"/>.
    /// WHAT IS WRONG INSIDE IS NOT TOLD: the seller says that it does not run, and the rust, the dents, the primer and the missing
    /// wheels are there to see. Why it does not run, and what else is worn out, is found by looking (LOOK IT OVER, GET UNDER IT),
    /// or at home, as with every used car; what is found before he buys comes off the price (Viewings.Reprice).
    /// </summary>
    public static class Shells
    {
        public static bool On = Environment.GetEnvironmentVariable("PSX_SHELLS") != "0";
        /// <summary>The advert's word, which the page, the paper and the seller on the phone repeat.</summary>
        public const string Problem = "Does not run";
        public const string Story = "Seized. It was dead before you bought it.";
        /// <summary>One used advert in so many that could be one is one; a week in so many hundred for the yard.</summary>
        const int PaperOneIn = 6, YardPercent = 55;
        const float MinMiles = 45000f;
        /// <summary>Nobody sells a Cobra to a scrapyard: the dear ones are in the paper.</summary>
        const int YardMost = 40000;
        /// <summary>Primer: gray, red oxide, dark gray. Matte, as every worn-out finish is (PaintGloss).</summary>
        static readonly string[] Primers = { "#8A8A86", "#7A4334", "#4C4C4E" };

        static int Of(CarListing l) => Town.CitySpots.Hash(l.specId + "@" + l.expiresDay + "@" + Mathf.RoundToInt(l.odoMiles));

        /// <summary>The car behind the advert: the same one every time it is asked for.</summary>
        public static OwnedCar Car(LifeState s, CarListing l, string id)
        {
            var spec = CarCatalog.Get(l.specId);
            string family = FaultCatalog.Family(spec != null && !string.IsNullOrEmpty(spec.origin) ? spec.origin : "jpn");
            var r = new System.Random(Of(l));
            int today = s != null ? s.day : 0;
            var car = new OwnedCar
            {
                id = id, displayName = l.displayName, specId = l.specId, catalogPrice = spec != null ? spec.price : l.price,
                paidPrice = l.price, odoMiles = l.odoMiles, fuel = 2f,
                engine = 0f, tires = 8f + r.Next(12), carHP = 14f + r.Next(16), paint = 2f + r.Next(8),
                engineBlown = true, engineStory = Story,
                noWheels = l.yard && r.Next(100) < 60, dirt = 0.6f, coolant = 0f, radiator = 12f, hoses = 15f, fan = 40f,
            };
            if (car.noWheels) car.raised = (int)Toolbox.Raise.Stands;   // (it stands on stands there too)
            if (r.Next(100) < 65) car.paintSkin = Primers[r.Next(Primers.Length)];

            void Row(string faultId, bool seen = false)
            {
                if (faultId == null || car.faults.Exists(f => f.id == faultId)) return;
                var f = FaultCatalog.MakeById(faultId, family);
                if (f == null) return;
                if (seen) { f.hidden = false; f.diagnosed = true; }
                FaultCause.Stamp(f, seen ? FaultCause.Seller : FaultCause.PreviousOwner, today, l.odoMiles, seen ? Problem : null);
                car.faults.Add(f);
            }
            Row("cooling_fail");
            if (r.Next(100) < 45) Row("trans_slip");
            Row(family == "usa" ? "rotor_warp" : "sport_brake_wear");
            Row(FaultIds.ForProblem("Rusty bodywork", family), true);
            if (r.Next(100) < 35) Row("exhaust_damage");

            // the blow that took it off the road: rows as any crash writes them, so the picture, the body shop and the yard's panels know them
            int side = r.Next(2) == 0 ? -1 : 1, hit = r.Next(100);
            var c = new DamageBank.IncidentRec { hitId = 1 + (Of(l) & 0x3fffffff), kind = DamageModel.KHit, side = side, corner = -1, band = 2, dv = 11f, what = "before you had it" };
            void Hurt(string rowId, int stage, float mag, int zone, int sd) => c.rows.Add(new DamageBank.RowRec { id = rowId, stage = stage, mag = mag, zone = zone, side = sd, corner = -1 });
            if (hit < 45)
            {
                c.zone = DamageModel.ZFront;
                Hurt(DamageModel.PanelId, 3, 7f, c.zone, side);
                Hurt(DamageModel.LampId, 1, 0f, c.zone, side);
            }
            else if (hit < 70)
            {
                c.zone = DamageModel.ZRear;
                Hurt(DamageModel.PanelId, 3, 7f, c.zone, side);
                Hurt(DamageModel.LampId, 1, 0f, c.zone, side);
            }
            else if (hit < 88)
            {
                c.zone = DamageModel.ZSide;
                Hurt(DamageModel.PanelId, 3, 7f, c.zone, side);
            }
            else
            {
                c.zone = DamageModel.ZRoof;
                Hurt(DamageModel.GlassId, 2, 15f, c.zone, side);
            }
            DamageBank.ApplyIncident(null, car, c);
            foreach (var f in car.faults) if (f != null && f.hitId == c.hitId) { f.hidden = false; f.diagnosed = true; }   // (a crushed end is there for all to see)
            return car;
        }

        /// <summary>Has he had the hood up, so that he knows why it does not run?</summary>
        public static bool EngineSeen(Viewing v) => v != null && v.shell && (v.lookedOver || v.car != null && v.car.inspectDay >= 0);

        /// <summary>What it takes to have it on the road again, at the shops' prices: <paramref name="all"/>, or what is known.
        /// (What the full body work puts right is in its price.)</summary>
        public static int Work(LifeState s, OwnedCar car, bool swap, bool all)
        {
            int sum = LifeRules.EngineJobPrice(car, swap ? LifeRules.JobSwap : LifeRules.JobRebuild) + BodyShop.Price(s, car, BodyShop.Index(BodyShop.Full)) + Paint.Cost(car);
            foreach (var f in car.faults) if (f != null && (all || !f.hidden) && !FaultClass.ServiceClears(BodyShop.Full, f.id)) sum += f.cost;
            if (car.noWheels) sum += WheelSetPrice(car);
            return sum;
        }

        /// <summary>What it is worth when the work is done, by the figure every sale goes by (CarMarket.CarValue): its miles stay on it.</summary>
        public static int Done(CarSpec spec, float miles) => spec == null ? 0 : Mathf.RoundToInt(CarMarket.CarValue(new OwnedCar
            { catalogPrice = spec.price, odoMiles = miles, engine = 100f, tires = 70f, carHP = BodyShop.Straight, paint = 100f }) / 100f) * 100;

        /// <summary>THE ONE NUMBER of what a shell pays: the most that is left for him when he does it all, finds everything and waits
        /// for a good offer. About two and a half weeks go by meanwhile, so this is about $350 a day; a street race won is $500.</summary>
        public static int MostEarned = 6000;
        /// <summary>A good offer is nine tenths of what a car is worth (CarMarket.GenerateOffers: half to 95 %).</summary>
        const float GoodOffer = 0.9f;

        /// <summary>What they ask, or 0 when nobody could make it worth the work.</summary>
        static int Ask(LifeState s, CarListing l, CarSpec spec)
        {
            var car = Car(s, l, "shell#");
            int done = Done(spec, l.odoMiles), least = Mathf.Max(Room.ScrapValue(car) + 40, Mathf.RoundToInt(done * 0.08f)), price = Mathf.RoundToInt(done * 0.3f);
            // The paint and body bill goes by what he PAID for the car (LifeRules.ServiceListCost), so the price and the bill are found together.
            for (int i = 0; i < 4; i++)
            {
                car.paidPrice = price;
                int seen = Work(s, car, false, false);
                float ask = Mathf.Min(done * 0.8f - seen, done * 0.32f) * (l.yard ? 0.85f : 1f);   // (at the yard you take it as it lies)
                price = Mathf.RoundToInt(Mathf.Max(least, ask, done * GoodOffer - seen - MostEarned) / 25f) * 25;
            }
            car.paidPrice = price;
            return price + Work(s, car, true, true) <= done * GoodOffer ? price : 0;
        }

        /// <summary>The least a shell is let go for, haggled down and with every fault found: what still leaves <see cref="MostEarned"/> when all
        /// the work is done (a club's own price at a shop comes on top of that). A fifth off a dear one would be more than all the work.</summary>
        public static int Floor(OwnedCar car)
        {
            var spec = car != null ? CarCatalog.Get(car.specId) : null;
            if (spec == null) return 0;
            int paid = car.paidPrice, done = Done(spec, car.odoMiles), price = paid;
            for (int i = 0; i < 4; i++)
            {
                car.paidPrice = price;
                price = Mathf.Max(0, Mathf.RoundToInt(done * GoodOffer) - Work(null, car, false, true) - MostEarned);
            }
            car.paidPrice = paid;
            return price;
        }

        /// <summary>Bought as a shell and no engine has run in it since. Painted and left dead, one sold for two thirds of a sound car,
        /// more than finishing it paid: it is worth half of that at most, and never more than he has put into it. Every other car
        /// with a dead engine is worth what it always was.</summary>
        public static bool StillDead(OwnedCar car) => car != null && car.engineBlown && car.shellIn > 0;
        public const float DeadShare = 0.5f;

        /// <summary>Money for body or paint work on one (the shops' till, or material at home).</summary>
        public static void PutIn(OwnedCar car, int price) { if (StillDead(car) && price > 0) car.shellIn += price; }

        /// <summary>This advert is a shell, if one can be made of it at a price that makes sense.</summary>
        static bool Make(LifeState s, CarListing l, CarSpec spec)
        {
            string was = l.problem; int cond = l.cond, price = l.price;
            l.shell = true; l.problem = Problem; l.cond = 5 + Of(l) % 9;
            l.price = Ask(s, l, spec);
            if (l.price > 0) return true;
            l.shell = false; l.problem = was; l.cond = cond; l.price = price;
            return false;
        }

        /// <summary>A used advert on its way into the paper. No draw of the game's dice: the advert's own figures decide.</summary>
        public static void InThePaper(LifeState s, CarListing l, CarSpec spec)
        {
            if (!On || l == null || spec == null || l.isNew || l.odoMiles < MinMiles || Of(l) / 7 % PaperOneIn != 0) return;
            if (s.newspaper.Exists(x => x != null && x.shell)) return;
            Make(s, l, spec);
        }

        /// <summary>The yard's one, for the week (the same clock its wrecks turn over on).</summary>
        public static void AtTheYard(LifeState s)
        {
            if (!On || s == null || !CarCatalog.Ready) return;
            if (s.yardShells == null) s.yardShells = new List<CarListing>();
            s.yardShells.RemoveAll(l => l == null || l.LastDay < s.day);
            int week = s.day / 7 + 1;
            if (s.yardShellWeek == week) return;
            s.yardShellWeek = week;
            if (s.yardShells.Count > 0) return;
            var r = new System.Random(week * 104729 + Town.CitySpots.Hash(s.cars.Count > 0 ? s.cars[0].id : ""));
            if (r.Next(100) >= YardPercent) return;
            Roll(s, r, week * 7 - 1);
        }

        /// <summary>One car for the yard (also the checks' way to have one there).</summary>
        public static CarListing Roll(LifeState s, System.Random r, int lastDay)
        {
            int year = CarMarket.GameYear(s.day);
            for (int i = 0; i < 80; i++)
            {
                var spec = CarCatalog.All[r.Next(CarCatalog.All.Count)];
                if (spec.IsRaceCar || CarFacts.MarketOn && !CarFacts.CareerSells(spec) || spec.modelYear > year - 4 ) continue;
                var l = new CarListing
                {
                    specId = spec.id, displayName = spec.name, yard = true, expiresDay = lastDay,
                    odoMiles = Mathf.Max(MinMiles, Mathf.Round((year - spec.modelYear) * 12000f * (0.7f + 0.6f * (float)r.NextDouble()))) + r.Next(4000),
                };
                if (Done(spec, l.odoMiles) > YardMost) continue;
                if (!Make(s, l, spec)) continue;
                s.yardShells.Add(l);
                return l;
            }
            return null;
        }

        // ---- a used set of wheels: a car must never be stuck without ----
        public static int WheelSetPrice(OwnedCar car) => 180 + Mathf.Clamp(Mathf.RoundToInt((car != null ? car.catalogPrice : 0) * 0.008f / 5f) * 5, 0, 420);

        /// <summary>His own car without wheels, and no set in storage that goes on it.</summary>
        public static OwnedCar NeedsWheels(LifeState s) => !On ? null : s.cars.Find(c => c != null && c.noWheels && !s.wheelRack.Exists(k => WheelSets.NoFit(CarCatalog.Get(c), k) == null));

        public static string BuyWheelSet(LifeState s, OwnedCar car)
        {
            int price = WheelSetPrice(car);
            if (s.money < price) return "need " + MenuKit.Money(price);
            s.money -= price;
            s.wheelRack.Add(CarModelLibrary.KeyFor(CarCatalog.Get(car)));
            car.tires = Mathf.Max(car.tires, 45f);
            s.calendarLog.Add(LifeRules.CarLine(s, car) + "a used set of wheels from the yard " + MenuKit.Money(price));
            return null;
        }
    }
}
