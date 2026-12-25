using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// ADVANCED TUNING ("setup"; owner, 2026-12-22, slides 14 and 15: "Advanced
    /// tuning could use more clarity", on an empty TIRES page with "0
    /// adjustments unlocked"). One table per system:
    ///
    ///   a row per setting, FRONT and REAR side by side where the car has two;
    ///   each cell the value with its unit, a bar for where it sits between the
    ///   lowest and the highest, and a notch at the factory setting;
    ///   a setting the car cannot change yet is there too, greyed, with its value
    ///   and the part that opens it: pressing it goes to that part in the shop;
    ///   under the table the numbers of the car this page changes, live, against
    ///   the factory's; at the foot what the setting in hand does, and DEFAULT,
    ///   CANCEL and OK.
    ///
    /// The settings, their ranges, their gates and what the race does with them
    /// are CarSetup*'s, untouched. A nudge does not rebuild the page. A value is
    /// in the car's setup the moment it is set (and saved a moment later, as
    /// before); CANCEL puts back the setup the page was opened with. BACK keeps
    /// what was set, like OK.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The setup as it was when the page was opened (CANCEL), and whose.</summary>
        CarSetup tuneSnap;
        string tuneSnapCar = "";
        /// <summary>Every cell's own redraw: one nudge can move another (the gears keep their order).</summary>
        readonly List<System.Action> tuneCells = new List<System.Action>();
        System.Action tuneFacts, tuneHelp;

        static readonly string[] TunePageNames = { "TIRES + BRAKES", "ALIGNMENT", "SUSPENSION", "DRIVETRAIN", "GEARING", "AERO" };

        /// <summary>One row of the table: a setting, or the same one at both ends of the car.</summary>
        struct TuneRow
        {
            public string name;
            public SetupParam a;
            public SetupParam? b;
            public TuneRow(string n, SetupParam a, SetupParam? b = null) { name = n; this.a = a; this.b = b; }
        }

        static readonly TuneRow[][] TuneRows =
        {
            new[]
            {
                new TuneRow("TIRE PRESSURE", SetupParam.TyrePressureFront, SetupParam.TyrePressureRear),
                new TuneRow("BRAKE PRESSURE", SetupParam.BrakePressure),
                new TuneRow("BRAKE BALANCE", SetupParam.BrakeBalance),
            },
            new[]
            {
                new TuneRow("CAMBER", SetupParam.CamberFront, SetupParam.CamberRear),
                new TuneRow("TOE", SetupParam.ToeFront, SetupParam.ToeRear),
                new TuneRow("STEERING LOCK", SetupParam.SteerLock),
                new TuneRow("STEERING SPEED", SetupParam.SteerRate),
                new TuneRow("SELF-CENTERING", SetupParam.SelfCentre),
            },
            new[]
            {
                new TuneRow("SPRINGS", SetupParam.SpringFront, SetupParam.SpringRear),
                new TuneRow("DAMPERS", SetupParam.DamperFront, SetupParam.DamperRear),
                new TuneRow("SWAY BARS", SetupParam.ArbFront, SetupParam.ArbRear),
                new TuneRow("RIDE HEIGHT", SetupParam.RideHeight),
            },
            new[]
            {
                new TuneRow("DIFF LOCK, POWER ON", SetupParam.DiffAccel),
                new TuneRow("DIFF LOCK, POWER OFF", SetupParam.DiffDecel),
                new TuneRow("DIFF PRELOAD", SetupParam.DiffPreload),
                new TuneRow("CENTER SPLIT", SetupParam.DriveSplit),
            },
            null,   // the gearbox: its own layout, with the plot (TuneGears)
            new[]
            {
                new TuneRow("DOWNFORCE", SetupParam.AeroLevel),
                new TuneRow("AERO BALANCE", SetupParam.AeroBalance),
            },
        };

        /// <summary>A setting's name on the tuning page, with its end where the row has two ("FRONT CAMBER").</summary>
        static string TuneRowName(SetupParam p)
        {
            foreach (var page in TuneRows)
                if (page != null)
                    foreach (var r in page)
                    {
                        if (r.a == p) return r.b.HasValue ? "FRONT " + r.name : r.name;
                        if (r.b == p) return "REAR " + r.name;
                    }
            return CarSetupTable.Label(p);
        }

        /// <summary>The door to the page: at the setting asked for, else at a system the car can change something in.</summary>
        void OpenTuning(OwnedCar car, CarSpec spec, SetupParam? at = null)
        {
            if (at.HasValue) { setupPage = CarSetupTable.PageOf(at.Value); setupSel = at.Value; focusAfterRebuild = "tune_" + at.Value + "_inc"; }
            else if (TuneOpenOn(car, spec, setupPage) == 0)
                for (int i = 0; i < TunePageNames.Length; i++)
                    if (TuneOpenOn(car, spec, (SetupPage)i) > 0) { setupPage = (SetupPage)i; break; }
            if (!at.HasValue) focusAfterRebuild = "setuppage" + (int)setupPage;
            tuneSnap = null;
            tab = "setup";
            Rebuild();
        }

        static int TuneOpenOn(OwnedCar car, CarSpec spec, SetupPage page)
        {
            int n = 0;
            foreach (var p in CarSetupTable.Page(page)) if (CarSetupGate.Unlocked(car, spec, p)) n++;
            return n;
        }

        void BuildSetup()
        {
            var car = GarageCar;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            var spec = CarCatalog.Get(car.specId);
            if (PsNoCatalogue(car, spec, "tuning", "ADVANCED TUNING")) return;

            var setup = CarSetupGate.SetupOf(car);
            var basis = CarSetupGate.BasisFor(car, spec);
            setup.EnsureGears(basis.GearCount);
            if (tuneSnap == null || tuneSnapCar != car.id) { tuneSnap = setup.Clone(); tuneSnapCar = car.id; }
            tuneCells.Clear();
            tuneFacts = tuneHelp = null;
            var pageRows = CarSetupTable.Page(setupPage);
            if (pageRows.Length > 0 && System.Array.IndexOf(pageRows, setupSel) < 0) setupSel = TuneFirst(setupPage);

            float y = TuneTabs(car, spec, -4f);
            const float FootH = 70f;
            float footTop = PsFloor + FootH;
            float extra = Mathf.Max(0f, BodyH - 437f);
            float factsH = 48f + Mathf.Min(14f, extra * 0.1f);
            float tableBottom = footTop + 8f + factsH + 8f;

            if (setupPage == SetupPage.Gearing) TuneGears(car, spec, setup, basis, y, tableBottom);
            else TuneTable(car, spec, setup, basis, TuneRows[(int)setupPage], y, tableBottom);

            TuneFactTiles(car, spec, setup, basis, footTop + 8f + factsH, factsH);
            TuneFoot(car, spec, setup, basis, footTop, FootH);
        }

        /// <summary>The setting in the page's first row.</summary>
        static SetupParam TuneFirst(SetupPage page) => TuneRows[(int)page] != null ? TuneRows[(int)page][0].a : CarSetupTable.Page(page)[0];

        // ---------------- the systems ----------------

        float TuneTabs(OwnedCar car, CarSpec spec, float y)
        {
            const float H = 42f, Gap = 6f;
            int n = TunePageNames.Length;
            float cw = (ColW - Gap * (n - 1)) / n;
            for (int i = 0; i < n; i++)
            {
                bool on = (int)setupPage == i;
                int cap = i, open = TuneOpenOn(car, spec, (SetupPage)i);
                var b = PsButton("setuppage" + i, ColL + i * (cw + Gap), y, cw, H, 10f, on ? MenuKit.Accent : EvCardBg, () =>
                {
                    // Leaving a page is a commit point: what was set is on disk before the page is torn down.
                    FlushSetup();
                    setupPage = (SetupPage)cap;
                    setupSel = TuneFirst(setupPage);
                    Rebuild();
                });
                Transform p = b.transform;
                Color ink = on ? PsInk : open > 0 ? Color.white : PsGrey;
                float iw = open > 0 ? 0f : 22f, tw = Mathf.Min(cw - 16f - iw, EvTextW(TunePageNames[i], 20, true) * 0.84f + 4f), tx = -(tw + iw) * 0.5f;
                if (open == 0) PsIcon(p, "lock", tx, -(H - 18f) * 0.5f, 18f, ink);
                EvLine(TunePageNames[i], 20, tx + iw, 0f, tw, H, ink, TextAnchor.MiddleLeft, true, p, 0.84f);
            }
            return y - H - 6f;
        }

        // ---------------- the table ----------------

        void TuneTable(OwnedCar car, CarSpec spec, CarSetup setup, CarSetupBasis basis, TuneRow[] rows, float y, float bottom)
        {
            float labelW = Mathf.Clamp(ColW * 0.23f, 200f, 280f);
            const float Gap = 10f;
            float x = ColL + labelW, w = ColR - x, half = (w - Gap) * 0.5f;
            bool ends = false;
            foreach (var r in rows) if (r.b.HasValue) ends = true;

            // The heads: whose car, and which end of it.
            EvLine(car.displayName, 20, ColL, y, labelW - 10f, 24f, MenuKit.Accent, TextAnchor.MiddleLeft, true, null, PsSq);
            if (ends)
            {
                EvLine("FRONT", 20, x, y, half, 24f, MenuKit.Accent, TextAnchor.MiddleCenter, true, null, PsSq);
                EvLine("REAR", 20, x + half + Gap, y, half, 24f, MenuKit.Accent, TextAnchor.MiddleCenter, true, null, PsSq);
            }
            y -= 26f;

            float step = Mathf.Min((y - bottom + 4f) / rows.Length, 86f), h = step - 4f;
            foreach (var r in rows)
            {
                EvRound(body, "TuneRow", ColL, y, ColW, h, new Color(0.15f, 0.15f, 0.155f, 1f), 9f);
                var name = EvLine(r.name, 22, ColL + 12f, y, labelW - 20f, h, Color.white, TextAnchor.MiddleLeft, true, null, PsSq);
                var row = r;
                tuneCells.Add(() => name.color = setupSel == row.a || row.b.HasValue && setupSel == row.b.Value ? MenuKit.Accent : Color.white);
                if (r.b.HasValue)
                {
                    TuneCell(car, spec, setup, basis, r.a, x, y, half, h, "");
                    TuneCell(car, spec, setup, basis, r.b.Value, x + half + Gap, y, half, h, "");
                }
                else TuneCell(car, spec, setup, basis, r.a, x, y, w, h, "");
                y -= step;
            }
            foreach (var c in tuneCells) c();
        }

        /// <summary>One value: less, the number with its bar, more. Or, not yet the car's to change, the number and the part that opens it.</summary>
        void TuneCell(OwnedCar car, CarSpec spec, CarSetup setup, CarSetupBasis basis, SetupParam p, float x, float y, float w, float h, string tag)
        {
            var range = CarSetupRanges.Of(basis, p);
            string no = CarSetupGate.BlockedReason(car, spec, p);
            if (!string.IsNullOrEmpty(no)) { TuneLocked(car, spec, setup, basis, p, range, no, x, y, w, h, tag); return; }

            const float Aw = 46f;
            float in0 = 3f, bh = h - 6f;
            float vx = x + Aw + 6f, vw = w - 2f * (Aw + 6f), cy = y - in0;
            EvRound(body, "TuneValue", vx, cy, vw, bh, PsDeep, 7f);
            // Five rows on a phone: too low for two lines, so the ends stand beside the value and the bar right under it.
            bool low = bh < 46f;
            float block = low ? 34f : 45f, t = cy - (bh - block) * 0.5f;
            float tagW = tag == "" ? 0f : 44f;
            if (tag != "") EvLine(tag, 20, vx + 8f, t, tagW, 25f, MenuKit.Dim, TextAnchor.MiddleLeft, true, null, PsSq);
            var value = EvLine("8", 24, vx + 6f + tagW, t, vw - 12f - 2f * tagW, 25f, Color.white, TextAnchor.MiddleCenter, true, null, PsSq);

            // The bar: lowest and highest at its ends, a notch at the factory setting, filled from there to here.
            string lo = TuneShort(p, range, -1f), hi = TuneShort(p, range, 1f);
            float ew = tag != "" ? 0f : Mathf.Max(EvTextW(lo, 20, false), EvTextW(hi, 20, false)) * 0.8f + 4f;
            float bx = vx + 10f + (ew > 0f && !low ? ew + 6f : 0f), bw = vw - 2f * (bx - vx), by = t - (low ? 26f : 32f);
            if (ew > 0f)
            {
                float ey = low ? t - 1f : t - 24f;
                EvLine(lo, 20, vx + 10f, ey, ew, 21f, PsGrey, TextAnchor.MiddleLeft, false, null, 0.8f);
                EvLine(hi, 20, vx + vw - 10f - ew, ey, ew, 21f, PsGrey, TextAnchor.MiddleRight, false, null, 0.8f);
            }
            float kh = low ? 12f : 16f;
            PcRect(body, "TuneTrack", bx, by, bw, 6f, PsSlot);
            var fill = PcRect(body, "TuneFill", bx, by, 2f, 6f, MenuKit.Accent);
            float def01 = range.Fill01(0f);
            PcRect(body, "TuneNotch", bx + bw * def01 - 1f, by + (kh - 8f) * 0.5f, 2f, kh - 2f, new Color(1f, 1f, 1f, 0.6f));
            var knob = PcRect(body, "TuneKnob", bx, by + (kh - 6f) * 0.5f, 6f, kh, Color.white);

            int gear = CarSetupTable.GearIndex(p);
            RawImage less = null, more1 = null;
            // Some ranges end at the factory's value (the brakes are at full pressure): a step that changes nothing is not taken.
            bool Moves(float from, float to) => Mathf.Abs(range.Value(to) - range.Value(from)) > 1e-6f * Mathf.Max(1f, Mathf.Abs(range.max));
            float Next(float d) => Mathf.Clamp(setup.Get(p) + d, -1f, 1f);
            void Draw()
            {
                float v = setup.Get(p);
                if (less != null) less.color = Moves(v, -1f) ? Color.white : PsDead;
                if (more1 != null) more1.color = Moves(v, 1f) ? Color.white : PsDead;
                // A gear shows the ratio the car will be BUILT with: the gears keep their order whatever is asked.
                var built = gear >= 0 ? TunedRatios(setup, basis) : null;
                value.text = built != null && gear < built.Length
                    ? (built[gear] * range.display).ToString("F" + range.decimals) + (string.IsNullOrEmpty(range.unit) ? "" : " " + range.unit)
                    : TuneText(p, range, v);
                value.color = Moves(0f, v) ? MenuKit.Accent : Color.white;
                float at = range.Fill01(v), a = Mathf.Min(at, def01) * bw, b = Mathf.Max(at, def01) * bw;
                fill.anchoredPosition = new Vector2(bx + a, by);
                fill.sizeDelta = new Vector2(Mathf.Max(0f, b - a), 6f);
                knob.anchoredPosition = new Vector2(bx + at * bw - 3f, by + (kh - 6f) * 0.5f);
            }
            tuneCells.Add(Draw);

            void Nudge(float d)
            {
                float was = setup.Get(p), now = Next(d);
                if (!Moves(was, d > 0f ? 1f : -1f)) now = was;   // at the end of what the part can do
                if (Mathf.Abs(now) < 1e-3f) now = 0f;   // ten steps of 0.1 and back are the factory setting again
                if (now != was) { setup.Set(p, now); SetupTouched(); }
                TuneSelect(p);
                foreach (var c in tuneCells) c();
                tuneFacts?.Invoke();
            }
            void Arrow(bool more)
            {
                var b = PsButton("tune_" + p + (more ? "_inc" : "_dec"), more ? x + w - Aw : x, cy, Aw, bh, 8f, EvPill,
                    () => Nudge(more ? CarSetupTable.Step : -CarSetupTable.Step), () => TuneSelect(p));
                float s = Mathf.Min(24f, bh - 14f);
                var icon = PsIcon(b.transform, more ? "more" : "less", -s * 0.5f, -(bh - s) * 0.5f, s, Color.white);
                if (more) more1 = icon; else less = icon;
            }
            Arrow(false);
            Arrow(true);
            Draw();
        }

        /// <summary>A range's end without its unit (the value has it).</summary>
        static string TuneShort(SetupParam p, CarSetupRange r, float t) => p == SetupParam.RideHeight ? TuneSigned(TuneDrop(r, t)) : (r.Value(t) * r.display).ToString("F" + Mathf.Min(r.decimals, 1));

        /// <summary>A value as the page prints it. The ride height is told against the factory's: the length of
        /// the spring at rest ("300 mm") says nothing to a driver.</summary>
        static string TuneText(SetupParam p, CarSetupRange r, float t)
        {
            if (p != SetupParam.RideHeight) return r.Text(t);
            int mm = TuneDrop(r, t);
            return mm == 0 ? "0 in (stock)" : TuneSigned(mm) + " in";
        }

        static int TuneDrop(CarSetupRange r, float t) => Mathf.RoundToInt((r.Value(t) - CarController.DefaultRestLength) * 1000f);
        /// <summary>Inches, to a tenth: +0.4.</summary>
        static string TuneSigned(int mm) => mm == 0 ? "0" : (mm / 25.4f).ToString("+0.0;-0.0");

        void TuneSelect(SetupParam p)
        {
            if (setupSel == p) return;
            setupSel = p;
            foreach (var c in tuneCells) c();
            tuneHelp?.Invoke();
        }

        /// <summary>Not the car's to change (yet): what it is at, and the part that opens it. A press goes to that part.</summary>
        void TuneLocked(OwnedCar car, CarSpec spec, CarSetup setup, CarSetupBasis basis, SetupParam p, CarSetupRange range, string no,
                        float x, float y, float w, float h, string tag)
        {
            var line = TunePartFor(car, spec, p, out int stage);
            bool can = line != null;
            var b = PsButton("tune_" + p + "_locked", x, y - 3f, w, h - 6f, 8f, PsDeep,
                can ? (UnityEngine.Events.UnityAction)(() => { FlushSetup(); OpenPartLine(line, stage); }) : null, () => TuneSelect(p));
            Transform t = b.transform;
            float bh = h - 6f, top = -(bh - 45f) * 0.5f;
            float X(float fromLeft) => fromLeft - w * 0.5f;
            PsIcon(t, "lock", X(12f), -(bh - 24f) * 0.5f, 24f, PsGrey);
            int g = CarSetupTable.GearIndex(p);
            var built = g >= 0 ? TunedRatios(new CarSetup(), basis) : null;
            string at = range.absent || ((p == SetupParam.AeroLevel || p == SetupParam.AeroBalance) && !Upgrades.AeroKitAllowed(spec)) ? "NONE"
                : built != null && g < built.Length ? (built[g] * range.display).ToString("F" + range.decimals)
                // A part on the way out (a weld over a set diff) leaves its old value unused: the car runs the factory one.
                : TuneText(p, range, 0f);
            float arrow = can ? 26f : 0f;
            // The part by its name in the shop, not "SUSPENSION STAGE 3".
            if (can && line.IsLadder) no = "NEEDS " + PartShop.StageName(spec, line, stage) + ", STAGE " + stage;
            string val = (tag == "" ? "" : tag + "   ") + at;
            // The setting and its value read first; what is missing is the quiet line, and the arrow the way to it.
            Color valInk = new Color(0.84f, 0.84f, 0.86f, 1f);
            float room = w - 54f - arrow;
            if (bh < 46f)
            {
                float vw = Mathf.Min(room * 0.4f, EvTextW(val, 22, true) * PsSq + 6f);
                EvLine(val, 22, X(44f), 0f, vw, bh, valInk, TextAnchor.MiddleLeft, true, t, PsSq);
                EvLine(no, 20, X(44f + vw + 12f), 0f, room - vw - 12f, bh, PsGrey, TextAnchor.MiddleLeft, false, t, PsSq);
            }
            else
            {
                EvLine(val, 22, X(44f), top, room, 24f, valInk, TextAnchor.MiddleLeft, true, t, PsSq);
                EvLine(no, 20, X(44f), top - 23f, room, 22f, PsGrey, TextAnchor.MiddleLeft, false, t, PsSq);
            }
            if (can) PsIcon(t, "arrow", X(w - 34f), -(bh - 22f) * 0.5f, 22f, MenuKit.Accent);
        }

        /// <summary>The part in the shop that opens a setting on this car, and the stage of it; null when none can.</summary>
        static PartShop.Line TunePartFor(OwnedCar car, CarSpec spec, SetupParam p, out int stage)
        {
            stage = 0;
            bool ladder = CarSetupGate.PartFor(p, out var kind, out int st, out var mod);
            foreach (var l in PartShop.AllLines)
            {
                if (ladder ? !(l.IsLadder && l.kind == kind) : l.mod != mod) continue;
                if (!PartShop.Offered(spec, l)) return null;
                if (p == SetupParam.DriveSplit && spec.drv != "4WD") return null;   // no centre diff: no part gives it one
                stage = ladder ? st : 0;
                return l;
            }
            return null;
        }

        // ---------------- the gearbox ----------------

        void TuneGears(OwnedCar car, CarSpec spec, CarSetup setup, CarSetupBasis basis, float y, float bottom)
        {
            const float Gap = 8f;
            float lw = Mathf.Floor(ColW * 0.58f), half = (lw - Gap) * 0.5f;
            int gears = Mathf.Min(basis.GearCount, CarSetup.MaxGears), rows = 1 + (gears + 1) / 2;
            float step = Mathf.Min((y - bottom + 4f) / rows, 86f), h = step - 4f;
            float top = y;
            TuneCell(car, spec, setup, basis, SetupParam.FinalDrive, ColL, y, lw, h, "FINAL");
            y -= step;
            string[] tags = { "1ST", "2ND", "3RD", "4TH", "5TH", "6TH", "7TH", "8TH" };
            for (int g = 0; g < gears; g++)
            {
                bool right = g % 2 == 1, alone = g == gears - 1 && !right;
                TuneCell(car, spec, setup, basis, CarSetupTable.GearParam(g), right ? ColL + half + Gap : ColL, y, alone ? half : half, h, tags[g]);
                if (right) y -= step;
            }
            // The plot: a line per gear, from a standstill to the redline. Drawn again on every nudge.
            float gx = ColL + lw + 12f, gw = ColR - gx, gh = Mathf.Min(top - bottom, rows * step - 4f);
            RectTransform plot = null;
            void Plot()
            {
                if (plot != null) { plot.gameObject.SetActive(false); if (Application.isPlaying) Destroy(plot.gameObject); else DestroyImmediate(plot.gameObject); }
                float fd = CarSetupRanges.Of(basis, SetupParam.FinalDrive).Value(CarSetupGate.Unlocked(car, spec, SetupParam.FinalDrive) ? setup.finalDriveScale : 0f);
                plot = SetupGraph.Draw(body, gx, top, gw, gh, basis, TunedRatios(setup, basis), fd);
            }
            Plot();
            tuneCells.Add(Plot);
        }

        /// <summary>The gearbox as tuned: the physics' own function, down to the clamp that keeps the
        /// gears in order, or the page would quote a gearbox nobody drives.</summary>
        static float[] TunedRatios(CarSetup s, in CarSetupBasis basis) => CarController.TunedRatios(basis, s);

        // ---------------- what it adds up to ----------------

        /// <summary>The numbers of the car this page changes: now, and (when they differ) with the factory setup.</summary>
        void TuneFactTiles(OwnedCar car, CarSpec spec, CarSetup setup, CarSetupBasis basis, float top, float h)
        {
            var stock = new CarSetup();
            stock.EnsureGears(basis.GearCount);
            var was = TuneFactsOf(car, spec, stock, basis);
            const float Gap = 8f;
            float cw = (ColW - Gap * (was.Count - 1)) / was.Count;
            var now = new Text[was.Count];
            for (int i = 0; i < was.Count; i++)
            {
                float x = ColL + i * (cw + Gap);
                EvRound(body, "TuneFact", x, top, cw, h, EvCardBg, 8f);
                float pad = (h - 46f) * 0.5f;
                EvLine(was[i].label, 20, x + 10f, top - pad - 1f, cw - 20f, 21f, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, 0.84f);
                now[i] = EvLine(was[i].value + "    was " + was[i].value, 22, x + 10f, top - pad - 21f, cw - 20f, 24f, Color.white, TextAnchor.MiddleLeft, true, null, 0.84f);
            }
            void Draw()
            {
                // What the CAR will do: a setting it has no part for counts as the factory's, as on the way to a race.
                var f = TuneFactsOf(car, spec, CarSetupGate.Sanitize(car, spec), basis);
                for (int i = 0; i < now.Length && i < f.Count; i++)
                {
                    bool same = f[i].value == was[i].value;
                    now[i].text = same ? f[i].value : f[i].value + "    was " + was[i].value;
                    now[i].color = same ? Color.white : MenuKit.Accent;   // changed, not "better"
                }
            }
            Draw();
            tuneFacts = Draw;
        }

        struct TuneFact { public string label, value; }

        /// <summary>What a setup adds up to on this car, one page's worth: the figures the old page printed in
        /// one line, each with its name. Same formulas as CarController.ApplySetup.</summary>
        List<TuneFact> TuneFactsOf(OwnedCar car, CarSpec spec, CarSetup s, CarSetupBasis basis)
        {
            var r = new List<TuneFact>();
            var b = basis;
            float V(SetupParam p) => CarSetupRanges.Of(b, p).Value(s.Get(p));
            void F(string label, string value) => r.Add(new TuneFact { label = label, value = value });
            float mass = Mathf.Max(1f, b.massKg), load = Mathf.Max(1f, b.staticWheelLoad);
            string Kmh(float kmh) => Mathf.RoundToInt(SpeedUnits.FromKmh(kmh)) + " " + PartShop.SpeedUnit;
            var hw = CarTune.HandlingOf(spec.IsRaceCar, spec.IsBuiltToTune, Upgrades.StagesOf(car));
            float grip = 1.25f * CarTune.GripStageMult(hw.tires);

            switch (setupPage)
            {
                case SetupPage.TiresBrakes:
                {
                    // The pressure penalty, exactly as ApplySetup computes it.
                    float nF = (V(SetupParam.TyrePressureFront) - CarSetupRanges.Of(b, SetupParam.TyrePressureFront).def) / CarSetupRanges.PressureDownPsi;
                    float nR = (V(SetupParam.TyrePressureRear) - CarSetupRanges.Of(b, SetupParam.TyrePressureRear).def) / CarSetupRanges.PressureDownPsi;
                    F("FRONT GRIP", (b.tireMuFront * (1f - 0.08f * nF * nF) * grip).ToString("0.00") + " G");
                    F("REAR GRIP", (b.tireMuRear * (1f - 0.08f * nR * nR) * grip).ToString("0.00") + " G");
                    F("STOPS AT", (b.brakeDemandG * V(SetupParam.BrakePressure)).ToString("0.00") + " G");
                    int front = Mathf.RoundToInt(V(SetupParam.BrakeBalance) * 100f);
                    F("BRAKES, FRONT / REAR", front + " / " + (100 - front) + " %");
                    break;
                }
                case SetupPage.Alignment:
                {
                    // Past the angle the front tires saturate at, more lock is dead travel.
                    float lock0 = V(SetupParam.SteerLock);
                    float lockHi = Mathf.Lerp(lock0, b.maxSteerHighSpeedDeg, Mathf.Clamp01(30f / 55f));
                    float sat = 1.25f * b.tireMuFront * load / Mathf.Max(1f, b.corneringStiffness * load) * Mathf.Rad2Deg;
                    F("LOCK, PARKED", lock0.ToString("0") + " DEG");
                    F("LOCK AT " + Kmh(108f), lockHi.ToString("0") + " DEG");
                    F("FRONT TIRES GIVE UP AT", sat.ToString("0.0") + " DEG");
                    F("STRAIGHT TO FULL LOCK", (lock0 / Mathf.Max(0.1f, V(SetupParam.SteerRate))).ToString("0.00") + " S");
                    break;
                }
                case SetupPage.Springs:
                {
                    // Ride frequency and damping ratio: how a spring change is read by anyone who tunes for real.
                    float kF = V(SetupParam.SpringFront), kR = V(SetupParam.SpringRear), corner = mass * 0.25f;
                    float zF = V(SetupParam.DamperFront) / (2f * Mathf.Sqrt(Mathf.Max(1f, kF * corner)));
                    float zR = V(SetupParam.DamperRear) / (2f * Mathf.Sqrt(Mathf.Max(1f, kR * corner)));
                    F("BOUNCE, FRONT / REAR", (Mathf.Sqrt(kF / corner) / (2f * Mathf.PI)).ToString("0.00") + " / " + (Mathf.Sqrt(kR / corner) / (2f * Mathf.PI)).ToString("0.00") + " HZ");
                    F("DAMPING, FRONT / REAR", Mathf.RoundToInt(zF * 100f) + " / " + Mathf.RoundToInt(zR * 100f) + " %");
                    // Roll stiffness split: springs and bars together, the balance the bars are bought for.
                    float rF = kF + 2f * V(SetupParam.ArbFront), rR = kR + 2f * V(SetupParam.ArbRear);
                    F("ROLL STIFFNESS, FRONT", Mathf.RoundToInt(100f * rF / Mathf.Max(1f, rF + rR)) + " %");
                    break;
                }
                case SetupPage.Differential:
                {
                    F("DRIVEN WHEELS", spec.drv == "4WD" ? "ALL FOUR" : spec.drv == "FF" ? "FRONT" : "REAR");
                    if (car.welded && !spec.IsBuiltToTune) { F("DIFF", "WELDED: 100% LOCKED"); break; }
                    F("LOCKED, POWER ON", Mathf.RoundToInt(V(SetupParam.DiffAccel) * 100f) + " %");
                    F("LOCKED, POWER OFF", Mathf.RoundToInt(V(SetupParam.DiffDecel) * 100f) + " %");
                    F("PRELOAD, OF 1ST GEAR'S PULL", (100f * V(SetupParam.DiffPreload) / Mathf.Max(1f, b.firstGearForceN)).ToString("0.0") + " %");
                    break;
                }
                case SetupPage.Gearing:
                {
                    var g = TunedRatios(s, b);
                    if (g == null || g.Length == 0) { F("GEARS", "NO DATA"); break; }
                    float circ = 2f * Mathf.PI * b.wheelRadius;
                    float fd = V(SetupParam.FinalDrive);
                    float At(int i) => b.redlineRPM / Mathf.Max(1e-3f, g[i] * fd) * circ / 60f * 3.6f;
                    F("1ST GEAR RUNS TO", Kmh(At(0)));
                    if (g.Length > 2) F("2ND GEAR RUNS TO", Kmh(At(1)));
                    F("TOP GEAR AT THE REDLINE", Kmh(At(g.Length - 1)));
                    F("THE CAR'S TOP SPEED", Kmh(b.topSpeedMps * 3.6f));
                    break;
                }
                default:
                {
                    if (!Upgrades.AeroKitAllowed(spec))   // (the handling model's own number stood here: 1,287 lb of downforce on a stock Civic)
                    {
                        F("WINGS", "NONE");
                        F("WHO CAN SET IT", "RACE CARS ONLY");
                        break;
                    }
                    float frac = V(SetupParam.AeroLevel);
                    F("AT " + Kmh(b.topSpeedMps * 3.6f), Upgrades.WeightText(Mathf.RoundToInt(frac * mass)).ToUpperInvariant() + " OF DOWNFORCE");
                    F("OF THE CAR'S WEIGHT", Mathf.RoundToInt(frac * 100f) + " %");
                    F("ON THE FRONT", Mathf.RoundToInt(V(SetupParam.AeroBalance) * 100f) + " %");
                    break;
                }
            }
            return r;
        }

        // ---------------- the foot ----------------

        /// <summary>What the setting in hand does and what less and more of it buy; DEFAULT, CANCEL, OK.</summary>
        void TuneFoot(OwnedCar car, CarSpec spec, CarSetup setup, CarSetupBasis basis, float top, float h)
        {
            float bw = Mathf.Clamp(ColW * 0.125f, 118f, 150f);
            const float Gap = 8f;
            float hw = ColW - 3f * (bw + Gap) - 4f;
            EvRound(body, "TuneHelp", ColL, top, hw, h, EvCardBg, 10f);
            var head = EvLine("8", 20, ColL + 14f, top - 3f, hw - 28f, 22f, MenuKit.Accent, TextAnchor.MiddleLeft, true, null, PsSq);
            var text = MenuKit.Para(body, "8", 20, new Vector2(0.5f, 1f), new Vector2(ColL + 14f, top - 24f), out _, TextAnchor.UpperLeft, Color.white, hw - 28f);
            text.rectTransform.sizeDelta = new Vector2(hw - 28f, h - 24f);
            text.gameObject.name = "TuneHelpText";
            tuneHelp = () =>
            {
                CarSetupTable.EndLabels(setupSel, out string low, out string high);
                head.text = Glyphs.Safe(TuneRowName(setupSel) + "    -  " + low.ToUpperInvariant() + "      +  " + high.ToUpperInvariant());
                text.text = CarSetupTable.Help(setupSel);
            };
            tuneHelp();

            float x = ColR - 3f * bw - 2f * Gap, by = top - (h - 58f) * 0.5f;
            bool any = false;
            foreach (var p in CarSetupTable.Page(setupPage)) if (CarSetupGate.Unlocked(car, spec, p)) any = true;
            TuneFootButton("DEFAULT", x, by, bw, any ? (UnityEngine.Events.UnityAction)(() =>
            {
                foreach (var p in CarSetupTable.Page(setupPage)) setup.Set(p, 0f);
                SetupTouched();
                Rebuild();
                Toast(TunePageNames[(int)setupPage].ToLowerInvariant() + ": back to factory");
            }) : null, EvPill, Color.white);
            TuneFootButton("CANCEL", x + bw + Gap, by, bw, () =>
            {
                bool changed = TuneChanged(car);
                if (changed) { car.setup = tuneSnap.Clone(); SetupTouched(); }
                TuneLeave();
                Toast(changed ? "changes undone" : "nothing changed");
            }, EvPill, Color.white);
            TuneFootButton("OK", x + 2f * (bw + Gap), by, bw, () =>
            {
                bool changed = TuneChanged(car);
                TuneLeave();
                Toast(changed ? "setup saved: it is on the car for the next drive" : "nothing changed");
            }, MenuKit.Accent, PsInk);
        }

        void TuneFootButton(string cap, float x, float y, float w, UnityEngine.Events.UnityAction act, Color bg, Color ink)
        {
            var b = PsButton("tune_" + cap, x, y, w, 58f, 29f, act != null ? bg : MenuKit.BtnBgDisabled, act);
            EvLine(cap, 24, 10f - w * 0.5f, 0f, w - 20f, 58f, act != null ? ink : PsGrey, TextAnchor.MiddleCenter, true, b.transform, PsSq);
        }

        bool TuneChanged(OwnedCar car)
        {
            if (tuneSnap == null || car.setup == null) return false;
            for (int i = 0; i < CarSetupTable.Count; i++)
                if (Mathf.Abs(car.setup.Get((SetupParam)i) - tuneSnap.Get((SetupParam)i)) > 1e-4f) return true;
            return false;
        }

        void TuneLeave()
        {
            tuneSnap = null;
            FlushSetup();
            tab = "tune";
            Rebuild();
        }
    }
}
