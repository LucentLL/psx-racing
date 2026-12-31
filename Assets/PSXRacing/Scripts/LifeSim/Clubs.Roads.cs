using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// CLUBS HOLD ROADS (clubs152; the owner, 2026-12-31: "I'd like to see more incentive to be in a car club ... nothing happened after I won the race.
    /// Maybe car clubs battle for ownership of tracks. This can be 4v4 simultaneous racing or even 3v3, but its three races of 1v1 like Initial D").
    ///
    /// A ROAD is one name on the map: both ways and its sprints together. Parking decks and the drag strip are businesses and belong to nobody. Every road
    /// has one club (<see cref="ClubRoad"/>). Every second week each club has a MATCH (<see cref="ClubMatch"/>) for one named road, drawn and announced a
    /// week ahead: in turn it goes for a road of another club and defends one of its own. The winner has the road.
    ///   a narrow road (the mountains, the two bridges) - three races, one against one; he picks which of the three he drives, two won take it.
    ///   a wide road (Charlotte)                        - four against four in one race, points by place.
    /// The match is scored the moment his race is over and kept, pair by pair, for the page that shows it (LifeHomeScreen.ClubMatch.cs). The clubs he is
    /// not in race each other in the same weeks by the same rule. Nothing here is written ahead: every result is drawn when its race is run.
    /// The numbers are all in Clubs.cs.
    /// </summary>
    public static partial class Clubs
    {
        public const string FormDuels = "DUELS", FormTeam = "TEAM", FormStrip = "STRIP", FormPairs = "PAIRS";

        // =================== the roads ===================

        /// <summary>The road a course is on, by the id of the course that names it; "" for what no club can hold.</summary>
        public static string RoadOf(TrackCatalog.TrackDef t) =>
            t == null || t.strip || t.IsRoam || t.IsDeckRun ? "" : t.IsSprintVariant ? t.sprintOf : t.Reversed ? t.reverseOf : t.id;

        /// <summary>Every road of this build, in the catalog's order: its id and the course a match on it is run on.</summary>
        public static List<(string road, int track)> Roads()
        {
            var list = new List<(string road, int track)>();
            for (int i = 0; i < TrackCatalog.Count; i++)
            {
                if (!TrackCatalog.Offered(i)) continue;
                var t = TrackCatalog.At(i);
                string road = RoadOf(t);
                if (string.IsNullOrEmpty(road)) continue;
                int k = list.FindIndex(r => r.road == road);
                if (k < 0) list.Add((road, i));
                else if (t.id == road) list[k] = (road, i);
            }
            return list;
        }

        /// <summary>A road's name in a line: "BLOWING ROCK". Where two roads share the front of it, all of it.</summary>
        public static string RoadShort(string road)
        {
            var roads = Roads();
            int k = roads.FindIndex(r => r.road == road);
            if (k < 0) return "A ROAD";
            string name = TrackCatalog.At(roads[k].track).name, front = Front(name);
            foreach (var r in roads) if (r.road != road && Front(TrackCatalog.At(r.track).name) == front) return name.Replace(" — ", ", ");
            return front;
        }
        static string Front(string name) { int d = name.IndexOf(" — ", System.StringComparison.Ordinal); return d > 0 ? name.Substring(0, d) : name; }

        /// <summary>Who has the road, or null (a deck, the strip, the open city).</summary>
        public static ClubRoad HoldOf(LifeState s, string road)
        {
            if (s == null || string.IsNullOrEmpty(road)) return null;
            if (s.clubRoads == null || s.clubRoads.Count == 0) EnsureRoads(s);
            return s.clubRoads.Find(r => r.road == road);
        }
        public static ClubDef HolderOf(LifeState s, string road) => ById(HoldOf(s, road)?.club);
        public static ClubDef HolderOf(LifeState s, int track) => HolderOf(s, RoadOf(TrackCatalog.At(track)));

        public static List<ClubRoad> RoadsOf(LifeState s, ClubDef c)
        {
            if (s != null && (s.clubRoads == null || s.clubRoads.Count == 0)) EnsureRoads(s);
            return s == null || c == null ? new List<ClubRoad>() : s.clubRoads.FindAll(r => r.club == c.id);
        }

        /// <summary>"HELD BY THE EURO CLUB SINCE JUL 4"; null where nobody holds.</summary>
        public static string HeldLine(LifeState s, int track)
        {
            var h = HoldOf(s, RoadOf(TrackCatalog.At(track)));
            var c = ById(h?.club);
            return c == null ? null : "HELD BY THE " + c.name + " " + Since(h);
        }
        public static string Since(ClubRoad h) => h.since > 0 ? "SINCE " + LifeRules.LogDate(h.since) : "SINCE LAST SEASON";

        /// <summary>
        /// Every road has exactly one club, and the next match is drawn. Safe to call at any time: what is stored stays. A save from before the clubs held
        /// roads gets them dealt here, once: to a club that has the road on its own list, the one with the fewest first; a road on no list goes to an
        /// ordinary club with the fewest.
        /// </summary>
        public static void EnsureRoads(LifeState s)
        {
            if (s == null || s.day < 1) return;
            if (s.clubRoads == null) s.clubRoads = new List<ClubRoad>();
            if (s.clubMatches == null) s.clubMatches = new List<ClubMatch>();
            var roads = Roads();
            for (int i = s.clubRoads.Count - 1; i >= 0; i--)
            {
                var r = s.clubRoads[i];
                if (r == null || ById(r.club) == null || s.clubRoads.FindIndex(o => o != null && o.road == r.road) < i) s.clubRoads.RemoveAt(i);
            }
            bool first = s.clubRoads.Count == 0 && s.clubMatches.Count == 0;
            if (roads.Exists(r => !s.clubRoads.Exists(h => h.road == r.road)))
            {
                var rng = new System.Random(Hash("roads:" + s.playerName));
                int Held(ClubDef c) => s.clubRoads.FindAll(h => h.club == c.id).Count;
                foreach (bool listed in new[] { true, false })
                    foreach (var r in roads)
                    {
                        if (s.clubRoads.Exists(h => h.road == r.road)) continue;
                        var who = new List<ClubDef>();
                        foreach (var c in All) if (listed ? Lists(c, r.road) : !c.elite) who.Add(c);
                        if (who.Count == 0) continue;
                        int fewest = int.MaxValue;
                        foreach (var c in who) fewest = Mathf.Min(fewest, Held(c));
                        who.RemoveAll(c => Held(c) > fewest);
                        s.clubRoads.Add(new ClubRoad { road = r.road, club = who[rng.Next(who.Count)].id });
                    }
            }
            if (first) RebuildOldMatch(s);
            SettleOver(s);
            DrawMatches(s);
        }

        static bool Lists(ClubDef c, string road)
        {
            foreach (var id in c.venues) if (id == road || TrackCatalog.TryIndexOf(id, out int i) && RoadOf(TrackCatalog.At(i)) == road) return true;
            return false;
        }

        /// <summary>
        /// THE CLUB'S OWN PEOPLE AT THE START OF ITS ROAD: which members stand there today and the car each came in, <see cref="MembersAtStart"/> at most. The
        /// same all day, others another day; never him, and nobody who is in this race. Empty where nobody holds (deck, strip, open city). Only the list:
        /// where they stand is the placing code's business (PeopleLife).
        /// </summary>
        public static List<(string alias, CarSpec car)> AtTheStart(LifeState s, int track, out ClubDef club)
        {
            var list = new List<(string, CarSpec)>(); string road = RoadOf(TrackCatalog.At(track)); club = HolderOf(s, road); if (club == null) return list;
            var racing = new HashSet<string>((RaceHandoff.ClubNames ?? "").Split(';')) { RaceHandoff.ClubOpponent ?? "" };
            var who = Board(s, club).FindAll(e => !e.IsPlayer && !racing.Contains(e.alias)); var rng = new System.Random(Hash("start:" + road + ":" + s.day));
            while (who.Count > 0 && list.Count < MembersAtStart)
            {
                int i = rng.Next(who.Count); var car = MemberCar(club, who[i].alias); if (car != null) list.Add((who[i].alias, car)); who.RemoveAt(i);
            }
            return list;
        }

        // =================== the draw ===================

        /// <summary>The match of this club in the week of that day, drawn or run; null when it is not known yet (or the week has none).</summary>
        public static ClubMatch MatchOf(LifeState s, ClubDef c, int day)
        {
            if (s == null || c == null || day < 1) return null;
            if (s.clubMatches == null || s.clubRoads == null || s.clubRoads.Count == 0) EnsureRoads(s);
            return s.clubMatches.Find(m => m.club == c.id && m.form != FormPairs && LifeRules.WeekStart(m.day) == LifeRules.WeekStart(day));
        }

        /// <summary>The last match of one of his clubs that has been run (his own, or any of the club's), newest first.</summary>
        public static ClubMatch LastMatch(LifeState s, ClubDef c) => s?.clubMatches?.FindLast(m => m.done && m.club == c.id && m.rows.Count > 0);

        /// <summary>
        /// The matches of the coming match week, every club's on its own race day. Drawn on the Sunday of the ordinary week before it, so the date, the road
        /// and the way it is run stand in the calendar a week ahead. One road is at stake once in a round.
        /// </summary>
        static void DrawMatches(LifeState s)
        {
            bool Full(ClubDef x) => RoadsOf(s, x).Count >= RoadsEnough;
            int round = WeekIndex(s.day) / FixtureEveryWeeks, week = LifeRules.WeekStart(s.day) + (IsFixtureWeek(s.day) ? 0 : 7 * (FixtureEveryWeeks - 1));
            bool Known(string road) => s.clubMatches.Exists(m => !m.done && AtStake(m) && m.road == road);
            // (his own clubs first: what is left over is the others' affair)
            var order = new List<ClubDef>(All);
            order.Sort((a, b) => (IsMember(s, b) ? 1 : 0) != (IsMember(s, a) ? 1 : 0) ? (IsMember(s, b) ? 1 : 0) - (IsMember(s, a) ? 1 : 0) : IndexOf(a) - IndexOf(b));
            foreach (var c in order)
            {
                int day = week + c.raceCol;
                if (day < s.day || day == s.day && s.slotIndex >= c.raceSlot || s.clubMatches.Exists(m => m.club == c.id && LifeRules.WeekStart(m.day) == week)) continue;
                bool mine = IsMember(s, c);
                var others = new List<ClubDef>();
                foreach (var o in All) if (o != c && (c.elite || !o.elite || !mine) && (mine || !IsMember(s, o))) others.Add(o);
                if (others.Count == 0) continue;
                int turn = round % others.Count;
                bool attack = (round + IndexOf(c)) % 2 == 0 || mine && day - s.day < NoticeDays;
                int Asked(ClubDef o) => s.clubMatches.FindAll(m => !m.done && m.other == o.id).Count;
                // Whom: his club goes round them all in turn. Of the others everybody goes for the one with the most roads that has not been asked yet.
                var rota = new List<ClubDef>();
                for (int k = 0; k < others.Count; k++) rota.Add(others[(turn + k) % others.Count]);
                if (!mine && attack) { var by = new List<ClubDef>(rota); rota.Sort((a, b) => { int d = RoadsOf(s, b).Count - 2 * Asked(b) - (RoadsOf(s, a).Count - 2 * Asked(a)); return d != 0 ? d : by.IndexOf(a) - by.IndexOf(b); }); }
                ClubMatch drawn = null;
                foreach (var o in rota)
                {
                    if (mine && o != rota[0]) break;   // (the other club of the week is his club's only one)
                    foreach (bool going in new[] { attack, !attack })
                    {
                        if (!going && mine && day - s.day < NoticeDays) continue;   // (his club is never attacked without notice)
                        if (going ? !mine && Full(c) : Full(o)) continue;
                        var pool = RoadsOf(s, going ? o : c); pool.RemoveAll(h => Known(h.road) || !Roads().Exists(r => r.road == h.road));
                        if (pool.Count < 2) continue;   // NOBODY ASKS A CLUB FOR ITS LAST ROAD (one that is not at stake yet has to be left)
                        var at = pool[new System.Random(Hash("draw:" + week + ":" + c.id)).Next(pool.Count)];
                        drawn = new ClubMatch { club = c.id, other = o.id, day = day, road = at.road, holder = at.club, form = FormOn(TrackOf(at.road)) };
                        break;
                    }
                    if (drawn != null) break;
                }
                if (drawn == null && mine)
                {
                    // both of them down to the last: a match for the money and his place, on a road of the club's own choice, and nobody can lose it
                    string on = RoadOf(TrackCatalog.At(RaceVenue(c, day))); if (on == "" && RoadsOf(s, c).Count > 0) on = RoadsOf(s, c)[0].road;
                    if (on != "") drawn = new ClubMatch { club = c.id, other = rota[0].id, day = day, road = on, form = FormOn(TrackOf(on)) };
                }
                if (drawn == null) continue;
                s.clubMatches.Add(drawn);
                if (mine) Announce(s, drawn);
            }
            // the book: the matches he drove or watched, and what is still to come
            while (true)
            {
                var ran = s.clubMatches.FindAll(m => m.done);
                if (ran.Count <= MatchesKept) break;
                s.clubMatches.Remove(ran.Find(m => m.rows.Count == 0) ?? ran[0]);
            }
        }

        public static int TrackOf(string road) { int k = Roads().FindIndex(r => r.road == road); return k < 0 ? TrackCatalog.FirstOffered() : Roads()[k].track; }

        static string Said(ClubDef c) => c.shortName.Substring(0, 1) + c.shortName.Substring(1).ToLowerInvariant();

        /// <summary>How a match on this course is run: by its width, and one against one where it is over in half a minute.</summary>
        public static string FormOn(int track)
        {
            var t = TrackCatalog.At(track);
            return t.IsDragEvent || t.roadWidth < NarrowRoadM || t.RaceMeters < ShortRoadM ? FormDuels : FormTeam;
        }
        /// <summary>How many a side, where the match is one race.</summary>
        public static int SideOf(ClubMatch m) => Mathf.Min(MatchTeam, RaceField.MaxFor(TrackCatalog.At(TrackOf(m.road))) / 2);
        public static string FormWords(ClubMatch m)
        {
            if (m.form == FormTeam) return SideOf(m) + " AGAINST " + SideOf(m);
            return m.form == FormDuels ? "BEST OF THREE, ONE ON ONE" : m.form == FormStrip ? MatchPairs + " PAIRS AT THE STRIP" : "TEN PAIRS";
        }

        /// <summary>A road goes to the winner (false: a match for the money and his place alone, both clubs being down to their last road).</summary>
        public static bool AtStake(ClubMatch m) => m != null && !string.IsNullOrEmpty(m.holder);
        /// <summary>His club goes for the road (false: it defends it, or there is none at stake).</summary>
        public static bool Attacks(ClubMatch m) => AtStake(m) && m.holder != m.club;

        static void Announce(LifeState s, ClubMatch m)
        {
            var c = ById(m.club); var o = ById(m.other);
            string road = PhoneTalk.RoadName(TrackOf(m.road)), when = LifeRules.DateLabel(m.day) + ", " + LifeRules.SlotNames[c.raceSlot].ToLowerInvariant(), form = PhoneTalk.Sentence(FormWords(m));
            Duty.Notice(s, "CLUB MATCH: " + c.shortName + " VS " + o.shortName,
                (!AtStake(m) ? "We race the " + Said(o) + " club on " + road + ". Each of us is down to one road, so none is at stake: it is for the purse and your place."
                    : Attacks(m) ? "We go for " + road + ". The " + Said(o) + " club has it."
                            : "The " + Said(o) + " club wants " + road + " from us.") +
                " " + when + ". " + char.ToUpperInvariant(form[0]) + form.Substring(1) + (AtStake(m) ? ". The winner has the road." : "."));
            // (the calendar's own line of it says more than the subject)
            s.calendarLog[s.calendarLog.Count - 1] = LifeRules.LogDate(s.day) + ": club match set for " + LifeRules.LogDate(m.day) + ", " + Said(c) + " against " + Said(o) + (AtStake(m) ? ", for " + road : "");
        }

        /// <summary>"MATCH VS EURO  ·  FOR BLOWING ROCK  ·  BEST OF THREE, ONE ON ONE"; before the draw the other club alone.</summary>
        public static string MatchWords(LifeState s, ClubDef c, int day, bool form = true)
        {
            var m = MatchOf(s, c, day);
            if (m == null) return "MATCH VS " + FixtureOpponent(c, day)?.shortName + "  ·  THE ROAD IS NAMED A WEEK AHEAD";
            return "MATCH VS " + ById(m.other).shortName + "  ·  " + (!AtStake(m) ? "NO ROAD AT STAKE" : (Attacks(m) ? "FOR " : "DEFEND ") + RoadShort(m.road)) + (form ? "  ·  " + FormWords(m) : "");
        }

        /// <summary>The road of a club's race in this career: the one at stake in a match week, else the club's own choice for the week.</summary>
        public static int RaceVenue(LifeState s, ClubDef c, int day)
        {
            var m = IsFixtureWeek(day) ? MatchOf(s, c, day) : null;
            return m != null && !string.IsNullOrEmpty(m.road) ? TrackOf(m.road) : RaceVenue(c, day);
        }

        // =================== who drives ===================

        /// <summary>How fast somebody is, as a quarter mile in seconds: the car's, over the hand.</summary>
        static float Pace(ClubDef c, string alias) { var spec = MemberCar(c, alias); return (spec != null ? DragLadder.Quarter(spec.hp, spec.kg, spec.drv) : 20f) / Skill(c, alias); }
        static float Dial(ClubDef c, string alias) { var spec = MemberCar(c, alias); return spec != null ? DragLadder.Quarter(spec.hp, spec.kg, spec.drv) : 20f; }

        /// <summary>Four of a club for a car of this quarter mile (the self test).</summary>
        public static List<string> FourFor(ClubDef c, float dial) => Nearest(c, new List<string>(Roster(c)), dial, 4);

        /// <summary>The members whose cars run nearest to his, slowest first; no car twice while the club has others (six cars for Euro's ten).</summary>
        static List<string> Nearest(ClubDef c, List<string> from, float dial, int n)
        {
            var list = new List<string>(from);
            var at = new Dictionary<string, float>();
            foreach (var a in list) at[a] = Mathf.Abs(Dial(c, a) - dial);
            list.Sort((a, b) => at[a] != at[b] ? at[a].CompareTo(at[b]) : from.IndexOf(a) - from.IndexOf(b));
            var cars = new HashSet<CarSpec>(); var twice = new List<string>();
            list.RemoveAll(a => { if (cars.Add(MemberCar(c, a))) return false; twice.Add(a); return true; }); list.AddRange(twice);
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
            list.Sort((a, b) => { int d = Pace(c, b).CompareTo(Pace(c, a)); return d != 0 ? d : from.IndexOf(a) - from.IndexOf(b); });
            return list;
        }

        /// <summary>
        /// Who drives for both clubs, by the car he is in now: the members whose cars run nearest to it, so that a slow car is not last place before the
        /// start. Three races: the three others from the easiest to the hardest, and he has the one he picked. Set for good when he takes the start.
        /// </summary>
        public static List<ClubMatchRow> Lineup(LifeState s, ClubMatch m)
        {
            if (m.taken || m.done) return m.rows;
            var c = ById(m.club); var o = ById(m.other);
            var car = s.ActiveCar; float dial = car != null ? DragMeet.Promise(car, CarCatalog.Get(car)) : 15f;
            var mates = new List<string>(); foreach (var e in Board(s, c)) if (!e.IsPlayer) mates.Add(e.alias);
            var theirs = new List<string>(Roster(o)); var rows = new List<ClubMatchRow>();
            if (m.form == FormTeam)
            {
                int n = SideOf(m);
                foreach (var a in Nearest(c, mates, dial, n - 1)) rows.Add(new ClubMatchRow { a = a, ours = true });
                rows.Add(new ClubMatchRow { a = Blacklist.PlayerKey, ours = true });
                foreach (var a in Nearest(o, theirs, dial, n)) rows.Add(new ClubMatchRow { a = a });
                return rows;
            }
            var b = Nearest(o, theirs, dial, MatchDuels); var us = Nearest(c, mates, dial, MatchDuels - 1);
            int his = Mathf.Clamp(m.pick, 0, b.Count - 1);
            for (int i = 0, k = 0; i < b.Count; i++) rows.Add(new ClubMatchRow { a = i == his || k >= us.Count ? Blacklist.PlayerKey : us[k++], b = b[i], ours = true });
            return rows;
        }

        /// <summary>Whom he meets: in his race of the three, or the fastest of the four.</summary>
        static Opponent MatchOpponent(LifeState s, ClubMatch m)
        {
            var o = ById(m.other); var rows = Lineup(s, m); var r = m.form == FormTeam ? rows.FindLast(x => !x.ours) : rows.Find(x => x.a == Blacklist.PlayerKey);
            string alias = r == null ? null : m.form == FormTeam ? r.a : r.b;
            return new Opponent { alias = alias, club = o, rank = alias == null ? 0 : RosterIndex(o, alias) + 1, spec = alias == null ? null : MemberCar(o, alias), skill = alias == null ? 0f : Skill(o, alias) };
        }

        /// <summary>He is on the line: the match is his, with these drivers.</summary>
        public static void TakeStart(LifeState s, ClubMatch m) { if (m == null || m.taken || m.done) return; m.rows = Lineup(s, m); m.taken = true; }

        /// <summary>One letter for a club's mark on the map, the grid and the pages (two where one is taken).</summary>
        public static string Letter(ClubDef c) => c == null ? "" : c.elite ? "EL" : c.shortName.Substring(0, 1);

        /// <summary>Four against four on the grid: the two clubs in turn, the fastest in front, he in his place at the back.</summary>
        public static void FillMatch(ClubMatch m)
        {
            if (m == null || m.form != FormTeam) return;
            var ours = new List<int>(); var theirs = new List<int>();
            for (int i = m.rows.Count - 1; i >= 0; i--) if (m.rows[i].a != Blacklist.PlayerKey) (m.rows[i].ours ? ours : theirs).Add(i);
            var c = ById(m.club); var o = ById(m.other); var ids = new List<string>(); var skills = new List<string>(); var sides = new List<string>(); var names = new List<string>();
            for (int k = 0; k < theirs.Count || k < ours.Count; k++)
                foreach (bool us in new[] { false, true })
                {
                    var from = us ? ours : theirs; if (k >= from.Count) continue;
                    // (the row's number without his own: the places come back in that order)
                    int row = from[k]; string alias = m.rows[row].a; var spec = MemberCar(us ? c : o, alias); if (spec == null) continue;
                    ids.Add(spec.id); names.Add(alias); sides.Add((us ? "A" : "B") + row);
                    skills.Add(Skill(us ? c : o, alias).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                }
            RaceHandoff.OpponentSpecIds = string.Join(";", ids); RaceHandoff.OpponentSkills = string.Join(";", skills);
            RaceHandoff.ClubSides = string.Join(";", sides); RaceHandoff.ClubNames = string.Join(";", names);
            EngineVoiceLibrary.PrefetchHandoff();
        }

        /// <summary>The match on the sheet at the finish of his race, before it is booked at home: the score, the road, his part. "" when the race is none.
        /// The same numbers as at home (<see cref="Outcome"/>).</summary>
        public static string FinishSheet(LifeState s, int place, List<int> places, int purse)
        {
            var c = RaceHandoff.ClubRace ? ById(RaceHandoff.ClubRaceClub) : null;
            var m = c != null && IsFixtureWeek(RaceHandoff.ClubRaceDay) ? MatchOf(s, c, RaceHandoff.ClubRaceDay) : null; if (m == null) return "";
            var rows = Outcome(s, m, place, places); var at = Score(m, rows); var his = rows.Find(r => r.a == Blacklist.PlayerKey);
            var shown = new ClubMatch { club = m.club, other = m.other, road = m.road, holder = m.holder, form = m.form, us = at.us, them = at.them };
            bool paid = m.form == FormTeam ? at.us > at.them : place == 1;
            if (m.form == FormDuels)
            {
                // (he drove one race of three: the score is no riddle when the sheet says who drove the others)
                int k = rows.IndexOf(his); var rest = new List<string>(); for (int i = 0; i < rows.Count; i++) if (i != k) rest.Add(rows[i].a + (rows[i].points > 0 ? " WON RACE " : " LOST RACE ") + (i + 1));
                return ResultLine(shown).Replace(". ", "\n") + "\nYOU " + (place == 1 ? "WON" : "LOST") + " RACE " + (k + 1) + (paid ? ", " + MenuKit.Money(purse) : "") + "\n" + string.Join(", ", rest) + "\n";
            }
            return ResultLine(shown).Replace(". ", "\n") + "\nYOU: " + (m.form == FormTeam ? his.points + (his.points == 1 ? " POINT" : " POINTS") : place == 1 ? "RACE WON" : "RACE LOST") + (paid ? ", " + MenuKit.Money(purse) : "") + "\n";
        }

        // =================== the result ===================

        /// <summary>
        /// What the match comes to with his race run like this: his place in it (0 = he did not run or did not finish), and for four against four the
        /// places of the other cars in the order of the rows (0 = out). The same numbers whenever it is asked, so the sheet at the finish, the page at home
        /// and the news say one thing. The races he is not in go by the clubs' odds.
        /// </summary>
        public static List<ClubMatchRow> Outcome(LifeState s, ClubMatch m, int place, List<int> places)
        {
            var c = ById(m.club); var o = ById(m.other); var rows = new List<ClubMatchRow>();
            foreach (var r in Lineup(s, m)) rows.Add(new ClubMatchRow { a = r.a, b = r.b, ours = r.ours });
            if (m.form == FormTeam)
            {
                if (places == null)
                {
                    // (nobody saw it: by what the drivers and their cars can do, and the day they had)
                    var pace = new List<(int row, float t)>();
                    for (int i = 0; i < rows.Count; i++)
                    {
                        var r = rows[i]; if (r.a == Blacklist.PlayerKey) continue; var of = r.ours ? c : o;
                        pace.Add((i, Pace(of, r.a) * (1f + 0.05f * (float)Draw(m, "day:" + r.a))));
                    }
                    pace.Sort((x, y) => x.t.CompareTo(y.t));
                    for (int i = 0; i < pace.Count; i++) rows[pace[i].row].place = i + 1;
                }
                else
                {
                    int k = 0; foreach (var r in rows) r.place = r.a == Blacklist.PlayerKey ? place : k < places.Count ? places[k++] : 0;
                }
                foreach (var r in rows) r.points = r.place >= 1 && r.place <= MatchPoints.Length ? MatchPoints[r.place - 1] : 0;
                return rows;
            }
            foreach (var r in rows)
            {
                bool won = r.a == Blacklist.PlayerKey ? place == 1 : Draw(m, "race:" + r.a + ":" + r.b) < Blacklist.LegOdds(Skill(c, r.a), Skill(o, r.b));
                r.points = won ? 1 : -1; if (m.form == FormDuels && r.a == Blacklist.PlayerKey) r.place = place;
            }
            return rows;
        }
        static double Draw(ClubMatch m, string what) => new System.Random(Hash(m.day + ":" + m.club + ":" + m.other + ":" + what)).NextDouble();

        /// <summary>The score of the rows: ours, theirs.</summary>
        public static (int us, int them) Score(ClubMatch m, List<ClubMatchRow> rows)
        {
            int us = 0, them = 0;
            foreach (var r in rows) if (m.form == FormTeam) { if (r.ours) us += r.points; else them += r.points; } else if (r.points > 0) us++; else if (r.points < 0) them++;
            return (us, them);
        }

        /// <summary>
        /// The match is over: scored, kept, told, and the road goes to the winner (a dead heat leaves it where it was). His own race and the match both won
        /// is a place up in the club, both lost a place down. Runs once for a match.
        /// </summary>
        static void Settle(LifeState s, ClubMatch m, int place, List<int> places, List<ClubMatchRow> rows = null)
        {
            if (m.done) return;
            var c = ById(m.club); var o = ById(m.other);
            if (c == null || o == null) { m.done = true; return; }
            bool mine = IsMember(s, c);
            // a match between two other clubs, one of them his by now: called off, nobody asked him
            if (!mine && (IsMember(s, o) || c == o)) { m.done = m.seen = true; return; }
            if (mine) { m.rows = rows ?? Outcome(s, m, place, places); (m.us, m.them) = Score(m, m.rows); }
            else (m.us, m.them) = Without(m, c, o);
            m.done = true;
            var hold = AtStake(m) ? HoldOf(s, m.road) : null; string had = hold?.club; bool won = m.us > m.them;
            if (hold != null && m.us != m.them && hold.club != (won ? m.club : m.other)) { hold.club = won ? m.club : m.other; hold.since = m.day; hold.run = 0; m.moved = true; }
            string score = c.shortName + " " + m.us + " - " + m.them + " " + o.shortName, road = hold != null ? RoadShort(m.road) : null;
            string end = hold == null ? "" : m.moved ? ". " + road + " GOES TO THE " + ById(hold.club).shortName + " CLUB" : ". " + road + " STAYS WITH THE " + ById(had).shortName + " CLUB";
            Post(s, m.day, score + end);
            if (!mine) return;

            var his = m.rows.Find(r => r.a == Blacklist.PlayerKey);
            bool good = m.taken && his != null && (m.form == FormTeam ? his.place > 0 && his.place <= m.rows.Count / 2 : his.points > 0);
            var b = Board(s, c); int me = PlayerRank(s, c); m.from = m.to = me;
            if (me > 0)
            {
                if (good) b[me - 1].wins++; else b[me - 1].losses++;
                m.to = good && won ? Mathf.Max(1, me - PlacesPerMatch) : !good && m.us < m.them ? Mathf.Min(b.Count, me + PlacesPerMatch) : me;
                var you = b[me - 1]; b.RemoveAt(me - 1); b.Insert(m.to - 1, you);
            }
            // told by mail: what he did not see himself, and a road lost
            string told = Said(c) + " " + m.us + " - " + m.them + " " + Said(o);
            s.calendarLog.Add(LifeRules.LogDate(m.day) + ": club match " + told + (hold == null ? "" : ". " + PhoneTalk.RoadName(TrackOf(m.road)) + (m.moved ? " goes to the " : " stays with the ") + Said(ById(hold.club)) + " club"));
            bool lost = m.moved && had == c.id;
            if (!m.taken || lost)
            {
                Duty.Notice(s, lost ? "CLUB: WE LOST " + road : "CLUB MATCH: " + score,
                    (m.taken ? "" : "You were not there. ") + told + ". " +
                    (hold == null ? "" : lost ? "The " + Said(o) + " club has " + PhoneTalk.RoadName(TrackOf(m.road)) + " now, and our cut of its purses with it."
                        : PhoneTalk.RoadName(TrackOf(m.road)) + (ById(hold.club) == c ? " is ours." : " is theirs.")));
                s.calendarLog.RemoveAt(s.calendarLog.Count - 1);   // (the match's own line above says it already, with its names in capitals)
            }
            m.seen = !m.taken;   // the page opens by itself only for a match he drove in
        }

        /// <summary>He left in the middle of his race, or the car could not go on: that race is lost, the club runs the others, and the match is over the
        /// same day (it stood open until the next one, and the house said nothing).</summary>
        public static void GaveUp(LifeState s, ClubDef c, int day)
        {
            var m = c != null && IsMember(s, c) && IsFixtureWeek(day) ? MatchOf(s, c, day) : null; if (m == null || m.done) return;
            var rec = Duty.RecordFor(s, day, c.raceSlot, Duty.KindRace, c.id); if (rec != null) rec.result = "LOST";
            TakeStart(s, m); Settle(s, m, 0, null);
        }

        /// <summary>A match he has nothing to do with: both clubs send their best.</summary>
        static (int us, int them) Without(ClubMatch m, ClubDef c, ClubDef o)
        {
            var a = Roster(c); var b = Roster(o); int us = 0, them = 0;
            if (m.form != FormTeam)
            {
                for (int i = 0; i < MatchDuels; i++) if (Draw(m, "race:" + a[i] + ":" + b[i]) < Blacklist.LegOdds(Skill(c, a[i]), Skill(o, b[i]))) us++; else them++;
                return (us, them);
            }
            var all = new List<(bool ours, float t)>(); int n = SideOf(m);
            for (int i = 0; i < n; i++) { all.Add((true, Skill(c, a[i]) + 0.08f * (float)Draw(m, "day:" + a[i]))); all.Add((false, Skill(o, b[i]) + 0.08f * (float)Draw(m, "day:" + b[i]))); }
            all.Sort((x, y) => y.t.CompareTo(x.t));
            for (int i = 0; i < all.Count && i < MatchPoints.Length; i++) if (all[i].ours) us += MatchPoints[i]; else them += MatchPoints[i];
            return (us, them);
        }

        /// <summary>The line for the finish of his race and the notice at home: "AMERICAN 2 - 1 EURO. BLOWING ROCK IS OURS".</summary>
        public static string ResultLine(ClubMatch m)
        {
            var c = ById(m.club); string score = c.shortName + " " + m.us + " - " + m.them + " " + ById(m.other).shortName;
            if (!AtStake(m)) return score;
            bool ours = m.us != m.them ? m.us > m.them : m.holder == m.club;
            return score + ". " + RoadShort(m.road) + (ours ? Attacks(m) ? " IS OURS" : " STAYS OURS" : Attacks(m) ? " STAYS THEIRS" : " IS LOST");
        }

        /// <summary>Every match of a day that is over and has no result is run without him: at the day's close, and at home after a jump over days (the debug
        /// tools set the date without closing the days between).</summary>
        static void SettleOver(LifeState s) { foreach (var m in s.clubMatches.FindAll(x => !x.done && x.day < s.day)) Settle(s, m, 0, null); }

        /// <summary>What a day's close owes the matches, and on a Sunday the club's roads pay.</summary>
        static void TickRoads(LifeState s)
        {
            EnsureRoads(s);
            if (LifeRules.WeekCol(s.day) == 0) PayCut(s);
            DrawMatches(s);
        }

        // =================== what a road brings ===================

        /// <summary>The purses run on a road in the week that ends on the day before this Sunday: the scene's own races, and his.</summary>
        public static int PursesOn(ClubRoad h, int sunday) =>
            (PursesLeast + new System.Random(Hash("purses:" + h.road + ":" + WeekIndex(sunday))).Next(PursesMost - PursesLeast + 1)) / 100 * 100 + h.run;
        /// <summary>What a member gets of the club's cut, by his place on the board: the first the most, the last the least, all ten together the whole.</summary>
        public static float ShareAt(int rank) => rank < 1 || rank > BoardSize ? 0f : (BoardSize + 1 - rank) / (BoardSize * (BoardSize + 1) * 0.5f);
        public static int CutOf(ClubRoad h, int sunday, int rank) => Mathf.RoundToInt(PursesOn(h, sunday) * RoadCut * ShareAt(rank));

        static void PayCut(LifeState s)
        {
            int all = 0; var said = new List<string>();
            foreach (var c in Mine(s))
            {
                int rank = PlayerRank(s, c), sum = 0; var roads = RoadsOf(s, c);
                foreach (var h in roads) sum += CutOf(h, s.day, rank);
                if (sum <= 0) continue;
                all += sum; said.Add(MenuKit.Money(sum) + " from the " + Said(c) + " club's " + roads.Count + (roads.Count == 1 ? " road" : " roads"));
            }
            foreach (var h in s.clubRoads) h.run = 0;
            s.clubCut = all;
            if (all <= 0) return;
            s.money += all;
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": your cut of last week's purses, " + string.Join(", ", said));
        }

        /// <summary>A purse was run for on this course: the holder's cut is taken from it on Sunday.</summary>
        public static void PurseRun(LifeState s, int track, int purse) { var h = HoldOf(s, RoadOf(TrackCatalog.At(track))); if (h != null && purse > 0) h.run += purse; }

        /// <summary>The entry to an event for him: its races on roads of his clubs are free. <paramref name="home"/> = how many of them are.</summary>
        public static int EntryFor(LifeState s, int fee, List<int> tracks, out int home)
        {
            home = 0; if (tracks == null || tracks.Count == 0) return fee;
            foreach (int t in tracks) { var c = HolderOf(s, t); if (c != null && IsMember(s, c)) home++; }
            return home == 0 ? fee : Mathf.RoundToInt(fee * (tracks.Count - home) / (float)tracks.Count / 5f) * 5;
        }

        // =================== a match from before ===================

        /// <summary>
        /// A save from before the results were kept has at most a line in the news ("AMERICAN 7 - 3 EURO (YOU WON YOUR PAIR)"). Its ten pairs were drawn
        /// from the day's own number, so they can be drawn again; kept only when the score comes out as the news has it.
        /// </summary>
        static void RebuildOldMatch(LifeState s)
        {
            if (s.dutyLog == null || s.clubNews == null) return;
            foreach (var rec in s.dutyLog)
            {
                var c = rec == null || rec.kind != Duty.KindRace ? null : ById(rec.club);
                if (c == null || rec.day >= s.day || !IsMember(s, c) || !IsFixtureWeek(rec.day) || rec.result != "WON" && rec.result != "LOST") continue;
                var o = FixtureOpponent(c, rec.day); var b = Board(s, c); var theirs = Roster(o);
                var m = new ClubMatch { club = c.id, other = o.id, day = rec.day, form = FormPairs, taken = true, done = true, seen = true, from = PlayerRank(s, c), to = PlayerRank(s, c) };
                var rng = new System.Random(rec.day * 7919 + IndexOf(c) * 131 + IndexOf(o) * 17 + 3);
                for (int r = 0; r < b.Count && r < theirs.Length; r++)
                {
                    bool win = b[r].IsPlayer ? rec.result == "WON" : rng.NextDouble() < Blacklist.LegOdds(Skill(c, b[r].alias), Skill(o, theirs[r]));
                    m.rows.Add(new ClubMatchRow { a = b[r].alias, b = theirs[r], ours = true, points = win ? 1 : -1 });
                }
                (m.us, m.them) = Score(m, m.rows);
                m.money = rec.result == "WON" ? FixturePurse : 0;
                string said = c.shortName + " " + m.us + " - " + m.them + " " + o.shortName;
                if (s.clubNews.Exists(l => l != null && l.StartsWith(LifeRules.LogDate(rec.day) + ": " + said))) s.clubMatches.Add(m);
            }
        }
    }
}
