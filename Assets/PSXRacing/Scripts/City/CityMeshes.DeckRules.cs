using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ROAD DECKS (12-05, branch road-decks): the owner's "bridges change texture while under other
    // bridges ... metal guardrails that are extremely short and strangely placed ... gaps in medians,
    // then short islands of medians". ONE switch for the round: PSX_CITY_DECKS=0 builds the tiles as
    // before (LAB row "decks"). Each rule below names the cause it removes.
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
        //  full height, in line, no end. Decided from the map alone, so every tile draws the same.
        // ------------------------------------------------------------------
        /// <summary>Two structure ends nearer than this along the road keep the parapet between them
        /// (2 x 20 m approach + the 40 m a W-beam run with two transitions needs to be worth building).</summary>
        public const float DeckJoinM = 80f;
        /// <summary>...and on a ramp or a freeway, two structure ends nearer than this keep a guardrail between
        /// their approach walls (rule 1b): past 80 m each wall ended in its own W-beam lead-in and the two
        /// terminals faced each other a few metres apart (85 m between two ramp bridges left 5 m). The Roadside
        /// Design Guide closes gaps under about 60 m between barrier runs: 2 x 20 m of wall, 2 x 15 m of
        /// transition, 60 m.</summary>
        public const float DeckRailJoinM = 150f;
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
            bool fast = e.link || e.cls >= 4;
            int n = e.stS.Length;
            // a station is on structure as a span is (ElevatedAt: either neighbour station)
            for (int i = 0; i < n;)
            {
                if (e.stElev[i]) { i++; continue; }
                int j = i;
                while (j < n && !e.stElev[j]) j++;
                // the ground run of stations i .. j-1: structure at station i-1 and at j, or past the nodes
                float s0 = i > 0 ? e.stS[i - 1] : 0f, s1 = j < n ? e.stS[j] : e.length;
                float back = i > 0 ? 0f : DeckStructureBeyond(map, e, e.a, DeckRailJoinM);
                float fwd = j < n ? 0f : DeckStructureBeyond(map, e, e.b, DeckRailJoinM);
                float gap = back + fwd + (s1 - s0);
                if (gap < DeckJoinM) deckJoin.Add((s0, s1));
                else if (fast && gap < DeckRailJoinM) deckRailJoin.Add((s0, s1));
                i = j;
            }
        }

        /// <summary>(rule 1b) a ground span between two structures 80-150 m apart: the roadside carries a rail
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
                        if (gap < DeckJoinM || ((e.link || e.cls >= 4) && gap < DeckRailJoinM)) into.Add((e.index, s0, s1, gap));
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
        //  between them. And where the union runs on for longer than that past the gore (one
        //  deck for a long way), the nose is not built: it stood alone on that deck's floor.
        // ------------------------------------------------------------------
        /// <summary>A union stretch on a deck, between a gore and the union's end, shorter than
        /// this is two decks with their own walls (MinMedianRunM: no isolated short piece).</summary>
        public const float DeckUnionStubM = 30f;
        public static int deckUnionStubSpans, deckNosesDropped;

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

        /// <summary>A nose on a deck with one flush deck carrying on behind it for DeckUnionStubM or
        /// more: it guards nothing and stands alone on the floor.</summary>
        static bool DeckNoseOnOneDeck(Trims trims, CityMap.Edge H, int side, float sNose)
        {
            if (!DecksOn) return false;
            for (int k = -1; k <= 1; k += 2)
            {
                float s = sNose + 3f * k;
                if (s < 0f || s > H.length) continue;
                var ur = UnionOn(trims, H.index, side, s, s);
                if (ur == null || ur.median != DeckPairs.Median.Flush) continue;
                float stub = DeckUnionStubAt(H.index, side, ur.s0, ur.s1, s);
                if (stub < 0f) stub = ur.s1 - ur.s0;
                if (stub >= DeckUnionStubM) return true;
            }
            return false;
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
        static void DeckWBeamPiece(WBeamPiece w, Vector3 a, Vector3 b, Vector3 oa, Vector3 ob, float ha, float hb, float len)
        {
            var bk = structBucket;
            const float cellM = (BandMisc1 - BandMisc0) * StructRepeatM;        // the cell's height in metres (0.9)
            int reps = Mathf.Max(2, 2 * Mathf.RoundToInt(len / (2f * cellM)));
            Vector3 P(Vector3 p, Vector3 o, float bot, float h, int k) => p + o * WbProfO[k] + Vector3.up * (bot + h * WbProfH[k]);
            // a long face between the a end (lo, hi) and the b end, its width acrossM metres starting at offM across the cell
            void Long(Vector3 aLo, Vector3 aHi, Vector3 bLo, Vector3 bHi, Vector3 facing, float offM, float acrossM)
            {
                float u0 = CellGalv0 + 0.01f + offM / StructRepeatM, u1 = u0 + acrossM / StructRepeatM;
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
                Long(p0, p3, p1, p2, n, WbProfH[k] * WBeamDepthM, (WbProfH[k + 1] - WbProfH[k]) * WBeamDepthM);
            }
            Vector3 ba0 = a + oa * WBeamBackM + Vector3.up * w.botA, bb0 = b + ob * WBeamBackM + Vector3.up * w.botB;
            Vector3 ba1 = a + oa * WBeamBackM + Vector3.up * w.topA, bb1 = b + ob * WBeamBackM + Vector3.up * w.topB;
            Long(ba0, ba1, bb0, bb1, oa + ob, 0.4f, WBeamDepthM);
            Long(P(a, oa, w.botA, ha, 4), ba1, P(b, ob, w.botB, hb, 4), bb1, Vector3.up, 0.8f, WBeamBackM);
            Long(P(a, oa, w.botA, ha, 0), ba0, P(b, ob, w.botB, hb, 0), bb0, Vector3.down, 0.9f, WBeamBackM);
            var gv0 = new Vector2(CellGalv0, BandMisc0); var gv1 = new Vector2(CellGalv0, BandMisc1); var gv2 = new Vector2(CellGalv1, BandMisc1); var gv3 = new Vector2(CellGalv1, BandMisc0);
            var along = (b - a).normalized;
            Vector3 Pe(Vector3 p, Vector3 o, float bot, float h, int k) => p + o * (WbProfO[k] - 0.03f) + Vector3.up * (bot + h * WbProfH[k]);
            if (w.endA) bk.Face(Pe(a, oa, w.botA, ha, 0), ba0, ba1, Pe(a, oa, w.botA, ha, 4), -along, gv0, gv1, gv2, gv3);
            if (w.endB) bk.Face(Pe(b, ob, w.botB, hb, 0), bb0, bb1, Pe(b, ob, w.botB, hb, 4), along, gv0, gv1, gv2, gv3);
        }
    }
}
