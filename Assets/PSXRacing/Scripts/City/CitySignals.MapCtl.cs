using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  DOT-3 (2026-12-21) CONTROLS FROM THE MAP - PSX_CITY_MAPCTL=1 (baked; off: today's controls, bit for bit).
    //  The owner on n7842: "no driver would know how to navigate this". The control census (DOT-1's
    //  CONTROL_MISMATCH.tsv) found 302 OpenStreetMap signal nodes the game stood no signal at. Measured
    //  (scratch fleet1221\dot3\refused_nodes.tsv): 296 of them stand on a node where only ONE road meets in the
    //  game - the side street they control (a shopping centre's drive, a service road, a campus entrance) is
    //  not in the game's road graph - 270 of those more than 45 m from any junction the game has. Today's rule
    //  dropped every signal at such a node (Degree < 3), and an untagged one 20-45 m before a junction too.
    //
    //  THE RULE WITH THE SWITCH ON (the map tag wins where one exists; the warrants decide only where the map
    //  says nothing - unchanged):
    //   * a junction signal tagged AT a node with no direction, no junction within SignalSnapM either way:
    //     the nearer junction either way within SignalReachM (45 m, the reach a directed tag already has);
    //   * none within reach: the signal stands where the map puts it - a MID-BLOCK signal, its approaches the
    //     road's own two directions (one on a one-way carriageway), its stop lines StopBackM before the node.
    //     Two such nodes on the two carriageways of one divided road (same name, within MidPairM) are one
    //     signal: one controller, one plan. Never on a freeway, ramp, tunnel or structure.
    //   * emergency, pedestrian and blinker signals keep today's handling (none, none, all-way STOP).
    //  Traffic, the AI, the signal plans, FirstDrive and the minimap read CitySignals.All: the same decision at
    //  the bake and at run time, provided the switch has the same value in both (the player reads the code's
    //  default: flip it to `!= "0"` when the bake carries it ON).
    // ======================================================================
    public static partial class CitySignals
    {
        /// <summary>PSX_CITY_MAPCTL=1: signals where the map has them (DOT-3). Off: today's controls.</summary>
        public static bool MapCtlOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MAPCTL") != "0";
        /// <summary>Two mid-block signal nodes of one road this close are one signal (the two carriageways).</summary>
        public const float MidPairM = 45f;

        /// <summary>The mid-block signal nodes of the map being decided (MAPCTL on).</summary>
        static readonly HashSet<int> midSig = new HashSet<int>();
        public struct MapCtlCounts { public int midCrosswalks, midNoWalk, walkedFar, mid, midPaired, midOneWay, midRefused, midSkippedRoad, midNotAtNode; }
        public static MapCtlCounts MC;
        /// <summary>The tools: the mid-block signals refused and why.</summary>
        public static readonly List<string> MapCtlLog = new List<string>();

        public static bool IsMidSignalNode(int n) => MapCtlOn && midSig.Contains(n);

        static bool MidRoadOk(CityMap.Edge e) => !(e.link || e.cls >= 5 || e.tunnel || e.roundabout || e.bridge);

        /// <summary>A junction-signal tag row the round-2 walk found no junction for (dirTag 0, or a directed tag with
        /// nothing ahead): the nearer junction within SignalReachM, else the node it stands at as a mid-block signal.
        /// True if it marked something.</summary>
        static bool MapCtlMark(CityMap map, CityMap.Tagged t, CityMap.Edge e, int dir, bool[] sig)
        {
            if (!MapCtlOn) return false;
            float d0 = t.s, d1 = e.length - t.s;
            if (dir == 0)
            {
                bool ga = WalkToJunction(map, t.edge, t.s, -1, SignalReachM, out int na, out _, out float da);
                bool gb = WalkToJunction(map, t.edge, t.s, 1, SignalReachM, out int nb, out _, out float db);
                if (ga || gb) { sig[ga && (!gb || da <= db) ? na : nb] = true; MC.walkedFar++; return true; }
            }
            if (Mathf.Min(d0, d1) >= 1.5f) { MC.midNotAtNode++; return false; }
            int n = d0 <= d1 ? e.a : e.b;
            if (Degree(map, n) != 2) return false;
            foreach (int ei in map.nodeEdges[n])
            {
                var x = map.edges[ei];
                if (x.a == x.b) continue;
                if (!MidRoadOk(x)) { MC.midSkippedRoad++; return false; }
            }
            if (midSig.Add(n)) MC.mid++;
            sig[n] = true;
            return true;
        }

        /// <summary>The mid-block nodes of one divided road's two carriageways joined (same name, within MidPairM).</summary>
        static void MapCtlPairs(CityMap map, System.Action<int, int> union)
        {
            if (!MapCtlOn || midSig.Count < 2) return;
            var list = new List<int>(midSig); list.Sort();
            for (int i = 0; i < list.Count; i++)
                for (int k = i + 1; k < list.Count; k++)
                {
                    int a = list[i], b = list[k];
                    if (Vector2.Distance(map.nodes[a], map.nodes[b]) > MidPairM) continue;
                    string na = NameAt(map, a), nb = NameAt(map, b);
                    if (string.IsNullOrEmpty(na) || na != nb) continue;
                    union(a, b); MC.midPaired++;
                }
        }

        static string NameAt(CityMap map, int n)
        {
            foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a != e.b) return e.name; }
            return null;
        }

        /// <summary>Does this cluster hold a mid-block signal node? No junction is within reach of one, so its cluster
        /// is its own node, the joints it took in and its carriageway partner.</summary>
        static bool HasMid(List<int> ns)
        {
            if (!MapCtlOn) return false;
            bool any = false;
            foreach (int n in ns) { if (midSig.Contains(n)) any = true; }
            return any;
        }

        /// <summary>The arms by which traffic arrives at a mid-block signal: every direction must stand its line (a two-way
        /// road with one direction's line refused would signal half its traffic - the signal is refused instead).</summary>
        static int MidArriving(CityMap map, List<int> ns, int[] inCluster, int root)
        {
            int k = 0;
            foreach (int n in ns)
                foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei];
                    if (e.a == e.b) continue;
                    int o = e.a == n ? e.b : e.a;
                    if (inCluster[o] == root) continue;
                    if (e.oneway && e.a == n) continue;
                    k++;
                }
            return k;
        }

        /// <summary>DOT-3 round 2: is arm e of mid-block signal node n the one that takes the crosswalk? One arm a node: on a
        /// cluster of two carriageway nodes the arms that leave toward the same side (so the two halves line up); the arm
        /// long enough for the crosswalk and its bar, not a ramp, with a walk on BOTH sides where it is (the walk plan,
        /// CityMeshes.PlannedWalkW).</summary>
        static bool MidCrosswalkArm(CityMap map, List<int> ns, int n, CityMap.Edge e)
        {
            if (e.a == e.b || e.link || e.cls >= 5 || e.tunnel || e.bridge) return false;
            // the cluster's reference side: the first node's first long-enough arm, outward
            Vector2 refDir = Vector2.zero;
            foreach (int ei in map.nodeEdges[ns[0]])
            {
                var x = map.edges[ei];
                if (x.a == x.b || x.length < MidCwNeedM) continue;
                refDir = MidOut(map, x, ns[0]); break;
            }
            if (refDir == Vector2.zero) return false;
            // this node's arm most nearly along the reference
            int best = -1; float bd = -2f;
            foreach (int ei in map.nodeEdges[n])
            {
                var x = map.edges[ei];
                if (x.a == x.b || x.length < MidCwNeedM) continue;
                float d = Vector2.Dot(MidOut(map, x, n), refDir);
                if (d > bd) { bd = d; best = ei; }
            }
            if (best != e.index) return false;
            float s = e.a == n ? CrossInsetM + 0.5f * CrossWideM : e.length - CrossInsetM - 0.5f * CrossWideM;
            bool walks = CityMeshes.PlannedWalkW(map, e, -1, s) >= 1f && CityMeshes.PlannedWalkW(map, e, 1, s) >= 1f;
            if (!walks) { MC.midNoWalk++; return false; }
            return true;
        }
        const float MidCwNeedM = CrossInsetM + CrossWideM + StopBackM + BarM + 2f;
        static Vector2 MidOut(CityMap map, CityMap.Edge x, int n) => x.a == n ? x.TangentAt(0f) : -x.TangentAt(x.length);

        public static string MapCtlReport() => !MapCtlOn ? "map controls OFF (PSX_CITY_MAPCTL)" :
            $"map controls ON: untagged signals walked 20-45 m to their junction {MC.walkedFar}; mid-block signal nodes {MC.mid} (carriageway pairs joined {MC.midPaired}, built on a one-way alone {MC.midOneWay}, refused {MC.midRefused}; crosswalks {MC.midCrosswalks}, arms with no walk on both sides {MC.midNoWalk}); not marked: a ramp, freeway, tunnel, bridge or roundabout {MC.midSkippedRoad}, the tag not at a node {MC.midNotAtNode}";
    }
}
