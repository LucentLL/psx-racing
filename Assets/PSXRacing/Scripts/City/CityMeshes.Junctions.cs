using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// JUNCTIONS (roads pass L7, 2026-10-03; plan A10 + A11 + owner Q5 (a);
    /// Docs/CHARLOTTE.md "L7").
    ///
    /// Before: every junction was a fan trimmed just clear of its arms
    /// (0.6 m past the crossing road's edge), so its corners were square -
    /// a right turn swept over the corner lot - and a divided road crossing a
    /// street was drawn as one fan per carriageway with the median crossing a
    /// ribbon between them: the left turn across the median ran over grass
    /// (West 5th Street's WB left onto I-77's ramp, 1.5 m), 893 m2 of grass
    /// inside the OwnerBox's T1 junction boxes.
    ///
    ///   CURB RETURNS  every corner between two arms that are neither going
    ///                 straight through (170 deg or more) nor clipped against
    ///                 each other (a ramp at its host, a fork) is a circular
    ///                 arc tangent to both arms' edge lines, R by the class
    ///                 pair (WP-19's table: local x local 7.5 m, arterial x
    ///                 local 10, arterial x arterial 12, ramp terminal 15).
    ///                 The arms are trimmed back to the arc's tangent point
    ///                 (trim = s + R / tan(phi / 2), s where the two edge
    ///                 lines meet); where the edge is too short for that (it
    ///                 keeps at least 40% of its ribbon, or what it had) the
    ///                 arc is capped by the room: R_eff = tan(phi / 2) x room.
    ///                 Sagitta 6 cm, at most 10 pieces a corner; the verge on
    ///                 each piece meets the next on their shared bisector.
    ///   CLUSTERS      fan nodes joined by an edge the two fans swallow (its
    ///                 ribbon under 0.6 m) or by a median crossing of 30 m or
    ///                 less (A1's CityJunctionClusters rule) are ONE junction:
    ///                 one ring round all their outside arms, triangulated
    ///                 from the members' centroid at their mean height, drawn
    ///                 by the member with the lowest index; the crossing
    ///                 draws no ribbon. Straight across a median opening.
    ///                 A group of more than 8 nodes, over 80 m across, rising
    ///                 more than 2.5 m, or with a road of its own between two
    ///                 members, stays as separate fans (listed).
    ///   CROSSWALKS    (Q5 a) see CitySignals: every arm of a tier-1
    ///                 signalised junction gets a continental crosswalk cut
    ///                 into its ribbon, its stop bar 1.2 m behind it.
    /// PSX_CITY_ARCS=0 / PSX_CITY_CLUSTERS=0 / PSX_CITY_CROSSWALKS=0 measure without each.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool ArcsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ARCS") != "0";
        public static bool ClustersOn = System.Environment.GetEnvironmentVariable("PSX_CITY_CLUSTERS") != "0";
        /// <summary>REAL HEIGHTS: the major pair's pavement held at its own
        /// profile through a lone fan (<see cref="FanSteiner"/>); PSX_CITY_FANMAJOR=0 off.</summary>
        public static bool FanMajorOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FANMAJOR") != "0";
        /// <summary>LAUNCH SPOTS 11-05 (Weddington Road n6283): a one-way road
        /// going straight on through a fan is not a median's nose (see
        /// <see cref="CurbRadiusAt"/>); PSX_CITY_THRUNOSE=0 = before.</summary>
        public static bool ThruNoNoseOn = System.Environment.GetEnvironmentVariable("PSX_CITY_THRUNOSE") != "0";
        /// <summary>While set (with <see cref="CurbLog"/>), FanCorners lists here
        /// each inside corner of a one-way road going on through (the census).</summary>
        public static List<string> ThruNoseLog;

        /// <summary>Plan distance from q to the segment a-b.</summary>
        static float DistToSeg(Vector2 q, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float l2 = ab.sqrMagnitude;
            float u = l2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(q - a, ab) / l2) : 0f;
            return Vector2.Distance(q, a + ab * u);
        }

        /// <summary>A corner's interior angle range that takes a curb return (plan A10).</summary>
        const float CurbMinPhiDeg = 30f, CurbMaxPhiDeg = 170f;
        /// <summary>An arc's largest sagitta between its pieces, and its most pieces.</summary>
        const float CurbSagM = 0.06f;
        const int CurbMaxPieces = 10;
        /// <summary>c7roads round 4 (owner 11-26: "Why is everything angular when the real roads have smooth curves only?"):
        /// a curb return within 1 cm of its true arc and, from a 6 m radius up, at most 6 degrees of turn at a joint
        /// (was 6 cm and at most 10 pieces: a 15 m corner showed 2.4 m facets). PSX_CITY_SMOOTHCURB=1 turns it on.</summary>
        public static bool SmoothCurbOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SMOOTHCURB") == "1";   // OPT-IN: measured 11-26 at +69 % build time a tile, +4.7 % triangles, SEETHRU +21
        public const float SmoothCurbSagM = 0.01f, SmoothCurbMaxTurnDeg = 6f;
        public const int SmoothCurbMaxPieces = 96;
        /// <summary>Below this the corner stays square (the edge lines' meeting point).</summary>
        const float CurbMinR = 0.5f;
        /// <summary>The longest tangent a curb return takes along an arm: at
        /// an acute corner R / tan(phi / 2) runs away (a ramp terminal at 34
        /// deg on Tyvola Road wanted 49 m and trimmed the road back 53-64 m),
        /// so there the radius gives instead.</summary>
        public const float CurbMaxTangentM = 18f;
        /// <summary>An edge keeps at least this share of its length as ribbon
        /// (or what it had) when its two ends grow for their curb returns.</summary>
        const float CurbKeepShare = 0.4f;

        /// <summary>The plan's median-crossing bound (A1's CityJunctionClusters.MedianCrossM).</summary>
        public const float ClusterMedianM = 30f;
        const int ClusterMaxNodes = 8;
        const float ClusterMaxExtentM = 80f, ClusterMaxRiseM = 2.5f;

        /// <summary>One junction drawn as one paved area.</summary>
        public sealed class JunctionCluster
        {
            public int id, owner;
            public int[] nodes;
            public List<int> inner = new List<int>(4);
        }

        /// <summary>The last ComputeTrims' junction tallies (the audit's JUNCTIONS block).</summary>
        public sealed class JunctionTally
        {
            public int medianCrossings, cornersGrown, edgesLimited, groups, built, rejNodes, rejExtent, rejRise, rejRoad;
            public readonly List<string> rejected = new List<string>();
            /// <summary>Fan corners between the two halves of a one-way road
            /// going on through (one in, one out, over 120 deg) that the old
            /// rule took for a median's nose; how many of them grew a trim.</summary>
            public int thruNoses, thruNoseGrew;
            public readonly List<string> thruNoseAt = new List<string>();
        }
        public static JunctionTally JStats = new JunctionTally();

        /// <summary>WP-19's curb-return radius by the two arms' classes
        /// (SmoothRules.CurbReturn; arterial = secondary and up).</summary>
        public static float CurbRadius(CityMap.Edge a, CityMap.Edge b)
        {
            if (a.link != b.link) return 15f;                     // a ramp terminal
            int art = (a.cls >= 2 ? 1 : 0) + (b.cls >= 2 ? 1 : 0);
            return art == 2 ? 12f : art == 1 ? 10f : 7.5f;
        }

        /// <summary>The nose of a median where one road's two carriageways
        /// part (plan A11: 1.2 m).</summary>
        public const float MedianNoseR = 1.2f;

        static bool SameRoad(CityMap.Edge a, CityMap.Edge b) =>
            !a.link && !b.link && !string.IsNullOrEmpty(a.name) && a.name == b.name;

        /// <summary>The curb return between arm a (meeting the junction at
        /// node na) and arm b (at nb), phi radians apart: the class pair's;
        /// a median's nose where they are one road's two carriageways (one
        /// in, one out); none (0) where they are one road going on through
        /// a split or a widening (over 120 deg), or two ramps.</summary>
        public static float CurbRadiusAt(CityMap.Edge a, int na, CityMap.Edge b, int nb, float phi)
        {
            if (MouthPlanOn && MpRadius(a.index, a.b == na, b.index, b.b == nb, out float rPlan)) return rPlan;   // MEDIANS-1222: the photo's own corner
            // Five Points round 6: a slip lane's island nose (see IslandNoseR)
            if (islandNoseKeys.Count > 0 && islandNoseKeys.Contains(NosePairKey(a.index, b.index))) return IslandNoseR;
            // two ramps meeting (a fork or a merge of links): the corner is a
            // gore's, not a curb's - a 10 m arc there trimmed node 597's links
            // back 28-33 m and stood the fan's chord over Tyvola Road's drop
            if (a.link && b.link) return 0f;
            // a road crossing at a skew (leftover item 3): its acute corners are
            // where the two roads run side by side into the junction - a gore's
            // point, as it was when one was clipped against the other, not a curb
            // (a 15 m return at 36 deg trimmed Little Rock Road's ramps back 32 m)
            if (phi < CrossingGoreDeg * Mathf.Deg2Rad && CrossingNodeFlags != null &&
                ((na >= 0 && na < CrossingNodeFlags.Length && CrossingNodeFlags[na]) || (nb >= 0 && nb < CrossingNodeFlags.Length && CrossingNodeFlags[nb]))) return 0f;
            if (SameRoad(a, b))
            {
                // One road going on through (over 120 deg) has no corner, and
                // that is decided before the nose: a ONE-WAY road passing
                // straight through a node is "one in, one out" too, and took a
                // 1.2 m nose on the inside of its bend. Weddington Road n6283
                // (166 deg, its link e5499 beside it): the edge lines meet 9 m
                // past the node, the arc's ends stood there 0.3 m apart at
                // 92.01 (e4721's side, held at the node height) and 92.68
                // (e9409's) - a 0.67 m fin, and the ring's straight line from
                // e9409's trim corner cut 0.5 m off its right lane (a 1.05 m
                // drop onto Ground, vy 2-3.5 m/s). Two carriageways parting at
                // a split are well under 120 deg apart.
                bool through = phi > 120f * Mathf.Deg2Rad;
                if (through && ThruNoNoseOn) return 0f;
                if (a.oneway && b.oneway && ((a.b == na) != (b.b == nb))) return MedianNoseR;
                if (through) return 0f;
            }
            return CurbRadius(a, b);
        }

        /// <summary>Whether the old rule took this corner for a median's nose
        /// where it is one one-way road going on through (the census).</summary>
        static bool IsThruNose(CityMap.Edge a, int na, CityMap.Edge b, int nb, float phi) =>
            SameRoad(a, b) && phi > 120f * Mathf.Deg2Rad && a.oneway && b.oneway && ((a.b == na) != (b.b == nb));

        /// <summary>
        /// A SLIP LANE'S ISLAND GETS A NOSE (Five Points round 6, 2026-11-04).
        /// Where one road leaves a junction at a skew beside another, the acute
        /// corner between them is a gore's point (CurbRadiusAt: no curb under
        /// 60 deg at a crossing). At Five Points that point is also the tip of
        /// the island a one-lane slip cuts off (West Trade NB -> the slip e13402
        /// -> W 5th EB): land, kerbed, on the inside of the 130 deg right turn
        /// from Trade NB into W 5th EB (R1b), and at 49 deg a car's own line
        /// runs inside it - the race AI's inside rear wheel went 3.5 cm up onto
        /// the point at (-3723.6,6340.8), and a wider arc only put it further on.
        /// A channelising island's nose is set back from the turning path and
        /// rounded: here the corner takes a curb return of
        /// <see cref="IslandNoseR"/> (the fan's pavement grows round it, and the
        /// arms' trims with it, as for any curb), so the point stands ~1.4 R
        /// further back along the corner's bisector (2 m: R1b clean under both
        /// steering laws; 2.5 m grew the arms' trims a metre more and moved
        /// L1/L3 at 28 km/h onto 1.8-2.8 cm). Applies to an acute corner
        /// of a junction inside the Five Points scope whose two arms' far nodes
        /// are joined by a one-way edge (the slip that makes the island).
        /// PSX_CITY_ISLAND_NOSE=0: the point as before; PSX_CITY_ISLAND_NOSE_R: the radius.
        /// </summary>
        public static bool IslandNoseOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ISLAND_NOSE") != "0";
        public static float IslandNoseR = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_CITY_ISLAND_NOSE_R"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float inr) && inr > 0f ? inr : 2.0f;
        static readonly HashSet<long> islandNoseKeys = new HashSet<long>();
        /// <summary>The noses the last ComputeTrims found (for the probes).</summary>
        public static readonly List<string> IslandNoseAt = new List<string>();
        static long NosePairKey(int a, int b) => ((long)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b);

        static void FindIslandNoses(CityMap map, Trims t)
        {
            islandNoseKeys.Clear(); IslandNoseAt.Clear();
            if (!IslandNoseOn) return;
            for (int n = 0; n < map.nodes.Length; n++)
            {
                if (!t.patch[n] || !InR23Scope(map.nodes[n])) continue;
                var arms = map.nodeEdges[n];
                for (int i = 0; i < arms.Count; i++)
                    for (int j = i + 1; j < arms.Count; j++)
                    {
                        var a = map.edges[arms[i]]; var b = map.edges[arms[j]];
                        if (a == b || a.a == a.b || b.a == b.b || a.link || b.link) continue;
                        if (Vector2.Dot(OutDir(a, n), OutDir(b, n)) < 0f) continue;   // an acute corner only
                        int fa = a.a == n ? a.b : a.a, fb = b.a == n ? b.b : b.a;
                        if (fa == fb) continue;
                        foreach (int si in map.nodeEdges[fa])
                        {
                            var s = map.edges[si];
                            if (s == a || s == b || !s.oneway || s.a == s.b) continue;
                            if (!((s.a == fa && s.b == fb) || (s.a == fb && s.b == fa))) continue;
                            if (islandNoseKeys.Add(NosePairKey(a.index, b.index)))
                                IslandNoseAt.Add($"n{n} e{a.index} '{a.name}' / e{b.index} '{b.name}' (slip e{si}) R {IslandNoseR:0.0}");
                        }
                    }
            }
        }

        /// <summary>The nodes the last ComputeTrims drew as a road crossing
        /// another at a skew (leftover item 3).</summary>
        public static bool[] CrossingNodeFlags;
        /// <summary>A crossing's corners sharper than this are gores (BranchCos's 60 deg).</summary>
        const float CrossingGoreDeg = 60f;

        public static string CurbPair(CityMap.Edge a, CityMap.Edge b)
        {
            if (SameRoad(a, b) && a.oneway && b.oneway) return "median_nose";
            if (a.link != b.link) return "ramp_terminal";
            int art = (a.cls >= 2 || a.link ? 1 : 0) + (b.cls >= 2 || b.link ? 1 : 0);
            return art == 2 ? "arterial_x_arterial" : art == 1 ? "arterial_x_local" : "local_x_local";
        }

        // ---- the median crossing (A1's rule, at run time) ---------------------

        static void CarriagewayPairs(CityMap map, int n, CityMap.Edge M, List<(CityMap.Edge a, CityMap.Edge b)> into)
        {
            into.Clear();
            var arms = map.nodeEdges[n];
            for (int i = 0; i < arms.Count; i++)
                for (int j = i + 1; j < arms.Count; j++)
                {
                    var a = map.edges[arms[i]]; var b = map.edges[arms[j]];
                    if (a == M || b == M || !a.oneway || !b.oneway || a.link || b.link || a.a == a.b || b.a == b.b) continue;
                    if (Vector2.Dot(OutDir(a, n), OutDir(b, n)) < -0.85f && ((a.b == n) != (b.b == n))) into.Add((a, b));
                }
        }
        static readonly List<(CityMap.Edge, CityMap.Edge)> cwPa = new List<(CityMap.Edge, CityMap.Edge)>(), cwPb = new List<(CityMap.Edge, CityMap.Edge)>();

        /// <summary>Does edge M cross the median of one divided road (both its
        /// ends between that road's two carriageways, which run opposite
        /// ways)? The run-time copy of CityJunctionClusters.MedianCrossing.</summary>
        public static bool IsMedianCrossing(CityMap map, CityMap.Edge M)
        {
            CarriagewayPairs(map, M.a, M, cwPa);
            if (cwPa.Count == 0) return false;
            CarriagewayPairs(map, M.b, M, cwPb);
            foreach (var p in cwPa)
                foreach (var q in cwPb)
                {
                    if (p.Item1.name != q.Item1.name) continue;
                    var d1 = OutDir(p.Item1.a == M.a ? p.Item1 : p.Item2, M.a);
                    var d2 = OutDir(q.Item1.a == M.b ? q.Item1 : q.Item2, M.b);
                    return Vector2.Dot(d1, d2) <= -0.7f;
                }
            return false;
        }

        /// <summary>The direction an arm leaves its node in, as a chord to
        /// 10 m out (or half the edge): what its edge lines near a curb
        /// return run along.</summary>
        static Vector2 ArmChordDir(CityMap map, CityMap.Edge e, int n)
        {
            float d = Mathf.Min(10f, e.length * 0.49f);
            var p = e.PointAt(e.a == n ? d : e.length - d);
            var v = p - map.nodes[n];
            return v.sqrMagnitude > 1e-4f ? v.normalized : OutDir(e, n);
        }

        /// <summary>
        /// CURB RETURNS, the trims (plan A10): after the fans' own trims and
        /// before the short-edge rescale. Returns each edge's median-crossing
        /// flag (the clusters' inside: no curb return there).
        /// </summary>
        static bool[] JunctionTrims(CityMap map, Trims t)
        {
            int ne = map.edges.Length, nn = map.nodes.Length;
            JStats = new JunctionTally();
            var medianX = new bool[ne];
            for (int i = 0; i < ne; i++)
            {
                var e = map.edges[i];
                if (e.a == e.b || !t.patch[e.a] || !t.patch[e.b] || e.length > ClusterMedianM) continue;
                if (IsMedianCrossing(map, e)) { medianX[i] = true; JStats.medianCrossings++; }
            }
            if (!ArcsOn) return medianX;
            var baseA = (float[])t.atA.Clone(); var baseB = (float[])t.atB.Clone();
            var arms = new List<(CityMap.Edge e, float ang)>(8);
            float minPhi = CurbMinPhiDeg * Mathf.Deg2Rad, maxPhi = CurbMaxPhiDeg * Mathf.Deg2Rad;
            for (int n = 0; n < nn; n++)
            {
                if (!t.patch[n]) continue;
                arms.Clear();
                int all = 0;
                foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei];
                    if (e.a == e.b) continue;
                    all++;
                    if (medianX[ei]) continue;
                    var d = ArmChordDir(map, e, n);
                    arms.Add((e, Mathf.Atan2(d.y, d.x)));
                }
                if (all < 3 || arms.Count < 2) continue;
                arms.Sort((x, y) => x.ang != y.ang ? x.ang.CompareTo(y.ang) : x.e.index.CompareTo(y.e.index));
                for (int i = 0; i < arms.Count; i++)
                {
                    var A = arms[i]; var B = arms[(i + 1) % arms.Count];
                    if (A.e == B.e || t.BranchAt(A.e, n) >= 0 || t.BranchAt(B.e, n) >= 0) continue;
                    float phi = Mathf.Repeat(B.ang - A.ang, 2f * Mathf.PI);
                    if (phi < minPhi || phi > maxPhi) continue;
                    // B lies left of A: A's left edge line meets B's right one
                    float eA = ArmExt(A.e, n, true), eB = ArmExt(B.e, n, false);
                    float sin = Mathf.Sin(phi), cos = Mathf.Cos(phi);
                    float sA = (eB + eA * cos) / sin, sB = (eA + eB * cos) / sin;
                    float R = CurbRadiusAt(A.e, n, B.e, n, phi);
                    if (IsThruNose(A.e, n, B.e, n, phi))
                    {
                        // the census: what the old nose would have grown
                        JStats.thruNoses++;
                        float Lo = Mathf.Min(MedianNoseR / Mathf.Tan(phi * 0.5f), CurbMaxTangentM);
                        float nA = Mathf.Min(sA + Lo + 0.15f, A.e.length * 0.49f), nB = Mathf.Min(sB + Lo + 0.15f, B.e.length * 0.49f);
                        bool g = nA > (A.e.a == n ? t.atA[A.e.index] : t.atB[A.e.index]) + 1e-3f ||
                                 nB > (B.e.a == n ? t.atA[B.e.index] : t.atB[B.e.index]) + 1e-3f;
                        if (g) JStats.thruNoseGrew++;
                        if (JStats.thruNoseAt.Count < 40)
                            JStats.thruNoseAt.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                "n{0} ({1:0.0},{2:0.0}) e{3}/e{4} '{5}' {6:0} deg{7}", n, map.nodes[n].x, map.nodes[n].y,
                                A.e.index, B.e.index, A.e.name, phi * Mathf.Rad2Deg, g ? " (grew a trim)" : ""));
                    }
                    if (R <= 0f) continue;
                    float L = Mathf.Min(R / Mathf.Tan(phi * 0.5f), CurbMaxTangentM);
                    bool grew = false;
                    void Grow(CityMap.Edge e, float need)
                    {
                        need = Mathf.Min(need, e.length * 0.49f);
                        if (e.a == n) { if (need > t.atA[e.index] + 1e-3f) { t.atA[e.index] = need; grew = true; } }
                        else if (need > t.atB[e.index] + 1e-3f) { t.atB[e.index] = need; grew = true; }
                    }
                    // (+0.15: FanCorners keeps a tenth of a metre straight before the arc)
                    Grow(A.e, sA + L + 0.15f);
                    Grow(B.e, sB + L + 0.15f);
                    if (grew) JStats.cornersGrown++;
                }
            }
            // an edge keeps CurbKeepShare of its length as ribbon (or what it
            // had): two junctions close together share the room, and the arcs
            // are capped by what is left (FanCorners reads the trims)
            for (int i = 0; i < ne; i++)
            {
                float gA = t.atA[i] - baseA[i], gB = t.atB[i] - baseB[i];
                if (gA <= 1e-4f && gB <= 1e-4f) continue;
                gA = Mathf.Max(0f, gA); gB = Mathf.Max(0f, gB);
                float len = map.edges[i].length, b = baseA[i] + baseB[i];
                float ribMin = Mathf.Min(len - b, Mathf.Max(0.6f, CurbKeepShare * len));
                float over = t.atA[i] + t.atB[i] - (len - ribMin);
                if (over <= 0f) continue;
                float k = Mathf.Clamp01(1f - over / Mathf.Max(gA + gB, 1e-4f));
                t.atA[i] = baseA[i] + gA * k; t.atB[i] = baseB[i] + gB * k;
                JStats.edgesLimited++;
            }
            return medianX;
        }

        /// <summary>
        /// JUNCTION CLUSTERS (plan A11 core): after the short-edge rescale.
        /// </summary>
        static void BuildJunctionClusters(CityMap map, Trims t, bool[] medianX)
        {
            int nn = map.nodes.Length, ne = map.edges.Length;
            t.clusterOf = new int[nn];
            for (int i = 0; i < nn; i++) t.clusterOf[i] = -1;
            t.internalEdge = new bool[ne];
            var list = new List<JunctionCluster>();
            t.clusters = list;
            if (!ClustersOn) return;
            var parent = new int[nn];
            for (int i = 0; i < nn; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            bool Inner(CityMap.Edge e) => e.a != e.b && t.patch[e.a] && t.patch[e.b] &&
                                          (e.length - t.atA[e.index] - t.atB[e.index] < 0.6f || (medianX != null && medianX[e.index]) ||
                                           (mitreFanEdge != null && mitreFanEdge[e.index]));
            foreach (var e in map.edges)
                if (Inner(e)) { int ra = Find(e.a), rb = Find(e.b); if (ra != rb) parent[System.Math.Max(ra, rb)] = System.Math.Min(ra, rb); }
            var groups = new Dictionary<int, List<int>>();
            for (int n = 0; n < nn; n++)
            {
                if (!t.patch[n]) continue;
                int r = Find(n);
                if (!groups.TryGetValue(r, out var g)) groups[r] = g = new List<int>();
                g.Add(n);
            }
            var keys = new List<int>(groups.Keys);
            keys.Sort();
            var inGroup = new HashSet<int>();
            foreach (int r in keys)
            {
                var g = groups[r];
                if (g.Count < 2) continue;
                JStats.groups++;
                g.Sort();
                string why = null;
                if (g.Count > ClusterMaxNodes) { why = $"{g.Count} nodes"; JStats.rejNodes++; }
                float ext = 0f, yLo = float.MaxValue, yHi = float.MinValue;
                foreach (int a in g)
                {
                    yLo = Mathf.Min(yLo, map.nodeY[a]); yHi = Mathf.Max(yHi, map.nodeY[a]);
                    foreach (int b in g) ext = Mathf.Max(ext, Vector2.Distance(map.nodes[a], map.nodes[b]));
                }
                if (why == null && ext > ClusterMaxExtentM) { why = $"{ext:0} m across"; JStats.rejExtent++; }
                if (why == null && yHi - yLo > ClusterMaxRiseM) { why = $"rises {yHi - yLo:0.0} m"; JStats.rejRise++; }
                inGroup.Clear();
                foreach (int a in g) inGroup.Add(a);
                var inner = new List<int>(4);
                if (why == null)
                    foreach (int a in g)
                        foreach (int ei in map.nodeEdges[a])
                        {
                            var e = map.edges[ei];
                            if (e.a == e.b || e.a != a) continue;          // each edge once, from its a end
                            if (!inGroup.Contains(e.b)) continue;
                            if (!Inner(e)) { why = $"e{ei} '{e.name}' runs between n{e.a} and n{e.b}"; JStats.rejRoad++; break; }
                            inner.Add(ei);
                        }
                if (why != null)
                {
                    if (JStats.rejected.Count < 40) JStats.rejected.Add($"n{g[0]} ({map.nodes[g[0]].x:0},{map.nodes[g[0]].y:0}) {g.Count} nodes: {why}");
                    continue;
                }
                var c = new JunctionCluster { id = list.Count, owner = g[0], nodes = g.ToArray() };
                c.inner.AddRange(inner);
                foreach (int ei in inner)
                {
                    var e = map.edges[ei];
                    t.atA[ei] = t.atB[ei] = e.length * 0.5f;
                    t.internalEdge[ei] = true;
                }
                foreach (int a in g) t.clusterOf[a] = c.id;
                list.Add(c);
                JStats.built++;
            }
        }

        /// <summary>The junction a fan node draws into: its cluster's lowest
        /// member, or itself.</summary>
        public static int FanKey(Trims t, int n)
        {
            var c = t.ClusterOfNode(n);
            return c != null ? c.owner : n;
        }

        // ------------------------------------------------------------------
        //  FURNITURE OFF THE JUNCTION PAVEMENT (2026-10-04; the owner, West
        //  Trade Street: "I keep finding traffic light posts in the middle of
        //  intersections"). A signal pole's foot was tested against every
        //  road's RIBBON (RoadsideOccupancy.RoadEdgeDistance: the line model's
        //  extents along the OSM line) and never against the junction's own
        //  pavement - the fan between the arms, its curb returns (15 m at a
        //  ramp terminal) and a cluster's one ring - so the first spot clear
        //  of the ribbons was often out on the fan, in the travelled way.
        //  These are the fans' plan rings as FanCorners draws them, computed
        //  from the graph and the trims alone (no tile build's clip state: a
        //  clipped branch arm keeps its nominal mouth, which only makes the
        //  ring larger), so a pole stands the same whichever tile asks first.
        //  PSX_CITY_POLEFANS=0: the old placement (the before).
        // ------------------------------------------------------------------
        public static bool FurnitureOffFans = System.Environment.GetEnvironmentVariable("PSX_CITY_POLEFANS") != "0";
        /// <summary>PSX_CITY_MOUTHCLIP=0: a lesser road's mouth as before (see MouthClip).</summary>
        public static bool MouthClipOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MOUTHCLIP") != "0";
        static readonly Dictionary<int, Vector2[]> furnRings = new Dictionary<int, Vector2[]>();
        static Trims furnRingsFor;
        static readonly List<FanCorner> furnCorners = new List<FanCorner>(16);
        static readonly HashSet<int> furnSegs = new HashSet<int>();
        static readonly HashSet<int> furnKeys = new HashSet<int>();
        /// <summary>Set while a furniture ring is cornered: no arm counts as
        /// collapsed (that reads a tile build's clips).</summary>
        static bool furnRingBuild;

        /// <summary>The plan ring of the fan patched node n draws into (its
        /// cluster's one ring), anticlockwise; null where it has none.</summary>
        public static Vector2[] FanRingOf(CityMap map, Trims trims, int n)
        {
            if (furnRingsFor != trims) { furnRings.Clear(); furnRingsFor = trims; }
            if (trims == null || !trims.patch[n]) return null;
            int k = FanKey(trims, n);
            if (furnRings.TryGetValue(k, out var ring)) return ring;
            var log = CurbLog;
            CurbLog = null; furnRingBuild = true;
            try { FanCorners(map, trims, k, Vector3.zero, furnCorners); }
            finally { CurbLog = log; furnRingBuild = false; }
            ring = null;
            if (furnCorners.Count >= 3)
            {
                ring = new Vector2[furnCorners.Count];
                for (int i = 0; i < ring.Length; i++) ring[i] = new Vector2(furnCorners[i].pos.x, furnCorners[i].pos.z);
            }
            furnRings[k] = ring;
            return ring;
        }

        /// <summary>How far a point is from the nearest junction fan's
        /// pavement (0 on it), looked for within <paramref name="reach"/>;
        /// past it, reach + 1.</summary>
        public static float JunctionPavementDistance(CityMap map, Trims trims, Vector2 q, float reach)
        {
            float best = reach + 1f;
            if (map == null || trims == null) return best;
            furnSegs.Clear(); furnKeys.Clear();
            // a fan reaches at most a trim (curb returns: 18 m tangents) and a
            // half width past its node; a cluster's ring 80 m across
            float look = reach + 60f;
            map.EdgeSegsInRect(q - Vector2.one * look, q + Vector2.one * look, furnSegs);
            foreach (int packed in furnSegs)
            {
                var e = map.edges[packed >> 12];
                for (int end = 0; end < 2; end++)
                {
                    int n = end == 0 ? e.a : e.b;
                    if (!trims.patch[n] || !furnKeys.Add(FanKey(trims, n))) continue;
                    var ring = FanRingOf(map, trims, n);
                    if (ring == null) continue;
                    float d = RingDistance(ring, q);
                    if (d < best) { best = d; if (best <= 0f) return 0f; }
                }
            }
            // (PATCH-2) a survey patch's own pavement (its outline): the poles and posts that stood in the old corner find
            // their foot beyond the new edge by this same rule
            if (SurveyPatchOn) best = Mathf.Min(best, SpPatchDistance(q, reach));
            return best;
        }

        /// <summary>0 inside a ring (even-odd), else the distance to it.</summary>
        static float RingDistance(Vector2[] ring, Vector2 q)
        {
            bool inside = false;
            float best = float.MaxValue;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                Vector2 a = ring[j], b = ring[i];
                if ((b.y > q.y) != (a.y > q.y) && q.x < (a.x - b.x) * (q.y - b.y) / (a.y - b.y) + b.x) inside = !inside;
                var d = b - a;
                float L2 = d.sqrMagnitude;
                float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q - a, d) / L2) : 0f;
                best = Mathf.Min(best, (q - (a + d * t)).magnitude);
            }
            return inside ? 0f : best;
        }

        // ------------------------------------------------------------------
        //  JUNCTION SURFACE (leftover item 3, 2026-10-03; the owner: the paved
        //  junction at Trade x Tryon "reads as a patch" from above). A
        //  junction was aged from its own node (40% fresh by the position
        //  hash), so one in four or so stood in black new asphalt between grey
        //  roads, or grey between black. It now takes its MAIN road's surface,
        //  material and age: the through pair of the highest class, widest
        //  arms (a through road beats a road that ends there; a street beats
        //  a ramp), or the best single arm where nothing goes through. The
        //  main road's two arms share one age through the junction, and so do
        //  the two arms of a road crossing it under one name, so the side
        //  arms meet the junction at their mouths - the straight cut across
        //  the arm at its trim, 0.3 m inside a crosswalk - as a resurfacing
        //  contract leaves a main road's junctions. No new slot: the junction
        //  slab's own four surfaces.
        // ------------------------------------------------------------------

        /// <summary>PSX_CITY_FANSURF=0: junctions aged from their node and no
        /// road joined through them (the BEFORE of leftover item 3).</summary>
        public static bool FanSurfaceOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FANSURF") != "0";
        /// <summary>The edge pairs the last ComputeTrims joined through a
        /// junction (one surface age), whether or not FanSurfaceOn used them.</summary>
        public static readonly List<(int a, int b, bool main)> FanJoins = new List<(int, int, bool)>(4096);
        /// <summary>Of <see cref="FanJoins"/>, the joins the last ShareSurfaceAges made.</summary>
        public static int FanJoinsMade { get; private set; }
        /// <summary>The longest a road group joined through junctions may grow
        /// (metres of road, both carriageways of a divided road counted): one
        /// resurfacing contract's stretch.</summary>
        const float FanJoinMaxM = 2000f;
        static readonly List<(CityMap.Edge e, int node, Vector2 dir)> fanArms = new List<(CityMap.Edge, int, Vector2)>(16);

        /// <summary>A road's name without its compass word: North and South
        /// Tryon Street are one street through the Square.</summary>
        public static string RoadKey(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            foreach (var p in new[] { "North ", "South ", "East ", "West ", "N ", "S ", "E ", "W " })
                if (name.StartsWith(p, System.StringComparison.OrdinalIgnoreCase)) return name.Substring(p.Length);
            return name;
        }

        /// <summary>How much of a main road an arm is: a street before a
        /// ramp, then class, then width.</summary>
        static float ArmRank(CityMap.Edge e) => (e.link ? 0f : 1000f) + e.cls * 50f + Mathf.Min(e.width, 49f);

        /// <summary>Each junction's main arm and through partner into
        /// <see cref="Trims.fanMain"/> / <see cref="Trims.fanPartner"/>, and the
        /// edge pairs that go on through it in one surface into
        /// <paramref name="joins"/>: the main pair (any names), and every other
        /// pair going straight through under one road name.</summary>
        static void FanMainArms(CityMap map, Trims t, List<(int a, int b, bool main)> joins)
        {
            int nn = map.nodes.Length;
            t.fanMain = new int[nn]; t.fanMainNode = new int[nn]; t.fanPartner = new int[nn];
            for (int i = 0; i < nn; i++) t.fanMain[i] = t.fanMainNode[i] = t.fanPartner[i] = -1;
            for (int n = 0; n < nn; n++)
            {
                if (!t.patch[n] || FanKey(t, n) != n) continue;
                fanArms.Clear();
                var cl = t.ClusterOfNode(n);
                int count = cl != null ? cl.nodes.Length : 1;
                for (int k = 0; k < count; k++)
                {
                    int m = cl != null ? cl.nodes[k] : n;
                    foreach (int ei in map.nodeEdges[m])
                    {
                        var e = map.edges[ei];
                        if (e.a == e.b || t.Internal(ei) || e.length < 0.01f) continue;
                        fanArms.Add((e, m, OutDir(e, m)));
                    }
                }
                if (fanArms.Count == 0) continue;
                int bi = -1, bj = -1; float best = float.MinValue;
                for (int i = 0; i < fanArms.Count; i++)
                {
                    float r = ArmRank(fanArms[i].e);
                    if (r > best || (r == best && fanArms[i].e.index < fanArms[bi].e.index)) { best = r; bi = i; }
                }
                for (int i = 0; i < fanArms.Count; i++)
                    for (int j = i + 1; j < fanArms.Count; j++)
                    {
                        var ei = fanArms[i].e; var ej = fanArms[j].e;
                        if (ei.link != ej.link || ei.index == ej.index) continue;
                        if (Vector2.Dot(fanArms[i].dir, fanArms[j].dir) >= ThroughCos) continue;
                        bool same = RoadKey(ei.name).Length > 0 && RoadKey(ei.name) == RoadKey(ej.name);
                        if (same && !ei.link) joins.Add((ei.index, ej.index, false));
                        // a through pair beats any single arm; then the pair's weaker arm; one name; speed
                        float r = 10000f + Mathf.Min(ArmRank(ei), ArmRank(ej)) + (same ? 0.5f : 0f) + 0.001f * Mathf.Min(ei.speedKmh, ej.speedKmh);
                        if (r > best) { best = r; bi = i; bj = j; }
                    }
                int main = bi, partner = bj;
                if (bj >= 0)
                {
                    float ri = ArmRank(fanArms[bi].e), rj = ArmRank(fanArms[bj].e);
                    if (rj > ri || (rj == ri && fanArms[bj].e.index < fanArms[bi].e.index)) { main = bj; partner = bi; }
                    joins.Add((fanArms[bi].e.index, fanArms[bj].e.index, true));
                }
                t.fanMain[n] = fanArms[main].e.index;
                t.fanMainNode[n] = fanArms[main].node;
                if (partner >= 0) t.fanPartner[n] = fanArms[partner].e.index;
            }
        }

        /// <summary>The surface a junction is paved in: its main arm's
        /// (concrete where that arm is on structure at its trim), or, with
        /// PSX_CITY_FANSURF=0 or no arm, the node's own age.</summary>
        public static Surface FanSurface(CityMap map, Trims t, int n)
        {
            var s = OneAsphaltOn && OneAsphalt(map, t, n, out var one) ? one : FanSurfaceOwn(map, t, n); return ThruToneOn && !ttIn && ThruSeen(map, t, n, s, out var seen) ? seen : s;
        }
        /// <summary>(GROUND 145, with PSX_CITY_THRUTONE) The same by what is SEEN on both sides of the node: a road's own asphalt may end at a stop line further on, the junction's reaching back to here (Little Rock Road at the
        /// I-85 ramps: a gray strip of 11 ft across the black road). Never asked while those lines themselves are laid out.</summary>
        static bool ttIn; const float TtShortM = 15f;
        /// <summary>(GROUND 145, with PSX_CITY_THRUTONE) A street that ends within 110 ft of the road it leaves (the way into a shopping center, a mapped stub) was paved with that road and wears its asphalt.</summary>
        static void StubAges(CityMap map)
        {
            for (int k = 0; k < map.nodes.Length; k++)
            {
                if (map.nodeEdges[k].Count != 1) continue; var e = map.edges[map.nodeEdges[k][0]]; if (e.link || e.a == e.b || e.length > 33f) continue; int o = e.a == k ? e.b : e.a; if (map.nodeEdges[o].Count < 3 || !CityParts.Here(map.nodes[o])) continue; CityMap.Edge host = null; float best = ArmRank(e);
                foreach (int i in map.nodeEdges[o]) { var h = map.edges[i]; if (h == e || h.link) continue; float r = ArmRank(h); if (r > best) { best = r; host = h; } }
                if (host != null) mergeAgeHost[e.index] = host;
            }
            // (12-30, W.T. Harris to University City Boulevard: gray lanes ran into a black road at a straight edge) a road that splits off a street, without a turn, was paved with it: its pieces wear that street's asphalt to the far end
            var go = new Queue<(CityMap.Edge e, CityMap.Edge host, int deep)>();
            foreach (var e in map.edges)
            {
                if (!e.link || !e.oneway || e.cls > 3 || e.a == e.b || mergeAgeHost.ContainsKey(e.index) || !CityParts.Here(map.nodes[e.a])) continue; CityMap.Edge host = null; float best = 0.77f; var way = OutDir(e, e.a);
                foreach (int i in map.nodeEdges[e.a]) { var h = map.edges[i]; if (h == e || h.link || h.cls > 3 || h.bridge || string.IsNullOrEmpty(h.name)) continue; float d = -Vector2.Dot(OutDir(h, e.a), way); if (d > best) { best = d; host = h; } }
                if (host != null) go.Enqueue((e, host, 0));
            }
            while (go.Count > 0)
            {
                var (e, host, deep) = go.Dequeue(); if (mergeAgeHost.ContainsKey(e.index)) continue; mergeAgeHost[e.index] = host; if (deep > 8 || !CityParts.Here(map.nodes[e.b])) continue; var way = -OutDir(e, e.b);
                foreach (int i in map.nodeEdges[e.b]) { var h = map.edges[i]; if (h != e && h.link && h.oneway && h.a == e.b && h.cls <= 3 && Vector2.Dot(OutDir(h, e.b), way) > 0.77f) go.Enqueue((h, host, deep + 1)); }
            }
            // and one that starts at a crossing and joins a street without a turn wears the street's it joins, back to that crossing: a straight edge between two asphalts belongs at a stop line, not beside the lanes one drives in
            foreach (var e in map.edges)
            {
                if (!e.link || !e.oneway || e.cls > 3 || e.a == e.b || mergeAgeHost.ContainsKey(e.index) || !CityParts.Here(map.nodes[e.b])) continue; CityMap.Edge host = null; float best = 0.77f; var way = OutDir(e, e.b);
                foreach (int i in map.nodeEdges[e.b]) { var h = map.edges[i]; if (h == e || h.link || h.cls > 3 || h.bridge || string.IsNullOrEmpty(h.name)) continue; float d = -Vector2.Dot(OutDir(h, e.b), way); if (d > best) { best = d; host = h; } }
                if (host != null) go.Enqueue((e, host, 0));
            }
            while (go.Count > 0)
            {
                var (e, host, deep) = go.Dequeue(); if (mergeAgeHost.ContainsKey(e.index)) continue; mergeAgeHost[e.index] = host; if (deep > 8 || !CityParts.Here(map.nodes[e.a])) continue; var way = -OutDir(e, e.a);
                foreach (int i in map.nodeEdges[e.a]) { var h = map.edges[i]; if (h != e && h.link && h.oneway && h.b == e.a && h.cls <= 3 && Vector2.Dot(OutDir(h, e.a), way) > 0.77f) go.Enqueue((h, host, deep + 1)); }
            }
        }
        static bool ThruSeen(CityMap map, Trims t, int n, Surface now, out Surface s)
        {
            s = default; if (t == null || t.atA == null || now != Surface.AsphaltNew && now != Surface.AsphaltOld || !CityParts.Here(map.nodes[n])) return false; float best = -1f; var L = map.nodeEdges[n]; ttIn = true;
            try
            {
                Surface Near(CityMap.Edge e)
                {
                    float d = Mathf.Min((e.a == n ? t.atA[e.index] : t.atB[e.index]) + 0.4f, 0.5f * e.length); var v = SpSurfaceAt(map, t, e, e.a == n ? d : e.length - d); if (v != SurfaceOf(e, false)) return v;
                    // its own asphalt for a few steps only, up to the next junction's stop line: that junction's counts (SpSeamAt then lays the short piece in it too)
                    float end = Mathf.Min(d + TtShortM, e.length - (e.a == n ? t.atB[e.index] : t.atA[e.index])); for (float x = d + 1f; x <= end; x += 1f) { var w = SpSurfaceAt(map, t, e, e.a == n ? x : e.length - x); if (w != v) return w; }
                    return v;
                }
                for (int i = 0; i < L.Count; i++) for (int j = i + 1; j < L.Count; j++)
                {
                    var a = map.edges[L[i]]; var b = map.edges[L[j]]; if (a == b || a.a == a.b || b.a == b.b || a.link || b.link) continue; string ka = RoadKey(a.name); if (ka.Length == 0 || ka != RoadKey(b.name)) continue;
                    float r = 100f * Mathf.Min(ArmRank(a), ArmRank(b)) + Mathf.Min(a.width, b.width); if (r <= best || Vector2.Dot(OutDir(a, n), OutDir(b, n)) > -0.7f || a.ElevatedAt(a.a == n ? 0f : a.length) || b.ElevatedAt(b.a == n ? 0f : b.length)) continue;
                    var sa = Near(a); if (sa != Near(b)) continue; best = r; s = sa;
                }
            }
            finally { ttIn = false; }
            return best >= 0f && s != now && (s == Surface.AsphaltNew || s == Surface.AsphaltOld);
        }
        /// <summary>(LANES-144, his slide 20: "the new dark asphalt ends in a zigzag in the middle of the junction") The nodes of one signal each took the asphalt of their own
        /// through road: a dark piece lay in the middle of an old junction, or the other way round. Now the whole junction inside the stop lines is one: a surveyed patch's, or else
        /// what the widest through road among its nodes wears. PSX_CITY_ONEASPHALT=0: as PC143.</summary>
        public static readonly bool OneAsphaltOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ONEASPHALT") != "0";
        /// <summary>(GROUND 145, Little Rock Road under I-85: black asphalt, 60 ft of gray, black again, with a jagged edge in the lanes) A road that keeps one name and one asphalt on both sides of a node keeps it across
        /// the node, whatever its ramps wear; the higher road where two cross. PSX_CITY_THRUTONE=1, off otherwise.</summary>
        public static readonly bool ThruToneOn = System.Environment.GetEnvironmentVariable("PSX_CITY_THRUTONE") != "0";
        static float ThruTone(CityMap map, int n, out Surface s)
        {
            s = default; float best = -1f; if (!CityParts.Here(map.nodes[n])) return best; var L = map.nodeEdges[n];
            for (int i = 0; i < L.Count; i++) for (int j = i + 1; j < L.Count; j++)
            {
                var a = map.edges[L[i]]; var b = map.edges[L[j]]; if (a == b || a.a == a.b || b.a == b.b || a.link || b.link) continue; string ka = RoadKey(a.name); if (ka.Length == 0 || ka != RoadKey(b.name)) continue;
                float r = 100f * Mathf.Min(ArmRank(a), ArmRank(b)) + Mathf.Min(a.width, b.width); if (r <= best || Vector2.Dot(OutDir(a, n), OutDir(b, n)) > -0.7f) continue;
                if (a.ElevatedAt(a.a == n ? Mathf.Min(3f, a.length) : Mathf.Max(0f, a.length - 3f)) || b.ElevatedAt(b.a == n ? Mathf.Min(3f, b.length) : Mathf.Max(0f, b.length - 3f))) continue;
                var sa = SurfaceOf(a, false); if (sa != SurfaceOf(b, false)) continue; best = r; s = sa;
            }
            return best;
        }
        static Trims oaFor; static readonly Dictionary<int, Surface> oaOf = new Dictionary<int, Surface>(); public static int OaSignals, OaMixed;
        static bool OneAsphalt(CityMap map, Trims t, int n, out Surface s)
        {
            s = default; if (t == null) return false; var tc = t.control ?? t;
            if (!ReferenceEquals(oaFor, tc))
            {
                var d = new List<(int n, Surface s)>(); OaSignals = OaMixed = 0;
                foreach (var j in CitySignals.All(map, tc))
                {
                    if (!j.signal || j.nodes == null || j.nodes.Length < 2) continue; OaSignals++; bool patch = false; float wn = 0f, wo = 0f; Surface ps = default; bool other = false; var mine = new List<(int n, Surface s)>();
                    foreach (int m in j.nodes)
                    {
                        if (map.nodeEdges[m].Count < 3) continue; var q = FanSurfaceOwn(map, t, m); if (q != Surface.AsphaltNew && q != Surface.AsphaltOld) { other = true; continue; } mine.Add((m, q));
                        var sp = SurveyPatchOn ? JunctionSurfaces.AtNode(m) : null; if (sp != null && sp.survey && sp.Solved && sp.rule && !patch) { patch = true; ps = q; }
                        float w = 0f; foreach (int ei in map.nodeEdges[m]) if (!map.edges[ei].link && !t.Internal(ei)) w = Mathf.Max(w, ArmRank(map.edges[ei]) * 100f + map.edges[ei].width); if (q == Surface.AsphaltNew) wn += w; else wo += w;
                    }
                    if (other || mine.Count < 2) continue; var win = patch ? ps : wn > wo ? Surface.AsphaltNew : Surface.AsphaltOld; if (ThruToneOn) { float tr = -1f; foreach (int m in j.nodes) { float r = ThruTone(map, m, out var q); if (r > tr) { tr = r; win = q; } } } bool mixed = false; foreach (var (m, q) in mine) mixed |= q != win; if (!mixed) continue; OaMixed++; foreach (var (m, q) in mine) d.Add((m, win));
                }
                oaOf.Clear(); foreach (var (m, q) in d) oaOf[m] = q; oaFor = tc;
            }
            return oaOf.TryGetValue(n, out s);
        }
        static Surface FanSurfaceOwn(CityMap map, Trims t, int n)
        {
            if (ThruToneOn && ThruTone(map, n, out var tt) > 0f) return tt;
            if (SurveyPatchOn) { var sp = JunctionSurfaces.AtNode(n); if (sp != null && sp.survey && sp.Solved && sp.rule) return JoFillSurface(map, sp); }   // (ROADSALL) what is laid beside a patch (a median's sheet, a nose) wears the patch's asphalt
            if (FanThruOn) return FanThroughSurface(map, t, n);   // (ROADS-2C) the through road's own surface (JunctionOutline.Rules.cs)
            int k = FanKey(t, n);
            if (FanSurfaceOn && t.fanMain != null && t.fanMain[k] >= 0)
            {
                var e = map.edges[t.fanMain[k]];
                return SurfaceOf(e, ArmElevatedAtTrim(map, t, e, t.fanMainNode[k]));
            }
            return IsFresh(map.nodes[n]) ? Surface.AsphaltNew : Surface.AsphaltOld;
        }

        /// <summary>For the audit: an arm's own surface at a junction.</summary>
        public static Surface ArmSurface(CityMap map, Trims t, CityMap.Edge e, int node) =>
            SurfaceOf(e, ArmElevatedAtTrim(map, t, e, node));

        /// <summary>Where a fan's triangles meet and at what height: the node,
        /// or a cluster's members' centroid at their mean height.</summary>
        public static void FanCentre(CityMap map, Trims t, int n, out Vector2 c, out float y)
        {
            // leftover item 4: a bulb is laid round its circle's centre (on the
            // mouth's line, at the node's height)
            if (t != null && t.bulb != null && t.bulbC != null && t.bulb[n]) { c = t.bulbC[n]; y = map.nodeY[n]; return; }
            var cl = t?.ClusterOfNode(n);
            if (cl == null) { c = map.nodes[n]; y = map.nodeY[n]; return; }
            c = Vector2.zero; y = 0f;
            foreach (int m in cl.nodes) { c += map.nodes[m]; y += map.nodeY[m]; }
            c /= cl.nodes.Length; y /= cl.nodes.Length;
        }

        /// <summary>For the audit: each curb-return corner FanCorners decides
        /// (null: not recording).</summary>
        public sealed class CurbRec { public int node, edgeA, edgeB; public float phiDeg, r, rEff, room; public bool arc; }
        public static List<CurbRec> CurbLog;

        static readonly List<(int e, int n)> fanArmIn = new List<(int, int)>(16);

        /// <summary>A cluster's member nodes as interior points of its fan
        /// (plan A11's Steiner points): each at its own height + FanProudM,
        /// relative to <paramref name="origin"/>. Empty for a lone fan. The
        /// centroid alone, at the members' mean, flattened a cluster that
        /// rises across its median: South Boulevard at node 466 stood 0.6 m
        /// under the land graded to its high carriageway.</summary>
        static void FanSteiner(CityMap map, Trims t, int n, Vector3 origin, List<Vector3> into)
        {
            into.Clear();
            var cl = t.ClusterOfNode(n);
            void Put(Vector2 p, float y) => into.Add(new Vector3(p.x - origin.x, y + FanProudM, p.y - origin.z));
            // (round 11, INNERMAJOR: the major pair is found first, so the inside edges' points can keep out of it)
            R11FanMajor(map, t, n, cl, out int mi0, out int pi0, out int mn0, out float majHw0, out Vector2 nP0, out Vector2 endM0, out Vector2 endP0);
            if (cl != null)
            {
                foreach (int m in cl.nodes) Put(map.nodes[m], map.nodeY[m]);
                // the inside edges' own profile
                foreach (int ei in cl.inner)
                {
                    var e = map.edges[ei];
                    if (e.length < 4f) continue;
                    if (R11InnerMajorOn && mi0 >= 0 && R11InnerOutOfMajor(map, e, mi0, pi0, mn0, majHw0, nP0, endM0, endP0, Put)) continue;
                    for (int q = 1; q <= 3; q++) { float s = e.length * q * 0.25f; Put(e.PointAt(s), e.YAt(s)); }
                }
            }
            // Each arm's own profile under the fan (roads pass L7): since the
            // curb returns the arms are trimmed 10-20 m back, and a cone from
            // the node to the mouths cut under a crest's profile - the lattice,
            // pinned 10 cm under the road's profile, came within 0.5-8 cm of the
            // fan (Trade x Tryon, 269 m2 of flicker at range). Two points on
            // each arm's line, at its profile's height, carry the fan along it.
            //
            // THE MAJOR ROAD HELD THROUGH THE JUNCTION (REAL HEIGHTS,
            // 2026-10-25). The fan was triangulated from the centre to each
            // arm's two corners at that arm's own height, level across, so on
            // a real grade the minor arm's mouth was a FLAT triangle from the
            // centre: a through car on a 5% major road drove 5% - flat - 5%
            // across the junction, a crest and a sag (the launch audit's
            // junction-fan spots, 4-6% breaks at 100-110 km/h). AASHTO: the
            // major road's profile and cross-section are held through the
            // intersection and the minor approaches warp to it. So the major
            // pair's own pavement (both edge lines, a hand inside the kerb,
            // every 3 m from the node to its trims) goes in at the major's
            // profile height, and a minor arm's line points stay out of it:
            // the warp lives between the major's edge and the minor's mouth,
            // where traffic turns. PSX_CITY_FANMAJOR=0: off.
            // (a cluster: where its main pair goes through one member node)
            int mi = -1, pi = -1, mn = n;
            if (FanMajorOn && t.fanMain != null && t.fanPartner != null)
            {
                int fk = FanKey(t, n);
                mi = t.fanMain[fk]; pi = t.fanPartner[fk];
                if (mi < 0 || pi < 0 || mi == pi) mi = pi = -1;
                else if (cl != null)
                {
                    mn = t.fanMainNode[fk];
                    var P = map.edges[pi];
                    if (mn < 0 || (P.a != mn && P.b != mn)) mi = pi = -1;
                }
            }
            float majHw = 0f;
            Vector2 nP = map.nodes[mn], endM = nP, endP = nP;
            if (mi >= 0)
            {
                for (int q = 0; q < 2; q++)
                {
                    var A = map.edges[q == 0 ? mi : pi];
                    float tA = Mathf.Min(t.TrimAt(A, mn), A.length);
                    float sEnd = A.a == mn ? tA : A.length - tA;
                    if (q == 0) endM = A.PointAt(sEnd); else endP = A.PointAt(sEnd);
                    for (float d = 1.5f; d <= tA - 0.4f; d += Mathf.Min(3f, Mathf.Max(1f, (tA - 1.9f) * 0.5f)))
                    {
                        float s = A.a == mn ? d : A.length - d;
                        var p = A.PointAt(s);
                        var rgt = LineModel.SectionLeft(A, s);
                        LineModel.Extents(A, s, out float eM, out float eP);
                        majHw = Mathf.Max(majHw, Mathf.Max(eM, eP));
                        float y = A.YAt(s);
                        if (eM > 0.8f) Put(p - rgt * (eM - 0.3f), y);
                        if (eP > 0.8f) Put(p + rgt * (eP - 0.3f), y);
                    }
                }
            }
            // a point inside the major road's pavement (its line from trim to trim)
            bool InMajor(Vector2 q) =>
                mi >= 0 && (DistToSeg(q, nP, endM) < majHw + 0.5f || DistToSeg(q, nP, endP) < majHw + 0.5f);
            int count = cl != null ? cl.nodes.Length : 1;
            for (int k = 0; k < count; k++)
            {
                int m = cl != null ? cl.nodes[k] : n;
                foreach (int ei in map.nodeEdges[m])
                {
                    var e = map.edges[ei];
                    if (e.a == e.b || t.Internal(ei) || t.BranchAt(e, m) >= 0) continue;
                    float trim = t.TrimAt(e, m);
                    if (trim < 5f) continue;
                    bool minor = mi >= 0 && ei != mi && ei != pi;
                    for (int q = 0; q < 2; q++)
                    {
                        float d = trim * (q == 0 ? 0.35f : 0.7f);
                        float s = e.a == m ? d : e.length - d;
                        var p = e.PointAt(s);
                        if (minor && InMajor(p)) continue;
                        Put(p, e.YAt(s) + MtDyAt(map, t, e, s, 0f));
                    }
                }
            }
        }

        static readonly List<Vector2> rfP = new List<Vector2>(128);
        static readonly Dictionary<long, int> rfEdge = new Dictionary<long, int>(256);

        /// <summary>
        /// Inserts the Steiner points (vertex N + 1 + k, after the centre 0 and
        /// the N corners) into a fan's triangles - split in three inside a
        /// triangle, in two across an edge - then flips interior edges to
        /// Delaunay (Lawson), so the surface passes through every member node
        /// at its own height. Triangles stay anticlockwise in map view. A
        /// point outside the ring (or on a corner) is left out.
        /// </summary>
        static void RefineFan(List<FanCorner> corners, Vector2 centre, List<Vector3> steiner, List<int> tris)
        {
            if (steiner == null || steiner.Count == 0 || tris.Count < 3) return;
            // roads pass L8: the same fan is refined by every reader of it in
            // every tile build (BuildJunctions, FanPolyOf after each clear,
            // FanRing, the fan floor): 1,127 refinements for the 25 tiles of
            // Trade & Tryon, 0.7 ms each, a quarter of the ring's build. The
            // result is a function of its inputs alone, so it is kept by them,
            // bit for bit (a near miss is a miss, and refined again).
            ulong key = RefineKey(corners, centre, steiner, tris);
            if (refineCache.TryGetValue(key, out var hit) && hit.Same(rfKeyScratch, tris))
            {
                tris.Clear();
                tris.AddRange(hit.tout);
                return;
            }
            var keyIn = rfKeyScratch.ToArray();
            var trisIn = tris.ToArray();
            RefineFanUncached(corners, centre, steiner, tris);
            if (refineCache.Count >= RefineCacheMax) refineCache.Clear();
            refineCache[key] = new RefineRec { key = keyIn, tin = trisIn, tout = tris.ToArray() };
        }

        sealed class RefineRec
        {
            public int[] key, tin, tout;
            public bool Same(List<int> k, List<int> t)
            {
                if (k.Count != key.Length || t.Count != tin.Length) return false;
                for (int i = 0; i < key.Length; i++) if (key[i] != k[i]) return false;
                for (int i = 0; i < tin.Length; i++) if (tin[i] != t[i]) return false;
                return true;
            }
        }
        const int RefineCacheMax = 8192;
        static readonly Dictionary<ulong, RefineRec> refineCache = new Dictionary<ulong, RefineRec>(1024);
        static readonly List<int> rfKeyScratch = new List<int>(128);

        /// <summary>RefineFan's inputs as bits (the corners' and Steiner
        /// points' plan positions, the centre, the counts) and their hash.</summary>
        static ulong RefineKey(List<FanCorner> corners, Vector2 centre, List<Vector3> steiner, List<int> tris)
        {
            var k = rfKeyScratch;
            k.Clear();
            k.Add(corners.Count); k.Add(steiner.Count);
            k.Add(System.BitConverter.SingleToInt32Bits(centre.x)); k.Add(System.BitConverter.SingleToInt32Bits(centre.y));
            foreach (var c in corners) { k.Add(System.BitConverter.SingleToInt32Bits(c.pos.x)); k.Add(System.BitConverter.SingleToInt32Bits(c.pos.z)); }
            foreach (var s in steiner) { k.Add(System.BitConverter.SingleToInt32Bits(s.x)); k.Add(System.BitConverter.SingleToInt32Bits(s.z)); }
            ulong h = 14695981039346656037UL;
            foreach (int v in k) { h ^= (uint)v; h *= 1099511628211UL; }
            foreach (int v in tris) { h ^= (uint)v; h *= 1099511628211UL; }
            return h;
        }

        static void RefineFanUncached(List<FanCorner> corners, Vector2 centre, List<Vector3> steiner, List<int> tris)
        {
            int N = corners.Count;
            rfP.Clear();
            rfP.Add(Vector2.zero);
            foreach (var k in corners) rfP.Add(new Vector2(k.pos.x, k.pos.z) - centre);
            foreach (var s in steiner) rfP.Add(new Vector2(s.x, s.z) - centre);
            for (int si = 0; si < steiner.Count; si++)
            {
                int vi = N + 1 + si;
                var q = rfP[vi];
                int hit = -1, opp = 0; float best = float.NegativeInfinity;
                bool near = false;
                for (int t = 0; t + 2 < tris.Count; t += 3)
                {
                    Vector2 a = rfP[tris[t]], b = rfP[tris[t + 1]], c = rfP[tris[t + 2]];
                    if ((a - q).sqrMagnitude < 0.0025f || (b - q).sqrMagnitude < 0.0025f || (c - q).sqrMagnitude < 0.0025f) { near = true; break; }
                    float area = Cross2(b - a, c - a);
                    if (area <= 1e-6f) continue;
                    float w0 = Cross2(b - q, c - q) / area, w1 = Cross2(c - q, a - q) / area, w2 = 1f - w0 - w1;
                    float m = Mathf.Min(w0, Mathf.Min(w1, w2));
                    if (m > best) { best = m; hit = t; opp = w0 <= w1 && w0 <= w2 ? 0 : w1 <= w2 ? 1 : 2; }
                }
                if (near || hit < 0 || best < -1e-4f) continue;
                int A = tris[hit], B = tris[hit + 1], C = tris[hit + 2];
                // the share of the triangle's smallest barycentric, as a distance: on an edge within a centimetre
                if (best > 1e-3f)
                {
                    tris[hit + 2] = vi;
                    tris.Add(B); tris.Add(C); tris.Add(vi);
                    tris.Add(C); tris.Add(A); tris.Add(vi);
                    continue;
                }
                int o = opp == 0 ? A : opp == 1 ? B : C;
                int u = opp == 0 ? B : opp == 1 ? C : A;
                int v = opp == 0 ? C : opp == 1 ? A : B;
                tris[hit] = o; tris[hit + 1] = u; tris[hit + 2] = vi;
                tris.Add(o); tris.Add(vi); tris.Add(v);
                // the triangle across (v, u), if the edge is not the ring's
                for (int t = 0; t + 2 < tris.Count; t += 3)
                {
                    for (int r = 0; r < 3; r++)
                    {
                        if (tris[t + r] != v || tris[t + (r + 1) % 3] != u) continue;
                        int w = tris[t + (r + 2) % 3];
                        tris[t] = v; tris[t + 1] = vi; tris[t + 2] = w;
                        tris.Add(vi); tris.Add(u); tris.Add(w);
                        t = tris.Count;   // done
                        break;
                    }
                }
            }
            // Lawson: flip each interior edge whose opposite vertex lies inside
            // the other triangle's circumcircle, while the quad stays convex
            for (int flips = 0; flips < 300; flips++)
            {
                rfEdge.Clear();
                for (int t = 0; t + 2 < tris.Count; t += 3)
                    for (int r = 0; r < 3; r++)
                        rfEdge[((long)tris[t + r] << 20) | (long)tris[t + (r + 1) % 3]] = t;
                bool flipped = false;
                for (int t = 0; t + 2 < tris.Count && !flipped; t += 3)
                    for (int r = 0; r < 3; r++)
                    {
                        int u = tris[t + r], v = tris[t + (r + 1) % 3], w1 = tris[t + (r + 2) % 3];
                        if (!rfEdge.TryGetValue(((long)v << 20) | (long)u, out int t2) || t2 == t) continue;
                        int w2 = -1;
                        for (int r2 = 0; r2 < 3; r2++) if (tris[t2 + r2] != u && tris[t2 + r2] != v) w2 = tris[t2 + r2];
                        if (w2 < 0 || w2 == w1) continue;
                        Vector2 pu = rfP[u], pv = rfP[v], p1 = rfP[w1], p2 = rfP[w2];
                        if (InCircle(pu, pv, p1, p2) <= 1e-4f) continue;
                        // the two new triangles (u, w2, w1) and (w2, v, w1) must both stand
                        if (Cross2(p2 - pu, p1 - pu) <= 1e-5f || Cross2(pv - p2, p1 - p2) <= 1e-5f) continue;
                        tris[t] = u; tris[t + 1] = w2; tris[t + 2] = w1;
                        tris[t2] = w2; tris[t2 + 1] = v; tris[t2 + 2] = w1;
                        flipped = true;
                        break;
                    }
                if (!flipped) break;
            }
        }

        /// <summary>Positive where d lies inside the circle through the
        /// anticlockwise triangle a, b, c.</summary>
        static float InCircle(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float adx = a.x - d.x, ady = a.y - d.y, bdx = b.x - d.x, bdy = b.y - d.y, cdx = c.x - d.x, cdy = c.y - d.y;
            return (adx * adx + ady * ady) * (bdx * cdy - cdx * bdy)
                 - (bdx * bdx + bdy * bdy) * (adx * cdy - cdx * ady)
                 + (cdx * cdx + cdy * cdy) * (adx * bdy - bdx * ady);
        }

        /// <summary>A fan's vertex i in its own frame: 0 the centre, 1..N the
        /// corners, then the Steiner points.</summary>
        static Vector3 FanVertex(int i, Vector3 centre, List<FanCorner> corners, List<Vector3> steiner) =>
            i == 0 ? centre : i <= corners.Count ? corners[i - 1].pos : steiner[i - corners.Count - 1];

        /// <summary>For the JUNCTIONS report: a fan's triangulation checked
        /// against its ring - the ring's area (shoelace), the triangles'
        /// (all anticlockwise: a face-down one counts negative), how many
        /// Steiner points went in, and how far the surface stands off each
        /// member node's own height.</summary>
        public struct FanCheckResult { public float ringArea, triArea, worstNodeDy; public int tris, folded, steiner, steinerUsed; }
        public static FanCheckResult FanCheck(CityMap map, Trims t, int n)
        {
            var r = new FanCheckResult();
            var ring = new List<FanCorner>(16); var tris = new List<int>(64); var st = new List<Vector3>(4);
            FanCorners(map, t, n, Vector3.zero, ring);
            if (ring.Count < 3) return r;
            FanCentre(map, t, n, out var c, out float cy);
            FanTriangles(ring, c, tris);
            FanSteiner(map, t, n, Vector3.zero, st);
            RefineFan(ring, c, st, tris);
            for (int i = 0; i < ring.Count; i++)
            {
                var a = ring[i].pos; var b = ring[(i + 1) % ring.Count].pos;
                r.ringArea += 0.5f * (a.x * b.z - b.x * a.z);
            }
            var centre = new Vector3(c.x, cy + FanProudM, c.y);
            var used = new HashSet<int>();
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                Vector3 a = FanVertex(tris[i], centre, ring, st), b = FanVertex(tris[i + 1], centre, ring, st), d = FanVertex(tris[i + 2], centre, ring, st);
                float ar = 0.5f * Cross2(new Vector2(b.x - a.x, b.z - a.z), new Vector2(d.x - a.x, d.z - a.z));
                r.triArea += ar; r.tris++;
                if (ar < -1e-4f) r.folded++;
                for (int k = 0; k < 3; k++) if (tris[i + k] > ring.Count) used.Add(tris[i + k]);
            }
            r.steiner = st.Count; r.steinerUsed = used.Count;
            // the surface over each member node against its height
            var cl = t.ClusterOfNode(n);
            if (cl != null)
                foreach (int m in cl.nodes)
                {
                    var q = map.nodes[m];
                    float bestW = float.NegativeInfinity, y = float.NaN;
                    for (int i = 0; i + 2 < tris.Count; i += 3)
                    {
                        Vector3 a = FanVertex(tris[i], centre, ring, st), b = FanVertex(tris[i + 1], centre, ring, st), d = FanVertex(tris[i + 2], centre, ring, st);
                        float area = Cross2(new Vector2(b.x - a.x, b.z - a.z), new Vector2(d.x - a.x, d.z - a.z));
                        if (area <= 1e-6f) continue;
                        var qa = new Vector2(a.x, a.z); var qb = new Vector2(b.x, b.z); var qd = new Vector2(d.x, d.z);
                        float w0 = Cross2(qb - q, qd - q) / area, w1 = Cross2(qd - q, qa - q) / area, w2 = 1f - w0 - w1;
                        float mw = Mathf.Min(w0, Mathf.Min(w1, w2));
                        if (mw > bestW) { bestW = mw; y = w0 * a.y + w1 * b.y + w2 * d.y; }
                    }
                    if (!float.IsNaN(y)) r.worstNodeDy = Mathf.Max(r.worstNodeDy, Mathf.Abs(y - FanProudM - map.nodeY[m]));
                }
            return r;
        }

        // ---- the lattice under the fans -------------------------------------
        /// <summary>How far under a fan's own surface a lattice corner inside
        /// it is held: the corridor's sink plus a margin for the two meshes'
        /// different triangles between the 8 m corners.</summary>
        const float FanFloorM = CityElevation.CorridorSink + 0.04f;
        /// <summary>The most a corner is lowered, and how far inside the
        /// fan's ring it must lie: the lattice past a fan's edge is the
        /// verge's and the ledge audit's, and a deeper dip there showed as a
        /// ledge beside a clipped arm (East 13th Street at North College).</summary>
        const float FanFloorMaxDropM = 0.12f, FanFloorInsetM = 0.75f;
        /// <summary>Roads pass L8: a corner this far inside (or more) is held
        /// FanFloorDeepM under, lowered at most FanFloorDeepDropM; between the
        /// inset and here the two grade from the edge band's values.</summary>
        const float FanFloorDeepAtM = 2f, FanFloorDeepM = 0.28f, FanFloorDeepDropM = 0.30f, BulbBenchM = 12f;
        sealed class FanFloorRec { public Vector3[] tris; public Vector2[] ring; public float x0, z0, x1, z1; public bool bulb, survey; public Vector2 bc, bdir; public float by, bg, bR; }
        static readonly List<FanFloorRec> fanFloors = new List<FanFloorRec>(32);
        static readonly Dictionary<int, FanFloorRec> fanFloorCache = new Dictionary<int, FanFloorRec>(1024);
        static Trims fanFloorTrims;

        /// <summary>
        /// THE LATTICE UNDER THE FANS (roads pass L7). The lattice is pinned
        /// 10 cm under the nearest road's PROFILE; a fan is its own surface (a
        /// cone from the node, through each arm's profile points, to the
        /// mouths and curb returns), and since the curb returns made fans
        /// 10-20 m deep it lay 0.5-8 cm over the lattice in places (Trade x
        /// Tryon: 269 m2, flicker at range) and under it in others (the turning
        /// movements' samples met land first: 160 T1 arcs). Before the ground
        /// is laid, every fan within reach of the tile is triangulated - once
        /// per trims, always here, where the tile's clip table is still empty,
        /// so the answer never depends on which tile asked first - and a
        /// lattice corner at least <see cref="FanFloorInsetM"/> inside one is
        /// held <see cref="FanFloorM"/> under it, lowered by at most
        /// <see cref="FanFloorMaxDropM"/>.
        /// </summary>
        static void PrepareFanFloor(CityMap map, Trims trims, Vector2 min, Vector2 max)
        {
            foreach (var _ in PrepareFanFloorSteps(map, trims, min, max)) { }
        }

        /// <summary><see cref="PrepareFanFloor"/> a fan a step (city-build-hitches,
        /// 2026-10-29: the job's first step triangulated every fan within 50 m
        /// of the tile the cache did not hold, up to 62 ms in the editor). The
        /// fans are worked out where the clip table is empty, each the same
        /// whenever it is (the cache's own reason), so a step between two
        /// changes nothing. With <see cref="FineSteps"/> off, one step.</summary>
        static IEnumerable<int> PrepareFanFloorSteps(CityMap map, Trims trims, Vector2 min, Vector2 max)
        {
            fanFloors.Clear();
            if (trims == null) yield break;
            if (fanFloorTrims != trims) { fanFloorCache.Clear(); fanFloorTrims = trims; }
            var segs = new HashSet<int>();
            map.EdgeSegsInRect(min - Vector2.one * 50f, max + Vector2.one * 50f, segs);
            var seen = new HashSet<int>();
            List<FanCorner> ring = null; List<int> tris = null; List<Vector3> st = null;
            bool computed = false;
            foreach (int packed in segs)
            {
                var e = map.edges[packed >> 12];
                for (int end = 0; end < 2; end++)
                {
                    int n = end == 0 ? e.a : e.b;
                    if (!trims.patch[n]) continue;
                    int fk = FanKey(trims, n);
                    if (!seen.Add(fk)) continue;
                    if (!fanFloorCache.TryGetValue(fk, out var rec))
                    {
                        if (ring == null) { ring = new List<FanCorner>(32); tris = new List<int>(96); st = new List<Vector3>(16); }
                        computed = true;
                        rec = null;
                        FanCorners(map, trims, fk, Vector3.zero, ring);
                        if (ring.Count >= 3)
                        {
                            FanCentre(map, trims, fk, out var c, out float cy);
                            FanTriangles(ring, c, tris);
                            FanSteiner(map, trims, fk, Vector3.zero, st);
                            RefineFan(ring, c, st, tris);
                            if (tris.Count >= 3)
                            {
                                var centre = new Vector3(c.x, cy + FanProudM, c.y);
                                rec = new FanFloorRec { tris = new Vector3[tris.Count], ring = new Vector2[ring.Count], bulb = trims.bulb != null && trims.bulb[fk],
                                                        x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue };
                                for (int i = 0; i < tris.Count; i++)
                                {
                                    var v = FanVertex(tris[i], centre, ring, st);
                                    rec.tris[i] = v;
                                    rec.x0 = Mathf.Min(rec.x0, v.x); rec.x1 = Mathf.Max(rec.x1, v.x);
                                    rec.z0 = Mathf.Min(rec.z0, v.z); rec.z1 = Mathf.Max(rec.z1, v.z);
                                }
                                for (int i = 0; i < ring.Count; i++) rec.ring[i] = new Vector2(ring[i].pos.x, ring[i].pos.z);
                                // a bulb (L8) benches the land round it down to its plane
                                if (rec.bulb && BulbPlane(map, trims, fk, out rec.bc, out rec.by, out rec.bg, out rec.bdir, out rec.bR))
                                {
                                    rec.x0 = Mathf.Min(rec.x0, rec.bc.x - rec.bR - BulbBenchM); rec.x1 = Mathf.Max(rec.x1, rec.bc.x + rec.bR + BulbBenchM);
                                    rec.z0 = Mathf.Min(rec.z0, rec.bc.y - rec.bR - BulbBenchM); rec.z1 = Mathf.Max(rec.z1, rec.bc.y + rec.bR + BulbBenchM);
                                }
                                else rec.bulb = false;
                            }
                        }
                        fanFloorCache[fk] = rec;
                        if (FineSteps) { yield return 0; stepPhase = 0; stepItem = fk; stepPart = 30; }   // city-build-hitches: a fan a step
                    }
                    if (rec == null) continue;
                    if (rec.x1 < min.x - 8f || rec.x0 > max.x + 8f || rec.z1 < min.y - 8f || rec.z0 > max.y + 8f) continue;
                    fanFloors.Add(rec);
                }
            }
            // (road-surface round 2) a junction built as one surface is its own floor: the lattice under its fill (former
            // land too: a paved gore, a painted triangle) is held under it as under a fan
            if (RoadSurfaceOn)
                foreach (var b in JunctionSurfaces.All)
                {
                    if (!b.Solved || b.res.tris.Count < 3) continue;
                    var rec = b.floor as FanFloorRec;
                    if (rec == null)
                    {
                        var r = b.res; var o = b.origin;
                        rec = new FanFloorRec { tris = new Vector3[r.tris.Count], ring = new Vector2[r.outline.Count], x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue, survey = b.survey };
                        for (int i = 0; i < r.tris.Count; i++)
                        {
                            var p = r.fillVerts[r.tris[i]]; var v = new Vector3(p.x + o.x, r.fillY[r.tris[i]], p.y + o.y);
                            rec.tris[i] = v;
                            rec.x0 = Mathf.Min(rec.x0, v.x); rec.x1 = Mathf.Max(rec.x1, v.x); rec.z0 = Mathf.Min(rec.z0, v.z); rec.z1 = Mathf.Max(rec.z1, v.z);
                        }
                        for (int i = 0; i < r.outline.Count; i++) rec.ring[i] = r.outline[i] + o;
                        b.floor = rec;
                    }
                    if (rec.x1 < min.x - 8f || rec.x0 > max.x + 8f || rec.z1 < min.y - 8f || rec.z0 > max.y + 8f) continue;
                    fanFloors.Add(rec);
                }
            // what was sectioned here had no clip table: the build sections again
            if (computed) { ClearSectionCaches(); fanPolys.Clear(); fanStructure.Clear(); }
        }

        /// <summary>A lattice corner's height held under any fan it lies well inside.</summary>
        static float FanFloor(float x, float z, float y)
        {
            float y0 = y;
            var q = new Vector2(x, z);
            foreach (var f in fanFloors)
            {
                // a bulb (L8): every corner within its radius and BulbBenchM (12 m:
                // every lattice triangle that reaches the disc has all three corners
                // in it) past
                // it held under its plane, however deep - the land round a
                // cul-de-sac is graded to it (the street's corridor is not as wide)
                if (f.bulb)
                {
                    if ((q - f.bc).sqrMagnitude < (f.bR + BulbBenchM) * (f.bR + BulbBenchM))
                    {
                        float py = f.by + f.bg * Vector2.Dot(q - f.bc, f.bdir) + FanProudM - FanFloorM;
                        if (py < y) y = py;
                    }
                    continue;
                }
                float inset = FanFloorInsetM;
                if (x < f.x0 + inset || x > f.x1 - inset || z < f.z0 + inset || z > f.z1 - inset) continue;
                var T = f.tris;
                for (int i = 0; i + 2 < T.Length; i += 3)
                {
                    Vector3 a = T[i], b = T[i + 1], c = T[i + 2];
                    float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(d) < 1e-6f) continue;
                    float w1 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d;
                    float w2 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
                    float w3 = 1f - w1 - w2;
                    if (w1 < -1e-4f || w2 < -1e-4f || w3 < -1e-4f) continue;
                    // well inside the ring, not at its edge
                    float dmin2 = float.MaxValue;
                    var R = f.ring;
                    for (int k = 0; k < R.Length; k++)
                    {
                        Vector2 p0 = R[k], p1 = R[(k + 1) % R.Length], dd = p1 - p0;
                        float L2 = dd.sqrMagnitude;
                        float u = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q - p0, dd) / L2) : 0f;
                        dmin2 = Mathf.Min(dmin2, (q - (p0 + dd * u)).sqrMagnitude);
                    }
                    if (dmin2 < inset * inset) break;
                    // roads pass L8: deeper the further in (the lattice's 8 m
                    // triangles and the fan's own part furthest there; 549-674
                    // m2 of T1 lattice still lay 0.5-8 cm under after L7), the
                    // edge band as L7 left it
                    float deepT = Mathf.InverseLerp(inset, FanFloorDeepAtM, Mathf.Sqrt(dmin2));
                    float fy = w1 * a.y + w2 * b.y + w3 * c.y - Mathf.Lerp(FanFloorM, FanFloorDeepM, deepT);
                    // (PATCH-6) a survey patch paves land the map left as ground (a gore, a median): a corner well inside it goes
                    // under its surface however far (n3675, n5008: grass standing on the road); its edge band as before
                    if (fy < y) y = Mathf.Max(fy, y0 - (f.survey && deepT >= 1f ? 50f : Mathf.Lerp(FanFloorMaxDropM, FanFloorDeepDropM, deepT)));
                    break;
                }
            }
            return y;
        }

        /// <summary>For the coverage audit: a fan's (or a cluster's, for its
        /// lowest member) whole ring of corners in order, world space; empty
        /// where the node draws none.</summary>
        public static void FanRingPoints(CityMap map, Trims t, int n, List<Vector3> into)
        {
            into.Clear();
            if (!t.patch[n] || FanKey(t, n) != n) return;
            var ring = new List<FanCorner>(16);
            FanCorners(map, t, n, Vector3.zero, ring);
            foreach (var k in ring) into.Add(k.pos);
        }

        /// <summary>A perimeter piece's outward direction at one of its ends:
        /// on a curb return's vertex the mean of the two pieces' (so their
        /// verges share that cross-section - no sliver over, no wedge open),
        /// else the piece's own.</summary>
        static Vector2 RingOut(List<FanCorner> ring, int i, Vector2 own, bool atStart)
        {
            int n = ring.Count;
            var k = ring[i];
            if (!k.arc) return own;
            var o = ring[atStart ? (i + n - 1) % n : (i + 1) % n];
            var d = atStart ? new Vector2(k.pos.x - o.pos.x, k.pos.z - o.pos.z) : new Vector2(o.pos.x - k.pos.x, o.pos.z - k.pos.z);
            float len = d.magnitude;
            if (len < 0.05f) return own;
            var other = new Vector2(d.y, -d.x) / len;
            var m = own + other;
            return m.sqrMagnitude > 1e-4f ? m.normalized : own;
        }

        // ---- a median's nose filled at grade (launch spot, 11-05 night) ------

        /// <summary>
        /// LAUNCH SPOT, QUEENS ROAD AT QUEENS ROAD EAST / SHARON ROAD (n1230,
        /// 11-05 night). Queens Road's two carriageways (e7276 SB in, e11230 NB
        /// out) meet at the junction with a wide grass median between them. Its
        /// nose - from the fan's curb return back to where the wide-median grass
        /// (CurbMedian) begins, 4-5 m up each ribbon - was the bare lattice,
        /// 15-19 cm under the pavement round it: the fan's chord verge and the
        /// ribbons' median verges fall to it, and the grass's ray stops at the
        /// fan. A U-turn round the nose put the inside wheels into the hole
        /// (RL off 0.28 s at 50 km/h, the car rolling 7 deg). Here the nose is
        /// one sheet of grass at the edges' grade (an inch down, the verge's
        /// lip): the fan's ring round the nose, each carriageway's median edge
        /// <see cref="NoseFillUpM"/> back from its drawn end (tucked
        /// <see cref="NoseFillUnderM"/> under it), heights from the pavement it
        /// meets, so it slopes from one carriageway to the other as the grass
        /// behind it does. Keyed to the export it was checked on.
        /// PSX_CITY_NOSE_FILL=0: as before.
        /// </summary>
        public static bool NoseFillOn = System.Environment.GetEnvironmentVariable("PSX_CITY_NOSE_FILL") != "0";
        const uint NoseFillGraph = 0xb2aa3453u;
        static readonly int[] NoseFillNodes = { 1230 };
        const float NoseFillUpM = 6f, NoseFillStepM = 1f, NoseFillUnderM = 0.15f;
        /// <summary>For the probes: noses filled and their triangles since the reset.</summary>
        public static int NoseFills, NoseFillTris;

        /// <summary>
        /// MEDIAN NOSES CITY-WIDE (night 11-06). The census (Editor
        /// CityNoseCensus) found the n1230 hole at 67 of the 124 junction
        /// noses on the export (median 22 cm deep): wherever a divided
        /// street's carriageways meet a fan, the island or the wide grass
        /// stops where its ray meets the fan (CurbMedian), and the fan's chord
        /// verge and the ribbons' median verges fall to the lattice. Every
        /// such nose is now filled at grade as n1230's was - one in, one out,
        /// one road, under 120 deg apart (CurbRadiusAt's own nose), the fan's
        /// ring round it unbroken by a mouth - out to <see cref="NoseAllUpM"/>
        /// back. Not: Barriered roads (their cable, Jersey and unions), the
        /// refuge pairs, ramps and decks, Five Points' flush nose
        /// (NoseFlushAt's scope). PSX_CITY_NOSE_ALL=0: n1230 only, as 522fa8c3.
        /// </summary>
        public static bool NoseAllOn = System.Environment.GetEnvironmentVariable("PSX_CITY_NOSE_ALL") != "0";
        const float NoseAllUpM = 8f;
        /// <summary>For the probes: noses skipped because their outline crossed itself.</summary>
        public static int NoseFillTangled;

        static bool NoseFillNode(CityMap map, int n)
        {
            if (!NoseFillOn) return false;
            if (NoseAllOn) return true;   // the nose test is NoseFill's own
            if (map.listHash != NoseFillGraph) return false;
            foreach (int k in NoseFillNodes) if (k == n) return true;
            return false;
        }

        /// <summary>A carriageway whose nose the city-wide fill lays: a named
        /// one-way surface street (not a ramp, deck, tunnel, Barriered road or
        /// refuge pair).</summary>
        static bool NoseAllClass(CityMap.Edge e) =>
            e.oneway && !e.link && !e.bridge && !e.tunnel && e.a != e.b && !string.IsNullOrEmpty(e.name) && !Barriered(e)
            && LineModel.RefugeOf(e.index) == null;

        /// <summary>The arm's direction out of node n, read 6 m out (as the census).</summary>
        static Vector2 NoseArmOut(CityMap.Edge e, int n)
        {
            float s = e.a == n ? Mathf.Min(6f, e.length) : Mathf.Max(0f, e.length - 6f);
            var v = e.PointAt(s) - (e.a == n ? e.PointAt(0f) : e.PointAt(e.length));
            return v.sqrMagnitude > 1e-6f ? v.normalized : (e.a == n ? e.TangentAt(0f) : -e.TangentAt(e.length));
        }

        /// <summary>The outline's segments cross (a split's carriageways drawn
        /// into each other): no fill, the triangles would not lie in it.</summary>
        static bool Tangled(List<Vector3> poly)
        {
            int N = poly.Count;
            for (int i = 0; i < N; i++)
            {
                Vector2 a = new Vector2(poly[i].x, poly[i].z), b = new Vector2(poly[(i + 1) % N].x, poly[(i + 1) % N].z);
                for (int j = i + 2; j < N; j++)
                {
                    if (i == 0 && j == N - 1) continue;
                    Vector2 c = new Vector2(poly[j].x, poly[j].z), d = new Vector2(poly[(j + 1) % N].x, poly[(j + 1) % N].z);
                    float d1 = Cross2(b - a, c - a), d2 = Cross2(b - a, d - a), d3 = Cross2(d - c, a - c), d4 = Cross2(d - c, b - c);
                    if (((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) && ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f))) return true;
                }
            }
            return false;
        }

        static readonly List<Vector3> noseRing = new List<Vector3>(48), noseTry = new List<Vector3>(48);

        static void NoseFill(CityMap map, Trims trims, TileMeshes tm, int n, List<FanCorner> corners)
        {
            // the carriageway in (A, ending here) and out (B, starting here)
            bool all = NoseAllOn && !(map.listHash == NoseFillGraph && n == 1230);
            if (!all)
            {
                if (map.listHash == NoseFillGraph && System.Array.IndexOf(NoseFillNodes, n) >= 0) NoseFillOne(map, trims, tm, n, corners, null, null, NoseFillUpM);
                return;
            }
            // Five Points keeps its flush nose (NoseFlushAt)
            if (NoseFlushOn && InR23Scope(map.nodes[n])) return;
            // every node of the fan's cluster (a cluster is drawn by its lowest member)
            noseMembers.Clear(); noseMembers.Add(n);
            foreach (var k in corners) if (k.node >= 0 && !noseMembers.Contains(k.node)) noseMembers.Add(k.node);
            foreach (int m in noseMembers)
            {
                if (map.listHash == NoseFillGraph && m == 1230) continue;   // NoseFill, as shipped
                foreach (int i in map.nodeEdges[m])
                    foreach (int j in map.nodeEdges[m])
                    {
                        var a = map.edges[i]; var b = map.edges[j];
                        if (a == b || !SameRoad(a, b) || !a.oneway || !b.oneway || a.a == a.b || b.a == b.b || a.b != m || b.a != m) continue;
                        if (!NoseAllClass(a) || !NoseAllClass(b) || a.ElevatedAt(a.length) || b.ElevatedAt(0f)) continue;
                        if (Vector2.Angle(NoseArmOut(a, m), NoseArmOut(b, m)) >= 120f) continue;
                        NoseSheet(map, trims, tm, m, a, b, corners);
                    }
            }
        }
        static readonly List<int> noseMembers = new List<int>(8);

        /// <summary>A node with no fan (a split drawn mitred: the two-way road
        /// parts into its carriageways): its median nose's sheet (BuildJunctions).</summary>
        static void NoseSheetsAt(CityMap map, Trims trims, TileMeshes tm, int n)
        {
            if (!NoseFillOn || !NoseAllOn || (NoseFlushOn && InR23Scope(map.nodes[n]))) return;
            var ne = map.nodeEdges[n];
            if (ne == null || ne.Count < 3) return;
            foreach (int i in ne)
                foreach (int j in ne)
                {
                    var a = map.edges[i]; var b = map.edges[j];
                    if (a == b || !SameRoad(a, b) || !a.oneway || !b.oneway || a.a == a.b || b.a == b.b || a.b != n || b.a != n) continue;
                    if (!NoseAllClass(a) || !NoseAllClass(b) || a.ElevatedAt(a.length) || b.ElevatedAt(0f)) continue;
                    if (Vector2.Angle(NoseArmOut(a, n), NoseArmOut(b, n)) >= 120f) continue;
                    NoseSheet(map, trims, tm, n, a, b, null);
                }
        }

        /// <summary>
        /// THE NOSE'S SHEET (night 11-06). From the nose - the fan's ring round
        /// it, or at a split the point where the carriageways' median edges
        /// part - back along both median edges, stations every metre: each
        /// edge an inch under its drawn height (read off the drawn outline, so
        /// the crossfall is its own), tucked under the pavement, and the middle
        /// between them at the two edges' grade. It runs back until the
        /// island (CurbMedian) has taken over - the first station where the
        /// island's own test passes (the ray out of the edge meets the twin,
        /// no fan first, past a split's setback) - and
        /// <see cref="NoseSheetPastM"/> on, under the island's ramp. Where no
        /// island follows within <see cref="NoseSheetSeekM"/> (a median wider
        /// than the island's reach, a twin of another class) the sheet is
        /// held at grade for <see cref="NoseSheetFlatM"/>, then its middle
        /// ramps down to a hair under the land over <see cref="NoseSheetRampM"/>
        /// (as GoreFillAt), so it meets the ditch behind with no step.
        /// </summary>
        const float NoseSheetPastM = 3f, NoseSheetSeekM = 30f, NoseSheetFlatM = 6f, NoseSheetRampM = 6f;
        public static int NoseSheets, NoseSheetTris, NoseSheetsNoIsland, NoseSheetsCut;
        /// <summary>The sheet's edges under the pavement edge (an inch is the verge's lip; the
        /// sheet is tucked under the edge, so it reads nearer the road's own level).</summary>
        const float NoseSheetDropM = 0.015f;

        /// <summary>Noses kept as live on the export checked (graph NoseFillGraph):
        /// n5212 (West Boulevard, a 22 m split with a fan) - its sheet left a new
        /// 25 cm step onto the land beside node 14126 (sweep e15027/e15032 -> e15034);
        /// n6815 (South Trade Street) - the split's tip pit, 47 cm deep live, read
        /// 3.6 cm worse beside the sheet (sweep e5190 -> e17334).</summary>
        static readonly int[] NoseSheetSkip = { 5212, 6815 };

        static void NoseSheet(CityMap map, Trims trims, TileMeshes tm, int n, CityMap.Edge A, CityMap.Edge B, List<FanCorner> corners)
        {
            // spots kept as live on this export (NoseSheetSkip)
            if (map.listHash == NoseFillGraph && System.Array.IndexOf(NoseSheetSkip, n) >= 0) return;
            float tA = trims.TrimAt(A, n), tB = trims.TrimAt(B, n);
            // A arrives (s falls toward n), B leaves (s grows from n); both median sides are +1 (the left)
            float SA(float d) => Mathf.Max(0f, A.length - tA - d);
            float SB(float d) => Mathf.Min(B.length, tB + d);
            if (MsOwns(A, SA(1f)) && MsOwns(B, SB(1f))) return;   // (MEDIANS-1222) CityMeshes.MedianSolid.cs lays the whole strip
            Vector2 EdgeP(CityMap.Edge e, float s, float under)
            {
                LineModel.Extents(e, s, out _, out float eP);
                return e.PointAt(s) + LineModel.SectionLeft(e, s) * (eP - under);
            }
            bool InPave(CityMap.Edge e, Vector2 q)
            {
                CityElevation.ProjectOn(e, q, out float sq);
                LineModel.Extents(e, sq, out float eM, out float eP);
                float lat = Vector2.Dot(q - e.PointAt(sq), LineModel.SectionLeft(e, sq));
                return lat > -eM - 0.05f && lat < eP + 0.05f;
            }
            // where the median edges part: 0 at a fan (the ring closes the nose), else the first
            // distance out at which each leaves the other's pavement (a split's carriageways overlap)
            float d0 = 0f;
            bool ring = corners != null && RingBetween(corners, tm.origin, A.index, B.index);
            if (corners != null && !ring) return;   // a mouth between them: no nose
            if (!ring)
            {
                d0 = -1f;
                for (float d = 0f; d < 25f; d += 0.25f)
                    if (!InPave(B, EdgeP(A, SA(d), 0f)) && !InPave(A, EdgeP(B, SB(d), 0f))) { d0 = d; break; }
                if (d0 < 0f) return;
            }
            // DOT-2 (PSX_CITY_DOTMARKS): where a crosswalk crosses either carriageway at this nose, the nose up to 0.6 m past
            // its far line is a flush concrete cut (the median's grass and island begin behind it)
            float dotCut = corners != null ? Mathf.Max(CitySignals.DotCrosswalkReach(A, n), CitySignals.DotCrosswalkReach(B, n)) : 0f;
            if (dotCut > 0f) CitySignals.DotNoseCuts++;
            // DOT-3 item 3 (PSX_CITY_DOTNOSE=1): the median begins behind the stop bar - the nose's first metres up to it are
            // the junction's asphalt, not grass or concrete (CityMeshes.DotNose.cs)
            float dotPave = corners != null ? DotNosePaveTo(map, trims, A, B, n) : 0f;
            // where the island takes over
            bool split = SplitNode(map, A, n);
            bool islandClass = CurbMedianOn && CurbMedianEdge(map, A) && CurbMedianEdge(map, B);
            float dIsl = -1f;
            if (islandClass)
                for (float d = d0 + 1f; d <= d0 + NoseSheetSeekM; d += 1f)
                {
                    if (split && d < CurbMedianSplitSetbackM) continue;
                    if (IslandFrom(map, trims, A, SA(d)) && IslandFrom(map, trims, A, SA(d + 1f))) { dIsl = d; break; }
                }
            // the cross line from edge to edge meets another road's pavement
            // first: a turn lane, a side street or driveway meeting the twin, the
            // next junction's fan. Not the road itself where it parts (a split's
            // two-way ribbon and its painted gore lie over the sheet's first
            // metres: their pavement stands on it)
            bool Blocked(float dd)
            {
                var pa = EdgeP(A, SA(dd), 0f); var pb = EdgeP(B, SB(dd), 0f);
                float L = Vector2.Distance(pa, pb);
                if (L < 0.5f) return false;
                float ya = OutlineEdgeY(map, trims, A, pa, A.YAt(SA(dd)));
                GatherNear(map, pa, pb, 1f);
                ClearRun(map, trims, pa, (pb - pa) / L, ya, L, out _, out float er, out bool fan);
                if (float.IsNaN(er) || er >= L - 0.3f) return false;
                if (fan) return true;
                int blk = clearRunBlockEdge;
                if (blk < 0 || blk == B.index || blk == A.index) return false;
                var o = map.edges[blk];
                return !(o.name == A.name && !o.oneway && (o.a == n || o.b == n));
            }
            float dEnd = dIsl >= 0f ? Mathf.Max(dIsl, d0 + 1f) + NoseSheetPastM : d0 + NoseSheetFlatM + NoseSheetRampM;
            // no station across other pavement: the sheet ends at the last one clear
            bool cut = false;
            for (float d = d0 + NoseFillStepM; d < dEnd + NoseFillStepM - 1e-3f; d += NoseFillStepM)
            {
                float dd = Mathf.Min(d, dEnd);
                if (Blocked(dd)) { dEnd = Mathf.Max(d0, dd - NoseFillStepM); cut = true; break; }
            }
            // where no island takes over (or another road cut the sheet short) the
            // middle ramps down to a hair under the land over its last metres, so
            // it meets the ditch with no step; under an island it runs on at grade
            bool islandAtEnd = dIsl >= 0f && !cut && IslandFrom(map, trims, A, SA(dEnd - 0.5f));
            float rampM = islandAtEnd ? 0f : Mathf.Min(NoseSheetRampM, 0.5f * (dEnd - d0));
            if (dIsl < 0f) NoseSheetsNoIsland++;
            if (cut) NoseSheetsCut++;
            if (NoseRingLog != null) lock (NoseRingLog) NoseSheetLog[$"{n}:{A.index}:{B.index}"] = $"d0 {d0:0.00} island {dIsl:0.0} end {dEnd:0.0} cut {cut} ring {ring} split {split} class {islandClass}";
            Vector3 V(CityMap.Edge e, float s)
            {
                var q = EdgeP(e, s, NoseFillUnderM);
                return UnderPave(map, trims, new Vector3(q.x, OutlineEdgeY(map, trims, e, EdgeP(e, s, 0f), e.YAt(s)) - NoseSheetDropM, q.y));
            }
            string tagWas = groundTag;
            if (groundLog != null) groundTag = $"nose sheet node {n} e{A.index}/e{B.index}";
            noseTriConc = MedianConcreteWays.Contains(A.wayId) ? 1 : 0;
            int tris = 0;
            try
            {
                var a0 = V(A, SA(d0)); var b0 = V(B, SB(d0));
                var c0 = UnderPave(map, trims, Vector3.Lerp(a0, b0, 0.5f));
                if (ring)
                {
                    // the ring round the nose down to the first station
                    // the ring, then the first station's edge points and middle; where
                    // that outline crosses itself, the ring and the middle alone
                    var poly = new List<Vector3>(noseRing.Count + 4);
                    for (int attempt = 0; attempt < 2; attempt++)
                    {
                        poly.Clear();
                        foreach (var r in noseRing) poly.Add(UnderPave(map, trims, new Vector3(r.x, r.y - NoseSheetDropM, r.z)));
                        if (attempt == 0) { poly.Add(b0); poly.Add(c0); poly.Add(a0); } else poly.Add(c0);
                        for (int i = poly.Count - 1; i > 0; i--)
                            if (new Vector2(poly[i].x - poly[i - 1].x, poly[i].z - poly[i - 1].z).sqrMagnitude < 0.01f) poly.RemoveAt(i);
                        if (poly.Count >= 3 && !Tangled(poly)) { int cw0 = noseTriConc; if (dotCut > 0f) noseTriConc = 1; if (dotPave > 0f) noseTriConc = 2; try { tris += EarFill(map, tm, poly); } finally { noseTriConc = cw0; } break; }
                        if (attempt == 1 && poly.Count >= 3) NoseFillTangled++;
                    }
                }
                else { a0 = c0; b0 = c0; }   // the point where the edges part
                for (float d = d0 + NoseFillStepM; d < dEnd + NoseFillStepM - 1e-3f; d += NoseFillStepM)
                {
                    float dd = Mathf.Min(d, dEnd);
                    var a1 = V(A, SA(dd)); var b1 = V(B, SB(dd));
                    var c1 = Vector3.Lerp(a1, b1, 0.5f);
                    if (rampM > 0.01f)
                    {
                        float ramp = Mathf.Clamp01((dd - (dEnd - rampM)) / rampM);
                        c1.y = Mathf.Lerp(c1.y, Mathf.Min(c1.y, LatticeY(map, c1.x, c1.z) - GoreFillUnderLatticeM), ramp);
                    }
                    c1 = UnderPave(map, trims, c1);
                    int concWas = noseTriConc;
                    if (dotCut > 0f && dd <= dotCut + 1e-3f) noseTriConc = 1;
                    if (dotPave > 0f && dd - d0 <= dotPave + 1e-3f) { noseTriConc = 2; DotNoseTris += 4; }
                    EarTri(map, tm, a0, a1, c1); EarTri(map, tm, a0, c1, c0);
                    EarTri(map, tm, c0, c1, b1); EarTri(map, tm, c0, b1, b0);
                    noseTriConc = concWas;
                    tris += 4;
                    a0 = a1; b0 = b1; c0 = c1;
                }
            }
            finally { noseTriConc = -1; groundTag = tagWas; }
            NoseSheets++; NoseSheetTris += tris;
        }

        /// <summary>A sheet's vertex held <see cref="NoseSheetUnderPaveM"/> under
        /// any pavement drawn over it (a split's two-way ribbon, a fan, a turn
        /// lane): the grass never shows through a road.</summary>
        static Vector3 UnderPave(CityMap map, Trims trims, Vector3 v)
        {
            var q = new Vector2(v.x, v.z);
            GatherNear(map, q, q, 1f);
            GatherPavement(map, trims);
            float y = v.y;
            foreach (int ei in nearEdges)
            {
                float h = OutlineHeightAt(OutlineOf(map, trims, ei), q);
                if (!float.IsNaN(h) && h > v.y - 0.5f && h < v.y + 0.5f) y = Mathf.Min(y, h - NoseSheetUnderPaveM);
            }
            foreach (int nf in nearFans)
                if (OnFan(FanPolyOf(map, trims, nf), q, out float fy) && fy > v.y - 0.5f && fy < v.y + 0.5f) y = Mathf.Min(y, fy - NoseSheetUnderPaveM);
            v.y = y;
            return v;
        }
        const float NoseSheetUnderPaveM = 0.02f;

        /// <summary>CurbMedian's own test at arc s of carriageway e's median
        /// side, from the drawn edge as the line model gives it: the ray out
        /// meets the twin (one-way, this name, the other way, of the island's
        /// class) 0.8-30 m off, no fan first, within half a metre of height.</summary>
        static bool IslandFrom(CityMap map, Trims trims, CityMap.Edge e, float s)
        {
            LineModel.Extents(e, s, out _, out float eP);
            var left = LineModel.SectionLeft(e, s);
            var pw = e.PointAt(s) + left * eP;
            float y = OutlineEdgeY(map, trims, e, pw, e.YAt(s));
            GatherNear(map, pw, pw, CurbMedianWideMaxM + 1f);
            ClearRun(map, trims, pw, left, y, CurbMedianWideMaxM, out float oy, out float edgeRun, out bool intoFan);
            int blk = clearRunBlockEdge;
            if (float.IsNaN(edgeRun) || intoFan || blk < 0 || edgeRun < CurbMedianMinM || edgeRun > CurbMedianWideMaxM) return false;
            if (Mathf.Abs(oy - y) > CurbMedianMaxDyM) return false;
            var tw = map.edges[blk];
            if (tw.index == e.index || !tw.oneway || tw.name != e.name || !CurbMedianClass(tw)) return false;
            CityElevation.ProjectOn(tw, pw + left * edgeRun, out float sTw);
            if (Vector2.Dot(tw.TangentAt(sTw).normalized, e.TangentAt(s).normalized) > -0.7f) return false;
            // both halves' split setbacks, read from the node (the island's own
            // test reads the twin's from its node), and the ray back from the twin
            if ((s < CurbMedianSplitSetbackM && SplitNode(map, e, e.a)) || (e.length - s < CurbMedianSplitSetbackM && SplitNode(map, e, e.b))) return false;
            if ((sTw < CurbMedianSplitSetbackM && SplitNode(map, tw, tw.a)) || (tw.length - sTw < CurbMedianSplitSetbackM && SplitNode(map, tw, tw.b))) return false;
            var q = pw + left * edgeRun;
            ClearRun(map, trims, q, -left, oy, CurbMedianWideMaxM, out _, out float backRun, out bool backFan);
            return !float.IsNaN(backRun) && !backFan && clearRunBlockEdge == e.index && Mathf.Abs(backRun - edgeRun) <= 1f;
        }

        /// <summary>The drawn outline's height at its edge nearest p (either
        /// side, plan distance), else the fallback.</summary>
        static float OutlineEdgeY(CityMap map, Trims trims, CityMap.Edge e, Vector2 p, float fallback)
        {
            var ol = OutlineOf(map, trims, e.index);
            if (ol == null || ol.L == null) return fallback;
            float best = 0.5f * 0.5f, y = fallback;
            for (int side = 0; side < 2; side++)
            {
                var P = side == 0 ? ol.L : ol.R;
                for (int i = 1; i < P.Length; i++)
                {
                    Vector2 a = new Vector2(P[i - 1].x, P[i - 1].z), b = new Vector2(P[i].x, P[i].z), ab = b - a;
                    float l2 = ab.sqrMagnitude;
                    float t = l2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2) : 0f;
                    float d2 = (a + ab * t - p).sqrMagnitude;
                    if (d2 < best) { best = d2; y = Mathf.Lerp(P[i - 1].y, P[i].y, t); }
                }
            }
            return y;
        }

        static void NoseFillOne(CityMap map, Trims trims, TileMeshes tm, int n, List<FanCorner> corners, CityMap.Edge A, CityMap.Edge B, float upM)
        {
            bool all = A != null;
            if (A == null)
                foreach (int i in map.nodeEdges[n])
                    foreach (int j in map.nodeEdges[n])
                    {
                        var a = map.edges[i]; var b = map.edges[j];
                        if (a == b || !SameRoad(a, b) || !a.oneway || !b.oneway || a.a == a.b || b.a == b.b) continue;
                        if (a.b == n && b.a == n) { A = a; B = b; }
                    }
            if (A == null) return;
            // the fan's ring from A's median corner round the nose to B's: no mouth between
            if (!RingBetween(corners, tm.origin, A.index, B.index)) return;
            // the outline: A's median edge down to its drawn end, the ring, B's up from its own
            var poly = new List<Vector3>(noseRing.Count + 32);
            float sA = A.length - trims.atB[A.index], sB = trims.atA[B.index];
            Vector3 EdgeAt(CityMap.Edge e, float s)
            {
                LineModel.Extents(e, s, out _, out float eP);
                var left = LineModel.SectionLeft(e, s);
                var p = e.PointAt(s) + left * (eP - NoseFillUnderM);
                return new Vector3(p.x, e.YAt(s) + MtDyAt(map, trims, e, s, eP), p.y);
            }
            for (float d = upM; d > 0.05f; d -= NoseFillStepM) poly.Add(EdgeAt(A, Mathf.Max(0f, sA - d)));
            poly.AddRange(noseRing);
            for (float d = NoseFillStepM; d <= upM + 1e-3f; d += NoseFillStepM) poly.Add(EdgeAt(B, Mathf.Min(B.length, sB + d)));
            for (int i = 0; i < poly.Count; i++) { var v = poly[i]; v.y -= RoadsideRules.EdgeDropM; poly[i] = v; }
            for (int i = poly.Count - 1; i > 0; i--)
                if (new Vector2(poly[i].x - poly[i - 1].x, poly[i].z - poly[i - 1].z).sqrMagnitude < 0.01f) poly.RemoveAt(i);
            if (poly.Count < 3) return;
            if (all && Tangled(poly)) { NoseFillTangled++; return; }
            string tagWas = groundTag;
            if (groundLog != null) groundTag = $"nose fill node {n} e{A.index}/e{B.index}";
            // city-wide: the median's own top (grass, concrete on MedianConcreteWays), as the island beside it
            noseTriConc = all ? (MedianConcreteWays.Contains(A.wayId) ? 1 : 0) : -1;
            int tris;
            try { tris = EarFill(map, tm, poly); } finally { noseTriConc = -1; }
            groundTag = tagWas;
            NoseFills++; NoseFillTris += tris;
        }

        /// <summary>For the nose census (Editor CityNoseCensus): when set, each
        /// fan's ring round a median nose - arm A in, arm B out, one road's
        /// two one-way carriageways - is kept here, keyed "n:A:B" (world
        /// points, A's corner first). Diagnostic only: nothing is laid.</summary>
        public static Dictionary<string, List<Vector3>> NoseRingLog;
        /// <summary>With NoseRingLog: each nose sheet's stations (census).</summary>
        public static readonly Dictionary<string, string> NoseSheetLog = new Dictionary<string, string>();

        static void LogNoseRings(CityMap map, int n, List<FanCorner> corners, Vector3 o)
        {
            foreach (int i in map.nodeEdges[n])
                foreach (int j in map.nodeEdges[n])
                {
                    var a = map.edges[i]; var b = map.edges[j];
                    if (a == b || !SameRoad(a, b) || !a.oneway || !b.oneway || a.a == a.b || b.a == b.b || a.b != n || b.a != n) continue;
                    if (!RingBetween(corners, o, a.index, b.index)) continue;
                    lock (NoseRingLog) NoseRingLog[$"{n}:{a.index}:{b.index}"] = new List<Vector3>(noseRing);
                }
        }

        /// <summary>The fan's ring from arm ea's corner to arm eb's with no mouth
        /// between (world points, into noseRing): read anticlockwise from ea, or
        /// from eb and read back.</summary>
        static bool RingBetween(List<FanCorner> corners, Vector3 o, int ea, int eb)
        {
            int N = corners.Count;
            noseRing.Clear();
            for (int pass = 0; pass < 2; pass++)
            {
                int from = pass == 0 ? ea : eb, to = pass == 0 ? eb : ea;
                for (int i = 0; i < N; i++)
                {
                    if (corners[i].edge != from) continue;
                    noseTry.Clear(); noseTry.Add(corners[i].pos + o);
                    int j = i; bool ok = false;
                    for (int step = 0; step < N; step++)
                    {
                        if (corners[j].mouthNext) break;
                        j = (j + 1) % N; noseTry.Add(corners[j].pos + o);
                        if (corners[j].edge != to) continue;
                        while (!corners[j].mouthNext && corners[(j + 1) % N].edge == to && noseTry.Count <= N) { j = (j + 1) % N; noseTry.Add(corners[j].pos + o); }
                        ok = true; break;
                    }
                    if (!ok || noseTry.Count <= noseRing.Count) continue;
                    if (pass == 1) noseTry.Reverse();
                    noseRing.Clear(); noseRing.AddRange(noseTry);
                }
            }
            return noseRing.Count >= 2;
        }

        /// <summary>A simple plan polygon (world points) laid as ground by ear
        /// clipping, each triangle a FillTri; the triangles laid.</summary>
        static int EarFill(CityMap map, TileMeshes tm, List<Vector3> poly)
        {
            var idx = new List<int>(poly.Count);
            for (int i = 0; i < poly.Count; i++) idx.Add(i);
            float area = 0f;
            for (int i = 0; i < poly.Count; i++) { var p = poly[i]; var q = poly[(i + 1) % poly.Count]; area += p.x * q.z - q.x * p.z; }
            float sgn = area >= 0f ? 1f : -1f;
            float Cross(Vector3 a, Vector3 b, Vector3 c) => ((b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x)) * sgn;
            bool Inside(Vector3 p, Vector3 a, Vector3 b, Vector3 c) => Cross(a, b, p) > 0f && Cross(b, c, p) > 0f && Cross(c, a, p) > 0f;
            int guard = poly.Count * poly.Count, tris = 0;
            while (idx.Count > 3 && guard-- > 0)
            {
                bool cut = false;
                for (int k = 0; k < idx.Count; k++)
                {
                    int ia = idx[(k + idx.Count - 1) % idx.Count], ib = idx[k], ic = idx[(k + 1) % idx.Count];
                    Vector3 a = poly[ia], b = poly[ib], c = poly[ic];
                    if (Cross(a, b, c) <= 1e-5f) continue;
                    bool ear = true;
                    foreach (int m in idx)
                        if (m != ia && m != ib && m != ic && Inside(poly[m], a, b, c)) { ear = false; break; }
                    if (!ear) continue;
                    EarTri(map, tm, a, b, c); tris++;
                    idx.RemoveAt(k); cut = true; break;
                }
                if (!cut) break;
            }
            if (idx.Count == 3) { EarTri(map, tm, poly[idx[0]], poly[idx[1]], poly[idx[2]]); tris++; }
            return tris;
        }

        /// <summary>-1: EarFill lays FillTri's (land by PavedAt); 0 / 1: the
        /// median's grass / concrete, as the island beside it.</summary>
        static int noseTriConc = -1;

        static void EarTri(CityMap map, TileMeshes tm, Vector3 a, Vector3 b, Vector3 c)
        {
            if (noseTriConc < 0) { FillTri(map, tm, a, b, c); return; }
            if (Fin(a, b, c)) return;
            groundLog?.Add((groundTag, a, b, c));
            bool conc = noseTriConc > 0;
            if (Vector3.Cross(b - a, c - a).y > 0f) { var t = b; b = c; c = t; }
            var o = tm.origin;
            if (noseTriConc == 2) { DotNoseTri(a - o, b - o, c - o, o); return; }   // DOT-3: the junction's asphalt
            GroundBucket(conc).Tri(a - o, b - o, c - o, GroundUV(conc, a.x, a.z), GroundUV(conc, b.x, b.z), GroundUV(conc, c.x, c.z));
        }

        /// <summary>
        /// LAUNCH SPOT, QUEENS ROAD EAST / SHARON ROAD GORE (n1230, 11-05
        /// night, round 2). Queens Road East and Sharon Road leave the junction
        /// 40 deg apart; the acute corner between them is a gore's point (no
        /// curb), and behind it the land fell at once into the verges' ditch:
        /// 4-7 cm under the pavement at the point, 22 cm a metre and a half in,
        /// 30-34 cm by 3 m. A 140 deg right hairpin from Queens Road East NB
        /// into Sharon SE wraps round that point, and any line a car can hold
        /// (its own lanes are 2.1 m off the gore's edges, a circle tangent to
        /// both cuts a metre into it) put the inside wheels over it - RR off
        /// 0.18-0.27 s, a 3.3-4.4 cm drop under the wheel, 10 of 10 runs. The
        /// point (where the two ribbons' facing edges part, past both trims) is
        /// now grass at the edges' grade, an inch down, for <see cref="GoreFillFlatM"/>,
        /// its middle then ramping down to a hair under the land by
        /// <see cref="GoreFillBackM"/>, so it meets the ditch with no step. Keyed to the export it
        /// was checked on. PSX_CITY_GORE_FILL=0: as before.
        /// </summary>
        public static bool GoreFillOn = System.Environment.GetEnvironmentVariable("PSX_CITY_GORE_FILL") != "0";
        /// <summary>(node, arm, arm) on graph NoseFillGraph.</summary>
        static readonly int[] GoreFillSpots = { 1230, 809, 701 };
        const float GoreFillBackM = 8f, GoreFillFlatM = 2.5f, GoreFillUnderLatticeM = 0.02f;
        public static int GoreFills, GoreFillTris;

        static void GoreFillAt(CityMap map, Trims trims, TileMeshes tm, int n, List<FanCorner> corners)
        {
            if (!GoreFillOn || map.listHash != NoseFillGraph) return;
            for (int g = 0; g + 2 < GoreFillSpots.Length; g += 3)
            {
                if (GoreFillSpots[g] != n) continue;
                var A = map.edges[GoreFillSpots[g + 1]]; var B = map.edges[GoreFillSpots[g + 2]];
                if ((A.a != n && A.b != n) || (B.a != n && B.b != n)) continue;
                // each arm's side that faces the other, and its drawn end (s at the trim, going out)
                var oA = OutDir(A, n); var oB = OutDir(B, n);
                float cr = oA.x * oB.y - oA.y * oB.x;               // > 0: B lies left of A, going out
                int sideA = (cr > 0f) == (A.a == n) ? 1 : -1;      // +1: left of a->b
                int sideB = (cr > 0f) == (B.a == n) ? -1 : 1;
                float tA = trims.TrimAt(A, n), tB = trims.TrimAt(B, n);
                float S(CityMap.Edge e, float t, float d) => e.a == n ? Mathf.Min(e.length, t + d) : Mathf.Max(0f, e.length - t - d);
                // the edge's height: the ring corner's (the drawn crossfall) carried along the grade
                Vector3 EdgeAt(CityMap.Edge e, int side, float s, float yOff)
                {
                    LineModel.Extents(e, s, out float eM, out float eP);
                    var left = LineModel.SectionLeft(e, s);
                    var p = e.PointAt(s) + left * (side > 0 ? eP - NoseFillUnderM : -(eM - NoseFillUnderM));
                    return new Vector3(p.x, e.YAt(s) + yOff + MtDyAt(map, trims, e, s, side > 0 ? eP : -eM), p.y);
                }
                // the gore's point: the first distance out at which each facing edge
                // leaves the other arm's pavement (at an acute corner the two ribbons
                // overlap past the fan, so the point lies beyond both trims)
                bool InPave(CityMap.Edge e, Vector2 q)
                {
                    CityElevation.ProjectOn(e, q, out float sq);
                    LineModel.Extents(e, sq, out float eM, out float eP);
                    float lat = Vector2.Dot(q - e.PointAt(sq), LineModel.SectionLeft(e, sq));
                    return lat > -eM - 0.05f && lat < eP + 0.05f;
                }
                float Tip(CityMap.Edge e, int side, float t, CityMap.Edge other)
                {
                    for (float d = 0f; d < 25f; d += 0.1f)
                    {
                        var v = EdgeAt(e, side, S(e, t, d), 0f);
                        if (!InPave(other, new Vector2(v.x, v.z))) return d;
                    }
                    return -1f;
                }
                float dA = Tip(A, sideA, tA, B), dB = Tip(B, sideB, tB, A);
                if (dA < 0f || dB < 0f) continue;
                // the edges' drawn height: the crossfall read where the edge meets the
                // fan ring (the ring corner of that side), carried along the grade
                float Off(CityMap.Edge e, int side, float t)
                {
                    var c0 = EdgeAt(e, side, S(e, t, 0f), 0f);
                    float best = float.MaxValue, y = c0.y;
                    foreach (var k in corners)
                    {
                        if (k.edge != e.index) continue;
                        var w = k.pos + tm.origin;
                        float d2 = (w.x - c0.x) * (w.x - c0.x) + (w.z - c0.z) * (w.z - c0.z);
                        if (d2 < best) { best = d2; y = w.y; }
                    }
                    return best < 1f ? y - c0.y : 0f;
                }
                float offA = Off(A, sideA, tA), offB = Off(B, sideB, tB);
                // stations every metre back from the point: each edge (at its grade, an
                // inch down) and the gore's middle, held at grade for GoreFillFlatM, then
                // ramping down to a hair under the land by GoreFillBackM (no step into
                // the ditch behind: the verges' foreslopes and the lattice stand over it there)
                var pA = EdgeAt(A, sideA, S(A, tA, dA), offA); var pB = EdgeAt(B, sideB, S(B, tB, dB), offB);
                var tip = Vector3.Lerp(pA, pB, 0.5f) + Vector3.down * RoadsideRules.EdgeDropM;
                int K = Mathf.CeilToInt(GoreFillBackM / NoseFillStepM);
                Vector3 pa0 = tip, pc0 = tip, pb0 = tip;
                string tagWas = groundTag;
                if (groundLog != null) groundTag = $"gore fill node {n} e{A.index}/e{B.index}";
                int tris = 0;
                for (int k = 1; k <= K; k++)
                {
                    float d = Mathf.Min(GoreFillBackM, k * NoseFillStepM);
                    var a1 = EdgeAt(A, sideA, S(A, tA, dA + d), offA) + Vector3.down * RoadsideRules.EdgeDropM;
                    var b1 = EdgeAt(B, sideB, S(B, tB, dB + d), offB) + Vector3.down * RoadsideRules.EdgeDropM;
                    var c1 = Vector3.Lerp(a1, b1, 0.5f);
                    float ramp = Mathf.Clamp01((d - GoreFillFlatM) / (GoreFillBackM - GoreFillFlatM));
                    c1.y = Mathf.Lerp(c1.y, Mathf.Min(c1.y, LatticeY(map, c1.x, c1.z) - GoreFillUnderLatticeM), ramp);
                    FillTri(map, tm, pa0, a1, c1); FillTri(map, tm, pa0, c1, pc0);
                    FillTri(map, tm, pc0, c1, b1); FillTri(map, tm, pc0, b1, pb0);
                    tris += 4;
                    pa0 = a1; pc0 = c1; pb0 = b1;
                }
                GoreFillTris += tris;
                groundTag = tagWas;
                GoreFills++;
            }
        }
    }
}
