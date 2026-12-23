using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// (MEDIANS-1222) HOW FAR A POINT STANDS FROM THE DRAWN PAVEMENT: every ribbon's outline and every junction fan near it, as the
    /// tiles lay them. What a thing beside the road (a crossing gate's mast) asks before it is stood there.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>Plan distance from p to the nearest road pavement at p's own level (within <paramref name="tol"/> of y); 0 on it;
        /// <paramref name="reach"/> where there is none that near. <paramref name="edge"/>: the ribbon (-1: none, or a junction's slab).</summary>
        public static float PavementClear(CityMap map, Trims trims, Vector2 p, float y, float reach, out int edge, float tol = 2.5f)
        {
            edge = -1; float best = reach;
            if (map == null || trims == null || trims.atA == null) return best;
            GatherNear(map, p, p, reach);
            GatherPavement(map, trims);
            for (int k = 0; k < nearEdges.Count; k++)
            {
                var ol = OutlineOf(map, trims, nearEdges[k]);
                if (ol.L == null || p.x < ol.minX - best || p.x > ol.maxX + best || p.y < ol.minZ - best || p.y > ol.maxZ + best) continue;
                for (int i = 1; i < ol.L.Length; i++)
                {
                    if (ol.BlockMisses(i, p.x - best, p.y - best, p.x + best, p.y + best)) { i += Outline.Block - 1; continue; }
                    Vector3 a = ol.L[i - 1], b = ol.L[i], c = ol.R[i], d = ol.R[i - 1];
                    if (Mathf.Abs((a.y + c.y) * 0.5f - y) > tol) continue;
                    float m = Mathf.Min(PcTri(p, a, b, c), PcTri(p, a, c, d));
                    if (m < best) { best = m; edge = nearEdges[k]; if (best <= 0f) return 0f; }
                }
            }
            foreach (int n in nearFans)
            {
                var fan = fanPolys[n];
                if (fan.tris == null || (p - fan.centre).magnitude > fan.reach + best) continue;
                for (int i = 0; i + 2 < fan.tris.Length; i += 3)
                {
                    if (Mathf.Abs(fan.tris[i].y - y) > tol) continue;
                    float m = PcTri(p, fan.tris[i], fan.tris[i + 1], fan.tris[i + 2]);
                    if (m < best) { best = m; edge = -1; if (best <= 0f) return 0f; }
                }
            }
            return best;
        }

        /// <summary>Plan distance from a point to a triangle, 0 inside (any winding).</summary>
        static float PcTri(Vector2 p, Vector3 A, Vector3 B, Vector3 C)
        {
            Vector2 a = new Vector2(A.x, A.z), b = new Vector2(B.x, B.z), c = new Vector2(C.x, C.z);
            float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
            if (Mathf.Abs(area) > 1e-5f)
            {
                float s = Mathf.Sign(area);
                float u = s * ((b.x - a.x) * (p.y - a.y) - (p.x - a.x) * (b.y - a.y)), v = s * ((c.x - b.x) * (p.y - b.y) - (p.x - b.x) * (c.y - b.y)),
                      w = s * ((a.x - c.x) * (p.y - c.y) - (p.x - c.x) * (a.y - c.y));
                if (u >= 0f && v >= 0f && w >= 0f) return 0f;
            }
            return Mathf.Min(PcSeg(p, a, b), Mathf.Min(PcSeg(p, b, c), PcSeg(p, c, a)));
        }

        static float PcSeg(Vector2 p, Vector2 a, Vector2 b)
        {
            var d = b - a; float l2 = d.sqrMagnitude, t = l2 > 1e-10f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / l2) : 0f;
            return Vector2.Distance(p, a + d * t);
        }

        /// <summary>Does this side of a road (-1 right of a->b, +1 left) carry a kerb: a walk's, a kerb alone, or a kerbed median's?</summary>
        public static bool KerbedSide(CityMap map, CityMap.Edge e, int side) =>
            WalkSide(map, e, side) || CurbOnly(map, e) || (side > 0 && e.oneway && CurbMedianEdge(map, e));
    }
}
