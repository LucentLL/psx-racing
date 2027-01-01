using System.Collections.Generic;
using PSXRacing.People;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE PLAYER'S OWN PAGE (owner, 2026-12-31, slides 7-9: "a player profile, accessible from main menu, pause menu, or computer. Should have character
    /// model, outfit, car and stats like car clubs registered to, rankings for each, accolades, event trophies, miles driven, cars bought, cars sold, cars
    /// totaled ... the driver's reputation"). Four tabs on one screen each: OVERVIEW has the person in his clothes in the middle and the facts left and right
    /// of him, the others are cards with one large number. Where a number was not counted in an older career the card says since when it is
    /// (<see cref="DriverFile"/>). LAB row "profile".
    /// </summary>
    public partial class LifeHomeScreen
    {
        static int profileOn = -1;
        public const bool ProfileStartsOn = true;
        /// <summary>PSX_PROFILEPAGE=1 / 0, LAB "profile".</summary>
        public static bool ProfileOn
        {
            get
            {
                if (profileOn < 0) profileOn = (System.Environment.GetEnvironmentVariable("PSX_PROFILEPAGE") is string v && v.Length > 0 ? v == "1" : ProfileStartsOn) ? 1 : 0;
                return profileOn == 1;
            }
            set => profileOn = value ? 1 : 0;
        }

        static readonly string[] PfTabs = { "OVERVIEW", "RACING", "CARS", "TROPHIES" };
        int pfView;
        string pfFrom = "main";

        void OpenProfile(string from) { pfFrom = from; pfView = 0; tab = "profile"; Rebuild(); }

        void BuildProfile()
        {
            if (!ProfileOn) { tab = "main"; BuildMain(); return; }
            LockScroll();
            var f = DriverFile.Of(S);
            float th = CdTight ? 42f : 48f, tw = (ColW - 3f * 8f) / 4f;
            for (int i = 0; i < PfTabs.Length; i++)
            {
                int k = i; bool here = i == pfView;
                var b = CdButton("Btn_PROFILE_" + PfTabs[i], ColL + i * (tw + 8f), CdTop, tw, th, here ? MenuKit.Accent : CdPressBg, () => { if (pfView == k) return; pfView = k; Rebuild(); }, 10f);
                EvLine(PfTabs[i], 26, -tw * 0.5f + 6f, 0f, tw - 12f, th, here ? EvInk : Color.white, TextAnchor.MiddleCenter, true, b.transform);
            }
            // the shoulders, PageUp and PageDown and the wheel go through the tabs too
            pagerHasPrev = pfView > 0; pagerHasNext = pfView < PfTabs.Length - 1;
            pagerTurnAct = d => { pfView = Mathf.Clamp(pfView + d, 0, PfTabs.Length - 1); Rebuild(); };
            float top = CdTop - th - CdGap, h = top - CdFloor;
            if (pfView == 0) PfOverview(f, top, h);
            else if (pfView == 1) PfRacing(f, top, h);
            else if (pfView == 2) PfCars(f, top, h);
            else PfTrophies(f, top, h);
        }

        /// <summary>"SINCE JUN 6" where the counting began later than the career; "" in a career that was counted from its first day.</summary>
        static string PfSince(DriverFile f) => f.late ? "SINCE " + LifeRules.LogDate(f.since) : "";

        /// <summary>One card: what it is, the number, and a word to it.</summary>
        void PfCard(float x, float y, float w, float h, string what, string big, string under, Color? ink = null)
        {
            CdPanel("PfCard_" + what, x, y, w, h);
            const float M = 14f;
            float head = 28f, foot = 28f, room = h - head - foot - 12f;   // (the word under the number has its row also when there is none: the numbers stand in line)
            CdName(what, x + M, y - 6f, w - 2f * M);
            int size = Mathf.Clamp(Mathf.RoundToInt(room * 0.72f), 26, 54);
            EvLine(big, size, x + M, y - 6f - head, w - 2f * M, room, ink ?? Color.white, TextAnchor.MiddleLeft, true);
            if (!string.IsNullOrEmpty(under)) EvLine(under, 20, x + M, y - h + foot + 4f, w - 2f * M, foot, EvSilver, TextAnchor.MiddleLeft, false);
        }

        /// <summary>Cards in rows of <paramref name="cols"/>; returns the top of what comes under them.</summary>
        float PfGrid(float top, float cardH, int cols, params (string what, string big, string under, Color? ink)[] cards)
        {
            float w = (ColW - (cols - 1) * CdGap) / cols;
            for (int i = 0; i < cards.Length; i++)
                PfCard(ColL + i % cols * (w + CdGap), top - i / cols * (cardH + CdGap), w, cardH, cards[i].what, cards[i].big, cards[i].under, cards[i].ink);
            return top - Mathf.CeilToInt(cards.Length / (float)cols) * (cardH + CdGap);
        }

        // =================== who he is ===================

        void PfOverview(DriverFile f, float top, float h)
        {
            float lw = Mathf.Floor(ColW * 0.29f), mw = Mathf.Floor(ColW * 0.39f), rw = ColW - lw - mw - 2f * CdGap, mx = ColL + lw + CdGap, rx = mx + mw + CdGap;
            const float M = 16f;

            // ---- left: the facts ----
            CdPanel("PfFacts", ColL, top, lw, h);
            float x = ColL + M, w = lw - 2f * M, y = top - 10f;
            EvLine(string.IsNullOrEmpty(S.playerName) ? "DRIVER" : S.playerName.ToUpperInvariant(), 36, x, y, w, 44f, Color.white, TextAnchor.MiddleLeft, true);
            y -= 44f;
            EvLine("AGE " + S.age + "  \u00b7  " + (f.firsts.Exists(q => q.id == "race") ? "RACING SINCE " + f.When("race") : "NO RACE YET"), 20, x, y, w, 26f, EvSilver, TextAnchor.MiddleLeft, false);
            y -= 34f;
            void Fact(string what, string value, float share = -1f, Color? fill = null)
            {
                float row = share >= 0f ? 48f : 34f;
                float vw = Mathf.Min(w * 0.62f, EvTextW(value, 24, true) * EvSq + 6f);
                EvLine(what, 20, x, y, w - vw - 8f, 32f, EvSilver, TextAnchor.MiddleLeft, false);
                EvLine(value, 24, x + w - vw, y, vw, 32f, Color.white, TextAnchor.MiddleRight, true);
                if (share >= 0f) CdBar(body, x, y - 34f, w, 7f, share, fill ?? MenuKit.Accent);
                y -= row;
            }
            Fact("MONEY", MenuKit.Money(S.money));
            Fact("STREET REP", LifeRules.RepShown(S.streetRep) + " / 100", S.streetRep / 100f);
            if (Events.On) Fact("RACING REP", LifeRules.RepShown(S.racingRep) + " / 100", S.racingRep / 100f, new Color(0.40f, 0.68f, 1f, 1f));
            Fact("RACES", S.streetRacesTotal.ToString());
            Fact("WINS", S.streetRacesWon.ToString());
            Fact("WON WITH RACING", MenuKit.Money(f.won));
            float left = y - (top - h) - 8f;
            if (left > 34f) Fact("MILES" + (f.late ? " " + PfSince(f) : ""), PfMiles(f.miles));
            left = y - (top - h) - 8f;
            var clubs = S.clubs.FindAll(c => c != null && c.member);
            if (left > 34f) Fact(clubs.Count > 1 ? "CLUBS" : "CLUB", clubs.Count == 0 ? "NONE" : clubs.Count == 1 ? Clubs.ById(clubs[0].id)?.shortName ?? "" : clubs.Count.ToString());
            left = y - (top - h) - 8f;
            string likes = DriverFile.Likes(S);
            if (left > 34f && likes.Length > 0) Fact("LIKES", likes);
            left = y - (top - h) - 8f;
            if (left > 34f) Fact("EVENTS WON", f.cups.FindAll(DriverFile.Swept).Count.ToString());

            // ---- the middle: the person, in his clothes ----
            var stage = EvRound(body, "PersonStage", mx, top, mw, h, new Color(0.016f, 0.016f, 0.02f, 1f), 12f);
            if (PersonLook.On && PeopleKit.Ready)
            {
                var glass = MenuKit.Stretch(stage, "View", Vector2.zero, Vector2.one, 8f, 8f, 8f, -8f);
                glass.gameObject.AddComponent<RawImage>();
                var him = glass.gameObject.AddComponent<PersonStage>();
                him.Fill(true);   // (as large as the frame lets him be, from his soles to his hat)
                him.Ask(S.person != null ? S.person.Figure : PersonLook.Default);
            }
            else EvLine("NO PICTURE ON THIS DEVICE", 20, mx + M, top - h * 0.5f + 16f, mw - 2f * M, 32f, EvSilver, TextAnchor.MiddleCenter, false);

            // ---- right: the car, and what they say about him ----
            float say = CdTight ? 148f : 172f, ch = h - say - CdGap;
            var car = S.ActiveCar;
            CdPanel("PfCar", rx, top, rw, ch);
            float cx = rx + M, cw = rw - 2f * M, words = car != null ? 66f : 34f, ph = ch - words - 40f;
            CdName(car == null ? "NO CAR" : "YOUR CAR", cx, top - 8f, cw);
            if (car != null)
            {
                var spec = CarCatalog.Get(car);
                CarPortrait(body, car, spec, cx, top - 36f, cw, ph, new Color(0.17f, 0.17f, 0.18f, 1f));
                EvLine(Shown.Of(car.displayName).ToUpperInvariant(), 24, cx, top - 36f - ph - 4f, cw, 32f, Color.white, TextAnchor.MiddleLeft, true);
                string line = (spec != null ? TrackRecords.HpOf(car, spec) + " HP  \u00b7  " : "") + PfMiles(car.odoMiles) + " MILES" + (car.title == CrashFates.TitleSalvage ? "  \u00b7  SALVAGE TITLE" : "");
                EvLine(line, 20, cx, top - 36f - ph - 36f, cw, 26f, EvSilver, TextAnchor.MiddleLeft, false);
            }
            float sy = top - ch - CdGap;
            CdPanel("PfSay", rx, sy, rw, say);
            CdName("WHAT KIND OF DRIVER", cx, sy - 8f, cw);
            var (word, why) = DriverFile.Kind(S);
            EvLine(word, 38, cx, sy - 34f, cw, 46f, f.races < DriverFile.Known ? EvSilver : word.StartsWith("CLEAN") ? MenuKit.Good : word.StartsWith("HARD") ? MenuKit.Accent : MenuKit.Bad, TextAnchor.MiddleLeft, true);
            CdPara(body, why + (f.late ? ". COUNTED " + PfSince(f) : ""), cx, sy - 84f, cw, Color.white, 20);
        }

        static string PfMiles(float mi) => mi < 0.05f ? "0" : mi < 10f ? DriverFile.One(mi) : Mathf.RoundToInt(mi).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

        // =================== racing ===================

        void PfRacing(DriverFile f, float top, float h)
        {
            var mine = S.clubs.FindAll(c => c != null && c.member && Clubs.ById(c.id) != null);
            float row = CdTight ? 34f : 40f, ph = 44f + Mathf.Max(1, Mathf.Min(mine.Count, 4)) * row + 8f, card = Mathf.Min((h - ph - 2f * CdGap) / 2f, 190f);
            int won = S.streetRacesWon, all = S.streetRacesTotal, open = 0;
            for (int i = 0; i < TrackCatalog.Count; i++) if (TrackCatalog.Offered(i)) open++;
            int held = 0, records = 0;
            if (TrackRecords.On)
                foreach (var b in S.recBoards)
                {
                    if (b == null) continue;
                    string id = TrackRecords.TrackOf(b.key); int cls = TrackRecords.ClassIn(b.key);
                    if (!TrackRecords.HasBoard(id)) continue;
                    var month = TrackRecords.Board(S, id, cls);
                    if (month.Count > 0 && month[0].player) held++;
                    var rec = TrackRecords.Record(S, id, cls);
                    if (rec != null && rec.player) records++;
                }
            string list = "\u2013", listUnder = "NOT ON THE LIST YET";
            if (S.blInvited)
            {
                int rank = Blacklist.PlayerRank(S); var board = Blacklist.Board(S);
                if (rank >= 1 && rank <= board.Count) { list = "#" + rank; int bw = board[rank - 1].wins, bl = board[rank - 1].losses; listUnder = bw + bl == 0 ? "OF " + board.Count + ", NO CHALLENGE YET" : "OF " + board.Count + ", " + bw + " WON, " + bl + " LOST"; }
            }
            float y = PfGrid(top, card, 4,
                ("RACES", all.ToString(), f.quits > 0 ? f.quits + " NOT FINISHED" : "", null),
                ("WINS", won.ToString(), all > 0 ? Mathf.RoundToInt(100f * won / all) + " % OF THEM" : "", null),
                ("PODIUMS", Mathf.Max(f.podiums, won).ToString(), "WINS INCLUDED", null),
                ("BLACKLIST", list, listUnder, null),
                ("TRACKS RACED", f.tracks.Count.ToString(), "OF " + open + (f.late ? ", " + PfSince(f) : ""), null),
                ("MONTHLY RECORDS", held.ToString(), records == 0 ? "NO TRACK RECORD YET" : records == 1 ? "AND ONE TRACK RECORD" : "AND " + records + " TRACK RECORDS", held > 0 ? RecGold : (Color?)null),
                ("HITS PER RACE", f.races > 0 ? DriverFile.One(f.caused / (float)f.races) : "\u2013", f.races > 0 ? f.clean + " OF " + f.races + " RACES CLEAN" : f.late ? "COUNTED " + PfSince(f) : "NO RACE YET", null),
                ("TOP SPEED", f.topMph >= 1f ? Mathf.RoundToInt(SpeedUnits.FromKmh(f.topMph / 0.621371f)) + " " + SpeedUnits.Suffix.Trim() : "\u2013", f.topMph >= 1f ? Shown.Of(f.topCar).ToUpperInvariant() : f.late ? "COUNTED " + PfSince(f) : "NO RACE YET", null));

            // ---- his clubs ----
            float room = y - (top - h);
            CdPanel("PfClubs", ColL, y, ColW, room);
            CdName("CAR CLUBS", ColL + 16f, y - 8f, ColW * 0.5f);
            float ry = y - 40f;
            if (mine.Count == 0)
                EvLine("In no club yet. They look at you when you turn up at their meets with the right car.", 22, ColL + 16f, ry, ColW - 32f, row, EvSilver, TextAnchor.MiddleLeft, false);
            for (int i = 0; i < mine.Count && ry - row >= top - h - 1f; i++, ry -= row)
            {
                var c = Clubs.ById(mine[i].id); var board = Clubs.Board(S, c);
                int rank = Clubs.PlayerRank(S, c), roads = S.clubRoads.FindAll(q => q != null && q.club == c.id).Count;
                CdGlyph(body, "people", ColL + 16f, ry - (row - 26f) * 0.5f, 26f, MenuKit.Accent);
                float cw = ColW - 32f;
                EvLine(c.name, 24, ColL + 56f, ry, cw * 0.36f, row, Color.white, TextAnchor.MiddleLeft, true);
                EvLine(rank >= 1 ? "YOU ARE #" + rank + " OF " + board.Count : "NOT RANKED YET", 22, ColL + 56f + cw * 0.38f, ry, cw * 0.26f, row, Color.white, TextAnchor.MiddleLeft, true);
                EvLine(roads == 0 ? "holds no road" : roads == 1 ? "holds one road" : "holds " + roads + " roads", 20, ColR - 16f - cw * 0.28f, ry, cw * 0.28f, row, EvSilver, TextAnchor.MiddleRight, false);
            }
        }

        // =================== cars ===================

        void PfCars(DriverFile f, float top, float h)
        {
            float foot = CdTight ? 152f : 214f, card = Mathf.Min((h - foot - 2f * CdGap) / 2f, 170f);
            int salvage = S.cars.FindAll(c => c != null && c.title == CrashFates.TitleSalvage).Count, owed = 0;
            foreach (var l in S.carLoans) if (l != null) owed += l.monthlyPayment;
            float y = PfGrid(top, card, 4,
                ("MILES DRIVEN", PfMiles(f.miles), f.late ? PfSince(f) : "ALL OF THEM", null),
                ("IN THE GARAGE", S.cars.Count.ToString(), S.cars.Count == 1 ? "CAR" : "CARS", null),
                ("BOUGHT", f.bought.ToString(), f.bought == 0 ? "" : "THE FIRST ON " + f.When("car"), null),
                ("SOLD", f.sold.ToString(), f.junked > 0 ? "AND " + f.junked + " TO THE YARD" : "", null),
                ("TOTALED", f.totaled.ToString(), f.totaled == 0 ? "KNOCK ON WOOD" : f.kept > 0 ? f.kept + " KEPT, SALVAGE TITLE" : "", f.totaled > 0 ? MenuKit.Bad : (Color?)null),
                ("SALVAGE TITLES", salvage.ToString(), "IN THE GARAGE NOW", null),
                ("CAR LOANS", S.carLoans.Count.ToString(), S.carLoans.Count == 0 ? "ALL PAID FOR" : MenuKit.Money(owed) + " A MONTH", null),
                ("CARS DRIVEN", f.cars.Count.ToString(), f.late ? PfSince(f) : "", null));

            // ---- his favorite: the car driven the farthest, else the one with the keys ----
            float room = y - (top - h);
            CdPanel("PfFavorite", ColL, y, ColW, room);
            var fav = f.Favorite(); var car = fav != null ? S.FindCar(fav.id) : S.ActiveCar;
            var spec = car != null ? CarCatalog.Get(car) : fav != null ? CarCatalog.Get(fav.spec) : null;
            float pw = Mathf.Min((room - 20f) * 1.9f, ColW * 0.40f), x = ColL + 10f + pw + 20f, w = ColR - 16f - x;
            CarPortrait(body, car, spec, ColL + 10f, y - 10f, pw, room - 20f, new Color(0.17f, 0.17f, 0.18f, 1f));
            CdName(fav != null ? "FAVORITE CAR" : "THE CAR WITH THE KEYS", x, y - 10f, w);
            string name = fav != null ? fav.name : car != null ? car.displayName : "NO CAR";
            float ly = y - 36f;
            EvLine(Shown.Of(name).ToUpperInvariant(), 32, x, ly, w, 42f, Color.white, TextAnchor.MiddleLeft, true);
            ly -= 44f;
            if (fav != null)
            {
                EvLine(PfMiles(fav.miles) + " miles, " + (fav.races == 1 ? "one race, " : fav.races + " races, ") + (fav.wins == 1 ? "one win" : fav.wins + " wins") + (car == null ? ", gone since" : ""), 22, x, ly, w, 30f, EvSilver, TextAnchor.MiddleLeft, false);
                ly -= 34f;
            }
            string likes = DriverFile.Likes(S);
            if (likes.Length > 0 && ly - 30f > top - h)
            {
                float a = Mathf.Min(EvTextW("LIKES", 20, true) * EvSq + 16f, w * 0.3f);
                EvLine("LIKES", 20, x, ly, a, 32f, MenuKit.Accent, TextAnchor.MiddleLeft, true);
                EvLine(likes, 24, x + a, ly, w - a, 32f, Color.white, TextAnchor.MiddleLeft, true);
            }
        }

        // =================== trophies ===================

        void PfTrophies(DriverFile f, float top, float h)
        {
            float lw = Mathf.Floor(ColW * 0.55f), rx = ColL + lw + CdGap, rw = ColW - lw - CdGap;
            const float M = 16f;
            // ---- the events he raced, the newest first ----
            CdPanel("PfEvents", ColL, top, lw, h);
            CdName("EVENTS", ColL + M, top - 8f, lw * 0.5f);
            var cups = new List<DriverCup>(f.cups);
            cups.Sort((a, b) => b.day.CompareTo(a.day));
            int swept = cups.FindAll(DriverFile.Swept).Count, firsts = 0;
            foreach (var c in cups) firsts += c.places.FindAll(p => p == 1).Count;
            if (cups.Count > 0) EvLine(firsts + (firsts == 1 ? " race won, " : " races won, ") + swept + (swept == 1 ? " event won outright" : " events won outright"), 20, ColL + lw * 0.42f, top - 8f, lw * 0.58f - M, 26f, EvSilver, TextAnchor.MiddleRight, false);
            float y = top - 42f, row = CdTight ? 60f : 66f;
            if (cups.Count == 0)
            {
                CdGlyph(body, "trophy", ColL + lw * 0.5f - 50f, top - h * 0.5f + 80f, 100f, new Color(0.30f, 0.30f, 0.32f, 1f));
                EvLine("The shelf is empty. The calendar has the events you can sign up for.", 22, ColL + M, top - h * 0.5f - 30f, lw - 2f * M, 32f, EvSilver, TextAnchor.MiddleCenter, false);
            }
            int fit = Mathf.FloorToInt((h - 50f) / row);
            for (int i = 0; i < cups.Count && i < fit; i++, y -= row)
            {
                if (i == fit - 1 && cups.Count > fit) { EvLine("and " + (cups.Count - i) + " more from before", 22, ColL + M, y, lw - 2f * M, row, EvSilver, TextAnchor.MiddleLeft, false); break; }
                var c = cups[i]; int best = DriverFile.Best(c); bool all = DriverFile.Swept(c);
                CdPanel("PfCup_" + i, ColL + 8f, y, lw - 16f, row - 6f, all ? RecGoldBg : CdPressBg);
                Color metal = best == 1 ? RecGold : best == 2 ? new Color(0.80f, 0.82f, 0.86f, 1f) : best == 3 ? new Color(0.80f, 0.55f, 0.34f, 1f) : new Color(0.42f, 0.42f, 0.44f, 1f);
                CdGlyph(body, best >= 1 && best <= 3 ? "trophy" : "flag", ColL + 20f, y - (row - 6f - 40f) * 0.5f, 40f, metal);
                float px = ColL + 72f, bits = lw - 72f - 24f, half = (row - 10f) * 0.5f;
                string places = "";
                foreach (int p in c.places) places += (places.Length > 0 ? "   " : "") + (p > 0 ? RaceLedger.Place(p) : "\u2013");
                float vw = Mathf.Min(bits * 0.5f, EvTextW(places, 26, true) * EvSq + 6f);
                EvLine(c.name.ToUpperInvariant(), 24, px, y - 2f, bits - vw - 10f, half, Color.white, TextAnchor.MiddleLeft, true);
                EvLine(LifeRules.LogDate(c.day) + (all ? "  \u00b7  EVERY RACE WON" : ""), 20, px, y - 2f - half, bits - vw - 10f, half, all ? RecGold : EvSilver, TextAnchor.MiddleLeft, false);
                EvLine(places, 26, px + bits - vw, y, vw, row - 6f, best == 1 ? RecGold : Color.white, TextAnchor.MiddleRight, true);
            }

            // ---- the firsts ----
            CdPanel("PfFirsts", rx, top, rw, h);
            CdName("THE FIRST TIME", rx + M, top - 8f, rw - 2f * M);
            var list = new[] { ("race", "RACE"), ("podium", "PODIUM"), ("win", "WIN"), ("cup", "EVENT WON OUTRIGHT"), ("car", "CAR BOUGHT"), ("club", "IN A CAR CLUB"), ("list", "PLACE TAKEN ON THE BLACKLIST"), ("record", "TRACK RECORD"), ("magazine", "IN A MAGAZINE") };
            float fr = Mathf.Min((h - 48f) / list.Length, 52f), fy = top - 42f;
            foreach (var (id, what) in list)
            {
                string when = f.When(id); bool has = when.Length > 0;
                CdGlyph(body, has ? "check" : "clock", rx + M, fy - (fr - 24f) * 0.5f, 24f, has ? MenuKit.Good : new Color(0.42f, 0.42f, 0.44f, 1f));
                EvLine(what, 22, rx + M + 36f, fy, rw - 2f * M - 36f - 96f, fr, has ? Color.white : new Color(0.64f, 0.64f, 0.66f, 1f), TextAnchor.MiddleLeft, has);
                EvLine(has ? when : "NOT YET", 20, rx + rw - M - 92f, fy, 92f, fr, has ? MenuKit.Accent : new Color(0.64f, 0.64f, 0.66f, 1f), TextAnchor.MiddleRight, has);
                fy -= fr;
            }
        }
    }
}
