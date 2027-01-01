using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>PC153, the owner's slides 4, 5 and 10-11 of 2026-12-31: the inspection's picture on a bent car, the stands and the lift.</summary>
    public static partial class LifeSimSelfTest
    {
        /// <summary>Only these: a minute. Writes PSXRacing_selftest_garage153.txt.</summary>
        public static void RunGarage153()
        {
            log = new StringBuilder(); failures = 0;
            var editionWas = Edition.Simulated; Edition.Simulate(EditionKind.All);
            try
            {
                LifeSimManager.UseScratchSave("selftest.garage153");
                Guard(nameof(TestToolbox), TestToolbox);
                Guard(nameof(TestInspection), TestInspection);
                Guard(nameof(TestJackIsBought), TestJackIsBought);
                Guard(nameof(TestInspectPicture), TestInspectPicture);
                // (who takes the jack for granted: the bench's words, the clock's question, the whole bench and the seller's price)
                bool menuWas = HomeMenu.On; HomeMenu.On = false;
                try { Guard(nameof(TestBenchWords), TestBenchWords); Guard(nameof(TestSkipAskDoors), TestSkipAskDoors); RunBenchTests(); } finally { HomeMenu.On = menuWas; }
            }
            finally { LifeSimManager.UseCareerSave(); Edition.Simulate(editionWas); }
            Line(failures == 0 ? "GARAGE153 SELF-TEST OK" : "GARAGE153 SELF-TEST FAILED (" + failures + ")");
            Debug.Log(log.ToString());
            File.WriteAllText(Path.Combine(Application.dataPath, "../PSXRacing_selftest_garage153.txt"), log.ToString());
        }

        /// <summary>The owner, 12-31: the jack and its stands "should be something you buy. Trying to look under car without can result in
        /// something like 'can't get a good look without raising the car'". Without them: the answer, and nothing else happens; what does
        /// not go at home a shop does; sets of wheels go on all the same.</summary>
        static void TestJackIsBought()
        {
            Line("THE JACK AND ITS STANDS ARE BOUGHT: what goes without them, and with them");
            if (!CarCatalog.Ready) { Check(false, "the catalog loads"); return; }
            LifeSimManager.UseScratchSave("selftest.garage153");
            LifeSimManager.StartNewGame("NOJACK", 25, LifeRules.DefaultJobIndex);
            var s = LifeSimManager.State; s.debugMode = false; s.cars.Clear();
            var spec = CarCatalog.Get("honda_civic_sir_ii__eg___91");
            var car = new OwnedCar { id = "nojack", specId = spec.id, displayName = spec.name, catalogPrice = spec.price, paidPrice = spec.price, odoMiles = 60000f };
            s.cars.Add(car); s.activeCar = car.id; s.money = 500;
            Check(!Toolbox.Owned(s, Toolbox.Jack) && Toolbox.BestRaise(s, car) == Toolbox.Raise.Ground && Toolbox.SetRaise(s, car, Toolbox.Raise.Stands) == Toolbox.Raise.Ground && car.raised == 0, "a new career has none, and its car stays on its wheels");
            var rust = FaultCatalog.MakeById("frame_rust", "jpn"); rust.hidden = true; car.faults.Add(rust);
            Inspection.Enter(s, car); foreach (var c in Inspection.Order) Workbench.Skill(s, c);   // (fills its list)
            string was = JsonUtility.ToJson(s); int under = 0; var bad = new List<string>();
            foreach (var c in Inspection.Order)
                foreach (var sub in Inspection.SubsOf(c))
                {
                    if (!sub.underside || sub.fromGround) { if (Workbench.ForCheck(s, car, c, sub).stall != null) bad.Add(sub.key + ": refused"); continue; }
                    under++;
                    var roll = Workbench.DoCheck(s, car, c, sub);
                    if (roll.outcome != Workbench.Outcome.Stalled || roll.line != Inspection.NoLook) bad.Add(sub.key + ": " + roll.line);
                    if (Workbench.SeenChance(s, car, c, sub) > 0f) bad.Add(sub.key + ": ruled out");
                }
            Check(under > 0 && bad.Count == 0 && JsonUtility.ToJson(s) == was, "a look at each of the " + under + " parts under it: \"" + Inspection.NoLook + "\" No time, no find, no skill", string.Join("; ", bad.Take(5)));
            foreach (var (what, size) in HandSizes)
                using (var p = new PageHand("inspect", size, ("garageCarId", car.id), ("inspectCarId", car.id), ("benchCarId", car.id), ("inspectComp", Inspection.Comp.Body), ("benchSubKey", "framerails")))
                {
                    Check(p.Says(Inspection.NoLook) && p.Press("INSPECT") && p.Says(Inspection.NoLook) && rust.hidden, what + ": INSPECT can be pressed and says so", p.Words().Replace('\n', '|'));
                    Check(p.Says("$120") && p.Says(CarWhere.MechanicName) && p.Has("TOOLS_DRIVE") && p.Has("TOOLS_CAB") && !p.Has("PUT IT ON STANDS"), what + ": what it takes, the price, where, and the two ways there", p.Buttons());
                    string on = p.Overlap("TOOLS_DRIVE", "TOOLS_CAB", "PARTS + TUNING", "FINISH INSPECTION");
                    Check(on == null, what + ": none of them stands on another", on);
                }
            rust.hidden = false; rust.diagnosed = true;
            Check(Workbench.ForRepair(s, car, rust).stall == "Needs a floor jack + stands", "work under it waits for them", Workbench.ForRepair(s, car, rust).stall);
            Check(FaultCatalog.GetQuote(s, car, rust, FaultCatalog.Venue.Mechanic).price > 0, "a shop does it for money", FaultCatalog.GetQuote(s, car, rust, FaultCatalog.Venue.Mechanic).price);
            Check(WheelSets.CanFit(s, car) && !WheelSets.CanTakeOff(s, car), "a set of wheels goes on, one by one, with the small jack the car carries; all four off it: no");
            Check(!EventGap.Packed(s, Toolbox.Jack) && EventGap.AccessAt(s, car, EventGap.Place.Track).raise == Toolbox.Raise.Ground, "none in the trunk either");

            // somebody else's car
            var his = new OwnedCar { id = "his", specId = spec.id, displayName = spec.name };
            var visit = new Viewing { car = his, source = "paper" }; s.viewings.Add(visit);
            Check(Toolbox.BestRaise(s, his) == Toolbox.Raise.Ground, "on a seller's drive there is nothing to raise his car with");
            visit.source = "lot"; Check(Toolbox.BestRaise(s, his) == Toolbox.Raise.Stands, "the dealer has a hoist");
            s.viewings.Clear();
            var bare = new OwnedCar { id = "bare", specId = spec.id, displayName = spec.name, noWheels = true, raised = (int)Toolbox.Raise.Stands };
            Check(Toolbox.RaiseOf(s, bare) == Toolbox.Raise.Stands && WheelSets.CanFit(s, bare), "a car that came without wheels stands on what it came on: it is never stuck");

            s.tools.Add(Toolbox.Lift);
            Check(Toolbox.BestRaise(s, car) == Toolbox.Raise.Lift && Toolbox.SetRaise(s, car, Toolbox.Raise.Lift) == Toolbox.Raise.Lift, "a lift needs no jack");
            s.tools.Remove(Toolbox.Lift);
            Check(Toolbox.RaiseOf(s, car) == Toolbox.Raise.Ground, "and without the lift it is on its wheels again");

            Toolbox.SetRaise(s, car, Toolbox.Raise.Ground);
            Check(Toolbox.Buy(s, Toolbox.Jack) == null && s.money == 380, "bought: $120", s.money);
            rust.hidden = true; Toolbox.ToggleRaise(s, car);
            var rails = System.Array.Find(Inspection.SubsOf(Inspection.Comp.Body), x => x.key == "framerails"); int left = car.benchLeft;
            var (d, u, l, h) = (Workbench.D100, Workbench.U01, Workbench.Slip, Workbench.Hunch);
            BenchDice(1);
            var seen = Workbench.DoCheck(s, car, Inspection.Comp.Body, rails);
            (Workbench.D100, Workbench.U01, Workbench.Slip, Workbench.Hunch) = (d, u, l, h);
            Check(Toolbox.RaiseOf(s, car) == Toolbox.Raise.Stands && seen.outcome == Workbench.Outcome.Found && !rust.hidden && seen.minutes > 0 && car.benchLeft != left, "up on them the look takes its time and finds the rust", seen.line);

            if (new LifeState().saveVersion < 42) { Line("  (an older career keeps its set: save step 42, not in this branch)"); return; }
            var old = LifeRules.SeedNewGame("OLD", 25, 3); old.saveVersion = 41; old.tools.Clear();
            LifeSimManager.Migrate(old);
            Check(Toolbox.Owned(old, Toolbox.Jack), "a career from before has them after loading");
            // his own careers, from copies (PSX_HIS_SAVES: paths with ; between them): each has the jack once after loading, and the next loading changes nothing
            foreach (string file in (System.Environment.GetEnvironmentVariable("PSX_HIS_SAVES") ?? "").Split(';'))
            {
                if (file.Trim().Length == 0) continue; string raw = File.ReadAllText(file.Trim()); var own = JsonUtility.FromJson<LifeState>(raw); int from = own.saveVersion, tools = own.tools != null ? own.tools.Count : 0;
                LifeSimManager.Migrate(own); string once = JsonUtility.ToJson(own); LifeSimManager.Migrate(own);
                Check(from < 42 && own.saveVersion == new LifeState().saveVersion && own.tools.FindAll(t => t == Toolbox.Jack).Count == 1 && own.tools.Count == tools + 1 && JsonUtility.ToJson(own) == once && own.cars.Count > 0, "his career of version " + from + ": the jack once, nothing else in the toolbox changed, the next loading changes nothing", string.Join(" ", own.tools) + ", " + own.cars.Count + " cars");
                // and the same career as PC153 would have left it at 42
                var mid = JsonUtility.FromJson<LifeState>(raw); if (from < 41) LifeSimManager.MigrateToWear(mid); LifeSimManager.MigrateToDriverFile(mid); mid = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(mid)); int at = mid.saveVersion; LifeSimManager.Migrate(mid);
                Check(at == 42 && mid.saveVersion == own.saveVersion && mid.money == own.money && mid.cars.Count == own.cars.Count && string.Join(" ", mid.tools) == string.Join(" ", own.tools), "and the same career from version 42", at + " to " + mid.saveVersion);
            }
        }

        /// <summary>Slide 5: everything under the car can be looked at on stands and on a lift, and each step up is a better chance in
        /// less time; the frame rails are welded on a lift only. (Called by TestInspection.)</summary>
        static void RaiseLadder()
        {
            var s = LifeRules.SeedNewGame("LADDER", 25, 3);
            LifeRules.SeedFallbackCar(s);
            var car = s.ActiveCar; s.money = 50000;
            foreach (var id in new[] { Toolbox.Jack, Toolbox.Lift, Toolbox.Impact }) if (!s.tools.Contains(id)) s.tools.Add(id);
            var bad = new List<string>(); int n = 0;
            foreach (var c in Inspection.Order)
                foreach (var sub in Inspection.SubsOf(c))
                {
                    string three = Workbench.RaiseLine(s, car, c, sub);
                    if (!sub.underside && !sub.wheelOff) { if (three != null) bad.Add(sub.key + ": a line about the stands for nothing"); continue; }
                    n++;
                    var e = new Workbench.Estimate[3];
                    for (int r = 0; r < 3; r++) { Toolbox.SetRaise(s, car, (Toolbox.Raise)r); e[r] = Workbench.ForCheck(s, car, c, sub); }
                    if (e[1].stall != null || e[2].stall != null) bad.Add(sub.key + ": refused on stands or a lift");
                    if (e[0].stall == null != (sub.fromGround || !sub.underside)) bad.Add(sub.key + ": on its wheels");
                    if (sub.underside && e[2].need <= e[1].need) bad.Add(sub.key + ": the lift is no better");
                    if (e[0].stall == null && e[1].need <= e[0].need) bad.Add(sub.key + ": stands are no better than its wheels");
                    if (e[2].minHi >= e[1].minHi) bad.Add(sub.key + ": the lift is no quicker");
                    if (three == null || !three.Contains(e[1].need + "%") || !three.Contains(e[2].need + "%")) bad.Add(sub.key + ": the line says something else, " + three);
                }
            Check(n >= 18 && bad.Count == 0, "on its wheels, on stands, on a lift: each step up is the better look (" + n + " parts)", string.Join("; ", bad.Take(5)));
            var rust = FaultCatalog.MakeById("frame_rust", "jpn");
            if (rust != null)
            {
                rust.hidden = false; car.faults.Add(rust);
                Toolbox.SetRaise(s, car, Toolbox.Raise.Stands);
                string on = Workbench.ForRepair(s, car, rust).stall;
                Toolbox.SetRaise(s, car, Toolbox.Raise.Lift);
                string up = Workbench.ForRepair(s, car, rust).stall;
                Check(on != null && on.Contains("lift") && (up == null || !up.Contains("lift")), "a frame rail is welded on the lift", on + " / " + up);
            }
        }
    }
}
