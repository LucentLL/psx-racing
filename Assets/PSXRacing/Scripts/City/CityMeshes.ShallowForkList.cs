using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  ROADS 12-01: THE JUDGED NODES OF THE SHALLOW-FORK RULE.
    //
    //  The rule (CityMeshes.ShallowFork.cs and the files it names) is right at some nodes and not yet at others (three
    //  exits on one side, shallow arms at a fan node, a 45 degree branch, the gates' SEETHRU and LINEUNDER). Until the
    //  class is finished it is applied ONLY at the nodes below: each one judged on its own (every gate class OLD | NEW
    //  at the node, a plan and a low chase frame, nothing circled). Everything the rule does - the through road, the
    //  branch's host chain, ONE SHEET's cuts, the deck carry, the tone, the gore, the nose, the dotted mouth, the
    //  marked spans' column clamp - asks SfAt(node), so a node off the list builds exactly as OLD.
    //    PSX_CITY_SHALLOWFORK unset  the list (the default)
    //    PSX_CITY_SHALLOWFORK=1      every node (the test arm: the fork check, the gates)
    //    PSX_CITY_SHALLOWFORK=0      nowhere (OLD)
    //  A node is named by its position (the graph's index is kept as a hint: a re-export may renumber).
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>(node index hint, x, z, what it is). Judged 12-01; see HANDOFF.md, ROADS 12-01.</summary>
        static readonly (int node, float x, float z, string what)[] SfJudged =
        {
            (3583, 3970.70f, 1762.95f, "Wendover: East Independence Blvd / Albemarle Rd (owner 11-27, race h6 before checkpoint 7)"),
            (700, 10151.11f, -6719.39f, "a 1-lane trunk link forks into two (fork with chevrons)"),
            (1407, 7259.05f, 6055.58f, "North Sharon Amity Road / East W T Harris Boulevard fork (2 + 3 lanes)"),
            (1926, -14246.56f, 7517.14f, "a 2-lane and a 1-lane motorway link merge"),
            (2309, -2103.69f, 3354.99f, "a 2-lane motorway link forks into 1 + 2 lanes"),
            (3924, -8293.74f, -5238.31f, "a 1-lane and a 2-lane motorway link merge"),
            (8465, 13170.97f, -10058.64f, "Independence Boulevard / Guion Lane merge"),
        };

        static CityMap sfMap; static bool[] sfNode;
        /// <summary>Judged nodes found on the map now loaded, and the entries that matched no node within 2 m.</summary>
        public static int SfListed, SfListMissing;
        /// <summary>Edges of the merge zones at judged nodes (BuildMergeZones).</summary>
        static readonly HashSet<int> sfZoneEdges = new HashSet<int>();

        /// <summary>The edges of fork partners whose deck ends the one-joint rule looked at (CityElevation.UnionAbutments):
        /// their sections keep an exact sample at each deck end station (SamplePositions' dedupe).</summary>
        internal static readonly HashSet<int> sfDeckEdges = new HashSet<int>();

        static float sfApproachFrom = -1f;
        /// <summary>A fork partner that leaves its host at a zone's nose within 45 m before its own deck: the arc of that
        /// nose (its approach rail starts there, not 20 m before the deck); -1: none.</summary>
        static float SfApproachFrom(CityMap.Edge e)
        {
            if (!ShallowForkOn || !sfDeckEdges.Contains(e.index)) return -1f;
            var cl = ZoneCutsOf(e.index);
            if (cl == null) return -1f;
            foreach (var c in cl)
            {
                if (!c.end || c.nodeDir >= 0 || !SfAt(c.z.node) || e.stS == null) continue;   // the cut runs from the edge's start to sEnd
                for (int i = 1; i + 1 < e.stS.Length; i++)
                    if (e.stS[i] > c.sEnd + ApproachRailM && e.stS[i] < c.sEnd + 45f && SfDeckEndArc(e, e.stS[i])) return c.sEnd;
            }
            return -1f;
        }

        /// <summary>Is an arc position one of the edge's interior stations where its structure begins or ends.</summary>
        static bool SfDeckEndArc(CityMap.Edge e, float s)
        {
            if (e.stS == null) return false;
            for (int i = 1; i + 1 < e.stS.Length; i++)
                if (Mathf.Abs(e.stS[i] - s) < 1e-3f) return e.ElevatedAt(s - 0.05f) != e.ElevatedAt(s + 0.05f);
            return false;
        }

        /// <summary>Resolve the list on a map (once a map; the elevation solve and the trims both call it).</summary>
        public static void SfEnsure(CityMap map)
        {
            if (map == null || map == sfMap) return;
            sfMap = map; sfNode = new bool[map.nodes.Length]; SfListed = SfListMissing = 0;
            foreach (var j in SfJudged)
            {
                var p = new Vector2(j.x, j.z);
                int n = j.node;
                if (n < 0 || n >= map.nodes.Length || (map.nodes[n] - p).sqrMagnitude > 4f)
                {
                    n = -1; float best = 4f;
                    for (int i = 0; i < map.nodes.Length; i++) { float d = (map.nodes[i] - p).sqrMagnitude; if (d < best) { best = d; n = i; } }
                }
                if (n >= 0) { if (!sfNode[n]) SfListed++; sfNode[n] = true; }
                else { SfListMissing++; Debug.LogWarning($"[City] shallow-fork list: no node within 2 m of ({j.x:0.0}, {j.z:0.0}) '{j.what}'"); }
            }
        }

        /// <summary>The shallow-fork rule applies at this node.</summary>
        public static bool SfAt(int node) =>
            ShallowForkOn && (SfAll || (sfNode != null && node >= 0 && node < sfNode.Length && sfNode[node]));

        /// <summary>For reports: the judged nodes as resolved on the loaded map.</summary>
        public static string SfListReport()
        {
            var sb = new System.Text.StringBuilder($"mode {(SfAll ? "ALL NODES" : ShallowForkOn ? "LIST" : "OFF")}; list {SfJudged.Length} entries, {SfListed} found, {SfListMissing} missing:");
            if (sfNode != null) for (int i = 0; i < sfNode.Length; i++) if (sfNode[i]) sb.Append(" n").Append(i);
            return sb.ToString();
        }
    }
}
