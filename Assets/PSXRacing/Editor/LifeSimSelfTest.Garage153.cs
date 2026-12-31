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
                Guard(nameof(TestInspection), TestInspection);
                Guard(nameof(TestInspectPicture), TestInspectPicture);
            }
            finally { LifeSimManager.UseCareerSave(); Edition.Simulate(editionWas); }
            Line(failures == 0 ? "GARAGE153 SELF-TEST OK" : "GARAGE153 SELF-TEST FAILED (" + failures + ")");
            Debug.Log(log.ToString());
            File.WriteAllText(Path.Combine(Application.dataPath, "../PSXRacing_selftest_garage153.txt"), log.ToString());
        }

        /// <summary>Slide 5: everything under the car can be looked at on stands and on a lift, and each step up is a better chance in
        /// less time; the frame rails are welded on a lift only. (Called by TestInspection.)</summary>
        static void RaiseLadder()
        {
            var s = LifeRules.SeedNewGame("LADDER", 25, 3);
            LifeRules.SeedFallbackCar(s);
            var car = s.ActiveCar; s.money = 50000;
            foreach (var id in new[] { Toolbox.Lift, Toolbox.Impact }) if (!s.tools.Contains(id)) s.tools.Add(id);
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
