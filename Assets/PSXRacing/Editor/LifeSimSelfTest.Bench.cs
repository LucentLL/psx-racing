using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// HIDDEN-1222 (owner, 2026-12-22, slides 3-5): "The player shouldn't know whether
    /// they passed or failed." Each test runs the bench in two worlds with the same dice
    /// but for the check itself - nothing there against a fault missed, work that is
    /// right against work that is not - and compares everything the player can see:
    /// every string, colour, place and button of the page, the money, the skills, the
    /// diary, the car's numbers. Identical = pass.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        /// <summary>Only these: seconds. Writes PSXRacing_selftest_bench.txt.</summary>
        public static void RunBench()
        {
            log = new StringBuilder();
            failures = 0;
            var editionWas = Edition.Simulated;
            Edition.Simulate(EditionKind.All);
            try
            {
                RunBenchTests();
                LifeSimManager.UseScratchSave("selftest.inspection");   // never on the player's own key
                Guard(nameof(TestInspection), TestInspection);
                Guard(nameof(TestFaultCauseStamps), TestFaultCauseStamps);
                Guard(nameof(TestPuddleAndStarter), TestPuddleAndStarter);
                Guard(nameof(TestNoPartLeak), TestNoPartLeak);   // its own scratch key
            }
            finally { LifeSimManager.UseCareerSave(); Edition.Simulate(editionWas); }
            Line(failures == 0 ? "BENCH SELF-TEST OK" : "BENCH SELF-TEST FAILED (" + failures + ")");
            Debug.Log(log.ToString());
            File.WriteAllText(Path.Combine(Application.dataPath, "../PSXRacing_selftest_bench.txt"), log.ToString());
        }

        static void RunBenchTests()
        {
            bool onWas = Workbench.On;
            var d = Workbench.D100; var u = Workbench.U01; var sl = Workbench.Slip; var hu = Workbench.Hunch;
            Workbench.On = true;
            LifeSimManager.UseScratchSave("selftest.bench");
            try
            {
                // The result so far after each part: a run cut short still tells what it found.
                string only = System.Environment.GetEnvironmentVariable("PSX_BENCH_ONLY");   // a re-check of some of them
                foreach (var t in new System.Action[] { TestBenchLooks, TestBenchPlainView, TestBenchRepairs, TestBenchTwoRows, TestBenchMishaps, TestHiddenRules, TestBenchBelief })
                {
                    if (!string.IsNullOrEmpty(only) && System.Array.IndexOf(only.Split(','), t.Method.Name) < 0) continue;
                    float t0 = Time.realtimeSinceStartup;
                    Guard(t.Method.Name, t);
                    Line("    (" + t.Method.Name + ": " + (Time.realtimeSinceStartup - t0).ToString("0") + " s, " + failures + " failed so far)");
                    File.WriteAllText(Path.Combine(Application.dataPath, "../PSXRacing_selftest_bench_sofar.txt"), log.ToString());
                }
            }
            finally
            {
                BenchHoldSaves(false);
                Workbench.On = onWas;
                Workbench.D100 = d; Workbench.U01 = u; Workbench.Slip = sl; Workbench.Hunch = hu;
                LifeSimManager.DeleteSave();   // the scratch one
                LifeSimManager.UseCareerSave();
            }
        }

        const string BenchCar = "bench_car";

        /// <summary>A career with one plain car up on the lift and every tool, as JSON: each
        /// world starts from its own copy.</summary>
        static string BenchWorld(float skill)
        {
            LifeSimManager.StartNewGame("BENCHTEST", 30, LifeRules.DefaultJobIndex);
            var s = LifeSimManager.State;
            s.debugMode = false;
            var spec = CarCatalog.Get("honda_civic_sir_ii__eg___91");
            if (spec == null) foreach (var c in CarCatalog.All) if (c != null && c.price > 0) { spec = c; break; }
            s.cars.Clear();
            var car = new OwnedCar { id = BenchCar, specId = spec.id, displayName = spec.name, catalogPrice = spec.price, paidPrice = spec.price, odoMiles = 60000f };
            car.engine = 60f; car.carHP = 60f; car.paint = 60f; car.tires = 60f;
            s.cars.Add(car);
            s.activeCar = car.id;
            s.money = 50000;
            foreach (var id in new[] { Toolbox.Jack, Toolbox.Lift, Toolbox.Impact, Toolbox.Scope, Toolbox.Lamp }) if (!s.tools.Contains(id)) s.tools.Add(id);
            Toolbox.SetRaise(s, car, Toolbox.Raise.Lift);
            Workbench.Skill(s, Inspection.Comp.Engine);           // fills the list
            for (int i = 0; i < s.sysSkill.Count; i++) s.sysSkill[i] = skill;
            return JsonUtility.ToJson(s);
        }

        /// <summary>Every page saves the career as it opens, and each save forces the whole
        /// settings store to disk: a minute's test became ten on a busy machine. The scratch
        /// career is held instead (the save guard's own switch), for the pages only.</summary>
        static void BenchHoldSaves(bool on) =>
            typeof(LifeSimManager).GetField("holdWrites", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, on);

        static LifeState BenchLoad(string json, out OwnedCar car)
        {
            var s = JsonUtility.FromJson<LifeState>(json);
            typeof(LifeSimManager).GetField("state", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, s);
            car = s.FindCar(BenchCar);
            return s;
        }

        static CarFault BenchPlant(OwnedCar car, string id, bool hidden)
        {
            var f = FaultCatalog.MakeById(id, CarCatalog.Get(car.specId).origin);
            if (f == null) return null;
            f.hidden = hidden; f.diagnosed = !hidden;
            car.faults.Add(f);
            return f;
        }

        /// <summary>Everything the player could read off the career without looking at a page.</summary>
        static string BenchVisible(LifeState s, OwnedCar car, Workbench.Roll r)
        {
            var sb = new StringBuilder();
            if (r != null)
                sb.Append(r.outcome).Append('|').Append(Workbench.OutcomeWord(r)).Append('|').Append(r.line).Append('|').Append(r.minutes).Append('|')
                  .Append(r.blocksSpent).Append('|').Append(r.skillBefore.ToString("R")).Append('>').Append(r.skillAfter.ToString("R")).Append('|')
                  .Append(string.Join(",", r.revealed.ToArray())).Append('\n');
            sb.Append("money ").Append(s.money).Append(" day ").Append(s.day).Append(" slot ").Append(s.slotIndex).Append(" mech ").Append(s.mechSkill.ToString("R")).Append('\n');
            foreach (var k in s.sysSkill) sb.Append(k.ToString("R")).Append(' ');
            sb.Append("\ncar ").Append(car.engine).Append(' ').Append(car.carHP).Append(' ').Append(car.paint).Append(' ').Append(car.tires).Append(' ')
              .Append(car.benchLeft).Append(' ').Append(string.Join(",", car.inspectedSubs.ToArray())).Append('\n');
            foreach (var f in car.faults) if (FaultView.Known(f)) sb.Append("known ").Append(f.id).Append(' ').Append(f.label).Append('\n');
            foreach (var j in car.benchJobs) sb.Append("job ").Append(j.faultId).Append(' ').Append(j.done).Append('/').Append(j.steps).Append(' ').Append(j.belief)
                .Append(' ').Append(j.minutes).Append(' ').Append(j.partInHand).Append(' ').Append(j.partCost).Append('\n');
            sb.Append("gloss ").Append(PaintGloss.Of(car)).Append('\n');
            foreach (var l in s.calendarLog) sb.Append(l).Append('\n');
            return sb.ToString();
        }

        /// <summary>A page built and written out: every object, its place and size, every
        /// string with its colour, every picture's colour, every button and whether it works.</summary>
        static string BenchPage(string tab, OwnedCar car, Inspection.Comp comp, string sub, string fault, Workbench.Roll roll)
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var before = new HashSet<GameObject>(scene.GetRootGameObjects());
            var sb = new StringBuilder();
            MenuKit.ScreenSizeOverride = new Vector2(1920, 1080);
            try
            {
                Random.InitState(4242);
                car.floorCheckedDay = LifeSimManager.State.day;   // a puddle is a real thing on the floor, seen or not: not this test's
                var screen = new GameObject("BenchTestHome").AddComponent<LifeHomeScreen>();
                var any = BindingFlags.NonPublic | BindingFlags.Instance;
                System.Action<string, object> set = (n, v) =>
                {
                    var f = typeof(LifeHomeScreen).GetField(n, any);
                    if (f == null) Check(false, "the page has a field " + n); else f.SetValue(screen, v);
                };
                set("tab", tab); set("garageCarId", car.id); set("inspectCarId", car.id); set("benchCarId", car.id);
                set("inspectComp", comp); set("benchSubKey", sub ?? ""); set("benchFaultId", fault ?? ""); set("benchRoll", roll);
                BenchHoldSaves(true);
                typeof(LifeHomeScreen).GetMethod("Start", any | BindingFlags.Public).Invoke(screen, null);
                foreach (var go in scene.GetRootGameObjects())
                    if (!before.Contains(go)) BenchDump(go.transform, 0, sb);
            }
            finally
            {
                BenchHoldSaves(false);
                MenuKit.ScreenSizeOverride = Vector2.zero;
                foreach (var go in scene.GetRootGameObjects()) if (!before.Contains(go)) Object.DestroyImmediate(go);
            }
            return sb.ToString();
        }

        static void BenchDump(Transform t, int depth, StringBuilder sb)
        {
            sb.Append(depth).Append(' ').Append(t.name).Append(t.gameObject.activeSelf ? "" : " (off)");
            // The ONE thing left out is the root canvas's own rect: the engine sets it from the window whenever it next updates
            // its canvases, during the build of one page and after that of the next. No page writes it.
            var cv = t.GetComponent<Canvas>();
            if (cv == null || !cv.isRootCanvas)
            {
                if (t is RectTransform rt)
                {
                    sb.Append(' ').Append(rt.anchoredPosition).Append(rt.sizeDelta);
                    if (rt.anchorMin != rt.anchorMax || rt.anchorMin != rt.pivot) sb.Append(" at ").Append(rt.anchorMin).Append(rt.anchorMax).Append(rt.pivot);
                }
                if (t.localScale != Vector3.one) sb.Append(" scale ").Append(t.localScale);
                if (t.localRotation != Quaternion.identity) sb.Append(" turned ").Append(t.localEulerAngles);
            }
            var g = t.GetComponent<Graphic>();
            if (g is Text tx) sb.Append(" \"").Append(tx.text).Append("\" ").Append(tx.color).Append(' ').Append(tx.fontSize).Append(tx.fontStyle).Append(tx.alignment);
            else if (g != null) sb.Append(' ').Append(g.color);
            if (g is Image im) sb.Append(BenchPicture(im.sprite != null ? im.sprite.texture : null, im.sprite != null ? im.sprite.name : "")).Append(im.fillAmount < 1f ? " filled " + im.fillAmount.ToString("0.000") : "");
            if (g is RawImage ri) sb.Append(BenchPicture(ri.texture, "")).Append(ri.uvRect);
            if (g != null && !g.enabled) sb.Append(" (not drawn)");
            var cg = t.GetComponent<CanvasGroup>();
            if (cg != null) sb.Append(" group ").Append(cg.alpha).Append(cg.interactable ? "" : " dead");
            var b = t.GetComponent<Button>();
            if (b != null) sb.Append(b.interactable ? " button" : " dead button").Append(b.colors.normalColor);
            sb.Append('\n');
            for (int i = 0; i < t.childCount; i++) BenchDump(t.GetChild(i), depth + 1, sb);
        }

        static readonly Dictionary<Texture, string> benchPictures = new Dictionary<Texture, string>();
        /// <summary>A picture by its name and size, and by its pixels where they can be read (the icons are
        /// drawn at run time and have no names). What a camera drew is told by its size only.</summary>
        static string BenchPicture(Texture tex, string sprite)
        {
            if (tex == null) return "";
            if (!benchPictures.TryGetValue(tex, out var s))
            {
                s = " [" + tex.name + " " + tex.width + "x" + tex.height;
                if (tex is Texture2D t2 && t2.isReadable && t2.width <= 256 && t2.height <= 256) s += " " + Hash128.Compute(t2.GetRawTextureData()).ToString().Substring(0, 8);
                benchPictures[tex] = s += "]";
            }
            return s + sprite;
        }

        /// <summary>EVERY line two texts differ in (with the page it is on), or null. The first 40 are in the
        /// answer; the whole list is in PSXRacing_bench_differences.txt beside the result.</summary>
        static string BenchDiff(string a, string b)
        {
            if (a == b) return null;
            var all = BenchDiffs(a, b);
            var sb = new StringBuilder(all.Count + " line(s) differ:");
            for (int i = 0; i < Mathf.Min(40, all.Count); i++) sb.Append("\n        ").Append(i + 1).Append(") ").Append(all[i]);
            if (all.Count > 40) sb.Append("\n        and ").Append(all.Count - 40).Append(" more");
            System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "PSXRacing_bench_differences.txt"),
                System.DateTime.Now.ToString("MM-dd HH:mm:ss") + "  " + all.Count + " line(s)\n    " + string.Join("\n    ", all.ToArray()) + "\n");
            return sb.ToString();
        }

        static List<string> BenchDiffs(string a, string b)
        {
            var la = a.Split('\n'); var lb = b.Split('\n');
            System.Func<int, int, bool> same = (p, q) => (p < la.Length ? la[p] : null) == (q < lb.Length ? lb[q] : null);
            var all = new List<string>();
            string page = "";
            int i = 0, j = 0;
            while (i < la.Length || j < lb.Length)
            {
                if (i + 1 < la.Length && la[i + 1].StartsWith("0 ") && !la[i].StartsWith("0 ") && la[i].Length > 0 && !char.IsDigit(la[i][0])) page = "on \"" + la[i] + "\": ";
                if (same(i, j)) { i++; j++; continue; }
                // How far each side runs before the two agree again (two lines running).
                int di = -1, dj = -1;
                for (int d = 1; d <= 120 && di < 0; d++)
                    for (int k = 0; k <= d; k++)
                        if (i + k <= la.Length && j + d - k <= lb.Length && same(i + k, j + d - k) && same(i + k + 1, j + d - k + 1)) { di = k; dj = d - k; break; }
                if (di < 0) { di = i < la.Length ? 1 : 0; dj = j < lb.Length ? 1 : 0; }
                // Between, only what is not on both sides (the longest common run of lines is taken out).
                var common = new int[di + 1, dj + 1];
                for (int p = di - 1; p >= 0; p--)
                    for (int q = dj - 1; q >= 0; q--)
                        common[p, q] = same(i + p, j + q) ? common[p + 1, q + 1] + 1 : Mathf.Max(common[p + 1, q], common[p, q + 1]);
                var gone = new List<string>(); var come = new List<string>();
                System.Action pair = () =>
                {
                    for (int k = 0; k < Mathf.Max(gone.Count, come.Count); k++) all.Add(page + (k < gone.Count ? gone[k] : "(nothing)") + "   <>   " + (k < come.Count ? come[k] : "(nothing)"));
                    gone.Clear(); come.Clear();
                };
                for (int p = 0, q = 0; p < di || q < dj;)
                {
                    if (p < di && q < dj && same(i + p, j + q)) { pair(); p++; q++; }
                    else if (q >= dj || (p < di && common[p + 1, q] >= common[p, q + 1])) gone.Add(la[i + p++]);
                    else come.Add(lb[j + q++]);
                }
                pair();
                i += di; j += dj;
            }
            return all;
        }

        static void BenchDice(int d100, float slip = 0.99f, float hunch = 0f)
        {
            Workbench.D100 = () => d100; Workbench.U01 = () => 0.5f; Workbench.Slip = () => slip; Workbench.Hunch = () => hunch;
        }

        /// <summary>Every part of the car: nothing there and seen well, nothing there and
        /// looked at badly, a fault there and missed. Then a second and a third look.</summary>
        static void TestBenchLooks()
        {
            Line("TestBenchLooks (nothing there = missed, in every string and colour):");
            string world = BenchWorld(50f);
            int parts = 0, pages = 0, leaks = 0, finds = 0, planted = 0;
            foreach (var c in Inspection.Order)
                foreach (var sub in Inspection.SubsOf(c))
                {
                    parts++;
                    string id = null;
                    foreach (var q in sub.ids) if (FaultCatalog.MakeById(q, "jpn") != null) { id = q; break; }
                    var seen = new string[3];
                    for (int k = 0; k < 3; k++)
                    {
                        var s = BenchLoad(world, out var car);
                        if (k == 2 && id != null) { BenchPlant(car, id, true); planted++; }
                        var sb = new StringBuilder();
                        for (int look = 0; look < 3; look++)
                        {
                            BenchDice(k == 0 ? 1 : 100);
                            var r = Workbench.DoCheck(s, car, c, sub);
                            sb.Append("look ").Append(look + 1).Append('\n').Append(BenchVisible(s, car, r));
                            if (look != 1) { sb.Append(BenchPage("inspect", car, c, sub.key, "", r)); pages++; }
                        }
                        sb.Append("the part\n").Append(BenchPage("inspect", car, c, sub.key, "", null));
                        sb.Append("the system\n").Append(BenchPage("inspect", car, c, "", "", null));
                        pages += 2;
                        seen[k] = sb.ToString();
                    }
                    string d1 = BenchDiff(seen[0], seen[1]), d2 = BenchDiff(seen[0], seen[2]);
                    if (d1 != null) { leaks++; Line("    " + sub.label + " passed / failed: " + d1); }
                    if (d2 != null) { leaks++; Line("    " + sub.label + " nothing / missed " + id + ": " + d2); }
                    if (id == null) continue;
                    // And a find is told: the fault by its name, and he learns more from it.
                    var s2 = BenchLoad(world, out var car2);
                    var f2 = BenchPlant(car2, id, true);
                    BenchDice(1);
                    var r2 = Workbench.DoCheck(s2, car2, c, sub);
                    if (r2.outcome == Workbench.Outcome.Found && !f2.hidden && Workbench.OutcomeWord(r2).Contains(f2.label) &&
                        r2.skillAfter - r2.skillBefore > Workbench.LookGain + 0.5f) finds++;
                    else Line("    " + sub.label + ": " + id + " passed the roll and was not told: " + Workbench.OutcomeWord(r2));
                }
            Check(leaks == 0, parts + " parts, three looks each, " + pages + " pages: a miss reads like nothing there", leaks + " differ");
            Check(planted > 0 && finds == planted, "a check that passes tells the fault", finds + " of " + planted);

            // The computer's pages and the car's own after the missed look.
            leaks = 0;
            foreach (var tab in new[] { "carmenu", "repairs", "service", "garage", "main", "specs" })
            {
                var a = new string[2];
                for (int k = 0; k < 2; k++)
                {
                    BenchLoad(world, out var car);
                    if (k == 1) BenchPlant(car, "oil_leak", true);
                    BenchDice(100);
                    Workbench.SubOf("oil_leak", out var c0);
                    Workbench.DoCheck(LifeSimManager.State, car, c0, Workbench.SubOf("oil_leak", out c0));
                    a[k] = BenchPage(tab, car, c0, "", "", null);
                }
                string df = BenchDiff(a[0], a[1]);
                if (df != null) { leaks++; Line("    page " + tab + ": " + df); }
            }
            Check(leaks == 0, "the car's other pages say nothing about a missed fault", leaks + " differ");
        }

        /// <summary>Damage the car's own picture shows is told by any look at that part, however
        /// the roll went: "LOOKS FINE TO YOU" beside a dented door would say it had failed. The
        /// same row with nothing to see (his own repair of it did not hold) still takes a roll.</summary>
        static void TestBenchPlainView()
        {
            Line("TestBenchPlainView (what shows is found by any look):");
            string world = BenchWorld(15f);
            foreach (var id in new[] { DamageModel.PanelId, DamageModel.LampId, DamageModel.GlassId, WheelScuff.IdFor(0), SrsBag.Id, CrashFates.FrameId, DamageModel.BarId, DamageModel.ExhaustId })
                foreach (bool shows in new[] { true, false })
                {
                    var s = BenchLoad(world, out var car);
                    var sub = Workbench.SubOf(id, out var comp);
                    var f = BenchPlant(car, id, true);
                    if (sub == null || f == null) { Check(false, id + " has a row and a check"); break; }
                    f.stage = shows ? 2f : 0f; f.mag = shows ? 4f : 0f; f.zone1 = shows ? DamageModel.ZFront : 0; f.hitSide = shows ? -1 : 0;
                    // A crushed bar is behind the cover and an exhaust is under the car: neither shows. A wreck always does.
                    bool want = id == CrashFates.FrameId || (shows && id != DamageModel.BarId && id != DamageModel.ExhaustId);
                    BenchDice(100);
                    var r = Workbench.DoCheck(s, car, comp, sub);
                    Check(!r.passed && f.hidden == !want && r.outcome == (want ? Workbench.Outcome.Found : Workbench.Outcome.LooksFine),
                          id + (shows ? ", struck" : ", nothing to see") + ": a look that fails its roll " + (want ? "still tells it" : "finds nothing"), Workbench.OutcomeWord(r));
                }
        }

        /// <summary>The same job done right and done wrong, with the same belief: every page
        /// on the way, and the whole of what is left after CALL IT DONE.</summary>
        static void TestBenchRepairs()
        {
            Line("TestBenchRepairs (right = wrong, at the same belief):");
            string world = BenchWorld(70f);
            int jobs = 0, leaks = 0, truths = 0;
            foreach (var id in new[] { "oil_leak", "valve_cover_gasket", "cooling_fail", "radiator_leak", "paint_fade", "minor_rust", "panel_damage", "lamp_out", "bushing_clunk", "battery_drain" })
                foreach (float hunch in new[] { 0f, 0.999f })
                {
                    if (Workbench.SubOf(id, out var comp) == null) { Line("    " + id + ": no check on this car"); continue; }
                    var seen = new string[2]; bool ok = true;
                    for (int k = 0; k < 2; k++)
                    {
                        var s = BenchLoad(world, out var car);
                        var f = BenchPlant(car, id, false);
                        if (f == null) { ok = false; break; }
                        if (id == "panel_damage" || id == "lamp_out") { f.zone1 = 1; f.mag = 0.05f; }
                        if (id == "radiator_leak") { car.radiator = 50f; car.hoses = 50f; car.fan = 95f; }   // worn, with a newer fan: the COOLING bar must not tell
                        FaultCause.Stamp(f, FaultCause.Impact, s.day, car.odoMiles, "a wall");
                        string subKey = Workbench.SubOf(id, out comp).key;
                        var sb = new StringBuilder();
                        for (int step = 0; step < 8; step++)
                        {
                            var e = Workbench.ForRepair(s, car, f);
                            if (e.job != null && e.job.Assembled) break;
                            BenchDice(k == 1 && e.stepNo == e.steps ? 100 : 1, 0.99f, hunch);
                            var r = Workbench.DoRepairStep(s, car, f);
                            if (r.outcome == Workbench.Outcome.Stalled) { Line("    " + id + " stalled: " + r.line); ok = false; break; }
                            sb.Append(BenchVisible(s, car, r)).Append(BenchPage("inspect", car, comp, subKey, id, r));
                        }
                        if (!ok) break;
                        // Left and come back to: the same belief, no roll in hand.
                        sb.Append("reopened\n").Append(BenchPage("inspect", car, comp, subKey, id, null));
                        var job = Workbench.JobFor(car, id);
                        int flaws = job.flaws;
                        Check(job.belief == (hunch < 0.5f ? 1 : 2), id + (k == 0 ? " right" : " wrong") + ": the belief is the hunch's", job.belief);
                        Check(flaws == k, id + (k == 0 ? " right" : " wrong") + ": flaws kept", flaws);
                        ok = Workbench.CallDone(s, car, f);
                        sb.Append("called done\n").Append(BenchVisible(s, car, null));
                        foreach (var tab in new[] { "inspect", "carmenu", "repairs", "service", "garage", "main" })
                            sb.Append(tab).Append('\n').Append(BenchPage(tab, car, comp, tab == "inspect" ? subKey : "", "", null));
                        var left = car.faults.FindAll(x => x.id == id);
                        bool truth = k == 0 ? left.Count == 0
                                            : left.Count == 1 && left[0].hidden && !left[0].diagnosed && left[0].botched && left[0].add == 0 && left[0].cause == FaultCause.Workmanship;
                        if (truth) truths++; else Line("    " + id + (k == 0 ? " right" : " wrong") + ": the car is left with " + left.Count + " row(s) of it");
                        seen[k] = sb.ToString();
                    }
                    if (!ok) { Check(false, id + " walks to the end"); continue; }
                    jobs++;
                    string df = BenchDiff(seen[0], seen[1]);
                    if (df != null) { leaks++; Line("    " + id + ": " + df); }
                }
            Check(jobs >= 12 && leaks == 0, jobs + " jobs: every page and number the same, right or wrong", leaks + " differ");
            Check(truths == jobs * 2, "the car itself knows: fixed when right, the fault still on it (hidden, own work) when wrong", truths + " of " + jobs * 2);
        }

        /// <summary>A crash leaves two rows of one id (a lamp each side, two panels): one job
        /// clears both from the list, right or wrong. Then the car is hit again: the new row
        /// is known, seen, and the one the bench prices and finishes.</summary>
        static void TestBenchTwoRows()
        {
            Line("TestBenchTwoRows:");
            var three = BenchDiffs("0 page\n1 a\n1 b\n1 c\n1 d\n1 e\n1 f\n", "0 page\n1 a\n1 X\n1 c\n1 d\n1 NEW\n1 e\n1 Y\n");
            Check(three.Count == 3, "the comparison of two pages tells every difference, not the first", string.Join(" | ", three.ToArray()));
            string world = BenchWorld(70f);
            foreach (var id in new[] { DamageModel.LampId, DamageModel.PanelId })
            {
                if (Workbench.SubOf(id, out var comp) == null) { Check(false, id + " has a check"); continue; }
                string subKey = Workbench.SubOf(id, out comp).key;
                var seen = new string[2];
                for (int k = 0; k < 2; k++)
                {
                    var s = BenchLoad(world, out var car);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var h = BenchPlant(car, id, false);
                        h.zone1 = DamageModel.ZFront; h.hitSide = side; h.stage = 2f; h.mag = 4f;
                        FaultCause.Stamp(h, FaultCause.Impact, s.day, car.odoMiles, "a wall");
                    }
                    var f = Workbench.KnownRow(car, id);
                    BenchRunJob(s, car, f, k == 1 ? 100 : 1);
                    var sb = new StringBuilder();
                    sb.Append(BenchPage("inspect", car, comp, subKey, id, null));
                    Check(Workbench.CallDone(s, car, f), id + (k == 0 ? " right" : " wrong") + " is called done");
                    sb.Append(BenchVisible(s, car, null)).Append("value ").Append(CarMarket.CarValue(car));
                    foreach (var tab in new[] { "inspect", "carmenu", "repairs", "service", "garage" }) sb.Append(tab).Append('\n').Append(BenchPage(tab, car, comp, "", "", null));
                    seen[k] = sb.ToString();
                    Check(Workbench.KnownRow(car, id) == null, id + (k == 0 ? " right" : " wrong") + ": neither row is left on the list");
                    Check(car.faults.FindAll(x => x.id == id).Count == k, id + (k == 0 ? " right: none left" : " wrong: one left, hidden"), car.faults.FindAll(x => x.id == id).Count);
                    if (k == 0) continue;
                    // Hit again on the same place.
                    var rec = new DamageBank.IncidentRec { hitId = 9001, zone = DamageModel.ZFront, side = -1, dv = 9f, band = 2, corner = -1 };
                    rec.rows = new List<DamageBank.RowRec> { new DamageBank.RowRec { id = id, stage = 2, mag = 4f, zone = DamageModel.ZFront, side = -1, corner = -1 } };
                    Check(DamageBank.Preview(car, rec, s.day).Count == 1, id + ": a new hit on it is a new row", DamageBank.Preview(car, rec, s.day).Count);
                    var nw = BenchPlant(car, id, false);           // the row the fold adds, behind the hidden one
                    nw.stage = 2f; nw.zone1 = DamageModel.ZFront; nw.hitSide = -1; nw.cost = 777;
                    Check(Workbench.KnownRow(car, id) == nw && car.faults.Find(x => x.id == id) != nw, id + ": the bench takes the new row, not the hidden one before it");
                    BenchRunJob(s, car, nw, 1);
                    Check(Workbench.CallDone(s, car, nw) && !car.faults.Exists(x => x.id == id), id + ": done right, both are off the car");
                }
                string df = BenchDiff(seen[0], seen[1]);
                Check(df == null, id + " on both sides: right = wrong", df);
            }
            // The other row a hit merges by id alone: a cracked roof glass.
            var st = BenchLoad(world, out var c2);
            var g = BenchPlant(c2, DamageModel.GlassId, false);
            g.stage = 3f; g.severity = 2f;
            Workbench.LeaveUnfixed(st, c2, g);
            Check(DamageBank.StageOf(g) == 0f, "glass he put right by eye shows no stage", DamageBank.StageOf(g));
            var r2 = new DamageBank.IncidentRec { hitId = 9002, dv = 9f, band = 2, corner = -1 };
            r2.rows = new List<DamageBank.RowRec> { new DamageBank.RowRec { id = DamageModel.GlassId, stage = 1, mag = 2f, corner = -1 } };
            Check(DamageBank.Preview(c2, r2, st.day).Count == 1, "and a new crack is a new crack", DamageBank.Preview(c2, r2, st.day).Count);
        }

        /// <summary>A whole job: every step right but the last, which is <paramref name="last"/>.</summary>
        static void BenchRunJob(LifeState s, OwnedCar car, CarFault f, int last)
        {
            for (int i = 0; i < 8; i++)
            {
                var e = Workbench.ForRepair(s, car, f);
                if (e.job != null && e.job.Assembled) return;
                BenchDice(e.stepNo == e.steps ? last : 1);
                if (Workbench.DoRepairStep(s, car, f).outcome == Workbench.Outcome.Stalled) { Check(false, f.id + " stalls", Workbench.ForRepair(s, car, f).stall); return; }
            }
        }

        /// <summary>A mishap is seen to happen, and must not tell of a hidden fault either.</summary>
        static void TestBenchMishaps()
        {
            Line("TestBenchMishaps:");
            string world = BenchWorld(15f);
            Workbench.SubOf("valve_cover_gasket", out var comp);
            var sub = Workbench.SubOf("valve_cover_gasket", out comp);
            var seen = new string[2];
            for (int k = 0; k < 2; k++)
            {
                var s = BenchLoad(world, out var car);
                if (k == 1) BenchPlant(car, "valve_cover_gasket", true);
                BenchDice(100, 0f);
                var r = Workbench.DoCheck(s, car, comp, sub);
                Check(r.outcome == Workbench.Outcome.Mishap, "a look can slip", r.outcome);
                // Workbench.AddMishapFault: one stamp for the row it makes and for the one that was there hidden.
                var made = car.faults.FindAll(x => FaultView.Known(x));
                Check(made.Count == 1 && made[0].cause == FaultCause.Workmanship && made[0].causeNote.StartsWith("your own work: ") && made[0].bornDay == s.day,
                      k == 0 ? "the fault it leaves is stamped as his own work" : "and so is one that was there hidden", made.Count > 0 ? made[0].cause + " / " + made[0].causeNote : "no row");
                seen[k] = BenchVisible(s, car, r) + BenchPage("inspect", car, comp, sub.key, "", r);
            }
            Check(BenchDiff(seen[0], seen[1]) == null, "a slip reads the same with the same fault hidden there", BenchDiff(seen[0], seen[1]));

            // In a repair: a step lost, and the ruined part is bought once more, once.
            var st = BenchLoad(world, out var c2);
            var f = BenchPlant(c2, "oil_leak", false);
            Workbench.SubOf("oil_leak", out var oc);
            st.sysSkill[(int)oc] = 25f;
            BenchDice(1);
            int m0 = st.money;
            Workbench.DoRepairStep(st, c2, f);
            var job = Workbench.JobFor(c2, "oil_leak");
            Check(m0 - st.money == job.partCost && job.partInHand, "the part is bought at the start", m0 - st.money);
            BenchPlant(c2, "valve_cover_gasket", false);   // the mishap's own fault is known: it is the part then
            BenchDice(1, 0f);
            int done = job.done;
            var rm = Workbench.DoRepairStep(st, c2, f);
            Check(rm.outcome == Workbench.Outcome.Mishap && job.done == Mathf.Max(0, done - 1) && !job.partInHand, "a slip ruins the part and costs a step", rm.line);
            int m1 = st.money;
            BenchDice(1);
            Workbench.DoRepairStep(st, c2, f);
            Workbench.DoRepairStep(st, c2, f);
            Check(m1 - st.money == job.partCost, "another part is bought once", m1 - st.money);
        }

        static void TestHiddenRules()
        {
            Line("TestHiddenRules:");
            string world = BenchWorld(50f);
            // ---- looking again: allowed, for less chance, less time and less to learn.
            var s = BenchLoad(world, out var car);
            var sub = Workbench.SubOf("oil_leak", out var c);
            BenchPlant(car, "oil_leak", true);
            var e1 = Workbench.ForCheck(s, car, c, sub);
            BenchDice(100);
            var r1 = Workbench.DoCheck(s, car, c, sub);
            var e2 = Workbench.ForCheck(s, car, c, sub);
            Check(e2.stall == null && e2.looks == 1, "a part can be looked at again the same day", e2.stall);
            Check(e2.need == e1.need - Workbench.AgainPct && e2.minHi < e1.minHi, "the second look: less chance, less time", e1.need + "% " + Workbench.Range(e1) + " > " + e2.need + "% " + Workbench.Range(e2));
            var r2 = Workbench.DoCheck(s, car, c, sub);
            Check(r2.skillAfter - r2.skillBefore < r1.skillAfter - r1.skillBefore, "and less to learn", (r2.skillAfter - r2.skillBefore).ToString("0.00"));
            for (int i = 0; i < 8; i++) Workbench.DoCheck(s, car, c, sub);
            Check(Workbench.ForCheck(s, car, c, sub).need >= Mathf.Max(5, e1.need - Workbench.AgainMax), "never below four looks' worth", Workbench.ForCheck(s, car, c, sub).need);
            BenchDice(1);
            Check(Workbench.DoCheck(s, car, c, sub).outcome == Workbench.Outcome.Found, "a later look can find what the first missed");

            // ---- a repair that did not hold: found again, named as his own, paid once more, and its points are not given twice.
            s = BenchLoad(world, out car);
            var f = BenchPlant(car, "oil_leak", false);
            float cond0 = car.engine + car.carHP + car.paint + car.tires; int add = Mathf.RoundToInt(f.add);
            System.Action<int> work = last =>
            {
                for (int i = 0; i < 8; i++)
                {
                    var e = Workbench.ForRepair(s, car, f);
                    if (e.job != null && e.job.Assembled) break;
                    BenchDice(e.stepNo == e.steps ? last : 1);
                    Workbench.DoRepairStep(s, car, f);
                }
            };
            int m0 = s.money;
            work(100);
            int part = m0 - s.money;
            Workbench.CallDone(s, car, f);
            float cond1 = car.engine + car.carHP + car.paint + car.tires;
            Check(Mathf.Abs(cond1 - cond0 - add) < 0.01f, "the condition moves as for a repair that held", cond1 - cond0);
            BenchDice(1);
            var again = Workbench.DoCheck(s, car, c, sub);
            Check(again.outcome == Workbench.Outcome.Found && again.line.Contains("did not hold"), "a later look finds his own work", again.line);
            Check(f.causeNote.Contains("your own repair"), "its cause is his own work", f.causeNote);
            int m1 = s.money;
            work(1);
            Check(m1 - s.money == part && part > 0, "doing it over costs the part again, once", m1 - s.money);
            Workbench.CallDone(s, car, f);
            Check(!car.faults.Exists(x => x.id == "oil_leak"), "and then it is off the car");
            Check(Mathf.Abs(car.engine + car.carHP + car.paint + car.tires - cond1) < 0.01f, "the same points are not given twice", car.engine + car.carHP + car.paint + car.tires - cond1);

            // ---- going over it: passing mends it, failing changes nothing, both keep every step.
            s = BenchLoad(world, out car);
            f = BenchPlant(car, "oil_leak", false);
            work(100);
            var job = Workbench.JobFor(car, "oil_leak");
            int steps = job.done, money = s.money;
            BenchDice(100);
            var over = Workbench.DoRepairStep(s, car, f);
            Check(over.est.goOver && over.outcome == Workbench.Outcome.Judged && job.done == steps && job.flaws == 1, "going over it badly changes nothing", job.done + "/" + job.steps + " flaws " + job.flaws);
            BenchDice(1);
            Workbench.DoRepairStep(s, car, f);
            Check(job.flaws == 0 && job.done == steps && s.money == money, "going over it well mends it, at no new part", job.flaws);

            // ---- a wreck's rows are plain to see.
            s = BenchLoad(world, out car);
            foreach (var id in new[] { "frame_bent", "subframe_failed", "knuckle_broken", "roof_crushed" })
            {
                var w = new CarFault { id = id, label = id };
                bool plain = Workbench.PlainToSee(w);
                Check(plain && !Workbench.CanCallDone(new BenchJob { faultId = id, steps = 2, done = 2, belief = 2, flaws = 1 }, w)
                            && Workbench.CanCallDone(new BenchJob { faultId = id, steps = 2, done = 2, belief = 1 }, w), id + ": cannot be called done while it is wrong");
            }

            // ---- an old save's job.
            var old = JsonUtility.FromJson<BenchJob>("{\"faultId\":\"oil_leak\",\"steps\":3,\"done\":2,\"partInHand\":true,\"partCost\":120,\"startedDay\":4}");
            Check(old.flaws == 0 && old.belief == 0 && !old.Assembled && old.done == 2, "a job from an old save goes on where it was");

            // ---- no screen reads the truth.
            int reads = 0;
            foreach (var file in Directory.GetFiles(Path.Combine(Application.dataPath, "PSXRacing", "Scripts"), "*.cs", SearchOption.AllDirectories))
            {
                if (file.EndsWith("Workbench.cs")) continue;
                string src = File.ReadAllText(file);
                if (System.Text.RegularExpressions.Regex.IsMatch(src, @"(benchRoll|\br|\broll)\.passed\b(?!\s*=)|\.flaws\b"))
                {
                    // Only code that holds a bench roll or job counts.
                    if (!src.Contains("Workbench.Roll") && !src.Contains("BenchJob")) continue;
                    foreach (var ln in src.Split('\n'))
                    {
                        string t = ln.Trim();
                        if (t.StartsWith("//") || t.StartsWith("///")) continue;
                        if (System.Text.RegularExpressions.Regex.IsMatch(t, @"(benchRoll|\br|\broll)\.passed\b|\.flaws\b")) { reads++; Line("    " + Path.GetFileName(file) + ": " + t); }
                    }
                }
            }
            Check(reads == 0, "no code outside the rules reads whether a check passed", reads);

            // ---- a car being looked at: one walk-round a day.
            var v = new Viewing { car = car };
            s.day = 12;
            Viewings.LookOver(s, v);
            Check(Viewings.LookedOverToday(s, v), "walked round today");
            s.day = 13;
            Check(!Viewings.LookedOverToday(s, v), "tomorrow he may again");

            // ---- GET UNDER IT on a car for sale: the seller comes down for what is found, and for nothing else.
            var oilSub = Workbench.SubOf("oil_leak", out var oilComp);
            Viewing ForSale()
            {
                s = BenchLoad(world, out car);
                BenchPlant(car, "oil_leak", true);
                var sale = new Viewing { key = "bench-sale", source = "paper", car = car, askPrice = 4000, offerPrice = 4000 };
                s.viewings.Add(sale);
                return sale;
            }
            var sold = ForSale();
            BenchDice(100);
            var look = Workbench.DoCheck(s, car, oilComp, oilSub);
            Check(look.outcome == Workbench.Outcome.LooksFine && look.priceOff == 0 && sold.offerPrice == 4000, "a look that misses it leaves the price alone", sold.offerPrice);
            BenchDice(1);
            look = Workbench.DoCheck(s, car, oilComp, oilSub);
            Check(look.outcome == Workbench.Outcome.Found && sold.offerPrice == Viewings.Reprice(sold) && look.priceOff == 4000 - sold.offerPrice && look.priceOff > 0,
                  "a find under the car takes off what the walk-round would", look.priceOff + " off, to " + sold.offerPrice);
            int after = sold.offerPrice;
            look = Workbench.DoCheck(s, car, oilComp, oilSub);
            Check(look.priceOff == 0 && sold.offerPrice == after, "and only once", sold.offerPrice);
            sold = ForSale();
            sold.offerPrice = 3600;   // talked down 10 % before he got under it
            BenchDice(1);
            Workbench.DoCheck(s, car, oilComp, oilSub);
            Check(sold.offerPrice < 3600 && sold.offerPrice < Viewings.Reprice(sold), "a haggle already won is kept", sold.offerPrice + " / " + Viewings.Reprice(sold));
            sold = ForSale();
            car.faults[0].cause = FaultCause.Workmanship; car.faults[0].hidden = false; car.faults[0].diagnosed = true;
            Check(Viewings.Reprice(sold) == 4000, "what he broke himself is no reason to come down", Viewings.Reprice(sold));

            // ---- a find that brings no cut says so: at the seller's lowest price, and for what the advert owned up to.
            string Found(string which, System.Action<Viewing> how)
            {
                sold = ForSale();
                how(sold);
                sold.offerPrice = Viewings.Reprice(sold);
                int before = sold.offerPrice;
                BenchDice(1);
                look = Workbench.DoCheck(s, car, oilComp, oilSub);
                Check(look.outcome == Workbench.Outcome.Found && look.priceOff == 0 && sold.offerPrice == before, which + ": found, and nothing comes off", before);
                return BenchPage("inspect", car, oilComp, oilSub.key, "", look);
            }
            string lowest = Found("at his lowest price", v1 =>
            {
                foreach (var id in new[] { "timing_belt", "trans_slip", "cooling_fail", "alternator", "frame_rust", "strut_wear", "rotor_warp", "ball_joint" }) BenchPlant(car, id, false);
            });
            Check(sold.offerPrice == 1400 && lowest.Contains("The price stays at " + MenuKit.Money(1400)), "the page says the price stays at his lowest", sold.offerPrice);
            string told = Found("the advert's own problem", v1 => car.faults[0].cause = FaultCause.Seller);
            Check(told.Contains("The price stays at " + MenuKit.Money(4000)), "and that it was in the price already");
            sold = ForSale();
            BenchDice(100);
            look = Workbench.DoCheck(s, car, oilComp, oilSub);
            string missed = BenchPage("inspect", car, oilComp, oilSub.key, "", look);
            Check(!missed.Contains("The price stays") && !missed.Contains("The seller comes down"), "a look that misses it speaks of no price");
            BenchDice(1);
            look = Workbench.DoCheck(s, car, oilComp, oilSub);
            string cut = BenchPage("inspect", car, oilComp, oilSub.key, "", look);
            Check(cut.Contains("The seller comes down ") && !cut.Contains("The price stays"), "one that brings a cut names the cut", look.priceOff);

            // ---- a fault's cut held to N repairs of it (Viewings.RepairCap: the owner is asked, OFF until he says).
            Check(!Viewings.RepairCap, "the cap on a fault's cut is off");
            bool capWas = Viewings.RepairCap;
            try
            {
                sold = ForSale();
                sold.askPrice = sold.offerPrice = 9788;
                var leak = car.faults[0];
                leak.hidden = false; leak.diagnosed = true; leak.cost = 160;
                float table = FaultCatalog.TierPriceMult(FaultCatalog.TierOf(leak.id));
                int byTable = Mathf.RoundToInt(9788 * table);
                Check(Viewings.Reprice(sold) == byTable, "off: the table alone, whatever the repair costs", Viewings.Reprice(sold));
                Viewings.RepairCap = true;
                Check(Viewings.Reprice(sold) == 9788 - Viewings.CutRepairs * 160, "on: a $160 leak takes off " + Viewings.CutRepairs + " repairs", 9788 - Viewings.Reprice(sold));
                leak.cost = 5000;
                Check(Viewings.Reprice(sold) == byTable, "a dear repair: the table, which is less", Viewings.Reprice(sold));
                leak.cost = 0;
                Check(Viewings.Reprice(sold) == byTable, "no repair price: the table", Viewings.Reprice(sold));
                leak.cost = 160;
                var second = BenchPlant(car, "alignment", false);
                second.cost = 60;
                Check(Viewings.Reprice(sold) == 9788 - Viewings.CutRepairs * 220, "two faults: each its own repairs", 9788 - Viewings.Reprice(sold));
                car.faults.Clear();
                for (int i = 0; i < 12; i++) { var f1 = FaultCatalog.MakeById("oil_leak", "jpn"); f1.hidden = false; f1.diagnosed = true; f1.cost = 900; car.faults.Add(f1); }
                Check(Viewings.Reprice(sold) == Mathf.RoundToInt(9788 * 0.35f), "all of them together: never under 35 %", Viewings.Reprice(sold));
                // the look under the car goes by the same rule
                sold = ForSale();
                sold.askPrice = sold.offerPrice = 9788;
                car.faults[0].cost = 160;
                BenchDice(1);
                look = Workbench.DoCheck(s, car, oilComp, oilSub);
                Check(look.priceOff == Viewings.CutRepairs * 160, "GET UNDER IT by the same rule", look.priceOff);
            }
            finally { Viewings.RepairCap = capWas; }

            // ---- the header names where he stands (12-23: AT HOME stood over a stranger's car).
            {
                sold = ForSale();
                var screen = new GameObject("BenchTestHeader").AddComponent<LifeHomeScreen>();
                int cabWas = HomeCalls.TaxiVisitOrd; string cabTo = HomeCalls.TaxiPlaceId;
                try
                {
                    HomeCalls.TaxiVisitOrd = -1;
                    PSXRacing.Town.TownReturn.Clear();
                    var any = BindingFlags.NonPublic | BindingFlags.Instance;
                    string Where(string tab, string inspected)
                    {
                        typeof(LifeHomeScreen).GetField("tab", any).SetValue(screen, tab);
                        typeof(LifeHomeScreen).GetField("inspectCarId", any).SetValue(screen, inspected);
                        return (string)typeof(LifeHomeScreen).GetMethod("HeaderWhere", any).Invoke(screen, null);
                    }
                    void Says(string tab, string inspected, string want, string what) { string got = Where(tab, inspected); Check(got == want, what, got); }
                    s.activeCar = "";
                    sold.car = car = new OwnedCar { id = "view#bench", specId = car.specId, displayName = car.displayName };
                    s.activeViewing = sold.key;
                    foreach (var tab in new[] { "viewing", "inspect", "inspectfocus" }) Says(tab, car.id, "AT A PRIVATE SELLER'S", "a private seller's car, " + tab);
                    sold.source = "lot";
                    foreach (var tab in new[] { "viewing", "inspect", "dealer" }) Says(tab, car.id, "AT " + CarWhere.DealerName, "a car on the lot, " + tab);
                    Says("inspect", BenchCar, "AT HOME", "his own car under his own roof");
                    Says("main", car.id, "AT HOME", "the hub");
                    Says("videostore", "", "VIDEO STORE", "the tape counter");   // (short since 331eea44: a notice stands beside it on a 4:3 screen)
                    s.fate.page = "hospital";
                    Says("fate", "", "AT THE HOSPITAL", "waking up after the crash");
                    s.fate.page = "";
                    HomeCalls.TaxiVisitOrd = Duty.NowOrd(s); HomeCalls.TaxiPlaceId = "mechanic";
                    Says("service", "", "AT " + Places.ById("mechanic").name, "the cab's stop");
                }
                finally { HomeCalls.TaxiVisitOrd = cabWas; HomeCalls.TaxiPlaceId = cabTo; Object.DestroyImmediate(screen.gameObject); }
            }

            // ---- tools: over a mechanic's counter, never at home.
            bool menuWas = HomeMenu.On;
            int visitWas = HomeCalls.TaxiVisitOrd; string placeWas = HomeCalls.TaxiPlaceId;
            try
            {
                HomeMenu.On = true;
                HomeCalls.TaxiVisitOrd = -1;
                s = BenchLoad(world, out car);
                s.tools.Remove(Toolbox.Lamp);
                int had = s.money;
                Check(Toolbox.BuyAtCounter(s, Toolbox.Lamp) != null && !Toolbox.Owned(s, Toolbox.Lamp) && s.money == had, "no tool is bought at home", Toolbox.CounterRefusal(s));
                HomeCalls.TaxiVisitOrd = Duty.NowOrd(s); HomeCalls.TaxiPlaceId = "mechanic";
                Check(Toolbox.BuyAtCounter(s, Toolbox.Lamp) == null && Toolbox.Owned(s, Toolbox.Lamp) && s.money < had, "at the mechanic's counter it is", (had - s.money) + " $");
            }
            finally { HomeMenu.On = menuWas; HomeCalls.TaxiVisitOrd = visitWas; HomeCalls.TaxiPlaceId = placeWas; }
        }

        /// <summary>How far the belief can be trusted, by rolling whole jobs. Printed for the
        /// report; the pins: "you think that got it" is right more often than not at every
        /// skill, and it can be wrong both ways.</summary>
        static void TestBenchBelief()
        {
            Line("TestBenchBelief (oil leak, 600 jobs a skill, no going over, no slips):");
            foreach (float skill in new[] { 15f, 30f, 50f, 70f, 90f })
            {
                string world = BenchWorld(skill);
                Random.InitState(77);
                Workbench.D100 = () => Random.Range(1, 101); Workbench.U01 = () => Random.value; Workbench.Slip = () => 0.99f; Workbench.Hunch = () => Random.value;
                int sureRight = 0, sureWrong = 0, notRight = 0, notWrong = 0, stalled = 0, chance = 0;
                for (int n = 0; n < 600; n++)
                {
                    var s = BenchLoad(world, out var car);
                    var f = BenchPlant(car, "oil_leak", false);
                    Workbench.Roll r = null;
                    for (int i = 0; i < 8; i++)
                    {
                        r = Workbench.DoRepairStep(s, car, f);
                        if (r.outcome == Workbench.Outcome.Stalled || r.est.job.Assembled) break;
                    }
                    if (r.outcome == Workbench.Outcome.Stalled) { stalled++; continue; }
                    chance = r.est.need;
                    bool right = r.est.job.flaws == 0, sure = r.est.job.belief == 1;
                    if (sure) { if (right) sureRight++; else sureWrong++; } else { if (right) notRight++; else notWrong++; }
                }
                int all = sureRight + sureWrong + notRight + notWrong;
                if (all == 0) { Line("    skill " + skill + ": the job stalls"); continue; }
                Line("    skill " + skill + " (last step " + chance + "%): fixed " + 100 * (sureRight + notRight) / all + "%; THINK THAT GOT IT " + 100 * (sureRight + sureWrong) / all
                     + "% of jobs, true " + 100 * sureRight / Mathf.Max(1, sureRight + sureWrong) + "%; NOT SURE, really wrong " + 100 * notWrong / Mathf.Max(1, notRight + notWrong) + "%");
                Check(sureRight > sureWrong, "skill " + skill + ": the belief is right more often than not", sureRight + " / " + sureWrong);
                Check(sureWrong > 0 && notRight > 0, "skill " + skill + ": and can be wrong both ways", sureWrong + " / " + notRight);
            }
        }
    }
}
