using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// TRACK TIMES (v35, owner 2026-12-23): one track on one screen - its record in gold, the month's board beside it,
    /// the player's own time, and under them the NOW card with the car and SOLO RUN. The class shown is the picked car's
    /// until another is pressed. Two more views of the same page: MY TIMES (every board he is on this month) and a
    /// month's result, which opens by itself once when there is one. Reached from the race page and, once the day's
    /// purse race is run, from the house's race row; a finished run comes home to it. The rules: TrackRecords.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>"" one track, "mine" the player's times, "result" the last month's.</summary>
        string recView = "";
        /// <summary>The track on the page, by id ("" = the race page's own).</summary>
        string recTrack = "";
        /// <summary>The class pressed, for the car it was pressed with (another car shows its own again); -1 = the car's.</summary>
        int recCls = -1;
        string recClsCar = "";
        string recFrom = "main";
        int recPage;
        /// <summary>The career whose run is still to be shown: a crash after the line can put the hospital or a write-off first.</summary>
        LifeState recRunOf;

        static readonly Color RecGold = new Color(1f, 0.80f, 0.30f, 1f), RecGoldBg = new Color(0.27f, 0.20f, 0.05f, 1f);
        static readonly Color RecGreen = new Color(0.48f, 0.88f, 0.48f, 1f), RecRed = new Color(1f, 0.48f, 0.40f, 1f);

        // =================== hooks the shared screen calls ===================

        /// <summary>A month's result the player has not seen takes the house's first page, once.</summary>
        void RecordsGate()
        {
            if (tab == "records") recRunOf = null;
            else if (tab == "main" && !wizard && popup == null && recRunOf != null)
            {
                if (recRunOf == S && S.cars.Count > 0) RecordsAfterRun();
                recRunOf = null;
            }
            if (tab != "main" || wizard || popup != null || S == null || S.cars.Count == 0 || !TrackRecords.ResultWaiting(S)) return;
            tab = "records";
            recView = "result";
            recFrom = "main";
            recPage = 0;
        }

        /// <summary>Home from a solo run: its own track and class, with the run on it.</summary>
        void RecordsAfterRun()
        {
            var o = TrackRecords.Last;
            if (!TrackRecords.On || o == null) return;
            recRunOf = S;
            recTrack = TrackRecords.TrackOf(o.key);
            recCls = TrackRecords.ClassIn(o.key);
            recClsCar = S.activeCar;
            recView = "";
            recFrom = "main";
            tab = "records";
        }

        void OpenRecords(string trackId, string from)
        {
            recTrack = trackId ?? "";
            recView = "";
            recCls = -1;
            recFrom = from;
            recPage = 0;
            TrackRecords.Last = null;
            tab = "records";
            Rebuild();
        }

        /// <summary>BACK from a list of times is the track they were opened from; a month's result is a door out.</summary>
        bool RecordsBack()
        {
            if (tab != "records" || recView != "mine") return false;
            recView = "";
            Rebuild();
            return true;
        }

        /// <summary>The race page's strip: what a run alone is up against on this road.</summary>
        void RecordsStrip(TrackCatalog.TrackDef t, float x, ref float y, float w, float h)
        {
            if (!TrackRecords.On || !TrackRecords.HasBoard(t.id)) return;
            int cls = TrackRecords.ClassOf(S.ActiveCar);
            var beat = TrackRecords.ToBeat(S, t.id, cls, out string what);
            var b = CdButton("Btn_TRACK_TIMES", x, y, w, h, CdPressBg, () => OpenRecords(t.id, "prerace"), 10f);
            var p = b.transform;
            float d = h - 14f, l = -w * 0.5f;
            CdGlyph(p, "clock", l + 10f, -7f, d, MenuKit.Accent);
            string pays = "MONTH PAYS " + MenuKit.Money(TrackRecords.PrizeFor(t.id));
            float pw = w > 520f ? CdPillW(pays) : 0f;
            float tx = l + d + 20f, tw = w - d - 20f - 34f - (pw > 0f ? pw + 12f : 0f), half = tw * 0.46f;
            EvLine("SOLO RUN FOR A TIME", 22, tx, 0f, half - 8f, h, Color.white, TextAnchor.MiddleLeft, true, p);
            if (beat != null)
                EvLine((beat.player ? "YOURS " : "BEAT ") + TrackRecords.Clock(beat.ms) + (beat.player ? "" : "  ·  " + beat.name), 20, tx + half, 0f, tw - half, h,
                    beat.player ? RecGreen : MenuKit.Accent, TextAnchor.MiddleRight, true, p);
            if (pw > 0f) CdPill(p, pays, l + w - 34f, -(h - 28f) * 0.5f, StGoodBg);
            CdChevron(p, l + w - 10f, 0f, h);
            y -= h + 8f;
        }

        // =================== the page ===================

        void BuildRecords()
        {
            if (!TrackRecords.On) { tab = "main"; BuildMain(); return; }
            if (recView == "mine" || recView == "result") { BuildRecList(recView == "result"); return; }
            if (string.IsNullOrEmpty(recTrack) || !TrackCatalog.TryIndexOf(recTrack, out int venue) || !TrackCatalog.Offered(venue) || !TrackRecords.HasBoard(recTrack))
            {
                venue = TrackCatalog.Offered(S.trackIndex) ? S.trackIndex : TrackCatalog.FirstOffered();
                recTrack = TrackCatalog.At(venue).id;
            }
            BuildRecTrack(venue);
        }

        int RecClass()
        {
            if (recCls >= 0 && recClsCar == S.activeCar) return recCls;
            return TrackRecords.ClassOf(S.ActiveCar);
        }

        void RecStep(int d)
        {
            TrackCatalog.TryIndexOf(recTrack, out int i);
            for (int k = 0; k < TrackCatalog.Count; k++)
            {
                i = TrackCatalog.StepOffered(i, d);
                if (TrackRecords.HasBoard(TrackCatalog.At(i).id)) break;
            }
            recTrack = TrackCatalog.At(i).id;
            TrackRecords.Last = null;
            Rebuild();
        }

        void BuildRecTrack(int venue)
        {
            var t = TrackCatalog.At(venue);
            int cls = RecClass(), carCls = TrackRecords.ClassOf(S.ActiveCar);
            float top = CdTop, foot = CdFloor + NowCardH(ColW) + CdGap;
            float head = CdTight ? 50f : 60f, y1 = top - head - 8f, room = y1 - foot;
            float lw = Mathf.Floor(ColW * 0.45f), rx = ColL + lw + CdGap, rw = ColW - lw - CdGap;

            // ---- which track ----
            const float Aw = 52f;
            for (int k = 0; k < 2; k++)
            {
                int d = k == 0 ? -1 : 1;
                var b = CdButton(k == 0 ? "Btn_rec_prev" : "Btn_rec_next", k == 0 ? ColL : ColL + lw - Aw, top, Aw, head, CdPressBg, () => RecStep(d), 10f);
                EvLine(k == 0 ? "<" : ">", 30, -Aw * 0.5f, 0f, Aw, head, MenuKit.Accent, TextAnchor.MiddleCenter, true, b.transform, 1f);
            }
            float nx = ColL + Aw + 12f, nw = lw - 2f * (Aw + 12f), nh = CdTight ? 28f : 32f, ny = top - (head - nh - 22f) * 0.5f;
            EvLine(t.name, 28, nx, ny, nw, nh, Color.white, TextAnchor.MiddleCenter);
            string whose = Clubs.HeldLine(S, venue);   // (clubs152)
            EvLine((whose != null ? whose + "  ·  " : "") + VenueNumbers(t).ToUpperInvariant(), 20, nx, ny - nh, nw, 22f, EvSilver, TextAnchor.MiddleCenter, false, null, 0.86f);

            // ---- which class, and the player's own list ----
            const float G = 8f;
            const int Tabs = TrackRecords.Classes + 1;   // the classes, and the player's own list
            float cw = (rw - (Tabs - 1) * G) / Tabs;
            for (int at = 0; at < TrackRecords.Classes; at++)
            {
                int c = TrackRecords.ClassOrder[at], pick = c;
                bool on = c == cls;
                float x = rx + at * (cw + G);
                var b = CdButton("Btn_rec_class_" + c, x, top, cw, head, on ? MenuKit.Accent : CdPressBg, () => { recCls = pick; recClsCar = S.activeCar; Rebuild(); }, 10f);
                Color ink = on ? EvInk : Color.white;
                float cy = -(head - 48f) * 0.5f;
                EvLine(TrackRecords.ClassNames[c], 24, -cw * 0.5f + 8f, cy, cw - 16f, 28f, ink, TextAnchor.MiddleCenter, true, b.transform);
                EvLine(c == carCls ? "YOUR CAR" : cw < 130f ? TrackRecords.ClassRulesShort[c] : TrackRecords.ClassRules[c], 20, -cw * 0.5f + 8f, cy - 26f, cw - 16f, 22f,
                    c == carCls ? (on ? EvInk : MenuKit.Accent) : on ? EvInk : new Color(1f, 1f, 1f, 0.75f), TextAnchor.MiddleCenter, c == carCls, b.transform, 0.84f);
            }
            var standing = TrackRecords.Standing(S, TrackRecords.MonthKey(S.day), S.day);
            int held = 0, pay = 0;
            foreach (var r in standing) { if (r.place == 1) held++; pay += r.prize; }
            {
                float x = rx + (Tabs - 1) * (cw + G);
                var b = CdButton("Btn_rec_mine", x, top, cw, head, CdPressBg, () => { recView = "mine"; recPage = 0; Rebuild(); }, 10f);
                bool slim = cw < 150f;   // a narrow window: the money alone, and no arrow
                float cy = -(head - 48f) * 0.5f, iw = cw - (slim ? 12f : 34f), il = -cw * 0.5f + (slim ? 6f : 8f);
                EvLine("MY TIMES", 24, il, cy, iw, 28f, Color.white, TextAnchor.MiddleCenter, true, b.transform);
                EvLine(held > 0 ? (slim ? "" : "LEAD " + held + "  ·  ") + MenuKit.Money(pay) : standing.Count > 0 ? "ON " + standing.Count + (slim ? "" : standing.Count == 1 ? " BOARD" : " BOARDS") : "NONE YET", 20,
                    il, cy - 26f, iw, 22f, held > 0 ? RecGreen : EvSilver, TextAnchor.MiddleCenter, false, b.transform, 0.84f);
                if (!slim) CdChevron(b.transform, cw * 0.5f - 8f, 0f, head);
            }

            float h1 = Mathf.Round((room - CdGap) * 0.57f);
            RecRecordCard(t, cls, ColL, y1, lw, h1);
            RecMineCard(t, cls, ColL, y1 - h1 - CdGap, lw, room - CdGap - h1);
            RecBoard(t, cls, rx, y1, rw, room);

            float ny2 = CdFloor + NowCardH(ColW);
            NowCard(SoloNow(t, venue, carCls), ColL, ref ny2, ColW);
        }

        /// <summary>The track's record: gold, the biggest number on the page.</summary>
        void RecRecordCard(TrackCatalog.TrackDef t, int cls, float x, float y, float w, float h)
        {
            var rec = TrackRecords.Record(S, t.id, cls);
            if (rec == null) return;
            CdFrame("TrackRecord", x, y, w, h, RecGold, RecGoldBg);
            // the road, from above, where the card is tall enough for one
            float map = h - 20f;
            if (w - map - 38f < 270f) map = 0f;   // a narrow window keeps the words
            else RouteMap.Build(body, t, new Vector2(0.5f, 1f), new Vector2(x + w - map - 10f, y - 10f), map);
            float tx = x + 16f, tw = w - map - (map > 0f ? 38f : 32f);
            float big = CdTight ? 42f : 58f, all = 24f + big + 26f + 24f, cy = y - (h - all) * 0.5f;
            CdGlyph(null, "star", tx, cy, 24f, RecGold);
            EvLine(TrackRecords.ClassNames[cls] + " TRACK RECORD", 20, tx + 30f, cy, tw - 30f, 24f, RecGold);
            cy -= 24f;
            EvLine(TrackRecords.Clock(rec.ms), CdTight ? 40 : 54, tx, cy, tw, big, Color.white, TextAnchor.MiddleLeft, true, null, 0.92f);
            cy -= big;
            string who = rec.player ? "YOU" : rec.name;
            float ww = Mathf.Min(tw * 0.4f, EvTextW(who, 24, true) * EvSq + 10f);
            EvLine(who, 24, tx, cy, ww, 26f, rec.player ? RecGreen : MenuKit.Accent);
            EvLine(CarNameFor(ShortCar(rec.car), 20, tw - ww), 20, tx + ww, cy, tw - ww, 26f, Color.white, TextAnchor.MiddleLeft, false, null, 0.86f);
            cy -= 26f;
            EvLine(TrackRecords.DateWord(rec.day, S.day) + "  ·  " + RecPace(t.id, rec.ms) + (rec.road.Length > 0 ? "  ·  " + rec.road : ""), 20, tx, cy, tw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
        }

        /// <summary>"94 MPH AVG", in the player's units.</summary>
        static string RecPace(string track, int ms) => ms <= 0 ? "" :
            Mathf.RoundToInt(SpeedUnits.FromKmh(TrackRecords.Meters(track) / (ms * 0.001f) * 3.6f)) + SpeedUnits.Suffix.ToUpperInvariant() + " AVG";

        /// <summary>The player here: the run just made when there is one, else his best.</summary>
        void RecMineCard(TrackCatalog.TrackDef t, int cls, float x, float y, float w, float h)
        {
            var o = TrackRecords.Last;
            if (o != null && o.key != TrackRecords.Key(t.id, cls)) o = null;
            var mine = TrackRecords.Mine(S, t.id, cls);
            bool any = mine != null && mine.all != null && mine.all.Has;
            float pad = 14f, tx = x + pad, tw = w - 2f * pad;
            if (o == null)
            {
                CdPanel("RecYou", x, y, w, h);
                float all0 = 24f + 34f + 24f, y0 = y - (h - all0) * 0.5f;
                CdName(any ? "YOUR BEST" : "YOU HAVE NO TIME HERE", tx, y0, tw * 0.6f);
                if (!any)
                {
                    EvLine("THE MONTH PAYS " + MenuKit.Money(TrackRecords.PrizeFor(t.id)) + ", THE RECORD " + MenuKit.Money(TrackRecords.BonusFor(t.id)), 24, tx, y0 - 26f, tw, 32f, Color.white);
                    EvLine("THE WHOLE ROAD  ·  NO CRASH  ·  NO RESET", 20, tx, y0 - 58f, tw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
                    return;
                }
                var rec = TrackRecords.Record(S, t.id, cls);
                EvLine(TrackRecords.Clock(mine.all.ms), 30, tx, y0 - 24f, tw * 0.45f, 34f, Color.white);
                EvLine(rec.player ? "IT IS THE RECORD" : TrackRecords.Gap(mine.all.ms - rec.ms) + " OFF THE RECORD", 22, tx + tw * 0.45f, y0 - 24f, tw * 0.55f, 34f,
                    rec.player ? RecGreen : MenuKit.Accent, TextAnchor.MiddleRight);
                EvLine(CarNameFor(ShortCar(TrackRecords.CarLabel(mine.all.car)), 20, tw * 0.6f) + "  ·  " + LifeRules.LogDate(mine.all.day) + (string.IsNullOrEmpty(mine.all.road) ? "" : "  ·  " + mine.all.road),
                    20, tx, y0 - 58f, tw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
                return;
            }
            // ---- the run just made ----
            bool good = o.clean && (o.record || o.place == 1);
            CdFrame("RecRun", x, y, w, h, !o.clean ? StBadBg : good ? RecGreen : MenuKit.Accent, !o.clean ? new Color(0.24f, 0.09f, 0.08f, 1f) : CdPanelBg);
            float all = 24f + 36f + 24f, cy = y - (h - all) * 0.5f;
            CdName("YOUR RUN", tx, cy, tw * 0.5f);
            string word = !o.clean ? "DOES NOT COUNT" : o.record ? "TRACK RECORD" : o.bettered ? "YOUR RECORD, FASTER" : o.monthBest ? TrackRecords.Ordinal(o.place).ToUpperInvariant() + " THIS MONTH" : "NOT YOUR BEST";
            CdPill(body, word, x + w - pad, cy, !o.clean ? StBadBg : o.record ? StSoonBg : good ? StGoodBg : StNoneBg);
            cy -= 26f;
            EvLine(TrackRecords.Clock(o.ms), 32, tx, cy, tw * 0.45f, 34f, Color.white);
            string gap = !o.clean || o.other.Length == 0 ? "" : o.gapMs <= 0 ? TrackRecords.Gap(o.gapMs) + " UNDER " + o.other : TrackRecords.Gap(o.gapMs) + " OFF " + o.other;
            EvLine(gap, 24, tx + tw * 0.45f, cy, tw * 0.55f, 34f, o.gapMs <= 0 ? RecGreen : RecRed, TextAnchor.MiddleRight);
            cy -= 34f;
            string says = !o.clean ? (o.why.Length > 0 ? o.why : "NO TIME")
                : TrackRecords.ResultWaiting(S) ? "THE MONTH ENDED TONIGHT: THE PRIZES ARE PAID"
                : o.bonus > 0 ? "THE RECORD PAID " + MenuKit.Money(o.bonus)
                : o.place == 1 ? "HOLD IT TO THE 1ST: " + MenuKit.Money(TrackRecords.PrizeFor(t.id))
                : TrackRecords.DaysLeft(S.day) + (TrackRecords.DaysLeft(S.day) == 1 ? " DAY" : " DAYS") + " LEFT TO GO FASTER";
            EvLine(says, 20, tx, cy, tw, 24f, !o.clean ? RecRed : o.bonus > 0 ? RecGold : EvSilver, TextAnchor.MiddleLeft, o.bonus > 0 || !o.clean, null, 0.86f);
        }

        /// <summary>The month's board: a card a driver, fastest first.</summary>
        void RecBoard(TrackCatalog.TrackDef t, int cls, float x, float y, float w, float h)
        {
            var board = TrackRecords.Board(S, t.id, cls);
            int left = TrackRecords.DaysLeft(S.day);
            string pays = "PAYS " + MenuKit.Money(TrackRecords.PrizeFor(t.id));
            float pw = CdPill(body, pays, x + w, y - 1f, StGoodBg);
            string monthWord = TrackRecords.MonthName(TrackRecords.MonthKey(S.day)) + "'S BOARD";
            EvLine(monthWord, 24, x + 4f, y, w * 0.42f, 30f, Color.white);
            EvLine(left == 1 ? "LAST DAY" : left + " DAYS LEFT", 20, x + w * 0.42f, y, w - w * 0.42f - pw - 12f, 30f, left <= 4 ? MenuKit.Accent : EvSilver, TextAnchor.MiddleRight, false, null, 0.86f);
            float top = y - 36f, room = h - 36f;
            const int Rows = 5;   // four rivals of a class and the player
            float pitch = room / Rows, rh = pitch - 5f;
            if (board.Count == 0)
            {
                CdPanel("RecEmpty", x, top, w, room);
                float cy = top - (room - 62f) * 0.5f;
                EvLine("NOBODY HAS RUN IT YET THIS MONTH", 26, x + 16f, cy, w - 32f, 32f, Color.white, TextAnchor.MiddleCenter);
                EvLine("THE FASTEST ON THE LAST DAY IS PAID ON THE 1ST", 20, x + 16f, cy - 34f, w - 32f, 26f, EvSilver, TextAnchor.MiddleCenter, false, null, 0.86f);
                return;
            }
            bool me = false;
            for (int i = 0; i < board.Count && i < Rows; i++)
            {
                me |= board[i].player;
                RecRow(board[i], i + 1, board[0].ms, x, top - i * pitch, w, rh);
            }
            if (!me && board.Count < Rows)
            {
                // the player's place on the board, still empty
                float ry = top - board.Count * pitch;
                CdPanel("RecYouNone", x, ry, w, rh, new Color(CdAmberBg.r, CdAmberBg.g, CdAmberBg.b, 0.45f));
                EvLine("YOU  ·  NO TIME THIS MONTH", 22, x + 58f, ry, w - 70f, rh, MenuKit.Accent);
            }
        }

        void RecRow(TrackRecords.Row r, int place, int leadMs, float x, float y, float w, float h)
        {
            CdPanel("RecRow", x, y, w, h, r.player ? CdAmberBg : CdPanelBg);
            float d = Mathf.Min(h - 6f, 40f), by = y - (h - d) * 0.5f;
            bool first = place == 1;
            EvRound(body, "RecPlace", x + 8f, by, d, d, first ? RecGold : EvPill, d * 0.5f);
            EvLine(place.ToString(), 22, x + 8f, by, d, d, first ? EvInk : Color.white, TextAnchor.MiddleCenter, true, null, 1f);
            float right = x + w - 12f;
            const float TimeW = 108f, GapW = 78f, DateW = 62f;
            EvLine(TrackRecords.Clock(r.ms), 26, right - TimeW, y, TimeW, h, first ? RecGold : Color.white, TextAnchor.MiddleRight);
            right -= TimeW + 8f;
            EvLine(first ? "" : "+" + TrackRecords.Gap(r.ms - leadMs), 20, right - GapW, y, GapW, h, EvSilver, TextAnchor.MiddleRight, false);
            right -= GapW + 8f;
            if (w > 540f)
            {
                EvLine(LifeRules.LogDate(r.day), 20, right - DateW, y, DateW, h, EvSilver, TextAnchor.MiddleRight, false);
                right -= DateW + 8f;
            }
            if (r.road.Length > 0) right -= CdPill(body, r.road, right, y - (h - 26f) * 0.5f, StWaitBg, 26f) + 8f;
            float l = x + 8f + 40f + 10f, tw = right - l;
            Color ink = r.player ? MenuKit.Accent : Color.white;
            if (h >= 54f)
            {
                float cy = y - (h - 50f) * 0.5f;
                EvLine(r.name, 24, l, cy, tw, 27f, ink);
                EvLine(CarNameFor(ShortCar(r.car), 20, tw), 20, l, cy - 26f, tw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
                return;
            }
            float nw = Mathf.Min(tw * 0.5f, EvTextW(r.name, 22, true) * EvSq + 10f);
            EvLine(r.name, 22, l, y, nw, h, ink);
            EvLine(CarNameFor(ShortCar(r.car), 20, tw - nw), 20, l + nw, y, tw - nw, h, EvSilver, TextAnchor.MiddleLeft, false, null, 0.84f);
        }

        // =================== the run ===================

        /// <summary>The solo run as a now card: alone, this block, from the start line.</summary>
        NowThing SoloNow(TrackCatalog.TrackDef t, int venue, int carCls)
        {
            int hour = PreRaceHour();
            string road = Seasons.RoadWord(Seasons.At(S.day, hour, t.id).road);
            var beat = TrackRecords.ToBeat(S, t.id, carCls, out string what);
            return new NowThing
            {
                key = "solo",
                tag = "THIS BLOCK  ·  " + LifeRules.SlotNames[S.slotIndex],
                title = "YOU AND THE CLOCK",
                line = TimeOfDay.Label(hour) + "  ·  ROAD " + road + "  ·  NO TRAFFIC",
                refusal = c => CarStays(c, LifeRules.RequiredFuelPct(t, c)),
                fits = TrackRecords.ClassNames[carCls] + " CLASS",
                goLabel = "SOLO RUN",
                // whose time it is: the month's leader, or with nobody ahead of him the record
                goUnder = beat == null ? "TAKES THIS BLOCK"
                    : (beat.player ? "YOUR RECORD: " : what == "TRACK RECORD" ? "THE RECORD: " : "BEAT " + beat.name + ": ") + TrackRecords.Clock(beat.ms),
                go = () => StartSoloRun(venue, hour),
            };
        }

        /// <summary>
        /// The run itself: the picked car alone on the track, from the green to the flag. Like a race it is the block;
        /// unlike one it has no field, no traffic, no purse and does not use up the day's race. The class is the car's
        /// as it leaves the house, and the time to beat is written down here, so the road shows the same one all the way.
        /// </summary>
        void StartSoloRun(int venue, int hour)
        {
            if (!CarIsHere() || !VenueHere(venue)) return;
            var t = TrackCatalog.At(venue);
            if (S.ActiveCar == null || !TrackRecords.HasBoard(t.id)) return;
            if (AskTime("THE RUN", "RUN ANYWAY", () => StartSoloRun(venue, hour), "race")) return;
            driveUnpaid = false;
            TrackRecords.Last = null;
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.CarId = S.activeCar;
            RaceHandoff.CarSpecId = S.ActiveCar.specId;
            RaceHandoff.TrackIndex = venue;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.InSlot(hour, S.slotIndex) ? hour : RaceHour();
            raceHourPick = -1;
            RaceHandoff.TrafficLevel = TrafficLevels.None;
            RaceHandoff.StartFuelPct = S.ActiveCar.fuel;
            RaceHandoff.Solo = true;
            RaceHandoff.RecordRun = true;
            RaceHandoff.RunClass = TrackRecords.ClassOf(S.ActiveCar);
            var beat = TrackRecords.ToBeat(S, t.id, RaceHandoff.RunClass, out string what);
            if (beat != null)
            {
                RaceHandoff.RunTargetMs = beat.ms;
                RaceHandoff.RunTargetName = beat.player ? "YOUR OWN" : beat.name;
                RaceHandoff.RunTargetWhat = what;
                RaceHandoff.RunTargetSplits = beat.splits;
            }
            FillCarRequest();
            LifeSimManager.Save();
            SceneGate.Load(TrackCatalog.SceneIndex(venue));
        }

        // =================== the player's times, and a month's result ===================

        void BuildRecList(bool result)
        {
            var list = new List<BoardResult>();
            int month = result ? S.recResultsMonth : TrackRecords.MonthKey(S.day);
            if (result)
            {
                list.AddRange(S.recResults);
                if (!S.recResultsSeen) { S.recResultsSeen = true; LifeSimManager.Save(); }
            }
            else
            {
                list.AddRange(TrackRecords.Standing(S, month, S.day));
                // the boards he has run before and not this month: his best, and whether it is the record
                foreach (var b in S.recBoards)
                    if (b != null && b.all != null && b.all.Has && TrackRecords.HasBoard(TrackRecords.TrackOf(b.key)) && !list.Exists(r => r.key == b.key))
                        list.Add(new BoardResult { key = b.key, ms = b.all.ms, car = b.all.car });
            }
            int held = 0, sum = 0, paid = 0;
            foreach (var r in list) { if (r.place == 1) held++; if (r.prize > 0) { paid++; sum += r.prize; } }

            float y = CdTop;
            float hh = CdTight ? 62f : 76f;
            CdFrame("RecHead", ColL, y, ColW, hh, held > 0 ? RecGold : MenuKit.Accent, held > 0 ? RecGoldBg : CdPanelBg);
            string mn = TrackRecords.MonthName(month);
            string title = result ? mn + " IS OVER" : "MY TIMES";
            string says = result
                ? held == 0 ? "NO BOARD HELD THIS TIME: THE FASTEST ON THE LAST DAY IS PAID"
                  : held + (held == 1 ? " BOARD HELD" : " BOARDS HELD") + (held > paid ? ", THE BEST " + paid + " PAID" : "") + "  ·  +" + paid * TrackRecords.MonthRep + " STREET REP"
                : list.Count == 0 ? "NONE YET: PICK A TRACK AND MAKE A SOLO RUN"
                  : held == 0 ? "YOU LEAD NO BOARD THIS MONTH" : "YOU LEAD " + held + (held == 1 ? " BOARD" : " BOARDS") + "  ·  THE BEST " + TrackRecords.PaidBoards + " PAY ON THE 1ST";
            string money = result ? "PAID " + MenuKit.Money(sum) : "IF IT ENDED TODAY: " + MenuKit.Money(sum);
            float mw = Mathf.Min(ColW * 0.4f, EvTextW(money, 28, true) * EvSq + 8f);
            CdIcon(null, result ? "calendar" : "clock", ColL + 14f, y - (hh - 44f) * 0.5f, 44f, new Color(0.13f, 0.11f, 0.06f, 1f), RecGold);
            float cy = y - (hh - 56f) * 0.5f, tx = ColL + 72f, tw = ColW - 72f - mw - 30f;
            EvLine(title, 28, tx, cy, tw, 32f, Color.white);
            EvLine(says, 20, tx, cy - 32f, tw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
            EvLine(money, 28, ColR - 16f - mw, y, mw, hh, sum > 0 ? RecGreen : EvSilver, TextAnchor.MiddleRight);
            y -= hh + CdGap;

            int cols = ColW >= 1100f ? 3 : 2;
            float cw = (ColW - (cols - 1) * CdGap) / cols, ch = CdTight ? 84f : 96f, pitch = ch + CdGap;
            float foot = result ? 64f : 0f;   // the result's own door out, over the pager's foot
            int rowsFit = Mathf.Max(1, Mathf.FloorToInt((BodyH - PagerFoot - foot + y + CdGap) / pitch));
            int per = rowsFit * cols, pages = Mathf.Max(1, (list.Count + per - 1) / per);
            recPage = Mathf.Clamp(recPage, 0, pages - 1);
            for (int i = recPage * per, k = 0; i < list.Count && k < per; i++, k++)
                RecCard(list[i], result, ColL + (k % cols) * (cw + CdGap), y - (k / cols) * pitch, cw, ch);
            ListPagerFoot(recPage, pages, list.Count, Mathf.Min(per, list.Count - recPage * per), d => { recPage += d; Rebuild(); });
            if (result)
            {
                float bw = Mathf.Min(420f, ColW * 0.45f);
                float by = -(BodyH - PagerFoot - 56f);
                CdAction("Btn_rec_newmonth", "THE NEW MONTH", null, ColL + (ColW - bw) * 0.5f, by, bw, 52f, MenuKit.Accent,
                    () => { recTrack = list.Count > 0 ? TrackRecords.TrackOf(list[0].key) : ""; recView = ""; recCls = -1; recFrom = "main"; Rebuild(); }, null, 26);
            }
        }

        /// <summary>One of the player's times: the track, the class, his place, and what it pays.</summary>
        void RecCard(BoardResult r, bool result, float x, float y, float w, float h)
        {
            string track = TrackRecords.TrackOf(r.key);
            int cls = TrackRecords.ClassIn(r.key);
            bool lead = r.place == 1;
            var b = CdButton("Btn_rec_" + track + "_" + cls, x, y, w, h, lead ? RecGoldBg : CdPressBg, () =>
            {
                recTrack = track; recCls = cls; recClsCar = S.activeCar; recView = "";
                TrackRecords.Last = null;
                Rebuild();
            });
            var p = b.transform;
            float l = -w * 0.5f + 12f, d = 46f, tx = l + d + 12f, tw = w - d - 36f;
            EvRound(p, "RecPlace", l, -(h - d) * 0.5f, d, d, lead ? RecGold : EvPill, d * 0.5f);
            EvLine(r.place > 0 ? TrackRecords.Ordinal(r.place) : "-", 22, l, -(h - d) * 0.5f, d, d, lead ? EvInk : Color.white, TextAnchor.MiddleCenter, true, p);
            float cy = -(h - 78f) * 0.5f;
            var rec = TrackRecords.Mine(S, track, cls) != null ? TrackRecords.Record(S, track, cls) : null;
            bool star = rec != null && rec.player;
            if (star) CdGlyph(p, "star", w * 0.5f - 34f, cy - 1f, 22f, RecGold);
            EvLine(TrackRecords.TrackName(r.key), 24, tx, cy, tw - (star ? 28f : 0f), 28f, Color.white, TextAnchor.MiddleLeft, true, p);
            cy -= 28f;
            EvLine(TrackRecords.Clock(r.ms), 22, tx, cy, tw * 0.45f, 26f, Color.white, TextAnchor.MiddleLeft, true, p);
            string right = r.prize > 0 ? (result ? "PAID " : "PAYS ") + MenuKit.Money(r.prize) : r.place == 1 ? "HELD, NOT PAID" : r.place == 0 ? "NOT THIS MONTH" : "";
            EvLine(right, 20, tx + tw * 0.45f, cy, tw * 0.55f, 26f, r.prize > 0 ? RecGreen : EvSilver, TextAnchor.MiddleRight, r.prize > 0, p);
            cy -= 26f;
            string gap = r.other.Length == 0 || r.otherMs <= 0 ? "" : r.ms <= r.otherMs ? "  ·  " + r.other + " +" + TrackRecords.Gap(r.otherMs - r.ms) : "  ·  " + r.other + " -" + TrackRecords.Gap(r.ms - r.otherMs);
            EvLine(TrackRecords.ClassNames[cls] + gap, 20, tx, cy, tw, 24f, EvSilver, TextAnchor.MiddleLeft, false, p, 0.86f);
        }
    }
}
