using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// BETWEEN THE RACES (life148, <see cref="EventGap"/>; owner, 2026-12-27: the timeline of an event "made more visible ...
    /// similar to a rally game between stages"). One screen, nothing turns or scrolls: what is next and how long there is, the
    /// hours as a bar with the night's sleep in them, what he knows is wrong as tiles that go into the bar or out of it, and
    /// where he does it. Pressing a tile fills the bar; the big button does the first thing in it.
    /// The bar says how long the bench allows for (solid: the least, lighter: the most). What a tile shows is the bench's own
    /// time and odds; nothing here says whether a repair took.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The event whose wait is on show, by id ("" = the next one).</summary>
        string gapEv = "";
        /// <summary>Which place he is weighing up: -1 where he is, 0 the track, 1 home.</summary>
        int gapPlace = -1;
        /// <summary>Which of the lists of faults, when there are more than the page has room for.</summary>
        int gapPage;

        static readonly Color GapNight = new Color(0.085f, 0.095f, 0.150f, 1f), GapDay = new Color(0.150f, 0.150f, 0.160f, 1f), GapSleep = new Color(0.22f, 0.32f, 0.58f, 1f),
            GapDrive = new Color(0.42f, 0.42f, 0.45f, 1f);
        /// <summary>The jobs in the bar, each in its own tone: amber and its neighbors, and the number on it.</summary>
        static readonly Color[] GapTone = { new Color(0.96f, 0.66f, 0.12f, 1f), new Color(0.88f, 0.42f, 0.16f, 1f), new Color(0.80f, 0.72f, 0.30f, 1f), new Color(0.72f, 0.36f, 0.30f, 1f) };

        EventGap.Gap GapShown() => (gapEv != "" ? EventGap.Of(S, Events.ById(gapEv)) : null) ?? EventGap.Next(S);

        /// <summary>He is waiting at the track for the next start (LAB row on).</summary>
        bool GapAtTrack => EventGap.On && S != null && !string.IsNullOrEmpty(S.evTrack) && EventGap.AtTrack(S, EventGap.Next(S));

        void BuildEventGap()
        {
            var g = EventGap.On ? GapShown() : null;
            var car = S.ActiveCar;
            if (g == null || car == null) { tab = "events"; evView = gapEv; BuildEvents(); return; }
            const float G = 8f;
            StripName("BETWEEN RACES");
            var here = EventGap.Here(S, g);
            var at = gapPlace < 0 ? here : (EventGap.Place)gapPlace;
            if (here == EventGap.Place.Home) at = here;   // (he cannot go back to an empty paddock)
            bool drive = at != here;
            var jobs = EventGap.Jobs(S, car, at);
            var plan = new List<EventGap.Job>();
            if (g.entry.plan == null) g.entry.plan = new List<string>();
            foreach (var id in g.entry.plan) { var j = jobs.Find(x => x.fault.id == id && x.stall == null); if (j != null) plan.Add(j); }
            bool canSleep = false;
            for (int b = 0; b < g.Blocks; b++) canSleep |= EventGap.SleepsIn(S, g, g.now + b);
            bool sleep = canSleep && !g.entry.awake;
            var lay = EventGap.Lay(S, car, g, plan, sleep, drive);
            float y = CdTop;

            GapHead(g, car, ref y, CdTight ? 66f : 84f);
            y -= G;
            GapBar(g, lay, plan, sleep, ref y, CdTight ? 128f : 156f);
            y -= G;

            // ---- the foot ----
            float bh = CdTight ? 60f : 72f, foot = CdFloor + bh;
            GapFoot(g, car, plan, here, at, foot, bh);

            // ---- the place, at the right ----
            float pw = Mathf.Round(ColW * (CdTight ? 0.31f : 0.30f)), jw = ColW - pw - G;
            GapWhere(g, car, here, at, canSleep, sleep, ColL + jw + G, y, pw, y - foot - G);

            // ---- what he knows is wrong ----
            GapJobs(g, jobs, plan, at, ColL, y, jw, y - foot - G);
        }

        /// <summary>The event, what is next, and how long there is.</summary>
        void GapHead(EventGap.Gap g, OwnedCar car, ref float y, float h)
        {
            CdPanel("GapHead", ColL, y, ColW, h);
            EvBadge(body, g.ev, ColL + 8f, y - 5f, h - 10f, false);
            float x = ColL + h + 12f, cy = y - (h - 58f) * 0.5f, big = CdTight ? 170f : 210f, w = ColW - h - big - 32f;
            int venue = Events.VenueOf(g.ev, g.next);
            int p = Events.PlaceOf(g.entry, g.last);
            int prize = g.entry.prize != null && g.last < g.entry.prize.Count ? g.entry.prize[g.last] : 0;
            string was = p > 0 ? "RACE " + (g.last + 1) + ": P" + p + (prize > 0 ? ", " + MenuKit.Money(prize) : "") : "RACE " + (g.last + 1) + ": " + (p == Events.Dnf ? "NOT FINISHED" : "NOT RUN");
            float ww = CdPillW(was);
            EvLine("NEXT: RACE " + (g.next + 1) + " OF " + g.ev.races.Length + (venue >= 0 ? "  ·  " + TrackCatalog.At(venue).name : ""), 28, x, cy, w, 32f, Color.white);
            EvLine(Events.WhenLine(g.ev, g.entry.edition, g.next) + ", " + TimeOfDay.ClockWords(Events.HourFor(g.ev, g.entry.edition, g.next)), 22, x, cy - 31f, w - ww - 12f, 26f, MenuKit.Accent, TextAnchor.MiddleLeft, true, null, 0.9f);
            CdPill(null, was, x + w, cy - 31f, p == 1 ? StGoodBg : p > 0 ? StWaitBg : StBadBg, 26f);
            // how long
            float bx = ColL + ColW - big - 8f;
            int left = EventGap.MinutesLeft(S, car, g);
            EvLine(g.Blocks == 0 ? "NOW" : g.InDays ? g.Days + " DAYS" : EventGap.Hours(left), 40, bx, y - 4f, big, h - 34f, Color.white, TextAnchor.MiddleRight, true, null, 0.9f);
            EvLine(g.Blocks == 0 ? "IT IS TIME" : "TO THE START", 20, bx, y - h + 30f, big, 24f, EvSilver, TextAnchor.MiddleRight, true, null, 0.86f);
            y -= h;
        }

        /// <summary>The hours as a bar: the days over it, the blocks (or, over a week, the days) in it, the work, the sleep and
        /// the drive under them, the flag at its end.</summary>
        void GapBar(EventGap.Gap g, EventGap.Plan lay, List<EventGap.Job> plan, bool sleep, ref float y, float h)
        {
            CdPanel("GapBar", ColL, y, ColW, h);
            const float Flag = 132f;
            float x0 = ColL + 12f, w = ColW - 24f - Flag - 6f, per = w / Mathf.Max(1, lay.total);
            float dayH = 24f, cellH = CdTight ? 26f : 32f, laneH = CdTight ? 34f : 44f, top = y - 6f;
            float X(int minute) => x0 + minute * per;

            // ---- the cells: blocks, or days ----
            float cy = top - dayH, ly = cy - cellH - 3f;
            if (lay.rest > 0) { EvRound(body, "GapRest", x0, cy, Mathf.Max(6f, lay.rest * per - 3f), cellH + 3f + laneH, GapDay, 5f); }
            int day = -1; float dayFrom = x0;
            void DayName(int d, float from, float to) { if (d >= 0 && to - from > 40f) EvLine(LifeRules.WeekDayNames[LifeRules.WeekCol(d)] + " " + LifeRules.MonthShort[LifeRules.MonthOf(d) - 1] + " " + LifeRules.DayOfMonth(d), 20, from + 2f, top, to - from - 4f, dayH, EvSilver, TextAnchor.MiddleLeft, true, null, 0.84f); }
            float cellFrom = X(lay.rest);
            for (int b = 0; b < g.Blocks; b++)
            {
                int ord = g.now + b, d = ord / LifeRules.SlotCount, slot = ord % LifeRules.SlotCount;
                float bx = X(lay.rest + b * Workbench.BlockMin), bw = Workbench.BlockMin * per;
                if (d != day) { if (!g.InDays) DayName(day, dayFrom, bx); day = d; dayFrom = b == 0 ? x0 : bx; }
                bool dark = slot == LifeRules.NightSlot || slot == LifeRules.DawnSlot;
                if (!g.InDays)
                {
                    EvRound(body, "GapCell", bx, cy, bw - 3f, cellH + 3f + laneH, dark ? GapNight : GapDay, 5f);
                    EvLine(LifeRules.SlotNames[slot], 20, bx + 4f, cy, bw - 11f, cellH, b == 0 && lay.rest == 0 ? MenuKit.Accent : Color.white, TextAnchor.MiddleCenter, true, null, 0.86f);
                }
                else if (slot == LifeRules.SlotCount - 1 || b == g.Blocks - 1)
                {
                    EvRound(body, "GapCell", cellFrom, cy, bx + bw - cellFrom - 3f, cellH + 3f + laneH, GapDay, 5f);
                    string full = LifeRules.WeekDayNames[LifeRules.WeekCol(d)] + " " + LifeRules.DayOfMonth(d);
                    EvLine(full, 20, cellFrom + 4f, cy, bx + bw - cellFrom - 11f, cellH, b < LifeRules.SlotCount ? MenuKit.Accent : Color.white, TextAnchor.MiddleCenter, true, null, 0.86f);
                    cellFrom = bx + bw;
                }
            }
            if (!g.InDays) DayName(day, dayFrom, x0 + w);
            else EvLine(LifeRules.MonthShort[LifeRules.MonthOf(S.day) - 1], 20, x0 + 2f, top, 200f, dayH, EvSilver, TextAnchor.MiddleLeft, true, null, 0.84f);

            // ---- what else is on in those hours, over the cells ----
            foreach (var m in SkipAsk.In(S, g.Blocks))
            {
                if (m.kind == SkipAsk.Event || g.InDays && m.kind == SkipAsk.Lot) continue;
                var one = new List<SkipAsk.Miss> { m };
                string word = SkipAsk.Brief(one).Replace("YOUR ", "").Replace("THE ", "");
                // (at the right of its own block: the day's name stands at the left of the first)
                float mw = Mathf.Min(CdPillW(word), 190f), right = Mathf.Clamp(X(lay.rest + (m.ord - g.now + 1) * Workbench.BlockMin) - 6f, x0 + mw, x0 + w - 6f);
                CdPill(null, word, right, top, m.kind == SkipAsk.Lot ? StNoneBg : StWaitBg, 22f, mw);
            }

            // ---- the lane ----
            foreach (var s in lay.segs)
            {
                float sx = X(s.from), sw = Mathf.Max(3f, (s.to - s.from) * per - 3f);
                if (s.lane == EventGap.Lane.Work)
                {
                    EvRound(body, s.maybe ? "GapMaybe" : "GapWork_" + s.job, sx, ly, sw, laneH, s.maybe ? new Color(0.36f, 0.26f, 0.10f, 1f) : GapTone[(s.job - 1) % GapTone.Length], 5f);
                    if (!s.maybe && sw > 18f) EvLine(s.job.ToString(), 24, sx, ly, sw, laneH, EvInk, TextAnchor.MiddleCenter, true, null, 0.9f);
                    else if (s.maybe && sw > 130f) EvLine("IF IT RUNS LONG", 20, sx + 4f, ly, sw - 8f, laneH, new Color(0.90f, 0.74f, 0.46f, 1f), TextAnchor.MiddleCenter, false, null, 0.80f);
                }
                else
                {
                    EvRound(body, s.lane == EventGap.Lane.Sleep ? "GapSleep" : "GapDrive", sx, ly, sw, laneH, s.lane == EventGap.Lane.Sleep ? GapSleep : GapDrive, 5f);
                    if (sw > 50f) EvLine(s.lane == EventGap.Lane.Sleep ? "SLEEP" : "DRIVE HOME", 20, sx + 4f, ly, sw - 8f, laneH, Color.white, TextAnchor.MiddleCenter, true, null, 0.86f);
                }
            }

            if (g.Blocks == 0)
            {
                EvRound(body, "GapCell", x0, cy, w - 3f, cellH + 3f + laneH, GapDay, 5f);
                EvLine("THE HOURS ARE GONE: THE CAR RACES AS IT IS", 24, x0 + 8f, cy, w - 19f, cellH + 3f + laneH, Color.white, TextAnchor.MiddleCenter, true, null, 0.9f);
            }
            if (lay.overLo > 0) EvRound(body, "GapOver", x0 + w - 9f, cy, 6f, cellH + 3f + laneH, MenuKit.Bad, 3f);

            // ---- the start ----
            float fx = x0 + w + 6f, fh = cellH + 3f + laneH;
            CdFrame("GapStart", fx, cy, Flag, fh, MenuKit.Accent, CdAmberBg);
            float fcy = cy - (fh - 50f) * 0.5f;
            EvLine("RACE " + (g.next + 1), 24, fx + 6f, fcy, Flag - 12f, 28f, MenuKit.Accent, TextAnchor.MiddleCenter, true, null, 0.9f);
            EvLine(LifeRules.SlotNames[g.start % LifeRules.SlotCount], 20, fx + 6f, fcy - 27f, Flag - 12f, 24f, Color.white, TextAnchor.MiddleCenter, true, null, 0.86f);

            // ---- the sum ----
            float sy = ly - laneH - 4f, sh = y - h - sy;
            sh = Mathf.Abs(sh);
            string sum = g.Blocks == 0 ? "" : plan.Count == 0 ? "NOTHING PICKED: THE CAR GOES TO THE START AS IT IS"
                : "WORK " + EventGap.Range(lay.workLo, lay.workHi);
            string state = plan.Count == 0 || g.Blocks == 0 ? null : lay.overLo > 0 ? "DOES NOT FIT: WHAT IS NOT DONE GOES TO THE START" : lay.overHi > 0 ? "FITS IF IT GOES WELL, " + EventGap.Hours(lay.overHi) + " OVER IF IT DOES NOT" : "FITS, EVEN IF IT RUNS LONG";
            EvLine(sum, 22, x0, sy, w * 0.42f, sh - 4f, plan.Count == 0 ? EvSilver : Color.white, TextAnchor.MiddleLeft, true, null, 0.9f);
            if (state != null)
                EvLine(state, 20, x0 + w * 0.42f, sy, ColW - 24f - w * 0.42f, sh - 4f, lay.overLo > 0 ? MenuKit.Bad : lay.overHi > 0 ? MenuKit.Accent : MenuKit.Good, TextAnchor.MiddleRight, true, null, 0.86f);
            y -= h;
        }

        /// <summary>The faults he knows of, as tiles: on = in the bar, with its number there.</summary>
        void GapJobs(EventGap.Gap g, List<EventGap.Job> jobs, List<EventGap.Job> plan, EventGap.Place at, float left, float y, float w, float room)
        {
            const float G = 8f;
            if (!CdTight)
            {
                CdName("WHAT YOU KNOW IS WRONG", left, y, w * 0.5f);
                EvLine(at == EventGap.Place.Track ? "TAPE AND A HAMMER HOLD FOR ONE RACE" : "PRESS ONE TO PUT IT IN THE HOURS", 20, left + w * 0.5f, y, w * 0.5f - 10f, 24f, EvSilver, TextAnchor.MiddleRight, false, null, 0.84f);
                y -= 28f; room -= 28f;
            }
            if (jobs.Count == 0)
            {
                CdPanel("GapSound", left, y, w, 60f);
                EvLine("NOTHING THAT YOU KNOW OF", 24, left + 16f, y, w - 32f, 60f, MenuKit.Good);
                return;
            }
            // as many as there is room for; the rest behind one more tile (no page here turns or scrolls)
            const float Least = 52f;
            int all = jobs.Count, most = w > 700f ? 3 : 2, cols = 2;
            int Rows(int c) => Mathf.CeilToInt(all / (float)c);
            while (cols < most && (room + G) / Rows(cols) - G < Least) cols++;
            int fit = Mathf.Max(1, Mathf.FloorToInt((room + G) / (Least + G))) * cols, first = 0, n = all;
            if (all > fit) { n = fit - 1; int pages = Mathf.CeilToInt(all / (float)n); gapPage %= pages; first = gapPage * n; }
            int rows = Mathf.CeilToInt(Mathf.Min(all, fit) / (float)cols);
            float tw = (w - (cols - 1) * G) / cols, th = Mathf.Clamp((room + G) / rows - G, 50f, 74f);
            bool narrow = tw < 400f;
            if (all > fit)
            {
                float x = left + (cols - 1) * (tw + G), ty = y - (rows - 1) * (th + G);
                CdAction("Btn_GAP_MORE", "MORE  ·  " + all + " IN ALL", null, x, ty, tw, th, CdPressBg, () => { gapPage++; focusAfterRebuild = "GAP_MORE"; Rebuild(); }, null, 22);
            }
            for (int k = 0; k < n && first + k < all; k++)
            {
                int i = k;
                var j = jobs[first + k];
                int no = plan.IndexOf(j) + 1;
                float x = left + (i % cols) * (tw + G), ty = y - (i / cols) * (th + G);
                string id = j.fault.id;
                var b = CdButton("Btn_GAP_" + id, x, ty, tw, th, j.stall != null ? new Color(0.125f, 0.125f, 0.13f, 1f) : no > 0 ? CdAmberBg : CdPressBg, j.stall != null || g.Blocks == 0 ? null : (UnityEngine.Events.UnityAction)(() =>
                {
                    if (!g.entry.plan.Remove(id)) g.entry.plan.Add(id);
                    focusAfterRebuild = "GAP_" + id;
                    LifeSimManager.Save(); Rebuild();
                }));
                Color ink = j.stall != null ? new Color(0.62f, 0.62f, 0.64f, 1f) : Color.white;
                float l = -tw * 0.5f, cy = -(th - 48f) * 0.5f, d = 28f;
                // the number it has in the bar
                EvRound(b.transform, "GapNo", l + 10f, cy + 1f, d, d, no > 0 ? j.late ? MenuKit.Bad : GapTone[(no - 1) % GapTone.Length] : new Color(0.32f, 0.32f, 0.34f, 1f), d * 0.5f);
                if (no > 0) EvLine(no.ToString(), 22, l + 10f, cy + 1f, d, d, EvInk, TextAnchor.MiddleCenter, true, b.transform, 0.9f);
                string price = j.stall != null ? "" : j.patch != null ? "" : j.partHere ? "PART IN HAND" : j.part > 0 ? "PART " + MenuKit.Money(j.part) : "";
                string few = price;
                if (narrow) price = "";   // (in the line under it)
                float pw = price != "" ? Mathf.Ceil(EvTextW(price, 20, true) * 0.84f) + 4f : 0f;
                EvLine(j.name, 22, l + d + 18f, cy, tw - d - 28f - (pw > 0f ? pw + 6f : 0f), 26f, ink, TextAnchor.MiddleLeft, true, b.transform);
                if (pw > 0f) EvLine(price, 20, l + tw - 10f - pw, cy, pw, 26f, MenuKit.Accent, TextAnchor.MiddleRight, true, b.transform, 0.84f);
                string under = j.stall != null ? j.stall.ToUpperInvariant()
                    : no > 0 && j.late ? (j.never ? "NO TIME LEFT FOR IT  ·  " : "NOT DONE BY THE START  ·  ") + EventGap.Range(j.lo, j.hi)
                    : j.patch != null ? (narrow ? "" : j.patch + "  ·  ") + EventGap.Range(j.lo, j.hi) + (narrow ? "  ·  TAPE" : "")
                    : EventGap.Range(j.lo, j.hi) + "  ·  " + j.need + "%" + (narrow ? (few != "" ? "  ·  " + few.Replace("PART ", "") : "") : " A STEP" + (j.steps > 1 ? "  ·  " + (j.steps - j.step + 1) + (j.steps == j.step ? " STEP" : " STEPS") : ""));
                EvLine(under, 20, l + d + 18f, cy - 25f, tw - d - 28f, 24f, j.stall != null ? ink : no > 0 && j.late ? MenuKit.Bad : EvSilver, TextAnchor.MiddleLeft, false, b.transform, 0.86f);
            }
        }

        /// <summary>Where he does it, what he has there, and the night.</summary>
        void GapWhere(EventGap.Gap g, OwnedCar car, EventGap.Place here, EventGap.Place at, bool canSleep, bool sleep, float left, float y, float w, float room)
        {
            const float G = 6f;
            if (!CdTight) { CdName("WHERE", left, y, w); y -= 28f; room -= 28f; }
            int n = 2 + (canSleep ? 1 : 0);
            float h = Mathf.Clamp((room + G) / n - G, 38f, 72f);
            bool two = h >= 50f;
            void Row(string name, string caption, string under, bool on, UnityEngine.Events.UnityAction act, string pill, Color pillBg)
            {
                var b = CdButton(name, left, y, w, h, act == null && !on ? new Color(0.125f, 0.125f, 0.13f, 1f) : on ? CdAmberBg : CdPressBg, act);
                float l = -w * 0.5f, cy = -(h - (two ? 50f : 28f)) * 0.5f, pw = pill != null ? CdPillW(pill) : 0f;
                Color ink = act == null && !on ? new Color(0.62f, 0.62f, 0.64f, 1f) : Color.white;
                EvLine(caption, 24, l + 14f, cy, w - 28f - (pw > 0f ? pw + 6f : 0f), 28f, ink, TextAnchor.MiddleLeft, true, b.transform);
                if (pill != null) CdPill(b.transform, pill, l + w - 10f, cy - 1f, pillBg, 26f);
                if (two) EvLine(under, 20, l + 14f, cy - 26f, w - 28f, 24f, EvSilver, TextAnchor.MiddleLeft, false, b.transform, 0.84f);
                y -= h + G;
            }
            bool atTrack = here == EventGap.Place.Track;
            var got = new List<string> { "JACK", "HAND TOOLS", "TAPE" };
            foreach (var t in Toolbox.All) if (t.id != Toolbox.Jack && EventGap.Packed(S, t.id)) got.Add(t.id == Toolbox.Lamp ? "LAMP" : t.id == Toolbox.Impact ? "IMPACT WRENCH" : "BORESCOPE");
            int parts = 0;
            foreach (var p in S.partsShelf) if (p != null && S.evPacked != null && S.evPacked.Contains(EventGap.PartKey(p))) parts++;
            if (parts > 0) got.Add(parts + (parts == 1 ? " PART" : " PARTS"));
            Row("Btn_GAP_TRACK", "AT THE TRACK", atTrack ? string.Join(", ", got.ToArray()) : "YOU HAVE DRIVEN HOME", at == EventGap.Place.Track,
                atTrack ? () => { gapPlace = 0; focusAfterRebuild = "GAP_TRACK"; Rebuild(); } : (UnityEngine.Events.UnityAction)null, atTrack ? "HERE" : null, StGoodBg);
            bool lift = Toolbox.Owned(S, Toolbox.Lift);
            Row("Btn_GAP_HOME", "AT HOME", (lift ? "THE LIFT AND EVERY TOOL" : "EVERY TOOL, ANY PART"), at == EventGap.Place.Home,
                g.Blocks == 0 && atTrack ? null : (UnityEngine.Events.UnityAction)(() => { gapPlace = 1; focusAfterRebuild = "GAP_HOME"; Rebuild(); }), atTrack ? "4 H DRIVE" : "HERE", atTrack ? StNoneBg : StGoodBg);
            if (canSleep)
                Row("Btn_GAP_SLEEP", "SLEEP", sleep ? "THE NIGHT, UP FOR THE RACE" : "YOU WORK THROUGH, YOUR HEALTH PAYS", sleep,
                    () => { g.entry.awake = !g.entry.awake; focusAfterRebuild = "GAP_SLEEP"; LifeSimManager.Save(); Rebuild(); }, sleep ? "YES" : "NO", sleep ? StGoodBg : StNoneBg);
        }

        /// <summary>The way on: the first job in the bar, the drive home, bed; and the race when it is time.</summary>
        void GapFoot(EventGap.Gap g, OwnedCar car, List<EventGap.Job> plan, EventGap.Place here, EventGap.Place at, float foot, float bh)
        {
            const float G = 8f;
            float w1 = Mathf.Round((ColW - 2f * G) * 0.48f), w2 = Mathf.Round((ColW - 2f * G - w1) * 0.5f), w3 = ColW - 2f * G - w1 - w2;
            if (g.Blocks == 0)
                CdAction("Btn_GAP_RACE", "GO TO RACE " + (g.next + 1), "IT IS TIME", ColL, foot, w1, bh, MenuKit.Accent, () => { tab = "prerace"; Rebuild(); }, "flag", 28);
            else if (at != here)
                CdAction("Btn_GAP_GO", "DRIVE HOME", "4 H ON THE ROAD, THEN THE WORK", ColL, foot, w1, bh, MenuKit.Accent, () => GapDriveHome(g), "road", 28);
            else if (plan.Count > 0)
            {
                var j = plan[0];
                CdAction("Btn_GAP_WORK", (j.patch ?? j.name), j.patch != null ? "START ON IT  ·  " + EventGap.Range(j.lo, j.hi) : "STEP " + j.step + " OF " + j.steps + "  ·  " + EventGap.Range(j.est.minLo, j.est.minHi) + "  ·  " + j.need + "%",
                    ColL, foot, w1, bh, MenuKit.Accent, () => GapWork(g, car, j), "wrench", 28);
            }
            else
                CdAction("Btn_GAP_WORK", "NOTHING PICKED", "PRESS A FAULT TO WORK ON IT", ColL, foot, w1, bh, MenuKit.Accent, null, null, 26);
            CdAction("Btn_GAP_LOOK", "LOOK IT OVER", "FIND WHAT ELSE IS WRONG", ColL + w1 + G, foot, w2, bh, CdPressBg, g.Blocks > 0 && at == here ? () => GapLook(car) : (UnityEngine.Events.UnityAction)null, null, 24);
            if (g.InDays)
                CdAction("Btn_GAP_SHOPS", "THE SHOPS", "PRICES AND DAYS", ColL + w1 + w2 + 2f * G, foot, w3, bh, CdPressBg, () => { tab = "repairs"; garageCarId = car.id; Rebuild(); }, null, 24);
            else
                CdAction("Btn_GAP_BED", LifeRules.SleepIsTheNight(S) ? "GO TO BED" : "REST", LifeRules.SleepCaption(S), ColL + w1 + w2 + 2f * G, foot, w3, bh, CdPressBg, g.Blocks > 0 && at == here ? () => GapSleepNow(g) : (UnityEngine.Events.UnityAction)null, null, 24);
        }

        void GapDriveHome(EventGap.Gap g) { }
        void GapLook(OwnedCar car) { }
        void GapSleepNow(EventGap.Gap g) { }
        void GapWork(EventGap.Gap g, OwnedCar car, EventGap.Job j) { }
    }
}
