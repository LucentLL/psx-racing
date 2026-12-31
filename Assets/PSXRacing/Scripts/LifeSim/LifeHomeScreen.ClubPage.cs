using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE CLUBS on one screen each (MENUS-1222, the sweep: the list was three pages on a phone-shaped window, a club's own
    /// page two): the clubs as cards with where the player stands in each, and a club's page with its board in two
    /// columns, its perks beside it, and the meet or the race that is on now with the way to it (the NOW card).
    /// </summary>
    public partial class LifeHomeScreen
    {
        void BuildClubList()
        {
            confirmLeaveClub = false;
            float y = CdTop, x = ColL, w = ColW;
            // THE HOUSE MENU (v31): a club nobody has named to the player is not listed (Places).
            var known = new System.Collections.Generic.List<ClubDef>();
            foreach (var c in Clubs.All) if (!HomeMenu.On || Places.IsKnown(S, Places.Of(c))) known.Add(c);
            int mine = Clubs.Mine(S).Count;
            CdHead("people", "CAR CLUBS", known.Count == 0 ? "WORD GETS ROUND AT THE CAR MEET"
                    : "JOIN AT A CLUB'S MEET, IN A CAR IT TAKES, OR BY INVITATION  ·  MEMBERS MUST MAKE THE MEET AND THE RACE EVERY WEEK",
                null, mine + " JOINED", mine > 0 ? StGoodBg : StNoneBg, ref y);
            if (known.Count == 0)
            {
                CdPanel("NoClubs", x, y, w, 100f);
                CdPara(null, "You know of no club yet. A club met at " + PhoneTalk.Sentence(CarMeets.PlaceName) + " is a club you know.", x + 20f, y - 24f, w - 40f, Color.white, 22);
                return;
            }
            var news = S.clubNews;
            int lines = news != null ? Mathf.Min(news.Count, CdTight ? 1 : 3) : 0;
            const float G = 10f;
            int cols = known.Count > 4 ? 3 : 2, rows = Mathf.CeilToInt(known.Count / (float)cols);
            float cw = (w - (cols - 1) * G) / cols, foot = lines * 26f + (lines > 0 ? 4f : 0f);
            float ch = Mathf.Clamp((y - CdFloor - foot - rows * G + (lines == 0 ? G : 0f)) / rows, 120f, 190f);
            for (int i = 0; i < known.Count; i++) ClubCard(known[i], x + (i % cols) * (cw + G), y - (i / cols) * (ch + G), cw, ch);
            y -= rows * (ch + G);
            for (int i = 0; i < lines; i++)
            {
                EvLine(news[news.Count - 1 - i], 20, x + 4f, y, w - 8f, 26f, i == 0 ? EvSilver : MenuKit.Dim, TextAnchor.MiddleLeft, false, null, 0.90f);
                y -= 26f;
            }
        }

        void ClubCard(ClubDef c, float x, float y, float w, float h)
        {
            var st = Clubs.StandingOf(S, c);
            bool member = st != null && st.member;
            bool barred = st != null && !member && st.readmitDay > 0 && S.day < st.readmitDay;
            bool invited = st != null && st.invited && !member;
            int strikes = member ? Clubs.MissesInWindow(S, c, S.day) : 0;
            var b = CdButton("Btn_CLUB_" + c.id, x, y, w, h, member ? new Color(0.13f, 0.27f, 0.19f, 1f) : CdPressBg,
                () => { clubView = c.id; confirmLeaveClub = false; Rebuild(); });
            float l = -w * 0.5f, cy = -(h - 112f) * 0.5f;
            string pill = member ? "#" + Clubs.PlayerRank(S, c) + " OF " + Clubs.BoardSize : invited ? "INVITED"
                : barred ? "BACK " + LifeRules.LogDate(st.readmitDay) : c.elite ? "INVITATION ONLY" : Clubs.OwnsQualifying(S, c) ? "YOUR CAR FITS" : "NO CAR FOR IT";
            float pw = CdPill(b.transform, pill, l + w - 14f, cy, member ? (strikes > 0 ? StBadBg : StGoodBg) : invited ? StSoonBg : barred ? StBadBg : StNoneBg);
            EvLine(c.shortName, 24, l + 16f, cy, w - pw - 40f, 30f, MenuKit.Accent, TextAnchor.MiddleLeft, true, b.transform);
            EvLine((c.elite ? "ANY CAR" : RuleCars(c)) + (strikes > 0 ? "  ·  " + strikes + " OF " + Clubs.MissesToDrop + " STRIKES" : ""), 20, l + 16f, cy - 32f, w - 32f, 26f,
                strikes > 0 ? MenuKit.Bad : Color.white, TextAnchor.MiddleLeft, false, b.transform);
            EvLine("MEET " + c.MeetWhen + "  ·  RACE " + c.RaceWhen, 20, l + 16f, cy - 58f, w - 32f, 26f, MeetInk, TextAnchor.MiddleLeft, false, b.transform);
            if (Events.On)
                EvLine("EVENTS: #" + Events.StandingRank(S, c) + " WITH " + Events.PointsOf(S, c.id) + " POINTS" + (member ? ", " + Events.MyPointsOf(S, c.id) + " YOURS" : ""),
                    20, l + 16f, cy - 84f, w - 32f, 26f, EvSilver, TextAnchor.MiddleLeft, false, b.transform);
        }

        /// <summary>"Nissan Skyline GT-R (R32) `89" as a board can wear it: the badge and the model, by whole words, as many as fit.</summary>
        static string BoardCarName(string name, int size, float w)
        {
            if (string.IsNullOrEmpty(name)) return "";
            int cut = name.IndexOf(" (");
            if (cut < 0) cut = Mathf.Max(name.LastIndexOf(" '"), name.LastIndexOf(" `"));
            if (cut > 0) name = name.Substring(0, cut);
            bool Fits(string n) => EvTextW(n, size, false) * EvSq <= w;
            string Trim(string n, int least) { while (!Fits(n) && n.Split(' ').Length > least) n = n.Substring(0, n.LastIndexOf(' ')); n = WholeNickname(n); return n.EndsWith(" Le") ? n.Substring(0, n.Length - 3) : n; }
            // where make and model do not both fit, the model says more than the make alone ("Corvette", not "Chevrolet")
            int make = name.StartsWith("Alfa Romeo ") || name.StartsWith("Aston Martin ") ? 2 : 1; string cutName = Trim(name, make + 1); if (Fits(cutName)) return cutName;
            for (int i = 0; i < make && name.IndexOf(' ') > 0; i++) name = name.Substring(name.IndexOf(' ') + 1);
            return Trim(name, 1);
        }
        /// <summary>A nickname cut in half ('RUF CTR "Yellow') goes as a whole.</summary>
        static string WholeNickname(string name) { int q = name.LastIndexOf('"'); return q > 0 && name.Split('"').Length % 2 == 0 ? name.Substring(0, q).TrimEnd() : name; }

        void BuildClub()
        {
            var c = Clubs.ById(clubView);
            if (c == null) { BuildClubList(); return; }
            float y = CdTop, x = ColL, w = ColW;
            bool member = Clubs.IsMember(S, c);
            var st = Clubs.StandingOf(S, c);
            bool invited = !member && st != null && st.invited;
            int strikes = member ? Clubs.MissesInWindow(S, c, S.day) : 0;
            CdHead("people", c.name, "MEET " + c.MeetWhen + "  ·  RACE " + c.RaceWhen + "  ·  " + RuleCars(c),
                member ? "#" + Clubs.PlayerRank(S, c) + " OF " + Clubs.BoardSize : null,
                member ? (strikes > 0 ? strikes + " OF " + Clubs.MissesToDrop + " STRIKES" : "MEMBER") : invited ? "INVITED" : "NOT A MEMBER",
                member ? (strikes > 0 ? StBadBg : StGoodBg) : invited ? StSoonBg : StNoneBg, ref y);

            // ---- on now: the way to it; else what is next ----
            bool raceNow = member && Clubs.RacesDueNow(S).Contains(c);
            bool meetNow = c.MeetOn(S.day) && S.slotIndex == c.meetSlot;
            if (raceNow)
                NowCard(ClubRaceNow(c, TrackCatalog.At(Clubs.RaceVenue(S, c, S.day)), Clubs.RaceOpponent(S, c, S.day)), x, ref y, w);
            else if (meetNow)
                NowCard(MeetNow(c.name + " MEET", member ? "SIGN IN WITH A CAR IT TAKES" : "WALK UP TO ONE OF THEIR CARS TO JOIN", car => Clubs.Fits(c, car) ? null : "WRONG CAR"), x, ref y, w);
            else if (member)
            {
                int next = NextClubRaceDay(c);
                var opp = Clubs.RaceOpponent(S, c, next);
                const float H = 54f;
                CdPanel("Next", x, y, w, H);
                string tag = "NEXT RACE  ·  " + InDays(next - S.day);
                float tw = CdPillW(tag);
                CdPill(null, tag, x + 12f + tw, y - 13f, StWaitBg);
                EvLine(LifeRules.DateLabel(next) + " " + LifeRules.SlotNames[c.raceSlot] + "  ·  " + (Clubs.IsFixtureWeek(next) ? Clubs.MatchWords(S, c, next)
                       : (opp.club != null ? "CLUB NIGHT VS " + opp.club.shortName + " " : "VS ") + "#" + opp.rank + " " + opp.alias), 24, x + tw + 28f, y, w - tw - 44f, H, Color.white);
                y -= H + CdGap;
            }

            float room = y - CdFloor, lw = Mathf.Round(w * 0.60f), rx = x + lw + CdGap, rw = w - lw - CdGap;
            float h = Mathf.Min(room, 330f);
            CdPanel("Board", x, y, lw, h);
            CdPanel("Perks", rx, y, rw, h);

            // ---- the board, or how to get in ----
            if (member)
            {
                var board = Clubs.Board(S, c);
                int me = Clubs.PlayerRank(S, c), nextDay = NextClubRaceDay(c);
                var opp = Clubs.RaceOpponent(S, c, nextDay);
                bool fixture = Clubs.IsFixtureWeek(nextDay);
                CdName("THE BOARD", x + 16f, y - 8f, lw - 32f);
                int half = Mathf.CeilToInt(board.Count / 2f);
                float cw = (lw - 48f) * 0.5f, rh = Mathf.Min((h - 44f) / half, 46f);
                for (int r = 1; r <= board.Count; r++)
                {
                    var e = board[r - 1];
                    bool you = e.IsPlayer, target = !you && !fixture && e.alias == opp.alias;
                    float ex = x + 16f + ((r - 1) / half) * (cw + 16f), ey = y - 36f - ((r - 1) % half) * rh;
                    if (you) EvRound(body, "You", ex - 6f, ey - 1f, cw + 12f, rh - 2f, new Color(0.30f, 0.23f, 0.08f, 1f), 7f);
                    Color tone = you ? MenuKit.Active : target ? MenuKit.Accent : r < me ? Color.white : EvSilver;
                    EvLine("#" + r + " " + (you ? "YOU" : e.alias), 22, ex, ey, cw * 0.35f, rh, tone);
                    var spec = you ? null : Clubs.MemberCar(c, e.alias);
                    EvLine(BoardCarName(you ? (S.ActiveCar != null ? S.ActiveCar.displayName : "") : spec != null ? spec.name : "", 20, cw * 0.45f), 20, ex + cw * 0.37f, ey, cw * 0.46f, rh,
                        MenuKit.Dim, TextAnchor.MiddleLeft, false);
                    EvLine(e.wins + "-" + e.losses, 20, ex + cw * 0.84f, ey, cw * 0.16f, rh, tone, TextAnchor.MiddleRight, false);
                }
            }
            else
            {
                CdName("HOW TO GET IN", x + 16f, y - 8f, lw - 32f);
                string no = Clubs.JoinRefusal(S, c);
                string says = c.elite
                    ? "Invitation only: #" + Clubs.EliteOneClubRank + " in any club, or #" + Clubs.EliteEveryClubRank + " or better in every club. " + (invited ? "You have been asked." : "Not asked yet.")
                    : invited ? (no == null ? "They have asked you in." : "You have been asked in - " + no + ".")
                    : no == null ? "You can join now, at their meet: walk up to one of their cars."
                    : "Join at their meet (" + c.MeetWhen + ", " + PhoneTalk.Sentence(CarMeets.PlaceName) + ") in a " + PhoneTalk.Sentence(c.rule) + " car: walk up to one of their cars. Or be invited.";
                float py = y - 42f;
                py -= CdPara(null, says, x + 16f, py, lw - 32f, Color.white, 22) + 12f;
                if (invited && no == null)
                    CdAction("Btn_CLUB_ACCEPT", "ACCEPT THE INVITATION", null, x + 16f, Mathf.Min(py, y - h + 72f), lw - 32f, 60f, MenuKit.Accent, () =>
                    {
                        string line = Clubs.Join(S, c);
                        LifeSimManager.Save(); Rebuild();
                        Toast(line);
                    });
            }

            // ---- the perks, and the way out ----
            CdName("PERKS ON " + RuleCars(c), rx + 16f, y - 8f, rw - 32f);
            float ry = y - 36f, foot = member ? 102f : 52f;
            foreach (var p in Clubs.PerksOf(c))
            {
                bool has = Clubs.HasPerk(S, p);
                string tag = has ? "YOURS" : "AT #" + p.rank;
                float tw = CdPillW("AT #10");
                CdPill(null, tag, rx + 16f + CdPillW(tag), ry, has ? StGoodBg : StNoneBg, 26f);
                EvLine(p.text + (p.live ? "" : " (COMING)"), 20, rx + tw + 26f, ry, rw - tw - 42f, 26f, has ? MenuKit.Good : p.live ? Color.white : MenuKit.Dim, TextAnchor.MiddleLeft, false);
                ry -= 32f;
            }
            string clash = ClashLine(c);
            string small = clash ?? (member ? "MISS " + Clubs.MissesToDrop + " IN " + Clubs.MissWindowDays + " DAYS AND YOU ARE DROPPED" : null);
            if (Events.On && ry - 26f > y - h + foot)
            {
                int ours = Events.PointsOf(S, c.id), mine = Events.MyPointsOf(S, c.id);
                EvLine("EVENTS: #" + Events.StandingRank(S, c) + ", " + ours + " POINTS" + (member ? "  ·  YOURS " + mine + ", A PLACE UP AT " + (mine / Events.PointsPerPlace + 1) * Events.PointsPerPlace : ""),
                    20, rx + 16f, ry, rw - 32f, 26f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.80f);
                ry -= 28f;
            }
            if (small != null && ry - 26f > y - h + foot) EvLine(small, 20, rx + 16f, ry, rw - 32f, 26f, clash != null ? MenuKit.Bad : MenuKit.Dim, TextAnchor.MiddleLeft, false, null, 0.86f);
            // clubs152: the roads it holds, and its last match
            var last = Clubs.LastMatch(S, c); int held = Clubs.RoadsOf(S, c).Count;
            float bw = last != null ? (rw - 32f) * 0.5f : rw - 24f, by = y - h + foot;
            CdAction("Btn_CLUB_ROADS", held + (held == 1 ? " ROAD" : " ROADS"), null, rx + 12f, by, bw, 44f, CdPressBg, () => { roadsFrom = "club"; tab = "clubroads"; Rebuild(); }, null, 20);
            if (last != null)
                CdAction("Btn_CLUB_MATCH", "LAST MATCH " + last.us + " - " + last.them, null, rx + 20f + bw, by, bw, 44f, CdPressBg, () => { OpenMatch(last, "club"); Rebuild(); }, null, 20);
            if (member)
                CdAction("Btn_CLUB_LEAVE", confirmLeaveClub ? "PRESS AGAIN: HAND YOUR CARD BACK" : "LEAVE THE CLUB", null, rx + 12f, y - h + 54f, rw - 24f, 44f,
                    confirmLeaveClub ? StBadBg : CdPressBg, () =>
                    {
                        if (!confirmLeaveClub) { confirmLeaveClub = true; Rebuild(); return; }
                        confirmLeaveClub = false;
                        string line = Clubs.Leave(S, c);
                        LifeSimManager.Save(); Rebuild();
                        if (line != null) Toast(line);
                    }, null, 20);
        }
    }
}
