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
            GapRoad = new Color(0.42f, 0.42f, 0.45f, 1f);
        /// <summary>The jobs in the bar, each in its own tone: amber and its neighbors, and the number on it.</summary>
        static readonly Color[] GapTone = { new Color(0.96f, 0.66f, 0.12f, 1f), new Color(0.88f, 0.42f, 0.16f, 1f), new Color(0.80f, 0.72f, 0.30f, 1f), new Color(0.72f, 0.36f, 0.30f, 1f) };

        EventGap.Gap GapShown() => (gapEv != "" ? EventGap.Of(S, Events.ById(gapEv)) : null) ?? EventGap.Next(S);

        /// <summary>He is waiting at the track for the next start (LAB row on).</summary>
        bool GapAtTrack => EventGap.Out(S);

        /// <summary>The bench was opened from this page: BACK, FINISH and the end of a job come back here.</summary>
        bool gapBench, gapJob;

        /// <summary>
        /// AT THE TRACK HE IS AT THE TRACK (Rebuild): the house's pages, its telephone and its computer are a drive away. This page,
        /// the bench with what lies in the trunk, the options, and what comes up by itself (a notice, the hospital). He is there
        /// until he drives home or the race is run, also after the game was closed.
        /// </summary>
        void GapGate()
        {
            bool bench = tab == "inspect" || tab == "inspectfocus", rack = tab == "wheels" && wheelsFromInspect;
            if (!bench && !rack && tab != "fate" && tab != "popup") gapBench = gapJob = false;
            if (!GapAtTrack || wizard) return;
            if (bench || tab == "eventgap" || tab == "fate" || tab == "popup" || tab == "options" || ParentTabOf(tab) == "options") return;
            tab = "eventgap"; gapEv = ""; gapPlace = -1;
        }

        /// <summary>Home from the race: with another one of that event to come, this is the page he lands on.</summary>
        void GapAfterRace(string key)
        {
            var e = EventGap.On ? Events.ByKey(S, key) : null;
            if (e == null || EventGap.Of(S, Events.ById(e.id)) == null) return;
            gapEv = e.id; gapPlace = -1; gapPage = 0;
            tab = "eventgap";
        }

        void BuildEventGap()
        {
            var g = EventGap.On ? GapShown() : null;
            var car = S.ActiveCar;
            if (g == null || car == null) { tab = "events"; evView = gapEv; BuildEvents(); return; }
            const float G = 8f;
            StripName("BETWEEN RACES");
            var here = EventGap.Here(S, g);
            var at = gapPlace < 0 ? here : (EventGap.Place)gapPlace;
            if (!EventGap.CanGo(S, g, at)) at = here;
            var jobs = EventGap.Jobs(S, car, at);
            var plan = new List<EventGap.Job>();
            if (g.entry.plan == null) g.entry.plan = new List<string>();
            foreach (var id in g.entry.plan) { var j = jobs.Find(x => x.fault.id == id && x.stall == null); if (j != null) plan.Add(j); }
            bool canSleep = System.Array.IndexOf(EventGap.Blocks(S, g, at, true), EventGap.Lane.Sleep) >= 0;
            bool sleep = canSleep && !g.entry.awake;
            var blocks = EventGap.Blocks(S, g, at, sleep);
            var lay = EventGap.Lay(S, car, g, plan, blocks);
            float y = CdTop;

            GapHead(g, car, ref y, CdTight ? 66f : 84f);
            y -= G;
            GapBar(g, lay, plan, sleep, ref y, CdTight ? 128f : 156f);
            y -= G;

            // ---- the foot ----
            float bh = CdTight ? 60f : 72f, foot = CdFloor + bh;
            GapFoot(g, car, plan, blocks, lay, here, at, foot, bh);

            // ---- the place, at the right ----
            float pw = Mathf.Round(ColW * (CdTight ? 0.31f : 0.30f)), jw = ColW - pw - G;
            GapWhere(g, car, here, at, canSleep, sleep, blocks, ColL + jw + G, y, pw, y - foot - G);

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
            EvLine(left == 0 ? "NOW" : g.InDays ? g.Days + " DAYS" : EventGap.Hours(left), 40, bx, y - 4f, big, h - 34f, Color.white, TextAnchor.MiddleRight, true, null, 0.9f);
            EvLine(left == 0 ? "IT IS TIME" : "TO THE START", 20, bx, y - h + 30f, big, 24f, EvSilver, TextAnchor.MiddleRight, true, null, 0.86f);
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
                    EvRound(body, s.lane == EventGap.Lane.Sleep ? "GapSleep" : "GapRoad", sx, ly, sw, laneH, s.lane == EventGap.Lane.Sleep ? GapSleep : GapRoad, 5f);
                    if (sw > 50f) EvLine(s.lane == EventGap.Lane.Sleep ? "SLEEP" : s.word, 20, sx + 4f, ly, sw - 8f, laneH, Color.white, TextAnchor.MiddleCenter, true, null, 0.86f);
                }
            }

            if (lay.total == 0)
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
            bool hours = lay.workHi > 0;
            string road = lay.drive > 0 ? EventGap.Hours(lay.drive) + " ON THE ROAD" : null;
            string sum = lay.total == 0 ? "" : !hours ? (road != null ? road + "  ·  " : "") + "NOTHING PICKED: THE CAR STARTS AS IT IS"
                : (road != null ? road + "  ·  " : "") + "WORK " + EventGap.Range(lay.workLo, lay.workHi);
            string state = !hours || lay.total == 0 ? null : lay.overLo > 0 ? "DOES NOT FIT: WHAT IS NOT DONE GOES TO THE START" : lay.overHi > 0 ? "FITS IF IT GOES WELL, " + EventGap.Hours(lay.overHi) + " OVER IF IT DOES NOT" : "FITS, EVEN IF IT RUNS LONG";
            float sumW = state == null ? ColW - 24f : w * 0.46f;
            EvLine(sum, 22, x0, sy, sumW - 8f, sh - 4f, !hours ? EvSilver : Color.white, TextAnchor.MiddleLeft, true, null, 0.9f);
            if (state != null)
                EvLine(state, 20, x0 + sumW, sy, ColW - 24f - sumW, sh - 4f, lay.overLo > 0 ? MenuKit.Bad : lay.overHi > 0 ? MenuKit.Accent : MenuKit.Good, TextAnchor.MiddleRight, true, null, 0.86f);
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
                var b = CdButton("Btn_GAP_" + id, x, ty, tw, th, j.stall != null ? new Color(0.125f, 0.125f, 0.13f, 1f) : no > 0 ? CdAmberBg : CdPressBg, j.stall != null || j.held || EventGap.MinutesLeft(S, S.ActiveCar, g) == 0 ? null : (UnityEngine.Events.UnityAction)(() =>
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
                string price = j.stall != null || j.patch != null || j.together ? "" : j.partHere ? "PART IN HAND" : j.part > 0 ? "PART " + MenuKit.Money(j.part) : "";
                string few = price;
                if (narrow) price = "";   // (in the line under it)
                float pw = price != "" ? Mathf.Ceil(EvTextW(price, 20, true) * 0.84f) + 4f : 0f;
                EvLine(j.name, 22, l + d + 18f, cy, tw - d - 28f - (pw > 0f ? pw + 6f : 0f), 26f, ink, TextAnchor.MiddleLeft, true, b.transform);
                if (pw > 0f) EvLine(price, 20, l + tw - 10f - pw, cy, pw, 26f, MenuKit.Accent, TextAnchor.MiddleRight, true, b.transform, 0.84f);
                string under = j.stall != null ? j.stall.ToUpperInvariant()
                    : j.held ? "PATCHED: HOLDS FOR THE NEXT RACE"
                    : j.together ? "ALL BACK TOGETHER" + (narrow ? "" : ": CALL IT DONE OR GO OVER IT")
                    : no > 0 && j.late ? (j.never ? "NO TIME LEFT FOR IT  ·  " : "NOT DONE BY THE START  ·  ") + EventGap.Range(j.lo, j.hi)
                    : j.patch != null ? (narrow ? "" : j.patch + "  ·  ") + EventGap.Range(j.lo, j.hi) + (narrow ? "  ·  TAPE" : "")
                    : EventGap.Range(j.lo, j.hi) + "  ·  " + (narrow ? j.need + "% CHANCE" + (few != "" ? "  ·  " + (j.partHere ? "PART HERE" : few.Replace("PART ", "")) : "")
                        : j.steps > j.step ? (j.steps - j.step + 1) + " STEPS, " + j.need + "% CHANCE EACH" : "1 STEP, " + j.need + "% CHANCE");
                EvLine(under, 20, l + d + 18f, cy - 25f, tw - d - 28f, 24f, j.stall != null ? ink : no > 0 && j.late ? MenuKit.Bad : j.held ? MenuKit.Good : EvSilver, TextAnchor.MiddleLeft, false, b.transform, 0.86f);
            }
        }

        /// <summary>What lies in the trunk, in a line.</summary>
        string TrunkWords()
        {
            var got = new List<string> { "HAND TOOLS", "TAPE" };
            if (EventGap.Packed(S, Toolbox.Jack)) got.Insert(0, "JACK");
            foreach (var t in Toolbox.All) if (t.id != Toolbox.Jack && EventGap.Packed(S, t.id)) got.Add(TrunkName(t));
            int parts = 0;
            foreach (var p in S.partsShelf) if (p != null && S.evPacked != null && S.evPacked.Contains(EventGap.PartKey(p))) parts++;
            if (parts > 0) got.Add(parts + (parts == 1 ? " PART" : " PARTS"));
            return string.Join(", ", got.ToArray());
        }
        static string TrunkName(Toolbox.Tool t) => t.id == Toolbox.Lamp ? "LAMP" : t.id == Toolbox.Impact ? "IMPACT WRENCH" : t.id == Toolbox.Scope ? "BORESCOPE" : t.name;

        /// <summary>Where he does it, what he has there, the night, and at the track the tank.</summary>
        void GapWhere(EventGap.Gap g, OwnedCar car, EventGap.Place here, EventGap.Place at, bool canSleep, bool sleep, EventGap.Lane[] blocks, float left, float y, float w, float room)
        {
            const float G = 6f;
            bool atTrack = here == EventGap.Place.Track, away = EventGap.Away(g.ev, g.next), track = atTrack || away && !g.InDays;
            // The tank is filled where he is: at the track there is no telephone to call the truck with.
            int venue = Events.VenueOf(g.ev, g.next);
            float need = venue >= 0 ? LifeRules.RequiredFuelPct(TrackCatalog.At(venue), car) : 0f;
            bool tank = atTrack && car.fuel <= need;
            if (!CdTight) { CdName("WHERE", left, y, w); y -= 28f; room -= 28f; }
            int n = 1 + (track ? 1 : 0) + (canSleep ? 1 : 0) + (tank ? 1 : 0);
            // (a wide phone with a short tank: the night and the pump share a row, or the last one would stand on the buttons)
            bool pair = canSleep && tank && (room + G) / n - G < 38f;
            if (pair) n--;
            float h = Mathf.Clamp((room + G) / n - G, 32f, 72f), half = (w - G) * 0.5f;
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
            void To(EventGap.Place p, string focus) { gapPlace = (int)p; focusAfterRebuild = focus; Rebuild(); }
            string road = EventGap.Hours(Workbench.BlockMin);
            if (track)
            {
                bool can = EventGap.CanGo(S, g, EventGap.Place.Track);
                Row("Btn_GAP_TRACK", "AT THE TRACK", TrunkWords(), at == EventGap.Place.Track, can ? () => To(EventGap.Place.Track, "GAP_TRACK") : (UnityEngine.Events.UnityAction)null,
                    atTrack ? "HERE" : road + " DRIVE", atTrack ? StGoodBg : StNoneBg);
            }
            bool lift = Toolbox.Owned(S, Toolbox.Lift), home = EventGap.CanGo(S, g, EventGap.Place.Home);
            Row("Btn_GAP_HOME", "AT HOME", atTrack && !home ? "NO TIME TO GET BACK FROM THERE" : lift ? "THE LIFT AND EVERY TOOL" : "YOUR TOOLS, ANY PART", at == EventGap.Place.Home,
                home ? () => To(EventGap.Place.Home, "GAP_HOME") : (UnityEngine.Events.UnityAction)null, atTrack ? EventGap.Hours(2 * Workbench.BlockMin) + " DRIVING" : "HERE", atTrack ? StNoneBg : StGoodBg);
            if (pair) w = half;
            float level = y;
            if (canSleep)
                Row("Btn_GAP_SLEEP", "SLEEP", !sleep ? "YOU WORK THROUGH, YOUR HEALTH PAYS" : GapNightWords(g, blocks, at), sleep,
                    () => { g.entry.awake = !g.entry.awake; focusAfterRebuild = "GAP_SLEEP"; LifeSimManager.Save(); Rebuild(); }, sleep ? "YES" : "NO", sleep ? StGoodBg : StNoneBg);
            if (tank)
            {
                int cost = LifeRules.RefuelCost(car);
                bool pays = S.money >= cost;
                if (pair) { left += half + G; y = level; }
                Row("Btn_GAP_FUEL", pair ? "FILL UP" : "FILL THE TANK", pays ? "IT WILL NOT DO FOR THE NEXT RACE" : "YOU HAVE " + MenuKit.Money(S.money), false, pays ? () =>
                {
                    S.money -= cost; car.fuel = 100f;
                    S.calendarLog.Add(LifeRules.LogDate(S.day) + ": filled the tank at the track (" + MenuKit.Money(cost) + ")");
                    focusAfterRebuild = "GAP_TRACK";
                    LifeSimManager.Save(); Rebuild(); Toast("tank filled for " + MenuKit.Money(cost));
                } : (UnityEngine.Events.UnityAction)null, MenuKit.Money(cost), StWaitBg);
            }
        }

        /// <summary>How the night goes: the road takes its hours from it.</summary>
        string GapNightWords(EventGap.Gap g, EventGap.Lane[] blocks, EventGap.Place at)
        {
            int n = blocks.Length;
            if (LifeRules.LateNightOwed(S) && blocks[0] == EventGap.Lane.Sleep) return "LAST NIGHT, SLEPT OFF FIRST";
            bool road = n > 0 && blocks[n - 1] == EventGap.Lane.Drive && (g.now + n - 1) % LifeRules.SlotCount == LifeRules.DawnSlot && !g.InDays;
            if (road) return n > 2 && blocks[n - 3] == EventGap.Lane.Sleep ? "FROM THE EVENING, UP FOR THE ROAD" : "A SHORT NIGHT, UP FOR THE ROAD";
            return at == EventGap.Place.Track ? "IN THE CAR, A PLATE AT THE STAND " + MenuKit.Money(EventGap.TrackMeal) : g.InDays ? "EVERY NIGHT" : "THE NIGHT, UP FOR THE RACE";
        }

        /// <summary>
        /// The way on. The big button does what stands first in the hours: the drive, bed, the first job; the race when it is time;
        /// and with nothing left to do it rests until the start. The other two are what else he can do here now.
        /// </summary>
        void GapFoot(EventGap.Gap g, OwnedCar car, List<EventGap.Job> plan, EventGap.Lane[] blocks, EventGap.Plan lay, EventGap.Place here, EventGap.Place at, float foot, float bh)
        {
            const float G = 8f;
            float w1 = Mathf.Round((ColW - 2f * G) * 0.48f), w2 = Mathf.Round((ColW - 2f * G - w1) * 0.5f), w3 = ColW - 2f * G - w1 - w2;
            float x2 = ColL + w1 + G, x3 = x2 + w2 + G;
            string road = EventGap.Hours(Workbench.BlockMin);
            bool hours = g.Blocks > 0 || lay.rest > 0;
            var night = EventGap.Blocks(S, g, here, true);   // (what a press on REST does: at night he sleeps, whatever the plan says)
            var j = plan.Find(p => !p.held);
            string jobSays = j == null ? null : j.patch != null ? EventGap.Range(j.lo, j.hi) : j.together ? "CALL IT DONE OR GO OVER IT"
                : "STEP " + j.step + " OF " + j.steps + "  ·  " + EventGap.Range(j.est.minLo, j.est.minHi) + "  ·  " + j.need + "% CHANCE";
            UnityEngine.Events.UnityAction work = j != null && hours && at == here ? () => GapWork(g, car, j) : (UnityEngine.Events.UnityAction)null;
            void Work2() => CdAction("Btn_GAP_WORK", j != null ? "WORK ON IT" : "NOTHING PICKED", j != null ? j.patch ?? j.name : "PRESS A FAULT", x2, foot, w2, bh, CdPressBg, work, null, 24);
            void Look(float x, float w) => CdAction("Btn_GAP_LOOK", "LOOK IT OVER", "FIND WHAT ELSE IS WRONG", x, foot, w, bh, CdPressBg, hours && at == here ? () => GapLook(car) : (UnityEngine.Events.UnityAction)null, null, 24);
            void Rest(float x, float w)
            {
                if (g.InDays) CdAction("Btn_GAP_SHOPS", "THE SHOPS", "PRICES AND DAYS", x, foot, w, bh, CdPressBg, () => { tab = "repairs"; garageCarId = car.id; Rebuild(); }, null, 24);
                else CdAction("Btn_GAP_BED", night.Length > 0 && night[0] == EventGap.Lane.Sleep ? "GO TO BED" : "REST", GapRestSays(g, night), x, foot, w, bh, CdPressBg,
                    g.Blocks > 0 && at == here && night[0] != EventGap.Lane.Drive ? () => GapSleepNow(g) : (UnityEngine.Events.UnityAction)null, null, 24);
            }

            if (g.Blocks == 0)
            {
                CdAction("Btn_GAP_RACE", "GO TO RACE " + (g.next + 1), hours ? "IT IS " + LifeRules.SlotNames[S.slotIndex] + ": THE START IS NOW" : "IT IS TIME", ColL, foot, w1, bh, MenuKit.Accent, () => GapRace(g), "flag", 28);
                Work2(); Look(x3, w3);
            }
            else if (blocks[0] == EventGap.Lane.Drive)
            {
                bool home = here == EventGap.Place.Track;
                string and = home ? road + " THERE, " + road + " BACK FOR THE START" : g.Blocks == 1 ? road + ", THERE FOR THE START" : road + " ON THE ROAD";
                string no = home ? null : EventGap.CarRefusal(S, g, car);
                if (no != null) CdAction("Btn_GAP_CAR", "TAKE ANOTHER CAR", no.ToUpperInvariant(), ColL, foot, w1, bh, MenuKit.Accent, () => { tab = "garage"; Rebuild(); }, null, 28);
                else CdAction("Btn_GAP_GO", home ? "DRIVE HOME" : "DRIVE TO THE TRACK", and, ColL, foot, w1, bh, MenuKit.Accent, () => GapDrive(g, home ? EventGap.Place.Home : EventGap.Place.Track), "road", 28);
                if (home) Work2();
                else CdAction("Btn_GAP_TRUNK", "THE TRUNK", "WHAT GOES WITH YOU", x2, foot, w2, bh, CdPressBg, () => OpenTrunk(g.ev, g.next, null), null, 24);
                Look(x3, w3);
            }
            else if (blocks[0] == EventGap.Lane.Sleep)
            {
                CdAction("Btn_GAP_BED", LifeRules.LateNightOwed(S) ? "SLEEP IT OFF" : "GO TO BED", GapRestSays(g, blocks), ColL, foot, w1, bh, MenuKit.Accent, at == here || LifeRules.LateNightOwed(S) ? () => GapSleepNow(g) : (UnityEngine.Events.UnityAction)null, "clock", 28);
                Work2(); Look(x3, w3);
            }
            else if (j != null)
            {
                CdAction("Btn_GAP_WORK", j.patch ?? j.name, jobSays, ColL, foot, w1, bh, MenuKit.Accent, work, "wrench", 28);
                Look(x2, w2); Rest(x3, w3);
            }
            else if (g.InDays)
            {
                CdAction("Btn_GAP_HOUSE", "TO THE HOUSE", "NOTHING PICKED TO WORK ON", ColL, foot, w1, bh, MenuKit.Accent, () => { tab = "main"; Rebuild(); }, null, 28);
                Look(x2, w2); Rest(x3, w3);
            }
            else
            {
                CdAction("Btn_GAP_WAIT", "REST UNTIL THE RACE", EventGap.NeedsRoad(S, g) ? "THE NIGHT AND THE ROAD WITH IT" : "NOTHING PICKED TO WORK ON", ColL, foot, w1, bh, MenuKit.Accent, () => GapWait(g), "clock", 28);
                Look(x2, w2); Rest(x3, w3);
            }
        }

        /// <summary>What going to bed, or a rest, comes to from here.</summary>
        string GapRestSays(EventGap.Gap g, EventGap.Lane[] blocks)
        {
            int n = EventGap.RestBlocks(blocks);
            return (n > 1 ? "" : "4 H  ·  ") + "UP AT " + LifeRules.SlotNames[(S.slotIndex + n) % LifeRules.SlotCount];
        }

        // =================== what the buttons do ===================

        void GapRace(EventGap.Gap g)
        {
            var d = Events.DueNow(S);
            if (!d.Valid || d.entry != g.entry) { Rebuild(); return; }
            // (at home the race's own page: another car can be picked there; at the track there is this one)
            if (!GapAtTrack) { tab = "prerace"; Rebuild(); return; }
            var car = S.ActiveCar;
            string no = LifeRules.DriveRefusal(S, car);
            if (no != null) { Toast(no); return; }
            if (car.fuel <= LifeRules.RequiredFuelPct(TrackCatalog.At(Events.VenueOf(d.ev, d.race)), car)) { Toast("LOW FUEL - FILL THE TANK FIRST"); return; }
            StartEventRace(d);
        }

        void GapDrive(EventGap.Gap g, EventGap.Place to)
        {
            string no = to == EventGap.Place.Track ? EventGap.CarRefusal(S, g, S.ActiveCar) : LifeRules.DriveRefusal(S, S.ActiveCar);
            if (no != null) { Toast(no.ToUpperInvariant()); return; }
            if (to == EventGap.Place.Track && !TrunkAsked(g.ev, g.entry, g.next, () => GapDrive(g, to), g.Blocks > 1)) return;
            if (AskTime("THE DRIVE", "DRIVE ANYWAY", () => GapDrive(g, to), "drive", attending: SkipAsk.Event)) return;
            EventGap.Drive(S, g, to);
            gapPlace = -1;
            LifeSimManager.Save(); Rebuild();
            Toast(to == EventGap.Place.Home ? "home - " + LifeRules.SlotNames[S.slotIndex].ToLowerInvariant() : "at the track - " + LifeRules.SlotNames[S.slotIndex].ToLowerInvariant());
        }

        /// <summary>The bench on this car, with nothing picked: its looks, its hours, its odds. It never says whether anything is
        /// left: how long he looked, and what he makes of it.</summary>
        void GapLook(OwnedCar car)
        {
            GapBenchOn(car);
            benchSubKey = ""; benchFaultId = "";
            gapBench = true; gapJob = false;
            tab = "inspect";
            Rebuild();
        }

        void GapBenchOn(OwnedCar car)
        {
            inspectCarId = benchCarId = car.id; InspectReturnScene = -1;
            benchRoll = null; benchFloor = null;
            Toolbox.SetRaise(S, car, Toolbox.BestRaise(S, car));
        }

        /// <summary>To bed, or a rest: what the hours begin with.</summary>
        void GapSleepNow(EventGap.Gap g)
        {
            var blocks = EventGap.Blocks(S, g, EventGap.Here(S, g), true);
            int n = EventGap.RestBlocks(blocks);
            if (SkipPrompt.Ask(S, n, GapSleeping(n), () => GapSleepNow(g))) return;
            EventGap.RestOnce(S, blocks);
            LifeSimManager.Save(); Rebuild();
        }

        SkipPrompt.Doing GapSleeping(int n)
        {
            var d = SkipPrompt.Sleeping(S);
            d.line = (n > 1 ? "THE NIGHT  ·  " : "A REST  ·  ") + "UP AT " + LifeRules.SlotNames[(S.slotIndex + n) % LifeRules.SlotCount];
            return d;
        }

        /// <summary>Nothing to do to the car: he rests, sleeps and drives as the hours have it, up to the start.</summary>
        void GapWait(EventGap.Gap g)
        {
            string no = EventGap.CarRefusal(S, g, S.ActiveCar);
            if (no != null) { Toast(no.ToUpperInvariant()); return; }
            if (EventGap.NeedsRoad(S, g) && !TrunkAsked(g.ev, g.entry, g.next, () => GapWait(g))) return;
            if (AskTime("THE WAIT", "WAIT ANYWAY", () => GapWait(g), "wait", Mathf.Max(1, g.Blocks), SkipAsk.Event)) return;
            EventGap.WaitOut(S, g);
            LifeSimManager.Save(); Rebuild();
        }

        /// <summary>The first thing in the hours: tape and a hammer here, everything else at the bench, on that fault. What comes
        /// back is the bench's own word: how long it took and what he makes of it.</summary>
        void GapWork(EventGap.Gap g, OwnedCar car, EventGap.Job j)
        {
            var f = Workbench.KnownRow(car, j.fault.id);
            if (f == null) { Rebuild(); return; }
            if (j.patch != null)
            {
                int blocks = EventGap.PatchBlocks(S, car, j);
                if (blocks > 0 && AskTime("THIS JOB", "CARRY ON ANYWAY", () => GapWork(g, car, j), "bench", blocks)) return;
                int took = EventGap.Patch(S, car, j);
                g.entry.plan.Remove(f.id);
                LifeSimManager.Save(); Rebuild();
                Toast("it took " + EventGap.Hours(took).ToLowerInvariant() + " - it holds for the next race");
                return;
            }
            GapBenchOn(car);
            var est = Workbench.ForRepair(S, car, f);
            if (!est.goOver && est.stall == null && BenchAsk(car, est, () => GapWork(g, car, j))) return;
            inspectComp = est.comp; benchSubKey = est.sub != null ? est.sub.key : ""; benchFaultId = f.id;
            gapBench = gapJob = true;
            tab = "inspect";
            // (all back together: calling it done or going over it again is his to say, on the bench's page)
            if (est.goOver || est.stall != null) { focusAfterRebuild = "CALL IT DONE"; Rebuild(); }
            else BenchRepair(car);
        }

        /// <summary>The bench is done with, and it was opened from here. True: he is back on this page.</summary>
        bool GapFromBench(bool finished)
        {
            if (!EventGap.On || !(finished ? gapBench : gapJob)) return false;
            gapBench = gapJob = false;
            inspectFound.Clear(); inspectLine = null;
            benchSubKey = ""; benchFaultId = ""; benchRoll = null; benchFloor = null;
            tab = "eventgap"; gapPlace = -1;
            LifeSimManager.Save(); Rebuild();
            return true;
        }

        // =================== the trunk ===================

        /// <summary>Where the page goes when it is shut: back to a page, or on with what he was doing.</summary>
        string trunkFrom = "eventgap";
        System.Action trunkThen;
        EventDef trunkEv; int trunkRace;

        /// <summary>Has he loaded for this race (or nothing to load)? If not, the page comes up, once, and goes on from there.</summary>
        bool TrunkAsked(EventDef ev, EventEntry e, int r, System.Action then, bool stays = false)
        {
            if (!EventGap.On || !stays && !EventGap.PackFor(ev, e, r) || e.packed == r + 1 || !EventGap.AnythingToPack(S)) return true;
            OpenTrunk(ev, r, then);
            return false;
        }

        void OpenTrunk(EventDef ev, int r, System.Action then)
        {
            trunkFrom = tab == "trunk" ? trunkFrom : tab;
            trunkEv = ev; trunkRace = r; trunkThen = then;
            tab = "trunk";
            Rebuild();
        }

        /// <summary>
        /// PACK THE TRUNK: what goes with him, before he leaves. The jack, the hand tools and the tape are always in it; beside them
        /// there is room for so much, a press puts a thing in or takes it out. The lift stays where it is, and so do doors, engines
        /// and bumpers.
        /// </summary>
        void BuildTrunk()
        {
            const float G = 8f;
            StripName("THE TRUNK");
            var car = S.ActiveCar;
            int full = EventGap.Loaded(S);
            float y = CdTop, bh = CdTight ? 60f : 72f, foot = CdFloor + bh, h = CdTight ? 60f : 76f;
            // ---- where to, and how full it is ----
            CdPanel("TrunkHead", ColL, y, ColW, h);
            if (trunkEv != null) EvBadge(body, trunkEv, ColL + 8f, y - 5f, h - 10f, false);
            float x = ColL + h + 12f, cy = y - (h - 56f) * 0.5f, bar = Mathf.Min(360f, ColW * 0.32f), w = ColW - h - bar - 40f;
            int venue = trunkEv != null ? Events.VenueOf(trunkEv, trunkRace) : -1;
            EvLine("WHAT GOES WITH YOU", 28, x, cy, w, 30f, Color.white);
            EvLine((trunkEv != null ? trunkEv.name + "  ·  " : "") + (venue >= 0 ? TrackCatalog.At(venue).name + "  ·  " : "") + "NOBODY SELLS PARTS THERE", 20, x, cy - 30f, w, 26f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
            float bx = ColL + ColW - bar - 14f, cw = (bar - (EventGap.TrunkRoom - 1) * 4f) / EventGap.TrunkRoom;
            EvLine(full + " OF " + EventGap.TrunkRoom + " FULL", 22, bx, cy, bar, 28f, full == EventGap.TrunkRoom ? MenuKit.Accent : Color.white, TextAnchor.MiddleRight, true, null, 0.9f);
            for (int i = 0; i < EventGap.TrunkRoom; i++) EvRound(body, "TrunkCell", bx + i * (cw + 4f), cy - 32f, cw, 16f, i < full ? MenuKit.Accent : new Color(0.26f, 0.26f, 0.28f, 1f), 4f);
            y -= h + G;

            // ---- the things ----
            var things = new List<(string key, string name, string says, int takes, string icon)>();
            foreach (var t in Toolbox.All)
                if (t.id != Toolbox.Jack && Toolbox.Owned(S, t.id))
                    things.Add((t.id, TrunkName(t), t.id == Toolbox.Lamp ? "+5% ON EVERY JOB" : t.id == Toolbox.Impact ? "WHEELS OFF IN SECONDS" : t.id == Toolbox.Scope ? "SEES INTO THE ENGINE" : "BOLTED TO THE GARAGE FLOOR", EventGap.Packs(t.id) ? EventGap.Takes(t.id) : 0, "wrench"));
            var known = car != null ? FaultView.KnownList(car) : new List<CarFault>();
            if (S.partsShelf != null)
                foreach (var p in S.partsShelf)
                {
                    if (p == null) continue;
                    var f = known.Find(k => Spares.Covers(p, k.id));
                    things.Add((EventGap.PartKey(p), Shown.Of(p.label).ToUpperInvariant(), EventGap.Takes(p) == 0 ? "DOES NOT GO IN A TRUNK" : f != null ? "FOR: " + Shown.Of(f.label).ToUpperInvariant() : "OFF YOUR SHELF, " + p.grade + "%", EventGap.Takes(p), "box"));
                }
            // (what helps now first, what cannot go last)
            int Rank((string key, string name, string says, int takes, string icon) t) => t.takes == 0 ? 3 : t.says.StartsWith("FOR: ") ? 0 : t.key.StartsWith("part:") ? 2 : 1;
            var list = new List<(string key, string name, string says, int takes, string icon)>();
            for (int r = 0; r < 4; r++) foreach (var t in things) if (Rank(t) == r) list.Add(t);
            float room = y - foot - G, th = CdTight ? 52f : 62f;
            CdPanel("TrunkAlways", ColL, y, ColW, 40f);
            bool jack = Toolbox.Owned(S, Toolbox.Jack);
            EvLine("ALWAYS IN IT: " + (jack ? "THE FLOOR JACK AND STANDS, " : "") + "THE HAND TOOLS, TAPE AND A HAMMER", 20, ColL + 14f, y, ColW - 28f, 40f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.9f);
            y -= 40f + G; room -= 40f + G;
            int cols = ColW > 1100f ? 3 : 2, rows = Mathf.Max(1, Mathf.FloorToInt((room + G) / (th + G))), fit = rows * cols, first = 0, shown = list.Count;
            if (list.Count > fit) { shown = fit - 1; trunkPage %= Mathf.CeilToInt(list.Count / (float)shown); first = trunkPage * shown; } else trunkPage = 0;
            float tw = (ColW - (cols - 1) * G) / cols;
            if (list.Count == 0) EvLine("YOU HAVE NOTHING ELSE TO BRING: A LAMP OR A WRENCH FROM THE MECHANIC, PARTS OFF THE YARD", 22, ColL + 14f, y - 6f, ColW - 28f, 40f, Color.white, TextAnchor.MiddleLeft, false, null, 0.86f);
            for (int k = 0; k < shown && first + k < list.Count; k++)
            {
                var t = list[first + k];
                bool on = S.evPacked.Contains(t.key), fits = on || t.takes > 0 && full + t.takes <= EventGap.TrunkRoom;
                float tx = ColL + (k % cols) * (tw + G), ty = y - (k / cols) * (th + G);
                string name = "Btn_TRUNK_" + t.key;
                var b = CdButton(name, tx, ty, tw, th, on ? CdAmberBg : t.takes == 0 ? new Color(0.125f, 0.125f, 0.13f, 1f) : CdPressBg, t.takes == 0 ? null : (UnityEngine.Events.UnityAction)(() =>
                {
                    if (!EventGap.Pack(S, t.key, t.takes)) { Toast("no room left for it"); return; }
                    focusAfterRebuild = name.Substring(4);
                    LifeSimManager.Save(); Rebuild();
                }));
                float l = -tw * 0.5f, ny = -(th - 48f) * 0.5f;
                string pill = t.takes == 0 ? "STAYS" : on ? "IN" : fits ? "OUT" : "NO ROOM";
                float pw = CdPillW(pill);
                Color ink = t.takes == 0 ? new Color(0.62f, 0.62f, 0.64f, 1f) : Color.white;
                EvLine(t.name, 22, l + 14f, ny, tw - pw - 36f, 26f, ink, TextAnchor.MiddleLeft, true, b.transform);
                CdPill(b.transform, pill, l + tw - 10f, ny - 1f, on ? StGoodBg : StNoneBg, 26f);
                EvLine(t.says + (t.takes > 1 ? "  ·  TAKES " + t.takes : ""), 20, l + 14f, ny - 25f, tw - 28f, 24f, t.says.StartsWith("FOR: ") ? MenuKit.Accent : EvSilver, TextAnchor.MiddleLeft, false, b.transform, 0.86f);
            }
            if (list.Count > fit)
            {
                float mx = ColL + (cols - 1) * (tw + G), my = y - (rows - 1) * (th + G);
                CdAction("Btn_TRUNK_MORE", "MORE  ·  " + list.Count + " IN ALL", null, mx, my, tw, th, CdPressBg, () => { trunkPage++; focusAfterRebuild = "TRUNK_MORE"; Rebuild(); }, null, 22);
            }
            // ---- the foot ----
            float w1 = Mathf.Round((ColW - G) * 0.56f);
            CdAction("Btn_TRUNK_SHUT", trunkThen != null ? "SHUT IT AND GO" : "SHUT IT", full == 0 ? jack ? "THE JACK AND THE HAND TOOLS" : "THE HAND TOOLS" : TrunkWords(), ColL, foot, w1, bh, MenuKit.Accent, TrunkShut, trunkThen != null ? "road" : null, 28);
            CdAction("Btn_TRUNK_EMPTY", "EVERYTHING OUT", jack ? "THE JACK STAYS" : "THE HAND TOOLS STAY", ColL + w1 + G, foot, ColW - w1 - G, bh, CdPressBg, full > 0 ? () => { S.evPacked.Clear(); focusAfterRebuild = "TRUNK_SHUT"; LifeSimManager.Save(); Rebuild(); } : (UnityEngine.Events.UnityAction)null, null, 24);
        }
        int trunkPage;

        void TrunkShut()
        {
            var e = trunkEv != null ? Events.ActiveEntry(S, trunkEv) : null;
            if (e != null) e.packed = trunkRace + 1;
            var then = trunkThen;
            trunkThen = null;
            tab = trunkFrom;
            LifeSimManager.Save(); Rebuild();
            then?.Invoke();
        }
    }
}
