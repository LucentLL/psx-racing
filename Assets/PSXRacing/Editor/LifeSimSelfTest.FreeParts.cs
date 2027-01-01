using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// SEATS, WEIGHT, BRAKES, A TURBO ON A BUILT NA ENGINE (life151; owner, 2026-12-30, slides 5, 6, 7 and 9): any seat, four jobs
    /// of weight in any order, better brakes warp less often, and the compression says how much boost an engine takes. Part of RunOwner1230.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        static CarSpec FpAe86 => CarCatalog.All.First(c => c.name.Contains("SPRINTER TRUENO") && c.name.Contains("AE86"));

        static OwnedCar FpOne(CarSpec spec, int na, bool blower = false, int pistons = 0) => new OwnedCar { id = "one", specId = spec.id, upPower = na, supercharged = blower, pistons = pistons };

        static OwnedCar FpCar(LifeState s, CarSpec spec, int na = 0, bool blower = false, int pistons = 0)
        {
            var c = FpOne(spec, na, blower, pistons);
            c.id = "fp" + s.cars.Count; c.displayName = spec.name; c.catalogPrice = c.paidPrice = spec.price;
            s.cars.Add(c);
            return c;
        }

        static LifeState FpState()
        {
            var s = LifeRules.SeedNewGame("FREEPARTS", 25, 0);
            s.money = 10000000; s.mechSkill = 100f; s.pendingParts.Clear();
            return s;
        }

        /// <summary>What is on the car's order, ordered, and the day it is ready.</summary>
        static string FpDo(LifeState s, OwnedCar c, CarSpec spec, bool shop = false)
        {
            string no = WorkOrder.Place(s, c, spec, WorkOrder.Items(s, c, spec), shop);
            if (no != null) return no;
            var jobs = s.pendingParts.Where(p => p.carId == c.id).ToList();
            if (jobs.Count > 0) s.day = jobs.Max(p => p.readyDay);
            WoTick(s);
            return null;
        }

        static void TestFreeSeats()
        {
            Line("ANY SEAT (owner, 12-30, slide 5)");
            var s = FpState();
            var spec = FpAe86;
            var car = FpCar(s, spec);
            PartShop.Line seat = WoLine("seat"), brakes = WoLine("brakes");
            int Price(int st) => Upgrades.PlanFrom(s, car, spec, Upgrades.Kind.Seat, st - 1, false).diyPrice;
            int Skill(int st) => WorkOrder.For(s, car, spec, seat, st).skill;
            Check(Price(1) < Price(2) && Price(2) < Price(3) && Price(3) < Price(4) && Skill(1) < Skill(2) && Skill(2) < Skill(3) && Skill(3) < Skill(4), "a better one costs more and is harder to fit", Price(1) + ", " + Price(2) + ", " + Price(3) + ", " + Price(4) + "; skill " + Skill(1) + " to " + Skill(4));
            WorkOrder.Pick(car, seat, 3);
            var it = WorkOrder.Items(s, car, spec).Single();
            Check(it.parts == Price(3) && it.work.Count == 1 && it.to == 3, "the third seat is bought alone, for its own price", it.parts);
            int kg0 = Upgrades.EffectiveKg(car, spec);
            Check(FpDo(s, car, spec) == null && car.upSeat == 3 && Upgrades.EffectiveKg(car, spec) == kg0 - CarTune.SeatSaves(3), "it is in the car, and the car is lighter by it", kg0 + " > " + Upgrades.EffectiveKg(car, spec) + " kg");
            int cash = s.money, want = Price(1), back = Price(3) / 2, brake = WorkOrder.For(s, car, spec, brakes, 1).parts;
            WorkOrder.Pick(car, seat, 1); WorkOrder.Pick(car, brakes, 1);
            Check(FpDo(s, car, spec) == null && car.upSeat == 1 && s.money == cash - want - brake + back, "a simpler one after it: that goes in, the old one sells for half", cash - s.money);
            Check(WorkOrder.For(s, car, spec, seat, 1) == null && WorkOrder.For(s, car, spec, seat, 4) != null, "the one that is in it cannot be bought again, any other can");
            WorkOrder.Pick(car, seat, 4);
            Check(WorkOrder.Place(s, car, spec, WorkOrder.Items(s, car, spec), false) == null && PartShop.PathRefusal(s, car, spec, seat) != null && WorkOrder.For(s, car, spec, seat, 2) == null, "while one is on its way no other is sold", PartShop.PathRefusal(s, car, spec, seat));
        }

        static void TestFreeWeight()
        {
            Line("WEIGHT: FOUR JOBS IN ANY ORDER (owner, 12-30, slide 6)");
            var s = FpState();
            var spec = FpAe86;
            var car = FpCar(s, spec);
            PartShop.Line strip = WoLine("strip"), wheels = WoLine("track_wheels"), light = WoLine("light_parts"), carbon = WoLine("carbon_panels"), brakes = WoLine("brakes");
            WorkOrder.Quote Quote(bool shop, params PartShop.Line[] ls) => WorkOrder.Of(s, car, spec, ls.Select(l => WorkOrder.For(s, car, spec, l, 1)).ToList(), shop);
            WorkOrder.Quote own = Quote(false, strip), at = Quote(true, strip);
            Check(own.total == 0 && own.days == 3 && WorkOrder.For(s, car, spec, strip, 1).skill == 0 && at.parts == 0 && at.labor > 0 && at.days == 1, "stripping it is free and takes him three days, no skill; the shop wants its labor", own.days + " days; shop " + at.labor + ", " + at.days + " day");
            int alone = Quote(false, brakes).days, both = Quote(false, strip, brakes).days;
            Check(both < own.days + alone && both >= 3, "with brakes on the same order he strips while the parts are on their way", alone + " and " + own.days + " alone, together " + both);
            float skill = s.mechSkill; s.mechSkill = 0f;
            Check(Quote(false, strip).no == null, "a beginner can do it", Quote(false, strip).no);
            s.mechSkill = skill;
            int kg = Upgrades.EffectiveKg(car, spec), all = 0;
            foreach (var l in new[] { carbon, strip, light, wheels })
            {
                WorkOrder.Pick(car, l, 1);
                int cost = WorkOrder.Items(s, car, spec).Single().parts, cash = s.money;
                string no = FpDo(s, car, spec);
                int now = Upgrades.EffectiveKg(car, spec);
                all++;
                Check(no == null && now < kg && Upgrades.Bought(car, l.mod.Value) && Upgrades.GetStage(car, Upgrades.Kind.Weight) == all && s.money == cash - cost, l.name + ": done, lighter", kg + " > " + now + " kg, " + cost);
                kg = now;
            }
            Check(kg == CarTune.WeightAtStage(spec.kg, spec.minKg, 4) && !Upgrades.OfferFor(s, car, spec, Upgrades.Mod.TrackWheels).available, "all four: the lightest the car can be, as before; nothing is sold twice", kg + " kg");

            // every car: the four jobs are the four old stages together, whatever the order; an old code keeps its weight
            string off = null;
            foreach (var c in CarCatalog.All)
            {
                if (c.kg <= 0) continue;
                int least = CarTune.WeightAtStage(c.kg, c.minKg, 4);
                for (int m = 0; m < 16; m++)
                {
                    int code = CarTune.WeightCode(m), w = CarTune.WeightAtStage(c.kg, c.minKg, code);
                    if (CarTune.WeightMask(code) != m || w > c.kg || w < least || m == 15 && w != least) off = off ?? c.id + " " + m + ": " + w;
                }
                for (int st = 0; st <= 4; st++)
                {
                    int was = Mathf.RoundToInt(Mathf.Lerp(c.kg, least, st / 4f)), w = CarTune.WeightAtStage(c.kg, c.minKg, st);
                    if (st != 1 && Mathf.Abs(was - w) > 1 || w > was + 1) off = off ?? c.id + " stage " + st + ": " + was + " > " + w;
                }
            }
            Check(off == null, "every car: a career's old weight stages keep their weight (stage 1 gets lighter), any set of jobs lies between stock and fully built", off);

            // a used part is one of the jobs, whatever is done already
            s = FpState(); car = FpCar(s, spec);
            var used = new SparePart { id = "w1", label = "USED WHEELS", upgradeKind = "weight", maxStage = 2, grade = 80, stat = "engine" };
            var panel = new SparePart { id = "w2", label = "USED CARBON", upgradeKind = "weight", maxStage = 4, grade = 80, stat = "engine" };
            s.partsShelf.Add(used); s.partsShelf.Add(panel);
            Check(Spares.ForUpgrade(s, car, Upgrades.Kind.Weight, Upgrades.Mod.TrackWheels) == used && Spares.ForUpgrade(s, car, Upgrades.Kind.Weight, Upgrades.Mod.CarbonPanels) == panel, "a used set of wheels and a used panel on his shelf are offered each on its own page");
            string fit = Spares.Fit(s, car, panel, false);
            if (s.pendingParts.Count > 0) { s.day = s.pendingParts.Max(p => p.readyDay); WoTick(s); }
            Check(fit == null && Upgrades.Bought(car, Upgrades.Mod.CarbonPanels) && !Upgrades.Bought(car, Upgrades.Mod.TrackWheels) && Upgrades.GetStage(car, Upgrades.Kind.Weight) == 1, "the used carbon goes on first, and only that is on the car", fit ?? "code " + car.upWeight);
        }

        /// <summary>A blown engine's power as the line was before the compression rule (PC150).</summary>
        static int FpAsBefore(CarSpec spec, int stage) => Mathf.RoundToInt(spec.HpAtStage(stage, false) * EnginePaths.BlowerGain(spec).x);

        static void TestBrakeWear()
        {
            Line("BRAKES (owner, 12-30, slide 7): slots spare the brakes, the diameter brakes harder");
            float W(int st) => FaultCatalog.BrakeWearSpared(st);
            Check(W(0) == 0f && W(1) == 0f && W(2) > 0f && W(3) > W(2) && W(4) > W(3), "pads wear as ever, slotted and bigger rotors less, race brakes least");
            var spec = FpAe86;
            var was = Random.state;
            int[] warped = new int[2], others = new int[2];
            for (int built = 0; built < 2; built++)
            {
                Random.InitState(1230);
                foreach (string stat in new[] { "tires", "engine", "coolant" })
                    for (int i = 0; i < 6000; i++)
                    {
                        var f = FaultCatalog.RollWearFault(new OwnedCar { id = "bw", specId = spec.id, upBrakes = built * 4, brakeWear = 100f }, stat, false);
                        if (f == null) continue;
                        if (f.id == "rotor_warp" || f.id == "sport_brake_wear") warped[built]++; else others[built]++;
                    }
            }
            Random.state = was;
            Check(warped[0] > 100 && warped[1] < warped[0] * 0.55f && warped[1] > warped[0] * 0.25f, "warped rotors and worn brakes come that much less often with race brakes", warped[0] + " > " + warped[1]);
            Check(Mathf.Abs(others[0] - others[1]) < others[0] * 0.05f, "everything else comes as ever", others[0] + ", " + others[1]);

            // a career from before (the coordinator, 12-30): no Japanese car has worn brakes from one day to the next
            int worn = 0, all = 0;
            Random.InitState(1231);
            for (int i = 0; i < 6000; i++)
            {
                var f = FaultCatalog.RollWearFault(new OwnedCar { id = "bw", specId = spec.id, odoMiles = 190000f, tires = 1f }, "tires", i % 2 == 0);
                if (f != null) { all++; if (FaultCatalog.IsBrakeWear(f.id)) worn++; }
            }
            Check(worn == 0 && all > 5000, "a Japanese car of an older career, its tires gone, 190,000 miles: never worn brakes on its first drives", worn + " of " + all);
            {
                var s = FpState();
                var c = FpCar(s, spec);
                s.activeCar = c.id;
                float km = 0f, first = 0f; int legs = 0;
                Random.InitState(1232);
                bool Brakes() => c.faults.Exists(f => FaultCatalog.IsBrakeWear(f.id));
                for (; legs < 400 && !Brakes(); legs++)
                {
                    c.faults.Clear(); c.tires = 10f; c.engine = c.carHP = c.fuel = 100f; c.odoMiles = 190000f;
                    RaceHandoff.ClearAll();
                    RaceHandoff.FromLifeSim = RaceHandoff.ResultReady = RaceHandoff.CommuteLeg = RaceHandoff.FreeRoam = true;
                    RaceHandoff.CarId = c.id; RaceHandoff.MetersDriven = 2000f;
                    if (legs == 0) first = c.brakeWear;
                    LifeRules.ApplyRaceResult(s);
                    km += 2f;
                }
                Check(first == 0f && Brakes() && km > 19f, "the same car driven on worn tires in legs of 2 km: they start at nothing and wear with the road", "after " + km + " km");
                RaceHandoff.ClearAll(); RaceHandoff.FromLifeSim = RaceHandoff.ResultReady = RaceHandoff.CommuteLeg = RaceHandoff.FreeRoam = true;
                RaceHandoff.CarId = c.id; RaceHandoff.MetersDriven = 2000f;
                LifeRules.ApplyRaceResult(s);
                Check(c.brakeWear == 0f, "the pads that are fitted then start at nothing again", c.brakeWear);
                c.faults.Clear(); c.brakeWear = 80f;
                Upgrades.Finish(s, c, spec, Upgrades.Kind.Brakes, 2);
                Check(c.brakeWear == 0f && c.upBrakes == 2, "and so do those of a brake stage", c.brakeWear);
                RaceHandoff.ClearAll();
                Random.state = was;
            }
            string one = Upgrades.StageNames[(int)Upgrades.Kind.Brakes][1];
            Check(one.Contains("PADS") && one.Contains("LINES"), "stage 1 is pads and lines, not a fluid change", one);
        }

        static void TestCompression()
        {
            Line("COMPRESSION (owner, 12-30, slide 9): a turbo or a blower on a built NA engine");
            var s = FpState();
            // the figures the coordinator agreed to, AE86 and SiR-II since 12-31 on the builds without boost that came down (one hp of rounding): NA 4; blower on NA 3, NA 4; the same with the pistons (0: not named); the kit on NA 4
            foreach (var (name, na4, b3, b4, p3, p4, kit) in new[] { ("SPRINTER TRUENO GT-APEX (AE86)", 173, 198, 198, 198, 203, 198), ("SiR-II", 211, 243, 243, 0, 0, 243), ("NSX", 347, 398, 399, 0, 0, 399) })
            {
                var spec = CarCatalog.All.Where(c => c.CanFitTurboKit && !c.IsRaceCar && c.name.Contains(name)).OrderBy(c => Mathf.Abs(CarSpec.ToHp(c.HpAtStage(4, false)) - na4)).FirstOrDefault();
                if (spec == null) { Check(false, name + " is in the catalog"); continue; }
                int Hp(OwnedCar c) => CarSpec.ToHp(Upgrades.EffectiveHp(c, spec));
                var k = FpOne(spec, 1); k.turbo = true; k.naUnder = 4;
                int[] got = { Hp(FpOne(spec, 4)), Hp(FpOne(spec, 3, true)), Hp(FpOne(spec, 4, true)), Hp(FpOne(spec, 3, true, 1)), Hp(FpOne(spec, 4, true, 1)), Hp(k) }, want = { na4, b3, b4, p3, p4, kit };
                Check(got.Zip(want, (g, w) => w == 0 || Mathf.Abs(g - w) <= 1).All(x => x), name + ": the figures that were agreed", spec.name + ": " + string.Join(", ", got) + " of " + string.Join(", ", want));
            }

            string over = null, less = null, moved = null, weaker = null; int capped = 0, cars = 0;
            foreach (var spec in CarCatalog.All)
            {
                if (!spec.CanFitTurboKit || spec.hp <= 0) continue;
                cars++;
                for (int na = 0; na <= 4; na++)
                {
                    bool high = na >= CarTune.HighComp;
                    int bare = Upgrades.EffectiveHp(FpOne(spec, na), spec), cap = high ? spec.CapHp(na) : 0;
                    int held = Upgrades.EffectiveHp(FpOne(spec, na, true), spec), free = Upgrades.EffectiveHp(FpOne(spec, na, true, 1), spec);
                    if (high && held > cap + 1) over = over ?? spec.id + " NA " + na + ": blower " + held + " over " + cap;
                    if (held > free) less = less ?? spec.id + " NA " + na;
                    if (!high && held != free) moved = moved ?? spec.id + " NA " + na;
                    if (held < free) capped++;
                    if (!high) continue;
                    var k = FpOne(spec, 1); k.turbo = true; k.naUnder = na;
                    if (Upgrades.EffectiveHp(k, spec) <= bare) weaker = weaker ?? spec.id + " NA " + na;
                }
            }
            Check(over == null, "on a high-compression engine no blower gives more than a turbo may", over);
            Check(less == null && moved == null, "the pistons never cost power, and a normal engine takes all of a blower without them", less ?? moved);
            Check(weaker == null && cars > 140, "a turbo on a built engine is always worth something", weaker ?? cars + " cars, a blower is held back on " + capped + " builds");

            // ---- the kit on the four builds ----
            var ae = FpAe86;
            PartShop.Line kitL = WoLine("turbo_kit"), pist = WoLine("pistons"), blow = WoLine("supercharger"), naL = WoLine("engine_na");
            foreach (int na in new[] { 1, 2 })
            {
                var c = FpCar(s, ae, na);
                int cash = s.money, trade = Upgrades.KitTradeIn(s, c, ae);
                WorkOrder.Pick(c, kitL, 2);
                int cost = WorkOrder.Of(s, c, ae, WorkOrder.Items(s, c, ae), false).total;
                string no = FpDo(s, c, ae);
                Check(no == null && trade > 0 && c.turbo && c.naUnder == 0 && c.upPower == 2 && s.money == cash - cost + trade && Upgrades.EffectiveHp(c, ae) == ae.HpAtStage(2, true), "on NA stage " + na + " the NA parts come off and sell, then it is the turbo ladder as ever", no ?? cost + " - " + trade + ", " + CarSpec.ToHp(Upgrades.EffectiveHp(c, ae)) + " hp");
            }
            foreach (int na in new[] { 3, 4 })
            {
                var c = FpCar(s, ae, na);
                int was = Upgrades.EffectiveHp(c, ae), money = s.money;
                Check(Upgrades.KitTradeIn(s, c, ae) == 0 && PartShop.StageRefusal(s, c, ae, kitL, 2) == Upgrades.CompHigh && PartShop.StageRefusal(s, c, ae, kitL, 1) == null, "NA stage " + na + ": the kit goes on it, its second stage is too much boost");
                WorkOrder.Pick(c, kitL, 4);
                Check(WorkOrder.Items(s, c, ae).Single().to == 1, "so the order stops at the first");
                WorkOrder.Pick(c, pist, 1);
                var two = WorkOrder.Items(s, c, ae);
                Check(two.Count == 2 && two.First(i => i.line == kitL).to == 4 && WorkOrder.Of(s, c, ae, two, false).no == null, "with the pistons on the order all of it can be had", string.Join(", ", two.Select(i => i.line.key + ":" + i.to)));
                WorkOrder.Pick(c, pist, 0); WorkOrder.Pick(c, kitL, 1);
                string no = FpDo(s, c, ae);
                Check(no == null && c.turbo && c.naUnder == na && c.upPower == 1 && Upgrades.EffectiveHp(c, ae) == ae.CapHp(na) && Upgrades.EffectiveHp(c, ae) > was && EnginePaths.On(c, ae) == EnginePaths.Path.Turbo, "fitted: the build stays under it, the power stops at the compression", no ?? CarSpec.ToHp(was) + " > " + CarSpec.ToHp(Upgrades.EffectiveHp(c, ae)) + " hp");
                WorkOrder.Pick(c, pist, 1);
                no = FpDo(s, c, ae);
                Check(no == null && c.pistons == 1 && Upgrades.EffectiveHp(c, ae) >= ae.CapHp(na), "the pistons after it: nothing is lost", no ?? "stage " + c.upPower + ", " + CarSpec.ToHp(Upgrades.EffectiveHp(c, ae)) + " hp");
                WorkOrder.Pick(c, kitL, 4);
                no = FpDo(s, c, ae);
                Check(no == null && c.upPower == 4 && Upgrades.EffectiveHp(c, ae) == ae.HpAtStage(4, true), "and the stages behind it give all of the turbo's power", no ?? CarSpec.ToHp(Upgrades.EffectiveHp(c, ae)) + " hp");
                int paid = money - s.money, back = Upgrades.RevertRefund(s, c, ae), naHalf = Enumerable.Range(0, na).Sum(f => Upgrades.PlanFrom(s, FpOne(ae, 0), ae, Upgrades.Kind.Power, f, false).diyPrice / 2);
                Check(Upgrades.RevertEngine(s, c, ae, out int got) == null && got == back && c.naUnder == 0 && c.pistons == 0 && !c.turbo && Upgrades.EffectiveHp(c, ae) == ae.hp && back <= paid / 2 + naHalf + 8 && back > naHalf, "back to stock: turbo, NA build and pistons come off for half of what they cost", back + ": half of " + paid + " and " + naHalf);
            }
            {
                var c = FpCar(s, ae);
                var offer = Upgrades.OfferFor(s, c, ae, Upgrades.Mod.LowPistons);
                Check(WorkOrder.For(s, c, ae, pist, 1) == null && !offer.available, "a stock engine needs no such pistons", offer.blockedReason);
                WorkOrder.Pick(c, naL, 4); WorkOrder.Pick(c, blow, 1); WorkOrder.Pick(c, pist, 1);
                int n = WorkOrder.Items(s, c, ae).Count;
                string no = FpDo(s, c, ae, true);
                Check(n == 3 && no == null && c.upPower == 4 && c.supercharged && c.pistons == 1 && Upgrades.EffectiveHp(c, ae) == FpAsBefore(ae, 4), "NA to stage 4, the blower and the pistons on one order at the shop", no ?? n + " lines, " + CarSpec.ToHp(Upgrades.EffectiveHp(c, ae)) + " hp");
            }

            // ---- the race builds the garage's engine and weight ----
            string road = null;
            var plain = TuneBenchCar(ae); plain.ApplySpec(ae, default);
            float stock = plain.GetComponent<Rigidbody>().mass;
            TuneDrop(plain);
            foreach (var (na, blower, kit, pistons) in new[] { (4, true, 0, 0), (4, true, 0, 1), (3, true, 0, 2), (4, false, 1, 0), (3, false, 1, 0), (4, false, 3, 1), (0, true, 0, 0) })
            {
                var c = FpCar(s, ae, kit > 0 ? kit : na, blower, pistons);
                if (kit > 0) { c.turbo = true; c.naUnder = na; }
                c.upSeat = 4; c.upWeight = CarTune.WeightCode(0b1010);
                LifeHomeScreen.FillCarRequestFor(s, c);
                RaceHandoff.CarSpecId = c.specId;
                var ctl = TuneBenchCar(ae);
                ctl.supercharged = RaceHandoff.Supercharged; ctl.turboKit = RaceHandoff.TurboKit;
                ctl.ApplySpec(ae, RaceHandoffApplier.StagesFromHandoff());
                var e = ctl.Engine;
                float hpOff = 0f, kgOff = stock - ctl.GetComponent<Rigidbody>().mass - (Upgrades.EffectiveKg(FpOne(ae, 0), ae) - Upgrades.EffectiveKg(c, ae)), vOff = ctl.BuildTopSpeedMps - Upgrades.EffectiveTopSpeedMps(c, ae);
                foreach (var v in EnginePaths.CurveNow(c, ae)) hpOff = Mathf.Max(hpOff, Mathf.Abs(e.Crank(v.x, 1f, e.Share(e.FullBoost(v.x))) * v.x / 7120.91f - v.y));
                TuneDrop(ctl);
                if (hpOff > 0.6f || Mathf.Abs(kgOff) > 0.6f || Mathf.Abs(vOff) > 0.01f) road = road ?? "NA " + na + (blower ? " blower" : "") + (kit > 0 ? " kit " + kit : "") + " pistons " + pistons + ": " + hpOff.ToString("0.0") + " hp, " + kgOff.ToString("0.0") + " kg, " + vOff.ToString("0.00") + " m/s apart";
            }
            RaceHandoff.ClearAll();
            Check(road == null && RaceHandoff.UpUnder == 0 && !RaceHandoff.CompLimit, "on the road it is the engine, the weight and the top speed of the garage, and the next car does not inherit it", road);
        }

        static void TestFreePartsOldSave()
        {
            Line("AN OLDER CAREER: its blower, its weight stages, its seats, a job booked");
            var spec = FpAe86;
            var s = BenchLoad(BenchWorld(100f), out _);
            s.cars.Clear(); s.pendingParts.Clear();
            OwnedCar blown = FpCar(s, spec, 4, true), light = FpCar(s, spec), turbo = FpCar(s, spec, 3), plain = FpCar(s, spec, 4);
            light.upWeight = 2; light.upSeat = 2; turbo.turbo = true;
            s.activeCar = blown.id;
            s.pendingParts.Add(new PendingPart { carId = light.id, faultId = "", label = "WEIGHT STAGE 3", stat = "engine", readyDay = s.day + 3, venue = CarWhere.VenueDiy, upgradeKind = "weight", upgradeStage = 3 });
            s.pendingParts.Add(new PendingPart { carId = plain.id, faultId = "", label = "SUPERCHARGER", stat = "engine", readyDay = s.day + 3, venue = CarWhere.VenueDiy, upgradeKind = "mod:Supercharger", upgradeStage = 1 });
            s.saveVersion = 38;
            string old = System.Text.RegularExpressions.Regex.Replace(JsonUtility.ToJson(s), ",\"(naUnder|pistons|brakeWear)\":[\\d.]+", "");
            Check(!old.Contains("pistons") && !old.Contains("naUnder") && !old.Contains("brakeWear"), "(the save has never heard of them)");
            int cash = s.money;
            s = JsonUtility.FromJson<LifeState>(old);
            LifeSimManager.Migrate(s);
            blown = s.cars[0]; light = s.cars[1]; turbo = s.cars[2]; plain = s.cars[3];
            Check(s.saveVersion == LifeSimManager.CodeVersion && s.money == cash && blown.pistons == 2 && light.pistons == 0 && turbo.pistons == 0 && plain.pistons == 2, "version 39: low-compression pistons are in the engine that has a blower, and in the one it is booked for", "v" + s.saveVersion + ", " + string.Join(" ", s.cars.Select(c => c.pistons)));
            Check(s.cars.All(c => c.brakeWear == 0f), "every car of it starts with sound brakes");
            EnginePaths.Peak(spec, 4, true, false, out int full, out _, out _);
            Check(CarSpec.ToHp(Upgrades.EffectiveHp(blown, spec)) == full && Upgrades.EffectiveHp(blown, spec) == FpAsBefore(spec, 4), "it makes what it made", full + " hp");
            Check(turbo.naUnder == 0 && Upgrades.EffectiveHp(turbo, spec) == spec.HpAtStage(3, true), "a turbo car stays the car it was", CarSpec.ToHp(Upgrades.EffectiveHp(turbo, spec)) + " hp");
            Check(light.upSeat == 2 && Upgrades.GetStage(light, Upgrades.Kind.Weight) == 2 && Upgrades.Bought(light, Upgrades.Mod.StripInterior) && Upgrades.Bought(light, Upgrades.Mod.TrackWheels) && !Upgrades.Bought(light, Upgrades.Mod.LightParts), "weight stage 2 is the first two jobs");
            Check(Upgrades.ModJob(s, light, Upgrades.Mod.LightParts) != null && !Upgrades.OfferFor(s, light, spec, Upgrades.Mod.LightParts).available && WorkOrder.For(s, light, spec, WoLine("carbon_panels"), 1) != null, "stage 3 is booked: that job is on its way and not sold again, the carbon is open");
            s.day += 3; WoTick(s);
            Check(Upgrades.GetStage(light, Upgrades.Kind.Weight) == 3 && Upgrades.Bought(light, Upgrades.Mod.LightParts) && plain.supercharged && CarSpec.ToHp(Upgrades.EffectiveHp(plain, spec)) == full, "the jobs come on, the blower gives all it was sold for", "code " + light.upWeight + ", " + CarSpec.ToHp(Upgrades.EffectiveHp(plain, spec)) + " hp");
            int half = Upgrades.RevertRefund(s, blown, spec); blown.pistons = 0;
            Check(half == Upgrades.RevertRefund(s, blown, spec), "pistons he never paid for pay nothing back"); blown.pistons = 2;
            string once = JsonUtility.ToJson(s);
            LifeSimManager.Migrate(s);
            LifeSimManager.MigrateToPistons(s);
            LifeSimManager.MigrateToShells(s);   // (v40: each step stamps its own number)
            LifeSimManager.MigrateToWear(s); LifeSimManager.MigrateToDriverFile(s); LifeSimManager.MigrateToCloset(s);
            Check(JsonUtility.ToJson(s) == once, "a second pass changes nothing");
        }

        /// <summary>The wheels' text counts with the car's own weight (owner, 12-30, 18:03: track wheels, the same look, lighter metal).</summary>
        static void TestTrackWheelWords()
        {
            Line("TRACK WHEELS: each car's own number, no maker and no spoke count");
            if (!CarCatalog.Ready) { Check(false, "the catalog loads"); return; }
            var line = WoLine("track_wheels");
            var bad = new List<string>(); int n = 0, least = 99, most = 0; string longest = "";
            foreach (var c in CarCatalog.All)
            {
                if (!PartShop.Offered(c, line)) continue;
                string t = PartShop.About(c, line, 1);
                var m = System.Text.RegularExpressions.Regex.Match(t, @"each corner is (\d+) (lb|kg) lighter");
                float whole = Upgrades.WeightIn(c.kg) - Upgrades.WeightIn(CarTune.WeightAtStage(c.kg, c.minKg, CarTune.WeightCode(2)));
                int one = m.Success ? int.Parse(m.Groups[1].Value) : 0;
                if (!m.Success || Mathf.Abs(one * 4 - whole) > 3f || t.IndexOf("spoke", System.StringComparison.OrdinalIgnoreCase) >= 0) bad.Add(c.id + ": " + whole + " a set, " + t);
                least = Mathf.Min(least, one); most = Mathf.Max(most, one); n++;
                if (t.Length > longest.Length) longest = t;
            }
            Check(n > 50 && bad.Count == 0, "every car's page names a quarter of what the set takes off that car", bad.Count == 0 ? n + " cars, " + least + " to " + most + " a corner; " + longest : string.Join(" | ", bad.Take(4)));
        }

        /// <summary>A part lies fully inside its frame: every file's part inside the room the page keeps for it, and every page keeps it.</summary>
        static void TestPartPictures()
        {
            Line("THE PARTS' PICTURES: all of the part, in every window");
            float lo = (1f - LifeHomeScreen.PartRoom) * 0.5f, hi = 1f - lo;
            var off = new List<string>(); int n = 0;
            foreach (string f in System.IO.Directory.GetFiles(Application.dataPath + "/PSXRacing/Resources/PartPics", "*.jpg"))
            {
                var t = new Texture2D(2, 2);
                t.LoadImage(System.IO.File.ReadAllBytes(f));
                var px = t.GetPixels32();
                int w = t.width, h = t.height, x0 = w, x1 = 0, y0 = h, y1 = 0; bool edge = false;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        byte b = px[y * w + x].g;
                        if ((x == 0 || y == 0 || x == w - 1 || y == h - 1) && b > 6) edge = true;
                        if (b > 14) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
                    }
                if (edge || x0 < lo * w || x1 > hi * w || y0 < lo * h || y1 > hi * h) off.Add(System.IO.Path.GetFileName(f));
                var used = Resources.Load<Texture2D>("PartPics/" + System.IO.Path.GetFileNameWithoutExtension(f));
                if (used == null || used.wrapMode != TextureWrapMode.Clamp) off.Add(System.IO.Path.GetFileName(f) + " not clamped");
                Object.DestroyImmediate(t);
                n++;
            }
            Check(n >= 39 && off.Count == 0, "every file: the part in the middle, black to its edges", off.Count == 0 ? n + " pictures" : string.Join(", ", off));

            string world = BenchWorld(100f);
            foreach (var (what, size) in HandSizes)
            {
                var s = BenchLoad(world, out _);
                s.cars.Clear(); s.pendingParts.Clear(); s.money = 200000; s.mechSkill = 100f;
                var car = CarMarket.MakeOwnedCar(s, FpAe86, 95, 40000f, FpAe86.price);
                s.activeCar = car.id;
                string cut = null; int seen = 0;
                void See(PageHand p, string page)
                {
                    foreach (var r in p.screen.GetComponentsInChildren<UnityEngine.UI.RawImage>())
                    {
                        if (r.name != "PartPic" || r.texture == null) continue;
                        seen++;
                        var uv = r.uvRect; var box = r.rectTransform.rect;
                        float bent = uv.width * r.texture.width / box.width / (uv.height * r.texture.height / box.height);
                        if (uv.xMin > lo + 1e-3f || uv.xMax < hi - 1e-3f || uv.yMin > lo + 1e-3f || uv.yMax < hi - 1e-3f || Mathf.Abs(bent - 1f) > 0.01f) cut = cut ?? page + " " + uv;
                    }
                }
                foreach (var l in PartShop.AllLines)
                {
                    if (!PartShop.Offered(FpAe86, l)) continue;
                    for (int st = l.IsLadder ? 1 : 0; st <= (l.IsLadder ? PartShop.MaxStage(l) : 0); st++)
                        using (var p = new PageHand("partline", size, ("garageCarId", car.id), ("partGroup", l.group), ("partLine", l.key), ("partStage", st))) See(p, l.key + " " + st);
                }
                foreach (PartShop.Group g in System.Enum.GetValues(typeof(PartShop.Group)))
                    if (g != PartShop.Group.Engine && PartShop.LinesOf(FpAe86, g).Count > 1)
                        using (var p = new PageHand("partgroup", size, ("garageCarId", car.id), ("partGroup", g))) See(p, g.ToString());
                Check(cut == null && seen > 25, what + ": all of the part in its frame on every parts page, nothing stretched", cut ?? seen + " pages");
            }
        }

        static void TestFreePartsPage()
        {
            string world = BenchWorld(100f);
            var ae = FpAe86;
            foreach (var (what, size) in HandSizes)
            {
                Line("SEATS, WEIGHT, COMPRESSION, " + what + " window");
                var s = BenchLoad(world, out _);
                s.cars.Clear(); s.pendingParts.Clear(); s.money = 200000; s.mechSkill = 100f;
                var car = CarMarket.MakeOwnedCar(s, ae, 95, 40000f, ae.price);
                s.activeCar = car.id;
                string Text(PageHand p) => p.Words().Replace('\n', '|');
                using (var p = new PageHand("partline", size, ("garageCarId", car.id), ("partGroup", PartShop.Group.Seat), ("partLine", "seat")))
                {
                    Check(p.Has("stage4") && p.Press("stage4") && p.Says("FIXED-BACK") && p.Has("BUY") && !p.Says("STAGES 1 TO") && !p.Says("|NEXT"), what + ": the fourth seat at once, no stages in between", Text(p));
                    string over = p.Overlap("stage1", "stage2", "stage3", "stage4", "way_diy", "way_shop", "BUY", "toorder");
                    Check(p.Says(MenuKit.Money(Upgrades.PlanFrom(s, car, ae, Upgrades.Kind.Seat, 3, false).diyPrice)) && over == null, what + ": its own price; none on another", over);
                    Check(p.Press("toorder") && p.Press("stage2") && p.Press("toorder") && WorkOrder.Picked(car, WoLine("seat")) == 2, what + ": another one instead of it on the order", WorkOrder.Picked(car, WoLine("seat")));
                }
                car.upSeat = 3; WorkOrder.Pick(car, WoLine("seat"), 0);
                using (var p = new PageHand("tune", size, ("garageCarId", car.id)))
                {
                    Check(p.Press("WEIGHT") && p.Get<string>("tab") == "partgroup" && new[] { "part_strip", "part_track_wheels", "part_light_parts", "part_carbon_panels" }.All(p.Has) && p.Says("FREE"), what + ": weight: four jobs beside each other, the first one free", p.Buttons());
                    Check(p.Press("part_strip") && p.Says("ANYBODY CAN DO IT") && p.Says("FREE") && p.Has("BUY") && !p.Has("stage1"), what + ": stripping it: free, his work", Text(p));
                    int cash = s.money;
                    Check(p.Press("BUY") && s.money == cash && Upgrades.ModJob(s, car, Upgrades.Mod.StripInterior) != null && p.Says("ON ITS WAY"), what + ": begun, nothing paid, ready in days", Upgrades.ModJob(s, car, Upgrades.Mod.StripInterior)?.readyDay - s.day);
                    p.Call("GoBack");
                    Check(p.Says("TRACK WHEELS") && p.Says("SAME LOOK, CAST IN MAGNESIUM") && !p.Says("SPOKE"), what + ": the wheels are track wheels, no spokes counted", Text(p));
                    Check(p.Press("part_track_wheels") && p.Says("any other aftermarket wheel") && p.Says("each corner is 7 lb lighter"), what + ": the same look, 7 lb lighter at each corner of this car", Text(p));
                }
                s.pendingParts.Clear();

                // an NA build, high compression
                Upgrades.SetStage(car, Upgrades.Kind.Power, 4);
                using (var p = new PageHand("enginepaths", size, ("garageCarId", car.id)))
                {
                    Check(p.Says("VERY HIGH COMPRESSION") && p.Says("OPEN: GOES ON YOUR NA BUILD") && p.Has("way_turbo") && p.Overlap("way_natural", "way_turbo", "way_blower") == null, what + ": the engine's page says the compression, the turbo's way is open", Text(p));
                    Check(p.Press("way_turbo") && p.Get<string>("partLine") == "turbo_kit" && p.Says("COMPRESSION: very high") && p.Says(CarSpec.ToHp(ae.CapHp(4)) + " hp") && p.Has("stage5") && p.Has("BUY"), what + ": the kit: what the compression lets it give, said before he pays", Text(p));
                    string over = p.Overlap("stage1", "stage5", "stage2", "stage3", "stage4", "way_diy", "way_shop", "BUY", "toorder");
                    Check(over == null, what + ": none on another", over);
                    Check(p.Press("stage3") && !p.Has("BUY") && p.Says("TOO MUCH COMPRESSION") && p.Press("topistons") && p.Get<string>("partLine") == "pistons" && p.Says("LOW-COMPRESSION PISTONS"), what + ": a later stage: why not, and the way to the pistons", p.Buttons());
                    Check(p.Has("stage1") && p.Has("stage5"), what + ": their page keeps the chain they stand in", p.Buttons());
                }
                car.supercharged = true; car.pistons = 2;
                using (var p = new PageHand("enginepaths", size, ("garageCarId", car.id)))
                {
                    Check(p.Says("LOW-COMPRESSION PISTONS ARE IN IT") || p.Says("LOW COMPRESSION"), what + ": a blower from before: the page says what is in the engine", Text(p));
                    Check(p.Press("way_blower") && p.Has("stage0") && p.Press("stage5") && p.Says("since the blower went on") && !p.Has("BUY"), what + ": and their own page says since when", Text(p));
                    string over = p.Overlap("stage0", "stage1", "stage2", "stage3", "stage4", "stage5");
                    Check(p.Has("stage0") && over == null, what + ": six on one row, none on another", over ?? p.Buttons());
                }
                car.pistons = 0;
                using (var p = new PageHand("partline", size, ("garageCarId", car.id), ("partGroup", PartShop.Group.Engine), ("partLine", "supercharger")))
                    Check(p.Has("stage5"), what + ": without them the pistons stand behind the NA stages", p.Buttons());
                car.supercharged = false; Upgrades.SetStage(car, Upgrades.Kind.Power, 2);
                using (var p = new PageHand("partline", size, ("garageCarId", car.id), ("partGroup", PartShop.Group.Engine), ("partLine", "turbo_kit")))
                    Check(p.Says("come off and sell for " + MenuKit.Money(Upgrades.KitTradeIn(s, car, ae))) && !p.Has("stage5") && p.Has("BUY"), what + ": on NA stage 2: its parts come off, for this much", Text(p));
            }
        }
    }
}
