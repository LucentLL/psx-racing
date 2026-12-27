using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ROAD DECKS (12-05, branch road-decks): the owner's "bridges change texture while under other
    // bridges ... metal guardrails that are extremely short and strangely placed ... gaps in medians,
    // then short islands of medians". ONE switch for the round (LAB row "decks"): the tiles are built
    // with the rules below, each of which names the cause it removes; PSX_CITY_DECKS=0 = as before.
    // ON BY DEFAULT since the coordinator's merge of 12-05: no pictured place is worse with the rules and
    // the final line gate stands at or under the baseline in every class. STILL OPEN (not claimed): his
    // picture 2 (a deck changing under another bridge) is not reproduced in the editor, and six of 35
    // pictured places still fail (wall blocks alone in junction clusters on structure, beam stubs on a
    // wall's end); HANDOFF.md "ROAD DECKS 12-05" has the tables.
    public static partial class CityMeshes
    {
        /// <summary>The round's switch (a city bake: the env name is in the bake signature by its prefix).</summary>
        public static bool DecksOn = System.Environment.GetEnvironmentVariable("PSX_CITY_DECKS") != "0";

        // ------------------------------------------------------------------
        //  RULE 1. STRUCTURES CLOSE TOGETHER SHARE ONE WALL
        //  Cause (his picture 3, the 50 m of ramp between two bridges at I-77 / I-485): every
        //  structure end stands ApproachRailM (20 m) of parapet on the ground and slopes it down;
        //  what is left between two ends (10 m here) is a "drop" rail, which the bridges pass turns
        //  into W-beam on posts - a few metres of metal between two sloped concrete blocks. A real
        //  road carries the wall on between two structures that close (the Roadside Design Guide
        //  closes short gaps between barrier runs). Now a ground stretch between two structure ends
        //  less than DeckJoinM apart along the chain is approach from end to end: the parapet at
        //  full height, in line, no end. (From 60 m up the beam between the two walls is 20 m or
        //  more and stays; open roadside under 80 m was already closed with the wall, EndConnect.)
        //  Decided from the map alone, so every tile draws the same.
        // ------------------------------------------------------------------
        /// <summary>Two structure ends nearer than this along the road keep the parapet between them:
        /// 2 x 20 m of approach wall + the 20 m a W-beam run between them must have to be built (rule 4).</summary>
        public const float DeckJoinM = 2f * ApproachRailM + DeckWBeamMinM;
        /// <summary>...and on a ramp or a freeway, two structure ends between DeckRailFromM and this apart keep
        /// a guardrail between their approach walls (rule 1b). Past 80 m of gap each wall ended in its own
        /// W-beam lead-in (19.4 m) and the two terminals faced each other a few metres apart (85 m between
        /// two ramp bridges at I-77 / I-485 left 6 m). Up to where the two lead-ins stand 12 m apart the
        /// beam runs through: 2 x 20 m of wall + 2 x 19.4 m of lead-in + 12 m.</summary>
        public const float DeckRailFromM = 80f, DeckRailJoinM = 2f * ApproachRailM + 2f * WBeamLenM + 12f;
        public static int deckJoinedSpans, deckRailSpans; public static float deckJoinedM, deckRailM;

        /// <summary>Metres from an edge's node, walking away from the edge along the road it continues,
        /// to the first structure (0: the continuing road is on structure at the node); +inf when none
        /// lies within <paramref name="reach"/>.</summary>
        static float DeckStructureBeyond(CityMap map, CityMap.Edge e, int node, float reach)
        {
            float acc = 0f;
            var cur = e;
            bool anyNode = e.link || e.cls >= 4;   // a ramp or a freeway runs on through its merges; a street's junction ends the stretch
            for (int hop = 0; hop < 6; hop++)
            {
                if (!anyNode && map.nodeEdges[node].Count != 2) return float.PositiveInfinity;
                var o = ThroughPartner(map, cur, node);
                if (o == null || o.stS == null || o.stS.Length < 2 || o == e) return float.PositiveInfinity;
                bool fromA = o.a == node;
                int n = o.stS.Length;
                for (int k = 0; k < n; k++)
                {
                    int i = fromA ? k : n - 1 - k;
                    float d = fromA ? o.stS[i] : o.length - o.stS[i];
                    if (acc + d > reach) return float.PositiveInfinity;
                    if (o.stElev[i]) return acc + d;
                }
                acc += o.length;
                if (acc > reach) return float.PositiveInfinity;
                node = fromA ? o.b : o.a;
                cur = o;
            }
            return float.PositiveInfinity;
        }

        static readonly List<(float s0, float s1)> deckJoin = new List<(float, float)>(4);
        static readonly List<(float s0, float s1)> deckRailJoin = new List<(float, float)>(4);

        /// <summary>The ground stretches of an edge that lie between two structure ends less than
        /// DeckJoinM apart (arc ranges), into <see cref="deckJoin"/>.</summary>
        static void DeckJoinRanges(CityMap map, CityMap.Edge e)
        {
            deckJoin.Clear(); deckRailJoin.Clear();
            if (!DecksOn || e.stS == null || e.stS.Length < 2) return;
            // the map's own facts, the same for every tile: found once an edge (the walk along the road cost a
            // tile up to a fifth of its build time when every tile asked again)
            if (deckJoinMap != map) { deckJoinOf = new (float, float, bool)[map.edges.Length][]; deckJoinMap = map; }
            var r = deckJoinOf[e.index];
            if (r == null)
            {
                bool fast = e.link || e.cls >= 4;
                int n = e.stS.Length;
                List<(float, float, bool)> found = null;
                // a station is on structure as a span is (ElevatedAt: either neighbour station)
                for (int i = 0; i < n;)
                {
                    if (e.stElev[i]) { i++; continue; }
                    int j = i;
                    while (j < n && !e.stElev[j]) j++;
                    // the ground run of stations i .. j-1: structure at station i-1 and at j, or past the nodes
                    float s0 = i > 0 ? e.stS[i - 1] : 0f, s1 = j < n ? e.stS[j] : e.length;
                    if (s1 - s0 < DeckRailJoinM)
                    {
                        float back = i > 0 ? 0f : DeckStructureBeyond(map, e, e.a, DeckRailJoinM);
                        float fwd = j < n ? 0f : float.IsPositiveInfinity(back) ? float.PositiveInfinity : DeckStructureBeyond(map, e, e.b, DeckRailJoinM);
                        float gap = back + fwd + (s1 - s0);
                        if (gap < DeckJoinM) (found ??= new List<(float, float, bool)>(2)).Add((s0, s1, false));
                        else if (fast && gap >= DeckRailFromM && gap < DeckRailJoinM) (found ??= new List<(float, float, bool)>(2)).Add((s0, s1, true));
                    }
                    i = j;
                }
                deckJoinOf[e.index] = r = found != null ? found.ToArray() : DeckJoinNone;
            }
            foreach (var (s0, s1, rail) in r) (rail ? deckRailJoin : deckJoin).Add((s0, s1));
        }
        static CityMap deckJoinMap; static (float s0, float s1, bool rail)[][] deckJoinOf;
        static readonly (float, float, bool)[] DeckJoinNone = new (float, float, bool)[0];

        /// <summary>(rule 1b) a ground span between two structures 80-91 m apart: the roadside carries a rail
        /// (a W-beam run between the two approach walls).</summary>
        static bool DeckRailSpan(float sA, float sB)
        {
            foreach (var (s0, s1) in deckRailJoin)
                if (sB > s0 - 0.01f && sA < s1 + 0.01f) return true;
            return false;
        }

        /// <summary>For the census (Editor/CityRefSpots.Decks.cs): every ground stretch between two
        /// structure ends less than DeckJoinM apart - the edge, its arc range, the whole gap.</summary>
        public static void DeckJoinCensus(CityMap map, List<(int edge, float s0, float s1, float gap)> into)
        {
            bool was = DecksOn; DecksOn = true;
            try
            {
                foreach (var e in map.edges)
                {
                    if (e.stS == null || e.stS.Length < 2 || e.a == e.b) continue;
                    int n = e.stS.Length;
                    for (int i = 0; i < n;)
                    {
                        if (e.stElev[i]) { i++; continue; }
                        int j = i;
                        while (j < n && !e.stElev[j]) j++;
                        float s0 = i > 0 ? e.stS[i - 1] : 0f, s1 = j < n ? e.stS[j] : e.length;
                        float back = i > 0 ? 0f : DeckStructureBeyond(map, e, e.a, DeckRailJoinM);
                        float fwd = j < n ? 0f : DeckStructureBeyond(map, e, e.b, DeckRailJoinM);
                        float gap = back + fwd + (s1 - s0);
                        if (gap < DeckJoinM || ((e.link || e.cls >= 4) && gap >= DeckRailFromM && gap < DeckRailJoinM)) into.Add((e.index, s0, s1, gap));
                        i = j;
                    }
                }
            }
            finally { DecksOn = was; }
        }

        static bool DeckJoinSpan(float sA, float sB)
        {
            foreach (var (s0, s1) in deckJoin)
                if (sB > s0 - 0.01f && sA < s1 + 0.01f) return true;
            return false;
        }

        // ------------------------------------------------------------------
        //  RULE 3. WHERE TWO DECKS MEET OR PART, THE WALLS RUN TO THE NOSE
        //  Cause (his picture 4, the two ramp bridges that merge at I-77 / I-485, and the ramp
        //  leaving I-77 on its bridge): two decks side by side are a "union" (one structure, a
        //  flush floor between them, nothing standing on it) and where one is clipped into the
        //  other the sides stand down for the painted gore. The gore's nose block stands at the
        //  gore's end; the union run carried on 10-15 m past it to where the decks stand too far
        //  apart, and only there did each deck's parapet begin, with a capped end. So: parapet,
        //  capped end, 10 m of nothing, a 4 m block with a V and two stubs standing alone on the
        //  floor, the gore. A real pair of bridges keeps each parapet up to the gore point, where
        //  the two meet. Now a deck's union stretch shorter than DeckUnionStubM between a gore
        //  and the union's end is no union: each deck keeps its parapet to the gore's end, where
        //  the nose's stubs take them over (EmitNose: "so the three meet"), and no floor is laid
        //  between them. (A union that runs on for longer than that past a gore keeps its floor
        //  and its nose: none was found in the census's tiles, so no rule was written for it.)
        // ------------------------------------------------------------------
        /// <summary>A union stretch on a deck, between a gore and the union's end, shorter than
        /// this is two decks with their own walls (MinMedianRunM: no isolated short piece).</summary>
        public const float DeckUnionStubM = 30f;
        public static int deckUnionStubSpans;

        /// <summary>The length of the part of a union run [u0, u1] on an edge's side that holds arc
        /// <paramref name="s"/> once the side's gore gaps are taken out of it; -1 when no gore gap
        /// touches the run (a plain union), 0 when s lies in a gap.</summary>
        static float DeckUnionStubAt(int edge, int side, float u0, float u1, float s)
        {
            float lo = u0, hi = u1; bool any = false;
            foreach (var g in goreGaps)
            {
                if (g.edge != edge || g.side != side || g.s1 <= u0 || g.s0 >= u1) continue;
                any = true;
                if (s >= g.s0 && s <= g.s1) return 0f;
                if (g.s1 <= s) lo = Mathf.Max(lo, g.s1); else hi = Mathf.Min(hi, g.s0);
            }
            return any ? Mathf.Max(0f, hi - lo) : -1f;
        }

        /// <summary>A deck span's union side that is only a stub between a gore and the union's end.</summary>
        static bool DeckUnionStub(Trims trims, CityMap.Edge e, int side, float sA, float sB)
        {
            if (!DecksOn) return false;
            var ur = UnionOn(trims, e.index, side, sA, sB);
            if (ur == null || ur.median != DeckPairs.Median.Flush) return false;
            float stub = DeckUnionStubAt(e.index, side, ur.s0, ur.s1, 0.5f * (sA + sB));
            return stub > 0f && stub < DeckUnionStubM;
        }

        // ------------------------------------------------------------------
        //  RULE 4. NO GUARDRAIL OF A FEW METRES BETWEEN TWO WALLS
        //  Cause ("metal guardrails that are extremely short and strangely placed"): a grounded
        //  drop rail that is not an approach is a W-beam run whatever its length, so a drop seen
        //  over one or two spans between two parapets (two structures' approaches, a retaining
        //  face's rail) stood a few metres of beam on posts between them, each wall sloped down
        //  to meet it. A run shorter than DeckWBeamMinM with a concrete rail at BOTH ends is the
        //  wall carrying on: concrete, full height. A short beam on the END of a wall (concrete at
        //  one end only) is left as it was: it is that wall's end (the sloped transition, the
        //  turned-down terminal and its marker), and making it wall left a square full-height end
        //  where the end plan has no room (the first try: Freedom Drive, e2893). A run that
        //  carries on into the next road at a node is not short. Decided from the span flags.
        // ------------------------------------------------------------------
        public const float DeckWBeamMinM = 20f;
        public static int deckShortBeams; public static float deckShortBeamM;

        static void DeckShortWBeamRuns(CityMap map, Trims trims, CityMap.Edge e, bool again)
        {
            if (!DecksOn || !WBeamRunsOn) return;
            int n = sections.Count;
            for (int side = -1; side <= 1; side += 2)
            {
                var run = WbRun(side);
                for (int i = 1; i < n;)
                {
                    if (!run[i]) { i++; continue; }
                    int j = i;
                    while (j < n && run[j]) j++;
                    float len = sections[j - 1].s - sections[i - 1].s;
                    bool concL = i > 1 && spanFlags[i - 1][side].rail && !run[i - 1];
                    bool concR = j < n && spanFlags[j][side].rail && !run[j];
                    bool onL = i == 1 && RailContinuesPast(map, trims, e, e.a, side);
                    bool onR = j == n && RailContinuesPast(map, trims, e, e.b, side);
                    bool take = len < DeckWBeamMinM && !onL && !onR && concL && concR;
                    if (take)
                    {
                        for (int k = i; k < j; k++) { run[k] = false; WBeamConcrete(side, k); }
                        deckShortBeams++; deckShortBeamM += len;
                    }
                    i = j;
                }
            }
        }

        // ------------------------------------------------------------------
        //  RULE 5. ONE STRUCTURE, ONE SURFACE
        //  Cause (the census: 29 junctions on structure): a deck's concrete is new or old by its
        //  road's own age (one age a chain, WP-11), so where two ramps meet on one structure the
        //  deck changed from new concrete to old across the gore. Every edge of one structure
        //  (edges on structure at a node they share) wears the age of the structure's first edge.
        // ------------------------------------------------------------------
        /// <summary>PSX_CITY_DECKONE (on; 0 = off): every edge of a structure wears one concrete, its first edge too.</summary>
        public static bool DeckOneOn = System.Environment.GetEnvironmentVariable("PSX_CITY_DECKONE") != "0";
        static CityMap deckAgeMap; static sbyte[] deckAge;   // 0: its own age, 1: new, 2: old
        static readonly object deckAgeLock = new object();

        static bool DeckStructureFresh(CityMap.Edge e, bool fresh)
        {
            var map = CityMap.Loaded ?? CityMap.InWork ?? CityMap.Get();   // (InWork, 12-26: asked for in the middle of the map's own load, at a junction's paving beside a bridge)
            if (map == null || map.edges == null || e.index < 0 || e.index >= map.edges.Length || map.edges[e.index] != e) return fresh;
            if (deckAgeMap != map)
                lock (deckAgeLock)
                {
                    if (deckAgeMap != map)
                    {
                        int ne = map.edges.Length;
                        var par = new int[ne];
                        for (int i = 0; i < ne; i++) par[i] = i;
                        int Root(int i) { while (par[i] != i) { par[i] = par[par[i]]; i = par[i]; } return i; }
                        for (int nd = 0; nd < map.nodes.Length; nd++)
                        {
                            int first = -1;
                            foreach (int ei in map.nodeEdges[nd])
                            {
                                var x = map.edges[ei];
                                if (x.stS == null || x.stS.Length < 2 || !x.ElevatedAt(x.a == nd ? 0f : x.length)) continue;
                                if (first < 0) { first = ei; continue; }
                                int ra = Root(first), rb = Root(ei);
                                if (ra != rb) par[Mathf.Max(ra, rb)] = Mathf.Min(ra, rb);   // the root is the structure's lowest edge
                            }
                        }
                        // ...and the two carriageways of one bridge (a twin-deck pair that is one structure, DeckPairs):
                        // a carriageway that took a ramp's structure age stood beside its twin in the other concrete
                        if (map.deckPairs != null)
                            foreach (var dp in map.deckPairs)
                            {
                                if (dp == null || !dp.union || dp.a < 0 || dp.b < 0 || dp.a >= ne || dp.b >= ne) continue;
                                int ra = Root(dp.a), rb = Root(dp.b);
                                if (ra != rb) par[Mathf.Max(ra, rb)] = Mathf.Min(ra, rb);
                            }
                        var age = new sbyte[ne];
                        for (int i = 0; i < ne; i++)
                        {
                            int r = Root(i);
                            if (r == i) continue;
                            var x = map.edges[r];
                            age[i] = (sbyte)(IsFresh(DeckOneOn ? AgeSeedOf(x) : x.hasAgeSeed ? x.ageSeed : x.pts[0]) ? 1 : 2);
                            // (MEDIANS-144) ...and the first edge itself: it kept its own age, which LINEFIX reads from another seed (AgeSeedOf) and a junction beside
                            // the bridge may set anew: one carriageway tan, the other near white (North Sharon Amity Road, North Graham Street, Remount Road)
                            if (DeckOneOn) age[r] = age[i];
                        }
                        deckAge = age; deckAgeMap = map;
                    }
                }
            sbyte a = deckAge[e.index];
            return a == 0 ? fresh : a == 1;
        }

        // ------------------------------------------------------------------
        //  RULE 2. THE W-BEAM WEARS ITS OWN STEEL
        //  Cause (his picture 3, "the rail's face reads as a herringbone"): DrawWBeamPiece laid the
        //  whole galvanized cell of the structure atlas (2 m x 0.9 m of sheet steel, its grain up the
        //  sheet) over every piece whatever its length, across the four facets of the W: 2 m of
        //  texture on 2.5 m of rail, 0.9 m of it on 0.31 m of depth, the grain ACROSS the beam and
        //  broken at every facet - chevrons. A beam is rolled along its length: the cell is turned
        //  (its grain along the rail), laid at the atlas's own scale across the beam (64 px a metre)
        //  and mirrored along it in an even number of repeats, so every piece starts and ends on
        //  the same texel row - no seam between pieces, whatever their order.
        // ------------------------------------------------------------------
        /// <summary>Where across the galvanized cell (m from its left edge, 1.94 m wide) the beam's strips are
        /// cut: past the cell's left third, whose slanted dark streaks read as waves once laid along a rail
        /// and mirrored; from here on the grain runs straight up the sheet.</summary>
        const float DeckGalvOffM = 0.85f;

        static void DeckWBeamPiece(WBeamPiece w, Vector3 a, Vector3 b, Vector3 oa, Vector3 ob, float ha, float hb, float len)
        {
            var bk = structBucket;
            const float cellM = (BandMisc1 - BandMisc0) * StructRepeatM;        // the cell's height in metres (0.9)
            int reps = Mathf.Max(2, 2 * Mathf.RoundToInt(len / (2f * cellM)));
            Vector3 P(Vector3 p, Vector3 o, float bot, float h, int k) => p + o * WbProfO[k] + Vector3.up * (bot + h * WbProfH[k]);
            // a long face between the a end (lo, hi) and the b end, its width acrossM metres starting at offM across the cell
            void Long(Vector3 aLo, Vector3 aHi, Vector3 bLo, Vector3 bHi, Vector3 facing, float offM, float acrossM)
            {
                float u0 = CellGalv0 + offM / StructRepeatM, u1 = u0 + acrossM / StructRepeatM;
                for (int j = 0; j < reps; j++)
                {
                    float t0 = (float)j / reps, t1 = (float)(j + 1) / reps;
                    float v0 = (j & 1) == 0 ? BandMisc0 : BandMisc1, v1 = (j & 1) == 0 ? BandMisc1 : BandMisc0;
                    bk.Face(Vector3.Lerp(aLo, bLo, t0), Vector3.Lerp(aHi, bHi, t0), Vector3.Lerp(aHi, bHi, t1), Vector3.Lerp(aLo, bLo, t1), facing,
                            new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1));
                }
            }
            for (int k = 0; k + 1 < WbProfH.Length; k++)
            {
                var p0 = P(a, oa, w.botA, ha, k); var p1 = P(b, ob, w.botB, hb, k);
                var p2 = P(b, ob, w.botB, hb, k + 1); var p3 = P(a, oa, w.botA, ha, k + 1);
                var n = Vector3.Cross(p1 - p0, p3 - p0);
                if (Vector3.Dot(n, oa + ob) > 0f) n = -n;   // the face looks at the traffic
                Long(p0, p3, p1, p2, n, DeckGalvOffM + WbProfH[k] * WBeamDepthM, (WbProfH[k + 1] - WbProfH[k]) * WBeamDepthM);
            }
            Vector3 ba0 = a + oa * WBeamBackM + Vector3.up * w.botA, bb0 = b + ob * WBeamBackM + Vector3.up * w.botB;
            Vector3 ba1 = a + oa * WBeamBackM + Vector3.up * w.topA, bb1 = b + ob * WBeamBackM + Vector3.up * w.topB;
            Long(ba0, ba1, bb0, bb1, oa + ob, DeckGalvOffM + 0.4f, WBeamDepthM);
            Long(P(a, oa, w.botA, ha, 4), ba1, P(b, ob, w.botB, hb, 4), bb1, Vector3.up, DeckGalvOffM + 0.75f, WBeamBackM);
            Long(P(a, oa, w.botA, ha, 0), ba0, P(b, ob, w.botB, hb, 0), bb0, Vector3.down, DeckGalvOffM + 0.85f, WBeamBackM);
            var gv0 = new Vector2(CellGalv0, BandMisc0); var gv1 = new Vector2(CellGalv0, BandMisc1); var gv2 = new Vector2(CellGalv1, BandMisc1); var gv3 = new Vector2(CellGalv1, BandMisc0);
            var along = (b - a).normalized;
            Vector3 Pe(Vector3 p, Vector3 o, float bot, float h, int k) => p + o * (WbProfO[k] - 0.03f) + Vector3.up * (bot + h * WbProfH[k]);
            if (w.endA) bk.Face(Pe(a, oa, w.botA, ha, 0), ba0, ba1, Pe(a, oa, w.botA, ha, 4), -along, gv0, gv1, gv2, gv3);
            if (w.endB) bk.Face(Pe(b, ob, w.botB, hb, 0), bb0, bb1, Pe(b, ob, w.botB, hb, 4), along, gv0, gv1, gv2, gv3);
        }
    }
}
