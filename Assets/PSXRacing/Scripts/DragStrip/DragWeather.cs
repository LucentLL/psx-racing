using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// NO SANCTIONED RUNS IN THE RAIN (dragrain-1230; the owner, 2026-12-30: "drag racing (sanctioned) doesn't happen if its raining"). The strip is shut
    /// while rain or snow falls, and until its track is dry again: a wet, white or icy track is no track to run on. A damp one is dried and run on.
    /// The menus ask before he drives there (<see cref="At"/>, <see cref="Next"/>); on the grounds <see cref="DragRun"/> asks once a second (<see cref="Live"/>).
    ///
    /// Showers that pass (LAB "showers") shut it only while they are over it, and for as long as they leave the track wet.
    /// </summary>
    public static class DragWeather
    {
        public enum Shut : byte { No, Rain, Snow, Wet, Ice }

        /// <summary>What this weather does to the strip.</summary>
        public static Shut Of(in WeatherNow w)
        {
            if (w.precip == PrecipKind.Snow) return Shut.Snow;
            if (w.precip == PrecipKind.Rain && w.showers != ShowerKind.Passing && w.showers != ShowerKind.Near) return Shut.Rain;
            switch (WeatherLayers.RoadOf(w.road))
            {
                case SurfaceKind.Wet: return Shut.Wet;
                case SurfaceKind.Slush: case SurfaceKind.Snow: return Shut.Snow;
                case SurfaceKind.Ice: case SurfaceKind.Frost: return Shut.Ice;
                default: return Shut.No;
            }
        }
        /// <summary>The strip at an hour of a day of the calendar.</summary>
        public static Shut At(int day, int hour) => Of(Seasons.At(day, hour, "Charlotte"));
        /// <summary>The strip now, in the city that is loaded; at = its place, or null while he is nowhere near (showers are only worked out round him).</summary>
        public static Shut Live(Vector3? at)
        {
            var w = Seasons.Now; var s = Of(w); if (s != Shut.No || !at.HasValue || !ShowersDriver.Active) return s;
            return ShowersDriver.RainAt(at.Value) > 0.03f ? Shut.Rain : ShowersDriver.Water(w.road.water, at.Value) >= WeatherLayers.WetFrom ? Shut.Wet : Shut.No;
        }

        /// <summary>The next block of the calendar in which it runs, after this one. False: none in three weeks (or the weather was set by hand).</summary>
        public static bool Next(int day, int slot, out int onDay, out int inSlot)
        {
            onDay = day; inSlot = slot; if (day <= 0) return false;
            for (int d = day; d < day + 21; d++) for (int s = d == day ? slot + 1 : 0; s < LifeRules.SlotNames.Length; s++) foreach (int h in TimeOfDay.HoursIn(s)) if (At(d, h) == Shut.No) { onDay = d; inSlot = s; return true; }
            return false;
        }
        /// <summary>"TODAY, EVENING", "TOMORROW, NOON", "SAT JAN 9, MORNING"; null when none is in sight.</summary>
        public static string NextWords(int day, int slot, int hour = -1)
        {
            // (the evening has two hours: rain at sunset may have dried by dusk)
            if (day > 0 && hour >= 0) { var hs = TimeOfDay.HoursIn(slot); int at = System.Array.IndexOf(hs, hour); if (at >= 0) for (int i = at + 1; i < hs.Length; i++) if (At(day, hs[i]) == Shut.No) return "LATER THIS " + LifeRules.SlotNames[slot]; }
            if (!Next(day, slot, out int d, out int s)) return null;
            return (d == day ? "TODAY" : d == day + 1 ? "TOMORROW" : LifeRules.DateLabel(d).Replace(" " + LifeRules.YearText, "")) + ", " + LifeRules.SlotNames[s];
        }
        /// <summary>Which block of the day an hour of the sky is in.</summary>
        public static int SlotOf(int hour) { for (int s = 0; s < LifeRules.SlotNames.Length; s++) if (TimeOfDay.InSlot(hour, s)) return s; return 0; }

        /// <summary>Why, for a menu: "RAIN", "WET TRACK".</summary>
        public static string Word(Shut s) => s == Shut.Rain ? "RAIN" : s == Shut.Snow ? "SNOW" : s == Shut.Ice ? "ICE" : s == Shut.Wet ? "WET TRACK" : "";
        /// <summary>Why, on the bulbs of the line's sign: four letters are all it has.</summary>
        internal static string Bulbs(Shut s) => s == Shut.Rain ? "RAIN" : s == Shut.Snow ? "SNOW" : s == Shut.Ice ? "ICE" : s == Shut.Wet ? "WET" : "";
    }
}
