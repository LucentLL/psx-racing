using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  ROAD SURVEY STAGE 3: SHALLOW FORKS AND MERGES (owner 11-27, the Wendover race before checkpoint 7: "overlapping
    //  and conflicting road lines").
    //
    //  At a node where one road comes in and two one-way roads leave it (or meet it) at a shallow angle, the trims'
    //  through pair was the two MOST OPPOSITE arms, whatever their size: at n3583 East Independence Expressway (4 lanes)
    //  went through into Albemarle Road (2 lanes, 1 degree straighter) and the 4-lane Independence Boulevard became the
    //  BRANCH clipped onto the 2-lane road. A branch's ribbon is cut back against its host only where the host's
    //  pavement is, so the bigger road drew its lanes, lines and deck start across the smaller one for 115 m.
    //
    //  SF1 (this file): the through partner of the incoming arm is chosen among the arms that continue it (dot under
    //  ThroughCos) and lie within SfMaxDeg of the most opposite one; the one with the most lanes wins, then the widest,
    //  then the most opposite (the old choice). Links never win over a road (the pass-0 rule stands). Every other arm
    //  shallow to it is then CLIPPED onto it by the existing branch machinery (ClipAt / EmitBranch / BuildGores: one
    //  owner over the shared pavement, the branch ribbon cut at the host's edge, the host's side standing down where the
    //  branch has a surface beside it, the painted gore once the branch has left it). No edge, lane count, ease or
    //  control trim changes: traffic and rivals follow the same lane model; only which ribbon owns the shared pavement.
    //  PSX_CITY_SHALLOWFORK=1 turns it on (LAB row "SHALLOW FORKS ONE ROAD").
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>(roads 12-01) PSX_CITY_SHALLOWFORK: "1" = every node (the test arm), "list" = the judged nodes
        /// (CityMeshes.ShallowForkList.cs), "0" = nowhere. Unset = the list once <see cref="SfListIsDefault"/> is true;
        /// until then OLD. Everything the rule does asks <see cref="SfAt"/> for its node.</summary>
        static readonly string sfEnv = System.Environment.GetEnvironmentVariable("PSX_CITY_SHALLOWFORK");
        /// <summary>The judged list is what an unset switch builds. FALSE (12-01): at Wendover two small things are still
        /// circled at close range (HANDOFF.md, ROADS 12-01), so the default stays OLD until the list is released.</summary>
        public const bool SfListIsDefault = false;
        public static bool ShallowForkOn = sfEnv == "1" || sfEnv == "list" || (string.IsNullOrEmpty(sfEnv) && SfListIsDefault);
        public static bool SfAll = sfEnv == "1";
        public const float SfMaxDeg = 12f;
        /// <summary>Since the last trims: nodes whose through partner SF1 changed (and the first 40 of them).</summary>
        public static int ShallowForkSwaps; public static readonly List<int> ShallowForkNodes = new List<int>();

        /// <summary>(roads 11-30) For the dump: what the last trims decided.</summary>
        public static string ShallowForkReport(CityMap map)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append($"SHALLOWFORK {(ShallowForkOn ? 1 : 0)}: {ShallowForkSwaps} through pairs changed, nodes {string.Join(",", ShallowForkNodes)}; zones {Zones.Count}");
            foreach (var kv in ZoneRejects) sb.Append($"\n  zone reject '{kv.Key}': {kv.Value}");
            sb.Append($"\n  deck ends at a shallow fork: {CityElevation.AbutmentForkSkips}{CityElevation.AbutmentForkLog}");
            return sb.ToString();
        }

        /// <summary>(roads 11-30) For the dump: an edge's merge zones (as branch, as host) and its deck-union membership.</summary>
        public static string ShallowForkEdgeNote(CityMap map, int ei)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var z in Zones)
            {
                if (z.branch == ei) sb.Append($"ZONE branch of e{z.host} at n{z.node} {(z.merge ? "merge" : "diverge")} style {z.style} k {z.k} D {z.D:0.0} wN {z.wN:0.00} target {z.target:0.00} xf {z.xf:0.0} lt {z.lt:0.0} cut e{z.cutEdge}@{z.sCut:0.0} bay {z.bay} clamp {z.clamp}; ");
                if (z.host == ei || z.other == ei) sb.Append($"ZONE host/other of branch e{z.branch} at n{z.node}; ");
            }
            if (map.deckUnionsOf != null && ei < map.deckUnionsOf.Length && map.deckUnionsOf[ei] != null && map.deckUnionsOf[ei].Length > 0) sb.Append($"IN DECK UNION ({map.deckUnionsOf[ei].Length} runs); ");
            if (map.deckPairs != null)
                for (int i = 0; i < map.deckPairs.Length; i++)
                {
                    var pr = map.deckPairs[i];
                    if (pr.a == ei || pr.b == ei) sb.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, "DECKPAIR {0}: e{1} {2:0.0}-{3:0.0} | e{4} {5:0.0}-{6:0.0} gap {7:0.0} (min {9:0.0}) union {8} kind {10} why {11}; ", i, pr.a, pr.a0, pr.a1, pr.b, pr.b0, pr.b1, pr.gap, pr.union, pr.gapMin, pr.kind, pr.why));
                }
            return sb.ToString();
        }

        /// <summary>(roads 11-30) ONE TONE: the first piece of a one-way branch that leaves (or meets) a one-way host the
        /// same way takes the host's pavement age (SurfaceOf), so the shared stretch, the gore and the branch's first
        /// metres are one asphalt and the change of pavement is a joint ACROSS the branch at its next node, not a seam
        /// along the fork (the tone step the stage 3 frames circled at Wendover).</summary>
        static readonly Dictionary<int, bool> sfFresh = new Dictionary<int, bool>();
        static void ShallowForkAges(CityMap map, Trims t)
        {
            sfFresh.Clear();
            if (!ShallowForkOn) return;
            for (int ei = 0; ei < map.edges.Length; ei++)
                for (int end = 0; end < 2; end++)
                {
                    int hi = end == 0 ? t.branchA[ei] : t.branchB[ei];
                    if (hi < 0 || sfFresh.ContainsKey(ei)) continue;
                    var e = map.edges[ei]; var h = map.edges[hi];
                    int n = end == 0 ? e.a : e.b;
                    if (!SfAt(n)) continue;
                    if (!e.oneway || !h.oneway || e.a == e.b || (h.a != n && h.b != n) || (e.a == n) != (h.a == n)) continue;
                    sfFresh[ei] = IsFresh(h.hasAgeSeed ? h.ageSeed : h.pts[0]);
                }
        }

        /// <summary>(roads 11-30) Two one-way arms in OPPOSITE senses at a node (one leaves it, one arrives): a divided
        /// road's two carriageways where they part, never a fork or a merge. NOTHING of the shallow-fork rule touches such
        /// a pair - no through choice, no ONE SHEET cut, no measured mouth, no new gore: the splits and medians rounds own
        /// them (n4898, n8282: the cut bared a blunt strip of ground between the carriageways and the dotted mouth took the
        /// yellow line from between opposing traffic).</summary>
        static bool SfOpposed(CityMap.Edge L, CityMap.Edge M, int node) => L.oneway && M.oneway && (L.a == node) != (M.a == node);

        /// <summary>(roads 11-30) The through pair SF chose at a node (the two edge indices), for the chains that walk a
        /// host on through its nodes: BuildChain's own "straightest arm" would leave the host at the very node the rule
        /// changed.</summary>
        static readonly Dictionary<int, (int a, int b)> sfThrough = new Dictionary<int, (int, int)>();

        /// <summary>
        /// THE THROUGH ROAD AT A SHALLOW FORK OR MERGE (SF1, roads 11-30). Given the through pair (tA, tB) by opposition,
        /// each end is tried as the arm coming in; its partner competes with every arm that
        ///   - continues the arm coming in (dot under ThroughCos) and lies within SfMaxDeg of the partner,
        ///   - is one-way like the partner and carries traffic the SAME WAY at the node (both leave it: a fork; both
        ///     arrive: a merge). Two one-way arms in opposite senses are a divided road's two carriageways (n4898 Steele
        ///     Creek Road, n8282 Harrisburg Road): the splits and medians rounds own those, never this rule,
        ///   - is a link only if the partner is one (a link never takes a road's place),
        ///   - is no roundabout's piece, nor is the arm coming in or its partner (the ring and its mouths are drawn by the
        ///     roundabout's own rules).
        /// The winner, in this order: the higher class; the more lanes; the same OSM way, then the same name, as the arm
        /// coming in; the arm that carries the arm-in's structure on (a bridge into a bridge of one structure); the
        /// wider; the more opposite (the old choice).
        /// </summary>
        static void ShallowForkThrough(List<(CityMap.Edge e, Vector2 dir, float hw)> arms, int n, ref int tA, ref int tB)
        {
            if (!SfAt(n) || tA < 0 || tB < 0 || arms.Count < 3) return;
            float cosMax = Mathf.Cos(SfMaxDeg * Mathf.Deg2Rad);
            for (int pass = 0; pass < 2; pass++)
            {
                int inc = pass == 0 ? tA : tB, cur = pass == 0 ? tB : tA;
                var ei = arms[inc].e; var ec = arms[cur].e;
                if (!ec.oneway || ec.roundabout || ei.roundabout) continue;   // a roundabout's ring and its mouths are its own
                int best = cur;
                for (int k = 0; k < arms.Count; k++)
                {
                    if (k == inc || k == cur) continue;
                    var ek = arms[k].e;
                    if (ek.link != ec.link) continue;                                             // a link never takes a road's place
                    if (!ek.oneway || ek.roundabout || (ek.a == n) != (ec.a == n)) continue;      // the same sense at the node
                    if (Vector2.Dot(arms[k].dir, arms[inc].dir) >= ThroughCos) continue;          // k does not continue the incoming arm
                    if (Vector2.Dot(arms[k].dir, arms[cur].dir) < cosMax) continue;               // not a shallow rival of the through arm
                    if (SfBetter(arms, ei, k, best)) best = k;
                }
                if (best != cur)
                {
                    if (pass == 0) tB = best; else tA = best;
                    ShallowForkSwaps++; if (ShallowForkNodes.Count < 40) ShallowForkNodes.Add(n);
                    sfThrough[n] = (arms[inc].e.index, arms[best].e.index);
                    return;
                }
            }
        }

        /// <summary>Arm k goes through rather than arm b (the order in ShallowForkThrough's summary).</summary>
        static bool SfBetter(List<(CityMap.Edge e, Vector2 dir, float hw)> arms, CityMap.Edge inc, int k, int b)
        {
            var ek = arms[k].e; var eb = arms[b].e;
            if (ek.cls != eb.cls) return ek.cls > eb.cls;
            if (ek.lanes != eb.lanes) return ek.lanes > eb.lanes;
            bool wk = ek.wayId != 0 && ek.wayId == inc.wayId, wb = eb.wayId != 0 && eb.wayId == inc.wayId;
            if (wk != wb) return wk;
            bool nk = !string.IsNullOrEmpty(inc.name) && ek.name == inc.name, nb = !string.IsNullOrEmpty(inc.name) && eb.name == inc.name;
            if (nk != nb) return nk;
            bool sk = inc.bridge && ek.bridge && ek.structId == inc.structId, sb = inc.bridge && eb.bridge && eb.structId == inc.structId;
            if (sk != sb) return sk;
            if (Mathf.Abs(arms[k].hw - arms[b].hw) > 0.5f) return arms[k].hw > arms[b].hw;
            return false;   // the more opposite one stands
        }
    }
}
