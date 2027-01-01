using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>What was paid or lost and what for, written down by the rule that moves the money. Nobody listens except the sheet after a race.</summary>
    public static class RaceLedger
    {
        /// <summary>Set while a race is asked on a copy (<see cref="RaceSheet.Of"/>); null = the rules write nothing.</summary>
        public static List<(string what, int money)> Lines;
        public static void Add(string what, int money) => Lines?.Add((what, money));
        public static string Place(int n) => n + (n % 100 / 10 == 1 ? "TH" : n % 10 == 1 ? "ST" : n % 10 == 2 ? "ND" : n % 10 == 3 ? "RD" : "TH");
    }

    /// <summary>
    /// WHAT A RACE CAME TO (owner, 2026-12-31, slide 6: "race results should display on an overlay. Should display current standings if it is relevant like a
    /// multi-race event or crew rankings/score, blacklist, etc. Should then display payout (player can lose money, car, etc or gain)").
    ///
    /// The race is banked when the player is home (LifeRules.ApplyRaceResult). This asks the same lines of code on a COPY of the career while he still sits in
    /// the car, and reads off the copy what will have moved: the money line by line, the rep, and the one standing the race counted for - a cup's races, the
    /// club's match and its road, the club's board, the Blacklist's best of three, the track's times. Nothing of it is kept.
    /// </summary>
    public sealed class RaceSheet
    {
        public sealed class Stand { public string place = "", name = "", value = ""; public bool you; public int sign; }
        public sealed class Pay { public string what, value; public int sign; }

        /// <summary>The standing: its head, its rows, and the words under it. No rows = there is none.</summary>
        public string title = "", note = "";
        public readonly List<Stand> rows = new List<Stand>();
        public readonly List<Pay> pay = new List<Pay>();
        public int before, after;
        /// <summary>Two clubs in ONE race: the club and the points of every driver by name (the player is "YOU"), and the score. Empty in any other race.</summary>
        public readonly Dictionary<string, (string club, bool ours, int points)> team = new Dictionary<string, (string club, bool ours, int points)>();
        public string ourName = "", theirName = "";
        public int us, them;

        public static RaceSheet Of(LifeState real)
        {
            var sheet = new RaceSheet();
            if (real == null) return sheet;
            var dice = UnityEngine.Random.state;
            var last = TrackRecords.Last;
            string notice = Duty.lastNotice, page = LifeRules.lastPage, news = ShopTalk.lastNews;
            var lines = new List<(string what, int money)>();
            try
            {
                var s = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(real));
                RaceLedger.Lines = lines;
                var b = LifeRules.BankRaceOnly(s, out _);
                sheet.before = real.money;
                sheet.after = s.money;
                sheet.PayOf(real, s, lines);
                sheet.StandOf(real, s, b);
            }
            catch (Exception e) { Debug.LogWarning("[RaceSheet] " + e); }   // (a sheet that cannot be worked out never keeps him from going home)
            finally
            {
                RaceLedger.Lines = null;
                UnityEngine.Random.state = dice;
                TrackRecords.Last = last;
                Duty.lastNotice = notice; LifeRules.lastPage = page; ShopTalk.lastNews = news;
            }
            return sheet;
        }

        static string Signed(int n) => (n > 0 ? "+" : n < 0 ? "-" : "") + MenuKit.Money(Mathf.Abs(n));

        void PayOf(LifeState was, LifeState s, List<(string what, int money)> lines)
        {
            int told = 0;
            foreach (var (what, money) in lines) { told += money; pay.Add(new Pay { what = what, value = money == 0 ? "$0" : Signed(money), sign = Math.Sign(money) }); }
            int other = s.money - was.money - told;
            if (other != 0) pay.Add(new Pay { what = "OTHER", value = Signed(other), sign = Math.Sign(other) });
            if (pay.Count == 0) pay.Add(new Pay { what = RaceHandoff.IsPractice ? "PRACTICE: NO PURSE" : RaceHandoff.RecordRun ? "SOLO RUN: NO PURSE" : "NO PRIZE", value = "$0" });
            void Rep(string name, float from, float to)
            {
                int d = LifeRules.RepShown(to) - LifeRules.RepShown(from);
                if (d != 0) pay.Add(new Pay { what = name, value = (d > 0 ? "+" : "-") + Mathf.Abs(d) + "  (NOW " + LifeRules.RepShown(to) + ")", sign = Math.Sign(d) });
            }
            Rep("STREET REP", was.streetRep, s.streetRep);
            Rep("RACING REP", was.racingRep, s.racingRep);
            if (RaceHandoff.FuelSpent > 0) pay.Add(new Pay { what = "FUEL, PAID AT THE PUMP", value = MenuKit.Money(RaceHandoff.FuelSpent) });
            float hurt = RaceHandoff.DamageScore;
            if (hurt > 0.5f && !DebugCarOps.DamageOff(was))
                pay.Add(new Pay { what = "YOUR CAR", value = hurt >= LifeRules.ImpactFaultThreshold * 2.5f ? "BADLY DAMAGED" : hurt >= LifeRules.ImpactFaultThreshold ? "DAMAGED" : "SCRATCHED", sign = hurt >= LifeRules.ImpactFaultThreshold ? -1 : 0 });
        }

        void StandOf(LifeState was, LifeState s, LifeRules.RaceBank b)
        {
            if (b.eventRace) { OfEvent(s); return; }
            if (b.clubMatch != null) { OfMatch(s, b.clubMatch); return; }
            if (b.clubLine != null) { OfClub(was, s, Clubs.ById(RaceHandoff.ClubRaceClub)); return; }
            if (!string.IsNullOrEmpty(RaceHandoff.RivalAlias)) { OfList(was, s); return; }
            if (b.soloRun) OfTrack(s);
        }

        /// <summary>A cup is its races: what each brought, which are still to come, and what winning them all is worth.</summary>
        void OfEvent(LifeState s)
        {
            var e = Events.ByKey(s, RaceHandoff.EventKey);
            var ev = e != null ? Events.ById(e.id) : null;
            if (ev == null || ev.races.Length < 2) return;
            title = ev.name.ToUpperInvariant();
            bool all = true, open = false;
            for (int i = 0; i < ev.races.Length; i++)
            {
                int p = i < e.place.Count ? e.place[i] : 0, got = i < e.prize.Count ? e.prize[i] : 0, t = Events.VenueOf(ev, i);
                all &= p == 1 || p == Events.Pending; open |= p == Events.Pending;
                rows.Add(new Stand
                {
                    place = "R" + (i + 1), name = t >= 0 ? TrackCatalog.At(t).name.Replace(" \u2014 ", ", ") : "", you = i == RaceHandoff.EventRace, sign = p == 1 ? 1 : p < 0 ? -1 : 0,
                    value = p == Events.Pending ? LifeRules.LogDate(Events.RaceDay(ev, e.edition, i)) : p < 0 ? "NOT RUN" : RaceLedger.Place(p) + (got > 0 ? "  " + MenuKit.Money(got) : ""),
                });
            }
            if (ev.bonus > 0) note = !open && all ? "EVERY RACE WON" : all ? "WIN THEM ALL: " + MenuKit.Money(ev.bonus) + " MORE" : "";
        }

        void OfMatch(LifeState s, ClubMatch m)
        {
            var c = Clubs.ById(m.club); var o = Clubs.ById(m.other);
            title = c.shortName + "  " + m.us + " - " + m.them + "  " + o.shortName;
            for (int i = 0; i < m.rows.Count; i++)
            {
                var r = m.rows[i];
                bool you = r.a == Blacklist.PlayerKey;
                string a = you ? "YOU" : r.a;
                if (m.form == Clubs.FormTeam) team[a] = ((r.ours ? c : o).shortName, r.ours, r.points);
                else rows.Add(new Stand { place = (i + 1).ToString(), name = a + (r.points > 0 ? " BEAT " : " LOST TO ") + r.b, value = r.points > 0 ? "WON" : "LOST", you = you, sign = r.points > 0 ? 1 : -1 });
            }
            if (m.form == Clubs.FormTeam) { title = "CLUB MATCH"; us = m.us; them = m.them; ourName = c.shortName; theirName = o.shortName; }
            if (Clubs.AtStake(m))
            {
                bool ours = m.us != m.them ? m.us > m.them : m.holder == m.club;
                note = "THE ROAD: " + Clubs.RoadShort(m.road) + (ours ? Clubs.Attacks(m) ? " IS OURS NOW" : " STAYS OURS" : Clubs.Attacks(m) ? " STAYS THEIRS" : " IS LOST");
            }
        }

        /// <summary>Some rows of a ranking round him: always his own, and who he passed or was passed by.</summary>
        void Around(List<RankEntry> board, int rankWas, int most, Func<RankEntry, string> name)
        {
            int me = board.FindIndex(r => r.IsPlayer);
            if (me < 0) return;
            int from = Mathf.Clamp(me - most / 2, 0, Mathf.Max(0, board.Count - most));
            for (int i = from; i < Mathf.Min(board.Count, from + most); i++)
            {
                bool you = i == me;
                rows.Add(new Stand
                {
                    place = "#" + (i + 1), name = you ? "YOU" : name(board[i]), you = you,
                    value = you && rankWas > 0 && rankWas != i + 1 ? (i + 1 < rankWas ? "UP FROM #" : "DOWN FROM #") + rankWas : board[i].wins + "W  " + board[i].losses + "L",
                    sign = you && rankWas > 0 ? Math.Sign(rankWas - (i + 1)) : 0,
                });
            }
        }

        void OfClub(LifeState was, LifeState s, ClubDef c)
        {
            if (c == null) return;
            title = "THE " + c.shortName + " CLUB";
            Around(Clubs.Board(s, c), Clubs.PlayerRank(was, c), 7, r => r.alias);
        }

        void OfList(LifeState was, LifeState s)
        {
            var old = was.blChallenge; var now = s.blChallenge;
            bool won = RaceHandoff.FinishPos == 1, over = now == null || !now.Live;
            int you = old.youLegs + (won ? 1 : 0), them = old.themLegs + (won ? 0 : 1);
            title = "BEST OF THREE:  YOU " + you + " - " + them + " " + RaceHandoff.RivalAlias;
            Around(Blacklist.Board(s), Blacklist.PlayerRank(was), 5, r => r.alias);
            int r0 = Blacklist.PlayerRank(was), r1 = Blacklist.PlayerRank(s);
            note = !over ? "RACE " + now.LegNumber + " IS NEXT.  " + (now.yourPick ? "YOU PICK THE ROAD" : RaceHandoff.RivalAlias + " PICKS THE ROAD")
                 : r1 < r0 ? "YOU TAKE #" + r1 : r1 > r0 ? "THEY TAKE #" + r0 + " OFF YOU" : you > them ? "YOU HOLD #" + r1 : "THE SPOT STAYS THEIRS";
        }

        void OfTrack(LifeState s)
        {
            var o = TrackRecords.Last;
            if (o == null || !o.clean || !TrackRecords.HasBoard(TrackRecords.TrackOf(o.key))) { note = o != null && o.why.Length > 0 ? "DOES NOT COUNT: " + o.why : ""; return; }
            int cls = TrackRecords.ClassIn(o.key);
            title = "THIS MONTH, " + TrackRecords.ClassNames[cls];
            var board = TrackRecords.Board(s, TrackRecords.TrackOf(o.key), cls);
            int me = board.FindIndex(r => r.player), from = Mathf.Clamp(me - 3, 0, Mathf.Max(0, board.Count - 7));
            for (int i = from; i < Mathf.Min(board.Count, from + 7); i++)
                rows.Add(new Stand { place = (i + 1).ToString(), name = board[i].player ? "YOU" : board[i].name, value = TrackRecords.Clock(board[i].ms), you = board[i].player, sign = board[i].player && i == 0 ? 1 : 0 });
            note = o.record ? "TRACK RECORD" : o.place == 1 ? "FASTEST THIS MONTH: IT PAYS ON THE 1ST" : o.monthBest ? "YOUR BEST THIS MONTH" : "NOT YOUR BEST THIS MONTH";
        }
    }
}
