using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// INSPECT-1220 (owner, 2026-12-20, slides 7-10): ONE inspection screen. The car
    /// stays on it from start to finish, the eight systems stand beside it (four a
    /// side), picking one lights it on the car and puts its parts under it, picking a
    /// part shows the odds before anything is spent, and the roll is shown as a roll.
    /// FINISH and the stands are always on the screen; nothing scrolls, nothing pages.
    /// The rules are <see cref="Workbench"/>'s. LAB row "inspectbench" OFF: the old
    /// two pages (BuildInspect / BuildInspectFocus).
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The part picked on the bench (a Sub key), or "".</summary>
        string benchSubKey = "";
        /// <summary>The fault picked to repair under that part, or "" (= LOOK).</summary>
        string benchFaultId = "";
        /// <summary>The last roll, shown until the player picks something else.</summary>
        Workbench.Roll benchRoll;
        /// <summary>Today's floor check, said when the first system was opened.</summary>
        string benchFloor;
        float benchRowH = 23f;
        string benchCarId;

        static readonly Dictionary<string, string> BenchShort = new Dictionary<string, string>
        {
            ["INTERIOR & ELECTRONICS"] = "INTERIOR & ELECTRICS",
            ["BATTERY & ALTERNATOR"] = "BATTERY & ALT.",
        };

        void BuildBench()
        {
            var car = InspectTarget;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            bool owned = !InspectingAVisit;
            if (benchCarId != car.id)
            {
                // Another car (or the first visit): nothing picked, nothing rolled.
                benchCarId = car.id;
                benchSubKey = ""; benchFaultId = ""; benchRoll = null; benchFloor = null;
            }
            // A job whose fault a shop has since fixed is not a job.
            if (car.benchJobs != null)
                car.benchJobs.RemoveAll(j => j == null || !car.faults.Exists(x => x != null && x.id == j.faultId));
            if (string.IsNullOrEmpty(benchFloor) && car.floorCheckedDay != S.day)
                benchFloor = Inspection.FloorCheck(S, car);

            float H = BodyH, W = ColW;
            bool small = MenuKit.DesignHeight < 700f;
            const float titleH = 30f, footH = 40f;
            float carBandH = small ? 128f : 200f;
            benchRowH = small ? 20f : 23f;
            float y = -6f;

            // ---- title row: the car, its layout, where it stands, the block's time ----
            var spec = CarCatalog.Get(car.specId);
            string layout = spec != null && !string.IsNullOrEmpty(spec.drv) ? spec.drv.ToUpperInvariant() : "FR";
            var acc = Toolbox.AccessFor(S, car);
            string toolsLine = "JACK" + (acc.lift ? ", LIFT" : "") + (acc.impact ? ", WRENCH" : "") +
                               (acc.scope ? ", SCOPE" : "") + (acc.lamp ? ", LAMP" : "");
            string left = Inspection.OpenToday(S, car) ? Workbench.Minutes(Mathf.Max(0, car.benchLeft)) + " LEFT IN THIS BLOCK"
                                                      : "STARTING COSTS A BLOCK (4 H)";
            float halfW = W * 0.5f;
            MenuKit.Label(body, "INSPECT - " + Clip(car.displayName, small ? 26 : 30) + "  " + layout, 20,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Accent, halfW, height: titleH, bold: true);
            MenuKit.Label(body, "TOOLS: " + toolsLine + "   " + left, MenuKit.Tiny,
                new Vector2(0.5f, 1f), new Vector2(ColR, y), TextAnchor.MiddleRight, MenuKit.Dim, halfW - 10f, height: titleH);
            y -= titleH + 4f;

            // ---- the car, with the eight systems beside it ----
            float sysW = Mathf.Clamp(W * 0.23f, 196f, 260f), gap = 5f;
            float sysH = (carBandH - 3f * gap) / 4f;
            float carW = Mathf.Min(W - 2f * (sysW + 12f), carBandH * 2.6f);
            var panel = MenuKit.Rect(body, "Chassis", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, y), new Vector2(carW, carBandH), new Color(0f, 0f, 0f, 0.55f));
            DrawChassis(panel, carW, carBandH, inspectComp, car);
            for (int i = 0; i < Inspection.Order.Length; i++)
            {
                var c = Inspection.Order[i];
                bool leftSide = i < 4;
                float cx = leftSide ? -carW * 0.5f - 12f - sysW * 0.5f : carW * 0.5f + 12f + sysW * 0.5f;
                float cy = y - (i % 4) * (sysH + gap);
                bool picked = c == inspectComp;
                bool known = HasKnownIn(car, c);
                bool done = Inspection.ComponentDone(S, car, c);
                Color bg = picked ? MenuKit.TabOnBg
                         : known ? new Color(0.34f, 0.13f, 0.12f, 1f)
                         : done ? new Color(0.14f, 0.24f, 0.16f, 1f) : MenuKit.BtnBg;
                string cap = (known ? "! " : done ? "* " : "") + Inspection.Name(c);
                var cc = c;
                MenuKit.Button(body, cap, new Vector2(0.5f, 1f), new Vector2(cx, cy), new Vector2(sysW, sysH),
                    () =>
                    {
                        inspectComp = cc;
                        benchSubKey = ""; benchFaultId = ""; benchRoll = null;
                        focusAfterRebuild = cap;
                        Rebuild();
                    }, 15, bg);
            }
            y -= carBandH + 10f;

            // ---- the band under the car: the parts (left), the odds or the roll (right) ----
            float footTop = -(H - footH - 6f);
            float bandTop = y, bandH = bandTop - footTop - 8f;
            float partsW = Mathf.Round(W * 0.52f), detX = ColL + partsW + 14f, detW = ColR - detX;
            var subs = Inspection.SubsOf(inspectComp);
            int rows = Mathf.CeilToInt(subs.Length / 2f);
            float pitch = Mathf.Min(44f, bandH / Mathf.Max(1, rows));
            float subW = (partsW - 8f) * 0.5f, subH = Mathf.Min(38f, pitch - 4f);
            for (int i = 0; i < subs.Length; i++)
            {
                var sub = subs[i];
                bool reach = Inspection.Reachable(sub, acc);
                bool checkedToday = Inspection.AlreadyChecked(car, inspectComp, sub);
                bool known = Workbench.KnownUnder(car, sub).Count > 0;
                bool picked = sub.key == benchSubKey;
                string lab = BenchShort.TryGetValue(sub.label, out var sh) ? sh : sub.label;
                string cap = (known ? "! " : checkedToday ? "* " : "") + lab;
                Color bg = picked ? MenuKit.TabOnBg
                         : known ? new Color(0.34f, 0.13f, 0.12f, 1f)
                         : checkedToday ? new Color(0.14f, 0.24f, 0.16f, 1f)
                         : !reach ? MenuKit.BtnBgDisabled : MenuKit.BtnBg;
                float x = ColL + (i % 2) * (subW + 8f);
                float sy = bandTop - (i / 2) * pitch;
                var cs = sub;
                MenuKit.Button(body, cap, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(x, subW), sy),
                    new Vector2(subW, subH),
                    () =>
                    {
                        benchSubKey = cs.key;
                        var kn = Workbench.KnownUnder(car, cs);
                        benchFaultId = owned && kn.Count > 0 && Inspection.AlreadyChecked(car, inspectComp, cs) ? kn[0].id : "";
                        benchRoll = null;
                        focusAfterRebuild = BenchGoCaption(car, cs);
                        Rebuild();
                    }, 14, bg);
            }

            BenchDetail(car, owned, acc, detX, detW, bandTop, bandH);

            // ---- the foot: the stands and FINISH, always there ----
            BenchFoot(car, footTop, footH);
        }

        /// <summary>The car page's DIY button with the bench on: it opens the bench on that
        /// fault (the odds are there). False = the old DIY button (bench off, or a fault no
        /// check can reach).</summary>
        bool BenchDiyButton(OwnedCar car, CarFault f, float x, float y, float w)
        {
            if (!Workbench.On || car == null || f == null) return false;
            var sub = Workbench.SubOf(f.id, out var comp);
            if (sub == null) return false;
            var job = Workbench.JobFor(car, f.id);
            bool booked = S.pendingParts.Exists(p => p.carId == car.id && p.faultId == f.id);
            bool usable = !booked && !CarWhere.Away(S, car) && !DamageHomes.DealerOnly(f.id);
            string cap = job != null ? "DIY " + job.done + "/" + job.steps + " ON BENCH" : "DIY ON THE BENCH";
            MenuKit.Button(body, cap, new Vector2(0.5f, 1f), new Vector2(x, y), new Vector2(w, 40f),
                usable ? (UnityEngine.Events.UnityAction)(() =>
                {
                    inspectCarId = car.id; benchCarId = car.id; InspectReturnScene = -1;
                    inspectComp = comp; benchSubKey = sub.key; benchFaultId = f.id; benchRoll = null;
                    tab = "inspect";
                    focusAfterRebuild = job != null ? "CONTINUE REPAIR" : "START REPAIR";
                    Rebuild();
                }) : null, 14, usable ? (Color?)null : MenuKit.BtnBgDisabled);
            return true;
        }

        bool HasKnownIn(OwnedCar car, Inspection.Comp c)
        {
            foreach (var sub in Inspection.SubsOf(c))
                if (Workbench.KnownUnder(car, sub).Count > 0) return true;
            return false;
        }

        Inspection.Sub BenchSub()
        {
            foreach (var sub in Inspection.SubsOf(inspectComp)) if (sub.key == benchSubKey) return sub;
            return null;
        }

        /// <summary>The caption of the button the cursor should land on after a part is picked.</summary>
        string BenchGoCaption(OwnedCar car, Inspection.Sub sub)
        {
            var kn = Workbench.KnownUnder(car, sub);
            if (!InspectingAVisit && kn.Count > 0 && Inspection.AlreadyChecked(car, inspectComp, sub))
                return Workbench.JobFor(car, kn[0].id) != null ? "CONTINUE REPAIR" : "START REPAIR";
            return "INSPECT";
        }

        /// <summary>One line of the right-hand panel.</summary>
        void BLine(string text, float x, float w, ref float y, Color? col = null, bool bold = false, float h = -1f)
        {
            if (h < 0f) h = benchRowH; else if (h > 25f) h = benchRowH + 4f;
            MenuKit.Label(body, text, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(x, y), TextAnchor.MiddleLeft,
                col ?? Color.white, w, height: h, bold: bold);
            y -= h;
        }

        void BenchDetail(OwnedCar car, bool owned, Toolbox.Access acc, float x, float w, float top, float h)
        {
            float y = top;
            float bottom = top - h;
            int maxChars = Mathf.FloorToInt(w / 12.2f);
            string Fit(string s) => Clip(s, maxChars);
            var sub = BenchSub();
            float k = Workbench.Skill(S, inspectComp);
            string skillWords = Inspection.Name(inspectComp) + " SKILL " + Mathf.FloorToInt(k) + " " + Workbench.SkillWord(k);
            float btnH = 36f, btnY = bottom + btnH;   // the action row sits on the band's floor
            float bw = (w - 10f) * 0.5f;

            // ---------------- a roll just made ----------------
            if (benchRoll != null)
            {
                var r = benchRoll;
                bool good = r.outcome == Workbench.Outcome.Found || r.outcome == Workbench.Outcome.Clean ||
                            r.outcome == Workbench.Outcome.Done || r.outcome == Workbench.Outcome.Progress;
                string what = r.est.repair ? "FIX: " + r.est.fault.label : (r.est.sub != null ? r.est.sub.label : "");
                BLine(Fit(what), x, w, ref y, MenuKit.Accent, true);
                if (r.outcome != Workbench.Outcome.Stalled)
                    BLine("NEEDED " + r.est.need + " OR LESS  -  ROLLED " + r.rolled, x, w, ref y, Color.white, true, 26f);
                BLine(Workbench.OutcomeWord(r) + (r.tookLonger ? " - TOOK LONGER" : ""), x, w, ref y,
                      good ? MenuKit.Good : MenuKit.Bad, true, 26f);
                MenuKit.Para(body, r.line, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(x, y), out float ph,
                    TextAnchor.UpperLeft, Color.white, w);
                y -= Mathf.Min(ph, 48f) + 2f;
                if (r.outcome != Workbench.Outcome.Stalled)
                {
                    BLine(Fit("Took " + Workbench.Minutes(r.minutes) + " (est. " + Workbench.Range(r.est) + ")"
                          + (r.blocksSpent > 0 ? ", " + r.blocksSpent + " block" + (r.blocksSpent > 1 ? "s" : "") : "")),
                          x, w, ref y, MenuKit.Dim);
                    BLine(Fit(Inspection.Name(r.est.comp) + " skill " + r.skillBefore.ToString("0.0") + " > " + r.skillAfter.ToString("0.0")),
                          x, w, ref y, MenuKit.Dim);
                }
                var job = r.est.repair ? Workbench.JobFor(car, r.est.fault.id) : null;
                if (job != null)
                {
                    // The next step's odds first: nothing is spent from here.
                    BenchButton("NEXT STEP >", x, btnY, bw, btnH, () =>
                    { benchRoll = null; benchFaultId = job.faultId; focusAfterRebuild = "CONTINUE REPAIR"; Rebuild(); },
                        new Color(0.16f, 0.30f, 0.34f, 1f));
                    BenchButton("STOP HERE", x + bw + 10f, btnY, bw, btnH, () =>
                    {
                        benchRoll = null; benchFaultId = job.faultId;
                        Toast("stopped - " + job.done + " of " + job.steps + " steps kept");
                        focusAfterRebuild = "CONTINUE REPAIR";
                        Rebuild();
                    });
                }
                else
                {
                    var kn = sub != null ? Workbench.KnownUnder(car, sub) : new List<CarFault>();
                    if (owned && r.outcome == Workbench.Outcome.Found && kn.Count > 0)
                        BenchButton("SEE THE REPAIR", x, btnY, bw, btnH, () =>
                        { benchRoll = null; benchFaultId = kn[0].id; focusAfterRebuild = "START REPAIR"; Rebuild(); },
                            new Color(0.16f, 0.30f, 0.34f, 1f));
                    BenchButton("OK", owned && r.outcome == Workbench.Outcome.Found && kn.Count > 0 ? x + bw + 10f : x, btnY, bw, btnH, () =>
                    { benchRoll = null; focusAfterRebuild = BenchSubCaption(car, sub); Rebuild(); });
                }
                return;
            }

            // ---------------- nothing picked: the system ----------------
            if (sub == null)
            {
                BLine(Fit(Inspection.Name(inspectComp)), x, w, ref y, MenuKit.Accent, true);
                BLine(Fit("Your skill: " + Mathf.FloorToInt(k) + " - " + Workbench.SkillWord(k)), x, w, ref y);
                int n = 0, all = 0;
                foreach (var s in Inspection.SubsOf(inspectComp)) { all++; if (Inspection.AlreadyChecked(car, inspectComp, s)) n++; }
                BLine("Checked today: " + n + " of " + all, x, w, ref y, MenuKit.Dim);
                if (!string.IsNullOrEmpty(benchFloor))
                {
                    MenuKit.Para(body, benchFloor, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(x, y), out float fh,
                        TextAnchor.UpperLeft, MenuKit.Dim, w);
                    y -= Mathf.Min(fh, 48f) + 2f;
                }
                var known = new List<string>();
                foreach (var s in Inspection.SubsOf(inspectComp))
                    foreach (var f in Workbench.KnownUnder(car, s)) known.Add(f.label);
                if (known.Count > 0) BLine(Fit("Known here: " + string.Join(", ", known.ToArray())), x, w, ref y, MenuKit.Bad);
                if (inspectFound.Count > 0) BLine(Fit("Found today: " + string.Join(", ", inspectFound.ToArray())), x, w, ref y, MenuKit.Bad);
                BLine("Pick a part to see the odds.", x, w, ref y, MenuKit.Dim);
                if (inspectComp == Inspection.Comp.Wheels && owned)
                {
                    bool can = WheelSets.CanFit(S, car);
                    if (can && !car.noWheels)
                        BenchButton(inspectWheelsOff ? "WHEELS BACK ON" : "TAKE WHEELS OFF", x, btnY, bw, btnH,
                            () => { inspectWheelsOff = !inspectWheelsOff; Rebuild(); });
                    BenchButton("STORED WHEELS (" + S.wheelRack.Count + ")", x + bw + 10f, btnY, bw, btnH,
                        () => { wheelTargetId = car.id; wheelsFromInspect = true; tab = "wheels"; Rebuild(); });
                }
                return;
            }

            // ---------------- a part picked: LOOK or FIX, priced before anything is spent ----------------
            var knownHere = owned ? Workbench.KnownUnder(car, sub) : new List<CarFault>();
            CarFault fix = null;
            foreach (var f in knownHere) if (f.id == benchFaultId) fix = f;
            float tabW = 72f;
            string title = fix != null ? fix.label : sub.label;
            int titleChars = Mathf.FloorToInt((w - (knownHere.Count > 0 ? (tabW + 6f) * Mathf.Min(3, knownHere.Count + 1) : 0f)) / 12.5f);
            MenuKit.Label(body, Clip(title, titleChars), MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(x, y),
                TextAnchor.MiddleLeft, MenuKit.Accent, w, height: 28f, bold: true);
            if (knownHere.Count > 0)
            {
                // The tabs: LOOK, then a FIX per known fault (two at most fit).
                float tx = x + w;
                for (int i = Mathf.Min(2, knownHere.Count) - 1; i >= 0; i--)
                {
                    var f = knownHere[i];
                    string cap = knownHere.Count > 1 ? "FIX " + (i + 1) : "FIX";
                    tx -= tabW;
                    BenchButton(cap, tx, y, tabW, 28f, () => { benchFaultId = f.id; benchRoll = null; focusAfterRebuild = cap; Rebuild(); },
                        f == fix ? MenuKit.TabOnBg : (Color?)null);
                    tx -= 6f;
                }
                tx -= tabW;
                BenchButton("LOOK", tx, y, tabW, 28f, () => { benchFaultId = ""; benchRoll = null; focusAfterRebuild = "LOOK"; Rebuild(); },
                    fix == null ? MenuKit.TabOnBg : (Color?)null);
            }
            y -= benchRowH + 4f;

            if (fix == null)
            {
                var e = Workbench.ForCheck(S, car, inspectComp, sub);
                BLine(Fit(skillWords), x, w, ref y);
                // What it needs - or, when it cannot be done now, why not.
                if (e.stall != null) BLine(Fit(e.stall), x, w, ref y, MenuKit.Bad);
                else BLine(Fit(NeedsLine(sub, acc)), x, w, ref y, MenuKit.Dim);
                BLine("CHANCE TO FIND: " + e.need + "%", x, w, ref y, MenuKit.Accent, true, 26f);
                BLine(Fit("(" + Workbench.FactorLine(e) + ")"), x, w, ref y, MenuKit.Dim);
                BLine(Fit("Time " + Workbench.Range(e) + ", " + e.longPct + "% runs long"), x, w, ref y);
                BLine(Fit(e.fumble > 0 ? "Mishap " + e.fumble + "% (" + (101 - e.fumble) + "+): " + e.mishapWhat
                                       : "Only looking: nothing here can break."), x, w, ref y,
                      e.fumble > 0 ? MenuKit.Bad : MenuKit.Dim);
                bool can = e.stall == null;
                BenchButton("INSPECT", x, btnY, bw, btnH, can ? (System.Action)(() =>
                    {
                        var r = Workbench.DoCheck(S, car, inspectComp, sub);
                        foreach (var f in r.revealed) if (!inspectFound.Contains(f)) inspectFound.Add(f);
                        benchRoll = r;
                        LifeSimManager.Save();
                        focusAfterRebuild = r.outcome == Workbench.Outcome.Found && owned ? "SEE THE REPAIR" : "OK";
                        Rebuild();
                    }) : () => Toast(e.stall), can ? new Color(0.16f, 0.30f, 0.34f, 1f) : MenuKit.BtnBgDisabled);
                BenchButton("BACK", x + bw + 10f, btnY, bw, btnH, () =>
                { benchSubKey = ""; benchRoll = null; focusAfterRebuild = BenchSystemCaption(car); Rebuild(); });
                return;
            }

            // A repair: the next step's odds.
            var est = Workbench.ForRepair(S, car, fix);
            var j = est.job;
            BLine(Fit(Inspection.Name(inspectComp) + " " + Mathf.FloorToInt(k) + " " + Workbench.SkillWord(k) + ", step " + est.stepNo + "/" + est.steps + " needs " + est.stepNeed), x, w, ref y);
            bool inHand = j != null && j.partInHand;
            BLine(Fit("Part " + MenuKit.Money(est.partCost) + (inHand ? ": on the bench" : ": bought at the start") +
                      (est.sub != null && est.sub.underside ? ", car " + (acc.raise == Toolbox.Raise.Ground ? "down" : "up") : "")),
                  x, w, ref y, MenuKit.Dim);
            BLine("CHANCE THIS STEP: " + est.need + "%", x, w, ref y, MenuKit.Accent, true, 26f);
            BLine(Fit("(" + Workbench.FactorLine(est) + ")"), x, w, ref y, MenuKit.Dim);
            BLine(Fit("Time " + Workbench.Range(est) + " a step, " + est.longPct + "% long"), x, w, ref y);
            // Stalled now: why, and nothing else matters until that changes. Otherwise what can go wrong.
            if (est.stall != null) BLine(Fit("STALLED: " + est.stall), x, w, ref y, MenuKit.Bad);
            else
            {
                if (est.stallsAtStep > 0 && est.stallsAtStep != est.stepNo)
                    BLine(Fit("Stalls at step " + est.stallsAtStep + ": skill too low"), x, w, ref y, MenuKit.Bad);
                BLine(Fit("Mishap " + est.fumble + "%: " + est.mishapWhat), x, w, ref y, MenuKit.Bad);
            }
            bool go = est.stall == null;
            string goCap = j != null ? "CONTINUE REPAIR" : "START REPAIR";
            BenchButton(goCap, x, btnY, bw, btnH, go ? (System.Action)(() => BenchRepair(car))
                                                    : () => Toast(est.stall), go ? new Color(0.16f, 0.30f, 0.34f, 1f) : MenuKit.BtnBgDisabled);
            if (j != null)
                BenchButton("DROP THE JOB", x + bw + 10f, btnY, bw, btnH, () =>
                {
                    Workbench.Abandon(car, fix.id);
                    LifeSimManager.Save();
                    Toast("dropped - put back together as it was");
                    Rebuild();
                });
            else
                BenchButton("BACK", x + bw + 10f, btnY, bw, btnH, () =>
                { benchFaultId = ""; benchRoll = null; focusAfterRebuild = "LOOK"; Rebuild(); });
        }

        void BenchRepair(OwnedCar car)
        {
            CarFault f = car.faults.Find(x => x != null && x.id == benchFaultId);
            if (f == null && benchRoll != null && benchRoll.est.fault != null)
                f = car.faults.Find(x => x != null && x.id == benchRoll.est.fault.id);
            if (f == null) { benchRoll = null; Rebuild(); return; }
            benchFaultId = f.id;
            var r = Workbench.DoRepairStep(S, car, f);
            benchRoll = r;
            LifeSimManager.Save();
            focusAfterRebuild = Workbench.JobFor(car, f.id) != null ? "NEXT STEP >" : "OK";
            Rebuild();
        }

        string BenchSubCaption(OwnedCar car, Inspection.Sub sub)
        {
            if (sub == null) return null;
            bool known = Workbench.KnownUnder(car, sub).Count > 0;
            string lab = BenchShort.TryGetValue(sub.label, out var sh) ? sh : sub.label;
            return (known ? "! " : Inspection.AlreadyChecked(car, inspectComp, sub) ? "* " : "") + lab;
        }

        string BenchSystemCaption(OwnedCar car)
        {
            bool known = HasKnownIn(car, inspectComp);
            return (known ? "! " : Inspection.ComponentDone(S, car, inspectComp) ? "* " : "") + Inspection.Name(inspectComp);
        }

        static string NeedsLine(Inspection.Sub sub, Toolbox.Access acc)
        {
            var l = new List<string>();
            if (sub.liftOnly) l.Add("the lift (" + (acc.raise == Toolbox.Raise.Lift ? "yes" : "no") + ")");
            else if (sub.underside) l.Add("car up (" + (acc.raise != Toolbox.Raise.Ground ? "yes" : "no") + ")");
            if (sub.scope) l.Add("borescope (" + (acc.scope ? "yes" : "no") + ")");
            if (sub.wheelOff) l.Add("wheels off (" + (Inspection.WheelsComeOff(acc) ? "yes" : "no") + ")");
            l.Add("lamp (" + (acc.lamp ? "yes" : "no") + ")");
            return "Needs: " + string.Join(", ", l.ToArray());
        }

        void BenchButton(string cap, float leftX, float y, float w, float h, System.Action act, Color? bg = null)
        {
            MenuKit.Button(body, cap, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(leftX, w), y),
                new Vector2(w, h), () => act(), 15, bg);
        }

        /// <summary>The stands on the left, FINISH on the right, where the car
        /// stands between them: on every state of the screen.</summary>
        void BenchFoot(OwnedCar car, float y, float h)
        {
            float bw = Mathf.Min(270f, ColW * 0.28f);
            var now = Toolbox.RaiseOf(S, car);
            bool up = now != Toolbox.Raise.Ground;
            var best = Toolbox.BestRaise(S);
            Viewing visit = null;
            foreach (var vv in S.viewings)
                if (vv.car != null && vv.car.id == car.id) { visit = vv; break; }
            bool paper = visit != null && visit.source != "lot";
            string state = paper && !up && visit.standsRefused ? "SELLER SAYS IT STAYS ON ITS WHEELS" : "THE CAR IS " + Toolbox.RaiseName(now);
            if (!(paper && !up && visit.standsRefused))
            {
                bool mustAsk = paper && !up && !visit.standsAsked;
                string cap = up && car.noWheels ? "FIT WHEELS FIRST" : up ? "SET IT DOWN"
                           : mustAsk ? "ASK FOR STANDS" : best == Toolbox.Raise.Lift ? "PUT IT ON THE LIFT" : "PUT IT ON STANDS";
                BenchButton(cap, ColL, y, bw, h, () =>
                {
                    if (up && car.noWheels) { Toast("no wheels on it - fit a set from STORED WHEELS"); return; }
                    if (!up && paper && !Viewings.AskStands(S, visit))
                    {
                        LifeSimManager.Save(); Rebuild();
                        Toast("\"it stays on its wheels.\" - that refusal is leverage now");
                        return;
                    }
                    var to = Toolbox.ToggleRaise(S, car);
                    focusAfterRebuild = to != Toolbox.Raise.Ground ? "SET IT DOWN"
                        : best == Toolbox.Raise.Lift ? "PUT IT ON THE LIFT" : "PUT IT ON STANDS";
                    LifeSimManager.Save();
                    Rebuild();
                }, up ? (Color?)null : new Color(0.16f, 0.30f, 0.34f, 1f));
            }
            // Your own car: the parts shop is a door from the bench too, and BACK comes back to it.
            float pw = visit == null && S.FindCar(car.id) != null ? Mathf.Min(200f, ColW * 0.2f) : 0f;
            if (pw > 0f) BenchButton("PARTS + TUNING", ColR - bw - 10f - pw, y, pw, h, () => OpenParts(car, "inspect"), new Color(0.42f, 0.34f, 0.10f, 1f));
            EvLine(state, 20, ColL + bw + 12f, y, ColW - 2f * bw - 24f - (pw > 0f ? pw + 10f : 0f), h, up ? MenuKit.Good : MenuKit.Dim,
                TextAnchor.MiddleCenter, true, null, 1f);
            BenchButton("FINISH INSPECTION", ColR - bw, y, bw, h, () => BenchFinish(), new Color(0.16f, 0.30f, 0.34f, 1f));
        }

        void BenchFinish()
        {
            string msg = inspectFound.Count == 0 ? "inspection done - nothing new found"
                                                 : "INSPECTION: " + string.Join(", ", inspectFound.ToArray());
            inspectFound.Clear();
            inspectLine = null;
            benchSubKey = ""; benchFaultId = ""; benchRoll = null; benchFloor = null;
            if (InspectingAVisit) tab = "viewing";
            else { garageCarId = inspectCarId; tab = "carmenu"; }
            LifeSimManager.Save();
            if (InspectReturnScene >= 0 && InspectReturnScene < SceneManager.sceneCountInBuildSettings)
            {
                int back = InspectReturnScene;
                InspectReturnScene = -1;
                if (back == TrackCatalog.NeighborhoodSceneIndex || back == TrackCatalog.GarageSceneIndex)
                    PSXRacing.OnFoot.HomeWalk.Enter();
                else
                    SceneGate.Load(back);
                return;
            }
            InspectReturnScene = -1;
            Rebuild();
            Toast(msg);
        }
    }
}
