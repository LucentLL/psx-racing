using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// home=garage153: GARAGE as one room and the floor jack one buys, in the built game (PC153): the page from the career's home with its car (with PSX_TOUR_SAVE:
    /// his, from a copy of his save), picture, frame times; INSPECT on the frame rails without a jack, on its wheels, and up on the stands. The career is the tour's own.
    /// </summary>
    public partial class PerfTour
    {
        static bool PageSays(string words) => FindObjectsByType<UnityEngine.UI.Text>().Any(t => t.isActiveAndEnabled && t.text != null && t.text.Replace('\n', ' ').IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0);

        IEnumerator PageFrames(string what, float secs)
        {
            float top = 0f, sum = 0f; int n = 0; for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < secs;) { yield return null; float d = Time.unscaledDeltaTime * 1000f; top = Mathf.Max(top, d); sum += d; n++; }
            Say("GARAGE153 " + what + ": " + n + " frames, " + (sum / Mathf.Max(1, n)).ToString("0.0", SCI) + " ms each, the longest " + top.ToString("0", SCI) + " ms");
        }

        IEnumerator LookGarage153()
        {
            LookFree(); S.money = Mathf.Max(20000, S.money); var mine = S.ActiveCar; if (mine == null) throw new DeskStop("no car in this career");
            DeskCheck(!Toolbox.Owned(LifeRules.SeedNewGame("NEW", 25, 3), Toolbox.Jack), "a new career starts without jack and stands");
            if (HisSave) DeskCheck(Toolbox.Owned(S, Toolbox.Jack), "his career from before keeps them", string.Join(" ", S.tools));
            yield return DeskHome(); yield return DeskSecs(4f); yield return PageFrames("home page", 4f);
            yield return InspectFree("GARAGE opens", () => deskMenu.TourCar("garage", mine.id)); DeskShot("garage_1_names"); yield return DeskSecs(4f); DeskShot("garage_2_quiet"); PagesSay("garage", mine); yield return PageFrames("GARAGE", 5f);
            // without them: the sentence, and no time gone
            bool jack = S.tools.Remove(Toolbox.Jack), lift = S.tools.Remove(Toolbox.Lift); Toolbox.SetRaise(S, mine, Toolbox.Raise.Ground); int left = mine.benchLeft; string clock = LookClock;
            deskMenu.TourInspect(mine.id, Inspection.Comp.Body, "framerails", false); yield return DeskSecs(2f, 40); DeskShot("garage_3_rails_no_jack");
            DeskPress("Btn_INSPECT"); yield return DeskSecs(1f, 20); DeskShot("garage_4_rails_no_jack_pressed"); DeskCheck(PageSays("without raising the car") && mine.benchLeft == left && LookClock == clock, "no jack: the sentence, and no time gone", mine.benchLeft + " of " + left + ", " + LookClock);
            // with them: first on its wheels, then up
            S.tools.Add(Toolbox.Jack); deskMenu.TourInspect(mine.id, Inspection.Comp.Body, "framerails", false); yield return DeskSecs(2f, 40); DeskShot("garage_5_rails_on_wheels"); PagesSay("rails on wheels", mine);
            DeskPress("Btn_PUT IT ON STANDS"); yield return DeskSecs(2f, 40); DeskCheck(Toolbox.RaiseOf(S, mine) == Toolbox.Raise.Stands, "up on the stands"); DeskShot("garage_6_rails_on_stands");
            DeskPress("Btn_INSPECT"); yield return DeskSecs(2f, 40); DeskShot("garage_7_rails_inspected"); yield return PageFrames("INSPECT on stands", 4f); DeskCheck(mine.benchLeft != left || LookClock != clock, "up on them the look takes its time", mine.benchLeft + " of " + left + ", " + LookClock);
            deskMenu.TourCar("garage", mine.id); yield return DeskSecs(4f, 60); DeskShot("garage_8_room_after"); if (lift) S.tools.Add(Toolbox.Lift); if (!jack) Say("GARAGE153 this career had no jack");
            deskBad.RemoveAll(x => x.EndsWith("no camera to picture"));
        }

        /// <summary>A press, and the longest frame of the two seconds after it.</summary>
        IEnumerator InspectFree(string what, Action press)
        {
            float last = Time.realtimeSinceStartup, t0 = last, top = 0f; press(); float own = Time.realtimeSinceStartup - t0; while (Time.realtimeSinceStartup - t0 < 2f) { yield return null; float now = Time.realtimeSinceStartup; top = Mathf.Max(top, now - last); last = now; }
            Say("GARAGE153 " + what + ": the longest frame " + (top * 1000f).ToString("0", SCI) + " ms, the press itself " + (own * 1000f).ToString("0", SCI) + " ms");
        }
    }
}
