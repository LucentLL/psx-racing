using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE LINES RUN SMOOTH, ISLAND AND CURB MAY WOBBLE (MEDIANS 145, 12-29). TIGHTLANES shares the width between the two edges station by station: every step of an island's edge and every bow of a curb
    /// showed in the lane lines (Albemarle Road: 156 swerves of more than 14 in within 200 ft against 7 before). Where the lane plan says how wide a lane is (rows of kind 31: a place along the piece, and
    /// the lane's width there), the lanes stand about the plan's own middle with that width, and what is left beside them is shoulder. The pavement ends at the surveyed edges, never inside the lanes.
    /// No such rows in the plan: nothing here runs.
    /// </summary>
    public static partial class LineModel
    {
        static readonly Dictionary<int, List<Vector2>> lrRows = new Dictionary<int, List<Vector2>>();   // edge: (place, metres a lane)
        public static int LrCount;
        internal static void LaneRoomClear() { lrRows.Clear(); LrCount = 0; }
        internal static void LaneRoomAdd(int e, float s, float width) { if (!lrRows.TryGetValue(e, out var l)) lrRows[e] = l = new List<Vector2>(8); l.Add(new Vector2(s, Mathf.Clamp(width, 2.7f, RoadProfiles.LaneM))); }

        static bool LrBuild(CityMap.Edge e, Dictionary<int, TlSqz> into)
        {
            if (!lrRows.TryGetValue(e.index, out var rows) || rows.Count == 0) return false; rows.Sort((a, b) => a.x.CompareTo(b.x));
            int m = Mathf.Max(1, Mathf.CeilToInt(e.length)); var z = new TlSqz { p = new float[m + 1], m = new float[m + 1], g = new float[m + 1], at = new float[m + 1] }; int k = 0; float last = 0f;
            for (int i = 0; i <= m; i++)
            {
                float s = e.length * i / m; while (k < rows.Count - 1 && rows[k + 1].x < s) k++;
                float w = rows.Count == 1 || s <= rows[0].x ? rows[0].y : k >= rows.Count - 1 ? rows[rows.Count - 1].y : Mathf.Lerp(rows[k].y, rows[k + 1].y, Mathf.InverseLerp(rows[k].x, rows[k + 1].x, s));
                float mid = CityMeshes.PlanMiddle(e.index, s, e.length); if (float.IsNaN(mid)) mid = last; last = mid; z.g[i] = w / RoadProfiles.LaneM; z.at[i] = mid;
                Ext0(e, s, true, out float eM, out float eP, true, true); float give = 1f - z.g[i]; z.p[i] = Mathf.Max(0f, (eP - mid) * give); z.m[i] = Mathf.Max(0f, (eM + mid) * give);
            }
            into[e.index] = z; LrCount++; return true;
        }
        static float LrLat(CityMap.Edge e, TlSqz q, float s, float lat) { float c = StLerp(e, q.at, s); return c + (lat - c) * StLerp(e, q.g, s); }
        static void LrLines(CityMap.Edge e, TlSqz q, float s, List<LineAt> l) { if (l != null) for (int i = 0; i < l.Count; i++) { var x = l[i]; x.lat = LrLat(e, q, s, x.lat); l[i] = x; } }
        /// <summary>The pavement gives what the lanes give, but never past the surveyed edge.</summary>
        static void LrExt(CityMap.Edge e, TlSqz q, float s, ref float eMinus, ref float ePlus)
        {
            float tp = e.plan == null ? float.NaN : EdgeAt(e.plan.tp, s, e.length), tm = e.plan == null ? float.NaN : EdgeAt(e.plan.tm, s, e.length), p = ePlus - StLerp(e, q.p, s), m = eMinus - StLerp(e, q.m, s);
            ePlus = float.IsNaN(tp) ? p : Mathf.Max(p, Mathf.Min(ePlus, tp)); eMinus = float.IsNaN(tm) ? m : Mathf.Max(m, Mathf.Min(eMinus, tm));
        }
    }
}
