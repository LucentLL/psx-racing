using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// MY MACHINE and the SCRAP BIN (desktop-1224). Both do a job of their own on the CRT: MY MACHINE has the desktop's colours
    /// and wallpaper and the printed pages (each opens as a sheet of paper in its own window, to read or to throw away); the
    /// SCRAP BIN holds what was thrown away, or pushed out by the printer's thirteenth sheet, until it is emptied.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The sheets opened as windows this session, by the number in their window's key.</summary>
        readonly List<Printout> pcSheets = new List<Printout>();
        bool pcBinArmed;
        const int BinKept = 12;

        static string PcSheetName(Printout p)
        {
            string s = p.title ?? "";
            int cut = s.IndexOf("  -  WEEK OF", System.StringComparison.Ordinal);
            return (p.kind == "map" ? "MAP: " : p.kind == "order" ? "DIRECTIONS: " : p.kind == "dyno" ? "DYNO: " : "") + (cut > 0 ? s.Substring(0, cut) : s).Replace("  -  ", ", ");
        }

        static string PcDayWord(int day)
        {
            var d = LifeRules.DateLabel(day).Split(' ');
            return d.Length > 2 ? d[1] + " " + d[2] : "";
        }

        void PcOpenSheet(Printout p)
        {
            int at = pcSheets.IndexOf(p);
            if (at < 0) { pcSheets.Add(p); at = pcSheets.Count - 1; }
            PcOpenOwn("sheet:" + at);
        }

        void PcThrowAway(Printout p)
        {
            if (p == null || S.prints == null || !S.prints.Remove(p)) return;
            PcToBin(p);
            LifeSimManager.Save();
        }

        void PcToBin(Printout p) => PcToBin(S, p);

        static void PcToBin(LifeState s, Printout p)
        {
            if (s.binned == null) s.binned = new List<Printout>();
            s.binned.Add(p);
            while (s.binned.Count > BinKept) s.binned.RemoveAt(0);
        }

        void PcPutBack(Printout p)
        {
            if (p == null || S.binned == null || !S.binned.Remove(p)) return;
            if (S.prints == null) S.prints = new List<Printout>();
            S.prints.Add(p);
            if (S.prints.Count > PrintsKept) { var old = S.prints[0]; S.prints.RemoveAt(0); PcToBin(old); }
            LifeSimManager.Save();
        }

        /// <summary>A sheet's row: its small picture, its name, the day it was printed; the whole row is the button.</summary>
        void PcSheetRow(Printout p, string name, float x, float y, float w, float h, bool alt, UnityEngine.Events.UnityAction act)
        {
            var b = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(x, w), y), new Vector2(w, h), act, 20,
                PcNight ? (alt ? PcRowAlt : PcFace) : alt ? PcRowAlt : PcField);
            b.gameObject.name = name;
            var edge = b.transform.Find("Edge");
            if (edge != null) edge.gameObject.SetActive(false);
            float ic = Pix16(h - 2f), l = -w * 0.5f;
            PixImage(b.transform, "sheet16", l + 5f, -(h - ic) * 0.5f, ic);
            string day = PcDayWord(p.day);
            float dw = Mathf.Ceil(EvTextW(day, 20, false)) + 4f, tw = w - ic - 14f - dw - 14f;
            PcText(day, 20, l + w - dw - 6f, 0f, dw, h, PcDim, TextAnchor.MiddleRight, false, b.transform);
            var t = PcText(PcSheetName(p), 20, l + ic + 12f, 0f, tw, h, PcInk, parent: b.transform);
            if (!FitNoCut(t, tw))   // a long event's name: the race's number is what tells its maps apart
            {
                string s = t.text;
                int c = s.LastIndexOf(", RACE", System.StringComparison.Ordinal);
                if (c > 0) { t.text = "MAP: " + s.Substring(c + 2); t.fontSize = Mathf.Max(20, MenuKit.MinLabelSize); FitNoCut(t, tw); }   // (as large as the other rows again)
            }
        }

        // =================== MY MACHINE ===================

        void BuildMyMachine()
        {
            PcBox(out float left, out float w, out float top, out float h);
            float y = PcDeskFrame(PcMineName, left, top, w, h, pcCompact ? 28f : 32f);
            float x = left + 14f, cw = w - 28f, foot = top - h + 12f;
            float G = 12f, half = (cw - G) * 0.5f;
            var list = S.prints ?? new List<Printout>();

            // ---- what it is ----
            float topH = pcCompact ? 150f : 176f;
            var sys = PcRect(body, "PcSystem", x, y, half, topH, PcField);
            PcBevel(sys, false);
            float pic = PixSize(pcCompact ? 84f : 96f);
            PixImage(body, "mine", x + 12f, y - 12f, pic);
            float tx = x + pic + 26f, tw = half - pic - 36f, lh = pcCompact ? 26f : 29f, ty = y - 8f;
            void Row(string s, bool bold, Color ink) { FitNoCut(PcText(s, 20, tx, ty, tw, lh, ink, bold: bold), tw); ty -= lh; }
            Row("Windoors 98", true, PcAccentInk);
            Row("Registered to " + (string.IsNullOrEmpty(S.playerName) ? "the owner" : S.playerName), false, PcInk);
            Row("300 MHz, 64 MB memory", false, PcInk);
            Row("Modem 28,800 bps", false, PcInk);
            Row(KolNet.Name + (PcOnline ? ": online" : ": not connected"), false, PcOnline ? (PcNight ? LotNewInkNight : LotNewInk) : PcDim);

            // ---- the look ----
            float dx = x + half + G, dy = y;
            PcText("COLORS", 20, dx, dy, half, 24f, PcInk, bold: true);
            dy -= 25f;
            float bh = pcCompact ? 38f : 40f, bw = (half - 6f) * 0.5f;
            void Look(string label, bool on, float lx, string name, System.Action act)
            {
                var b = PcButton(label, lx, dy, bw, bh, on ? null : (UnityEngine.Events.UnityAction)(() => act()), 20, on ? new Color(1f, 0.86f, 0.30f, 1f) : (Color?)null);
                b.gameObject.name = name;
                if (on) PcChosen(b);
            }
            Look("LIGHT", !PcNight, dx, "Btn_look_light", () => { PcNight = false; Rebuild(); });
            Look("DARK", PcNight, dx + bw + 6f, "Btn_look_dark", () => { PcNight = true; Rebuild(); });
            dy -= bh + 6f;
            FitNoCut(PcText("WALLPAPER   -   " + PcDeskArt.Papers[PcPaperPick], 20, dx, dy, half, 24f, PcInk, bold: true), half);
            dy -= 25f;
            int n = PcDeskArt.PaperCount;
            float sw = (half - 6f * (n - 1)) / n, sh = topH + dy - y;
            for (int i = 0; i < n; i++)
            {
                // Show the two pictures first, without renumbering saved tiles.
                int pick = PcDeskArt.PaperAt(i);
                bool on = PcPaperPick == pick;
                var b = PcButton("", dx + i * (sw + 6f), dy, sw, sh, () => { PcPaperPick = pick; Rebuild(); });
                b.gameObject.name = "Btn_paper_" + pick;
                var swatch = PcRect(b.transform, "PcPaperTile", -sw * 0.5f + 5f, -5f, sw - 10f, sh - 10f, PcDesk);
                var tex = PcDeskArt.Paper(pick);
                if (tex != null)
                {
                    var go = new GameObject("PcPaperPic", typeof(RectTransform), typeof(RawImage));
                    go.transform.SetParent(swatch, false);
                    var ri = go.GetComponent<RawImage>();
                    ri.texture = tex;
                    ri.raycastTarget = false;
                    ri.rectTransform.anchorMin = Vector2.zero; ri.rectTransform.anchorMax = Vector2.one;
                    ri.rectTransform.offsetMin = ri.rectTransform.offsetMax = Vector2.zero;
                    if (PcDeskArt.IsPicture(pick))
                        ri.uvRect = PcDeskArt.PictureUV(tex, sw - 10f, sh - 10f);
                    else
                    {
                        ri.color = PcDesk;
                        float tile = 16f * Mathf.Max(1f, Mathf.Round(2f / UnitsPerPixel())) * UnitsPerPixel();
                        ri.uvRect = new Rect(0f, 0f, (sw - 10f) / tile, (sh - 10f) / tile);
                    }
                }
                if (on)
                {
                    PcBevel((RectTransform)b.transform, false, 4f);
                    PcRect(b.transform, "PcPaperChosen", -sw * 0.5f + 4f, 4f - sh, sw - 8f, 4f, new Color(1f, 0.86f, 0.30f));
                }
            }
            y -= topH + 8f;

            // ---- the printed pages ----
            FitNoCut(PcText("PRINTED PAGES   " + list.Count + " OF " + PrintsKept, 20, x, y, cw, 24f, PcInk, bold: true), cw);
            y -= 27f;
            float boxH = y - foot;
            var box = PcRect(body, "PcSheets", x, y, cw, boxH, PcField);
            float rowH = Mathf.Min(32f, (boxH - 4f) / 6f), colW = (cw - 6f) * 0.5f;
            if (list.Count == 0)
            {
                float ey = y - 6f;
                PcPara("Nothing printed yet. PRINT PAGE on the street list's site prints the week's list; signing up for an event prints the maps of its races.", 20, x + 10f, ref ey, cw - 20f, PcDim);
            }
            for (int k = 0; k < list.Count && k < 12; k++)
            {
                var p = list[list.Count - 1 - k];   // the newest first
                PcSheetRow(p, "Btn_sheet_" + k, x + 2f + (k / 6) * (colW + 2f), y - 2f - (k % 6) * rowH, colW, rowH, k % 2 == 1, () => PcOpenSheet(p));
            }
            PcBevel(box, false);
        }

        // =================== a printed page ===================

        void BuildSheetWindow(PcWin k)
        {
            PcBox(out float left, out float w, out float top, out float h);
            int at = int.TryParse(k.key.Substring(6), out int n) && n >= 0 && n < pcSheets.Count ? n : -1;
            var p = at >= 0 ? pcSheets[at] : null;
            bool binned = p != null && S.binned != null && S.binned.Contains(p), kept = p != null && S.prints != null && S.prints.Contains(p);
            float y = PcDeskFrame(p != null ? PcSheetName(p) : "Printed Page", left, top, w, h, pcCompact ? 28f : 32f);
            float x = left + 10f, cw = w - 20f, foot = top - h + 10f;
            const float BH = 38f;
            float sheetH = y - (foot + BH + 6f);
            var sheet = PcRect(body, "PrintSheet", x, y, cw, sheetH, new Color(0.97f, 0.96f, 0.92f, 1f));
            if (p == null || (!binned && !kept)) PcText("This page was thrown away for good.", 20, x + 20f, y - 16f, cw - 40f, 28f, PcOnBright);
            else PrintSheetInto(sheet, p, cw, sheetH);
            if (binned) PcButton("PUT BACK WITH THE PRINTED PAGES", x, foot + BH, Mathf.Min(cw, 420f), BH, () => { PcPutBack(p); Rebuild(); }).gameObject.name = "Btn_sheet_back";
            else if (kept) PcButton("THROW AWAY", x, foot + BH, 190f, BH, () => { PcThrowAway(p); PcClose(k); Toast("in the " + PcBinName.ToLowerInvariant()); }).gameObject.name = "Btn_sheet_bin";
        }

        // =================== the SCRAP BIN ===================

        void BuildScrapBin()
        {
            PcBox(out float left, out float w, out float top, out float h);
            float y = PcDeskFrame(PcBinName, left, top, w, h, pcCompact ? 28f : 32f);
            float x = left + 12f, cw = w - 24f, foot = top - h + 10f;
            var list = S.binned ?? new List<Printout>();
            if (list.Count == 0) pcBinArmed = false;
            const float BH = 38f;
            FitNoCut(PcText(list.Count == 0 ? "The bin is empty." : "Press a page to put it back.", 20, x, y, cw, 24f, PcInk, bold: true), cw);
            y -= 27f;
            float boxH = y - (foot + BH + 8f), rowH = Mathf.Min(30f, (boxH - 4f) / BinKept);
            var box = PcRect(body, "PcBinBox", x, y, cw, boxH, PcField);
            for (int i = 0; i < list.Count && i < BinKept; i++)
            {
                var p = list[list.Count - 1 - i];
                PcSheetRow(p, "Btn_binned_" + i, x + 2f, y - 2f - i * rowH, cw - 4f, rowH, i % 2 == 1, () => { pcBinArmed = false; PcPutBack(p); Rebuild(); Toast("back with the printed pages"); });
            }
            PcBevel(box, false);
            // two presses: what is emptied is gone
            PcButton(pcBinArmed ? "SURE?  GONE FOR GOOD" : "EMPTY THE BIN", x, foot + BH, pcBinArmed ? 270f : 200f, BH, list.Count == 0 ? null : (UnityEngine.Events.UnityAction)(() =>
            {
                if (!pcBinArmed) { pcBinArmed = true; Rebuild(); return; }
                pcBinArmed = false;
                S.binned.Clear();
                LifeSimManager.Save();
                Rebuild();
            }), 20, pcBinArmed ? new Color(1f, 0.55f, 0.45f, 1f) : (Color?)null, pcBinArmed ? PcOnBright : (Color?)null).gameObject.name = "Btn_bin_empty";
        }
    }
}
