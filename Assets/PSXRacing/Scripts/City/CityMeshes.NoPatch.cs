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
        // (r: the piece is taken by itself, the land joined to the point no farther off than r meters - it hangs on to other land, or has no room for
        // an island's core, so the islands' pass never came to it; 0: the islands' pass finds it. hole: only this quadrilateral, counterclockwise
        // round the point, and all of it whatever the pavement's own list says - a sheet that is on the list and lies a foot or more too low.)
        static readonly (float x, float z, byte what, float r, float[] hole)[] npAt =
        {
            (-13995.4f, 717.5f, NpPave, 8f, new[] { -1.2f, 3.1f, -0.4f, -7.0f, 0.2f, -7.0f, 1.4f, 3.1f }),   // West Boulevard's west end: a wedge 50 ft long, 3 ft deep (the photo is older than the road: by the map)
            (11711.0f, 268.1f, NpPave, 3.5f, new[] { -1.7f, -0.1f, -0.2f, -1.8f, 1.6f, 0f, -0.2f, 1.65f }),   // Lawyers Road at Lebanon Road: a concrete square 11 in too low
            (14301.3f, -11205.9f, NpIsland, 5f, null),  // Independence Boulevard at Indian Trail: the tip in front of the center wall
            (7126.6f, -2447.3f, NpPave, 6f, null),      // East Independence Boulevard at Village Lake Drive: the same, but the crosswalk runs over it
            (15468.2f, 4037.5f, NpIsland, 0f, null),    // Albemarle Road: the median behind the stop line
            (779.8f, 10138.1f, NpIsland, 5f, null),     // North Graham Street at Jeff Adams Drive: the median's nose
            (10126.4f, 14251.4f, NpPave, 8f, null),     // University City Boulevard: beside the right-turn lane
            (-6663.0f, 4438.0f, NpPave, 5f, null),      // Wilkinson Boulevard at Ashley Road
            (-2617.0f, 5153.0f, NpPave, 0f, null),      // North Graham Street, uptown
            (16408.0f, -13412.0f, NpPave, 3f, null),    // Independence Boulevard near the Union County line
            (-2278.0f, 16797.0f, NpPave, 0f, null),     // Lakeview Road at Statesville Road
            (-1796.0f, 5916.0f, NpPave, 0f, null),      // North Graham Street at NC Music Factory Boulevard
            (-3424.0f, 25215.0f, NpPave, 2.5f, null),   // Statesville Road
            (13608.0f, 25666.0f, NpPave, 0f, null),     // George W Liles Parkway
        };
        /// <summary>What the list says about the land these cells make (0: nothing).</summary>
        static byte NpFor(List<int> cells, int N, Vector2 lo)
        {
            if (!NoPatchOn) return 0; Vector2 hi = lo + Vector2.one * (N * CiCell);
            foreach (var q in npAt) { if (q.r > 0f || q.x < lo.x || q.x > hi.x || q.z < lo.y || q.z > hi.y) continue; foreach (int k in cells) { float dx = lo.x + (k % N + 0.5f) * CiCell - q.x, dz = lo.y + (k / N + 0.5f) * CiCell - q.z; if (dx * dx + dz * dz < 1f) return q.what; } }
            return 0;
        }
        /// <summary>The land these cells make is one the list takes by itself, all of it.</summary>
        static bool NpOwn(List<int> cells, int N, Vector2 lo)
        {
            if (!NoPatchOn) return false; Vector2 hi = lo + Vector2.one * (N * CiCell);
            foreach (var q in npAt)
            {
                if (q.r <= 0f || q.x < lo.x || q.x > hi.x || q.z < lo.y || q.z > hi.y) continue; bool at = false, all = true;
                foreach (int k in cells) { float dx = lo.x + (k % N + 0.5f) * CiCell - q.x, dz = lo.y + (k / N + 0.5f) * CiCell - q.z, d = dx * dx + dz * dz; at |= d < 2.25f; if (d > q.r * q.r) { all = false; break; } }
                if (at && all) return true;
            }
            return false;
        }
        /// <summary>The pieces the list takes by themselves, as far as they reach into this tile.</summary>
        static void NpSolve(CityMap map, Trims trims, Vector2 min, Vector2 max)
        {
            for (int e = 0; e < npAt.Length; e++)
            {
                var q = npAt[e]; float w = q.r + 2f; if (q.r <= 0f || q.x + w < min.x || q.x - w > max.x || q.z + w < min.y || q.z - w > max.y) continue;
                long key = long.MinValue + e; if (!ciDone.TryGetValue(key, out var I)) ciDone[key] = I = NpMake(map, trims, q.x, q.z, q.what, q.r, q.hole);
                if (I != null && I.hi.x > min.x - 2f && I.lo.x < max.x + 2f && I.hi.y > min.y - 2f && I.lo.y < max.y + 2f) ciNow.Add(I);
            }
        }
        static CiIsland NpMake(CityMap map, Trims trims, float x, float z, byte what, float r, float[] hole)
        {
            float pad = CiTipM + 3f; int ox = Mathf.FloorToInt((x - r - pad) / CiCell), oz = Mathf.FloorToInt((z - r - pad) / CiCell), N = Mathf.CeilToInt(2f * (r + pad) / CiCell); var lo = new Vector2(ox, oz) * CiCell; var road = new bool[N * N]; if (CiRaster(map, trims, road, N, ox, oz, CiCell) == 0) return null;
            var at = new Vector2(x, z); Vector2 Mid(int k) => new Vector2(lo.x + (k % N + 0.5f) * CiCell, lo.y + (k / N + 0.5f) * CiCell);
            var only = hole != null ? new bool[N * N] : null; if (hole != null) for (int k = 0; k < road.Length; k++) { var p = Mid(k); bool inn = true; int n = hole.Length / 2; for (int c = 0; c < n && inn; c++) { var a = at + new Vector2(hole[2 * c], hole[2 * c + 1]); int d = (c + 1) % n; var b = at + new Vector2(hole[2 * d], hole[2 * d + 1]); inn = Cross2(b - a, p - a) >= 0f; } if (inn) { road[k] = false; only[k] = true; } }
            int seed = -1; float best = 2.25f; for (int k = 0; k < road.Length; k++) { if (road[k] || (only != null && !only[k])) continue; float d = (Mid(k) - at).sqrMagnitude; if (d < best) { best = d; seed = k; } }
            void Say(string s) { if (MsTrace != null) MsTrace(string.Format(System.Globalization.CultureInfo.InvariantCulture, "nopatch ({0:0.0},{1:0.0}): {2}", x, z, s)); }
            if (seed < 0) { Say("no land here by the pavement's list"); return null; }
            var comp = new int[N * N]; var raw = CiFlood(seed, N, comp, 1, k => !road[k] && (only != null ? only[k] : (Mid(k) - at).sqrMagnitude <= r * r), N * N, float.MaxValue, null); if (raw == null || raw.Count < 3) { Say("too little land"); return null; }
            CiIsland I = null; if (what == NpIsland)
            {
                var toRoad = CiDist(road, N); float nose = CiNoseM / CiCell; var core = new List<int>(); foreach (int k in raw) if (toRoad[k] >= nose) core.Add(k);
                if (core.Count > 0) I = CiMake(map, core, road, toRoad, N, lo, true); if (I != null && I.p != null) NpIslands++;
            }
            if (I == null) { I = NpSheet(map, raw, N, lo, Say); if (I != null) NpPaved++; } Say($"{raw.Count * CiCell * CiCell:0.0} m2, {(I == null ? "not made" : I.p != null ? "an island" : "paved")}"); return I;
        }
        /// <summary>The asphalt over a listed piece (CiBlade's, without its question for a railway: each place was looked at).</summary>
        static CiIsland NpSheet(CityMap map, List<int> raw, int N, Vector2 lo, System.Action<string> say)
        {
            var set = new bool[N * N]; foreach (int k in raw) set[k] = true; var line = CiContour(CiDist(set, N), 0.5f / CiCell, N, lo); if (line == null) { say("no line round it"); return null; }
            var ring = CiThin(line, 0.06f); var t = new List<int>(); if (!CiEars(ring, t)) { ring = CiThin(line, 0.2f); t.Clear(); if (!CiEars(ring, t)) { say("its line crosses itself"); return null; } }
            // (in the middle of a junction the pavement all round is the junction's own: the first of its streets)
            int own = CiOwner(map, ring); if (own < 0) foreach (var q in ring) { MsNear(q.x, q.y, q.x, q.y); foreach (int i in msCand) if (msPieces[i].own < 0) foreach (int ai in map.nodeEdges[-1 - msPieces[i].own]) if (own < 0 || (map.edges[own].link && !map.edges[ai].link) || (map.edges[own].link == map.edges[ai].link && ai < own)) own = ai; }
            var I = new CiIsland { rim = CiLevel(ring, 0f), edge = own }; if (I.rim == null || own < 0) { say(I.rim == null ? "no pavement beside it" : "no street beside it"); return null; } I.rimTri = t.ToArray(); CiBox(I); return I;
        }
    }
}
