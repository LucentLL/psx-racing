namespace PSXRacing
{
    /// <summary>
    /// THE RACE'S START BEHIND ITS LOADING SCREEN: the switches (12-24, his Uptown Loop stood 25.8 s there). They live here,
    /// outside Scripts/City, so that a default can change without a new city bake (the bake's fingerprint is that folder's);
    /// the city's code only reads them. Both off: everything as before 12-24.
    /// The names may not begin with PSX_CITY_: the tile cache takes such a switch for one of the generator's and leaves
    /// the bake aside (CityTileCache.Settings).
    /// </summary>
    public static class RaceStart
    {
        /// <summary>What each is when nobody says otherwise, and the default of its LAB row (World, at the next load):
        /// "racestartfar" and "racestartcook". On a phone both stay off: nothing was measured there.
        /// The far buildings ON (PC142; RaceStartCheck, his Uptown Loop): the three hidden views 9 s -> 0.6 s, and the city at
        /// the lift is the one the old start reached up to 3 s after it. The colliders OFF until measured on a quiet machine:
        /// less work for the main thread each time, but one start whose preload took longer by the clock.</summary>
        public static readonly bool FinishFarStandard = true, CookStandard = false;

        static bool Pick(string name, bool standard)
        {
            string e = System.Environment.GetEnvironmentVariable(name);
            return e == "1" || e != "0" && standard;
        }

        /// <summary>THE COURSE'S COLLIDERS ARE COOKED ON THE WORKERS TOO: the preload made each baked tile and left its
        /// colliders to the stand-up, on the main thread, one tile after another, as a tile under a car needs it. A course
        /// waits for all of its tiles: the read ones are made ahead and cooked on the workers while the ones before them
        /// stand up, in the same order (CityWorld.RunCourse). PSX_RACECOOK=1 / 0.</summary>
        public static bool CookOnWorkers = Pick("PSX_RACECOOK", CookStandard && PlatformProfile.PC);

        /// <summary>NOBODY SEES THE FAR BUILDINGS ARRIVE behind the opaque screen: his start stood 9 s in the three hidden
        /// views, each to its limit. In play they get 2 ms a frame, one swap of their mesh a second and half a second of
        /// fade, all counted in frames and seconds that a slow start has few of. While the screen is up: <see cref="FarMs"/>
        /// a frame, the swap at once, no fades (RaceFlow.HurryFar, HoldFades). PSX_RACECOVER=1 / 0.</summary>
        public static bool FinishFar = Pick("PSX_RACECOVER", FinishFarStandard && PlatformProfile.PC);

        /// <summary>The far buildings' share of a covered frame, ms.</summary>
        public static float FarMs = 120f;
        /// <summary>The course's share of a covered frame, ms (60 in every other loading frame): fewer frames of a world
        /// nobody sees, and the bar still moves several times a second.</summary>
        public static float CourseMs = 120f;
    }
}
