using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// ONE PAGE FOR THE ENGINE ("enginepaths", behind the ENGINE tile of the parts shop; owner, 2026-12-30, on his R34:
    /// "Engine buildings should show multiple paths to peak power (Natural Aspirated, Turbo, and Supercharged (if
    /// possible))"). What the engine makes now over the top, and the three ways beside each other: the power fully built with
    /// its curve over today's, all three on one scale; what it costs from here by your own hands and at the shop, and the days;
    /// how it drives; what it closes; what the way back costs. A press opens the stages of that way (LifeHomeScreen.PartPage.cs),
    /// where they are bought as they always were.
    ///
    /// A way that is not offered for this engine stands there too, dark, with the reason. The numbers: <see cref="EnginePaths"/>.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The way whose stages are being looked at: the blower's are the NA ladder's with the blower before them.</summary>
        EnginePaths.Path engineWay;

        static string EpKey(EnginePaths.Path p) => p == EnginePaths.Path.Natural ? "way_natural" : p == EnginePaths.Path.Turbo ? "way_turbo" : "way_blower";

        void BuildEnginePaths()
        {
            var car = GarageCar;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            var spec = CarCatalog.Get(car);
            if (spec == null || spec.IsBuiltToTune) { tab = "tune"; Rebuild(); return; }
            partRevertArmed = false;
            partGroup = PartShop.Group.Engine;
            var rows = EnginePaths.For(S, car, spec);

            float y = PsTitle("engine", "ENGINE", "PARTS  >", car, true);
            bool tall = y - PsFloor > 440f;
            y = EpStrip(car, spec, rows, y, tall);

            // One scale for the three: a taller curve is more power, not a closer look.
            var now = EnginePaths.CurveNow(car, spec);
            float most = 1f, lo = float.MaxValue, hi = 0f;
            void Span(Vector2[] c)
            {
                if (c == null) return;
                foreach (var v in c) { most = Mathf.Max(most, v.y); lo = Mathf.Min(lo, v.x); hi = Mathf.Max(hi, v.x); }
            }
            Span(now);
            foreach (var r in rows) Span(r.curve);

            const float Gap = 10f;
            float w = (ColW - 6f - Gap * 2f) / 3f, h = y - PsFloor - 3f;
            for (int i = 0; i < rows.Count; i++) EpCard(car, spec, rows[i], now, lo, hi, most, ColL + 3f + i * (w + Gap), y - 1f, w, h, tall);
        }

        /// <summary>The engine as it is today, and what the two lines of the charts are.</summary>
        float EpStrip(OwnedCar car, CarSpec spec, List<EnginePaths.Row> rows, float y, bool tall)
        {
            float h = tall ? 64f : 38f;
            EvRound(body, "EngineNow", ColL, y, ColW, h, EvCardBg, 10f);
            EnginePaths.Now(car, spec, out int hp, out int nm);
            int stage = Upgrades.GetStage(car, Upgrades.Kind.Power);
            string word = Dyno.EngineWord(spec, car.turbo && stage > 0, car.supercharged);   // (a kit that is booked is not on it yet)
            int cut = word.IndexOf(',');
            if (cut > 0) word = word.Substring(0, cut);
            word += stage > 0 ? ", STAGE " + stage : ", STOCK";
            // (owner, slide 9: the compression is what decides between the builds, so it is said here)
            int high = PartShop.HighComp(S, car, now: true);
            string comp = car.pistons > 0 ? "LOW-COMPRESSION PISTONS ARE IN IT" : high >= 4 ? "VERY HIGH COMPRESSION" : high > 0 ? "HIGH COMPRESSION" : "";
            float x = ColL + 14f, top = y - 3f;
            EvLine("NOW", 20, x, top, 52f, 32f, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, PsSq);
            x += 52f;
            string power = hp + " HP", pull = Upgrades.TorqueIn(nm) + " " + Upgrades.TorqueUnit.ToUpperInvariant();
            float pw = EvTextW(power, 28, true) * PsSq + 6f, tw = EvTextW(pull, 24, true) * PsSq + 6f;
            EvLine(power, 28, x, top, pw, 32f, Color.white, TextAnchor.MiddleLeft, true, null, PsSq);
            EvLine(pull, 24, x + pw + 14f, top, tw, 32f, Color.white, TextAnchor.MiddleLeft, true, null, PsSq);
            x += pw + tw + 32f;

            // the key of the charts, from the right
            float r = ColR - 14f;
            void Key(string text, Color c)
            {
                float kw = EvTextW(text, 20, false) * PsSq + 6f;
                EvLine(text, 20, r - kw, top, kw, 32f, Color.white, TextAnchor.MiddleLeft, false, null, PsSq);
                EvRound(body, "Key", r - kw - 34f, top - 14f, 26f, 4f, c, 2f);
                r -= kw + 52f;
            }
            Key("FULLY BUILT", MenuKit.Accent);
            Key("NOW", PsGrey);
            const string Of = "HP BY RPM:";
            float ow = EvTextW(Of, 20, false) * PsSq + 6f;
            EvLine(Of, 20, r + 6f - ow, top, ow, 32f, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, PsSq);
            r -= ow + 12f;
            comp = Upgrades.PartWords(spec, comp);
            if (comp != "" && r - x > 60f) word = EvFit(r - x, 20, false, word + ", " + comp, tall ? word : comp, tall ? word : car.pistons > 0 ? Upgrades.PartWords(spec, "LOW-COMPRESSION PISTONS") : comp);
            if (r - x > 60f) EvLine(word, 20, x, top, r - x, 32f, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, PsSq);
            if (tall)
                EvLine(Upgrades.PartWords(spec, car.pistons > 0 ? "Low-compression pistons are in it: it takes all the boost a turbo or a blower gives. Back to stock takes them out as well."
                     : high > 0 && spec.NoBlower != null ? "It runs without its turbo. Back to stock puts the turbo back on, and the parts sell for half."
                     : high > 0 ? "This engine has " + (high >= 4 ? "very high" : "high") + " compression: a turbo or a blower gives it only a little, until low-compression pistons are in it."
                     : spec.Factory.IsTurbo && spec.ThreeWays ? "It came with a turbo. The first part you fit chooses its way. Back to stock puts the turbo back on, and the parts sell for half."
                     : spec.CanFitTurboKit ? "One engine, one way: the first part you fit chooses it. Back to stock opens the others again, and the parts sell for half."
                                           : "It came from the factory with its " + (spec.IsTurbo ? "turbo" : "blower") + ". Each stage is built on the one before it."),
                    20, ColL + 14f, y - 36f, ColW - 28f, 24f, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, PsSq);
            return y - h - 8f;
        }

        /// <summary>How the engine stands to this way, in a line and its colour.</summary>
        string EpState(OwnedCar car, CarSpec spec, EnginePaths.Row r, out Color ink)
        {
            ink = PsGrey;
            if (r.never != null) return r.path == EnginePaths.Path.Blower && spec.NoBlower != null ? "NOT FOR THIS ENGINE" : "NOT OFFERED YET";
            int fitted = Upgrades.GetStage(car, Upgrades.Kind.Power);
            if (r.shut)
            {
                ink = MenuKit.Accent;
                if (r.fan != null) return "CLOSED: A BLOWER IS BOOKED";
                if (r.path != EnginePaths.Path.Turbo && spec.Factory.IsTurbo) return fitted > 0 ? "CLOSED: ITS TURBO IS BUILT UP" : "CLOSED: A TURBO STAGE IS BOOKED";
                return car.turbo ? fitted > 0 ? "CLOSED: A TURBO KIT IS ON" : "CLOSED: A TURBO KIT IS BOOKED" : car.supercharged ? "CLOSED: A BLOWER IS ON" : fitted > 0 ? "CLOSED: AN NA BUILD IS ON" : "CLOSED: AN NA STAGE IS BOOKED";
            }
            if (r.coming > 0)
            {
                ink = MenuKit.Good;
                var job = Upgrades.PendingFor(S, car, Upgrades.Kind.Power);
                return "STAGE " + r.coming + " READY " + CarWhere.WhenLabel(S, job.readyDay, job.readySlot).ToUpperInvariant();
            }
            if (r.path == EnginePaths.Path.Blower && r.fan != null)
            {
                ink = MenuKit.Good;
                return "BLOWER READY " + CarWhere.WhenLabel(S, r.fan.readyDay, r.fan.readySlot).ToUpperInvariant();
            }
            string stage = r.stage >= Upgrades.MaxStage ? "FULLY BUILT" : "STAGE " + r.stage + " OF " + Upgrades.MaxStage;
            ink = MenuKit.Accent;
            if (!spec.ThreeWays) return (spec.IsTurbo ? "FACTORY TURBO, " : "FACTORY BLOWER, ") + (r.stage > 0 ? stage : "STOCK");
            if (r.here) return r.path != EnginePaths.Path.Blower ? "YOURS: " + stage : r.Done ? "YOURS: FULLY BUILT" : r.stage > 0 ? "YOURS: BLOWER + STAGE " + r.stage : "YOURS: THE BLOWER IS ON";
            if (r.path == EnginePaths.Path.Turbo && spec.Factory.IsTurbo) return "YOURS: FACTORY TURBO, STOCK";
            ink = MenuKit.Good;
            if (r.path == EnginePaths.Path.Natural && car.supercharged) return "OPEN UNDER YOUR BLOWER";
            if (r.path == EnginePaths.Path.Turbo && fitted > 0) return Upgrades.NaUnder(car) > 0 ? "OPEN: GOES ON YOUR NA BUILD" : "OPEN: YOUR NA PARTS COME OFF";
            return r.path == EnginePaths.Path.Blower && fitted > 0 ? "OPEN: GOES ON YOUR NA BUILD" : "OPEN";
        }

        /// <summary>What the way back costs, or pays now.</summary>
        string EpBack(OwnedCar car, CarSpec spec, EnginePaths.Row r)
        {
            if (r.back < 0) return "NO WAY BACK: ITS STAGES STAY ON";
            int pays = Upgrades.RevertRefund(S, car, spec);
            bool booked = Upgrades.PendingFor(S, car, Upgrades.Kind.Power) != null || r.fan != null;   // (no way back while the engine is being worked on)
            if (r.shut) return booked ? "BACK TO STOCK: AFTER THAT JOB" : "BACK TO STOCK FIRST: PAYS " + MenuKit.Money(pays);
            return pays > 0 && !booked && (r.here || car.supercharged) ? "BACK TO STOCK NOW PAYS " + MenuKit.Money(pays) + ", HALF THE PARTS"
                                                            : "GOING BACK LOSES HALF THE PARTS: " + MenuKit.Money(r.back);
        }

        void EpCard(OwnedCar car, CarSpec spec, EnginePaths.Row r, Vector2[] now, float lo, float hi, float most, float x, float y, float w, float h, bool tall)
        {
            bool can = r.never == null;
            Transform p;
            if (can)
            {
                if (r.here || !spec.ThreeWays || r.path == EnginePaths.Path.Turbo && spec.Factory.IsTurbo && !r.shut) EvRound(body, "WayEdge", x - 3f, y + 3f, w + 6f, h + 6f, MenuKit.Accent, 15f);
                p = PsButton(EpKey(r.path), x, y, w, h, 12f, PsCard, () => OpenEngineWay(r)).transform;
            }
            else p = EvRound(body, "WayNever", x, y, w, h, PsBox, 12f).transform;
            float X(float fromLeft) => fromLeft - w * 0.5f;
            const float Pad = 12f;
            float iw = w - Pad * 2f, ty = -7f;
            Color name = can ? Color.white : PsGrey;
            PsIcon(p, r.icon, X(Pad), ty - 1f, 26f, can ? MenuKit.Accent : PsSlot);
            EvLine(r.name, 24, X(Pad + 34f), ty, iw - 34f, 28f, name, TextAnchor.MiddleLeft, true, p, PsSq);
            ty -= 28f;
            string state = EpState(car, spec, r, out Color ink);
            EvLine(state, 20, X(Pad), ty, iw, 23f, ink, TextAnchor.MiddleLeft, true, p, 0.84f);
            ty -= 24f;
            if (!can)
            {
                float size = Mathf.Min(74f, h * 0.2f);
                PsIcon(p, "lock", X((w - size) * 0.5f), -(h * 0.42f - size), size, PsSlot);
                var why = MenuKit.Para(p, r.never, 22, new Vector2(0.5f, 1f), new Vector2(X(Pad), -(h * 0.42f) - 14f), out _, TextAnchor.UpperLeft, MenuKit.Dim, iw);
                why.gameObject.name = "WayWhy";
                return;
            }

            // ---- fully built: the two figures, and the curve over today's ----
            string unit = Upgrades.TorqueUnit.ToUpperInvariant(), full = r.hp + " HP  ·  " + Upgrades.TorqueIn(r.nm) + " " + unit;
            if (tall)
            {
                EvLine("FULLY BUILT, " + r.hpRpm.ToString("N0") + " RPM", 20, X(Pad), ty, iw, 22f, MenuKit.Dim, TextAnchor.MiddleLeft, false, p, 0.84f);
                ty -= 21f;
                EvLine(full, 28, X(Pad), ty, iw, 32f, Color.white, TextAnchor.MiddleLeft, true, p, PsSq);
                ty -= 34f;
            }
            else
            {
                float fw = Mathf.Min(iw, EvTextW(full, 26, true) * PsSq + 6f), rest = iw - fw - 10f;
                EvLine(full, 26, X(Pad), ty, fw, 28f, Color.white, TextAnchor.MiddleLeft, true, p, PsSq);
                if (rest > 70f) EvLine("FULLY BUILT", 20, X(Pad + fw + 10f), ty, rest, 28f, MenuKit.Dim, TextAnchor.MiddleRight, false, p, 0.84f);
                ty -= 28f;
            }

            const float Foot = 32f, Row = 22f, Cell = 46f;
            float under = 8f + Foot + 5f + Row * 4f + 2f + Cell + 5f, ch = h + ty - under;
            EpChart(p, X(Pad), ty, iw, ch, now, r.curve, lo, hi, most);
            ty -= ch + 5f;

            // ---- what it costs from here ----
            float cw = (iw - 6f) * 0.5f;
            void Price(float at, float pw, string label, string value, Color c, Color lab)
            {
                EvRound(p, "WayPrice", X(at), ty, pw, Cell, PsBox, 7f);
                EvLine(label, 20, X(at + 9f), ty - 2f, pw - 18f, 21f, lab, TextAnchor.MiddleLeft, false, p, 0.84f);
                EvLine(value, 24, X(at + 9f), ty - 21f, pw - 18f, 24f, c, TextAnchor.MiddleLeft, true, p, PsSq);
            }
            bool skilled = S.mechSkill >= r.skill;
            if (r.diy == 0) Price(Pad, iw, r.coming > 0 ? "THE LAST STAGE IS PAID FOR" : "EVERY STAGE IS ON", "NOTHING LEFT TO BUY", MenuKit.Good, MenuKit.Dim);
            else
            {
                Price(Pad, cw, "YOURSELF, SKILL " + r.skill, MenuKit.Money(r.diy), skilled ? MenuKit.Good : Color.white, skilled ? MenuKit.Dim : MenuKit.Bad);
                Price(Pad + cw + 6f, cw, "THE SHOP", MenuKit.Money(r.shop), MenuKit.Good, MenuKit.Dim);
            }
            ty -= Cell + 2f;
            string jobs = r.jobs == 0 && r.blowerPrice == 0 ? r.stage + " OF " + Upgrades.MaxStage + " STAGES ARE ON"
                        : (r.pistonPrice > 0 ? Upgrades.PartWords(spec, "PISTONS + ") : "") + (r.blowerPrice > 0 ? r.jobs > 0 ? "BLOWER + " : "THE BLOWER, " : "") + (r.jobs == 0 ? "" : r.stage + r.coming > 0 ? r.jobs + (r.jobs == 1 ? " STAGE LEFT, " : " STAGES LEFT, ") : r.jobs + " STAGES, ") + r.days + " DAYS";
            void Say(string s, Color c, bool bold)
            {
                EvLine(s, 20, X(Pad), ty, iw, Row, c, TextAnchor.MiddleLeft, bold, p, 0.84f);
                ty -= Row;
            }
            Say(jobs, Color.white, false);
            Say(r.drive, r.most ? MenuKit.Good : Color.white, false);
            Say(r.closes, MenuKit.Dim, false);
            Say(EpBack(car, spec, r), MenuKit.Dim, false);

            float ft = -(h - Foot - 8f);
            EvRound(p, "WayFoot", X(8f), ft, w - 16f, Foot, PsInk, 9f);
            const string Go = "SEE ITS STAGES";
            float gw = EvTextW(Go, 22, true) * PsSq + 6f;
            EvLine(Go, 22, X((w - gw - 26f) * 0.5f), ft, gw, Foot, MenuKit.Accent, TextAnchor.MiddleLeft, true, p, PsSq);
            PsIcon(p, "arrow", X((w - gw - 26f) * 0.5f + gw + 6f), ft - 6f, 20f, MenuKit.Accent);
        }

        /// <summary>The small chart: the scale at the left, the revs under it, today's line in grey and the full build's in amber.</summary>
        void EpChart(Transform p, float left, float top, float w, float h, Vector2[] now, Vector2[] built, float lo, float hi, float most)
        {
            const float Gutter = 38f, Under = 21f;
            var at = new Rect(Gutter, 4f, w - Gutter - 4f, h - Under - 4f);
            float step = 1000f, roof = most * 1.06f;
            foreach (float s in new[] { 20f, 25f, 50f, 100f, 200f, 250f, 500f }) if (at.height * s / roof >= 26f) { step = s; break; }
            var g = EnginePathChart.Into(p, left, top, w, h, at, lo, hi, roof, step, now, built, PsGrey, MenuKit.Accent, PsCard);
            for (float v = step; v < roof; v += step)
                EvLine(Mathf.RoundToInt(v).ToString(), 20, left, top + g.Y(v) + 11f, Gutter - 7f, 22f, MenuKit.Dim, TextAnchor.MiddleRight, false, p, 0.84f);
            for (int k = Mathf.CeilToInt(lo / 1000f); k * 1000f <= hi; k++)
            {
                if (k % 2 != 0) continue;
                float cx = left + g.X(k * 1000f), half = 26f;
                cx = Mathf.Clamp(cx, left + Gutter * 0.5f + half, left + w - half);
                EvLine((k * 1000).ToString("N0"), 20, cx - half, top - h + Under - 1f, half * 2f, Under, MenuKit.Dim, TextAnchor.MiddleCenter, false, p, 0.84f);
            }
        }

        void OpenEngineWay(EnginePaths.Row r)
        {
            engineWay = r.path;
            var line = PartShop.Find(r.line);
            // The blower is on: what is left of its way is the NA ladder.
            if (r.path == EnginePaths.Path.Blower && GarageCar != null && GarageCar.supercharged) line = PartShop.Find("engine_na");
            if (line != null) OpenPartLine(line);
        }

        /// <summary>Is this line drawn with the blower before its stages?</summary>
        bool EpWithBlower(OwnedCar car, CarSpec spec, PartShop.Line line) =>
            spec.CanFitTurboKit && spec.NoBlower == null && !car.turbo && (line.mod == Upgrades.Mod.Supercharger || line.mod == Upgrades.Mod.LowPistons && WorkOrder.Picked(car, PartShop.Find("turbo_kit")) == 0 || line.key == "engine_na" && (car.supercharged || engineWay == EnginePaths.Path.Blower));
    }

    /// <summary>The chart on an engine's way: two lines on one scale, a dot at the peak. Its words are the page's.</summary>
    public sealed class EnginePathChart : MaskableGraphic
    {
        Rect at;
        float lo, hi, roof, step;
        Vector2[] now, built;
        Color nowInk, builtInk, ground;

        /// <summary>In the chart's own units, from its top left corner, down is negative.</summary>
        public float X(float rpm) => at.x + at.width * Mathf.InverseLerp(lo, hi, rpm);
        public float Y(float hp) => -(at.y + at.height * (1f - hp / roof));

        public static EnginePathChart Into(Transform p, float left, float top, float w, float h, Rect at, float lo, float hi, float roof, float step,
                                           Vector2[] now, Vector2[] built, Color nowInk, Color builtInk, Color ground)
        {
            var go = new GameObject("EnginePathChart", typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(p, false);
            var g = go.AddComponent<EnginePathChart>();
            g.raycastTarget = false;
            var rt = g.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(left, top);
            rt.sizeDelta = new Vector2(w, h);
            g.at = at; g.lo = lo; g.hi = hi; g.roof = roof; g.step = step;
            g.now = now; g.built = built; g.nowInk = nowInk; g.builtInk = builtInk; g.ground = ground;
            g.SetVerticesDirty();
            return g;
        }

        Vector2[] Line(Vector2[] c)
        {
            var r = new Vector2[c.Length];
            for (int i = 0; i < c.Length; i++) r[i] = new Vector2(X(c[i].x), Y(c[i].y));
            return r;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var grid = new Color(1f, 1f, 1f, 0.10f);
            for (float v = step; v < roof; v += step) DynoChart.Strip(vh, new[] { new Vector2(at.x, Y(v)), new Vector2(at.xMax, Y(v)) }, 1.2f, grid);
            DynoChart.Strip(vh, new[] { new Vector2(at.x, Y(0f)), new Vector2(at.xMax, Y(0f)) }, 1.6f, new Color(1f, 1f, 1f, 0.35f));
            if (now != null && now.Length > 1) DynoChart.Strip(vh, Line(now), 2.4f, nowInk);
            if (built == null || built.Length < 2) return;
            DynoChart.Strip(vh, Line(built), 2.8f, builtInk);
            var top = built[0];
            foreach (var v in built) if (v.y > top.y) top = v;
            var dot = new Vector2(X(top.x), Y(top.y));
            DynoChart.Disc(vh, dot, 6.5f, ground);
            DynoChart.Disc(vh, dot, 4.5f, builtInk);
        }
    }
}
