using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE DRAG EVENTS ON HIS PAGES (dragevent-1230, Events.Drag.cs): the way out to the strip in the block of one, and the words that are theirs
    /// where a road race says "race 1 of 2".
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>What the calendar's cell says of it.</summary>
        const string DragBlockWord = "DRAG STRIP";

        /// <summary>"RACE 1 OF 2"; at the strip where he stands: "8 CARS, 3 ROUNDS", then "SEMIFINAL".</summary>
        static string DragStands(EventDef ev, EventEntry entry, int race) => ev.drag && entry != null && entry.dragWon > 0 ? DragLadder.RoundWord(entry.dragWon) : Events.RaceWord(ev, race);

        /// <summary>To the strip for the event of this block: set down in its line, or (byRoad) from home with the way there on the round map.</summary>
        void StartDragEvent(Events.Due d, bool byRoad)
        {
            if (!DragVisit.InMenu || Events.VenueOf(d.ev, d.race) < 0) { Toast("the strip is not in this build"); return; }
            string wrong = Events.CarRefusal(d.ev, S.ActiveCar, d.entry); if (wrong != null) { Toast("WRONG CAR - " + wrong); return; }
            if (S.ActiveCar != null && S.ActiveCar.fuel <= 1f) { Toast("tank is dry — you are not driving anywhere"); return; }
            int hour = Events.HourFor(d.ev, d.entry.edition, d.race); var shut = DragWeather.At(S.day, hour);
            if (shut != DragWeather.Shut.No) { Toast("the strip is closed: " + DragWeather.Word(shut).ToLowerInvariant() + ". your entry is paid back at the end of the block"); return; }   // (only a weather set by hand: the calendar's rain has moved the day)
            if (AskTime("THE DRAGS", "RACE ANYWAY", () => StartDragEvent(d, byRoad), "race", attending: SkipAsk.Event)) return;
            StartFreeRoam(() =>
            {
                RaceHandoff.TimeOfDayIndex = hour; DragVisit.Ask(DragVisit.InLine, byRoad); if (byRoad) return;   // (who drives there himself is signed in at the gate: DragMeet.Arrive)
                Events.Begin(S, d); RaceHandoff.DragEvent = d.entry.Key;
            });
        }

        /// <summary>To the strip for his club's drag night (Clubs.Strip.cs): set down in its line, or (byRoad) from home with the way there on the round map.</summary>
        void StartClubNight(ClubDef c, bool byRoad)
        {
            if (!CarIsHere()) return; if (c == null || !Clubs.RacesDueNow(S).Contains(c)) { Rebuild(); return; }
            if (!DragVisit.InMenu) { Toast("the strip is not in this build"); return; } string wrong = Clubs.RaceCarRefusal(S, c); if (wrong != null) { Toast(wrong); return; }
            if (S.ActiveCar.fuel <= 1f) { Toast("tank is dry — you are not driving anywhere"); return; }
            if (AskTime("THE STRIP", "RACE ANYWAY", () => StartClubNight(c, byRoad), "race", attending: SkipAsk.ClubRace + ":" + c.id)) return;
            StartFreeRoam(() => { RaceHandoff.TimeOfDayIndex = RaceHour(); DragVisit.Ask(DragVisit.InLine, byRoad); if (!byRoad) RaceHandoff.DragClub = c.id; });   // (signed in there: DragNight.Take, or ComeBy at the gate)
        }
        /// <summary>What the club does there this week, for its cards.</summary>
        static string NightWords(ClubDef c, int day) => Clubs.NightMatch(c, day) ? "FIVE PAIRS, ONE OF THEM IS YOURS" : "PICK WHOM YOU RUN, THREE RUNS";

        /// <summary>How a day at the strip goes, where the page of a road race has the maps of its roads.</summary>
        void DragWords(EventDef ev, float px, ref float y, float w, float room)
        {
            string[] says =
            {
                "THREE ROUNDS, TWO CARS AT A TIME", "Same tree for both. The first car at the line goes on, the other one is out.",
                "WHO MEETS WHOM", "The ladder goes by what the cars can run: the quickest meets the slowest, and the two quickest only meet in the final.",
                "A RED LIGHT LOSES", "Leave before green and the round is gone, however slow the other car is.",
                "NO RUNS IN RAIN", "A day that will be wet is moved to its rain date before you sign up.",
            };
            float top = y; const float Row = 30f;
            for (int i = 0; i + 1 < says.Length && top - y + 2f * Row <= room; i += 2)
            {
                EvLine(says[i], 20, px + 4f, y, w - 8f, Row, EvSilver, TextAnchor.MiddleLeft, true, null, 0.86f); y -= Row - 4f;
                EvLine(says[i + 1], 20, px + 4f, y, w - 8f, Row, Color.white, TextAnchor.MiddleLeft, false, null, 0.86f); y -= Row + 4f;
            }
        }
    }
}
