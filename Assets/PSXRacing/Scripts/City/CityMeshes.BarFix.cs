using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROUND B OF THE CITY ROADS 12-08 (the owner, playing PC108's Uptown Loop at night: "wavy lines on
    /// merging highways with a random 1ft chunk of median missing"): barriers, walls and rails are
    /// CONTINUOUS and stand where they should. One switch, PSX_CITY_BARFIX (<see cref="BarFixOn"/>; LAB row
    /// `barfix`, built in: a city bake). The check is Editor/CitySanity.Barriers.cs (M1-M5, as built from
    /// the drawn barrier mesh); this file holds what the check asks of the builder (the probes below read
    /// the ribbons AS DRAWN: <see cref="OutlineOf"/>) and the fix's own rules.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>PSX_CITY_BARFIX: =0 the barriers as before (the OLD of every A/B), =1 the fix.
        /// Not readonly: the sanity check and the shots may build both in one run.</summary>
        public static bool BarFixOn = BarFixEnv();
        /// <summary>The default when PSX_CITY_BARFIX is not set.</summary>
        public const bool BarFixDefault = false;
        static bool BarFixEnv()
        {
            string v = System.Environment.GetEnvironmentVariable("PSX_CITY_BARFIX");
            return string.IsNullOrEmpty(v) ? BarFixDefault : v != "0";
        }

        // ------------------------------------------------------------------
        //  THE CHECK'S PROBES (read-only; the ribbons and fans as drawn)
        // ------------------------------------------------------------------

        /// <summary>One drawn pavement over or under a plan point.</summary>
        public struct BarPave
        {
            /// <summary>The edge whose ribbon it is; -1 - n: the fan of node n.</summary>
            public int who;
            /// <summary>Its surface height there.</summary>
            public float y;
            /// <summary>The point's plan distance from the ribbon's two drawn edges at that span (L: right of
            /// travel, R: left of travel), and the paved shoulder inside each (a fan: zeros).</summary>
            public float dL, dR, shL, shR;
            /// <summary>The span is on structure (a deck).</summary>
            public bool deck;
            public bool oneway, link;
            /// <summary>The ribbon's direction there (unit, plan; zero in a fan).</summary>
            public Vector2 along;
            /// <summary>Inside the travelled lanes: further from each drawn edge than its paved shoulder
            /// and <paramref name="margin"/> more.</summary>
            public bool InLanes(float margin) => who >= 0 && dL > shL + margin && dR > shR + margin;
        }

        static readonly HashSet<int> barSegs = new HashSet<int>();
        static readonly HashSet<int> barEdgesSeen = new HashSet<int>();
        static readonly HashSet<int> barFansSeen = new HashSet<int>();

        static float BarSegDist(Vector2 q, Vector3 a, Vector3 b)
        {
            var a2 = new Vector2(a.x, a.z); var d = new Vector2(b.x - a.x, b.z - a.z);
            float L2 = d.sqrMagnitude;
            float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q - a2, d) / L2) : 0f;
            return Vector2.Distance(q, a2 + d * t);
        }

        /// <summary>
        /// Every drawn pavement over or under the world plan point <paramref name="q"/>: each road's ribbon
        /// as the tiles draw it (its cross-sections: squeeze, clip, taper and mitre applied) and each junction
        /// fan. For the barriers check (a piece across a lane, a post through a deck). Call it after a tile
        /// build near the point: the sections are that build's.
        /// </summary>
        public static void BarPaveLevels(CityMap map, Trims trims, Vector2 q, List<BarPave> into)
        {
            into.Clear();
            barSegs.Clear(); barEdgesSeen.Clear(); barFansSeen.Clear();
            float r = 1.5f + CityElevation.MaxCorridorHalf;
            map.EdgeSegsInRect(q - Vector2.one * r, q + Vector2.one * r, barSegs);
            foreach (int packed in barSegs)
            {
                int ei = packed >> 12;
                if (!barEdgesSeen.Add(ei)) continue;
                var o = map.edges[ei];
                if (o.tunnel) continue;
                var ol = OutlineOf(map, trims, ei);
                if (ol.L != null && q.x >= ol.minX && q.x <= ol.maxX && q.y >= ol.minZ && q.y <= ol.maxZ)
                    for (int i = 1; i < ol.L.Length; i++)
                    {
                        if (ol.BlockMisses(i, q.x, q.y, q.x, q.y)) { i += Outline.Block - 1; continue; }
                        float yl;
                        if (TriInterval(ol.L[i - 1], ol.L[i], ol.R[i], q, Vector2.right, 0f, out _, out _)) yl = TriHeight(ol.L[i - 1], ol.L[i], ol.R[i], q);
                        else if (TriInterval(ol.L[i - 1], ol.R[i], ol.R[i - 1], q, Vector2.right, 0f, out _, out _)) yl = TriHeight(ol.L[i - 1], ol.R[i], ol.R[i - 1], q);
                        else continue;
                        Vector3 m0 = (ol.L[i - 1] + ol.R[i - 1]) * 0.5f, m1 = (ol.L[i] + ol.R[i]) * 0.5f;
                        var d = new Vector2(m1.x - m0.x, m1.z - m0.z);
                        into.Add(new BarPave
                        {
                            who = ei, y = yl, deck = ol.deck[i], oneway = o.oneway, link = o.link,
                            dL = BarSegDist(q, ol.L[i - 1], ol.L[i]), dR = BarSegDist(q, ol.R[i - 1], ol.R[i]),
                            // the paved shoulders inside the ribbon: L is the right of travel, R the left (a two-way road: its right both ways)
                            shL = o.shr, shR = o.oneway ? o.shl : o.shr,
                            along = d.sqrMagnitude > 1e-8f ? d.normalized : Vector2.zero,
                        });
                        break;
                    }
                for (int end = 0; end < 2; end++)
                {
                    int n = end == 0 ? o.a : o.b;
                    if (!trims.patch[n]) continue;
                    n = FanKey(trims, n);
                    if (!barFansSeen.Add(n)) continue;
                    var fan = FanPolyOf(map, trims, n);
                    if (fan.tris == null || fan.tris.Length < 3 || (q - fan.centre).sqrMagnitude > fan.reach * fan.reach) continue;
                    if (OnFan(fan, q, out float yf)) into.Add(new BarPave { who = -1 - n, y = yf, deck = FanOnStructure(map, trims, n) });
                }
            }
        }
    }
}
