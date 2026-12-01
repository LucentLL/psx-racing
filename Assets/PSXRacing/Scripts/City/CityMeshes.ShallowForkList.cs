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
            // CANDIDATES UNDER JUDGEMENT (12-01): trimmed to the judged ones before the gates
            (152, -19116.39f, 8152.40f, "merge: motorway_link 1 lanes + motorway_link 1 lanes"),
            (556, -8038.57f, -5123.39f, "merge: motorway_link 1 lanes + motorway_link 2 lanes"),
            (566, -10928.98f, 6262.48f, "merge: motorway_link 1 lanes + motorway_link 2 lanes"),
            (700, 10151.11f, -6719.39f, "fork: trunk_link 1 lanes + trunk_link 1 lanes"),
            (1407, 7259.05f, 6055.58f, "fork: North Sharon Amity Road 2 lanes + East W T Harris Boulevard 3 lanes"),
            (1900, 4180.59f, 1699.81f, "merge: Albemarle Road 2 lanes + East Independence Expressway 3 lanes"),
            (1926, -14246.56f, 7517.14f, "merge: motorway_link 2 lanes + motorway_link 1 lanes"),
            (2302, -1409.78f, 3866.38f, "merge: I-277 2 lanes + US 74 2 lanes"),
            (2309, -2103.69f, 3354.99f, "fork: motorway_link 1 lanes + motorway_link 2 lanes"),
            (3924, -8293.74f, -5238.31f, "merge: motorway_link 1 lanes + motorway_link 2 lanes"),
            (6274, 15650.32f, 21900.33f, "merge: primary_link 1 lanes + primary_link 2 lanes"),
            (7070, -1671.51f, 2307.39f, "fork: South Kings Drive 3 lanes + South Kings Drive 1 lanes"),
            (8465, 13170.97f, -10058.64f, "merge: Independence Boulevard 2 lanes + Guion Lane 1 lanes"),
            (5555, 5626.10f, 11812.46f, "fork: University City Boulevard 4 lanes + primary_link 1 lanes"),
            (2343, 5564.98f, 11840.71f, "merge: North Tryon Street 2 lanes + primary_link 1 lanes"),
        };

        static CityMap sfMap; static bool[] sfNode;
        /// <summary>Judged nodes found on the map now loaded, and the entries that matched no node within 2 m.</summary>
        public static int SfListed, SfListMissing;
        /// <summary>Edges of the merge zones at judged nodes (BuildMergeZones).</summary>
        static readonly HashSet<int> sfZoneEdges = new HashSet<int>();

        /// <summary>The edges of fork partners whose deck ends the one-joint rule looked at (CityElevation.UnionAbutments):
        /// their sections keep an exact sample at each deck end station (SamplePositions' dedupe).</summary>
        internal static readonly HashSet<int> sfDeckEdges = new HashSet<int>();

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
