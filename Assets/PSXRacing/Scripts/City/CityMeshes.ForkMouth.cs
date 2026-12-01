using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  ROADS 11-30, THE LANE ALONGSIDE (under the shallow-fork rule, PSX_CITY_SHALLOWFORK=1).
    //
    //  A shallow branch with no merge zone (a host below tier 1, a zone turned away, a slip lane that runs beside its
    //  road for 100 m and more) is clipped onto its host: its lane runs on inside the host's pavement to the node, and
    //  the host's SOLID edge line lay along that lane (the fork check's ACROSS). The old mouth rule dotted the line only
    //  between 5 and 35 degrees, from a straight-line estimate at the node, on the host's first piece, 60 m at most:
    //  a lane alongside (under 5 degrees) kept the solid line for its whole length.
    //
    //  The rule: the host's edge line is a DOTTED lane line (MUTCD 2009 3B.04 par. 22-24 / 3B.09: a dotted line where
    //  a lane does not go on, and across a merge or diverge) for exactly as long as it lies inside the branch's
    //  travelled way: from where the branch's outer lane edge crosses it to where the branch's inner lane edge has
    //  left it (the theoretical gore: from there the two solid lines part). Measured on the two roads as drawn (the
    //  line model's own lines and extents, sampled every metre along the branch), followed through the host's pieces.
    //  Paint only: no lane, no ribbon, no ease moves.
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>A branch that leaves its host at over 35 degrees and then runs beside it this far (a slip lane drawn
        /// with a jog at its node: Providence Road's lane to I-485, 4.9 m out in 12 m and then 180 m alongside) is a lane
        /// alongside all the same.</summary>
        const float SfAlongsideMinM = 30f;
        /// <summary>(roads 12-01) Rule 8's own sub-switch: PSX_CITY_SF_MOUTHS=0 keeps every mouth as OLD (the host's line
        /// solid, Five Points' dotted) while the rest of the rule stands.</summary>
        public static bool SfMouthsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SF_MOUTHS") != "0";
        /// <summary>Since the last marks: mouths laid by the measured rule, their pieces and metres.</summary>
        public static int SfMouths, SfMouthPieces; public static float SfMouthM;
        static readonly List<LineModel.LineAt> sfMouthLines = new List<LineModel.LineAt>(16);

        /// <summary>L is one of two (or more) branches of host M at this node on one side of it, the same way (both leave
        /// or both arrive): their gores lie in each other's pavement, and each keeps the old filler under both.</summary>
        static bool SfOuterSibling(CityMap map, Trims t, CityMap.Edge L, CityMap.Edge M, int node)
        {
            var dM = OutDir(M, node); var dL = OutDir(L, node);
            float crossL = dM.x * dL.y - dM.y * dL.x;
            bool leaves = L.a == node;
            foreach (int ki in map.nodeEdges[node])
            {
                if (ki == L.index || ki == M.index) continue;
                var K = map.edges[ki];
                if (K.a == K.b || t.BranchAt(K, node) != M.index || (K.a == node) != leaves) continue;
                var dK = OutDir(K, node);
                float crossK = dM.x * dK.y - dM.y * dK.x;
                if ((crossK >= 0f) != (crossL >= 0f)) continue;   // the other side of the host
                return true;   // (either of the two: the inner one's ground lay as an island in the outer one's pavement, n3854)
            }
            return false;
        }

        /// <summary>The dotted mouth of branch L on host M at a node, measured. False: nothing laid (the caller's old
        /// rule decides).</summary>
        static bool SfMouthRun(CityMap map, Trims t, CityMap.Edge L, CityMap.Edge M, int node, float minRun = 0f)
        {
            var near = new List<int>(8);
            var host = MitredChain(map, t, M, node, GoreReach + 60f, near);
            var br = BuildChain(map, L, node, linkChain: true, GoreReach + 10f, host);
            if (host.pts.Count < 2 || br.pts.Count < 2) return false;
            int side = 0;
            float x0 = float.MaxValue, x1 = float.MinValue;
            float reach = Mathf.Min(br.Length, GoreReach);
            for (float tt = 0f; tt <= reach; tt += 1f)
            {
                if (!br.Walk(tt, out var E, out float sE, out var p, out var dirL)) break;
                host.Project(p, out var H, out float sM, out var q, out var dirM, out bool atEnd, out float arc);
                if (atEnd) break;
                var rM = new Vector2(-dirM.y, dirM.x);
                float off = Vector2.Dot(p - q, rM);
                if (side == 0) { if (Mathf.Abs(off) > 0.4f) side = off >= 0f ? 1 : -1; else continue; }
                else if (off * side < -0.4f) break;   // it has crossed its host: not a lane alongside
                // the host's edge line on the branch's side, as the line model lays it there
                var tH = H.TangentAt(sM);
                bool same = Vector2.Dot(rM, new Vector2(-tH.y, tH.x)) >= 0f;
                int sideH = same ? side : -side;
                var layH = LineModel.LayoutOf(H);
                int kH = LineOfKind(layH, sideH > 0 ? LineModel.KEdgeP : LineModel.KEdgeM);
                if (kH < 0) continue;
                LineModel.LinesAt(H, sM, sfMouthLines);
                if (!FindLat(sfMouthLines, kH, out float latH)) continue;
                float hLine = latH * sideH;   // toward the branch, off the host's own line
                // the branch's travelled way against it: its inner and outer lane edges
                var rL = new Vector2(-dirL.y, dirL.x);
                float lSign = Vector2.Dot(rL, rM) >= 0f ? -side : side;   // toward the host, in the branch's frame
                float inLane = Mathf.Max(0f, ExtToward(E, sE, rL, lSign) - ShoulderToward(E, sE, rL, lSign));
                float outLane = Mathf.Max(0f, ExtToward(E, sE, rL, -lSign) - ShoulderToward(E, sE, rL, -lSign));
                float dIn = Vector2.Dot(p + rL * (lSign * inLane) - q, rM) * side;
                float dOut = Vector2.Dot(p - rL * (lSign * outLane) - q, rM) * side;
                if (dOut < hLine - 0.1f) continue;   // still inside the host's lanes: the host's own lane
                if (dIn > hLine + 0.1f) { if (x1 > x0) break; continue; }   // its inner lane edge has left the line
                x0 = Mathf.Min(x0, arc); x1 = Mathf.Max(x1, arc);
            }
            if (x1 < x0) return false;
            x0 = Mathf.Max(0f, x0 - 1.6f); x1 = Mathf.Min(host.Length, x1 + 1.6f);
            if (x1 - x0 < Mathf.Max(0.3f, minRun)) return false;
            bool any = false;
            for (int i = 0; i < host.edges.Count; i++)
            {
                var P = host.edges[i];
                if (!host.PieceRange(P, out float c0, out float c1)) continue;
                float a = Mathf.Max(x0, c0), b = Mathf.Min(x1, c1);
                if (b - a < 0.3f) continue;
                bool fromA = P.a == near[i];
                int sideP = fromA ? side : -side;
                var lay = LineModel.LayoutOf(P);
                int k = LineOfKind(lay, sideP > 0 ? LineModel.KEdgeP : LineModel.KEdgeM);
                if (k < 0) continue;
                float s0 = fromA ? a - c0 : P.length - (b - c0), s1 = fromA ? b - c0 : P.length - (a - c0);
                s0 = Mathf.Max(0f, s0); s1 = Mathf.Min(P.length, s1);
                if (s1 - s0 < 0.3f) continue;
                AddMark(new PaintMark { style = MkDW, edge = P.index, s0 = s0, s1 = s1, k = k, what = "dotted mouth of e" + L.index + " (measured)" });
                SfMouthPieces++; SfMouthM += s1 - s0;
                byte lk = lay.kind[k];
                if (!any && (lk == LineModel.KYellow || lk == LineModel.KYellowDash)) MarkStats.mouthsDottedYellow++;
                any = true;
            }
            if (!any) return false;
            SfMouths++; MarkStats.mouths++; MarkStats.mouthsDotted++;
            return true;
        }
    }
}
