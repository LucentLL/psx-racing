namespace PSXRacing
{
    /// <summary>
    /// A REPLAY SHOWS THE DAMAGE AS IT CAME (owner, 2026-12-30, PC148B). The cars that keep a book with a ledger look at the
    /// replay's clock themselves (<see cref="DamageLook"/>); this hands it to the two that have none: the panels that flew off
    /// (<see cref="CrashDebris"/>) and the cars of the traffic (<see cref="CrashTraffic"/>). Off with LAB "replaydamage".
    /// </summary>
    public static class CrashReplay
    {
        static bool was;

        /// <summary>Every drawn frame of a replay (RaceReplay), and once when it is left.</summary>
        public static void Step()
        {
            bool on = RaceReplay.DriveClock(out float t) && DamageLook.ReplayInTime;
            if (!on && !was) return;
            was = on;
            CrashDebris.Clock(on, t);
            CrashTraffic.Clock(on && !TapePlayback.Active, t);      // (no traffic rides on a tape)
        }
    }
}
