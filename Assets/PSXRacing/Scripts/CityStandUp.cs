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
        public static readonly bool CookOnceStandard = true, ReadOnceStandard = true, SmallStepsStandard = false, FarRoomStandard = false, FarStreamStandard = false;

        static bool Pick(string name, bool standard)
        {
            string e = System.Environment.GetEnvironmentVariable(name);
            return e == "1" || e != "0" && standard;
        }

        /// <summary>A TILE'S COLLIDERS ARE COOKED ONCE, NOT THREE TIMES. Unity hands a new MeshCollider the mesh its object
        /// draws and cooks it at once, on the main thread, and again when the cooking options are set. A tile's drawn
        /// buildings and their collider are two meshes, and only the collider is cooked ahead by a worker: the drawn ones
        /// were cooked twice inside the tile's frame and thrown away. Where nothing is cooked ahead (a race's course, a
        /// tile under a car) the ground and the roads were cooked twice as well. On: the collider is put together on an
        /// object that is switched off (CityWorld.CookCollider) and cooks once at most. The same mesh, layer, options and
        /// hits stand afterwards. PSX_COOKONCE=1 / 0, LAB "cookonce".</summary>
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
        /// of twice as large in a frame of the drive each time the view outgrows them (9 to 21 ms a time: the owner's
        /// Independence Sprint on PC143 had two after the start). A race knows its road, so its room is the number below;
        /// a free roam and a parking deck grow as before. PSX_FARROOM=1 / 0, LAB "farroom".</summary>
        public static bool FarRoom = Pick("PSX_FARROOM", FarRoomStandard);
        /// <summary>What each race's road needs at most, vertices and indices: every square in range built, both directions, two
        /// laps. COUNTED, not guessed: Editor/FarRoomCheck.cs makes the far city and drives the roads (the owner's log names
        /// 890,803 vertices at the start of "independence", the count 890,855), and fails when a number here is too small or a
        /// race is missing. To be run again whenever the far buildings change.</summary>
        public static readonly (string route, int verts, int indices)[] FarNeeds =
        {
            ("uptown", 979543, 1427007), ("tryon", 1068383, 1550091), ("independence", 1134965, 1646781),
            ("c1", 808789, 1181883), ("c2", 903958, 1319208), ("c7", 158240, 244464),
            ("d1", 790413, 1156887), ("d3", 128985, 194385), ("h6", 431835, 630081),
            ("h7", 126984, 196956), ("i485west", 16639, 25473), ("x1", 827152, 1210620),
        };
        /// <summary>The room for the race that is loading: its need and a tenth (a car may leave its road). False: grow as needed.
        /// Not on a phone, which shows fewer far buildings.</summary>
        public static bool FarRoomNow(out int verts, out int indices)
        {
            verts = indices = 0;
            if (!FarRoom || !UnityEngine.Application.isPlaying || !PlatformProfile.PC || UnityEngine.Application.isMobilePlatform) return false;
            var mode = UnityEngine.Object.FindAnyObjectByType<City.CityMode>(UnityEngine.FindObjectsInactive.Include);
            string route = mode != null ? CheckpointFile.FileId(mode.routeId) : null;
            if (string.IsNullOrEmpty(route)) return false;
            foreach (var n in FarNeeds) if (n.route == route) { verts = n.verts + n.verts / 10; indices = n.indices + n.indices / 10; return true; }
            return false;
        }

        /// <summary>THE FAR BUILDINGS GO TO THE CARD PART BY PART, in the frame that writes each part, instead of the whole
        /// mesh in the one frame that first draws it: about 10 ms longer, some 25 times a minute, while he drives through
        /// Uptown (CityFarMesh). Off until the card has shown the same picture and the shorter frames. PSX_FARSTREAM=1 / 0, LAB "farstream".</summary>
        public static bool FarStream = Pick("PSX_FARSTREAM", FarStreamStandard);
    }
}
