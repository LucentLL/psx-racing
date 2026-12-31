using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// RACE FOOTAGE on the home PC (owner, 2026-12-25; the rules are in <see cref="RaceFootage"/>): the FOLDER of saved races,
    /// THE CHOICE of a race's one way (a CD, or a magazine), the burned DISCS on the desk, the VIDEO STORE's counter that buys
    /// them, and the page of a MAGAZINE. The windows are the computer's own (LifeHomeScreen.Windows.cs), which declares the
    /// four partial methods filled in here.
    /// </summary>
    public partial class LifeHomeScreen
    {
        int footPage, discPage;
        bool footChoose, footBinArmed, footKept;

        /// <summary>The folder is on the computer: no shelf, no VCR, no tape counter anywhere.</summary>
        static bool FootageUp => RaceFootage.Up;

        partial void FootageOn(ref bool on) { on = FootageUp; }
        partial void CdsWaiting(ref int count) { count = FootageUp && S.discs != null ? S.discs.Count : 0; }

        /// <summary>B / ESC in the choice: back to the folder, not out of it.</summary>
        partial void FootageBack(ref bool taken)
        {
            if (!footChoose || pcView != "win" || pcWinKey != "footage") return;
            footChoose = false;
            taken = true;
            focusAfterRebuild = "foot_way";
            Rebuild();
        }

        /// <summary>Where "back to the recordings" goes: the folder, or (LAB off) the shelf.</summary>
        void ToRecordings()
        {
            if (!FootageUp) { tab = "tapes"; return; }
            footChoose = footBinArmed = false;
            pcStart = false;
            pcView = "win";
            pcWinKey = "footage";
            tab = "computer";
        }

        // =================== the folder ===================

        partial void BuildFootage()
        {
            PcBox(out float left, out float w, out float top, out float h);
            var files = ShelfNow();
            if (!footKept && files.Count > 0) { footKept = true; Tapes.KeepOriginals(files); }
            var pick = PickedTape(files);
            if (pick == null || RaceFootage.Closed(S, pick) != null) footChoose = false;
            float y = PcDeskFrame(footChoose ? "CD or Magazine" : "Race Footage", left, top, w, h, pcCompact ? 28f : 32f);
            float x = left + 12f, cw = w - 24f, foot = top - h + 12f;
            if (pick == null)
            {
                PcPara("No footage yet.", 20, x, ref y, cw, PcInk, bold: true);
                PcPara("After a race, SAVE FOOTAGE keeps it here: T on the keyboard, SELECT on a pad, or the button on the screen.", 20, x, ref y, cw, PcInk);
                return;
            }
            if (footChoose) { FootageChoice(pick, x, y, cw, foot); return; }

            // ---- the files ----
            float lw = Mathf.Floor(cw * 0.55f), rowH = pcCompact ? 46f : 50f;
            var box = PcRect(body, "FootageBox", x, y, lw, y - foot, PcField);
            int fit = FootPages(files.Count, y - foot, rowH, ref footPage, out int pages);
            for (int i = 0; i < fit && footPage * fit + i < files.Count; i++)
            {
                var f = files[footPage * fit + i];
                bool sel = f == pick;
                FootRow("Btn_foot_" + f.id, "footage16", RaceFootage.TitleOf(f), RaceFootage.UnderOf(f), FootState(f), f.Length,
                    x + 2f, y - 2f - i * rowH, lw - 4f, rowH, sel, i % 2 == 1,
                    () => { tapeSel = f.id; footBinArmed = false; focusAfterRebuild = "foot_" + f.id; Rebuild(); });
            }
            if (pages > 1) FootTurn(x, foot, lw, footPage, pages, p => { footPage = p; footBinArmed = false; });
            PcBevel(box, false);

            // ---- the one picked ----
            float rx = x + lw + 14f, rw = cw - lw - 14f, ry = y;
            PcPara(RaceFootage.TitleOf(pick), 22, rx, ref ry, rw, PcInk, bold: true);
            PcPara(RaceFootage.UnderOf(pick), 20, rx, ref ry, rw, PcInk);
            PcPara(pick.Length + ", " + HourWord(pick.hour).ToLowerInvariant() + ", " + WeatherWord(pick).ToLowerInvariant(), 20, rx, ref ry, rw, PcDim);
            PcPara(Tapes.Pitch(pick), 20, rx, ref ry, rw, PcInk);
            string closed = RaceFootage.Closed(S, pick);
            if (closed != null) PcPara(closed, 20, rx, ref ry, rw, PcAccentInk, bold: true);

            float bh = pcCompact ? 40f : 42f, by = foot + bh;
            var file = pick;
            PcButton(footBinArmed ? "SURE?  GONE FOR GOOD" : "DELETE", rx, by, rw, bh, () =>
            {
                if (!footBinArmed) { footBinArmed = true; focusAfterRebuild = "foot_delete"; Rebuild(); return; }
                footBinArmed = false;
                Toast(RaceFootage.Drop(S, file) ? "DELETED: " + RaceFootage.TitleOf(file) : "THE FILE WOULD NOT GO");
                tapeSel = "";
                shelfCache = null;
                Rebuild();
            }, 20, footBinArmed ? new Color(1f, 0.55f, 0.45f, 1f) : (Color?)null, footBinArmed ? PcOnBright : (Color?)null).gameObject.name = "Btn_foot_delete";
            by += bh + 6f;
            if (Tapes.MontageEnabled)
            {
                PcButton("CUT A MONTAGE", rx, by, rw, bh, () => { armKey = null; MontagePick(file); tab = "montage"; Rebuild(); }).gameObject.name = "Btn_foot_cut";
                by += bh + 6f;
            }
            if (closed == null)
            {
                PcButton("CD OR MAGAZINE", rx, by, rw, bh, () => { footChoose = true; footBinArmed = false; focusAfterRebuild = "foot_back"; Rebuild(); }).gameObject.name = "Btn_foot_way";
                by += bh + 6f;
            }
            PcButton("WATCH", rx, by, rw, bh, () => WatchTape(file, "footage")).gameObject.name = "Btn_foot_watch";
        }

        /// <summary>A file's state in a word: what became of it, or whose it is.</summary>
        string FootState(Tapes.Header f)
        {
            if (RaceFootage.Foreign(S, f)) return f.ownerName.Length > 0 ? f.ownerName.ToUpperInvariant() : "NOT YOURS";
            var way = RaceFootage.WayOf(S, f);
            var u = way == Tapes.Way.Magazine ? RaceFootage.UseOf(S, f) : null;
            if (RaceFootage.Waits(u)) return "SENT";
            if (RaceFootage.Refused(u)) return "TURNED DOWN";
            return way == Tapes.Way.Disc ? "ON CD" : way == Tapes.Way.Magazine ? "IN PRINT" : "";
        }

        /// <summary>How many rows a list of the folder's kind shows, with its pager's line taken off when it needs one.</summary>
        static int FootPages(int count, float room, float rowH, ref int page, out int pages)
        {
            int fit = Mathf.Max(1, Mathf.FloorToInt((room - 4f) / rowH));
            if (count > fit) fit = Mathf.Max(1, Mathf.FloorToInt((room - 44f) / rowH));
            pages = Mathf.Max(1, (count + fit - 1) / fit);
            page = Mathf.Clamp(page, 0, pages - 1);
            return fit;
        }

        void FootTurn(float x, float foot, float w, int page, int pages, System.Action<int> to)
        {
            float bw = Mathf.Min(150f, w * 0.34f), at = foot + 38f;
            var act = new System.Action<int>(d => { to(page + d); Rebuild(); });
            if (pcDrawFront) { pagerTurnAct = act; pagerHasPrev = page > 0; pagerHasNext = page < pages - 1; }
            PcButton("NEWER", x + 4f, at, bw, 34f, page > 0 ? (UnityEngine.Events.UnityAction)(() => act(-1)) : null).gameObject.name = "Btn_foot_newer";
            PcButton("OLDER", x + w - bw - 4f, at, bw, 34f, page < pages - 1 ? (UnityEngine.Events.UnityAction)(() => act(1)) : null).gameObject.name = "Btn_foot_older";
            PcText((page + 1) + " / " + pages, 20, x + bw + 6f, at, w - 2f * bw - 12f, 34f, PcDim, TextAnchor.MiddleCenter);
        }

        /// <summary>A file's row in two lines: its name and what became of it; the car, the date and its length.</summary>
        void FootRow(string name, string pic, string head, string under, string state, string right, float x, float y, float w, float h,
                     bool sel, bool alt, UnityEngine.Events.UnityAction act)
        {
            Color face = sel ? PcNavy : alt ? PcRowAlt : PcNight ? PcFace : PcField, ink = sel ? Color.white : PcInk, dim = sel ? Color.white : PcDim;
            Transform at;
            if (act != null)
            {
                var b = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(x, w), y), new Vector2(w, h), act, 20, face);
                b.gameObject.name = name;
                var edge = b.transform.Find("Edge");
                if (edge != null) edge.gameObject.SetActive(false);
                at = b.transform;
            }
            else at = PcRect(body, name, x, y, w, h, face);
            float l = -w * 0.5f, half = h * 0.5f, ic = Pix16(half + 4f), tx = l + ic + 14f;
            if (PcDeskArt.Has(pic)) PixImage(at, pic, l + 6f, -(h - ic) * 0.5f, ic);
            float room = w - ic - 22f;
            float sw = state.Length > 0 ? Mathf.Ceil(EvTextW(state, 20, true)) + 6f : 0f, rw = right.Length > 0 ? Mathf.Ceil(EvTextW(right, 20, false)) + 6f : 0f;
            if (sw > 0f) PcText(state, 20, l + w - sw - 6f, -1f, sw, half, sel ? Color.white : PcAccentInk, TextAnchor.MiddleRight, true, at);
            if (rw > 0f) PcText(right, 20, l + w - rw - 6f, -half + 1f, rw, half, dim, TextAnchor.MiddleRight, false, at);
            FitNoCut(PcText(head, 20, tx, -1f, room - sw, half, ink, TextAnchor.MiddleLeft, true, at), room - sw - 4f);
            FitNoCut(PcText(under, 20, tx, -half + 1f, room - rw, half, dim, TextAnchor.MiddleLeft, false, at), room - rw - 4f);
        }

        // =================== the choice ===================

        /// <summary>Both ways side by side, what each brings, and that the other one is closed afterwards. One press decides:
        /// the page itself is the question.</summary>
        void FootageChoice(Tapes.Header f, float x, float y, float cw, float foot)
        {
            string mag = RaceFootage.MagOf(f), name = RaceFootage.MagName(mag);
            bool letters = RaceFootage.Letters;   // (they write back in some days: RaceFootage.Answer.cs)
            int level = letters ? RaceFootage.Mention : RaceFootage.LevelNow(S, f);
            PcPara(RaceFootage.TitleOf(f), 22, x, ref y, cw, PcInk, bold: true);
            PcPara(level > 0
                ? "Burn it or send it in, not both. That goes for any clip cut from this race too. You can still watch it here."
                : "This one is for a CD. You can still watch it here.",
                20, x, ref y, cw, PcInk);
            y -= 4f;
            const float G = 14f;
            float bh = pcCompact ? 42f : 46f, half = (cw - G) * 0.5f, pw = half - 28f, low = y;
            int behind = body.childCount;   // the two boxes go behind their words: they are as tall as the longer one
            void Way(float bx, string pic, string head, string line, string more)
            {
                float ic = Pix16(34f), px = bx + 14f, py = y - 10f, tx = px;
                if (PcDeskArt.Has(pic)) { PixImage(body, pic, px, py, ic); tx += ic + 10f; }
                FitNoCut(PcText(head, 22, tx, py, half - (tx - bx) - 10f, ic, PcInk, bold: true), half - (tx - bx) - 12f);
                py -= ic + 8f;
                PcPara(line, 20, px, ref py, pw, PcInk, bold: true);
                if (more.Length > 0) PcPara(more, 20, px, ref py, pw, PcInk);
                low = Mathf.Min(low, py);
            }
            Way(x, "cds16", "BURN TO CD", "The video store pays " + MenuKit.Money(Tapes.Price(f)) + " for it.", "The disc stays on your desk until you sell it at the store.");
            bool second = level > 0 && level < RaceFootage.Level(f);
            if (letters) Way(x + half + G, "site16", name, "They write back in a few days. If they like it, it is on their site for the month and brings " + (mag == RaceFootage.LegalMagId ? "racing" : "street") + " rep, no money.",
                "They may say no. It cannot go to CD after that either.");
            else if (level > 0) Way(x + half + G, "site16", name, "They would give it " + RaceFootage.LevelWord(level) + "." + (second ? " This month's cover is yours already." : ""), RaceFootage.Promise(S, mag, level));
            else Way(x + half + G, "site16", name, "\"" + RaceFootage.NoThanks(f) + "\"", "");
            low = Mathf.Max(low - 6f, foot + 46f + 12f + bh);
            float boxFoot = low - bh - 12f;
            foreach (float bx in new[] { x, x + half + G })
            {
                var r = PcRect(body, bx == x ? "FootCd" : "FootMag", bx, y, half, y - boxFoot, PcField);
                PcBevel(r, false);
                r.transform.SetSiblingIndex(behind);
            }
            PcButton("BURN TO CD", x + 14f, low, pw, bh, () =>
            {
                var d = RaceFootage.Burn(S, f, out string why);
                footChoose = false;
                shelfCache = null;
                focusAfterRebuild = "foot_" + f.id;
                Rebuild();
                Toast(d != null ? "BURNED TO CD. IT IS ON YOUR DESK." : why);
            }).gameObject.name = "Btn_foot_burn";
            if (level > 0) PcButton("SEND IT TO " + name, x + half + G + 14f, low, pw, bh, () =>
            {
                if (letters)
                {
                    var sent = RaceFootage.Send(S, f, out string no);
                    footChoose = false;
                    shelfCache = null;
                    focusAfterRebuild = "foot_" + f.id;
                    Rebuild();
                    Toast(sent != null ? "SENT TO " + name + ". THEY WRITE BACK IN A FEW DAYS." : no);
                    return;
                }
                var u = RaceFootage.Publish(S, f, out int gain, out string why);
                footChoose = false;
                shelfCache = null;
                if (u == null) { Rebuild(); Toast(why); return; }
                OpenSite(Places.ById(mag));
                Toast(name + " RAN IT: " + RaceFootage.LevelWord(u.level).ToUpperInvariant() +
                      (gain > 0 ? ".  " + (mag == RaceFootage.LegalMagId ? "RACING REP +" : "STREET REP +") + gain : "."));
            }).gameObject.name = "Btn_foot_send";
            PcButton("BACK TO THE FOLDER", x, boxFoot - 8f, Mathf.Min(cw, 260f), 38f, () => { footChoose = false; focusAfterRebuild = "foot_way"; Rebuild(); }).gameObject.name = "Btn_foot_back";
            if (pcDrawing != null && !pcDrawing.max && !pcCompact) PcFrameEnd(boxFoot - 8f - 38f - 12f);   // the window ends under the button, as a question's does
        }

        // =================== the discs on the desk ===================

        partial void BuildCds()
        {
            PcBox(out float left, out float w, out float top, out float h);
            float y = PcDeskFrame("CDs", left, top, w, h, pcCompact ? 28f : 32f);
            float x = left + 12f, cw = w - 24f, foot = top - h + 12f;
            var discs = S.discs ?? new List<FootageDisc>();
            var dynos = DynoCds;   // the dyno's discs under the films: they open, nobody buys them
            int more = dynos != null ? dynos.Count : 0;
            if (discs.Count + more == 0)
            {
                PcPara("No discs on the desk. BURN TO CD, in Race Footage, puts one here until you sell it.", 20, x, ref y, cw, PcInk);
                return;
            }
            float BH = discs.Count > 0 ? 42f : -8f;
            float rowH = pcCompact ? 46f : 50f, room = y - foot - BH - 8f;
            var box = PcRect(body, "CdBox", x, y, cw, room, PcField);
            int fit = FootPages(discs.Count + more, room, rowH, ref discPage, out int pages), sum = 0;
            foreach (var d in discs) sum += d.price;
            for (int i = 0; i < fit && discPage * fit + i < discs.Count; i++)
            {
                var d = discs[discs.Count - 1 - (discPage * fit + i)];   // the newest first
                FootRow("Disc_" + i, "cds16", d.title, "Burned " + RaceFootage.DayOf(d.day), MenuKit.Money(d.price), "", x + 2f, y - 2f - i * rowH, cw - 4f, rowH, false, i % 2 == 1, null);
            }
            for (int i = 0; i < fit && discPage * fit + i < discs.Count + more; i++)
            {
                int k = discPage * fit + i - discs.Count;
                if (k < 0) continue;
                var d = dynos[dynos.Count - 1 - k];
                FootRow("Btn_dynocd_" + d.id, "cds16", d.title, "Burned " + RaceFootage.DayOf(d.day), "DYNO", "OPEN", x + 2f, y - 2f - i * rowH, cw - 4f, rowH, false, i % 2 == 1, () => DynoOpenDisc(d));
            }
            if (pages > 1) FootTurn(x, foot + BH + 8f, cw, discPage, pages, p => discPage = p);
            PcBevel(box, false);
            if (discs.Count == 0) return;
            PcButton("TAKE " + (discs.Count == 1 ? "IT" : "THEM") + " TO THE VIDEO STORE:  " + MenuKit.Money(sum), x, foot + BH, cw, BH,
                () => { armKey = null; discPage = 0; tab = "videostore"; Rebuild(); }).gameObject.name = "Btn_cds_store";
        }

        /// <summary>THE VIDEO STORE'S COUNTER, in person: the clerk takes a disc and pays for it. One press each: nothing is
        /// lost by it.</summary>
        void BuildDiscStore()
        {
            float y = -14f;
            PageHeader(ref y, "VIDEO STORE");
            MenuKit.Para(body, "RENTALS  ·  NEW RELEASES  ·  WE BUY RACES ON CD. The clerk keeps a rack of local racing behind the counter.",
                20, new Vector2(0.5f, 1f), new Vector2(ColL, y), out float ih, TextAnchor.UpperLeft, MenuKit.Dim, ColW);
            y -= ih + 12f;
            var discs = S.discs ?? new List<FootageDisc>();
            if (discs.Count == 0)
            {
                MenuKit.Para(body, "You have no discs to sell. BURN TO CD, in Race Footage on your computer, makes one.", 20,
                    new Vector2(0.5f, 1f), new Vector2(ColL, y), out _, TextAnchor.UpperLeft, Color.white, ColW);
                return;
            }
            int sum = 0;
            foreach (var d in discs) sum += d.price;
            if (discs.Count > 1)
            {
                MenuKit.Button(body, "SELL ALL " + discs.Count + " FOR " + MenuKit.Money(sum), new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, ColW), y),
                    new Vector2(ColW, 50f), () =>
                    {
                        int got = 0, n = 0;
                        foreach (var d in new List<FootageDisc>(discs)) if (RaceFootage.Sell(S, d)) { got += d.price; n++; }
                        Rebuild();
                        Toast(n + " DISCS SOLD FOR " + MenuKit.Money(got));
                    }, 20, GoBg).gameObject.name = "Btn_disc_all";
                y -= 60f;
            }
            const float RowH = 54f, Gap = 6f;
            int fit = ListRowsThatFit(y, RowH + Gap, Gap), pages = Mathf.Max(1, (discs.Count + fit - 1) / fit);
            discPage = Mathf.Clamp(discPage, 0, pages - 1);
            int shown = 0;
            for (int i = 0; i < fit && discPage * fit + i < discs.Count; i++, shown++)
            {
                var d = discs[discs.Count - 1 - (discPage * fit + i)];
                var row = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, ColW), y), new Vector2(ColW, RowH), () =>
                {
                    bool ok = RaceFootage.Sell(S, d);
                    Rebuild();
                    Toast(ok ? "SOLD: " + d.title.ToUpperInvariant() + " FOR " + MenuKit.Money(d.price) : "THE CLERK CANNOT TAKE IT");
                }, 20);
                row.gameObject.name = "Btn_disc_" + i;
                const float RW = 150f;
                var t = MenuKit.Label(row.transform, d.title, 20, new Vector2(0f, 0.5f), new Vector2(18f, 0f), TextAnchor.MiddleLeft, Color.white, ColW - RW - 44f, height: 30f, bold: true);
                t.raycastTarget = false;
                MenuKit.FitOneLine(t, ColW - RW - 44f);
                MenuKit.Label(row.transform, "SELL  " + MenuKit.Money(d.price), 20, new Vector2(1f, 0.5f), new Vector2(-18f, 0f), TextAnchor.MiddleRight, MenuKit.Accent, RW, height: 30f, bold: true).raycastTarget = false;
                y -= RowH + Gap;
            }
            ListPagerFoot(discPage, pages, discs.Count, shown, d => { discPage += d; Rebuild(); });
        }

        // =================== a magazine's page ===================

        /// <summary>LOW BEAM or LAP CHART in the browser: this month's cover, the player's stories they ran, and how to send one.</summary>
        void SiteMagazine(Place p, ref float cy, float px, float pw)
        {
            MagThisMonth(p, ref cy, px, pw);   // with a WATCH on each: LifeHomeScreen.MagAnswer.cs
            var ran = new List<FootageUse>();
            int month = TrackRecords.MonthKey(S.day);
            if (S.footage != null)
                for (int i = S.footage.Count - 1; i >= 0; i--)
                {
                    var u = S.footage[i];
                    if (u == null || u.mag != p.id) continue;
                    if (RaceFootage.Waits(u)) PcPara("WITH US NOW:  " + u.title + ".  You will hear from us by " + RaceFootage.DayOf(u.day + RaceFootage.AnswerTo) + ".", 20, px, ref cy, pw, PcInk);
                    else if (u.level > 0 && TrackRecords.MonthKey(RaceFootage.RanOn(u)) != month && ran.Count < 6) ran.Add(u);
                }
            if (ran.Count > 0)
            {
                PcPara("FROM YOU, BEFORE", 20, px, ref cy, pw, PcAccentInk, bold: true);
                foreach (var u in ran)
                {
                    PcPara(u.head, 20, px, ref cy, pw, PcInk, bold: true);
                    PcPara(u.title + ".  " + (u.level == RaceFootage.Cover ? "The cover" : u.level == RaceFootage.Page ? "A full page" : "A mention") + ", " + RaceFootage.DayOf(RaceFootage.RanOn(u)), 20, px, ref cy, pw, PcDim);
                }
                cy -= 6f;
            }
            PcPara("SEND US YOUR FOOTAGE", 20, px, ref cy, pw, PcAccentInk, bold: true);
            PcPara(p.id == RaceFootage.LegalMagId
                ? "Sanctioned races only. We want a pass, two cars door to door, a finish you have to measure. Pick the race in RACE FOOTAGE and send it in."
                : "Street races only. We want a pass, two cars door to door, a slide, a finish you have to measure. Pick the race in RACE FOOTAGE and send it in.",
                20, px, ref cy, pw, PcInk);
            PcButton("OPEN RACE FOOTAGE", px, cy, Mathf.Min(pw, 300f), 42f, () => { ToRecordings(); Rebuild(); }).gameObject.name = "Btn_mag_folder";
            cy -= 52f;
        }
    }
}
