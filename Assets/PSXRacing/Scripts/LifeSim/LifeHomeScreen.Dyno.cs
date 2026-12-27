using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE DYNO'S PAPER TRAIL AT HOME (owner, 2026-12-26: "give printouts of charts or data to be stored on CD/PC"; the numbers
    /// and rules are in <see cref="Dyno"/>): the folder DYNO RUNS on the computer, where any two runs of a car lie over each
    /// other; the discs burned from it; and the sheet of paper, the same on the printer, in the printed pages and in a window.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The car whose runs are listed, the disc they are read from ("" = the computer), and the page of the list.</summary>
        string dynoCar = "", dynoDisc = "";
        int dynoPage;
        bool dynoBin;
        /// <summary>The runs picked, the one picked last at the end: one or two.</summary>
        readonly List<string> dynoPick = new List<string>();

        static DynoChart.Look DynoScreen => PcNight
            ? new DynoChart.Look { ground = PcField, ink = PcInk, soft = PcDim, grid = new Color(0.24f, 0.25f, 0.29f), run = new Color[] { new Color32(0x6f, 0xa4, 0xff, 255), new Color32(0xff, 0x6b, 0x6b, 255) } }
            : new DynoChart.Look { ground = PcField, ink = PcInk, soft = PcDim, grid = new Color(0.86f, 0.86f, 0.87f), run = DynoChart.Paper.run };

        /// <summary>B / ESC with a disc open: back to the computer's own runs, not out of the folder.</summary>
        bool DynoBack()
        {
            if (dynoDisc == "" || pcView != "win" || pcWinKey != "dyno") return false;
            DynoRead("");
            Rebuild();
            return true;
        }

        /// <summary>The folder reads another place: a disc, or ("") the computer.</summary>
        void DynoRead(string disc)
        {
            dynoDisc = disc;
            dynoCar = "";
            dynoPage = 0;
            dynoBin = false;
            dynoPick.Clear();
        }

        DynoDisc DynoDiscNow => dynoDisc == "" || S.dynoDiscs == null ? null : S.dynoDiscs.Find(d => d != null && d.id == dynoDisc);

        // =================== the folder ===================

        void BuildDynoRuns()
        {
            PcBox(out float left, out float w, out float top, out float h);
            var disc = DynoDiscNow;
            if (disc == null) dynoDisc = "";
            var all = disc != null ? disc.runs : Dyno.RunsOf(S, null);

            // the cars that have runs, the one driven now first
            var cars = new List<string>();
            if (disc == null && S.ActiveCar != null && all.Exists(r => r.carId == S.ActiveCar.id)) cars.Add(S.ActiveCar.id);
            for (int i = all.Count - 1; i >= 0; i--) if (!cars.Contains(all[i].carId)) cars.Add(all[i].carId);
            if (!cars.Contains(dynoCar)) { dynoCar = cars.Count > 0 ? cars[0] : ""; dynoPage = 0; dynoPick.Clear(); }
            var runs = all.FindAll(r => r.carId == dynoCar);
            dynoPick.RemoveAll(id => !runs.Exists(r => r.id == id));
            if (dynoPick.Count == 0 && runs.Count > 0)   // the last one, over the one before it
            {
                if (runs.Count > 1) dynoPick.Add(runs[runs.Count - 2].id);
                dynoPick.Add(runs[runs.Count - 1].id);
            }
            var shown = runs.FindAll(r => dynoPick.Contains(r.id));   // in the order they were made: 1 is the older one

            string title = "Dyno Runs" + (disc != null ? ", CD of " + Dyno.DayWord(disc.day) : "") + (runs.Count > 0 ? ", " + runs[runs.Count - 1].car : "");
            float y = PcDeskFrame(title, left, top, w, h, pcCompact ? 28f : 32f);
            float x = left + 12f, cw = w - 24f, foot = top - h + 12f;
            if (runs.Count == 0)
            {
                PcPara("No runs on the computer yet.", 20, x, ref y, cw, PcInk, bold: true);
                PcPara("The dyno shop puts a file of every run here. Lay two runs of a car over each other, print them, or burn them to a CD.", 20, x, ref y, cw, PcInk);
                if (ShopTalk.On) DynoHowTo(ref y, x, cw);   // LifeHomeScreen.DynoShop.cs
                if (S.dynoDiscs != null && S.dynoDiscs.Count > 0)
                {
                    PcButton("CDS (" + S.dynoDiscs.Count + ")", x, y - 4f, 190f, 38f, () => PcOpenOwn("cds")).gameObject.name = "Btn_dyno_cds";
                    y -= 46f;
                }
                PcFrameEnd(y - 10f);
                return;
            }

            // ---- the files ----
            const float G = 12f;
            float lw = Mathf.Floor(Mathf.Clamp(cw * 0.35f, 300f, 400f)), rx = x + lw + G, rw = cw - lw - G;
            float bh = pcCompact ? 38f : 42f, rowH = pcCompact ? 46f : 50f, ly = y;
            // the discs burned here (they lie on the desk as well, on the modelled PC)
            int cds = disc == null && S.dynoDiscs != null ? S.dynoDiscs.Count : 0;
            float cdW = cds > 0 ? 104f : 0f, headW = lw - (cds > 0 ? cdW + 6f : 0f);
            if (cds > 0) PcButton("CDS (" + cds + ")", x + lw - cdW, ly, cdW, 34f, () => PcOpenOwn("cds")).gameObject.name = "Btn_dyno_cds";
            if (cars.Count > 1)
            {
                PcButton("NEXT CAR, " + (cars.IndexOf(dynoCar) + 1) + " OF " + cars.Count, x, ly, headW, 34f, () =>
                {
                    dynoCar = cars[(cars.IndexOf(dynoCar) + 1) % cars.Count];
                    dynoPage = 0; dynoBin = false; dynoPick.Clear();
                    focusAfterRebuild = "dyno_car";
                    Rebuild();
                }).gameObject.name = "Btn_dyno_car";
                ly -= 40f;
            }
            else
            {
                float line = cds > 0 ? 34f : 28f;
                FitNoCut(PcText(runs.Count < 2 ? "One run so far" : cds > 0 ? "Pick one or two" : "Pick one or two runs", 20, x, ly, headW, line, PcInk, bold: true), headW);
                ly -= cds > 0 ? 40f : 30f;
            }

            float buttons = foot + 2f * bh + 6f;
            float boxH = ly - buttons - 8f;
            var box = PcRect(body, "DynoBox", x, ly, lw, boxH, PcField);
            int fit = FootPages(runs.Count, boxH, rowH, ref dynoPage, out int pages);
            for (int i = 0; i < fit && dynoPage * fit + i < runs.Count; i++)
            {
                var r = runs[runs.Count - 1 - (dynoPage * fit + i)];   // the newest first
                DynoRow(r, shown.IndexOf(r), x + 2f, ly - 2f - i * rowH, lw - 4f, rowH, i % 2 == 1);
            }
            if (pages > 1) FootTurn(x, buttons + 8f, lw, dynoPage, pages, p => { dynoPage = p; dynoBin = false; });
            PcBevel(box, false);

            // ---- what to do with them ----
            float half = (lw - 6f) * 0.5f, left40 = Mathf.Floor(lw * 0.36f);
            var two = shown;
            PcButton(two.Count > 1 ? "PRINT BOTH ON ONE SHEET" : "PRINT", x, buttons, lw, bh, () =>
            {
                var p = Dyno.Sheet(S, two);
                AddPrint(p);
                LifeSimManager.Save();
                PcOpenSheet(p);
                Toast("PRINTED: IT IS WITH YOUR PRINTED PAGES");
            }).gameObject.name = "Btn_dyno_print";
            if (disc == null)
            {
                PcButton("BURN TO CD", x, foot + bh, half, bh, () =>
                {
                    var d = Dyno.Burn(S, two, out string why);
                    if (d != null) LifeSimManager.Save();
                    focusAfterRebuild = "dyno_burn";
                    Rebuild();
                    Toast(d != null ? "BURNED TO CD. IT IS ON YOUR DESK." : why);
                }).gameObject.name = "Btn_dyno_burn";
                PcButton(dynoBin ? "SURE?" : "DELETE", x + half + 6f, foot + bh, half, bh, () =>
                {
                    if (!dynoBin) { dynoBin = true; focusAfterRebuild = "dyno_delete"; Rebuild(); return; }
                    dynoBin = false;
                    foreach (var r in two) S.dynoRuns.Remove(r);
                    LifeSimManager.Save();
                    dynoPick.Clear();
                    Rebuild();
                    Toast(two.Count > 1 ? "BOTH RUNS ARE GONE" : "THE RUN IS GONE");
                }, 20, dynoBin ? new Color(1f, 0.55f, 0.45f, 1f) : (Color?)null, dynoBin ? PcOnBright : (Color?)null).gameObject.name = "Btn_dyno_delete";
            }
            else
            {
                PcButton("EJECT", x, foot + bh, left40, bh, () => { DynoRead(""); Rebuild(); }).gameObject.name = "Btn_dyno_eject";
                PcButton(dynoBin ? "SURE?" : "THROW AWAY", x + left40 + 6f, foot + bh, lw - left40 - 6f, bh, () =>
                {
                    if (!dynoBin) { dynoBin = true; focusAfterRebuild = "dyno_throw"; Rebuild(); return; }
                    S.dynoDiscs.Remove(disc);
                    LifeSimManager.Save();
                    DynoRead("");
                    Rebuild();
                    Toast("THE CD IS IN THE TRASH");
                }, 20, dynoBin ? new Color(1f, 0.55f, 0.45f, 1f) : (Color?)null, dynoBin ? PcOnBright : (Color?)null).gameObject.name = "Btn_dyno_throw";
            }

            // ---- the chart, and the numbers under it ----
            float th = DynoTableH(shown.Count), ch = y - foot - th - 8f;
            var plot = PcRect(body, "DynoPlot", rx, y, rw, ch, PcField);
            var look = DynoScreen;
            var inner = PcRect(body, "DynoInner", rx + 6f, y - 4f, rw - 12f, ch - 8f, PcField);
            DynoChart.Into(inner, (s, size, wx, wy, ww, wh, c, a, bold) => PcText(s, size, wx, wy, ww, wh, c, a, bold), rx + 6f, y - 4f, rw - 12f, ch - 8f, shown, look);
            PcBevel(plot, false);
            DynoTable(shown, look, rx, foot + th, rw, th);
        }

        /// <summary>A run in the list: its number on the chart in its color, its name and day, what it made.</summary>
        void DynoRow(DynoRun r, int at, float x, float y, float w, float h, bool alt)
        {
            bool sel = at >= 0;
            var b = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(x, w), y), new Vector2(w, h), () =>
            {
                if (sel) { if (dynoPick.Count > 1) dynoPick.Remove(r.id); }
                else { if (dynoPick.Count > 1) dynoPick.RemoveAt(0); dynoPick.Add(r.id); }
                dynoBin = false;
                focusAfterRebuild = "dyno_" + r.id;
                Rebuild();
            }, 20, sel ? PcNavy : alt ? PcRowAlt : PcNight ? PcFace : PcField);
            b.gameObject.name = "Btn_dyno_" + r.id;
            var edge = b.transform.Find("Edge");
            if (edge != null) edge.gameObject.SetActive(false);
            Color ink = sel ? Color.white : PcInk, dim = sel ? Color.white : PcDim;
            float l = -w * 0.5f, half = h * 0.5f, box = 26f, tx = l + box + 18f, tw = w - box - 26f;
            var tick = PcRect(b.transform, "Tick", l + 8f, -(h - box) * 0.5f, box, box, sel ? DynoScreen.run[at] : PcField);
            PcBevel(tick, false);
            if (sel) PcText((at + 1).ToString(), 20, l + 8f, -(h - box) * 0.5f, box, box, PcNight ? PcOnBright : Color.white, TextAnchor.MiddleCenter, true, b.transform);
            string day = Dyno.DayWord(r.day);
            float dw = Mathf.Ceil(EvTextW(day, 20, false)) + 4f;
            FitNoCut(PcText(r.name, 20, tx, -1f, tw, half, ink, TextAnchor.MiddleLeft, true, b.transform), tw);
            FitNoCut(PcText(r.Hp + " HP, " + r.Lbft + " LB-FT", 20, tx, -half + 1f, tw - dw - 6f, half, dim, TextAnchor.MiddleLeft, false, b.transform), tw - dw - 6f);
            PcText(day, 20, l + w - dw - 6f, -half + 1f, dw, half, dim, TextAnchor.MiddleRight, false, b.transform);
        }

        const float DynoLine = 26f;
        static float DynoTableH(int runs) => DynoLine * (runs > 1 ? 6f : 5f) + 14f;

        /// <summary>The runs at five engine speeds, the difference, and what it comes to in words.</summary>
        void DynoTable(List<DynoRun> runs, DynoChart.Look look, float x, float top, float w, float h)
        {
            var box = PcRect(body, "DynoTable", x, top, w, h, PcField);
            PcBevel(box, false);
            var a = runs[0];
            var b = runs[runs.Count - 1];
            bool two = runs.Count > 1;
            // five even speeds inside what both runs have
            int lo = Mathf.Max(a.from, b.from), hi = Mathf.Min(a.from + a.step * (a.Count - 1), b.from + b.step * (b.Count - 1));
            int first = Mathf.CeilToInt((lo + 700) / 1000f), last = hi / 1000, every = Mathf.Max(1, Mathf.CeilToInt((last - first) / 4f));
            var at = new List<int>();
            for (int k = last; k >= first && at.Count < 5; k -= every) at.Insert(0, k * 1000);
            float nameW = Mathf.Max(132f, w * 0.24f), colW = (w - nameW - 16f) / (at.Count + 1), y = top - 7f;
            void Cell(string s, int col, Color c, bool bold) => FitNoCut(PcText(s, 20, x + nameW + col * colW, y, colW - 4f, DynoLine, c, TextAnchor.MiddleRight, bold), colW - 4f);
            void Head(string s) { PcText(s, 20, x + 10f, y, nameW - 10f, DynoLine, look.soft); for (int i = 0; i < at.Count; i++) Cell(Dyno.Thousands(at[i]), i, look.soft, false); Cell("BEST", at.Count, look.soft, false); y -= DynoLine; }
            void Line(string name, int swatch, System.Func<int, string> cell, string best)
            {
                float nx = x + 10f;
                if (swatch >= 0) { PcRect(body, "Swatch", nx, y - 4f, 18f, 18f, look.run[swatch]); nx += 26f; }
                FitNoCut(PcText(name, 20, nx, y, nameW - (nx - x) - 4f, DynoLine, look.ink, bold: true), nameW - (nx - x) - 4f);
                for (int i = 0; i < at.Count; i++) Cell(cell(at[i]), i, look.ink, false);
                Cell(best, at.Count, look.ink, true);
                y -= DynoLine;
            }
            string N(float v) => v < 0f ? "-" : Mathf.RoundToInt(v).ToString();
            string D(int d) => d > 0 ? "+" + d : d.ToString();
            float tw = w - 20f;
            if (two)
            {
                Head("HP AT RPM");
                for (int k = 0; k < runs.Count; k++) { var r = runs[k]; Line((k + 1) + "   " + Dyno.DayWord(r.day), k, rpm => N(r.At(rpm, true)), r.Hp.ToString()); }
                // (the difference of the printed numbers: a table has to add up)
                Line("DIFFERENCE", -1, rpm => D(Mathf.RoundToInt(b.At(rpm, true)) - Mathf.RoundToInt(a.At(rpm, true))), D(b.Hp - a.Hp));
                FitNoCut(PcText(Dyno.Difference(a, b), 20, x + 10f, y, tw, DynoLine, look.ink), tw);
                y -= DynoLine;
                string pa = a.parts, pb = b.parts;
                FitNoCut(PcText(pa == pb ? "Both: " + pa + ", " + Dyno.Thousands(a.miles) + " and " + Dyno.Thousands(b.miles) + " miles" : "1: " + pa + "    2: " + pb, 20, x + 10f, y, tw, DynoLine, look.soft), tw);
                return;
            }
            Head("AT RPM");
            Line("HP", -1, rpm => N(a.At(rpm, true)), a.Hp.ToString());
            Line("LB-FT", -1, rpm => N(a.At(rpm, false)), a.Lbft.ToString());
            FitNoCut(PcText("\"" + a.said + "\"", 20, x + 10f, y, tw, DynoLine, look.ink), tw);
            y -= DynoLine;
            FitNoCut(PcText(a.parts + ", " + Dyno.Thousands(a.miles) + " MILES, AIR " + a.airF + " F", 20, x + 10f, y, tw, DynoLine, look.soft), tw);
        }

        // =================== the discs ===================

        /// <summary>The dyno's own discs in the window of the CDs: under the films, without a price. A press puts one in the drive.</summary>
        List<DynoDisc> DynoCds => Dyno.Up && S.dynoDiscs != null ? S.dynoDiscs : null;

        /// <summary>How many of them are in the pile on the desk (Devices.PcRoomSet).</summary>
        internal static int DynoDiscsLying { get; private set; }

        void DynoOpenDisc(DynoDisc d)
        {
            DynoRead(d.id);
            PcOpenOwn("dyno");
        }

        bool DynoSheetAt(string key) => int.TryParse(key.Substring(6), out int n) && n >= 0 && n < pcSheets.Count && pcSheets[n].kind == "dyno";

        // =================== the sheet of paper ===================

        /// <summary>
        /// A shop's printout of the time: the chart at the left, the runs with their peaks at the right, the operator's words. As
        /// large as the paper it is given (the full page, or a window), and with fewer lines where three runs share a small one.
        /// </summary>
        static void DynoPaper(RectTransform sheet, Printout p, float w, float h)
        {
            var runs = Dyno.OnPaper(p);
            var look = DynoChart.Paper;
            Text T(string s, int size, float x, float y, float tw, float th, Color c, TextAnchor a = TextAnchor.MiddleLeft, bool bold = false)
            {
                var t = MenuKit.Label(sheet, s, size, new Vector2(0f, 1f), new Vector2(a == TextAnchor.MiddleRight ? x + tw : a == TextAnchor.MiddleCenter ? x + tw * 0.5f : x, y), a, c, tw, th, bold);
                var ol = t.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                FitNoCut(t, tw);
                return t;
            }
            RectTransform Box(string name, float x, float y, float bw, float bh, Color c)
            {
                var r = MenuKit.Rect(sheet, name, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y), new Vector2(bw, bh), c);
                r.GetComponent<Image>().raycastTarget = false;
                return r;
            }
            const float R = 25f;
            float m = 22f, y0 = -12f, inner = w - 2f * m;
            if (runs.Count == 0) { T("The ink has run. Nobody can read this one.", 20, m, y0, inner, 28f, look.ink); return; }
            var last = runs[runs.Count - 1];
            T(last.shop, 30, m, y0, inner * 0.6f, 36f, look.ink, bold: true);
            T("SHEET " + p.edition + ", " + Dyno.DayWord(p.day) + ", " + LifeRules.YearOnScreen(p.day), 20, m + inner * 0.6f, y0 - 4f, inner * 0.4f, 30f, look.ink, TextAnchor.MiddleRight);
            y0 -= 37f;
            T(last.car + "    " + last.engine, 20, m, y0, inner, R, look.ink, bold: true);
            y0 -= 31f;
            Box("Rule", m, y0, inner, 2f, look.ink);
            y0 -= 9f;
            // the foot: what the operator said of the last run, and what the numbers are
            float foot = -h + 2f * R + 10f;
            Box("Rule", m, foot + 4f, inner, 2f, look.ink);
            T("\"" + last.said + "\"", 20, m, foot - 1f, inner, R, look.ink).fontStyle = FontStyle.Italic;
            T("At the wheels" + (last.gear > 0 ? ", in " + Ordinal(last.gear) + " gear" : "") + ", corrected for the weather. The engine itself makes more.", 20, m, foot - 1f - R, inner, R, look.soft);
            foot += 14f;

            float colW = Mathf.Clamp(inner * 0.36f, 262f, 430f), chartW = inner - colW - 20f, room = y0 - foot;
            var plot = Box("Plot", m, y0, chartW, room, look.ground);
            DynoChart.Into(plot, (s, size, x, y, tw, th, c, a, bold) => T(s, size, x, y, tw, th, c, a, bold), m, y0, chartW, room, runs, look);

            // ---- the runs: as many lines each as there is room for ----
            float cx = m + inner - colW, tx = cx + 28f, tw2 = colW - 28f, cy = y0, against = runs.Count == 2 ? 2f * R + 8f : 0f;
            int lines = Mathf.Clamp(Mathf.FloorToInt((room - against + 10f) / runs.Count / R - 10f / R), 2, 5);
            for (int k = 0; k < runs.Count; k++)
            {
                var r = runs[k];
                Box("Swatch", cx, cy - 3f, 19f, 19f, look.run[Mathf.Min(k, look.run.Length - 1)]);
                T(runs.Count > 1 ? (k + 1) + "  " + r.name : r.name, 22, tx, cy, tw2, R, look.ink, bold: true);
                cy -= R;
                if (lines > 3) { T(Dyno.DayWord(r.day) + "   " + Dyno.Thousands(r.miles) + " MI   " + r.airF + " F", 20, tx, cy, tw2, R, look.soft); cy -= R; }
                if (lines > 4) { T(r.parts, 20, tx, cy, tw2, R, look.soft); cy -= R; }
                if (lines < 3)   // (a phone's sheet)
                {
                    T(r.Hp + " HP AT " + Dyno.Thousands(r.hpRpm) + "   " + r.Lbft + " LB-FT AT " + Dyno.Thousands(r.tqRpm), 20, tx, cy, tw2, R, look.ink, bold: true); cy -= R + 10f;
                    continue;
                }
                T(r.Hp + " HP  AT " + Dyno.Thousands(r.hpRpm), 22, tx, cy, tw2, R, look.ink, bold: true); cy -= R;
                T(r.Lbft + " LB-FT  AT " + Dyno.Thousands(r.tqRpm), 22, tx, cy, tw2, R, look.ink, bold: true); cy -= R + 10f;
            }
            if (runs.Count != 2) return;
            Box("Rule", cx, cy + 5f, colW, 2f, look.ink);
            T("2 AGAINST 1", 20, cx, cy, colW, R, look.soft); cy -= R;
            string D(int d) => d > 0 ? "+" + d : d.ToString();
            T(D(runs[1].Hp - runs[0].Hp) + " HP,  " + D(runs[1].Lbft - runs[0].Lbft) + " LB-FT", 22, cx, cy, colW, R, look.ink, bold: true);
        }

        static string Ordinal(int n) => n + (n == 1 ? "st" : n == 2 ? "nd" : n == 3 ? "rd" : "th");
    }
}
