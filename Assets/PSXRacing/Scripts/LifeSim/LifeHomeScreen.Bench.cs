using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// INSPECT-1220 (owner, 2026-12-20, slides 7-10): ONE inspection screen. The car
    /// stays on it from start to finish, the eight systems stand beside it (four a
    /// side), picking one lights it on the car and puts its parts under it, picking a
    /// part shows the odds before anything is spent.
    /// HIDDEN-1222 (owner, 2026-12-22, slides 3-5): what comes back from a look or a
    /// session is how long it took, what he makes of it, and the choice to go on or to
    /// stop - never whether a check passed (the rule is in Workbench's own summary). A
    /// part looked at is MARKED, in a colour that promises nothing (it was green): an eye,
    /// and how many times, at the right of its name; a system says how many of its parts.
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

        /// <summary>Looked at / how much of it: the slate blue of a pencil mark.</summary>
        static readonly Color BenchSeen = new Color(0.15f, 0.19f, 0.27f, 1f), BenchMark = new Color(0.60f, 0.70f, 0.86f, 1f);
        static readonly Color BenchGo = new Color(0.16f, 0.30f, 0.34f, 1f), BenchOff = new Color(0.30f, 0.30f, 0.30f, 1f);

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
            if (!WheelSets.CanTakeOff(S, car)) inspectWheelsOff = false;   // (set down again, or gone to the shop: they are on it)
            if (benchCarId != car.id)
            {
                // Another car (or the first visit): nothing picked, nothing rolled.
                benchCarId = car.id;
                benchSubKey = ""; benchFaultId = ""; benchRoll = null; benchFloor = null;
                inspectWheelsOff = false;
            }
            // A job whose fault a shop has since fixed is not a job.
            if (car.benchJobs != null)
                car.benchJobs.RemoveAll(j => j == null || Workbench.KnownRow(car, j.faultId) == null);
            if (string.IsNullOrEmpty(benchFloor) && car.floorCheckedDay != S.day)
                benchFloor = Inspection.FloorCheck(S, car);

            if (BuildPicturePage(car)) return;   // pc149: the picture alone (LifeHomeScreen.BenchPicture.cs)

            float H = BodyH, W = ColW;
            bool small = MenuKit.DesignHeight < 700f;
            const float footH = 40f;
            float titleH = small ? 22f : 30f, carBandH = small ? 124f : 200f;
            benchRowH = small ? 20f : 23f;
            float y = small ? -4f : -6f;

            // ---- title row: the car, its layout, where it stands, the block's time ----
            var spec = CarCatalog.Get(car);
            string layout = spec != null && !string.IsNullOrEmpty(spec.drv) ? spec.drv.ToUpperInvariant() : "FR";
            var acc = Toolbox.AccessFor(S, car);
            string toolsLine = ToolsInHand(acc, ", ") + "  ·  MECHANIC SKILL " + Mathf.FloorToInt(S.mechSkill);
            string left = Inspection.OpenToday(S, car) ? Workbench.Minutes(Mathf.Max(0, car.benchLeft)) + " LEFT IN THIS BLOCK"
                                                      : "STARTING COSTS A BLOCK (4 H)";
            // The page's name goes on the strip, so the car's name has the line: whole, in as large a letter as it takes.
            bool named = StripName("INSPECT");
            float rightW = Mathf.Min(W * 0.5f, Mathf.Ceil(EvTextW(left, 20, false)) + 6f);
            EvLine(left, 20, ColR - rightW, y, rightW, titleH, EvSilver, TextAnchor.MiddleRight, false, null, 1f);
            EvLine((named ? "" : "INSPECT - ") + car.displayName, 24, ColL, y, W - rightW - 20f, titleH, MenuKit.Accent, TextAnchor.MiddleLeft, true, null, 1f);
            y -= titleH;
            // Under it what the car is, for reading the picture (where the engine sits, which side the wheel is on), and what he has to look with.
            string engine = "";
            if (spec != null)
            {
                string boost = Dyno.EngineWord(spec, car.turbo, car.supercharged);
                engine = "  ·  " + (string.IsNullOrEmpty(spec.eType) ? "" : spec.eType.ToUpperInvariant() + " ") + boost.Substring(0, Mathf.Max(0, boost.IndexOf(',')));
            }
            float toolsW = Mathf.Min(W * 0.62f, Mathf.Ceil(EvTextW(toolsLine, 20, false)) + 6f);
            EvLine(toolsLine, 20, ColR - toolsW, y, toolsW, 22f, MenuKit.Dim, TextAnchor.MiddleRight, false, null, 1f);
            EvLine(layout + "  ·  " + DebugCarOps.SideLabel(S, car).ToUpperInvariant() + engine, 20, ColL, y, W - toolsW - 20f, 22f, Color.white, TextAnchor.MiddleLeft, false, null, 1f);
            y -= small ? 24f : 28f;

            // ---- the car, with the eight systems beside it ----
            float sysW = Mathf.Clamp(W * 0.23f, 196f, 260f), gap = 5f;
            float sysH = (carBandH - 3f * gap) / 4f;
            float carW = Mathf.Min(W - 2f * (Mathf.Min(sysW, 230f) + 12f), PictureW(carBandH));
            sysW = (W - carW) * 0.5f - 12f;   // (out to the page's two edges, where the rows below begin and end)
            var panel = MenuKit.Rect(body, "Chassis", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, y), new Vector2(carW, carBandH), new Color(0f, 0f, 0f, 0.55f));
            DrawBenchPicture(panel, carW, carBandH, car);   // pc149: LifeHomeScreen.BenchPicture.cs
            for (int i = 0; i < Inspection.Order.Length; i++)
            {
                var c = Inspection.Order[i];
                bool leftSide = i < 4;
                float cx = leftSide ? -carW * 0.5f - 12f - sysW * 0.5f : carW * 0.5f + 12f + sysW * 0.5f;
                float cy = y - (i % 4) * (sysH + gap);
                bool picked = c == inspectComp;
                bool known = HasKnownIn(car, c);
                int seen = BenchLooked(car, c, out int of);
                Color bg = picked ? MenuKit.TabOnBg
                         : known ? new Color(0.34f, 0.13f, 0.12f, 1f)
                         : seen >= of ? BenchSeen : MenuKit.BtnBg;
                string cap = (known ? "! " : "") + Inspection.Name(c);
                var cc = c;
                var sysBtn = MenuKit.Button(body, cap, new Vector2(0.5f, 1f), new Vector2(cx, cy), new Vector2(sysW, sysH),
                    () =>
                    {
                        inspectComp = cc;
                        benchSubKey = ""; benchFaultId = ""; benchRoll = null;
                        focusAfterRebuild = cap;
                        Rebuild();
                    }, 15, bg);
                BenchName(sysBtn, cap, sysW, sysH, seen > 0 ? seen + "/" + of : null);
            }
            y -= carBandH + 8f;

            // ---- the band under the car: the parts (left), the odds or the roll (right) ----
            float footTop = -(H - footH - 6f);
            float bandTop = y, bandH = bandTop - footTop - (small ? 4f : 8f);
            float partsW = Mathf.Round(W * 0.52f), detX = ColL + partsW + 14f, detW = ColR - detX;
            var subs = Inspection.SubsOf(inspectComp);
            int rows = Mathf.CeilToInt(subs.Length / 2f);
            float pitch = Mathf.Min(44f, bandH / Mathf.Max(1, rows));
            float subW = (partsW - 8f) * 0.5f, subH = Mathf.Min(38f, pitch - 4f);
            for (int i = 0; i < subs.Length; i++)
            {
                var sub = subs[i];
                bool reach = Inspection.Reachable(sub, acc);
                int looks = Workbench.Looks(S, car, inspectComp, sub);
                bool known = Workbench.KnownUnder(car, sub).Count > 0;
                bool picked = sub.key == benchSubKey;
                string lab = BenchShort.TryGetValue(sub.label, out var sh) ? sh : sub.label;
                string cap = (known ? "! " : "") + lab;
                Color bg = picked ? MenuKit.TabOnBg
                         : known ? new Color(0.34f, 0.13f, 0.12f, 1f)
                         : looks > 0 ? BenchSeen
                         : !reach ? MenuKit.BtnBgDisabled : MenuKit.BtnBg;
                float x = ColL + (i % 2) * (subW + 8f);
                float sy = bandTop - (i / 2) * pitch;
                var cs = sub;
                var partBtn = MenuKit.Button(body, cap, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(x, subW), sy),
                    new Vector2(subW, subH),
                    () =>
                    {
                        benchSubKey = cs.key;
                        var kn = Workbench.KnownUnder(car, cs);
                        benchFaultId = owned && kn.Count > 0 && (Workbench.Looks(S, car, inspectComp, cs) > 0 || Workbench.JobFor(car, kn[0].id) != null) ? kn[0].id : "";
                        benchRoll = null;
                        focusAfterRebuild = BenchGoCaption(car, cs);
                        Rebuild();
                    }, 14, bg);
                BenchName(partBtn, cap, subW, subH, looks > 0 ? (looks > 1 ? "x" + looks : "") : null, reach || looks > 0 || known || picked);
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
                    focusAfterRebuild = job != null ? "KEEP WORKING" : "START REPAIR";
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
            bool job = kn.Count > 0 && Workbench.JobFor(car, kn[0].id) != null;
            if (!InspectingAVisit && kn.Count > 0 && (job || Workbench.Looks(S, car, inspectComp, sub) > 0))
                return job ? "KEEP WORKING" : "START REPAIR";
            return BenchLookCaption(car, sub);
        }

        string BenchLookCaption(OwnedCar car, Inspection.Sub sub) =>
            Workbench.Looks(S, car, inspectComp, sub) > 0 ? "LOOK AGAIN" : "INSPECT";

        /// <summary>How many of a system's parts were looked at today.</summary>
        int BenchLooked(OwnedCar car, Inspection.Comp c, out int of)
        {
            int n = 0; of = 0;
            foreach (var s in Inspection.SubsOf(c)) { of++; if (Workbench.Looks(S, car, c, s) > 0) n++; }
            return n;
        }

        /// <summary>A system's or a part's name at the left of its button, and at the right the mark of
        /// having been looked at (an eye and <paramref name="seen"/>; null = not looked at). One
        /// column of names and one of marks, so what is left to look at is seen at a glance.</summary>
        void BenchName(Button b, string cap, float w, float h, string seen, bool reach = true)
        {
            var own = b.GetComponentInChildren<Text>();
            if (own != null) own.gameObject.SetActive(false);
            const float Pad = 12f, Eye = 26f;
            float l = -w * 0.5f, room = w - 2f * Pad;
            if (seen != null)
            {
                float tw = seen.Length > 0 ? Mathf.Ceil(EvTextW(seen, 20, true)) + 6f : 0f;
                float x = l + w - Pad - tw - Eye;
                CdGlyph(b.transform, "eye", x, -(h - Eye) * 0.5f, Eye, BenchMark);
                if (tw > 0f) EvLine(seen, 20, x + Eye, 0f, tw, h, BenchMark, TextAnchor.MiddleRight, true, b.transform, 1f);
                room -= tw + Eye + 6f;
            }
            EvLine(cap, 20, l + Pad, 0f, room, h, reach ? Color.white : EvSilver, TextAnchor.MiddleLeft, true, b.transform, 1f);
        }

        /// <summary>A row of marks, <paramref name="lit"/> of <paramref name="n"/> lit: the
        /// steps of a job, how sure he is.</summary>
        static void BenchMarks(Transform on, Vector2 at, float w, float h, int n, int lit, Color? col = null, Vector2? anchor = null)
        {
            if (n <= 0) return;
            const float gap = 4f;
            float each = (w - (n - 1) * gap) / n;
            var a = anchor ?? Vector2.zero;
            for (int i = 0; i < n; i++)
            {
                var m = MenuKit.Rect(on, "Mark", a, new Vector2(0f, a.y), at + new Vector2(i * (each + gap), 0f),
                                     new Vector2(each, h), i < lit ? col ?? BenchMark : BenchOff);
                m.GetComponent<Image>().raycastTarget = false;
            }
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

            // ---------------- a look or a session just made: how long, what he makes of it, the choice ----------------
            if (benchRoll != null) { BenchResult(car, owned, sub, x, w, y, btnY, btnH); return; }

            // ---------------- nothing picked: the system ----------------
            if (sub == null)
            {
                bool wheels = inspectComp == Inspection.Comp.Wheels, can = wheels && WheelSets.CanTakeOff(S, car);
                // Two rows of buttons as soon as the wheels are off: the set goes on the rack from here, and comes back from here.
                var spec = CarCatalog.Get(car);
                string own = WheelSets.Current(car, spec);
                bool toRack = can && owned && !GapAtTrack && !car.noWheels && inspectWheelsOff;
                bool back = can && owned && car.noWheels && S.wheelRack.Contains(own);
                float upY = btnY + btnH + 6f, textEnd = !wheels ? bottom : (toRack || back ? upY : btnY) + 4f;
                void Row(string s, Color? col = null, bool bold = false) { if (y - benchRowH >= textEnd) BLine(Fit(s), x, w, ref y, col, bold); }
                void Line(string s, Color col) { if (y - benchRowH < textEnd) return; EvLine(s, 20, x, y, w, benchRowH, col, TextAnchor.MiddleLeft, false, null, 1f); y -= benchRowH; }

                Row(Inspection.Name(inspectComp), MenuKit.Accent, true);
                if (wheels && owned)
                {
                    if (car.noWheels) Row("NO WHEELS ON IT  ·  " + Toolbox.RaiseName(Toolbox.RaiseOf(S, car)), MenuKit.Bad, true);
                    else Row((inspectWheelsOff ? "Off it: " : "On it: ") + WheelSets.Label(own));
                }
                if (wheels && !can) Row(WheelsWhyNot(car, acc), MenuKit.Accent);
                int n = BenchLooked(car, inspectComp, out int all);
                Line("Your skill: " + Mathf.FloorToInt(k) + " - " + Workbench.SkillWord(k) + "  ·  Looked at today: " + n + " of " + all, Color.white);
                // What cannot be seen from here, and what it would take. (A car with its wheels off has said it above.)
                if (!wheels) foreach (var s in BenchHidden(acc)) Line(s, MenuKit.Accent);
                var known = new List<string>();
                foreach (var s in Inspection.SubsOf(inspectComp))
                    foreach (var f in Workbench.KnownUnder(car, s)) known.Add(f.label);
                float later = (known.Count > 0 ? benchRowH : 0f) + (inspectFound.Count > 0 ? benchRowH : 0f);
                if (!string.IsNullOrEmpty(benchFloor) && (!wheels || y - later - 50f >= textEnd))
                {
                    MenuKit.Para(body, benchFloor, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(x, y), out float fh,
                        TextAnchor.UpperLeft, MenuKit.Dim, w);
                    y -= Mathf.Min(fh, 48f) + 2f;
                }
                if (known.Count > 0) Row(ClipList("Known here: ", known, maxChars), MenuKit.Bad);
                // Everything this inspection has turned up: a line each where they all fit, else side by side, else one line that says how many more.
                int all2 = inspectFound.Count, room = Mathf.FloorToInt((y - textEnd) / benchRowH) - 1, cols = all2 <= room ? 1 : 2, lines = (all2 + cols - 1) / cols;
                float half = (w - 14f) * 0.5f;
                if (cols == 2) foreach (var f in inspectFound) if (EvTextW("! " + f, 20, false) * 0.72f > half) lines = 99;
                if (all2 > 1 && lines <= room)
                {
                    BLine("FOUND SO FAR", x, w, ref y, MenuKit.Bad, true);
                    for (int i = 0; i < all2; i++)
                        EvLine("! " + inspectFound[i], 20, x + i % cols * (half + 14f), y - i / cols * benchRowH, cols == 1 ? w : half, benchRowH, MenuKit.Bad, TextAnchor.MiddleLeft, false, null, 1f);
                    y -= lines * benchRowH;
                }
                else if (all2 > 0) Row(ClipList("Found so far: ", inspectFound, maxChars), MenuKit.Bad);
                Row("Pick a part to see the odds.", MenuKit.Dim);
                if (wheels) BenchWheels(car, spec, owned, can, toRack, back, acc, x, w, btnY, upY, btnH);
                return;
            }

            // ---------------- a part picked: LOOK or FIX, priced before anything is spent ----------------
            // One of each id: a lamp out on each side is one job (the repair clears both).
            var knownHere = new List<CarFault>();
            if (owned) foreach (var f in Workbench.KnownUnder(car, sub)) if (!knownHere.Exists(q => q.id == f.id)) knownHere.Add(f);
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
                bool can = e.stall == null, reach = Inspection.Reachable(sub, acc);
                BLine(Fit(skillWords), x, w, ref y);
                // Slide 5 (12-31): the chance on its wheels, on stands and on a lift, in one line; and where they do not all fit
                // (a phone), what is said by the button's color or can be missed goes first.
                string three = Workbench.RaiseLine(S, car, inspectComp, sub), why = Workbench.FactorLine(e);
                int free = Mathf.FloorToInt((y - 5f - (btnY + 4f)) / benchRowH) - (e.stall != null ? 2 : 1);
                // (why the chance is what it is stands beside it, where the line has room: a row more for what comes after)
                string chance = reach ? "CHANCE TO FIND: " + e.need + "%" : "NO CHANCE AS IT STANDS";
                float chanceW = EvTextW(chance, 20, true) + 14f;
                bool beside = reach && why.Length > 0 && chanceW + EvTextW("(" + why + ")", 20, false) <= w;
                bool showTime = reach && free-- > 0, showThree = three != null && free-- > 0, showMishap = reach && e.fumble > 0 && free-- > 0,
                     showWhy = reach && why.Length > 0 && !beside && free-- > 0, showHelps = can && free-- > 0, showSafe = reach && e.fumble <= 0 && free-- > 0;
                // What helps - or, when it cannot be done now, why not.
                if (e.stall != null) { EvLine(e.stall, 20, x, y, w, benchRowH, MenuKit.Bad, TextAnchor.MiddleLeft, false, null, 1f); y -= benchRowH; }   // (whole, smaller where it is narrow)
                else if (showHelps) BLine(Fit(HelpsLine(sub, acc)), x, w, ref y, MenuKit.Dim);
                float whyY = y;
                BLine(chance, x, w, ref y, MenuKit.Accent, true, 26f);
                if (beside) EvLine("(" + why + ")", 20, x + chanceW, whyY, w - chanceW, benchRowH + 4f, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, 1f);
                if (showWhy) BLine(Fit("(" + why + ")"), x, w, ref y, MenuKit.Dim);
                if (showThree) { EvLine(three, 20, x, y, w, benchRowH, Color.white, TextAnchor.MiddleLeft, false, null, 1f); y -= benchRowH; }
                if (showTime) BLine(Fit("Time " + Workbench.Range(e) + ", " + e.longPct + "% runs long"), x, w, ref y);
                if (showMishap || showSafe) BLine(e.fumble > 0 ? Fit("Mishap " + e.fumble + "%: " + e.mishapWhat)
                                       : "Only looking: nothing here can break.", x, w, ref y,
                      e.fumble > 0 ? MenuKit.Bad : MenuKit.Dim);
                BenchButton(BenchLookCaption(car, sub), x, btnY, bw, btnH, can ? (System.Action)(() => BenchLook(car, owned, sub))
                    : () => Toast(e.stall), can || e.stall == Inspection.NoLook ? BenchGo : MenuKit.BtnBgDisabled);   // (he may try it: the answer is Inspection.NoLook)
                BenchButton("BACK", x + bw + 10f, btnY, bw, btnH, () =>
                { benchSubKey = ""; benchRoll = null; focusAfterRebuild = BenchSystemCaption(car); Rebuild(); });
                return;
            }

            // A repair: the next step's odds.
            var est = Workbench.ForRepair(S, car, fix);
            var j = est.job;
            // All back together, neither gone over nor called done: what he thinks of it.
            if (j != null && j.Assembled)
            {
                BLine(Workbench.BeliefWord(j), x, w, ref y, Color.white, true, 26f);
                BLine(Fit(Workbench.BeliefLine(j)), x, w, ref y);
                BenchSteps(j, x, w, ref y);
                if (j.minutes > 0) BLine("Time in it so far: " + Workbench.Minutes(j.minutes), x, w, ref y, MenuKit.Dim);
                BenchJobChoice(car, fix, x, w, y, btnY, btnH);
                return;
            }
            BLine(Fit(Inspection.Name(inspectComp) + " " + Mathf.FloorToInt(k) + " " + Workbench.SkillWord(k) + ", step " + est.stepNo + "/" + est.steps + " needs " + est.stepNeed), x, w, ref y);
            bool inHand = j != null && j.partInHand;
            BLine(Fit((est.trunk != null ? "Part: out of the trunk" : "Part " + MenuKit.Money(est.partCost) + (inHand ? ": on the bench" : GapAtTrack ? ": not sold here" : ": bought at the start")) +
                      (est.sub != null && est.sub.underside && !est.sub.fromGround ? ", car " + (acc.raise == Toolbox.Raise.Ground ? "down" : "up") : "")),
                  x, w, ref y, MenuKit.Dim);
            BLine("CHANCE THIS STEP: " + est.need + "%", x, w, ref y, MenuKit.Accent, true, 26f);
            string whyStep = Workbench.FactorLine(est);
            if (whyStep.Length > 0) BLine(Fit("(" + whyStep + ")"), x, w, ref y, MenuKit.Dim);
            BLine(Fit("Time " + Workbench.Range(est) + " a step, " + est.longPct + "% long"), x, w, ref y);
            // Stalled now: why, and nothing else matters until that changes. Otherwise what can go wrong.
            if (est.stall != null) { EvLine("STALLED: " + est.stall, 20, x, y, w, benchRowH, MenuKit.Bad, TextAnchor.MiddleLeft, false, null, 1f); y -= benchRowH; }
            else
            {
                if (est.stallsAtStep > 0 && est.stallsAtStep != est.stepNo)
                    BLine(Fit("Stalls at step " + est.stallsAtStep + ": skill too low"), x, w, ref y, MenuKit.Bad);
                BLine(Fit("Mishap " + est.fumble + "%: " + est.mishapWhat), x, w, ref y, MenuKit.Bad);
            }
            bool go = est.stall == null;
            string goCap = j != null ? "KEEP WORKING" : "START REPAIR";
            BenchButton(goCap, x, btnY, bw, btnH, go ? (System.Action)(() => BenchRepair(car))
                                                    : () => Toast(est.stall), go ? BenchGo : MenuKit.BtnBgDisabled);
            if (j != null) BenchDrop(car, fix.id, x + bw + 10f, btnY, bw, btnH);
            else
                BenchButton("BACK", x + bw + 10f, btnY, bw, btnH, () =>
                { benchFaultId = ""; benchRoll = null; focusAfterRebuild = "LOOK"; Rebuild(); });
        }

        void BenchRepair(OwnedCar car)
        {
            CarFault f = Workbench.KnownRow(car, benchFaultId);
            if (f == null && benchRoll != null && benchRoll.est.fault != null) f = Workbench.KnownRow(car, benchRoll.est.fault.id);
            if (f == null) { benchRoll = null; Rebuild(); return; }
            benchFaultId = f.id;
            if (BenchAsk(car, Workbench.ForRepair(S, car, f), () => BenchRepair(car))) return;
            var r = Workbench.DoRepairStep(S, car, f);
            benchRoll = r;
            LifeSimManager.Save();
            focusAfterRebuild = Workbench.CanCallDone(r.est.job, f) && r.est.job.belief == 1 ? "CALL IT DONE" : "KEEP WORKING";
            Rebuild();
        }

        /// <summary>(life148) A step may run past this block of the day: asked first when something is booked in what it can take
        /// at worst. Once said yes to, the rest of the block's steps are not asked again.</summary>
        bool BenchAsk(OwnedCar car, Workbench.Estimate est, System.Action go)
        {
            int blocks = Workbench.BlocksAtMost(S, car, est);
            return blocks > 0 && AskTime("THIS STEP", "CARRY ON ANYWAY", go, "bench", blocks);
        }

        void BenchLook(OwnedCar car, bool owned, Inspection.Sub sub)
        {
            if (BenchAsk(car, Workbench.ForCheck(S, car, inspectComp, sub), () => BenchLook(car, owned, sub))) return;
            var r = Workbench.DoCheck(S, car, inspectComp, sub);
            foreach (var f in r.revealed) if (!inspectFound.Contains(f)) inspectFound.Add(f);
            benchRoll = r;
            LifeSimManager.Save();
            focusAfterRebuild = r.revealed.Count > 0 && owned ? "SEE THE REPAIR" : "DONE HERE";
            Rebuild();
        }

        /// <summary>
        /// HIDDEN-1222: what a look or a session came to. The time it took, what he makes of
        /// it, and the choice. Everything here comes from what was FOUND, the belief, the
        /// odds and the clock; Roll.passed and BenchJob.flaws are not read.
        /// </summary>
        void BenchResult(OwnedCar car, bool owned, Inspection.Sub sub, float x, float w, float y, float btnY, float btnH)
        {
            var r = benchRoll;
            int maxChars = Mathf.FloorToInt(w / 12.2f);
            string Fit(string s) => Clip(s, maxChars);
            bool repair = r.est.repair, stalled = r.outcome == Workbench.Outcome.Stalled;
            bool bad = stalled || r.outcome == Workbench.Outcome.Found || r.outcome == Workbench.Outcome.Mishap;
            BLine(Fit(repair ? "FIX: " + r.est.fault.label : r.est.sub != null ? r.est.sub.label : ""), x, w, ref y, MenuKit.Accent, true);
            BLine(Fit(Workbench.OutcomeWord(r)), x, w, ref y, bad ? MenuKit.Bad : Color.white, true, 26f);
            MenuKit.Para(body, r.line, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(x, y), out float ph,
                TextAnchor.UpperLeft, Color.white, w);
            y -= Mathf.Min(ph, 48f) + 2f;

            if (repair)
            {
                if (r.est.job != null) BenchSteps(r.est.job, x, w, ref y);
                if (!stalled) BenchTook(r, r.est.job != null ? r.est.job.minutes : 0, x, w, ref y);
                var f = Workbench.KnownRow(car, r.est.fault.id);
                if (f != null && Workbench.JobFor(car, f.id) != null) { BenchJobChoice(car, f, x, w, y, btnY, btnH); return; }
                BenchButton("DONE HERE", x, btnY, (w - 10f) * 0.5f, btnH, () => BenchLeave(car, sub));
                return;
            }
            if (sub == null) { BenchButton("DONE HERE", x, btnY, (w - 10f) * 0.5f, btnH, () => BenchLeave(car, sub)); return; }

            // How often he looked, and how sure that leaves him: from the odds alone.
            if (r.outcome != Workbench.Outcome.Found && !stalled)
            {
                int n = Mathf.Max(1, Workbench.Looks(S, car, inspectComp, sub));
                float seen = Workbench.SeenChance(S, car, inspectComp, sub);
                string sure = "Looked " + (n == 1 ? "once" : n == 2 ? "twice" : n + " times") + ": " + Workbench.SureWord(seen).ToLowerInvariant();
                int lit = seen < 0.50f ? 1 : seen < 0.75f ? 2 : seen < 0.90f ? 3 : 4;
                float mw = 96f;
                BenchMarks(body, new Vector2(x + w - mw, y - benchRowH * 0.5f + 5f), mw, 10f, 4, lit, null, new Vector2(0.5f, 1f));
                BLine(Clip(sure, Mathf.FloorToInt((w - mw - 10f) / 12.2f)), x, w - mw - 10f, ref y);
            }
            if (!stalled) BenchTook(r, 0, x, w, ref y);
            // A car for sale: what the find is worth, said where it was made.
            var sale = r.revealed.Count > 0 ? Viewings.VisitOf(S, car) : null;
            if (sale != null && r.priceOff > 0) BLine(Fit("The seller comes down " + MenuKit.Money(r.priceOff) + ", to " + MenuKit.Money(sale.offerPrice)), x, w, ref y, MenuKit.Good, true);
            else if (sale != null) BLine(Fit("The price stays at " + MenuKit.Money(sale.offerPrice)), x, w, ref y);   // (his lowest, or the advert said so already)
            var again = Workbench.ForCheck(S, car, inspectComp, sub);
            BLine(Fit(again.stall ?? "Another look: " + again.need + "%, " + Workbench.Range(again)), x, w, ref y, MenuKit.Dim);

            var kn = owned ? Workbench.KnownUnder(car, sub) : new List<CarFault>();
            float bx = x;
            // Three choices on a part with a known fault: their widths follow their words.
            float unit = (w - (kn.Count > 0 ? 20f : 10f)) / (kn.Count > 0 ? 34f : 20f);
            if (kn.Count > 0)
            {
                BenchButton("SEE THE REPAIR", bx, btnY, unit * 14f, btnH, () =>
                {
                    benchRoll = null; benchFaultId = kn[0].id;
                    focusAfterRebuild = Workbench.JobFor(car, kn[0].id) != null ? "KEEP WORKING" : "START REPAIR";
                    Rebuild();
                }, BenchGo);
                bx += unit * 14f + 10f;
            }
            bool can = again.stall == null;
            BenchButton("LOOK AGAIN", bx, btnY, unit * 10.5f, btnH, can ? (System.Action)(() => BenchLook(car, owned, sub))
                : () => Toast(again.stall), can ? kn.Count > 0 ? (Color?)null : BenchGo : MenuKit.BtnBgDisabled);
            bx += unit * 10.5f + 10f;
            BenchButton("DONE HERE", bx, btnY, unit * 9.5f, btnH, () => BenchLeave(car, sub));
        }

        /// <summary>Back to the system, the cursor on the part he was at.</summary>
        void BenchLeave(OwnedCar car, Inspection.Sub sub)
        {
            if (GapFromBench(false)) return;   // life148: a job picked between two races
            benchRoll = null; benchFaultId = "";
            focusAfterRebuild = BenchSubCaption(car, sub);
            benchSubKey = "";
            Rebuild();
        }

        /// <summary>How long it took on the left, what it taught on the right.</summary>
        void BenchTook(Workbench.Roll r, int soFar, float x, float w, ref float y)
        {
            string took = "IT TOOK " + Workbench.Minutes(r.minutes);
            string learnt = "SKILL " + r.skillBefore.ToString("0.0") + " > " + r.skillAfter.ToString("0.0");
            string all = took + ", " + Workbench.Minutes(soFar) + " IN ALL";
            if (soFar > r.minutes && all.Length + learnt.Length + 2 <= Mathf.FloorToInt(w / 12.2f)) took = all;
            MenuKit.Label(body, learnt, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(x + w, y), TextAnchor.MiddleRight,
                MenuKit.Dim, w * 0.42f, height: benchRowH);
            BLine(took, x, w * 0.56f, ref y);
        }

        /// <summary>The job's steps as a row of blocks, the done ones lit.</summary>
        void BenchSteps(BenchJob j, float x, float w, ref float y)
        {
            BenchMarks(body, new Vector2(x, y - 2f), w, 10f, Mathf.Max(1, j.steps), Mathf.Min(j.done, j.steps), MenuKit.Accent, new Vector2(0.5f, 1f));
            y -= 16f;
        }

        /// <summary>A job under way: what going on would cost and be worth, then KEEP
        /// WORKING, or - with every step done - CALL IT DONE, or stop for now.</summary>
        void BenchJobChoice(OwnedCar car, CarFault f, float x, float w, float y, float btnY, float btnH)
        {
            int maxChars = Mathf.FloorToInt(w / 12.2f);
            var e = Workbench.ForRepair(S, car, f);
            var j = e.job;
            float bw = (w - 10f) * 0.5f;
            if (e.stall != null)
            {
                // Said once: a session that could not start has it as its line already.
                if (benchRoll == null || benchRoll.line != e.stall) BLine(Clip(e.stall, maxChars), x, w, ref y, MenuKit.Bad);
            }
            else BLine(Clip((e.goOver ? "Going over it: " : "Next step: ") + e.need + "%, " + Workbench.Range(e)
                     + (j.partInHand ? "" : e.trunk != null ? ", part in the trunk" : ", part " + MenuKit.Money(e.partCost)), maxChars), x, w, ref y, MenuKit.Dim);
            BenchButton("KEEP WORKING", x, btnY, bw, btnH, e.stall == null
                ? (System.Action)(() => { benchFaultId = f.id; BenchRepair(car); }) : () => Toast(e.stall),
                e.stall == null ? BenchGo : MenuKit.BtnBgDisabled);
            if (Workbench.CanCallDone(j, f))
                BenchButton("CALL IT DONE", x + bw + 10f, btnY, bw, btnH, () =>
                {
                    string label = f.label;
                    Workbench.CallDone(S, car, f);
                    LifeSimManager.Save();
                    Toast(label + ": you call it done");
                    BenchLeave(car, BenchSub());
                });
            else if (benchRoll != null)
                BenchButton("STOP FOR NOW", x + bw + 10f, btnY, bw, btnH, () =>
                {
                    benchRoll = null; benchFaultId = f.id;
                    Toast("stopped - " + j.done + " of " + j.steps + " steps kept");
                    if (GapFromBench(false)) return;
                    focusAfterRebuild = "KEEP WORKING";
                    Rebuild();
                });
            else BenchDrop(car, f.id, x + bw + 10f, btnY, bw, btnH);
        }

        void BenchDrop(OwnedCar car, string faultId, float x, float y, float w, float h) =>
            BenchButton("DROP THE JOB", x, y, w, h, () =>
            {
                Workbench.Abandon(car, faultId);
                LifeSimManager.Save();
                Toast("dropped - put back together as it was");
                Rebuild();
            });

        /// <summary>Names in one line: as many as it holds in full, and how many more there are.</summary>
        static string ClipList(string head, List<string> names, int max)
        {
            for (int n = names.Count; n > 0; n--)
            {
                string s = head + string.Join(", ", names.GetRange(0, n).ToArray()) + (n < names.Count ? " + " + (names.Count - n) + " more" : "");
                if (s.Length <= max) return s;
            }
            return names.Count == 1 ? Clip(head + names[0], max) : head + names.Count + " faults";
        }

        string BenchSubCaption(OwnedCar car, Inspection.Sub sub)
        {
            if (sub == null) return null;
            string lab = BenchShort.TryGetValue(sub.label, out var sh) ? sh : sub.label;
            return (Workbench.KnownUnder(car, sub).Count > 0 ? "! " : "") + lab;
        }

        string BenchSystemCaption(OwnedCar car) => (HasKnownIn(car, inspectComp) ? "! " : "") + Inspection.Name(inspectComp);

        /// <summary>
        /// THE WHEELS (owner, 2026-12-30: "I am unable to store wheels when inspecting"). Off and on again is a look at the
        /// brakes; PUT THIS SET IN STORAGE hangs them on the rack and leaves the car standing without; PUT THIS SET BACK ON is
        /// the way back from this same page, and STORED WHEELS the rack with every other set. On a seller's car: the look only.
        /// </summary>
        void BenchWheels(OwnedCar car, CarSpec spec, bool owned, bool can, bool toRack, bool back, Toolbox.Access acc,
                         float x, float w, float y, float upY, float h)
        {
            float bw = (w - 10f) * 0.5f;
            string own = WheelSets.Current(car, spec);
            if (!car.noWheels)
            {
                if (can)
                    BenchButton(inspectWheelsOff ? "WHEELS BACK ON" : "TAKE WHEELS OFF", x, y, bw, h, () =>
                    {
                        inspectWheelsOff = !inspectWheelsOff;
                        focusAfterRebuild = inspectWheelsOff ? "WHEELS BACK ON" : "TAKE WHEELS OFF";
                        Rebuild();
                    });
                else BenchButton("TAKE WHEELS OFF", x, y, bw, h, () => Toast(WheelsWhyNot(car, acc)), MenuKit.BtnBgDisabled);
            }
            if (toRack)
                BenchButton("PUT THIS SET IN STORAGE", x, upY, w, h, () =>
                {
                    WheelSets.Store(S, car, spec);
                    inspectWheelsOff = false;
                    LifeSimManager.Save();
                    focusAfterRebuild = "PUT THIS SET BACK ON";
                    Rebuild();
                    Toast("in storage: " + WheelSets.Label(own));
                }, BenchGo);
            if (back)
                BenchButton("PUT THIS SET BACK ON", x, upY, w, h, () =>
                {
                    WheelSets.Fit(S, car, spec, own);
                    inspectWheelsOff = false;
                    LifeSimManager.Save();
                    focusAfterRebuild = "TAKE WHEELS OFF";
                    Rebuild();
                    Toast("installed " + WheelSets.Label(own));
                }, BenchGo);
            if (!owned || GapAtTrack) return;
            // Nothing on the car: the rack is the only other thing to do here, and it has the whole row.
            BenchButton("STORED WHEELS (" + S.wheelRack.Count + ")", car.noWheels ? x : x + bw + 10f, y, car.noWheels ? w : bw, h,
                () => { wheelTargetId = car.id; wheelsFromInspect = true; tab = "wheels"; Rebuild(); });
        }

        /// <summary>What of this system cannot be seen as the car stands and with his tools, a line each (the old page's
        /// Inspection.AccessLine, cut to what is missing).</summary>
        List<string> BenchHidden(Toolbox.Access acc)
        {
            bool under = false, wheel = false, low = false, scope = false;
            foreach (var s in Inspection.SubsOf(inspectComp)) { under |= s.underside && !s.fromGround; low |= s.underside; wheel |= s.wheelOff; scope |= s.scope; }
            var l = new List<string>();
            if (under && acc.raise == Toolbox.Raise.Ground) l.Add("Not from here: the underside. Raise the car and it opens up.");
            else if (low && acc.raise == Toolbox.Raise.Ground) l.Add("You see little of it from beside the car. Stands or a lift help.");
            if (wheel && !Inspection.WheelsComeOff(acc)) l.Add(acc.impact || acc.lift ? "Behind the wheels: they come off once it is raised." : "Behind the wheels: they stay on without an impact wrench.");
            if (scope && !acc.scope) l.Add("Inside the engine: not without a borescope.");
            if (l.Count == 0) l.Add(low && acc.raise == Toolbox.Raise.Stands ? "On stands you see the underside, lying down. A lift is easier."
                                  : low ? "On the lift you stand right under it." : "Everything here is in plain sight.");
            return l;
        }

        /// <summary>Why the wheels stay on it (or the set stays on the rack), in words he can act on.</summary>
        string WheelsWhyNot(OwnedCar car, Toolbox.Access acc) =>
            CarWhere.Away(S, car) ? "At the shop until it is back."
            : car.noWheels ? "To put a set on, raise it first."
            : acc.lift || acc.impact && acc.stands ? "To take the wheels off, raise it first."
            : acc.impact ? "Wheels off: needs a floor jack + stands."
            : GapAtTrack ? "Wheels off: needs an impact wrench." : "Wheels off: an impact wrench or a lift.";

        /// <summary>What he has that helps with this look, and what he has not. (How the car stands has a line of its own.)</summary>
        static string HelpsLine(Inspection.Sub sub, Toolbox.Access acc)
        {
            var l = new List<string>();
            if (sub.scope) l.Add("borescope (" + (acc.scope ? "yes" : "no") + ")");
            if (sub.wheelOff) l.Add("wheels off (" + (Inspection.WheelsComeOff(acc) ? "yes" : "no") + ")");
            l.Add("lamp (" + (acc.lamp ? "yes" : "no") + ")");
            return "Helps: " + string.Join(", ", l.ToArray());
        }

        /// <summary>"TOOLS: JACK, LIFT, WRENCH": what he owns of them and has here; with none, the hand tools everybody has.</summary>
        string ToolsInHand(Toolbox.Access acc, string between)
        {
            var l = new List<string>();
            if (Toolbox.Owned(S, Toolbox.Jack)) l.Add("JACK");
            if (acc.lift) l.Add("LIFT");
            if (acc.impact) l.Add("WRENCH");
            if (acc.scope) l.Add("SCOPE");
            if (acc.lamp) l.Add("LAMP");
            return "TOOLS: " + (l.Count > 0 ? string.Join(between, l.ToArray()) : "HAND TOOLS");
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
            var best = Toolbox.BestRaise(S, car);
            Viewing visit = null;
            foreach (var vv in S.viewings)
                if (vv.car != null && vv.car.id == car.id) { visit = vv; break; }
            bool paper = visit != null && visit.source != "lot";
            string state = "THE CAR IS " + Toolbox.RaiseName(now);
            bool refused = paper && !up && visit.standsRefused, nothing = !up && best == Toolbox.Raise.Ground;
            // Your own car: the parts shop is a door from the bench too, and BACK comes back to it.
            float pw = visit == null && S.FindCar(car.id) != null ? Mathf.Min(200f, ColW * 0.2f) : 0f;
            if (GapAtTrack) pw = 0f;   // life148: no parts shop at a track
            if (nothing)
            {
                // Nothing here to raise it with: what it takes, what that costs and who sells it; from home the two ways there.
                string shortest = "JACK + STANDS, " + MenuKit.Money(Toolbox.Get(Toolbox.Jack).price) + " AT " + CarWhere.MechanicName;
                bool ways = visit == null && !GapAtTrack && InspectReturnScene < 0;
                float nx = ColL, room = ColW - bw - 12f, each = ways ? Mathf.Clamp(room * 0.17f, 104f, 150f) : 0f;
                if (ways) { ToolShopWays(nx, y, each, h, true); nx += 2f * each + 20f; room -= 2f * each + 20f; }
                // (a narrow screen: the words stand where the door to the parts shop is otherwise)
                if (pw > 0f && EvTextW(shortest, 20, true) * 0.72f > room - pw - 10f) pw = 0f;
                if (pw > 0f) room -= pw + 10f;
                EvLine(EvFit(room, 20, true, "TO RAISE IT: " + Toolbox.JackWanted, Toolbox.JackWanted, shortest), 20, nx, y, room, h, MenuKit.Accent, TextAnchor.MiddleLeft, true, null, 0.72f);
            }
            else if (refused)
            {
                // No button to raise it: what the no is worth stands in its place.
                const string No = "THE SELLER SAYS IT STAYS ON ITS WHEELS.";
                float nw = ColW - bw - 12f;
                EvLine(EvFit(nw, 20, true, No + " NO STANDS, NO UNDERSIDE: THAT IS LEVERAGE IN THE HAGGLE", "IT STAYS ON ITS WHEELS: THAT IS LEVERAGE IN THE HAGGLE"),
                    20, ColL, y, nw, h, MenuKit.Bad, TextAnchor.MiddleLeft, true, null, 1f);
            }
            else
            {
                bool mustAsk = paper && !up && !visit.standsAsked;
                string cap = up && car.noWheels ? "PUT WHEELS ON FIRST" : up ? "SET IT DOWN"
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
                    Toast(to == Toolbox.Raise.Ground ? "wheels back on the floor" : "the car is up, " + Toolbox.RaiseName(to).ToLowerInvariant());
                }, up ? (Color?)null : new Color(0.16f, 0.30f, 0.34f, 1f));
            }
            if (pw > 0f) BenchButton("PARTS + TUNING", ColR - bw - 10f - pw, y, pw, h, () => OpenParts(car, "inspect"), new Color(0.42f, 0.34f, 0.10f, 1f));
            if (!refused && !nothing) EvLine(state, 20, ColL + bw + 12f, y, ColW - 2f * bw - 24f - (pw > 0f ? pw + 10f : 0f), h, up ? MenuKit.Good : MenuKit.Dim,
                TextAnchor.MiddleCenter, true, null, 1f);
            BenchButton("FINISH INSPECTION", ColR - bw, y, bw, h, () => BenchFinish(), new Color(0.16f, 0.30f, 0.34f, 1f));
        }

        void BenchFinish()
        {
            if (GapFromBench(true)) return;   // life148: back to the hours before the next race
            string msg = inspectFound.Count == 0 ? "inspection done - nothing turned up"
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
