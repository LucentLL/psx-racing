using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  NO PATCH OF BARE GROUND IN A JUNCTION (MEDIANS-1225; the owner's slide 20, "grass appearing in road"). The islands' pass (CornerIslands)
    //  closes the land the pavement shuts in, but leaves it alone where more than half of its edge has no curb: between ramps that is a lawn
    //  or a gore, and right. Fifteen such pieces lie in the road itself, a lawn's color an inch to three feet deep in the middle of a
    //  signalised junction, all there since PC142 or longer. They are too different for one rule of width or area (a gore of 74 sq m beside
    //  one is right, 1 sq m in a turn is not), so each was read off the state's photo of 2023 and stands here with what lies there: asphalt, or a
    //  concrete island. A piece that is not there any more (another pass closed it) makes no difference.
    //  PSX_CITY_NOPATCH=1 on (OFF by default; OFF: the tiles as before).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool NoPatchOn = System.Environment.GetEnvironmentVariable("PSX_CITY_NOPATCH") == "1"; public static int NpPaved, NpIslands;
        const byte NpPave = 1, NpIsland = 2;
        static readonly (float x, float z, byte what)[] npAt =
        {
            (-13995.4f, 717.5f, NpPave),      // West Boulevard's west end: a wedge 50 ft long, 3 ft deep (the photo is older than the road: by the map)
            (11711.0f, 268.1f, NpPave),       // Lawyers Road at Lebanon Road: a concrete square 11 in too low
            (14301.3f, -11205.9f, NpIsland),  // Independence Boulevard at Indian Trail: the tip in front of the center wall
            (7126.6f, -2447.3f, NpIsland),    // East Independence Boulevard at Village Lake Drive: the same
            (15468.2f, 4037.5f, NpIsland),    // Albemarle Road: the median behind the stop line
            (779.8f, 10138.1f, NpIsland),     // North Graham Street at Jeff Adams Drive: the median's nose
            (10126.4f, 14251.4f, NpPave),     // University City Boulevard: beside the right-turn lane
            (-6663.0f, 4438.0f, NpPave),      // Wilkinson Boulevard at Ashley Road
            (-2617.0f, 5153.0f, NpPave),      // North Graham Street, uptown
            (16408.0f, -13412.0f, NpPave),    // Independence Boulevard near the Union County line
            (-2278.0f, 16797.0f, NpPave),     // Lakeview Road at Statesville Road
            (-1796.0f, 5916.0f, NpPave),      // North Graham Street at NC Music Factory Boulevard
            (-3424.0f, 25215.0f, NpPave),     // Statesville Road
            (13608.0f, 25666.0f, NpPave),     // George W Liles Parkway
        };
        /// <summary>What the list says about the land these cells make (0: nothing).</summary>
        static byte NpFor(List<int> cells, int N, Vector2 lo)
        {
            if (!NoPatchOn) return 0; Vector2 hi = lo + Vector2.one * (N * CiCell);
            foreach (var q in npAt) { if (q.x < lo.x || q.x > hi.x || q.z < lo.y || q.z > hi.y) continue; foreach (int k in cells) { float dx = lo.x + (k % N + 0.5f) * CiCell - q.x, dz = lo.y + (k / N + 0.5f) * CiCell - q.z; if (dx * dx + dz * dz < 1f) return q.what; } }
            return 0;
        }
    }
}
