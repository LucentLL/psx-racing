using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>THE DRAG STRIP IS SHUT IN THE RAIN (dragrain-1230): the rule, the next dry block and its words. Nothing here renders.</summary>
    public static partial class LifeSimSelfTest
    {
        static void TestDragRain()
        {
            WeatherNow W(PrecipKind p, float water = 0f, float snow = 0f, ShowerKind showers = ShowerKind.None) => new WeatherNow { precip = p, precipRate = p == PrecipKind.None ? 0f : 0.7f, showers = showers, road = new DeckState { tempC = 15f, water = water, snow = snow } };
            Check(DragWeather.Of(W(PrecipKind.None)) == DragWeather.Shut.No && DragWeather.Of(W(PrecipKind.None, 0.45f)) == DragWeather.Shut.No, "the drag strip runs on a dry and on a damp track");
            Check(DragWeather.Of(W(PrecipKind.Rain, 0.9f)) == DragWeather.Shut.Rain && DragWeather.Of(W(PrecipKind.None, 0.9f)) == DragWeather.Shut.Wet && DragWeather.Of(W(PrecipKind.Snow)) == DragWeather.Shut.Snow && DragWeather.Of(W(PrecipKind.None, 0f, 1f)) == DragWeather.Shut.Snow,
                  "it is shut in rain, on a wet track, in snow and on snow");
            Check(DragWeather.Of(W(PrecipKind.Rain, 0f, 0f, ShowerKind.Passing)) == DragWeather.Shut.No && DragWeather.Of(W(PrecipKind.Rain, 0f, 0f, ShowerKind.Storm)) == DragWeather.Shut.Rain, "showers that pass shut it only while they are over it, a storm does");
            int first = LifeRules.NewGameDay, shut = 0, all = 0, wrong = 0, none = 0, longest = 0; string long1 = "";
            for (int d = first; d < first + 365; d++) for (int s = 0; s < LifeRules.SlotNames.Length; s++)
            {
                all++; int h = TimeOfDay.ForSlot(s, d); if (DragWeather.At(d, h) == DragWeather.Shut.No) continue; shut++;
                if (!DragWeather.Next(d, s, out int nd, out int ns)) { none++; continue; }
                bool dry = false; foreach (int x in TimeOfDay.HoursIn(ns)) if (DragWeather.At(nd, x) == DragWeather.Shut.No) dry = true;
                if (!dry || Duty.Ord(nd, ns) <= Duty.Ord(d, s)) wrong++; string w = DragWeather.NextWords(d, s); if (w == null) wrong++; else if (w.Length > longest) { longest = w.Length; long1 = w; }
            }
            Check(shut > all / 50 && shut < all / 4, "a year shuts it now and then, not all the time", shut + " of " + all + " blocks");
            Check(wrong == 0 && none == 0, "every shut block names a later one that is dry", wrong + " wrong, " + none + " without, the longest words \"" + long1 + "\"");
            Check(DragWeather.NextWords(0, 1) == null, "without a calendar there is no next block to name");

            // the way home from a visit: a block of the day, but none when the rain ended it before his first run
            for (int free = 0; free < 2; free++)
            {
                var st = EvCareer(CarCatalog.All[0]); st.day = first + 3; st.slotIndex = 1; int money = st.money, at = Duty.Ord(st.day, st.slotIndex);
                RaceHandoff.ClearAll(); RaceHandoff.FromLifeSim = RaceHandoff.FreeRoam = RaceHandoff.ResultReady = true; RaceHandoff.CarId = st.activeCar; RaceHandoff.FreeRoamPlace = "CHARLOTTE"; RaceHandoff.DragSeat = DragVisit.InLine; RaceHandoff.DragFree = free == 1;
                string told = LifeRules.ApplyRaceResult(st) ?? "";
                Check(Duty.Ord(st.day, st.slotIndex) - at == (free == 1 ? 0 : 1) && st.money == money && told.Contains(free == 1 ? "closed by the weather" : "test and tune") && !RaceHandoff.DragFree,
                      free == 1 ? "a visit to the strip that the rain ended before a run costs no block and no money" : "a visit to the strip is a block of the day, as before", Duty.Ord(st.day, st.slotIndex) - at + " blocks, " + told);
                RaceHandoff.ClearAll();
            }
        }
    }
}
