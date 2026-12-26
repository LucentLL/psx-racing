using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  A ROUNDABOUT'S SPLITTER ISLANDS (MEDIANS-144). The photo at Airport Beacon Lane shows one solid triangle between the lane into the
    //  ring and the lane out of it, its sides following both lanes. The game drew two things there: the pair's median, a pill down the middle
    //  (CityMeshes.MedianSolid.cs reads the strip between two facing halves), and grass round it, since the island builder stood back from a
    //  piece of land the median had already taken (CiInMedian).
    //  THE RULE: where two one-way halves part at one node and both end on one one-way ring, the land between them is the island builder's
    //  (CityMeshes.CornerIslands.cs): one closed solid with a kerb all the way round.
    //  PSX_CITY_RINGSPLIT=1; OFF: the tiles as before.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool RingSplitOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RINGSPLIT") == "1";
        const float RsHalfMaxM = 70f, RsArcMaxM = 50f, RsRingMaxM = 260f; const int RsRingMaxN = 14;
        static readonly Dictionary<long, bool> ringSplit = new Dictionary<long, bool>(); static CityMap ringSplitFor;

        /// <summary>Are these two halves the two sides of a ring's splitter island?</summary>
        static bool RingSplitter(CityMap map, CityMap.Edge e, CityMap.Edge tw)
        {
            if (!RingSplitOn || e == tw || !e.oneway || !tw.oneway || e.bridge || tw.bridge || e.length > RsHalfMaxM || tw.length > RsHalfMaxM) return false;
            if (!ReferenceEquals(ringSplitFor, map)) { ringSplit.Clear(); ringSplitFor = map; }
            long key = ((long)Mathf.Min(e.index, tw.index) << 32) | (uint)Mathf.Max(e.index, tw.index); if (ringSplit.TryGetValue(key, out bool is1)) return is1;
            // one leads in, the other out: the way in ends on the ring where the way out does not begin
            bool ok = false;
            if (e.b == tw.a || e.a == tw.b)
            {
                var inn = e.a == tw.b ? e : tw; var outw = inn == e ? tw : e;   // (apex: inn.a = outw.b)
                int p = inn.b, q = outw.a; if (inn.a == outw.b && p != q) ok = RsWay(map, q, p, RsArcMaxM, 4, inn, outw) && RsWay(map, p, q, RsRingMaxM, RsRingMaxN, inn, outw);
            }
            ringSplit[key] = ok; if (ok && MsTrace != null) MsTrace(System.FormattableString.Invariant($"RINGSPLIT e{e.index} e{tw.index} '{e.name}'")); return ok;
        }
        /// <summary>One-way streets from one node to another, within this length and number (never over the two halves).</summary>
        static bool RsWay(CityMap map, int from, int to, float max, int depth, CityMap.Edge no1, CityMap.Edge no2)
        {
            if (from == to) return true; if (depth <= 0 || max <= 0f) return false;
            foreach (int i in map.nodeEdges[from]) { var o = map.edges[i]; if (o == no1 || o == no2 || !o.oneway || o.a != from || o.bridge || o.tunnel || o.length > max) continue; if (RsWay(map, o.b, to, max - o.length, depth - 1, no1, no2)) return true; }
            return false;
        }
    }
}
