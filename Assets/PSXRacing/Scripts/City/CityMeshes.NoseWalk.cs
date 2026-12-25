using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE MEDIAN ENDS BEHIND THE CROSSWALK AT ITS OWN PLACE (MEDIANS-144, his slide 20): a slanted crosswalk's far line was taken where it reaches farthest out,
    /// at the arm's outer curb, and the island ended behind that: 55 ft short of the photo's at Old Statesville Road. Here the line is read where the island lies,
    /// for both halves, and the island runs that far over the junction's own slab. PSX_CITY_NOSEWALK=1 turns it on; without it nothing changes.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool NoseWalkOn = System.Environment.GetEnvironmentVariable("PSX_CITY_NOSEWALK") == "1";
        /// <summary>The photo's island nearest to this end of a carriageway: its two sides, metres left of the line, and how far from the node it is read.</summary>
        internal static bool NwIsland(CityMap map, CityMap.Edge e, int n, out float a, out float b, out float from)
        {
            a = b = from = 0f; if (!NoseWalkOn || !e.oneway || !MedianPlanLoaded(map)) return false; float to = Mathf.Min(45f, e.length);
            for (float d = 0f; d <= to; d += 1f)
            {
                byte k = MedianPlanAt(e.index, e.a == n ? d : e.length - d, out float pa, out float pb); if (k == MpUnknown || k == MpPaint || k == MpPaved || pb - pa < MpMinM) continue; a = pa; b = pb; from = d; return true;
            }
            return false;
        }
        /// <summary>The nose of this carriageway's island at a signalised junction, metres from the node; false: as before.</summary>
        static bool NwNose(CityMap map, Trims trims, CityMap.Edge e, int n, out float d)
        {
            d = 0f; if (!NoseWalkOn || !CrossPlanOn || e.a == e.b || map.nodeEdges[n].Count < 3) return false; if (!CitySignals.NwNoseEnd(map, trims, e, n, out d)) return false;
            if (MpArmMeet(e, n, out var meet)) d = Mathf.Max(d, (e.a == n ? meet.x : meet.y) + 0.6f); return true;   // (the corner on the island's own side; the outer curb's lies as far out as its curve is round)
        }
    }

    public static partial class CitySignals
    {
        /// <summary>The far side of the arm's crosswalk between two places across the street (metres left of the line) and 0.6 m, metres out from the node (0: none there).</summary>
        static float NwFar(CityMap.Edge e, int node, float la, float lb)
        {
            if (crosswalkAt == null || mapFor == null || !crosswalkAt.TryGetValue(((long)e.index << 1) | (e.b == node ? 1L : 0L), out int ci) || ci >= crosswalks.Count) return 0f;
            var c = crosswalks[ci]; float F(float l) { float s = c.sFar + c.k * l; return e.a == node ? s : e.length - s; } return Mathf.Max(F(la), F(lb)) + 0.6f;
        }
        internal static bool NwNoseEnd(CityMap map, CityMeshes.Trims trims, CityMap.Edge e, int n, out float d)
        {
            d = 0f; var j = CpSignalAt(map, trims, n); if (j == null || !CityMeshes.NwIsland(map, e, n, out float a, out float b, out float from)) return false; d = NwFar(e, n, a, b); bool atA = e.a == n; float s0 = atA ? from : e.length - from; var P = e.PointAt(s0); var T = e.TangentAt(s0); var N = new Vector2(-T.y, T.x); if (!atA) T = -T; var pa = P + N * a; var pb = P + N * b;
            foreach (int m in j.nodes) foreach (int fi in map.nodeEdges[m])
            {
                var f = map.edges[fi]; if (fi == e.index || f.a == f.b || !f.oneway || f.name != e.name || string.IsNullOrEmpty(e.name)) continue; bool fa = f.a == m; var F = f.TangentAt(fa ? 0f : f.length); if (!fa) F = -F; if (Vector2.Dot(F, T) < 0.8f) continue;
                float Lat(Vector2 p, out float s) { CityElevation.ProjectOn(f, p, out s); var t = f.TangentAt(s); var q = p - f.PointAt(s); return q.x * -t.y + q.y * t.x; }
                float la = Lat(pa, out float sa), lb = Lat(pb, out _), far = NwFar(f, m, la, lb); if (far <= 0f) continue; float at = from + far - (fa ? sa : f.length - sa); d = Mathf.Max(d, at);   // (both read level with the same place of the island)
            }
            if (d > 0f) return true; foreach (var x in j.approaches) if (x.edge == e.index && x.node == n) { d = atA ? x.sStop : e.length - x.sStop; return true; }
            return CpTwinBar(map, j, e, n, out d);
        }
    }
}
