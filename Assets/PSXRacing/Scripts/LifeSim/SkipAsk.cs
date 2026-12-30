using System.Collections.Generic;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// WHAT WOULD BE MISSED (life148-1228; the owner, 2026-12-28: "There should be a confirmation prompt before skipping
    /// Events or obligations like Car Meets or Work Shift").
    ///
    /// One list for every press that moves the clock: what is on the calendar in the blocks it would pass, what it is
    /// called, and what missing it costs by the rules that charge it (Events.Tick, WorkSchedule.OnShiftMissed,
    /// Clubs.OnClubMiss, DynoShop.Tidy, Blacklist.TickLadder, the bookings of LifeRules). Nothing is decided here and
    /// nothing is stored: a list with nothing in it means nobody has to be asked. <see cref="SkipPrompt"/> does the asking.
    /// </summary>
    public static class SkipAsk
    {
        public const string Event = "event", Race = "race", Shift = "shift", Meet = "meet", ClubRace = "clubrace",
                            Lot = "lot", Dyno = "dyno", CallOut = "callout";

        /// <summary>One thing that would be missed.</summary>
        public class Miss
        {
            /// <summary>Which kind it is, and which one of its kind (one press may miss two clubs).</summary>
            public string kind, key;
            /// <summary>As the question says it: "ROOKIE - RACE 1 OF 2", "YOUR SHIFT AT TONY'S".</summary>
            public string name;
            /// <summary>"SAT JUN 19 · MORNING".</summary>
            public string when;
            /// <summary>What it costs, in a sentence or two.</summary>
            public string cost;
            /// <summary>Only its first part goes by: he can still turn up late (a shift is two blocks long).</summary>
            public bool partly;
            public int ord;
        }

        /// <summary>
        /// Everything on the calendar in the next <paramref name="blocks"/> blocks, the one the clock is in included.
        /// </summary>
        /// <param name="attending">What the time is being spent ON (one of the words above, a club's with its id:
        /// "meet:jp"): it is not missed.</param>
        public static List<Miss> In(LifeState s, int blocks, string attending = null)
        {
            var list = new List<Miss>();
            if (s == null || s.day < 1 || blocks < 1) return list;
            int now = Duty.NowOrd(s), end = now + blocks;
            for (int ord = now; ord < end; ord++)
            {
                int day = ord / LifeRules.SlotCount, slot = ord % LifeRules.SlotCount;
                EventRace(s, day, slot, attending, list);
                Road(s, ord, attending, list);
                OwnRace(s, day, slot, attending, list);
                bool club = Owed(s, day, slot, now, end, attending, list);
                Meeting(s, day, slot, attending, club, list);
                if (attending != Dyno && DynoShop.Booked(s) && DynoShop.Of(s).day == day && DynoShop.Of(s).slot == slot)
                    Add(list, new Miss { kind = Dyno, name = "YOUR TIME ON THE DYNO", ord = ord,
                        cost = "Your time goes to somebody else. Nothing to pay, and you can book again." });
            }
            Series(s, now, end, attending, list);
            return list;
        }

        static void Add(List<Miss> list, Miss m)
        {
            if (m.key == null) m.key = m.kind;
            m.when = LifeRules.DateLabel(m.ord / LifeRules.SlotCount) + "  ·  " + LifeRules.SlotNames[m.ord % LifeRules.SlotCount];
            list.Add(m);
        }

        // ---------------- a race he signed up for ----------------

        static void EventRace(LifeState s, int day, int slot, string attending, List<Miss> list)
        {
            if (attending == Event || !Events.PendingAt(s, day, slot)) return;
            var d = Events.RaceAt(s, day, slot);
            if (d.entry.inFlight == d.race) return;   // on the grid with it
            string key = Event + ":" + d.entry.Key + ":" + d.race;
            if (list.Exists(m => m.key == key)) return;   // (said already: it is the road to it he misses)
            Add(list, new Miss { kind = Event, key = key, ord = Duty.Ord(day, slot),
                name = d.ev.shortName + " - " + RaceOf(d), cost = EventCost(d) });
        }

        /// <summary>(life148, EventGap) The road to the next race of an event he is in the middle of: from home it takes the block
        /// before the start, and who lets that one go by is not there.</summary>
        static void Road(LifeState s, int ord, string attending, List<Miss> list)
        {
            if (!EventGap.On || attending == Event) return;
            int day = (ord + 1) / LifeRules.SlotCount, slot = (ord + 1) % LifeRules.SlotCount;
            if (!Events.PendingAt(s, day, slot)) return;
            var d = Events.RaceAt(s, day, slot);
            var g = EventGap.Of(s, d.ev);
            if (g == null || g.next != d.race || !EventGap.NeedsRoad(s, g)) return;
            Add(list, new Miss { kind = Event, key = Event + ":" + d.entry.Key + ":" + d.race, ord = ord + 1,
                name = d.ev.shortName + " - " + RaceOf(d), cost = "The road to the track takes the " + LifeRules.SlotNames[ord % LifeRules.SlotCount] + ": who is not on it by then is not at the start. " + EventCost(d) });
        }

        /// <summary>"RACE 1 OF 2", and for an event of one race "THE RACE".</summary>
        public static string RaceOf(Events.Due d) => d.ev.races.Length > 1 ? "RACE " + (d.race + 1) + " OF " + d.ev.races.Length : d.ev.drag ? "THE DRAGS" : "THE RACE";

        static string EventCost(Events.Due d)
        {
            var ev = d.ev;
            int later = 0, run = 0; bool allWon = true;
            for (int r = 0; r < ev.races.Length; r++)
            {
                if (r == d.race) continue;
                int p = Events.PlaceOf(d.entry, r);
                if (r > d.race && p == Events.Pending) later++;
                if (p > 0) run++;
                if (r < d.race && p != 1) allWon = false;
            }
            string t = "A no-show: no prize money, " + (ev.street ? "street rep -" + Events.NoShowStreetRep : "racing rep -" + Events.NoShowRacingRep);
            string gone = d.entry.fee > 0 && later == 0 && run == 0 ? "your " + MenuKit.Money(d.entry.fee) + " entry fee" : null;
            string bonus = ev.bonus > 0 && ev.races.Length > 1 && allWon && !d.entry.bonusPaid ? "the " + MenuKit.Money(ev.bonus) + " bonus for winning every race" : null;
            if (gone != null && bonus != null) t += ", and " + gone + " and " + bonus + " are gone.";
            else if (gone != null || bonus != null) t += ", and " + (gone ?? bonus) + " is gone.";
            else t += ".";
            if (later > 0) t += later == 1 ? " Race " + (d.race + 2) + " is still yours." : " The other " + later + " races are still yours.";
            return t;
        }

        // ---------------- a race he wrote into the calendar himself ----------------

        static void OwnRace(LifeState s, int day, int slot, string attending, List<Miss> list)
        {
            if (attending == Race || day == s.day && LifeRules.RacedToday(s)) return;   // (one a day: this one cannot be run any more)
            var b = LifeRules.BookingAt(s, day, slot);
            if (b == null) return;
            Add(list, new Miss { kind = Race, ord = Duty.Ord(day, slot),
                name = "YOUR RACE" + (b.trackIndex >= 0 && b.trackIndex < TrackCatalog.Count ? " AT " + TrackCatalog.At(b.trackIndex).name.ToUpperInvariant() : ""),
                cost = "It comes off the calendar. Nothing to pay." });
        }

        // ---------------- the shift, the clubs ----------------

        /// <returns>A club of his meets in this block (whether it is missed or not).</returns>
        static bool Owed(LifeState s, int day, int slot, int now, int end, string attending, List<Miss> list)
        {
            bool club = false;
            foreach (var o in Duty.StartingOn(s, day))
            {
                if (o.kind == Duty.KindMeet && o.slot == slot) club = true;
                int from = Duty.Ord(o.day, o.slot), to = from + o.span, here = Duty.Ord(day, slot);
                // once each: in its first block, or in the one the clock stands in when it has begun already
                if (here != (from < now ? now : from) || here >= to) continue;
                if (Duty.RecordFor(s, o) != null || CrashFates.ExcusedOn(s, day)) continue;
                if (o.kind == Duty.KindShift)
                {
                    if (attending == Shift || day == s.day && (s.workedToday || PizzaRun.ShiftOn)) continue;
                    bool part = to > end;
                    int n = WorkSchedule.MissesInWindow(s, day) + 1;
                    Add(list, new Miss { kind = Shift, ord = here, partly = part, name = "YOUR SHIFT AT TONY'S",
                        cost = part ? "You can still clock on in the " + LifeRules.SlotNames[end % LifeRules.SlotCount].ToLowerInvariant() + ", for what is left of it."
                             : n >= WorkSchedule.LayoffMisses ? "No pay, and it is your " + Nth(n) + " missed shift in " + WorkSchedule.LayoffWindowDays + " days: you are laid off."
                             : "No pay, and a warning. Miss one more within " + WorkSchedule.LayoffWindowDays + " days and you are laid off." });
                    continue;
                }
                bool meet = o.kind == Duty.KindMeet;
                string kind = meet ? Meet : ClubRace, key = kind + ":" + o.club;
                if (attending == key) continue;
                var c = Clubs.ById(o.club);
                if (c == null) continue;
                int strike = Clubs.MissesInWindow(s, c, day) + 1;
                string cost = strike >= Clubs.MissesToDrop ? "Strike " + strike + " of " + Clubs.MissesToDrop + ": you are out of the club."
                    : "Strike " + strike + " of " + Clubs.MissesToDrop + ". Miss one more within " + Clubs.MissWindowDays + " days and you are out.";
                if (!Clubs.OwnsQualifying(s, c)) cost += " You own no " + Clubs.RuleCarsWords(c) + ", so it counts even if you go.";
                Add(list, new Miss { kind = kind, key = key, ord = here, name = "THE " + c.shortName + (meet ? " CLUB MEET" : " CLUB RACE"), cost = cost });
            }
            return club;
        }

        static string Nth(int n) => n == 1 ? "first" : n == 2 ? "second" : n == 3 ? "third" : n + "th";

        /// <summary>The open meet at the lot: nobody is owed it, but it is on, and it is gone in the morning.</summary>
        static void Meeting(LifeState s, int day, int slot, string attending, bool club, List<Miss> list)
        {
            if (attending == Lot || club || !CarMeets.MeetAt(day, slot)) return;
            if (day == s.day && (CarMeets.ArrivedTonight(s) || CarMeets.RacedTonight(s))) return;   // he has been
            int next = CarMeets.NextMeetDay(day + 1);
            Add(list, new Miss { kind = Lot, ord = Duty.Ord(day, slot), name = "THE CAR MEET",
                cost = "Missing it costs nothing. The next one is " + LifeRules.DateLabel(next) + ", " + LifeRules.SlotNames[CarMeets.MeetSlot].ToLowerInvariant() + "." });
        }

        // ---------------- the call-out's last day ----------------

        static void Series(LifeState s, int now, int end, string attending, List<Miss> list)
        {
            var ch = s.blChallenge;
            if (attending == CallOut || ch == null || !ch.Live || ch.legInFlight) return;
            if (s.day > ch.deadlineDay || end / LifeRules.SlotCount <= ch.deadlineDay) return;
            int left = Blacklist.LegsLeft(ch);
            if (left < 1) return;
            Add(list, new Miss { kind = CallOut, ord = now, name = ch.alias + "'S CALL-OUT",
                cost = "This is its last day. " + (left == 1 ? "The race" : "The " + left + " races") + " you have not run " + (left == 1 ? "counts" : "count") + " as lost." });
        }

        // ---------------- the question ----------------

        /// <summary>"SLEEP THROUGH ROOKIE - RACE 1 OF 2?" With more than one it counts them; the page lists them all.</summary>
        /// <param name="ask">"SLEEP THROUGH {0}?"</param>
        public static string Title(List<Miss> list, string ask)
        {
            if (list == null || list.Count == 0) return "";
            string what = list.Count == 1 ? (list[0].partly ? "THE START OF " : "") + list[0].name : list.Count + " THINGS ON THE CALENDAR";
            return ask.Replace("{0}", what);
        }

        /// <summary>The same in one line, for the note under SLEEP: "ROOKIE - RACE 1 OF 2", "ROOKIE - RACE 1 OF 2 + 1 MORE", or null.</summary>
        public static string Short(List<Miss> list) =>
            list == null || list.Count == 0 ? null : list[0].name + (list.Count > 1 ? " + " + (list.Count - 1) + " MORE" : "");

        /// <summary>Shorter still, where a column has no room for the name.</summary>
        public static string Brief(List<Miss> list)
        {
            if (list == null || list.Count == 0) return null;
            if (list.Count > 1) return list.Count + " THINGS";
            switch (list[0].kind)
            {
                case Event: case Race: return "YOUR RACE";
                case Shift: return "YOUR SHIFT";
                case Meet: return "THE CLUB MEET";
                case ClubRace: return "THE CLUB RACE";
                case Dyno: return "THE DYNO";
                case CallOut: return "THE CALL-OUT";
                default: return "THE CAR MEET";
            }
        }

        // ---------------- a yes stands while the clock does ----------------
        // One trip asks at more than one door (out of the town, to the start line, home again), and it is one block. What
        // he has said yes to in it is not asked again; when the clock moves, or another career is loaded, it is forgotten.
        static readonly HashSet<string> yes = new HashSet<string>();
        static LifeState yesOf;
        static int yesOrd;

        static bool Fresh(LifeState s)
        {
            if (yesOf == s && yesOrd == Duty.NowOrd(s)) return true;
            yes.Clear(); yesOf = s; yesOrd = Duty.NowOrd(s);
            return false;
        }

        public static void SaidYes(LifeState s, string group, List<Miss> list)
        {
            Fresh(s);
            foreach (var m in list) yes.Add(group + "|" + m.key);
        }

        /// <summary>What is still to be asked about: <see cref="In"/> without what he has said yes to for this errand.</summary>
        public static List<Miss> Open(LifeState s, int blocks, string group, string attending = null)
        {
            var list = In(s, blocks, attending);
            if (list.Count > 0 && Fresh(s)) list.RemoveAll(m => yes.Contains(group + "|" + m.key));
            return list;
        }

        public static void ForgetYes() { yes.Clear(); yesOf = null; }
    }
}
