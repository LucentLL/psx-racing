using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// A CLUB MATCH AND THE ROADS (clubs152; the owner, 2026-12-31: "I like the Car club vs Car club, but nothing happened after I won the race"): the
    /// result of a match on one screen, both clubs side by side; the page of all roads and who holds them; and what a match asks on the page before the
    /// race - which of the three races is his, or who drives with him. The rules: Clubs.Roads.cs.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The match on the page, and where the page was opened from.</summary>
        ClubMatch matchShown;
        string matchFrom = "main", roadsFrom = "club";

        static readonly Color MatchOurs = new Color(0.10f, 0.40f, 0.20f, 1f), MatchTheirs = new Color(0.46f, 0.16f, 0.14f, 1f);

        /// <summary>The result of a match he drove in takes the house's first page, once, the first time nothing else is on it (Rebuild): a call, a
        /// notice, the hospital and any page he opened himself come first.</summary>
        void ClubMatchGate()
        {
            if (tab != "main" || wizard || popup != null || OverUp || S == null || S.clubMatches == null) return;
            var m = S.clubMatches.Find(x => x.done && !x.seen && x.rows.Count > 0);
            if (m == null) return;
            OpenMatch(m, "main");
        }

        void OpenMatch(ClubMatch m, string from) { matchShown = m; matchFrom = from; if (!m.seen) { m.seen = true; LifeSimManager.Save(); } tab = "clubmatch"; }

        /// <summary>One side of a pair as a small plate: the club's letter on its own shape (ours round, theirs square) in its own color.</summary>
        void ClubMark(Transform parent, ClubDef c, bool ours, float x, float y, float d)
        {
            EvRound(parent != null ? parent : body, "ClubMark", x, y, d, d, ours ? MatchOurs : MatchTheirs, ours ? d * 0.5f : 3f);
            EvLine(Clubs.Letter(c), 20, x, y, d, d, Color.white, TextAnchor.MiddleCenter, true, parent);
        }

        string DriverCar(ClubDef c, string alias, int size, float w)
        {
            if (alias == Blacklist.PlayerKey) return BoardCarName(S.ActiveCar != null ? S.ActiveCar.displayName : "", size, w);
            var spec = Clubs.MemberCar(c, alias); return BoardCarName(spec != null ? spec.name : "", size, w);
        }
        static string DriverName(string alias) => alias == Blacklist.PlayerKey ? "YOU" : alias;

        void BuildClubMatch()
        {
            var m = matchShown;
            if (m == null || !m.done) { tab = "club"; clubView = ""; BuildClubList(); return; }
            var c = Clubs.ById(m.club); var o = Clubs.ById(m.other);
            float y = CdTop, x = ColL, w = ColW;
            bool won = m.us > m.them, even = m.us == m.them, road = !string.IsNullOrEmpty(m.road);
            CdHead("flag", c.shortName + "  " + m.us + "  -  " + m.them + "  " + o.shortName,
                "CLUB MATCH  ·  " + LifeRules.LogDate(m.day) + "  ·  " + Clubs.FormWords(m) + (road ? "  ·  " + TrackCatalog.At(Clubs.TrackOf(m.road)).name : ""),
                null, won ? "WON" : even ? "EVEN" : "LOST", won ? StGoodBg : even ? StWaitBg : StBadBg, ref y);

            float lw = Mathf.Round(w * 0.62f), rx = x + lw + CdGap, rw = w - lw - CdGap, h = y - CdFloor;
            CdPanel("Pairs", x, y, lw, h);
            CdPanel("Brings", rx, y, rw, h);
            if (m.form == Clubs.FormTeam) TeamRows(m, c, o, x + 14f, y - 8f, lw - 28f, h - 16f);
            else PairRows(m, c, o, x + 14f, y - 8f, lw - 28f, h - 16f);

            // ---- what it was worth ----
            var his = m.rows.Find(r => r.a == Blacklist.PlayerKey);
            const float Btn = 46f;
            float ry = y - 10f, floor = y - h + 2f * (Btn + 8f) + 4f, tx = rx + 16f, tw = rw - 32f;
            void Fact(string name, string says, Color ink)
            {
                if (ry - 50f < floor) return;
                EvLine(name, 20, tx, ry, tw, 22f, MenuKit.Accent, TextAnchor.MiddleLeft, true, null, 0.9f);
                EvLine(says, 24, tx, ry - 22f, tw, 28f, ink);
                ry -= CdTight ? 52f : 58f;
            }
            bool good = his != null && (m.form == Clubs.FormTeam ? his.place > 0 && his.place <= m.rows.Count / 2 : his.points > 0);
            Fact("YOUR RACE", !m.taken || his == null ? "YOU WERE NOT THERE"
                : m.form == Clubs.FormTeam ? his.place > 0 ? "PLACE " + his.place + " OF " + m.rows.Count + ", " + his.points + (his.points == 1 ? " POINT" : " POINTS") : "YOU DID NOT FINISH"
                : m.form == Clubs.FormDuels && his.place == 0 ? "YOU DID NOT FINISH" : (his.points > 0 ? "YOU BEAT " : "YOU LOST TO ") + his.b, !m.taken || !good ? MenuKit.Bad : MenuKit.Good);
            Fact("YOUR MONEY", m.money > 0 ? MenuKit.Money(m.money) : "NOTHING", m.money > 0 ? MenuKit.Good : Color.white);
            if (road)
            {
                bool ours = even ? !Clubs.Attacks(m) : won;
                string name = Clubs.RoadShort(m.road);
                if (!Clubs.AtStake(m)) Fact("THE ROAD", "NONE WAS AT STAKE", Color.white); else
                Fact("THE ROAD", name + (ours ? Clubs.Attacks(m) ? " IS OURS NOW" : " STAYS OURS" : Clubs.Attacks(m) ? " STAYS WITH " + o.shortName : " GOES TO " + o.shortName), ours ? MenuKit.Good : MenuKit.Bad);
            }
            if (m.from > 0) Fact("YOUR PLACE IN THE CLUB", m.to < m.from ? "UP FROM #" + m.from + " TO #" + m.to : m.to > m.from ? "DOWN FROM #" + m.from + " TO #" + m.to : "#" + m.to + " OF " + Clubs.BoardSize,
                m.to < m.from ? MenuKit.Good : m.to > m.from ? MenuKit.Bad : Color.white);
            if (road && Clubs.IsMember(S, c))
            {
                int n = Clubs.RoadsOf(S, c).Count;
                Fact("THE CLUB HOLDS " + n + (n == 1 ? " ROAD" : " ROADS"), "A CUT OF THEIR PURSES EVERY SUNDAY", Color.white);
            }
            float by = y - h + 2f * (Btn + 8f);
            CdAction("Btn_MATCH_CLUB", "THE " + c.shortName + " CLUB", null, rx + 12f, by, rw - 24f, Btn, CdPressBg, () => { tab = "club"; clubView = c.id; confirmLeaveClub = false; Rebuild(); }, null, 22);
            CdAction("Btn_MATCH_DONE", matchFrom == "main" ? "HOME" : "BACK", null, rx + 12f, by - Btn - 8f, rw - 24f, Btn, MenuKit.Accent, () => { tab = matchFrom; Rebuild(); }, null, 22);
        }

        /// <summary>Races one against one: ours on the left, theirs on the right, the winner's side lit.</summary>
        void PairRows(ClubMatch m, ClubDef c, ClubDef o, float x, float y, float w, float h)
        {
            const float Head = 30f, Mid = 86f;
            float half = (w - Mid) * 0.5f, rh = Mathf.Min((h - Head) / Mathf.Max(1, m.rows.Count), 74f);
            bool two = rh >= 54f;
            ClubMark(null, c, true, x, y - 1f, 24f); EvLine(c.shortName, 20, x + 32f, y, half - 32f, 26f, MenuKit.Accent);
            ClubMark(null, o, false, x + w - 24f, y - 1f, 24f); EvLine(o.shortName, 20, x + half + Mid, y, half - 32f, 26f, MenuKit.Accent, TextAnchor.MiddleRight);
            for (int i = 0; i < m.rows.Count; i++)
            {
                var r = m.rows[i]; float ry = y - Head - i * rh; bool you = r.a == Blacklist.PlayerKey, ours = r.points > 0;
                EvRound(body, "Pair", x - 6f, ry - 1f, w + 12f, rh - 4f, you ? new Color(0.30f, 0.23f, 0.08f, 1f) : new Color(0.13f, 0.13f, 0.14f, 1f), 7f);
                Color win = Color.white, lose = new Color(0.60f, 0.60f, 0.62f, 1f);
                float nh = two ? rh * 0.5f : rh - 4f, cw = two ? half - 8f : half * 0.52f;
                string mine = DriverCar(c, r.a, 20, half - 8f), theirs = DriverCar(o, r.b, 20, half - 8f);
                EvLine(DriverName(r.a), 22, x, ry - (two ? 3f : 0f), cw, nh, you ? MenuKit.Active : ours ? win : lose);
                EvLine(r.b, 22, x + w - cw, ry - (two ? 3f : 0f), cw, nh, ours ? lose : win, TextAnchor.MiddleRight);
                if (two)
                {
                    EvLine(mine, 20, x, ry - nh - 2f, half - 8f, nh - 6f, MenuKit.Dim, TextAnchor.MiddleLeft, false);
                    EvLine(theirs, 20, x + half + Mid + 8f, ry - nh - 2f, half - 8f, nh - 6f, MenuKit.Dim, TextAnchor.MiddleRight, false);
                }
                else
                {
                    EvLine(DriverCar(c, r.a, 20, half * 0.44f), 20, x + half * 0.54f, ry, half * 0.44f, nh, MenuKit.Dim, TextAnchor.MiddleLeft, false);
                    EvLine(DriverCar(o, r.b, 20, half * 0.44f), 20, x + half + Mid + 2f, ry, half * 0.44f, nh, MenuKit.Dim, TextAnchor.MiddleRight, false);
                }
                string word = m.form == Clubs.FormStrip && r.ta > 0f && r.tb > 0f && rh >= 30f ? (ours ? "< WON" : "LOST >") : ours ? "< WON" : "LOST >";
                float ph = Mathf.Min(28f, rh - 8f); bool named = m.form == Clubs.FormDuels && rh >= 60f;
                if (named) EvLine("RACE " + (i + 1), 20, x + half, ry - 5f, Mid, 24f, Color.white, TextAnchor.MiddleCenter);
                CdPill(null, word, x + half + (Mid + CdPillW(word)) * 0.5f, named ? ry - 31f : ry - 1f - (rh - 4f - ph) * 0.5f, ours ? StGoodBg : StBadBg, ph);
            }
            // Three races and he drove one: who drove the others, said in words (it is not to look as if two were skipped).
            float left = h - Head - m.rows.Count * rh; int me = m.rows.FindIndex(r => r.a == Blacklist.PlayerKey);
            if (m.form != Clubs.FormDuels || me < 0 || left < 58f) return;
            var mates = m.rows.FindAll(r => r.a != Blacklist.PlayerKey).ConvertAll(r => r.a);
            CdPara(null, (!m.taken ? "Race " + (me + 1) + " was yours, and you were not there. " : "You drove race " + (me + 1) + ". ") + string.Join(" and ", mates) + " drove the other two for the " + c.shortName + " club.",
                x, y - Head - m.rows.Count * rh - 8f, w, Color.white);
        }

        /// <summary>One race of both clubs: the cars by their places, each with its club's mark and its points.</summary>
        void TeamRows(ClubMatch m, ClubDef c, ClubDef o, float x, float y, float w, float h)
        {
            const float Head = 30f;
            float rh = Mathf.Min((h - Head) / Mathf.Max(1, m.rows.Count), 46f);
            ClubMark(null, c, true, x, y - 1f, 24f); EvLine(c.shortName + " " + m.us, 20, x + 32f, y, w * 0.4f, 26f, MenuKit.Accent);
            ClubMark(null, o, false, x + w * 0.5f, y - 1f, 24f); EvLine(o.shortName + " " + m.them, 20, x + w * 0.5f + 32f, y, w * 0.4f, 26f, MenuKit.Accent);
            var by = new List<ClubMatchRow>(m.rows);
            by.Sort((a, b) => (a.place > 0 ? a.place : 99).CompareTo(b.place > 0 ? b.place : 99));
            for (int i = 0; i < by.Count; i++)
            {
                var r = by[i]; float ry = y - Head - i * rh; bool you = r.a == Blacklist.PlayerKey;
                if (you) EvRound(body, "You", x - 6f, ry - 1f, w + 12f, rh - 2f, new Color(0.30f, 0.23f, 0.08f, 1f), 7f);
                Color ink = you ? MenuKit.Active : r.place > 0 ? Color.white : MenuKit.Dim;
                EvLine(r.place > 0 ? r.place.ToString() : "OUT", 22, x, ry, 40f, rh, ink);
                float d = Mathf.Min(26f, rh - 6f); ClubMark(null, r.ours ? c : o, r.ours, x + 46f, ry - (rh - d) * 0.5f, d);
                EvLine(DriverName(r.a), 22, x + 82f, ry, w * 0.27f, rh, ink);
                EvLine(DriverCar(r.ours ? c : o, r.a, 20, w * 0.40f), 20, x + 90f + w * 0.27f, ry, w * 0.42f, rh, MenuKit.Dim, TextAnchor.MiddleLeft, false);
                EvLine(r.points.ToString(), 22, x + w - 50f, ry, 50f, rh, ink, TextAnchor.MiddleRight);
            }
        }

        // =================== all roads ===================

        /// <summary>Every road and its club: whose, since when, what it brought him, and the match for it when one is drawn.</summary>
        void BuildClubRoads()
        {
            float y = CdTop, x = ColL, w = ColW;
            var roads = Clubs.Roads(); int ours = 0;
            foreach (var r in roads) { var hc = Clubs.HolderOf(S, r.road); if (hc != null && Clubs.IsMember(S, hc)) ours++; }
            CdHead("people", "WHO HOLDS THE ROADS", "THE CLUBS RACE FOR THEM EVERY SECOND WEEK  ·  THE HOLDER GETS " + Mathf.RoundToInt(Clubs.RoadCut * 100f) + "% OF THE PURSES RUN THERE",
                S.clubCut > 0 ? MenuKit.Money(S.clubCut) + " LAST SUNDAY" : null, ours + (ours == 1 ? " ROAD" : " ROADS") + " YOURS", ours > 0 ? StGoodBg : StNoneBg, ref y);
            const float G = 10f;
            int half = Mathf.CeilToInt(roads.Count / 2f);
            float cw = (w - G) * 0.5f, rh = Mathf.Min((y - CdFloor) / Mathf.Max(1, half), 66f); bool two = rh >= 48f;
            for (int i = 0; i < roads.Count; i++)
            {
                float rx = x + (i / half) * (cw + G), ry = y - (i % half) * rh;
                var hold = Clubs.HoldOf(S, roads[i].road); var c = Clubs.ById(hold?.club); if (c == null) continue;
                bool mine = Clubs.IsMember(S, c);
                var match = S.clubMatches.Find(m => !m.done && m.day >= S.day && Clubs.AtStake(m) && m.road == roads[i].road);
                CdPanel("Road", rx, ry, cw, rh - 6f, mine ? new Color(0.13f, 0.27f, 0.19f, 1f) : CdPanelBg);
                float line = two ? (rh - 10f) * 0.5f : rh - 6f, nw = two ? cw * 0.62f : cw * 0.47f - 24f;
                EvLine(TrackCatalog.At(roads[i].track).name, 22, rx + 14f, ry - (two ? 2f : 0f), nw, line, Color.white);
                EvLine(c.shortName + (mine ? "  ·  YOURS" : ""), 22, rx + cw * (two ? 0.64f : 0.69f), ry - (two ? 2f : 0f), cw * (two ? 0.36f : 0.31f) - 14f, line, mine ? MenuKit.Good : MenuKit.Accent, TextAnchor.MiddleRight);
                if (!two)
                {
                    // (many roads, low rows: what matters most of the second line, between the name and the club)
                    if (match != null || hold.since > 0) EvLine(match != null ? "MATCH " + LifeRules.LogDate(match.day) : Clubs.Since(hold), 20, rx + cw * 0.47f, ry, cw * 0.21f, line, match != null ? MeetInk : EvSilver, TextAnchor.MiddleLeft, false);
                    continue;
                }
                EvLine(match != null ? "MATCH " + LifeRules.LogDate(match.day) + ": " + Clubs.ById(match.holder).shortName + " VS " + Clubs.ById(match.holder == match.club ? match.other : match.club).shortName
                        : Clubs.FormOn(roads[i].track) == Clubs.FormTeam ? "RACED IN TEAMS" : "RACED ONE ON ONE",
                    20, rx + 14f, ry - line - 2f, nw, line - 2f, match != null ? MeetInk : MenuKit.Dim, TextAnchor.MiddleLeft, false);
                EvLine(Clubs.Since(hold), 20, rx + cw * 0.64f, ry - line - 2f, cw * 0.36f - 14f, line - 2f, EvSilver, TextAnchor.MiddleRight, false);
            }
        }

        // =================== before the race ===================

        /// <summary>
        /// What a match asks on the page before the race. Three races: the three as buttons, the others' driver and ours on each, the picked one his. In
        /// teams: who drives for whom. Returns the height it took.
        /// </summary>
        float MatchCard(ClubMatch m, float x, float y, float w, float h)
        {
            var c = Clubs.ById(m.club); var o = Clubs.ById(m.other); var rows = Clubs.Lineup(S, m);
            if (m.form != Clubs.FormTeam)
            {
                const float G = 8f; float cw = (w - (rows.Count - 1) * G) / rows.Count, ch = Mathf.Min(h, 118f);
                for (int i = 0; i < rows.Count; i++)
                {
                    int race = i; var r = rows[i]; bool you = r.a == Blacklist.PlayerKey;
                    var b = CdButton("Btn_MATCH_RACE_" + (i + 1), x + i * (cw + G), y, cw, ch, you ? new Color(0.30f, 0.23f, 0.08f, 1f) : CdPressBg,
                        () => { m.pick = race; focusAfterRebuild = "MATCH_RACE_" + (race + 1); LifeSimManager.Save(); Rebuild(); });
                    float l = -cw * 0.5f + 12f, tw = cw - 24f, line = Mathf.Min((ch - 8f) / 4f, 28f), t = -(ch - 4f * line) * 0.5f;
                    EvLine("RACE " + (i + 1) + (i == 0 ? "  ·  THEIR SLOWEST" : i == rows.Count - 1 ? "  ·  THEIR FASTEST" : ""), 20, l, t, tw, line, MenuKit.Accent, TextAnchor.MiddleLeft, true, b.transform);
                    EvLine(you ? "YOU DRIVE" : r.a + " DRIVES", 22, l, t - line, tw, line, you ? MenuKit.Active : Color.white, TextAnchor.MiddleLeft, true, b.transform);
                    EvLine("VS " + r.b + "  ·  #" + (System.Array.IndexOf(Clubs.Roster(o), r.b) + 1), 22, l, t - 2f * line, tw, line, Color.white, TextAnchor.MiddleLeft, true, b.transform);
                    EvLine(DriverCar(o, r.b, 20, tw), 20, l, t - 3f * line, tw, line, EvSilver, TextAnchor.MiddleLeft, false, b.transform);
                }
                return ch;
            }
            int side = Clubs.SideOf(m); float half = (w - 10f) * 0.5f, rh = Mathf.Min((h - 36f) / side, 30f), th = 36f + side * rh;
            for (int s = 0; s < 2; s++)
            {
                float sx = x + s * (half + 10f); var who = s == 0 ? c : o;
                CdPanel("Side", sx, y, half, th);
                ClubMark(null, who, s == 0, sx + 10f, y - 5f, 24f); EvLine(who.shortName, 20, sx + 42f, y - 4f, half - 52f, 26f, MenuKit.Accent);
                int k = 0;
                foreach (var r in rows)
                {
                    if (r.ours != (s == 0)) continue;
                    float ry = y - 32f - k++ * rh; bool you = r.a == Blacklist.PlayerKey;
                    EvLine(DriverName(r.a), 20, sx + 12f, ry, half * 0.38f, rh, you ? MenuKit.Active : Color.white);
                    EvLine(DriverCar(who, r.a, 20, half * 0.52f), 20, sx + 14f + half * 0.39f, ry, half * 0.61f - 24f, rh, EvSilver, TextAnchor.MiddleLeft, false);
                }
            }
            return th;
        }

        /// <summary>"DEFEND BLOWING ROCK: THREE RACES, TWO WON TAKE IT" / "EURO HOLDS TRYON STREET SINCE JUL 4: 4 AGAINST 4, POINTS BY PLACE".</summary>
        string MatchStake(ClubMatch m) =>
            (!Clubs.AtStake(m) ? "BOTH CLUBS HAVE ONE ROAD LEFT: NONE IS AT STAKE" : Clubs.Attacks(m) ? Clubs.ById(m.other).shortName + " HOLDS IT " + Clubs.Since(Clubs.HoldOf(S, m.road)) : "OUR ROAD, " + Clubs.ById(m.other).shortName + " WANTS IT") + "  ·  " +
            (m.form == Clubs.FormTeam ? Clubs.FormWords(m) + ", POINTS BY PLACE" : Clubs.AtStake(m) ? "THREE RACES, TWO WON TAKE IT" : "THREE RACES") + (Clubs.AtStake(m) ? "  ·  THE WINNER HAS THE ROAD" : "  ·  FOR THE PURSE AND YOUR PLACE");

        /// <summary>The calendar's column for a block a club's match is or was in: what it is about, and once it is run its score and the page.</summary>
        bool PlannerMatch(int day, int slot, ref float y, float x, float w)
        {
            if (S.clubMatches == null) return false;
            var m = S.clubMatches.Find(q => q.day == day && q.rows.Count + (q.done ? 0 : 1) > 0 && Clubs.ById(q.club) is ClubDef k && k.raceSlot == slot && (q.done || Clubs.IsMember(S, k)));
            if (m == null) return false;
            var c = Clubs.ById(m.club); var o = Clubs.ById(m.other);
            EvLine(m.done ? c.shortName + "  " + m.us + "  -  " + m.them + "  " + o.shortName : c.shortName + " VS " + o.shortName, 26, x, y, w, 34f, Color.white);
            y -= 36f;
            string road = string.IsNullOrEmpty(m.road) ? "" : (m.done || !Clubs.AtStake(m) ? "" : Clubs.Attacks(m) ? "FOR " : "DEFEND ") + TrackCatalog.At(Clubs.TrackOf(m.road)).name + "  ·  ";
            EvLine(road + Clubs.FormWords(m), 20, x, y, w, 26f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
            y -= 34f;
            string pill = !m.done ? "CLUB MATCH, " + LifeRules.SlotNames[slot] : m.us > m.them ? "WON" : m.us == m.them ? "EVEN" : "LOST";
            CdPill(null, pill, x + CdPillW(pill), y, !m.done ? StWaitBg : m.us > m.them ? StGoodBg : StBadBg);
            y -= 40f;
            CdAction("Btn_MATCH_PAGE", m.done ? "THE RESULT" : "THE " + c.shortName + " CLUB", null, x, y, w, 60f, MenuKit.Accent, () =>
            {
                if (m.done) OpenMatch(m, "main"); else { tab = "club"; clubView = c.id; confirmLeaveClub = false; }
                Rebuild();
            }, null, 26);
            y -= 70f;
            return true;
        }
    }
}
