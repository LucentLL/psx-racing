using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// A MAGAZINE HAS ANSWERED (pc153, slide 13; the rules: RaceFootage.Answer.cs). The answer takes the house's first page once, as a club match's
    /// result does: on the left what they printed (or the letter that says no), on the right what it brought. Their site has this month's races of his with
    /// a WATCH on each, and what he watches from there or from the folder brings him back to the page he left.
    /// </summary>
    public partial class LifeHomeScreen
    {
        FootageUse magShown;

        /// <summary>The page a recording was started from: a magazine's id, "footage", or nothing. It outlives the scene the recording plays in.</summary>
        static string tapeBack = "";

        void MagAnswerGate()
        {
            if (tab != "main" || wizard || popup != null || OverUp || S == null || S.cars.Count == 0 || !RaceFootage.Up) return;
            if (tapeBack != "")
            {
                string to = tapeBack;
                tapeBack = "";
                var p = to == "footage" ? null : Places.ById(to);
                if (to == "footage") { ToRecordings(); return; }
                if (p != null)
                {
                    pcView = "site"; pcPlace = p.id; pcSiteFrom = "desktop"; pcFromBoard = false; pcPageScroll = 0f; pcCarShow = pcLotFocus = -1; pcStart = false;
                    tab = "computer";
                    return;
                }
            }
            var u = RaceFootage.Unseen(S);
            if (u == null) return;
            magShown = u;
            u.seen = true;
            if (Application.isPlaying) LifeSimManager.Save();
            tab = "magnote";
        }

        void WatchTape(Tapes.Header file, string from)
        {
            if (!TapePlayback.Play(file, out string why)) { Toast("IT WILL NOT PLAY: " + why); return; }
            tapeBack = from;
        }

        /// <summary>The car of a printed race: his own as it stands today, or (sold since) one like it. False: nobody knows which it was.</summary>
        bool MagPhoto(Transform on, FootageUse u, Tapes.Header file, float left, float top, float w, float h)
        {
            var still = StillOf(file);
            if (still != null)
            {
                PcRect(on, "StillRim", left, top, w, h, new Color(0.13f, 0.13f, 0.14f, 1f));
                FillPicture(on, still, left + 2f, top - 2f, w - 4f, h - 4f);
                return true;
            }
            string id = !string.IsNullOrEmpty(u.car) ? u.car : file != null && file.playerIndex >= 0 && file.playerIndex < file.cars.Count ? file.cars[file.playerIndex].specId ?? "" : "";
            var spec = CarCatalog.Get(id);
            if (spec == null) return false;
            var own = S.ActiveCar != null && S.ActiveCar.specId == id ? S.ActiveCar : S.cars.Find(c => c != null && c.specId == id);
            var ground = new Color(0.86f, 0.85f, 0.81f, 1f);
            PcRect(on, "PhotoGround", left, top, w, h, ground);
            CarPortrait(on, own, spec, left, top, w, h, ground);
            return true;
        }

        static string MagTell(FootageUse u) => u.level == RaceFootage.Cover ? "The cover" : u.level == RaceFootage.Page ? "A full page" : "A mention";

        // =================== their answer ===================

        void BuildMagNote()
        {
            var u = magShown;
            if (u == null) { tab = "main"; BuildMain(); return; }
            bool ran = u.level > 0, legal = u.mag == RaceFootage.LegalMagId;
            string name = RaceFootage.MagName(u.mag);
            var file = RaceFootage.FileOf(u, ShelfNow());
            float y = CdTop, h = y - CdFloor, lw = Mathf.Round(ColW * 0.56f), rx = ColL + lw + CdGap, rw = ColW - lw - CdGap;

            // ---- left: the page as it is printed, or their letter ----
            Color ink = new Color(0.09f, 0.09f, 0.11f), soft = new Color(0.36f, 0.35f, 0.34f), mark = legal ? new Color(0.72f, 0.12f, 0.10f) : new Color(0.13f, 0.20f, 0.52f);
            EvRound(body, "MagSheet", ColL, y, lw, h, new Color(0.955f, 0.940f, 0.895f, 1f), 4f);
            const float M = 26f;
            float px = ColL + M, pw = lw - 2f * M, cy = y - 14f, big = CdTight ? 46f : 58f;
            PcRect(body, "MagMast", ColL, cy, lw, big + 6f, mark);
            EvLine(name, CdTight ? 38 : 48, px, cy, pw * 0.62f, big + 6f, Color.white, TextAnchor.MiddleLeft, true, null, 1f);
            EvLine(LifeRules.MonthNames[LifeRules.MonthOf(RaceFootage.RanOn(u)) - 1] + " " + LifeRules.YearOnScreen(LifeRules.DateOf(RaceFootage.RanOn(u))), 22, px + pw * 0.62f, cy, pw * 0.38f, big + 6f, Color.white, TextAnchor.MiddleRight);
            cy -= big + 6f + 16f;
            float low = y - h + 20f;
            if (ran)
            {
                float hh = CdTight ? 42f : 52f, ph = Mathf.Min(cy - low - hh - 34f, pw * 0.60f), w0 = Mathf.Min(pw, ph * 1.6f);
                EvLine(u.head, CdTight ? 32 : 40, px, cy, pw, hh, ink, TextAnchor.MiddleLeft, true);
                cy -= hh + 4f;
                EvLine(u.title, 22, px, cy, pw, 28f, soft, TextAnchor.MiddleLeft, false);
                cy -= 34f;
                MagPhoto(body, u, file, px + (pw - w0) * 0.5f, cy, w0, Mathf.Min(ph, cy - low));
            }
            else
            {
                EvLine("ABOUT YOUR FOOTAGE", 24, px, cy, pw, 32f, ink);
                cy -= 40f;
                EvLine(u.title, 22, px, cy, pw, 28f, soft, TextAnchor.MiddleLeft, false);
                cy -= 44f;
                CdPara(null, "\"" + u.no + "\"", px, cy, pw, ink, CdTight ? 24 : 28);
            }

            // ---- right: what it brought ----
            CdPanel("MagBrings", rx, y, rw, h);
            float tx = rx + 18f, tw = rw - 36f, ry = y - 14f;
            EvLine(ran ? "THEY RAN IT" : "THEY SAID NO", 34, tx, ry, tw, 42f, ran ? MenuKit.Good : MenuKit.Bad);
            ry -= 50f;
            EvLine(ran ? u.level == RaceFootage.Cover ? "YOU ARE ON THE COVER" : u.level == RaceFootage.Page ? "YOU GOT A FULL PAGE" : "YOU GOT A MENTION" : "NOT THIS TIME", 24, tx, ry, tw, 30f, Color.white);
            ry -= 44f;
            if (ran)
            {
                int now = LifeRules.RepShown(legal ? S.racingRep : S.streetRep);
                EvLine(RaceFootage.RepWord(u.mag), 20, tx, ry, tw, 24f, MenuKit.Accent, TextAnchor.MiddleLeft, true, null, 0.9f);
                ry -= 26f;
                EvLine(u.gain > 0 ? "+" + u.gain : "FULL", 56, tx, ry, tw * 0.5f, 62f, u.gain > 0 ? MenuKit.Good : Color.white, TextAnchor.MiddleLeft, true, null, 1f);
                EvLine(now + " / 100", 28, tx + tw * 0.5f, ry, tw * 0.5f, 62f, Color.white, TextAnchor.MiddleRight);
                ry -= 70f;
                CdBar(null, tx, ry, tw, 14f, now / 100f, MenuKit.Good);
                ry -= 34f;
                CdPara(null, "It is on their site until " + RaceFootage.DayOf(TrackRecords.LastDay(TrackRecords.MonthKey(RaceFootage.RanOn(u)))) + (file != null ? ", and you can watch it there." : "."), tx, ry, tw, Color.white);
            }
            else CdPara(null, "The race stays in your folder to be watched. A magazine had it, so it cannot go to CD any more.", tx, ry, tw, Color.white);

            const float Btn = 52f;
            float by = y - h + 12f + Btn;
            CdAction("Btn_MAG_DONE", "GO ON", null, rx + 12f, by, rw - 24f, Btn, ran ? CdPressBg : MenuKit.Accent, () => { tab = "main"; Rebuild(); }, null, 24);
            if (!ran) return;
            by += Btn + 10f;
            CdAction("Btn_MAG_SITE", "SEE IT ON THEIR SITE", null, rx + 12f, by, rw - 24f, Btn, MenuKit.Accent, () => OpenSite(Places.ById(u.mag)), null, 24);
        }

        // =================== their site ===================

        /// <summary>What of his is on the site this month: the first one with its car, each with its WATCH. Their own words where there is nothing.</summary>
        void MagThisMonth(Place p, ref float cy, float px, float pw)
        {
            var now = RaceFootage.OnSite(S, p.id, S.day);
            var shelf = ShelfNow();
            string me = string.IsNullOrEmpty(S.playerName) ? "a local driver" : S.playerName;
            string month = LifeRules.MonthNames[LifeRules.MonthOf(S.day) - 1];
            bool cover = now.Count > 0 && now[0].level == RaceFootage.Cover;
            PcPara(now.Count == 0 || cover ? "ON THE COVER IN " + month : "OUR RACE OF THE MONTH, " + month, 20, px, ref cy, pw, PcAccentInk, bold: true);
            if (now.Count == 0) { PcPara("Still open. What have you got?", 20, px, ref cy, pw, PcInk); cy -= 6f; return; }
            const float PicH = 132f, PicW = 212f;
            for (int i = 0; i < now.Count && i < 4; i++)
            {
                var u = now[i];
                var file = RaceFootage.FileOf(u, shelf);
                float bw = pcCompact ? 120f : 132f, bh = pcCompact ? 42f : 40f, top = cy, x = px, w = pw;
                if (i == 0 && pw > 460f && MagPhoto(body, u, file, px, cy, PicW, PicH)) { x += PicW + 14f; w -= PicW + 14f; }
                bool big = x > px;
                float tw = big ? w : w - bw - 12f;
                if (big) PcPara(u.head, 26, x, ref cy, tw, PcInk, bold: true);
                else { FitNoCut(PcText(u.head, 20, x, cy, tw, 24f, PcInk, bold: true), tw); cy -= 24f; }
                if (big) PcPara(me + " at " + u.title + ".  " + MagTell(u) + ", " + RaceFootage.DayOf(RaceFootage.RanOn(u)) + ".", 20, x, ref cy, tw, PcInk);
                else { FitNoCut(PcText(u.title + ".  " + MagTell(u) + ", " + RaceFootage.DayOf(RaceFootage.RanOn(u)), 20, x, cy, tw, 24f, PcDim), tw); cy -= 24f; }
                var b = PcButton(file != null ? "WATCH" : "NO FILE", big ? x : px + pw - bw, big ? Mathf.Max(cy - 2f, top - PicH + bh) : top - 3f, bw, bh, file != null ? () => WatchTape(file, p.id) : (UnityEngine.Events.UnityAction)null);
                b.gameObject.name = "Btn_mag_watch_" + i;
                cy = big ? Mathf.Min(top - PicH - 8f, cy - 2f - bh - 8f) : Mathf.Min(cy, top - bh - 6f) - 6f;
            }
        }
    }

}
