using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  A CURB THAT BEGINS IN THE OPEN (GROUND 12-30, seen from the driver's seat on the approach to the Moores Chapel circle). Where a curb begins or ends with nothing beside
    //  it, it comes up from the ground over the length a dropped curb has everywhere else (CurbCutWingM), and its gutter grows out of the pavement's edge (PanOutM). Two things
    //  kept that from happening: the gutter was told "it goes on" by a street that only thought so (a junction ahead, a corner's end), and a corner's curb came up within its
    //  first step. Now a gutter goes on where there is another one to go on into: in this tile it is looked for, in another tile the street's own width says so.
    //  PSX_CITY_CURBSTART=1 (off: the curbs as they were).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool CurbStartOn = System.Environment.GetEnvironmentVariable("PSX_CITY_CURBSTART") != "0";
        public static int CsPanEnds, CsCurbEnds; static bool panTa, panTb;
        const float CsLookM = 1.8f, CsBlindM = 3f;
        /// <summary>Is there another piece of gutter to go on into, past the end p of a chain (from: the chain's point before it)? Close to the tile's border the next tile's cannot be seen: yes.</summary>
        static bool CsGoesOn(Vector3 p, Vector3 from, List<PanSeg> segs, HashSet<int> chain)
        {
            float x = p.x + tileOrigin.x, z = p.z + tileOrigin.z; if (!CityParts.Here(new Vector2(x, z))) return true; if (x < panMin.x + CsBlindM || z < panMin.y + CsBlindM || x > panMax.x - CsBlindM || z > panMax.y - CsBlindM) return true;
            var d = new Vector2(p.x - from.x, p.z - from.z).normalized;
            for (int j = 0; j < segs.Count; j++)
            {
                if (chain.Contains(j)) continue; var g = segs[j]; if (Mathf.Abs(g.a.y - p.y) > 0.6f && Mathf.Abs(g.b.y - p.y) > 0.6f) continue; var a = new Vector2(g.a.x - p.x, g.a.z - p.z); var ab = new Vector2(g.b.x - g.a.x, g.b.z - g.a.z); float t = Mathf.Clamp01(-Vector2.Dot(a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f)); var q = a + ab * t;
                if (q.sqrMagnitude < CsLookM * CsLookM && Vector2.Dot(q, d) > -0.3f) return true;
            }
            CsPanEnds++; if (PanTell != null) PanTell($"gutter ends in the open at {x:0.0},{z:0.0}"); return false;
        }
        /// <summary>Along a corner's side: the points where its curb begins or ends in the open, as metres from its first point (KrLay).</summary>
        static readonly List<float> csAt = new List<float>(8);
        static void CsCorner(List<FanCorner> ring, in CornerWalk cw, int nR)
        {
            csAt.Clear(); if (!CurbStartOn || !CityParts.Here(cw.P)) return; float u = 0f;
            for (int j = cw.g0; j != cw.g1; j = (j + 1) % nR)
            {
                int jn = (j + 1) % nR; float wa = GroupW(ring, cw, j), wb = GroupW(ring, cw, jn), len = new Vector2(ring[jn].pos.x - ring[j].pos.x, ring[jn].pos.z - ring[j].pos.z).magnitude;
                if (wa <= 0f && wb > 0f) { csAt.Add(u); CsCurbEnds++; } else if (wa > 0f && wb <= 0f) { csAt.Add(u + len); CsCurbEnds++; } u += len;
            }
        }
        /// <summary>For one length of it: the ends within a wing's reach (CurbCutWings eases the curb up from them).</summary>
        static void CsReach(float u, float len) { if (!CurbStartOn) return; foreach (float c in csAt) if (c - u > -CurbCutWingM && c - u < len + CurbCutWingM) wingRampU.Add(c - u); }
        /// <summary>A street's curb that stops at a joint of two pieces, the next one without a curb on that side.</summary>
        static bool CsJointEnd(CityMap map, CityMap.Edge e, int node, int side)
        {
            var l = map.nodeEdges[node]; if (l.Count != 2 || !CityParts.Here(map.nodes[node])) return false; var o = map.edges[l[0] == e.index ? l[1] : l[0]]; if (o.index == e.index || o.a == o.b) return false; return !WalkSide(map, o, (e.b == node) == (o.a == node) ? side : -side);
        }
    }
}
