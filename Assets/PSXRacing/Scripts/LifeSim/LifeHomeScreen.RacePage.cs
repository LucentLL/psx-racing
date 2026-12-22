using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// MENUS-1222: the race page AT HOME, on one screen: the road from above, its facts and what can still be picked,
    /// and under them the NOW card with the car and the way out (GO TO THE RACE / DRIVE THERE). It was a planner that
    /// ended in "DRIVE out and the line at the end of the street starts it" - the player had to back out and find DRIVE
    /// (owner 12-22, slide 18). At the line itself the page is as it was (BuildPreRace, BuildClubPreRace: START).
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The road from above on the left, as tall as the page leaves over the now card; returns the column
        /// beside it.</summary>
        void RaceMapColumn(TrackCatalog.TrackDef t, out float top, out float tx, out float tw, out float foot)
        {
            top = CdTop;
            foot = CdFloor + NowCardH(ColW) + CdGap;
            float map = Mathf.Clamp(top - foot, 180f, Mathf.Min(360f, ColW * 0.32f));
            RouteMap.Build(body, t, new Vector2(0.5f, 1f), new Vector2(ColL, top), map);
            tx = ColL + map + 18f;
            tw = ColW - map - 18f;
        }

        void BuildHouseRace(int venue, RaceBooking bookedNow)
        {
            bool booked = bookedNow != null;
            var t = TrackCatalog.At(venue);
            bool racedToday = LifeRules.RacedToday(S);
            int hour = PreRaceHour(), traffic = PreRaceTraffic();
            int carry = TrafficLevels.VenueHasTraffic(t) ? traffic : -1;
            RaceMapColumn(t, out float y, out float tx, out float tw, out float foot);

            // ---- which road, what it pays ----
            string tag = booked ? "IN THE DIARY  ·  " + LifeRules.SlotNames[bookedNow.slot] : "BOOK A RACE";
            CdName(tag, tx, y, tw * 0.6f);
            int tier = LifeRules.StreetTier(S.streetRep).idx;
            CdPill(body, "WIN " + MenuKit.Money(LifeRules.WinPrize[tier]), tx + tw, y, StGoodBg);
            y -= 28f;
            EvLine(t.name, 30, tx, y, tw, 36f, Color.white);
            y -= 36f;
            string trafficWords = TrafficWords(t, traffic);
            EvLine(VenueNumbers(t).ToUpperInvariant() + "  ·  " + LifeRules.StreetTier(S.streetRep).name + " TIER" +
                   (booked ? "  ·  " + TimeOfDay.Label(hour) : "") + (booked && trafficWords.Length > 0 ? "  ·  " + trafficWords : ""),
                20, tx, y, tw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
            y -= 30f;

            // ---- what can still be picked ----
            const float G = 8f;
            float cell = (tw - 3f * G) / 4f, wide = cell;
            if (!booked)
            {
                float half = (cell - 6f) * 0.5f;
                MenuKit.Button(body, "<", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(tx, half), y), new Vector2(half, 46f), () => StepTrack(-1), 22).gameObject.name = "Btn_<  VENUE";
                MenuKit.Button(body, ">", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(tx + half + 6f, half), y), new Vector2(half, 46f), () => StepTrack(1), 22).gameObject.name = "Btn_VENUE  >";
                StepperButton("TIME", "TIME", TimeOfDay.Label(hour), tx + cell + G, y, wide, 46f,
                    () => { raceHourPick = TimeOfDay.StepHour(S.slotIndex, hour); Rebuild(); });
                TrafficStepper(t, traffic, tx + 2f * (cell + G), y, wide, 46f, v => raceTrafficPick = v);
                bool can = !racedToday && LifeRules.CanBookAt(S, S.day, S.slotIndex);
                MenuKit.Button(body, "WRITE IT IN", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(tx + 3f * (cell + G), wide), y), new Vector2(wide, 46f),
                    can ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        S.trackIndex = venue;
                        LifeRules.Book(S, S.day, S.slotIndex, venue, false, hour, carry);
                        LifeSimManager.Save(); Rebuild();
                        Toast("in the diary for this block");
                    }) : null, 18, can ? GoBg : MenuKit.BtnBgDisabled);
            }
            else
            {
                var br = bookedNow;
                TrafficStepper(t, traffic, tx, y, 2f * cell + G, 46f, v => { LifeRules.SetBookingTraffic(br, v); LifeSimManager.Save(); });
                MenuKit.Button(body, "CANCEL THIS RACE", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(tx + 2f * (cell + G), 2f * cell + G), y),
                    new Vector2(2f * cell + G, 46f), () =>
                    {
                        LifeRules.Unbook(S, S.day);
                        LifeSimManager.Save(); Rebuild();
                        Toast("struck out of the diary");
                    }, 18);
            }
            y -= 54f;

            // ---- the words about the road (they end on its map credit, so they come first) ----
            if (!string.IsNullOrEmpty(t.blurb)) y -= CdPara(null, t.blurb, tx, y, tw, MenuKit.Dim) + 6f;

            // ---- what the block brings: weather, and what this car should know ----
            var fc = Seasons.At(S.day, hour, t.id);
            var say = new List<(string, Color)> { ("WEATHER  " + Seasons.SkyLine(fc) + "  ·  " + Seasons.TempLine(fc), Color.white) };
            var car = S.ActiveCar;
            if (car != null)
            {
                float need = LifeRules.RequiredFuelPct(t, car);
                if (car.fuel <= need)
                    say.Add((t.hasFuelStop ? "NOT ENOUGH FUEL TO REACH THE PUMPS" : t.drag ? "A STRIP HAS NO PUMPS: FILL UP FIRST" : "NO SERVICES OUT THERE: FILL UP FIRST", MenuKit.Bad));
                else if (car.fuel <= LifeRules.RaceFuelBurnPct(t.RaceMeters, car))
                    say.Add(("BURNS MORE THAN THE TANK HOLDS: PLAN A STOP AT THE PUMPS", MenuKit.Accent));
                string heat = CoolingModel.PreRaceWarning(car, fc.airC);
                if (heat != null) say.Add((heat, MenuKit.Accent));
                foreach (var f in FaultView.KnownList(car)) say.Add(("!  " + f.label, MenuKit.Bad));
            }
            for (int i = 0; i < say.Count; i++)
            {
                bool more = i + 1 < say.Count && y - 26f - 24f < foot;
                if (y - 24f < foot - 2f) break;
                EvLine(more ? "+ " + (say.Count - i) + " MORE  -  SEE MY CARS" : say[i].Item1, 20, tx, y, tw, 24f, more ? MenuKit.Bad : say[i].Item2,
                    TextAnchor.MiddleLeft, i > 0, null, 0.86f);
                if (more) break;
                y -= 26f;
            }

            y = foot - CdGap;
            y = CdFloor + NowCardH(ColW);
            NowCard(RaceNow(t, venue, booked, hour, carry, racedToday), ColL, ref y, ColW);
        }

        /// <summary>The club's race due in this block, at home.</summary>
        void BuildHouseClubRace(ClubDef c)
        {
            var t = TrackCatalog.At(Clubs.RaceVenue(c, S.day));
            var opp = Clubs.RaceOpponent(S, c, S.day);
            bool fixture = Clubs.IsFixtureWeek(S.day);
            RaceMapColumn(t, out float y, out float tx, out float tw, out float foot);
            CdName(c.shortName + (fixture ? " CLUB FIXTURE" : " CLUB RACE") + "  ·  " + LifeRules.SlotNames[S.slotIndex] + " " + TimeOfDay.Label(RaceHour()), tx, y, tw * 0.68f);
            CdPill(body, "WIN " + MenuKit.Money(Clubs.PurseFor(S.day)), tx + tw, y, StGoodBg);
            y -= 28f;
            EvLine(t.name, 30, tx, y, tw, 36f, Color.white);
            y -= 36f;
            EvLine(VenueNumbers(t).ToUpperInvariant() + "  ·  ONE ON ONE  ·  " + (fixture ? "A POINT FOR THE CLUB" : "BEAT THEM, TAKE THEIR SPOT"),
                20, tx, y, tw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
            y -= 34f;
            // the driver to beat
            CdPanel("Opponent", tx, y, tw, 62f);
            CdIcon(null, "flag", tx + 10f, y - 9f, 44f, new Color(0.20f, 0.20f, 0.21f, 1f), MenuKit.Accent);
            EvLine("#" + opp.rank + " " + opp.alias + (fixture && opp.club != null ? "  ·  " + opp.club.shortName : ""), 24, tx + 66f, y - 4f, tw - 80f, 28f, MenuKit.Good);
            EvLine(opp.spec != null ? opp.spec.name : "NOBODY TURNED UP", 20, tx + 66f, y - 32f, tw - 80f, 24f, Color.white, TextAnchor.MiddleLeft, false);
            y -= 70f;
            // two things in one block: run one, the other is a miss
            var due = Clubs.RacesDueNow(S);
            var other = due.Find(o => o != c);
            var ev = Events.DueNow(S);
            if (other != null)
                ClashRow(tx, y, tw, "TWO CLUB RACES NOW: THE ONE YOU DO NOT RUN IS A STRIKE IN THAT CLUB",
                    "RUN THE " + other.shortName + " RACE INSTEAD", () => { clubRacePick = other.id; Rebuild(); });
            else if (ev.Valid)
                ClashRow(tx, y, tw, "YOU SIGNED UP FOR THE " + ev.ev.name + " IN THIS BLOCK TOO: THE ONE YOU DO NOT RUN IS A MISS",
                    "RUN THE " + ev.ev.shortName + " RACE INSTEAD", () => { evOverClubOrd = Duty.NowOrd(S); Rebuild(); });
            else
                CdPara(null, "REQUIRED: miss it, or turn up in a car the club does not take, and it is a strike.", tx, y, tw, MenuKit.Dim);
            y = CdFloor + NowCardH(ColW);
            NowCard(ClubRaceNow(c, t, opp), ColL, ref y, ColW);
        }
    }
}
