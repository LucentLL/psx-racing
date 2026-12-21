using System.IO;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// INSPECT-1220: every state of the one inspection screen (Workbench) and the old
    /// two pages, at 3840x2160, 1280x720 and the owner's 2000x1077 window, through
    /// LifeHomePreview.Shoot (so the CLIP / OVERLAP report and the pad-reach walk run
    /// on every shot). Writes Screenshots/inspectbench/ and the odds table beside them.
    /// Batch: -executeMethod PSXRacing.EditorTools.InspectBenchPreview.Capture
    /// </summary>
    public static class InspectBenchPreview
    {
        static readonly (string name, int w, int h)[] Sizes =
        {
            ("uhd_3840", 3840, 2160),
            ("hd_1280", 1280, 720),
            ("owner_2000", 2000, 1077),
        };

        public static void Capture()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "inspectbench");
            Directory.CreateDirectory(outDir);
            File.WriteAllText(Path.Combine(outDir, "odds_table.txt"), Workbench.OddsTable());
            Debug.Log("[Bench] odds\n" + Workbench.OddsTable());
            LifeHomePreview.clipCount = 0;

            LifeSimManager.DeleteSave();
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
            st.money = 999440;
            string origin = spec.origin;
            var vc = FaultCatalog.MakeById("valve_cover_gasket", origin);
            if (vc != null) { vc.hidden = false; vc.diagnosed = true; car.faults.Add(vc); }
            var ol = FaultCatalog.MakeById("oil_leak", origin);
            if (ol != null) car.faults.Add(ol);   // hidden
            Inspection.Enter(st, car);
            st.slotIndex = LifeRules.NightSlot;
            LifeSimManager.Save();

            (string, object)[] F(Inspection.Comp c, string sub = "", string fault = "", Workbench.Roll roll = null) => new (string, object)[]
            {
                ("inspectCarId", car.id), ("benchCarId", car.id), ("inspectComp", c),
                ("benchSubKey", sub), ("benchFaultId", fault), ("benchRoll", roll),
            };
            Inspection.Sub Sub(Inspection.Comp c, string key)
            {
                foreach (var s in Inspection.SubsOf(c)) if (s.key == key) return s;
                return null;
            }

            // ---------------- OLD: the two pages he pictured (page 1 of each) ----------------
            Workbench.On = false;
            LifeHomePreview.Shoot(outDir, "old_inspect", "inspect", sizes: Sizes, fields: new (string, object)[] { ("inspectCarId", car.id) });
            LifeHomePreview.Shoot(outDir, "old_focus_driveline", "inspectfocus", sizes: Sizes, fields: new (string, object)[]
                { ("inspectCarId", car.id), ("inspectComp", Inspection.Comp.Driveline) });
            LifeHomePreview.Shoot(outDir, "old_focus_propshaft_done", "inspectfocus", sizes: Sizes, fields: new (string, object)[]
                { ("inspectCarId", car.id), ("inspectComp", Inspection.Comp.Driveline), ("inspectLine", "No play in the U-joints.") });
            Workbench.On = true;

            // ---------------- NEW: every state of the one screen ----------------
            LifeHomePreview.Shoot(outDir, "new_1_system_engine", "inspect", sizes: Sizes, fields: F(Inspection.Comp.Engine));
            LifeHomePreview.Shoot(outDir, "new_2_part_propshaft", "inspect", sizes: Sizes, fields: F(Inspection.Comp.Driveline, "propshaft"));

            // the roll on the prop shaft (the die pinned so every size shows the same roll)
            Workbench.D100 = () => 31; Workbench.U01 = () => 0.5f;
            var rProp = Workbench.DoCheck(st, car, Inspection.Comp.Driveline, Sub(Inspection.Comp.Driveline, "propshaft"));
            LifeHomePreview.Shoot(outDir, "new_3_roll_propshaft", "inspect", sizes: Sizes, fields: F(Inspection.Comp.Driveline, "propshaft", "", rProp));
            // the differential: underside, car on its wheels -> says why not
            LifeHomePreview.Shoot(outDir, "new_4_diff_on_wheels", "inspect", sizes: Sizes, fields: F(Inspection.Comp.Driveline, "diff"));
            // found by a roll (oil pan, on stands): FOUND, then the repair
            Toolbox.SetRaise(st, car, Toolbox.Raise.Stands);
            Workbench.D100 = () => 12;
            var rPan = Workbench.DoCheck(st, car, Inspection.Comp.Engine, Sub(Inspection.Comp.Engine, "oilpan"));
            LifeHomePreview.Shoot(outDir, "new_5_roll_found_oilpan", "inspect", sizes: Sizes, fields: F(Inspection.Comp.Engine, "oilpan", "", rPan));
            // the repair estimate (a known fault: the valve cover gasket)
            LifeHomePreview.Shoot(outDir, "new_6_fix_estimate", "inspect", sizes: Sizes, fields: F(Inspection.Comp.Engine, "valvecover", "valve_cover_gasket"));
            // one step done; CONTINUE / STOP
            if (vc != null)
            {
                Workbench.D100 = () => 5;
                var rStep = Workbench.DoRepairStep(st, car, vc);
                LifeHomePreview.Shoot(outDir, "new_7_fix_step_done", "inspect", sizes: Sizes, fields: F(Inspection.Comp.Engine, "valvecover", vc.id, rStep));
                // a mishap on the next step (a fumble)
                Workbench.D100 = () => 100;
                var rMis = Workbench.DoRepairStep(st, car, vc);
                LifeHomePreview.Shoot(outDir, "new_8_fix_mishap", "inspect", sizes: Sizes, fields: F(Inspection.Comp.Engine, "valvecover", vc.id, rMis));
                // the job resumed later: its estimate with progress kept
                LifeHomePreview.Shoot(outDir, "new_9_fix_resume", "inspect", sizes: Sizes, fields: F(Inspection.Comp.Engine, "valvecover", vc.id));
            }
            // stalled: a hard job, a novice
            var tb = FaultCatalog.MakeById("timing_belt", origin);
            if (tb != null)
            {
                tb.hidden = false; tb.diagnosed = true; tb.cost = Mathf.Max(tb.cost, 900);
                car.faults.Add(tb);
                st.sysSkill[(int)Inspection.Comp.Engine] = 2f;
                LifeHomePreview.Shoot(outDir, "new_10_fix_stalled", "inspect", sizes: Sizes, fields: F(Inspection.Comp.Engine, "timing", "timing_belt"));
                st.sysSkill[(int)Inspection.Comp.Engine] = 15f;
            }
            // the wheels: the car side-on
            LifeHomePreview.Shoot(outDir, "new_11_system_wheels", "inspect", sizes: Sizes, fields: F(Inspection.Comp.Wheels));
            Workbench.D100 = () => UnityEngine.Random.Range(1, 101);
            Workbench.U01 = () => UnityEngine.Random.value;
            Debug.Log("[Bench] CLIP TOTAL " + LifeHomePreview.clipCount);
            Debug.Log("[Bench] done");
        }
    }
}
