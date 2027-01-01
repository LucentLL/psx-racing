using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// INSPECT-1220 / HIDDEN-1222: every state of the one inspection screen (Workbench) at
    /// 3840x2160, 1920x1080 and a phone's 2400x1080, through LifeHomePreview.Shoot (so the
    /// CLIP / OVERLAP report and the pad-reach walk run on every shot). The pairs the player
    /// must not be able to tell apart - nothing there / missed, fixed / not fixed - are shot
    /// from two worlds and compared pixel by pixel. Writes Screenshots/inspectbench/.
    /// On a scratch save: the owner's career is never opened.
    /// Batch: -executeMethod PSXRacing.EditorTools.InspectBenchPreview.Capture
    /// </summary>
    public static class InspectBenchPreview
    {
        static readonly (string name, int w, int h)[] Sizes =
        {
            ("uhd_3840", 3840, 2160),
            ("fhd_1920", 1920, 1080),
            ("phone_2400", 2400, 1080),
        };

        static string outDir, world;
        static readonly List<string> report = new List<string>();

        /// <summary>The pictures and the bench's own test in one start of the editor (the
        /// pictures first: a run cut short on a loaded machine still leaves them).</summary>
        public static void CaptureAndTest()
        {
            try { Capture(); }
            finally { LifeSimSelfTest.RunBench(); }
        }

        public static void Capture()
        {
            outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "inspectbench");
            Directory.CreateDirectory(outDir);
            report.Clear();
            File.WriteAllText(Path.Combine(outDir, "odds_table.txt"), Workbench.OddsTable());
            LifeHomePreview.clipCount = 0;
            bool onWas = Workbench.On;
            var d = Workbench.D100; var u = Workbench.U01; var sl = Workbench.Slip; var hu = Workbench.Hunch;
            LifeSimManager.UseScratchSave("benchpreview");
            try { Workbench.On = true; Shots(); }
            finally
            {
                Workbench.On = onWas;
                Workbench.D100 = d; Workbench.U01 = u; Workbench.Slip = sl; Workbench.Hunch = hu;
                LifeSimManager.DeleteSave();   // the scratch one
                LifeSimManager.UseCareerSave();
            }
            report.Add("CLIP TOTAL " + LifeHomePreview.clipCount);
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), report.ToArray());
            Debug.Log("[Bench] " + string.Join("\n[Bench] ", report.ToArray()));
            Debug.Log("[Bench] done");
        }

        static void Shots()
        {
            LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
            var st = LifeSimManager.State;
            var spec = CarCatalog.Get("ruf_ctr__yellow_bird___87") ?? CarCatalog.Get("honda_civic_sir_ii__eg___91");
            var car = new OwnedCar
            {
                id = "bench_car", specId = spec.id, displayName = spec.name,
                catalogPrice = spec.price, paidPrice = spec.price, odoMiles = 88000f,
            };
            st.cars.Add(car);
            st.activeCar = car.id;
            st.mechSkill = 15f;
            st.sysSkill.Clear();
            st.money = 8400;
            if (!st.tools.Contains(Toolbox.Jack)) st.tools.Add(Toolbox.Jack);
            Toolbox.SetRaise(st, car, Toolbox.Raise.Stands);
            Inspection.Enter(st, car);
            world = JsonUtility.ToJson(st);

            var shaft = Inspection.Comp.Driveline;
            var engine = Inspection.Comp.Engine;

            // ---------------- before anything is spent ----------------
            Load(out car);
            Shot("01_system", car, engine);
            Shot("02_part_odds", car, shaft, "propshaft");

            // ---------------- a look that found nothing: nothing there / missed ----------------
            var sub = Workbench.SubOf("oil_leak", out var pc);
            Load(out car); Dice(1);
            Shot("03a_look_nothing_there", car, pc, sub.key, "", Workbench.DoCheck(LifeSimManager.State, car, pc, sub));
            Load(out car); Plant(car, "oil_leak", true); Dice(100);
            Shot("03b_look_missed_oil_leak", car, pc, sub.key, "", Workbench.DoCheck(LifeSimManager.State, car, pc, sub));
            Same("03a_look_nothing_there", "03b_look_missed_oil_leak");

            // ---------------- the third look, then back at the system: the marks ----------------
            Workbench.DoCheck(LifeSimManager.State, car, pc, sub);
            Shot("04_third_look", car, pc, sub.key, "", Workbench.DoCheck(LifeSimManager.State, car, pc, sub));
            foreach (var x in Inspection.SubsOf(engine))
                if (Inspection.Reachable(x, Toolbox.AccessFor(LifeSimManager.State, car))) Workbench.DoCheck(LifeSimManager.State, car, engine, x);
            Shot("05_marks", car, engine);

            // ---------------- found ----------------
            Load(out car); Plant(car, "oil_leak", true); Dice(1);
            Shot("06_found", car, pc, sub.key, "", Workbench.DoCheck(LifeSimManager.State, car, pc, sub));

            // ---------------- the repair: odds, a step, believed fixed (right / wrong), not sure ----------------
            var vs = Workbench.SubOf("valve_cover_gasket", out var vc);
            Load(out car); var f = Plant(car, "valve_cover_gasket", false);
            Shot("07_fix_odds", car, vc, vs.key, f.id);
            Dice(1);
            Shot("08_fix_step", car, vc, vs.key, f.id, Workbench.DoRepairStep(LifeSimManager.State, car, f));

            foreach (var end in new[] { ("09a_think_got_it_fixed", 1, 0f), ("09b_think_got_it_not_fixed", 100, 0f), ("10a_not_sure_fixed", 1, 0.999f), ("10b_not_sure_not_fixed", 100, 0.999f) })
            {
                Load(out car); f = Plant(car, "valve_cover_gasket", false);
                Workbench.Skill(LifeSimManager.State, vc);              // fills the list
                LifeSimManager.State.sysSkill[(int)vc] = 50f;           // a job he can finish
                Workbench.Roll r = null;
                for (int i = 0; i < 8; i++)
                {
                    var e = Workbench.ForRepair(LifeSimManager.State, car, f);
                    if (e.job != null && e.job.Assembled) break;
                    Dice(e.stepNo == e.steps ? end.Item2 : 1, 0.99f, end.Item3);
                    r = Workbench.DoRepairStep(LifeSimManager.State, car, f);
                }
                // The picture is worth nothing unless the job really ended the way its name says.
                var done = Workbench.JobFor(car, f.id);
                bool as_named = done != null && done.Assembled && done.belief == (end.Item3 < 0.5f ? 1 : 2) && (done.flaws > 0) == (end.Item2 == 100);
                report.Add((as_named ? "STATE OK   " : "STATE WRONG ") + end.Item1 + ": " + (done == null ? "no job" :
                    "steps " + done.done + "/" + done.steps + ", belief " + done.belief + ", hidden flaws " + done.flaws));
                Shot(end.Item1, car, vc, vs.key, f.id, r);
                if (end.Item1 == "10b_not_sure_not_fixed") Shot("11_come_back_to_it", car, vc, vs.key, f.id);
                if (end.Item1.StartsWith("09"))
                {
                    Workbench.CallDone(LifeSimManager.State, car, f);
                    LifeHomePreview.Shoot(outDir, end.Item1.Substring(0, 3) + "_after_called_done", "repairs", garageCar: car.id, sizes: Sizes);
                }
            }
            Same("09a_think_got_it_fixed", "09b_think_got_it_not_fixed");
            Same("10a_not_sure_fixed", "10b_not_sure_not_fixed");
            Same("09a_after_called_done", "09b_after_called_done");

            // ---------------- a mishap, a job beyond him, the wheels ----------------
            Load(out car); f = Plant(car, "oil_leak", false); Dice(1);
            Workbench.DoRepairStep(LifeSimManager.State, car, f);
            Dice(1, 0f);
            Shot("12_mishap", car, pc, sub.key, f.id, Workbench.DoRepairStep(LifeSimManager.State, car, f));
            var ts = Workbench.SubOf("timing_belt", out var tc);
            Load(out car); f = Plant(car, "timing_belt", false);
            if (f != null)
            {
                f.cost = Mathf.Max(f.cost, 900);
                Workbench.Skill(LifeSimManager.State, tc);
                LifeSimManager.State.sysSkill[(int)tc] = 2f;
                Shot("13_beyond_him", car, tc, ts.key, f.id);
            }
            Load(out car);
            Shot("14_wheels", car, Inspection.Comp.Wheels);

            // ---------------- a car for sale: walked round today, and the day after ----------------
            Load(out car);
            var s = LifeSimManager.State;
            var listing = new CarListing { specId = spec.id, displayName = spec.name, price = 4000, cond = 60, odoMiles = 90000f, expiresDay = s.day + 5 };
            s.newspaper.Add(listing);
            var v = Viewings.Open(s, listing, "paper");
            v.car.faults.Clear();
            v.offerPrice = Viewings.Reprice(v);
            v.visitDay = s.day;
            s.activeViewing = v.key;
            Viewings.LookOver(s, v);
            LifeHomePreview.Shoot(outDir, "15_viewing_looked_over", "viewing", sizes: Sizes);
            v.lookDay = s.day - 1;
            LifeHomePreview.Shoot(outDir, "16_viewing_look_again", "viewing", sizes: Sizes);
        }

        static void Load(out OwnedCar car)
        {
            var s = JsonUtility.FromJson<LifeState>(world);
            typeof(LifeSimManager).GetField("state", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, s);
            car = s.FindCar("bench_car");
        }

        static CarFault Plant(OwnedCar car, string id, bool hidden)
        {
            var f = FaultCatalog.MakeById(id, CarCatalog.Get(car.specId).origin);
            if (f == null) return null;
            f.hidden = hidden; f.diagnosed = !hidden;
            car.faults.Add(f);
            return f;
        }

        static void Dice(int d100, float slip = 0.99f, float hunch = 0f)
        {
            Workbench.D100 = () => d100; Workbench.U01 = () => 0.5f; Workbench.Slip = () => slip; Workbench.Hunch = () => hunch;
        }

        static void Shot(string label, OwnedCar car, Inspection.Comp c, string sub = "", string fault = "", Workbench.Roll roll = null) =>
            LifeHomePreview.Shoot(outDir, label, "inspect", sizes: Sizes, fields: new (string, object)[]
            {
                ("inspectCarId", car.id), ("benchCarId", car.id), ("inspectComp", c),
                ("benchSubKey", sub), ("benchFaultId", fault), ("benchRoll", roll),
            });

        /// <summary>Two labels' pictures, pixel by pixel, at every size.</summary>
        static void Same(string a, string b)
        {
            foreach (var z in Sizes)
            {
                string pa = Path.Combine(outDir, "menu_" + a + "_" + z.name + ".png"), pb = Path.Combine(outDir, "menu_" + b + "_" + z.name + ".png");
                var ta = new Texture2D(2, 2); var tb = new Texture2D(2, 2);
                ta.LoadImage(File.ReadAllBytes(pa)); tb.LoadImage(File.ReadAllBytes(pb));
                var ca = ta.GetPixels32(); var cb = tb.GetPixels32();
                int diff = ca.Length == cb.Length ? 0 : -1;
                if (diff == 0) for (int i = 0; i < ca.Length; i++) if (ca[i].r != cb[i].r || ca[i].g != cb[i].g || ca[i].b != cb[i].b) diff++;
                report.Add((diff == 0 ? "SAME      " : "DIFFERENT ") + a + " / " + b + " " + z.name + ": " + diff + " of " + ca.Length + " pixels differ");
                File.WriteAllLines(Path.Combine(outDir, "report.txt"), report.ToArray());
                Object.DestroyImmediate(ta); Object.DestroyImmediate(tb);
            }
        }
    }
}
