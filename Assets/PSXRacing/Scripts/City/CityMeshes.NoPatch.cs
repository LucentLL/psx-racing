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
    //  PSX_CITY_NOPATCH: on, 0 = off (the tiles as before).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool NoPatchOn = System.Environment.GetEnvironmentVariable("PSX_CITY_NOPATCH") != "0"; public static int NpPaved, NpIslands;
        const byte NpPave = 1, NpIsland = 2;
        // (r: the piece is taken by itself, the land joined to the point no farther off than r meters - it hangs on to other land, or has no room for
        // an island's core, so the islands' pass never came to it; 0: the islands' pass finds it. hole: exactly this outline,
        // counterclockwise round the point, read off the finished tile. y: its corners' heights, for where the pavement's own list knows no asphalt beside it.)
        static readonly (float x, float z, byte what, float r, float[] hole, float[] y)[] npAt =
        {
            (-13995.4f, 717.5f, NpPave, 11f, new[] { -0.45f, -10.5f, -0.15f, -10.5f, 2.18f, 5.03f, -1.79f, 5.69f }, null),   // West Boulevard's west end: a wedge 50 ft long, 3 ft deep (the photo is older than the road: by the map)
            (11711.0f, 268.1f, NpPave, 3.5f, LineModel.ReadLanesOn ? new[] { -2.66f, 0.12f, 0.39f, -2.78f, 2.07f, -0.92f, -0.79f, 2.2f } : new[] { -2.66f, 0.12f, 0.39f, -2.78f, 2.66f, -0.42f, -0.42f, 2.68f }, null),   // Lawyers Road at Lebanon Road: a concrete square 11 in too low
            (14301.3f, -11205.9f, NpIsland, 5f, null, null),  // Independence Boulevard at Indian Trail: the tip in front of the center wall
            (7126.6f, -2447.3f, NpPave, 6f, null, null),      // East Independence Boulevard at Village Lake Drive: the same, but the crosswalk runs over it
            (15468.2f, 4037.5f, NpIsland, 0f, null, null),    // Albemarle Road: the median behind the stop line
            (779.8f, 10138.1f, NpIsland, 5f, null, null),     // North Graham Street at Jeff Adams Drive: the median's nose
            (10126.4f, 14251.4f, NpPave, 8f, new[] { -4.25f, -4.55f, -3.9f, -4.56f, -1.92f, -3.25f, -0.32f, -2.05f, 1.26f, -0.31f, 1.92f, 0.75f, 2.72f, 2.2f, 3.2f, 4.55f, 1.0f, 2.85f, -0.85f, 0.3f }, null),     // University City Boulevard: beside the right-turn lane
            (-6663.0f, 4438.0f, NpPave, 5f, null, null),      // Wilkinson Boulevard at Ashley Road
            (-2617.0f, 5153.0f, NpPave, 0f, null, null),      // North Graham Street, uptown
            (16408.0f, -13412.0f, NpPave, 3f, null, null),    // Independence Boulevard near the Union County line
            (-2278.0f, 16797.0f, NpPave, 0f, null, null),     // Lakeview Road at Statesville Road
            (-1796.0f, 5916.0f, NpPave, 0f, null, null),      // North Graham Street at NC Music Factory Boulevard
            (-3424.0f, 25215.0f, NpPave, 2.5f, null, null),   // Statesville Road
            (13608.0f, 25666.0f, NpPave, 0f, null, null),     // George W Liles Parkway
            (-2060.4f, 2520.4f, NpPave, 9f, null, null),      // Kenilworth Avenue: a ragged strip in the center lane (the photo has paint there)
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
                long key = long.MinValue + e; if (!ciDone.TryGetValue(key, out var I)) ciDone[key] = I = NpMake(map, trims, q.x, q.z, q.what, q.r, q.hole, q.y);
                if (I != null && I.hi.x > min.x - 2f && I.lo.x < max.x + 2f && I.hi.y > min.y - 2f && I.lo.y < max.y + 2f) ciNow.Add(I);
            }
        }
        static CiIsland NpMake(CityMap map, Trims trims, float x, float z, byte what, float r, float[] hole, float[] hy)
        {
            if (hole != null)
            {
                // an outline of its own: the sheet is that, at the height of the asphalt beside it
                var hr = new List<Vector2>(); int hn = hole.Length / 2; for (int c = 0; c < hn; c++) { var a = new Vector2(x + hole[2 * c], z + hole[2 * c + 1]); int d = (c + 1) % hn; var b = new Vector2(x + hole[2 * d], z + hole[2 * d + 1]); int cuts = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / 2f)); for (int k = 0; k < cuts; k++) hr.Add(Vector2.Lerp(a, b, k / (float)cuts)); }
                MsGather(map, trims, new Vector2(x - r - 3f, z - r - 3f), new Vector2(x + r + 3f, z + r + 3f)); var hI = NpRing(map, hr, hy, s => { if (MsTrace != null) MsTrace(string.Format(System.Globalization.CultureInfo.InvariantCulture, "nopatch ({0:0.0},{1:0.0}): {2}", x, z, s)); }); if (hI != null) NpPaved++; return hI;
            }
            float pad = CiTipM + 3f; int ox = Mathf.FloorToInt((x - r - pad) / CiCell), oz = Mathf.FloorToInt((z - r - pad) / CiCell), N = Mathf.CeilToInt(2f * (r + pad) / CiCell); var lo = new Vector2(ox, oz) * CiCell; var road = new bool[N * N]; if (CiRaster(map, trims, road, N, ox, oz, CiCell) == 0) return null;
            var at = new Vector2(x, z); Vector2 Mid(int k) => new Vector2(lo.x + (k % N + 0.5f) * CiCell, lo.y + (k / N + 0.5f) * CiCell);
            int seed = -1; float best = 2.25f; for (int k = 0; k < road.Length; k++) { if (road[k]) continue; float d = (Mid(k) - at).sqrMagnitude; if (d < best) { best = d; seed = k; } }
            void Say(string s) { if (MsTrace != null) MsTrace(string.Format(System.Globalization.CultureInfo.InvariantCulture, "nopatch ({0:0.0},{1:0.0}): {2}", x, z, s)); }
            if (seed < 0) { Say("no land here by the pavement's list"); return null; }
            var comp = new int[N * N]; var raw = CiFlood(seed, N, comp, 1, k => !road[k] && (Mid(k) - at).sqrMagnitude <= r * r, N * N, float.MaxValue, null); if (raw == null || raw.Count < 3) { Say("too little land"); return null; }
            CiIsland I = null; if (what == NpIsland)
            {
                var toRoad = CiDist(road, N); float nose = CiNoseM / CiCell; var core = new List<int>(); foreach (int k in raw) if (toRoad[k] >= nose) core.Add(k);
                if (core.Count > 0) I = CiMake(map, core, road, toRoad, N, lo, true); if (I != null && I.p != null) NpIslands++;
            }
            if (I == null) { I = NpSheet(map, raw, N, lo, Say); if (I != null) NpPaved++; } Say($"{raw.Count * CiCell * CiCell:0.0} m2, {(I == null ? "not made" : I.p != null ? "an island" : "paved")}"); return I;
        }
        static CiIsland NpRing(CityMap map, List<Vector2> ring, float[] hy, System.Action<string> say)
        {
            var t = new List<int>(); if (!CiEars(ring, t)) { say("its outline crosses itself"); return null; }
            int own = CiOwner(map, ring); if (own < 0) foreach (var q in ring) { MsNear(q.x - 0.5f, q.y - 0.5f, q.x + 0.5f, q.y + 0.5f); foreach (int i in msCand) if (msPieces[i].own < 0) foreach (int ai in map.nodeEdges[-1 - msPieces[i].own]) if (own < 0 || (map.edges[own].link && !map.edges[ai].link) || (map.edges[own].link == map.edges[ai].link && ai < own)) own = ai; }
            if (own < 0) { float bd = 30f; foreach (var e in map.edges) { if (e.tunnel || e.bridge) continue; float d = (e.PointAt(0.5f * e.length) - ring[0]).magnitude - 0.5f * e.length; if (d < bd) { bd = d; own = e.index; } } }
            var I = new CiIsland { rim = CiLevel(ring, 0.05f), edge = own }; if (I.rim == null && hy != null) { I.rim = new Vector3[ring.Count]; for (int i = 0; i < ring.Count; i++) I.rim[i] = new Vector3(ring[i].x, hy.Length == 1 ? hy[0] : hy[i], ring[i].y); }
            if (I.rim == null || own < 0) { say(I.rim == null ? "no pavement beside it" : "no street beside it"); return null; } I.rimTri = t.ToArray(); CiBox(I);
            if (MsTrace != null) { var sb = new System.Text.StringBuilder("paved by its outline:"); foreach (var v in I.rim) sb.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, " ({0:0.0},{1:0.0} y {2:0.00})", v.x, v.z, v.y)); say(sb.ToString()); } return I;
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
