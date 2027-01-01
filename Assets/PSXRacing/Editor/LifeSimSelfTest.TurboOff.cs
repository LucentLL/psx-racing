using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>A FACTORY TURBO WITHOUT ITS TURBO (EngineNatural): the figures, the shop's rules, the road and the page.</summary>
    public static partial class LifeSimSelfTest
    {
        static CarSpec RoadTurbo(System.Func<CarSpec, bool> which) => CarCatalog.All.First(c => c.IsTurbo && !c.IsBuiltToTune && which(c));

        static void TestTurboOff()
        {
            Line("A FACTORY TURBO WITHOUT ITS TURBO: figures, shop, road");
            if (!CarCatalog.Ready) { Check(false, "the catalog loads"); return; }

            // ---- the figures ----
            var open = CarCatalog.All.Where(c => c.IsTurbo && !c.IsBuiltToTune && c.WithoutTurbo != null).ToList();
            string bad = null;
            foreach (var c in open)
            {
                var n = c.WithoutTurbo;
                if (n.id != c.id || n.Factory != c || !n.TurboOff || c.TurboOff || n.WithoutTurbo != n || c.Factory != c || !n.IsNaturallyAspirated || !n.CanFitTurboKit || !c.ThreeWays || c.CanFitTurboKit) bad = bad ?? c.id + ": the two sheets do not know each other";
                if (n.hp >= c.hp || n.hp < c.hp * 0.4f || n.peakTorqueNm >= c.peakTorqueNm || n.CeilingHp(false) <= n.hp || n.CeilingHp(false) >= c.builtHp) bad = bad ?? c.id + ": " + n.hp + " of " + c.hp + " ps, " + n.CeilingHp(false) + " built";
                if (n.kg != c.kg || n.drv != c.drv || n.gears != c.gears || n.price != c.price || n.name != c.name) bad = bad ?? c.id + ": another car";
                // the drag is the body's: power over speed cubed stays
                float d0 = c.hp / Mathf.Pow(c.topSpeedMps, 3f), d1 = n.hp / Mathf.Pow(n.topSpeedMps, 3f);
                if (Mathf.Abs(d1 / d0 - 1f) > 0.01f) bad = bad ?? c.id + ": its drag changed";
                float top = 0f; for (int i = 0; i < n.curveNm.Length; i++) top = Mathf.Max(top, n.curveNm[i] * n.curveRPM[i] * Mathf.PI / 30f);
                if (Mathf.Abs(top - n.hp * CarSpec.PsWatts) > 50f) bad = bad ?? c.id + ": the curve does not make its figure";
            }
            int sisters = open.Count(c => EngineNatural.Lines.First(l => l.Fits(c)).sister);
            Check(sisters == 21 && open.Count == 109 && bad == null, "every factory turbo of the road has a second sheet, 21 with a sister's engine and 88 by a line of figures", bad ?? open.Count + ": " + string.Join(", ", open.Select(c => c.id + " " + c.hp + " > " + c.WithoutTurbo.hp).ToArray()));
            Check(CarCatalog.All.All(c => c.IsTurbo && !c.IsBuiltToTune || c.WithoutTurbo == null) && CarCatalog.All.Count(c => c.IsTurbo && !c.IsBuiltToTune) == 109, "no other car has one, and none of them waits for figures");
            TestNaturalBuilds(open);

            // ---- a line of figures: his R34 ----
            var gtr = RoadTurbo(c => c.id == "nissan_skyline_gt_r__r34___99");
            var na34 = gtr.WithoutTurbo;
            var line = EngineNatural.Lines.First(l => l.Fits(gtr));
            Check(!line.sister && line.from.Contains("OUR ESTIMATE") && line.from.Contains("nissan-global.com"), "its line says what is the factory's and what is ours", line.from);
            float peak = na34 != null ? na34.PeakPowerRPM(false) : 0f, tq = 0f, tqAt = 0f;
            if (na34 != null) for (int i = 0; i < na34.curveNm.Length; i++) if (na34.curveNm[i] > tq) { tq = na34.curveNm[i]; tqAt = na34.curveRPM[i]; }
            Check(na34 != null && na34.hp == 220 && na34.CeilingHp(false) == 280 && Mathf.Abs(peak - 6800f) <= 400f && Mathf.Abs(tq - 245f) < 5f && Mathf.Abs(tqAt - 5200f) <= 400f && na34.IsNaturallyAspirated && na34.CanFitTurboKit,
                  "his R34: one line of figures makes its sheet: power, torque, their revs, the full build", na34 == null ? "none" : na34.hp + " ps at " + peak + ", " + tq.ToString("0") + " Nm at " + tqAt + ", built " + na34.CeilingHp(false));
            Check(EngineNatural.Lines.Select(l => l.maker + l.type + l.cc).Distinct().Count() == EngineNatural.Lines.Length && EngineNatural.Lines.All(l => l.from.Length > 10), "no engine stands twice in the list, every line says where it is from");

            // ---- the shop ----
            var s = LifeRules.SeedNewGame("NOTURBO", 25, 0);
            s.money = 10000000; s.mechSkill = 100f;
            var spec = open.First(c => c.id.Contains("supra") && c.NoBlower == null);
            var off = spec.WithoutTurbo;
            var car = new OwnedCar { id = "to", specId = spec.id, displayName = spec.name, catalogPrice = spec.price };
            s.cars.Add(car);
            Check(CarCatalog.Get(car) == spec && Upgrades.EffectiveHp(car, spec) == spec.hp, "stock: the factory's sheet", CarSpec.ToHp(spec.hp) + " hp");
            Check(Upgrades.NextStagePlan(s, car, spec, Upgrades.Kind.Power).stageName == "ECU + BOOST" && Upgrades.NextStagePlan(s, car, off, Upgrades.Kind.Power).stageName == "TURBO OFF + NA MANIFOLDS", "two ladders for sale");
            Check(Upgrades.Order(s, car, off, Upgrades.Kind.Power, false) == null && !car.turboOff && CarCatalog.Get(car) == spec, "the first NA stage is ordered: until it is done the car has its turbo");
            var saved = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s));
            Check(saved.pendingParts.Any(j => j.turboOff && j.carId == car.id), "a save keeps what the job will do");
            Check(Upgrades.Order(s, car, spec, Upgrades.Kind.Power, false) != null && Upgrades.RevertRefuses(s, car, spec) != null, "no turbo stage and no way back while it is worked on");
            for (int d = 0; d < 4 && !car.turboOff; d++) LifeRules.SleepUntilMorning(s);
            int stage1 = off.HpAtStage(1, false);
            Check(car.turboOff && Upgrades.GetStage(car, Upgrades.Kind.Power) == 1 && CarCatalog.Get(car) == off, "done: the turbo is off, stage 1 of the NA ladder is on");
            Check(Upgrades.EffectiveHp(car, off) == stage1 && Upgrades.EffectiveHp(car, spec) == stage1 && TrackRecords.HpOf(car, spec) == CarSpec.ToHp(stage1) && Events.HpOf(car, CarCatalog.Get(car)) == CarSpec.ToHp(stage1),
                  "every figure is that engine's, whichever sheet is asked with", CarSpec.ToHp(stage1) + " hp, stock " + CarSpec.ToHp(spec.hp));
            Check(Upgrades.NextStagePlan(s, car, spec, Upgrades.Kind.Power).stageName == "CAMS + ECU" && Upgrades.TurboKitRefuses(s, car, off) != null, "the next stage is the NA ladder's, and no turbo kit goes on", Upgrades.TurboKitRefuses(s, car, off));
            Check(Upgrades.Order(s, car, spec, Upgrades.Kind.Power, false) == null, "bought with the old sheet in hand it is still the NA one");
            for (int d = 0; d < 5; d++) LifeRules.SleepUntilMorning(s);
            Check(Upgrades.GetStage(car, Upgrades.Kind.Power) == 2 && car.turboOff, "stage 2 is on");
            Check(Upgrades.OrderMod(s, car, spec, Upgrades.Mod.Supercharger) == null && car.supercharged && car.turboOff, "a blower goes on it");
            EnginePaths.Now(car, spec, out int blownHp, out int blownNm);
            Check(CarSpec.ToHp(Upgrades.EffectiveHp(car, spec)) == blownHp && Upgrades.EffectiveTorqueNm(car, off) == blownNm && blownHp > CarSpec.ToHp(off.HpAtStage(2, false)), "and counts", blownHp + " hp");

            // ---- a used part of the other way ----
            var used = new SparePart { id = "tt", label = "USED TURBO", upgradeKind = "power", maxStage = 4, grade = 80, stat = "engine" };
            s.partsShelf.Add(used);
            var fit = Spares.Plan(s, car, used, false, Spares.Use.Upgrade);
            Check(!fit.ok, "a used turbo does not go on it", fit.reason);
            s.partsShelf.Remove(used);

            // ---- the road ----
            foreach (var (what, c0) in new (string, OwnedCar)[] { ("as built", car), ("stock again", null) })
            {
                if (c0 == null)
                {
                    int money = s.money;
                    Check(Upgrades.RevertEngine(s, car, spec, out int back) == null && back > 0 && s.money == money + back, "back to stock: the parts are sold", MenuKit.Money(back));
                    Check(!car.turboOff && !car.supercharged && Upgrades.GetStage(car, Upgrades.Kind.Power) == 0 && CarCatalog.Get(car) == spec && Upgrades.EffectiveHp(car, spec) == spec.hp, "and the turbo is on again");
                }
                LifeHomeScreen.FillCarRequestFor(s, car);
                RaceHandoff.CarSpecId = car.specId;
                var sheet = RaceHandoff.CarSheet;
                var ctl = TuneBenchCar(sheet);
                ctl.supercharged = RaceHandoff.Supercharged; ctl.turboKit = RaceHandoff.TurboKit;
                ctl.ApplySpec(sheet, new CarTune.Stages { power = RaceHandoff.UpPower });
                Check(sheet == CarCatalog.Get(car) && ctl.HasTurbo == !car.turboOff && Mathf.Abs(ctl.BuildTopSpeedMps - Upgrades.EffectiveTopSpeedMps(car, spec)) < 0.01f,
                      what + ": the race builds that engine, " + (car.turboOff ? "no lag in it" : "its turbo in it"), (ctl.BuildTopSpeedMps * 3.6f).ToString("0") + " km/h, sheet " + (Upgrades.EffectiveTopSpeedMps(car, spec) * 3.6f).ToString("0"));
                TuneDrop(ctl);
            }
            RaceHandoff.ClearAll();
            Check(!RaceHandoff.TurboOff, "the next car does not inherit it");

            // ---- from the turbo's side ----
            Upgrades.SetStage(car, Upgrades.Kind.Power, 2);
            Check(!Upgrades.NextStagePlan(s, car, off, Upgrades.Kind.Power).valid && Upgrades.Order(s, car, off, Upgrades.Kind.Power, false) == "TURBO BUILD INSTALLED" && !Upgrades.OfferFor(s, car, off, Upgrades.Mod.Supercharger).available,
                  "a turbo that is built up closes the other two");
            int half = Upgrades.RevertRefund(s, car, off), sum = Upgrades.PlanFrom(s, car, spec, Upgrades.Kind.Power, 0, false).diyPrice / 2 + Upgrades.PlanFrom(s, car, spec, Upgrades.Kind.Power, 1, false).diyPrice / 2;
            Check(half == sum && Upgrades.RevertEngine(s, car, off, out int got) == null && got == sum, "its stages come off for half their price as well", half + " / " + sum);
            Check(Upgrades.OrderMod(s, car, off, Upgrades.Mod.Supercharger) == null && car.turboOff && car.supercharged && Upgrades.GetStage(car, Upgrades.Kind.Power) == 0, "a blower alone takes the turbo off, the same day");
            Check(Upgrades.EffectiveHp(car, spec) > off.hp && EnginePaths.On(car, spec) == EnginePaths.Path.Blower, "it stands on the engine without the turbo", CarSpec.ToHp(Upgrades.EffectiveHp(car, spec)) + " hp, stock " + CarSpec.ToHp(spec.hp));

            // ---- a career from before, and one an older build has rewritten ----
            var old = JsonUtility.FromJson<OwnedCar>("{\"id\":\"o\",\"specId\":\"" + spec.id + "\",\"upPower\":2}");
            Check(!old.turboOff && CarCatalog.Get(old) == spec, "a car from before has its turbo");
            var none = CarCatalog.All.First(c => c.IsSupercharged && !c.IsBuiltToTune && c.WithoutTurbo == null);
            var stray = new OwnedCar { id = "x", specId = none.id, turboOff = true, upPower = 1 };
            Check(CarCatalog.Get(stray) == none && Upgrades.EffectiveHp(stray, none) == none.HpAtStage(1, false), "a mark on a car without figures does nothing", none.id);
        }

        /// <summary>
        /// What an engine without boost reaches when it is fully built (coordinator, 12-31: "came out too strong before, Civic 251 hp
        /// where about 211 is right, AE86 191"): EngineNatural.FullBuild for every sheet, and the lines of figures keep to it too.
        /// </summary>
        static void TestNaturalBuilds(List<CarSpec> open)
        {
            string over = null, none = null, odd = null, air = null; int cars = 0, held = 0;
            foreach (var c in CarCatalog.All.Where(x => x.CanFitTurboKit && x.hp > 0).Concat(open.Select(x => x.WithoutTurbo)))
            {
                cars++;
                int full = c.CeilingHp(false);
                float up = full / (float)c.hp, bar = EngineNatural.Bar(c), most = c.eType.Contains("Rotary") ? EngineNatural.RotaryBar : c.eType.Contains("OHC") ? EngineNatural.CamBar : EngineNatural.PushrodBar;
                // (up to a tenth more by the revs alone, and the torque up to the pressure; one PS of rounding)
                if (bar > 0f && full > c.hp * Mathf.Max(1f, most / bar) * EngineNatural.BuiltRevs + 1f || up > 1.56f) over = over ?? c.id + ": " + c.hp + " > " + full;
                if (full < c.hp * 1.08f || c.HpAtStage(4, false) != full || c.HpAtStage(1, false) <= c.hp) none = none ?? c.id + ": " + c.hp + " > " + full;
                if (c.PathShare(false) < CarTune.NaPathShare - 0.01f) held++;
                if (c.CapHp(4) <= full || c.CapHp(3) <= c.HpAtStage(3, false)) none = none ?? c.id + ": a boost on the built engine is worth nothing";
            }
            Check(over == null && none == null, "no build without boost is stronger than the air its engine can breathe, and every one is worth having", over ?? none ?? cars + " sheets, " + held + " of them held under the old share");
            foreach (var (name, want) in new[] { ("honda_civic_sir_ii__eg___93", 211), ("toyota_sprinter_trueno_gt_apex__ae86___83", 173), ("honda_civic_type_r__ek___97", 225), ("honda_s2000__99", 284), ("toyota_mr2_spyder__99", 185), ("chevrolet_camaro_ss_350__67", 360) })
            {
                var c = CarCatalog.All.FirstOrDefault(x => x.id == name);
                Check(c != null && Mathf.Abs(CarSpec.ToHp(c.CeilingHp(false)) - want) <= 1, name + ": " + want + " hp fully built without boost", c == null ? "not in the catalog" : CarSpec.ToHp(c.hp) + " > " + CarSpec.ToHp(c.CeilingHp(false)) + " hp");
            }

            foreach (var l in EngineNatural.Lines.Where(l => !l.sister))
            {
                float atPower = l.hp * CarSpec.PsWatts / (l.hpRpm * Mathf.PI / 30f);   // (Nm)
                if (atPower > l.nm + 0.5f || l.nmRpm >= l.hpRpm || l.redline < l.hpRpm || l.limiter < l.redline || l.built <= l.hp || !l.from.Contains("OUR ESTIMATE")) odd = odd ?? l.maker + " " + l.type + " " + l.cc + ": " + atPower.ToString("0") + " Nm at the power peak of " + l.nm;
                if (!open.Any(l.Fits)) odd = odd ?? l.maker + " " + l.type + " " + l.cc + ": no car has it";
            }
            Check(odd == null, "a line's two points can stand on one curve, every one says what is our estimate, and every one has a car", odd);

            // ---- a rotary has neither cams nor pistons ----
            var fd = RoadTurbo(c => c.IsRotary);
            string told = string.Join(" ", new[] { 1, 2, 3, 4 }.Select(i => Upgrades.PowerStageName(fd.WithoutTurbo, false, i) + " " + PartShop.About(fd, PartShop.Find("engine_na"), i))) + " " + PartShop.LineTitle(fd, PartShop.Find("pistons")) + " " + PartShop.About(fd, PartShop.Find("pistons"), 1);
            Check(!new[] { "CAM", "HEAD", "VALVE", "PISTON" }.Any(told.ToUpperInvariant().Contains) && told.Contains("STREET PORT + ECU") && told.Contains("LOW-COMPRESSION ROTORS"), "the shop does not sell cams to a rotary", told);

            // ---- a blower only where somebody would fit one ----
            var two = open.Where(c => c.Ways == 2).ToList();
            var line = PartShop.Find("supercharger"); var pist = PartShop.Find("pistons");
            var s = new LifeState();
            s.money = 10000000; s.mechSkill = 100f;
            foreach (var c in two)
            {
                var car = new OwnedCar { id = "tw", specId = c.id, displayName = c.name, catalogPrice = c.price };
                var rows = EnginePaths.For(s, car, c);
                if (rows[0].never != null || rows[1].never != null || rows[2].never != c.NoBlower || rows[2].hp != 0 || rows[2].line != null || EnginePaths.Full(c, EnginePaths.Path.Blower) != 0) air = air ?? c.id + ": the page";
                if (PartShop.Offered(c, line) || PartShop.Offered(c.WithoutTurbo, line) || PartShop.Offered(c, pist) || !PartShop.Offered(c, PartShop.Find("engine_na")) || !PartShop.Offered(c, PartShop.Find("engine_boost"))) air = air ?? c.id + ": the shop's lines";
                if (Upgrades.OfferFor(s, car, c.WithoutTurbo, Upgrades.Mod.Supercharger).available || Upgrades.OrderMod(s, car, c, Upgrades.Mod.Supercharger) == null || car.supercharged) air = air ?? c.id + ": it was sold one";
            }
            Check(two.Count == 32 && open.Count(c => c.Ways == 3) == 77 && air == null, "32 of them have two ways: no blower is sold for the engine, nor the pistons for one; 77 have three", air ?? two.Count + " and " + open.Count(c => c.Ways == 3));
        }

        static void TestTurboOffPage()
        {
            Line("A FACTORY TURBO WITH ALL THREE WAYS: the pages");
            if (!CarCatalog.Ready) { Check(false, "the catalog loads"); return; }
            string[] ways = { "way_natural", "way_turbo", "way_blower" };
            string world = BenchWorld(100f);
            var spec = RoadTurbo(c => c.id.Contains("silvia_k_s_aero__s14") && c.WithoutTurbo != null);
            foreach (var (what, size) in HandSizes)
            {
                var s = BenchLoad(world, out _);
                s.money = 400000; s.mechSkill = 100f;
                var car = CarMarket.MakeOwnedCar(s, spec, 95, 40000f, spec.price);
                using (var p = new PageHand("tune", size, ("garageCarId", car.id)))
                {
                    Check(p.Says("TURBO: 3 WAYS OPEN") && p.Press("ENGINE") && p.Get<string>("tab") == "enginepaths" && ways.All(p.Has) && p.Overlap(ways) == null, what + ": the engine's tile says so, all three can be pressed", p.Buttons());
                    Check(p.Says("YOURS: FACTORY TURBO, STOCK") && p.Says("THE TURBO COMES OFF. A BLOWER CAN STILL GO ON") && !p.Says("NOT OFFERED YET"), what + ": what he has, and what the others mean", p.Words().Replace('\n', '|'));
                    foreach (var r in EnginePaths.For(s, car, spec))
                        Check(r.never == null && p.Says(r.hp + " HP") && p.Says(MenuKit.Money(r.diy)) && p.Says(MenuKit.Money(r.back)), what + ": " + r.name + ": power, price, the way back", r.hp + " hp, " + r.diy);
                    // the NA way
                    Check(p.Press("way_natural") && p.Get<string>("partLine") == "engine_na" && p.Says("TURBO OFF + NA MANIFOLDS") && p.Says("The turbo and its pipes come off") && p.Has("BUY"), what + ": the NA stages, the first one says that the turbo goes", p.Buttons());
                    int now = CarSpec.ToHp(spec.hp), then = CarSpec.ToHp(spec.WithoutTurbo.HpAtStage(1, false));
                    var firstNums = PartShop.Changes(s, car, spec, PartShop.Find("engine_na"), 1);
                    Check(firstNums.All(n => n.same || n.good == !n.gain.StartsWith("-")) && firstNums.Any(n => n.label == "POWER" && !n.good), what + ": a loss is not drawn as a gain", string.Join(", ", firstNums.Select(n => n.label + " " + n.gain + (n.good ? " good" : ""))));
                    Check(p.Says(now.ToString()) && p.Says(then + " HP"), what + ": power from today's engine to that one", now + " > " + then);
                    Check(p.Press("BUY") && s.pendingParts.Any(j => j.carId == car.id && j.turboOff) && !car.turboOff, what + ": ordered, the turbo still on");
                    p.Call("GoBack");
                    Check(p.Says("STAGE 1 READY") && p.Says("CLOSED: AN NA STAGE IS BOOKED"), what + ": the page has the day, the turbo's way is closed", p.Words().Replace('\n', '|'));
                    Check(p.Press("way_turbo") && !p.Has("BUY") && p.Says("AN NA STAGE IS BOOKED"), what + ": it says why", p.Buttons());
                    p.Call("GoBack");
                }
                for (int d = 0; d < 5 && !car.turboOff; d++) LifeRules.SleepUntilMorning(s);
                using (var p = new PageHand("enginepaths", size, ("garageCarId", car.id)))
                {
                    Check(car.turboOff && p.Says("YOURS: STAGE 1 OF 4") && p.Says("CLOSED: AN NA BUILD IS ON"), what + ": done: his way is the NA one", p.Words().Replace('\n', '|'));
                    Check(p.Says("THE TURBO IS OFF. A BLOWER CAN STILL GO ON") && p.Says("THE TURBO IS OFF. TAKES EVERY NA STAGE") && !p.Says("THE TURBO COMES OFF"), what + ": and no card says that it still comes off", p.Words().Replace('\n', '|'));
                    Check(p.Press("way_blower") && p.Has("stage0") && p.Press("BUY") && car.supercharged, what + ": a blower on it", p.Buttons());
                    p.Call("GoBack");
                    Check(p.Says("YOURS: BLOWER + STAGE 1"), what + ": and the page says so", p.Words().Replace('\n', '|'));
                    Check(p.Press("way_turbo") && p.Has("REVERT") && p.Press("REVERT") && p.Press("REVERT") && !car.turboOff && !car.supercharged && car.upPower == 0, what + ": back to stock from the turbo's side, asked twice", p.Buttons());
                    Check(p.Has("BUY") && p.Says("ECU + BOOST"), what + ": the turbo's first stage can be had", p.Buttons());
                }
                // an engine nobody sells a blower for (12-31)
                var evoSpec = RoadTurbo(c => c.Ways == 2 && c.id.Contains("evolution"));
                var evo = CarMarket.MakeOwnedCar(s, evoSpec, 95, 40000f, evoSpec.price);
                using (var p = new PageHand("tune", size, ("garageCarId", evo.id)))
                {
                    Check(p.Says("TURBO: 2 WAYS OPEN") && p.Press("ENGINE") && p.Has("way_natural") && p.Has("way_turbo") && !p.Has("way_blower"), what + ": two ways: the tile says two, the blower cannot be pressed", p.Buttons());
                    Check(p.Says("NOT FOR THIS ENGINE") && p.Says(evoSpec.NoBlower) && !p.Says("NOT OFFERED YET") && p.Says("THE TURBO COMES OFF. CLOSES THE OTHER WAY"), what + ": and its card says why", p.Words().Replace('\n', '|'));
                    Check(p.Press("way_natural") && p.Has("BUY") && !p.Has("stage0") && !p.Says("with a blower"), what + ": its NA stages, no blower before them", p.Buttons());
                }
                using (var p = new PageHand("specs", size, ("garageCarId", car.id)))
                    Check(EnginePaths.For(s, car, spec).Where(r => r.path != EnginePaths.Path.Blower).All(r => p.Says(r.hp + " hp " + (r.path == EnginePaths.Path.Turbo ? "turbo" : "NA"))), what + ": the car's page lists both ceilings, as for any car with a choice", p.Words().Replace('\n', '|'));
            }
        }
    }
}
