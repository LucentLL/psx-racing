namespace PSXRacing
{
    /// <summary>
    /// A TILE OF THE CITY COMES IN: what its one frame does not have to do (perf3-1225, 12-25; the owner on PC140: "Charlotte
    /// FPS bogged occasionally"). The switches live here, outside Scripts/City, so that a default can change without a new
    /// city bake; the city's code only reads them. The tiles themselves are the same either way.
    /// The names may not begin with PSX_CITY_: the tile cache takes such a switch for one of the generator's and leaves the
    /// bake aside (CityTileCache.Settings).
    /// </summary>
    public static class CityStandUp
    {
        /// <summary>What each is when nobody says otherwise, and the default of its LAB row.</summary>
        public static readonly bool CookOnceStandard = true, ReadOnceStandard = true, SmallStepsStandard = false, FarRoomStandard = false;

        static bool Pick(string name, bool standard)
        {
            string e = System.Environment.GetEnvironmentVariable(name);
            return e == "1" || e != "0" && standard;
        }

        /// <summary>THE BUILDINGS' COLLIDER IS COOKED ONCE. The tile's drawn buildings and their collider are two meshes; a
        /// worker cooks the collider ahead. But the drawn mesh was put on the object first, and Unity hands a new
        /// MeshCollider the mesh its object draws: it cooked the drawn buildings on the main thread, inside the frame, and
        /// threw them away for the collider one line later (CityWorld.Attach). On: the collider goes on first. The same
        /// collider, mesh, layer and options stand afterwards. PSX_COOKONCE=1 / 0, LAB "cookonce".</summary>
        public static bool CookOnce = Pick("PSX_COOKONCE", CookOnceStandard);

        /// <summary>THE TOWERS' ROOF LIGHTS READ A TILE ONCE. When a tile comes in, every tower on it looks for its roof
        /// lights' places in the tile's buildings, and each copied the whole mesh for it. On: one copy for all of them
        /// (CityBeacons.ProbeTower); the same triangles in the same order. PSX_ROOFREADONCE=1 / 0, LAB "roofreadonce".</summary>
        public static bool ReadOnce = Pick("PSX_ROOFREADONCE", ReadOnceStandard);

        /// <summary>A TILE COMES IN IN SMALLER STEPS while he drives. Its meshes (up to fourteen) are made a share of a frame
        /// at a time instead of all in one, and the far buildings' own step never falls on a frame that made or stood a
        /// tile. The tile comes a frame or two later, far outside the near fade; a tile under a car is finished at once,
        /// and nothing changes behind a loading screen. Off until measured. PSX_SMALLSTEPS=1 / 0, LAB "smallsteps".</summary>
        public static bool SmallSteps = Pick("PSX_SMALLSTEPS", SmallStepsStandard);
        /// <summary>A frame's share of the mesh making, ms: the mesh that passes it is the frame's last.</summary>
        public static double MakeMs = 1.2;
        /// <summary>The far buildings wait at most this many frames in a row.</summary>
        public static int FarWaitFrames = 6;

        /// <summary>THE FAR BUILDINGS' BUFFERS ARE MADE ONCE, at the load, as large as the city's fullest view needs, instead
        /// of twice as large in a frame of the drive each time the view outgrows them (9 to 19 ms a time). Off until the
        /// numbers below are measured: "[CityProxies] ... room for" in the log names them. PSX_FARROOM=1 / 0, LAB "farroom".</summary>
        public static bool FarRoom = Pick("PSX_FARROOM", FarRoomStandard);
        /// <summary>The room, vertices and indices (rounded up to a power of two). NOT MEASURED YET.</summary>
        public static int FarRoomVerts = 1 << 19, FarRoomIndices = 1 << 20;
    }
}
