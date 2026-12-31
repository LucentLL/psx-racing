using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE ENFORCED WEEK's pages (v23): the JOB page with the week's shifts,
    /// the CLUB page (the clubs, or the player's club board), and the club
    /// race's pre-race page. The calendar's words for shifts, meets and club
    /// races live in BlockLines with everything else a block can say.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>Set by the "racenow" hop when the player reaches the line
        /// for the club race in a car the club does not take; toasted once.</summary>
        string clubWrongCar;
        bool confirmLeaveClub;


        /// <summary>A label/value row whose value has the width it needs and is
        /// fitted to it - the shared Row() gives a value 200 units, and
        /// "AFTERNOON + EVENING" in bold capitals is wider than that.</summary>
        void DutyRow(string label, string value, ref float y, Color? ink = null)
        {
            float lw = ColW * 0.36f, vx = ColL + ColW * 0.38f, vw = ColW * 0.62f;
            MenuKit.FitOneLine(MenuKit.Label(body, label, MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Dim, lw, height: 28f), lw);
            MenuKit.FitOneLine(MenuKit.Label(body, value, MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(vx, y), TextAnchor.MiddleLeft, ink ?? Color.white, vw, height: 28f, bold: true), vw);
            y -= 32f;
        }

        void Paragraph(string text, ref float y, Color? ink = null)
        {
            MenuKit.Para(body, text, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y - 2f),
                out float h, TextAnchor.UpperLeft, ink ?? MenuKit.Dim, ColW);
            y -= h + 10f;
        }

        /// <summary>One shift's state for the JOB page.</summary>
        (string, Color) ShiftStatus(int day, int startSlot)
        {
            var rec = Duty.RecordFor(S, day, startSlot, Duty.KindShift);
            if (rec != null) return rec.IsMiss ? ("MISSED", MenuKit.Bad) : rec.outcome == Duty.Medical ? ("MEDICAL", MenuKit.Dim) : rec.outcome == Duty.DayOff ? ("DAY OFF", MenuKit.Dim) : ("WORKED", MenuKit.Good);
            if (S.laidOff) return ("LAID OFF", MenuKit.Dim);
            if (Duty.Ord(day, startSlot) < S.jobFrom || Duty.Ord(day, startSlot) < S.dutyFrom)
                return ("BEFORE THE SCHEDULE", MenuKit.Dim);
            int end = Duty.Ord(day, startSlot + WorkSchedule.SpanFrom(startSlot));
            int now = Duty.NowOrd(S);
            if (Duty.Ord(day, startSlot) <= now && now < end)
                return (S.workedToday ? "WORKING" : "NOW - CLOCK ON", MenuKit.Accent);
            return ("DUE", Color.white);
        }

        // =================== THE CLUBS ===================
        /// <summary>The club page's club, by id; empty = the list of clubs.</summary>
        string clubView = "";
        /// <summary>When two of the player's club races fall in one block, the
        /// one the pre-race page is running (the other is the clash's miss).</summary>
        static string clubRacePick = "";   // (static: DRIVE THERE carries it down the street to the line's page)

        /// <summary>The other clubs whose meet or race falls in the same block
        /// as this club's, in words; null when none does.</summary>
        static string ClashLine(ClubDef c)
        {
            var bits = new System.Collections.Generic.List<string>();
            foreach (var o in Clubs.All)
            {
                if (o == c) continue;
                if (o.meetCol == c.meetCol && o.meetSlot == c.meetSlot) bits.Add(o.shortName + " MEET (" + c.MeetWhen + ")");
                if (o.raceCol == c.meetCol && o.raceSlot == c.meetSlot) bits.Add(o.shortName + " RACE (" + c.MeetWhen + ")");
                if (o.meetCol == c.raceCol && o.meetSlot == c.raceSlot) bits.Add(o.shortName + " MEET (" + c.RaceWhen + ")");
                if (o.raceCol == c.raceCol && o.raceSlot == c.raceSlot) bits.Add(o.shortName + " RACE (" + c.RaceWhen + ")");
            }
            return bits.Count == 0 ? null : "CONFLICTS WITH " + string.Join(", ", bits.ToArray());
        }

        /// <summary>"JAPANESE-BUILT CARS", "1999 MODELS", "ANY CAR".</summary>
        static string RuleCars(ClubDef c) =>
            c.elite || c.rule.EndsWith("MODELS") ? c.rule : c.rule + " CARS";

        int NextClubRaceDay(ClubDef c)
        {
            for (int d = S.day; d < S.day + 8; d++)
                if (c.RaceOn(d) && (d > S.day || S.slotIndex <= c.raceSlot)) return d;
            return S.day + 7;
        }

        // =================== the club race's pre-race page ===================
        /// <summary>The club race the pre-race page is about: the one picked
        /// when two are due at once, else the first.</summary>
        ClubDef DueRaceClub()
        {
            var due = Clubs.RacesDueNow(S);
            if (due.Count == 0) return null;
            var pick = due.Find(c => c.id == clubRacePick);
            return pick ?? due[0];
        }

        /// <summary>
        /// The pre-race page when a club race is DUE in this block: the club's
        /// road, the opponent and the purse are the club's, not the player's to
        /// pick. From the house it is a reminder (DRIVE out, the line starts
        /// it); from the line it is START. Still the one launcher.
        /// </summary>
        void BuildClubPreRace()
        {
            var c = DueRaceClub();
            var due = Clubs.RacesDueNow(S);
            int venue = Clubs.RaceVenue(S, c, S.day);
            var t = TrackCatalog.At(venue);
            if (!raceFromLine) { BuildHouseClubRace(c); return; }   // MENUS-1222: at home, GO TO THE RACE / DRIVE THERE
            var opp = Clubs.RaceOpponent(S, c, S.day);
            var match = Clubs.IsFixtureWeek(S.day) ? Clubs.MatchOf(S, c, S.day) : null;
            bool fixture = match != null;

            float y = -14f;
            PageHeader(ref y, c.shortName + (fixture ? " CLUB MATCH" : " CLUB RACE"));
            float vw = Mathf.Min(ColW, 760f);
            float vx = -vw * 0.5f;
            float mapSize = Mathf.Clamp(vw * 0.31f, 180f, 236f);
            RouteMap.Build(body, t, new Vector2(0.5f, 1f), new Vector2(vx, y), mapSize);
            float top = y;
            float tx = vx + mapSize + 14f, tw = vw - mapSize - 14f;
            // Every line WRAPS in the column beside the map: venue and car
            // names are long, and no text may clip.
            float ly = y;
            void Line(string s, Color ink, int size = MenuKit.Tiny)
            {
                MenuKit.Para(body, s, size, new Vector2(0.5f, 1f), new Vector2(tx, ly - 1f), out float h,
                    TextAnchor.UpperLeft, ink, tw);
                ly -= h + 4f;
            }
            Line(t.name, MenuKit.Accent, 22);
            Line(t.strip ? NightWords(c, S.day) : VenueNumbers(t), Color.white);
            Line(c.name + "  ·  " + BlockAndHour(), MenuKit.Accent);
            bool four = match != null && match.form == Clubs.FormTeam;   // (four of them, on the card below)
            Line("VS " + (fixture && opp.club != null ? opp.club.shortName + (four ? "" : " ") : "") + (four ? "" : "#" + opp.rank + " " + opp.alias), MenuKit.Good);
            if (opp.spec != null && !four) Line(opp.spec.name, MenuKit.Dim);
            Line("WIN " + MenuKit.Money(Clubs.PurseFor(c, S.day)) + (t.strip || fixture ? "" : "  ·  ONE ON ONE"), Color.white);
            Line(fixture ? MatchStake(match) : "BEAT THEM, TAKE THEIR SPOT", Color.white);
            y = ly - 8f;
            y = Mathf.Min(y, top - mapSize - 10f);
            if (fixture) y -= MatchCard(match, vx, y, vw, 118f) + 10f;

            // TWO CLUB RACES AT ONCE: run one, and the other is a miss.
            if (due.Count > 1)
            {
                foreach (var other in due)
                {
                    if (other == c) continue;
                    var oc = other;
                    MenuKit.Button(body, "RUN THE " + other.shortName + " RACE INSTEAD", new Vector2(0.5f, 1f),
                        new Vector2(0f, y), new Vector2(Mathf.Min(vw, 520f), 44f),
                        () => { clubRacePick = oc.id; Rebuild(); }, 17);
                    y -= 50f;
                }
                MenuKit.Para(body, "CLASH - THE RACE YOU DO NOT RUN IS A STRIKE IN THAT CLUB",
                    MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(vx, y - 2f), out float ch, TextAnchor.UpperLeft,
                    MenuKit.Bad, vw);
                y -= ch + 8f;
            }

            EventInsteadButton(ref y, vw);   // v29: an event race signed up for this block too

            MenuKit.Rect(body, "Rule", new Vector2(0.5f, 1f), new Vector2(0f, 1f),
                new Vector2(vx, y), new Vector2(vw, 2f), MenuKit.Line);
            y -= 8f;

            var car = S.ActiveCar;
            string wrong = Clubs.RaceCarRefusal(S, c);
            MenuKit.Label(body, "THE CAR YOU DROVE OUT", MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(vx, y), TextAnchor.MiddleLeft, MenuKit.Dim, vw, height: 22f);
            y -= 24f;
            if (car != null) CarPickRow(ref y, vx, vw, car, true, wrong == null ? "QUALIFIES" : "WRONG CAR", null);
            y -= 6f;

            float bw = Mathf.Min(vw, 560f);
            bool carGone = CarWhere.Away(S, car);
            bool lowFuel = car != null && car.fuel <= LifeRules.RequiredFuelPct(t, car);
            string label = car == null ? "NO CAR TO RACE"
                : carGone ? "YOUR CAR IS AT " + CarWhere.ShopName(CarWhere.PlaceOf(S, car))
                : wrong != null ? wrong
                : lowFuel ? "LOW FUEL - FILL UP FIRST"
                : !opp.Valid || opp.spec == null ? "NOBODY TURNED UP"
                : "START  >>";
            bool can = car != null && !carGone && wrong == null && !lowFuel && opp.Valid && opp.spec != null;
            var club = c;
            MenuKit.Button(body, label, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(bw, 64f),
                can ? (UnityEngine.Events.UnityAction)(() => StartClubRace(club)) : null, 21,
                can ? RaceBg : MenuKit.BtnBgDisabled);
            y -= 70f;
        }

        /// <summary>A club race, launched from the line: one on one, the
        /// club's road, the block's own hour. Attendance is committed here.</summary>
        void StartClubRace(ClubDef c)
        {
            if (Clubs.AtStrip(c, S.day)) { StartClubNight(c, false); return; }
            if (!CarIsHere()) return;
            if (c == null || !Clubs.RacesDueNow(S).Contains(c)) { Rebuild(); return; }
            int venue = Clubs.RaceVenue(S, c, S.day);
            if (!VenueHere(venue)) return;
            var opp = Clubs.RaceOpponent(S, c, S.day);
            if (!opp.Valid || opp.spec == null) { Toast("nobody turned up to race"); return; }
            if (AskTime("THE RACE", "RACE ANYWAY", () => StartClubRace(c), "race", attending: SkipAsk.ClubRace + ":" + c.id)) return;

            driveUnpaid = false;
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.CarId = S.activeCar;
            RaceHandoff.CarSpecId = S.ActiveCar != null ? S.ActiveCar.specId : "";
            RaceHandoff.TrackIndex = venue;
            RaceHandoff.TimeOfDayIndex = RaceHour();
            RaceHandoff.TrafficLevel = -1;
            RaceHandoff.StartFuelPct = S.ActiveCar != null ? S.ActiveCar.fuel : 100f;
            RaceHandoff.PurseWin = Clubs.PurseFor(c, S.day);
            RaceHandoff.OpponentSpecIds = opp.spec.id;
            RaceHandoff.OpponentSkills = opp.skill.ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture);
            RaceHandoff.ClubRace = true;
            RaceHandoff.ClubOpponent = opp.alias;
            RaceHandoff.ClubRaceDay = S.day;
            RaceHandoff.ClubRaceClub = c.id;
            var match = Clubs.IsFixtureWeek(S.day) ? Clubs.MatchOf(S, c, S.day) : null;
            if (match != null) { Clubs.TakeStart(S, match); Clubs.FillMatch(match); }   // clubs152: the match is his, with these drivers
            // COMMITTED AT THE START LINE: attended, whatever happens next.
            Clubs.BeginRace(S, c);
            FillCarRequest();
            LifeSimManager.Save();
            SceneGate.Load(TrackCatalog.SceneIndex(venue));
        }
    }
}
