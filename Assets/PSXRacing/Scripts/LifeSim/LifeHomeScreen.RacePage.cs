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
            string tag = booked ? "ON THE CALENDAR  ·  " + LifeRules.SlotNames[bookedNow.slot] : "BOOK A RACE";
            CdName(tag, tx, y, tw * 0.6f);
            int tier = LifeRules.StreetTier(S.streetRep).idx;
            CdPill(body, "WIN " + MenuKit.Money(LifeRules.WinPrize[tier]), tx + tw, y, StGoodBg);
            y -= 28f;
            EvLine(t.name, 30, tx, y, tw, 36f, Color.white);
            y -= 36f;
            string trafficWords = TrafficWords(t, traffic);
            string whose = Clubs.HeldLine(S, venue);   // (clubs152)
            EvLine((whose != null ? whose + "  ·  " : "") + VenueNumbers(t).ToUpperInvariant() + "  ·  " + LifeRules.StreetTier(S.streetRep).name + " TIER" +
                   (booked ? "  ·  " + TimeOfDay.Label(hour) : "") + (booked && trafficWords.Length > 0 ? "  ·  " + trafficWords : ""),
                20, tx, y, tw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
            y -= 30f;

            // ---- what can still be picked ----
            const float G = 8f;
            float cell = (tw - 3f * G) / 4f, wide = cell, bh = CdTight ? 46f : 64f;
            if (!booked)
            {
                float half = (cell - 6f) * 0.5f;
                MenuKit.Button(body, "<", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(tx, half), y), new Vector2(half, bh), () => StepTrack(-1), 22).gameObject.name = "Btn_<  VENUE";
                MenuKit.Button(body, ">", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(tx + half + 6f, half), y), new Vector2(half, bh), () => StepTrack(1), 22).gameObject.name = "Btn_VENUE  >";
                StepperButton("TIME", "TIME", TimeOfDay.Label(hour), tx + cell + G, y, wide, bh,
                    () => { raceHourPick = TimeOfDay.StepHour(S.slotIndex, hour); Rebuild(); });
                TrafficStepper(t, traffic, tx + 2f * (cell + G), y, wide, bh, v => raceTrafficPick = v);
                bool can = !racedToday && LifeRules.CanBookAt(S, S.day, S.slotIndex);
                MenuKit.Button(body, "WRITE IT IN", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(tx + 3f * (cell + G), wide), y), new Vector2(wide, bh),
                    can ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        S.trackIndex = venue;
                        LifeRules.Book(S, S.day, S.slotIndex, venue, false, hour, carry);
                        LifeSimManager.Save(); Rebuild();
                        Toast("on the calendar for this block");
                    }) : null, 18, can ? GoBg : MenuKit.BtnBgDisabled);
            }
            else
            {
                var br = bookedNow;
                TrafficStepper(t, traffic, tx, y, 2f * cell + G, bh, v => { LifeRules.SetBookingTraffic(br, v); LifeSimManager.Save(); });
                MenuKit.Button(body, "CANCEL THIS RACE", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(tx + 2f * (cell + G), 2f * cell + G), y),
                    new Vector2(2f * cell + G, bh), () =>
                    {
                        LifeRules.Unbook(S, S.day);
                        LifeSimManager.Save(); Rebuild();
                        Toast("off the calendar");
                    }, 18);
            }
            y -= bh + 10f;

            // ---- the same road alone, for the board (v35) ----
            RecordsStrip(t, tx, ref y, tw, CdTight ? 40f : 46f);

            // ---- what the block brings: weather, and what this car should know ----
            var fc = Seasons.At(S.day, hour, t.id);
            WeatherTiles(fc, tx, ref y, tw);
            var say = new List<(string, Color)>();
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
                EvLine(more ? "+ " + (say.Count - i) + " MORE  -  SEE " + GarageWordTab : say[i].Item1, 20, tx, y, tw, 24f, more ? MenuKit.Bad : say[i].Item2,
                    TextAnchor.MiddleLeft, true, null, 0.86f);
                if (more) break;
                y -= 26f;
            }
            RoadWords(t, tx, y, tw, foot);

            y = CdFloor + NowCardH(ColW);
            NowCard(RaceNow(t, venue, booked, hour, carry, racedToday), ColL, ref y, ColW);
        }

        /// <summary>An event's race due in this block, at home: the event's own page (its NOW card has the car and the way
        /// there), and the club race it clashes with, if one does.</summary>
        void BuildHouseEventRace(Events.Due d)
        {
            float y = CdTight ? -8f : -12f;
            var club = Clubs.RaceDueNow(S);
            EvEventPage(d.ev, ColL, ref y, ColW, BodyH - 8f - (club != null ? 78f : 0f));
            if (club != null)
                ClashRow(ColL, y, ColW, "CLUB RACE NOW TOO: THE ONE YOU DO NOT RUN IS A MISS",
                    "RUN THE " + club.shortName + " RACE", () => { evOverClubOrd = -1; Rebuild(); });
        }

        /// <summary>The sky, the road and the bridges at that hour, as three tiles with an icon each.</summary>
        void WeatherTiles(WeatherNow w, float left, ref float y, float width)
        {
            const float G = 8f;
            float h = CdTight ? 58f : 84f, cw = (width - 2f * G) / 3f, d = CdTight ? 38f : 52f, top = y;
            string sky = w.fog ? "fog" : w.precip == PrecipKind.Snow ? "snow" : w.sky == SkyKind.Storm ? "storm" : w.precip == PrecipKind.Rain ? "rain"
                       : w.sky == SkyKind.Clear ? "sun" : w.sky == SkyKind.PartlyCloudy ? "partly" : "cloud";
            void Tile(int i, string icon, string value, string under, Color ink)
            {
                float x = left + i * (cw + G);
                CdPanel("Weather_" + icon, x, top, cw, h);
                CdGlyph(null, icon, x + 10f, top - (h - d) * 0.5f, d, ink == Color.white ? MenuKit.Accent : ink);
                float cy = top - (h - 54f) * 0.5f, tx = x + d + 20f, tw = cw - d - 28f;
                EvLine(value, 24, tx, cy, tw, 30f, ink);
                EvLine(under, 20, tx, cy - 30f, tw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
            }
            Color Deck(string word) => word == "DRY" ? Color.white : word == "ICE" || word == "SNOW" || word == "FROST" || word == "SLUSH" ? MenuKit.Bad : MeetInk;
            string road = Seasons.RoadWord(w.road), bridge = Seasons.RoadWord(w.bridge, true);
            Tile(0, sky, "AIR " + Seasons.Temp(w.airC), Seasons.SkyLine(w), Color.white);
            Tile(1, "road", road, "ROAD " + Seasons.Temp(w.road.tempC), Deck(road));
            Tile(2, "bridge", bridge, "BRIDGES " + Seasons.Temp(w.bridge.tempC), Deck(bridge));
            y -= h + 10f;
        }

        /// <summary>The words about the road (they end on its map's credit), where the page has the room for all of them.</summary>
        void RoadWords(TrackCatalog.TrackDef t, float x, float y, float w, float foot)
        {
            if (string.IsNullOrEmpty(t.blurb)) return;
            string words = SpeedUnits.Prose(t.blurb);
            int lines = Mathf.CeilToInt(EvTextW(words, 20, false) * 1.06f / w);
            if (y - lines * 24f > foot - 4f) CdPara(null, words, x, y, w, MenuKit.Dim);
        }

        /// <summary>"AFTERNOON 4:10 PM": the block, and the light's own word only where it is another ("EVENING DUSK 7:20 PM").</summary>
        string BlockAndHour() { string h = TimeOfDay.Label(RaceHour()), b = LifeRules.SlotNames[S.slotIndex]; return h.StartsWith(b) ? h : b + " " + h; }

        /// <summary>The club's race due in this block, at home.</summary>
        void BuildHouseClubRace(ClubDef c)
        {
            var t = TrackCatalog.At(Clubs.RaceVenue(S, c, S.day));
            var opp = Clubs.RaceOpponent(S, c, S.day);
            var match = Clubs.IsFixtureWeek(S.day) ? Clubs.MatchOf(S, c, S.day) : null;
            RaceMapColumn(t, out float y, out float tx, out float tw, out float foot);
            CdName(c.shortName + (match != null ? " CLUB MATCH VS " + Clubs.ById(match.other).shortName : t.strip ? " CLUB NIGHT" : " CLUB RACE") + "  ·  " + BlockAndHour(), tx, y, tw * 0.68f);
            CdPill(body, "WIN " + MenuKit.Money(Clubs.PurseFor(c, S.day)), tx + tw, y, StGoodBg);
            y -= 28f;
            EvLine(t.name, 30, tx, y, tw, 36f, Color.white);
            y -= 36f;
            EvLine(match != null ? MatchStake(match) : t.strip ? NightWords(c, S.day) : VenueNumbers(t).ToUpperInvariant() + "  ·  ONE ON ONE  ·  BEAT THEM, TAKE THEIR SPOT",
                20, tx, y, tw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
            y -= 34f;
            // the driver to beat, or the match
            if (match != null) y -= MatchCard(match, tx, y, tw, CdTight ? 110f : 156f) + 8f;
            else
            {
            float oh = CdTight ? 62f : 84f, oy = y - (oh - 54f) * 0.5f;
            CdPanel("Opponent", tx, y, tw, oh);
            CdIcon(null, "flag", tx + 12f, y - (oh - 48f) * 0.5f, 48f, new Color(0.20f, 0.20f, 0.21f, 1f), MenuKit.Accent);
            EvLine("#" + opp.rank + " " + opp.alias + (opp.club != null ? "  ·  " + opp.club.shortName : ""), 26, tx + 74f, oy, tw - 88f, 30f, MenuKit.Good);
            EvLine(opp.spec != null ? opp.spec.name : "NOBODY TURNED UP", 20, tx + 74f, oy - 30f, tw - 88f, 24f, Color.white, TextAnchor.MiddleLeft, false);
            y -= oh + 8f;
            }
            // two things in one block: run one, the other is a miss
            var due = Clubs.RacesDueNow(S);
            var other = due.Find(o => o != c);
            var ev = Events.DueNow(S);
            if (!CdTight || (other == null && !ev.Valid)) WeatherTiles(Seasons.At(S.day, RaceHour(), t.id), tx, ref y, tw);
            if (other != null)
                ClashRow(tx, y, tw, "TWO CLUB RACES NOW: THE ONE YOU DO NOT RUN IS A STRIKE IN THAT CLUB",
                    "RUN THE " + other.shortName + " RACE INSTEAD", () => { clubRacePick = other.id; Rebuild(); });
            else if (ev.Valid)
                ClashRow(tx, y, tw, "YOU SIGNED UP FOR THE " + ev.ev.name + " IN THIS BLOCK TOO: THE ONE YOU DO NOT RUN IS A MISS",
                    "RUN THE " + ev.ev.shortName + " RACE INSTEAD", () => { evOverClubOrd = Duty.NowOrd(S); Rebuild(); });
            else
                CdPara(null, "REQUIRED: miss it, or show up in a car the club does not take, and it is a strike.", tx, y, tw, MenuKit.Dim);
            y = CdFloor + NowCardH(ColW);
            NowCard(ClubRaceNow(c, t, opp), ColL, ref y, ColW);
        }
    }
}
