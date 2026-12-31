using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// A CLUB'S DRAG NIGHT (dragnight-1230; the owner, 2026-12-30: "Car meets can be at a "drag night" where you race against your crew or crew vs crew").
    /// The race day of a club that has <see cref="ClubDef.strip"/> is at the strip in every week without a match for a road (Clubs.Roads.cs), whenever the
    /// strip runs that day; on a wet one the club is on its road as before. No road is at stake: it is an evening for money and a place in the club, in turn
    ///   crew night  - the crew is in the pits. He picks whom he runs, three runs at most. Beat the one above him and he has the place, as on the road.
    ///   club night  - five pairs against another club, one of them his, set by what the cars can run. Three pairs won take the night.
    /// What he has run is written down after every run (<see cref="ClubNight"/>), so a career closed between two runs goes on at the next one.
    /// </summary>
    public static partial class Clubs
    {
        public const int NightRuns = 3, MatchPairs = 5;

        /// <summary>The race day of the week this day is in.</summary>
        static int RaceDayOf(ClubDef c, int day) { int d = day + c.raceCol - LifeRules.WeekCol(day); return d < 1 ? d + 7 : d; }
        /// <summary>That week's race day is at the strip.</summary>
        public static bool AtStrip(ClubDef c, int day)
        {
            if (c == null || !c.strip || day < 1 || StripRoad < 0 || IsFixtureWeek(day)) return false; int d = RaceDayOf(c, day);
            return DragWeather.At(d, TimeOfDay.ForSlot(c.raceSlot, d)) == DragWeather.Shut.No;
        }
        /// <summary>That week's night is against another club.</summary>
        public static bool NightMatch(ClubDef c, int day) => WeekIndex(day) % (2 * FixtureEveryWeeks) == FixtureEveryWeeks && AtStrip(c, day);
        static int StripRoad => DragVisit.InMenu ? TrackCatalog.StripIndex : -1;

        // ---------------- the night ----------------
        /// <summary>His night with this club on this day, once he has been signed in at the strip; null before.</summary>
        public static ClubNight NightOf(LifeState s, ClubDef c, int day) => s != null && c != null && s.clubNight != null && s.clubNight.day == day && s.clubNight.club == c.id ? s.clubNight : null;
        /// <summary>There is a run left for him.</summary>
        public static bool NightLive(ClubNight n) => n != null && !n.over && n.who.Count < (n.match ? 1 : NightRuns) && !string.IsNullOrEmpty(n.pick);

        /// <summary>He is there: attended, in this car, and the one he meets first is written down. A night begun before goes on.</summary>
        public static ClubNight BeginNight(LifeState s, ClubDef c)
        {
            if (s == null || c == null || !IsMember(s, c)) return null; var had = NightOf(s, c, s.day); if (had != null) return had;
            var rec = BeginRace(s, c); if (rec == null || rec.IsMiss) return null; var opp = RaceOpponent(s, c, s.day);
            return s.clubNight = new ClubNight { club = c.id, day = s.day, match = NightMatch(c, s.day), pick = opp.alias ?? "" };
        }
        /// <summary>Whom he may still run tonight, for the club's board: every member once, the match only the one he was given.</summary>
        public static bool CanPick(LifeState s, ClubDef c, ClubNight n, string alias) => NightLive(n) && !n.match && !string.IsNullOrEmpty(alias) && alias != Blacklist.PlayerKey && !n.who.Contains(alias) && RankOf(s, c, alias) > 0;

        /// <summary>The one whose place he takes by beating him; for the first of the board the second, who takes his.</summary>
        public static string Target(LifeState s, ClubDef c) { var b = Board(s, c); int me = PlayerRank(s, c); return me > 1 ? b[me - 2].alias : me == 1 && b.Count > 1 ? b[1].alias : null; }

        /// <summary>One of his runs is over: the board, the purse and the book, and whom he meets next. Returns the line for it.</summary>
        public static string NightRun(LifeState s, ClubDef c, ClubNight n, bool won, float et, float his)
        {
            if (!NightLive(n)) return null; string alias = n.pick; bool placed = n.match || alias == Target(s, c); var rec = Duty.RecordFor(s, n.day, c.raceSlot, Duty.KindRace, c.id); bool had = rec != null && rec.result == "WON";
            string line = RecordRaceResult(s, c, n.day, alias, won); if (had) rec.result = "WON"; n.who.Add(alias); n.won.Add(won); n.et.Add(et > 0f ? et : 0f); n.his.Add(his > 0f ? his : 0f); n.on = false;
            if (placed && !n.paid) { LifeRules.CountRace(s, won); if (won) { int purse = PurseFor(c, n.day); n.paid = true; s.money += purse; n.money += purse; line += " - " + MenuKit.Money(purse); } }
            n.pick = ""; if (n.match) SettleNight(s, c, n.day);
            if (!n.match && n.who.Count < NightRuns)
            {
                string t = Target(s, c); if (t != null && !n.who.Contains(t)) n.pick = t;
                else { var b = Board(s, c); int me = PlayerRank(s, c); for (int k = 1; k < b.Count && n.pick.Length == 0; k++) foreach (int i in new[] { me - 1 - k, me - 1 + k }) if (i >= 0 && i < b.Count && !b[i].IsPlayer && !n.who.Contains(b[i].alias)) { n.pick = b[i].alias; break; } }
            }
            return line;
        }

        /// <summary>He is home: what the night came to, in words. A pair of the match he did not run is lost for the club. Null: he was at none.</summary>
        public static string NightHome(LifeState s, bool washedOut)
        {
            var c = ById(RaceHandoff.DragClub); var n = NightOf(s, c, s != null ? s.day : 0); if (n == null) return null; string last = null; if (washedOut && !n.on) { n.over = true; return c.shortName + " CLUB AT THE STRIP: CLOSED BY THE WEATHER"; }
            if (n.on || n.match && NightLive(n)) last = NightRun(s, c, n, false, 0f, 0f); n.over = true; int w = n.won.FindAll(x => x).Count;
            return n.match ? last ?? c.shortName + " CLUB MATCH: " + (w > 0 ? "BEAT " : "LOST TO ") + n.who[0] + (n.money > 0 ? " - " + MenuKit.Money(n.money) : "")
                : c.shortName + " CLUB AT THE STRIP: " + (n.who.Count == 0 ? "NO RUNS" : w + " OF " + n.who.Count + " WON, #" + PlayerRank(s, c) + " ON THE BOARD") + (n.money > 0 ? " - " + MenuKit.Money(n.money) : "");
        }
        /// <summary>The game was closed at the strip. In the middle of a run: it is lost. Between two: the night goes on.</summary>
        public static string SweepNight(LifeState s) { var n = s?.clubNight; if (n == null || !n.on || n.over) return null; var c = ById(n.club); return c == null ? null : NightRun(s, c, n, false, 0f, 0f); }

        // ---------------- the match ----------------
        /// <summary>One of the crew as a driver at the tree.</summary>
        static DragLadder.Racer Crew(ClubDef c, string alias)
        {
            var spec = MemberCar(c, alias); return new DragLadder.Racer { name = alias, spec = spec, skill = DragLadder.SkillOf(Skill(c, alias)), dial = spec != null ? DragLadder.Quarter(spec.hp, spec.kg, spec.drv) : 30f };
        }
        /// <summary>Whom he runs, as a driver at the tree.</summary>
        public static DragLadder.Racer NightRacer(LifeState s, ClubDef c, ClubNight n) => string.IsNullOrEmpty(n.pick) ? null : Crew(n.match ? FixtureOpponent(c, n.day) : c, n.pick);
        /// <summary>A member of his own crew, for the club's board.</summary>
        public static DragLadder.Racer CrewRacer(ClubDef c, string alias) => Crew(c, alias);

        /// <summary>The five pairs of a match week, his the last: a = our car, b = theirs. The cars that run alike meet: his own first choice, then the
        /// crew's by their places on the board. The other four are run by the same tree and rule as his (<see cref="DragLadder"/>).</summary>
        public static List<DragLadder.Pair> StripMatch(LifeState s, ClubDef c, int day)
        {
            var other = FixtureOpponent(c, day); var list = new List<DragLadder.Pair>(); if (other == null) return list; var theirs = new List<DragLadder.Racer>(); foreach (var a in Roster(other)) theirs.Add(Crew(other, a));
            var car = s.ActiveCar; var spec = CarCatalog.Get(car); var me = new DragLadder.Racer { name = "YOU", you = true, spec = spec, dial = DragMeet.Promise(car, spec) }; var n = NightOf(s, c, day);
            DragLadder.Racer Take(float dial, string named)
            {
                int k = named != null ? theirs.FindIndex(r => r.name == named) : -1; if (k < 0) { k = 0; for (int i = 1; i < theirs.Count; i++) if (Mathf.Abs(theirs[i].dial - dial) < Mathf.Abs(theirs[k].dial - dial)) k = i; }
                var r0 = theirs[k]; theirs.RemoveAt(k); return r0;
            }
            string mine = n == null || !n.match ? null : n.who.Count > 0 ? n.who[0] : n.pick; var his = new DragLadder.Pair { a = me, b = Take(me.dial, mine) };
            if (n != null && n.match && n.won.Count > 0) { his.won = n.won[0] ? 0 : 1; his.etA = n.et[0]; his.etB = n.his[0]; }
            foreach (var e in Board(s, c))
            {
                if (e.IsPlayer || list.Count == MatchPairs - 1) continue; var a = Crew(c, e.alias); var p = new DragLadder.Pair { a = a, b = Take(a.dial, null) };
                DragLadder.Race(p, new System.Random(day * 7919 + IndexOf(c) * 131 + IndexOf(other) * 17 + 3 + 31 * list.Count)); list.Add(p);
            }
            list.Add(his); return list;
        }
        /// <summary>The night against another club is over: scored, kept for the page at home, told. Once; without him his pair is lost.</summary>
        static void SettleNight(LifeState s, ClubDef c, int day)
        {
            var other = FixtureOpponent(c, day); if (other == null || s.clubMatches.Exists(m => m.form == FormStrip && m.club == c.id && m.day == day)) return;
            var n = NightOf(s, c, day); var rows = new List<ClubMatchRow>();
            foreach (var p in StripMatch(s, c, day)) rows.Add(new ClubMatchRow { a = p.a.you ? Blacklist.PlayerKey : p.a.name, b = p.b.name, ours = true, points = p.won == 0 ? 1 : -1, ta = p.etA, tb = p.etB });
            var night = new ClubMatch { club = c.id, other = other.id, day = day, form = FormStrip, taken = n != null && n.won.Count > 0, money = n != null ? n.money : 0 };
            s.clubMatches.Add(night); Settle(s, night, 0, null, rows);
        }
        /// <summary>The match as it stands: pairs won by us and by them.</summary>
        public static (int us, int them) MatchStands(List<DragLadder.Pair> pairs) { int us = 0, them = 0; foreach (var p in pairs) if (p.won == 0) us++; else if (p.won == 1) them++; return (us, them); }
    }
}
