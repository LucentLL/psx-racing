using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // =====================================================================
        //  THE SIDEWALK ON A BRIDGE (MEDIANS-1228). Every bridge of the city is as wide as its road: the wall stands at the edge
        //  of the lanes and runs on 20 m over the ground past both ends, so a street's sidewalk stops at a concrete wall and the
        //  driver goes through a trench. South Tryon Street over I-277 has a raised brick walk 10 to 11 ft wide on both sides, the
        //  railing at its outer edge, lamp posts on it, and no wall past the bridge's ends (the State's overhead photo of 2023).
        //  For the bridges listed here, read off the photo: the deck carries on under the walk, the walk is the street's own (curb,
        //  slab or brick), the wall stands behind it, no wall on the ground past the deck, the lamps where the photo shows them.
        //  The road's own edge does not move. PSX_CITY_BRIDGEWALK=1: on (a baked change: off unless "1").
        // =====================================================================
        public static bool BridgeWalkOn = System.Environment.GetEnvironmentVariable("PSX_CITY_BRIDGEWALK") != "0";
        /// <summary>Street piece, on its left (seen along the piece), from arc to arc, width behind the curb line, brick or concrete slab.</summary>
        static readonly (int edge, bool left, float s0, float s1, float w, bool brick, string name)[] BridgeWalkList =
        {
            // South Tryon Street over I-277 (the raised median lies before the brick begins)
            (1115, false, 0f, 78.6f, 3.5f, true, "South Tryon Street"), (1115, false, 78.6f, 200f, 3.5f, false, "South Tryon Street"),
            (1115, true, 0f, 78.6f, 3.15f, true, "South Tryon Street"), (1115, true, 78.6f, 200f, 3.15f, false, "South Tryon Street"),
            (14177, false, 0f, 200f, 3.5f, true, "South Tryon Street"), (14177, true, 0f, 200f, 3.15f, true, "South Tryon Street"),
        };
        /// <summary>Lamp posts on those walks: street piece, on its left, arc.</summary>
        static readonly (int edge, bool left, float s)[] BridgeLampList =
        {
            (1115, false, 68.6f), (1115, false, 50.2f), (1115, false, 31.8f), (1115, false, 13.6f), (14177, false, 14.4f),
            (1115, true, 68.8f), (1115, true, 50.8f), (1115, true, 32.4f), (1115, true, 14.2f), (14177, true, 14.9f),
        };
        const float BridgeLampBackM = 0.8f, BridgeLampArmM = 2.4f;
        static readonly HashSet<int> bridgeWalkEdges = new HashSet<int>();
        /// <summary>This tile has laid a piece of such a walk (the lane clip leaves it over the road below; it takes the mark back).</summary>
        static bool bridgeWalkLaid;

        /// <summary>Per map, with the plain bridges: which listed pieces this map really has.</summary>
        static void BridgeWalks(CityMap map)
        {
            bridgeWalkEdges.Clear(); if (!BridgeWalkOn || map.listHash != 0xb2aa3453u) return;
            foreach (var r in BridgeWalkList) if (r.edge < map.edges.Length && map.edges[r.edge].name == r.name && CityParts.Street(r.edge)) bridgeWalkEdges.Add(r.edge);
        }

        /// <summary>The walk behind the curb line on this side of a bridge at this arc, metres (0: none).</summary>
        static float BwOut(CityMap.Edge e, int side, float s, out bool brick)
        {
            brick = false; if (bridgeWalkEdges.Count == 0 || !bridgeWalkEdges.Contains(e.index)) return 0f;
            foreach (var r in BridgeWalkList) if (r.edge == e.index && r.left == (side > 0) && s >= r.s0 - 0.01f && s < r.s1) { brick = r.brick; return r.w; }
            return 0f;
        }
        static float BwOut(CityMap.Edge e, int side, float s) => BwOut(e, side, s, out _);

        /// <summary>This street piece is such a bridge, or runs on into one: no wall on the ground past the deck.</summary>
        static bool BridgeWalkNear(CityMap map, CityMap.Edge e)
        {
            if (bridgeWalkEdges.Contains(e.index)) return true;
            foreach (int node in new[] { e.a, e.b }) foreach (int o in map.nodeEdges[node]) if (o != e.index && bridgeWalkEdges.Contains(o) && map.edges[o].name == e.name) return true;
            return false;
        }

        /// <summary>A deck's cross-section as wide as the bridge: the road and its walks.</summary>
        static Section BwWide(CityMap.Edge e, Section q)
        {
            if (bridgeWalkEdges.Count == 0 || !bridgeWalkEdges.Contains(e.index) || q.collapsed) return q;
            var r = new Vector3(q.right.x, 0f, q.right.y); q.L -= r * BwOut(e, -1, q.s); q.R += r * BwOut(e, 1, q.s); return q;
        }

        /// <summary>The walk over one span of the deck, between the road's edge and the wall.</summary>
        static void EmitBridgeWalk(CityMap map, CityMap.Edge e, Section A, Section B, int side)
        {
            float wA = BwOut(e, side, A.s), wB = BwOut(e, side, B.s); if (wA <= 0f || wB <= 0f) return;
            BwOut(e, side, 0.5f * (A.s + B.s), out walkPaverNow); if (!StreetDressOn) walkPaverNow = false;
            bool granite = cs2Granite; cs2Granite = StreetDressOn && Cs2GraniteDress(StreetDressOf(map, e));
            WalkProfile(A.Edge(side), A.Out(side), wA, walkProfA); WalkProfile(B.Edge(side), B.Out(side), wB, walkProfB);
            LayWalk(WalkBucket, walkProfA, walkProfB, wA, wB, A.s / WalkTexM, B.s / WalkTexM); bridgeWalkLaid = true;
            walkPaverNow = false; cs2Granite = granite;
        }

        /// <summary>The lamps on the walks of a listed bridge (while the edge's sections are still the ones the tile drew from).</summary>
        static void BridgeLamps(CityMap map, Trims trims, TileMeshes tm, CityMap.Edge e, Vector2 min, Vector2 max)
        {
            if (bridgeWalkEdges.Count == 0 || !bridgeWalkEdges.Contains(e.index)) return;
            float height = LampHeightArterialM; const byte kind = 1;   // the photo: posts with one arm over the lanes
            foreach (var (edge, left, s) in BridgeLampList)
            {
                if (edge != e.index) continue; int side = left ? 1 : -1; var p = e.PointAt(s); if (p.x < min.x || p.x >= max.x || p.y < min.y || p.y >= max.y) continue;
                for (int i = 1; i < sections.Count; i++)
                {
                    var A = sections[i - 1]; var B = sections[i]; if (s < A.s || s >= B.s || B.s - A.s < 1e-3f) continue;
                    float t = (s - A.s) / (B.s - A.s); var ed = Vector3.Lerp(A.Edge(side), B.Edge(side), t); var ou = Vector2.Lerp(A.Out(side), B.Out(side), t).normalized; var o3 = new Vector3(ou.x, 0f, ou.y);
                    var foot = ed + o3 * BridgeLampBackM + Vector3.up * (CurbH - LampSinkM); var head = foot - o3 * BridgeLampArmM + Vector3.up * height;
                    tm.lamps.Add(new Lamp { foot = foot, head = head, height = height, kind = kind, breakaway = RaceRunOff.Inside(map, trims, new Vector2(foot.x + tm.origin.x, foot.z + tm.origin.z)), mercury = MercuryStreet(e) });
                    EmitLamp(foot, head, ou); break;
                }
            }
        }
    }
}
