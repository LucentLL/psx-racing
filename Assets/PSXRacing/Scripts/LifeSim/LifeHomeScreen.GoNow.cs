using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// MENUS-1222 (owner 12-22, slide 18: "Selecting Event button on date and time of event, then going through options
    /// should give option to Go To or Drive, instead player has to back out and select drive"). THE NOW CARD: whatever
    /// is on in this block carries its own way out - the car to take, whether it will do, and the two buttons:
    ///   * GO TO THE EVENT: straight to its start line (the same launch the line at the end of the street makes: one
    ///     block, the event's road, hour and field);
    ///   * DRIVE THERE: out of your own drive, down your street; the line offers the race.
    /// It stands on the event's page (house and computer), on the race page of the house (event, club race, a race in
    /// the diary, a race picked now), on a club's page on its meet night, and THE JOB page has its own for the shift.
    /// Later today or another day, the same place says when the button comes (<see cref="LaterCard"/>).
    /// </summary>
    public partial class LifeHomeScreen
    {
        struct NowThing
        {
            /// <summary>"ON NOW  ·  MORNING", the thing's name, where and when.</summary>
            public string tag, title, line;
            /// <summary>Why this car cannot go (null = it can), and the word when it can.</summary>
            public System.Func<OwnedCar, string> refusal;
            public string fits;
            public string goLabel, goUnder;
            /// <summary>The direct way (null = there is only the drive).</summary>
            public System.Action go;
            public string driveLabel, driveUnder;
            /// <summary>Down your own street first (null = there is only the direct way).</summary>
            public System.Action drive;
            /// <summary>Stable name part of its buttons.</summary>
            public string key;
        }

        /// <summary>How tall the card is at this width (it stacks on a narrow page).</summary>
        static float NowCardH(float w) => w < 820f ? 172f : 112f;

        void NowCard(NowThing t, float left, ref float y, float w)
        {
            float h = NowCardH(w);
            bool stack = w < 820f;
            CdFrame("NowCard", left, y, w, h, MenuKit.Accent, CdAmberBg);
            float pad = 14f, bh = stack ? 88f : h - 2f * pad + 4f;
            float textW = stack ? w - 2f * pad : w * 0.31f - pad;
            // ---- what it is ----
            float ty = y - (stack ? 8f : 12f);
            EvRound(body, "NowDot", left + pad, ty - 7f, 12f, 12f, MenuKit.Active, 6f);
            EvLine(t.tag, 20, left + pad + 20f, ty, textW - 20f, 26f, MenuKit.Active, TextAnchor.MiddleLeft, true, null, 0.9f);
            EvLine(t.title, 28, left + pad, ty - 26f, textW, 34f, Color.white);
            if (!string.IsNullOrEmpty(t.line) && !stack)
                EvLine(t.line, 20, left + pad, ty - 60f, textW, 26f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
            // ---- which car, and the way out ----
            float rowTop = stack ? y - h + pad + bh - 4f : y - pad + 2f;
            float cl = stack ? left + pad : left + w * 0.31f + 8f, cw = stack ? w * 0.5f - pad - 5f : w * 0.35f - 8f;
            CarPicker("nowcar_" + t.key, cl, rowTop, cw, bh, t.refusal, t.fits);
            string no = t.refusal != null ? t.refusal(S.ActiveCar) : CarStays(S.ActiveCar);
            string stays = CarStays(S.ActiveCar);
            float bl = cl + cw + 10f, bw = left + w - pad - bl;
            bool both = t.go != null;
            // two ways out stand side by side, each a full-height target for a finger
            float gw = !both ? 0f : t.drive == null ? bw : Mathf.Round((bw - 8f) * 0.56f);
            if (both)
                CdAction("Btn_now_go_" + t.key, t.goLabel, no == null ? t.goUnder : no, bl, rowTop, gw, bh, MenuKit.Accent,
                    no == null ? (UnityEngine.Events.UnityAction)(() => t.go()) : null, null, 28);
            if (t.drive != null)
                CdAction("Btn_now_drive_" + t.key, t.driveLabel, stays == null ? (both ? "DOWN YOUR STREET" : t.driveUnder) : both ? null : stays, both ? bl + gw + 8f : bl, rowTop,
                both ? bw - gw - 8f : bw, bh, both ? new Color(0.20f, 0.36f, 0.55f, 1f) : MenuKit.Accent,
                stays == null ? (UnityEngine.Events.UnityAction)(() => t.drive()) : null, null, both ? 24 : 30);
            y -= h + CdGap;
        }

        /// <summary>The same place when it is not on yet: what the button will do, and when.</summary>
        void LaterCard(string tag, string when, string opens, Color ink, float left, ref float y, float w)
        {
            const float H = 54f;
            CdPanel("LaterCard", left, y, w, H);
            float tw = CdPillW(tag);
            CdPill(body, tag, left + 12f + tw, y - 13f, StGoodBg);
            float ow = Mathf.Min(w * 0.42f, Mathf.Ceil(EvTextW(opens, 20, true) * EvSq) + 34f);
            EvLine(when, 26, left + 12f + tw + 14f, y, w - tw - ow - 52f, H, ink);
            EvRound(body, "LaterOpens", left + w - ow - 10f, y - 8f, ow, H - 16f, new Color(0.16f, 0.16f, 0.17f, 1f), 10f);
            EvLine(opens, 20, left + w - ow + 4f, y - 8f, ow - 28f, H - 16f, new Color(0.70f, 0.70f, 0.72f, 1f), TextAnchor.MiddleCenter);
            y -= H + CdGap;
        }

        /// <summary>Two things due in one block: what the other one is, and the button that turns the page to it.</summary>
        void ClashRow(float left, float top, float w, string says, string button, System.Action swap)
        {
            const float Bh = 40f;
            float bw = Mathf.Min(w, Mathf.Ceil(EvTextW(button, 20, true) * EvSq) + 40f);
            CdPara(null, says, left, top, w, MenuKit.Bad, 20);
            int lines = Mathf.Max(1, Mathf.CeilToInt(EvTextW(says, 20, false) * 1.05f / w));
            var b = CdButton("Btn_now_other", left, top - lines * 26f - 4f, bw, Bh, CdPressBg, () => swap(), 10f);
            EvLine(button, 20, -bw * 0.5f + 12f, 0f, bw - 24f, Bh, Color.white, TextAnchor.MiddleCenter, true, b.transform);
        }

        static string NowTag(LifeState s) => "ON NOW  ·  " + LifeRules.SlotNames[Mathf.Clamp(s.slotIndex, 0, LifeRules.SlotCount - 1)];

        // =================== an event's race ===================

        /// <summary>A signed-up event race due in this block, as a now card.</summary>
        NowThing EventNow(Events.Due d)
        {
            int venue = Events.VenueOf(d.ev, d.race);
            var t = venue >= 0 ? TrackCatalog.At(venue) : null;
            var ev = d.ev;
            return new NowThing
            {
                key = "event",
                tag = NowTag(S),
                title = ev.name + "  ·  " + DragStands(ev, d.entry, d.race),
                line = (t != null ? t.name : "NOT IN THIS EDITION") + "  ·  " + TimeOfDay.ClockWords(Events.HourFor(ev, d.entry.edition, d.race)),
                refusal = c => CarStays(c) ?? Events.CarRefusal(ev, c, d.entry) ??
                               (venue < 0 ? "NOT IN THIS EDITION" : CarStays(c, LifeRules.RequiredFuelPct(t, c))),
                fits = "QUALIFIES",
                goLabel = "GO TO EVENT", goUnder = "TO THE START LINE",
                go = () => StartEventRace(d),
                driveLabel = "DRIVE THERE",
                // (a club race due at once: the line starts the one picked here)
                drive = () => EventDriveThere(d),
            };
        }

        /// <summary>
        /// The event page's own block, under its entry bar: the now card when a race of it is on in this block, the
        /// next one's day when it is later, nothing for an event not signed up for. Its height, drawn or not.
        /// </summary>
        float EventNowBlock(EventDef ev, EventEntry entry, float left, ref float y, float w)
        {
            if (entry == null) return 0f;
            float y0 = y;
            var d = Events.DueNow(S);
            if (d.Valid && d.ev == ev) NowCard(EventNow(d), left, ref y, w);
            else if (GapCard(ev, entry, left, ref y, w)) { }   // life148: the hours to the next race, the trunk for the first
            else
            {
                int r = Events.NextPending(entry, ev);
                if (r < 0) return 0f;
                int day = Events.RaceDay(ev, entry.edition, r), slot = Events.RaceSlot(ev, r);
                bool today = day == S.day;
                string when = (today ? "TODAY, " + LifeRules.SlotNames[slot] : Events.WhenLine(ev, entry.edition, r)) + (ev.drag ? "" : "  ·  RACE " + (r + 1));
                LaterCard("SIGNED UP", when, "GO TO EVENT  -  OPENS " + (today ? "AT " + LifeRules.SlotNames[slot] : "THAT " + LifeRules.SlotNames[slot]),
                    today ? MenuKit.Accent : Color.white, left, ref y, w);
            }
            return y0 - y;
        }

        /// <summary>Down his own street to the line (a club race due at once: the line starts the one picked here); life148: the
        /// trunk is loaded first, once, when there is a race after this one out there.</summary>
        void EventDriveThere(Events.Due d)
        {
            if (!TrunkAsked(d.ev, d.entry, d.race, () => EventDriveThere(d))) return;
            evOverClubOrd = Duty.NowOrd(S);
            if (d.ev.drag) { StartDragEvent(d, true); return; }   // (the strip is in the city, not at the end of his street: the round map leads there)
            StartTown();
        }

        /// <summary>
        /// life148 (EventGap, LAB row): the same place on the event's page while a race of it is still to come. With one behind him:
        /// how long there is, and the way to the page with the hours in it. Before the first: the trunk, when it matters.
        /// </summary>
        bool GapCard(EventDef ev, EventEntry entry, float left, ref float y, float w)
        {
            if (!EventGap.On || entry == null) return false;
            var g = EventGap.Of(S, ev);
            int r = Events.NextPending(entry, ev);
            if (g == null && !EventGap.PackFor(ev, entry, r)) return false;
            const float H = 54f;
            CdPanel("LaterCard", left, y, w, H);
            string tag = "SIGNED UP", when = Events.WhenLine(ev, entry.edition, r) + "  ·  RACE " + (r + 1);
            float tw = CdPillW(tag), bw = Mathf.Min(w * 0.42f, 330f);
            CdPill(body, tag, left + 12f + tw, y - 13f, StGoodBg);
            EvLine(when, 26, left + 12f + tw + 14f, y, w - tw - bw - 42f, H, Color.white);
            string label = g == null ? "PACK THE TRUNK" : g.InDays ? g.Days + " DAYS TO THE RACE" : EventGap.Hours(g.Blocks * Workbench.BlockMin) + " TO THE RACE";
            var b = CdButton("Btn_GAP_OPEN", left + w - bw - 8f, y - 6f, bw, H - 12f, MenuKit.Accent, () =>
            {
                if (g == null) { OpenTrunk(ev, r, null); return; }
                gapEv = ev.id; gapPlace = -1; gapPage = 0;
                tab = "eventgap"; Rebuild();
            }, 10f);
            EvLine(label, 24, -bw * 0.5f + 12f, 0f, bw - 24f, H - 12f, EvInk, TextAnchor.MiddleCenter, true, b.transform);
            y -= H + CdGap;
            return true;
        }

        /// <summary>The event's page was opened from a block of the calendar: BACK goes there.</summary>
        bool evFromCalendar;

        /// <summary>
        /// The calendar's column for a block that holds a signed-up race (the owner's way in: "Selecting Event button on date
        /// and time of event"): what it is, where and when, what it paid if it is over, and the door to its page.
        /// </summary>
        bool PlannerEvent(int day, int slot, bool past, ref float y, float x, float w)
        {
            var d = Events.On ? Events.RaceAt(S, day, slot) : default;
            if (!d.Valid || !EventBlockLines(day, slot, past, out var says)) return false;
            int venue = Events.VenueOf(d.ev, d.race);
            EvLine(d.ev.name, 26, x, y, w, 34f, Color.white);
            y -= 36f;
            EvLine(Events.RaceWord(d.ev, d.race) + (venue >= 0 ? "  ·  " + TrackCatalog.At(venue).name : "") + "  ·  " +
                   TimeOfDay.ClockWords(Events.HourFor(d.ev, d.entry.edition, d.race)), 20, x, y, w, 26f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
            y -= 34f;
            bool open = !past && Events.PlaceOf(d.entry, d.race) == Events.Pending;
            bool plain = open && (says.Item3.StartsWith("RACE ") || says.Item3 == DragBlockWord);
            CdPill(null, plain ? "SIGNED UP" : says.Item3, x + CdPillW(plain ? "SIGNED UP" : says.Item3), y,
                says.Item4 == MenuKit.Bad ? StBadBg : StGoodBg);
            y -= 40f;
            CdAction("Btn_EVENT_PAGE", "OPEN THE EVENT", open ? "THE CAR, THE FIELD, GO TO EVENT WHEN IT IS ON" : null, x, y, w, 72f, MenuKit.Accent,
                () => { tab = "events"; evView = d.ev.id; evFromCalendar = true; evConfirmWithdraw = false; Rebuild(); }, null, 26);
            y -= 82f;
            return true;
        }

        // =================== a club's race, a club's meet ===================

        NowThing ClubRaceNow(ClubDef c, TrackCatalog.TrackDef t, Clubs.Opponent opp)
        {
            return new NowThing
            {
                key = "club",
                tag = "REQUIRED NOW  ·  " + LifeRules.SlotNames[S.slotIndex],
                title = c.shortName + (t.strip ? Clubs.NightMatch(c, S.day) ? " CLUB NIGHT" : " DRAG NIGHT" : Clubs.IsFixtureWeek(S.day) ? " CLUB MATCH" : " CLUB RACE") + "  ·  VS " + (Clubs.IsFixtureWeek(S.day) && Clubs.MatchOf(S, c, S.day) is ClubMatch cm && cm.form == Clubs.FormTeam ? Clubs.ById(cm.other).shortName : "#" + opp.rank + " " + opp.alias),
                line = t.name + "  ·  THE CLUB RUNS " + c.rule,
                refusal = car => CarStays(car) ?? (Clubs.Fits(c, car) ? CarStays(car, LifeRules.RequiredFuelPct(t, car)) : "WRONG CAR") ??
                                 (!opp.Valid || opp.spec == null ? "NOBODY TURNED UP" : null),
                fits = "QUALIFIES",
                goLabel = "GO TO RACE", goUnder = t.strip ? "TO THE LINE AT THE STRIP" : "TO THE START LINE",
                go = () => StartClubRace(c),
                driveLabel = "DRIVE THERE",
                drive = () => { if (t.strip) { StartClubNight(c, true); return; } evOverClubOrd = -1; clubRacePick = c.id; StartTown(); },
            };
        }

        /// <summary>A meet at the lot in this block (the open one, or a club's): the drive into town, where the arrow
        /// points at the lot.</summary>
        NowThing MeetNow(string title, string rule, System.Func<OwnedCar, string> fits)
        {
            return new NowThing
            {
                key = "meet",
                tag = NowTag(S), title = title, line = CarMeets.PlaceName + (string.IsNullOrEmpty(rule) ? "" : "  ·  " + rule),
                refusal = c => CarStays(c) ?? (fits != null ? fits(c) : null), fits = fits != null ? "QUALIFIES" : "READY",
                driveLabel = "DRIVE TO THE MEET", driveUnder = "THE ARROW POINTS TO THE LOT",
                drive = StartTown,
            };
        }

        // =================== a race of the player's own ===================

        /// <summary>The race page at home: the venue on it, now - from the diary or picked on the page.</summary>
        NowThing RaceNow(TrackCatalog.TrackDef t, int venue, bool booked, int hour, int traffic, bool racedToday)
        {
            System.Action keep = () =>
            {
                S.trackIndex = venue;
                if (booked) LifeRules.Unbook(S, S.day);
                LifeSimManager.Save();
            };
            return new NowThing
            {
                key = "race",
                tag = (booked ? "ON THE CALENDAR  ·  " : "THIS BLOCK  ·  ") + LifeRules.SlotNames[S.slotIndex],
                title = t.name, line = TimeOfDay.Label(hour),
                refusal = c => racedToday ? "RACED TODAY" : CarStays(c, LifeRules.RequiredFuelPct(t, c)),
                fits = "READY",
                goLabel = "GO TO RACE", goUnder = "TO THE START LINE",
                go = () => { keep(); StartRace(false, null, hour, traffic); },
                driveLabel = "DRIVE THERE",
                drive = () =>
                {
                    // written into this block, so the line at the end of the street has it
                    S.trackIndex = venue;
                    if (!booked && LifeRules.CanBookAt(S, S.day, S.slotIndex))
                        LifeRules.Book(S, S.day, S.slotIndex, venue, false, hour, traffic);
                    LifeSimManager.Save();
                    StartTown();
                },
            };
        }
    }
}
