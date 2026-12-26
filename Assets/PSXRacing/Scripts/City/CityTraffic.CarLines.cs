using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE CARS KEEP TO THE PAINTED LANES (LANES, 12-25)
    //
    //  A car's lane was an even share of the road's full width, cut off at the
    //  edge that moves in. The paint does more: where a road narrows or opens
    //  along the way its yellow line and its lane lines go over to the next
    //  piece's. With the lanes read from the photographs 346 pieces of road
    //  have other lanes, some of them changing along the way (Quail Hollow
    //  Road, Idlewild Road, Rocky River Road), and there cars drove astride a
    //  line.
    //
    //  Here a lane lies between two lines of the painted layout, wherever they
    //  are at that point. A line that is not painted there (its lane is opening
    //  or has ended) keeps its own place and is held between its neighbours, so
    //  the lane it bounds narrows to nothing and the others hold. Only pieces
    //  where the even lanes come nearer than 1.2 m to a painted line; all other
    //  roads are driven as before.
    // ======================================================================
    public partial class CityTraffic
    {
        const float ClStep = 3f, ClNear = 1.2f;
        float[][] clTab; byte[] clState;   // 0 not asked yet, 1 even lanes, 2 between the lines
        static readonly List<LineModel.LineAt> clVis = new List<LineModel.LineAt>(12), clHid = new List<LineModel.LineAt>(8);
        static readonly List<int> clF = new List<int>(8), clB = new List<int>(8);

        /// <summary>The two lines a lane lies between. False: this piece keeps the even lanes.</summary>
        bool LineLane(CityMap.Edge e, int dir, int lane, float s, out float bl, out float br)
        {
            bl = br = 0f; int i = e.index; bool eased = e.lmEase != null && e.lmEase.Length > 0; if (!eased && !CityMeshes.PaintPlanOn) return false;
            if (clState == null || clState.Length != map.edges.Length) { clState = new byte[map.edges.Length]; clTab = new float[map.edges.Length][]; }
            if (clState[i] == 0) { clTab[i] = eased ? LineTable(e) : null; if (CityMeshes.PaintPlanOn && CityMeshes.PpRoad(e)) clTab[i] = PhotoTable(e, clTab[i]); clState[i] = (byte)(clTab[i] == null ? 1 : 2); }
            if (clState[i] == 1) return false;
            int nF = lanesF[i], nB = e.oneway ? 0 : lanesB[i], n = dir > 0 ? nF : nB; if (n < 1) return false; lane = Mathf.Clamp(lane, 0, n - 1);
            var T = clTab[i]; int row = nF + 1 + (nB > 0 ? nB + 1 : 0), m = T.Length / row; float x = Mathf.Clamp(s / e.length, 0f, 1f) * (m - 1); int q = Mathf.Min((int)x, m - 2); float f = x - q; int c = dir > 0 ? lane : nF + 1 + lane;
            float a = Mathf.Lerp(T[q * row + c], T[(q + 1) * row + c], f), b = Mathf.Lerp(T[q * row + c + 1], T[(q + 1) * row + c + 1], f);
            if (dir > 0) { br = a; bl = b; } else { bl = a; br = b; }
            return true;
        }

        /// <summary>(PAINTPLAN) The same table with the lines where the photo has them (CityMeshes.PaintPlan.cs); base null: from the even lanes.</summary>
        float[] PhotoTable(CityMap.Edge e, float[] T)
        {
            int i = e.index, nF = lanesF[i], nB = e.oneway ? 0 : lanesB[i], row = nF + 1 + (nB > 0 ? nB + 1 : 0); if (e.length < 1f || nF + nB < 1) return T;
            int m = T != null ? T.Length / row : Mathf.Max(2, Mathf.CeilToInt(e.length / ClStep) + 1);
            if (T == null)
            {
                T = new float[m * row];
                for (int q = 0; q < m; q++)
                {
                    float s = e.length * q / (m - 1);
                    for (int j = 0; j < nF; j++) { LaneBoundsEven(e, 1, j, s, out float l, out float r); T[q * row + j] = r; T[q * row + j + 1] = l; }
                    for (int j = 0; j < nB; j++) { LaneBoundsEven(e, -1, j, s, out float l, out float r); T[q * row + nF + 1 + j] = l; T[q * row + nF + 2 + j] = r; }
                }
            }
            if (nF > 0) CityMeshes.PpLaneLines(e, T, m, row, 0, nF + 1, 1f); if (nB > 0) CityMeshes.PpLaneLines(e, T, m, row, nF + 1, nB + 1, -1f);
            return T;
        }

        /// <summary>Per station the lines that bound the lanes: those of a-&gt;b from the right-hand edge in, then those of b-&gt;a from the left-hand edge in.</summary>
        float[] LineTable(CityMap.Edge e)
        {
            int i = e.index, nF = lanesF[i], nB = e.oneway ? 0 : lanesB[i]; if (e.length < 1f) return null; var lay = LineModel.LayoutOf(e); int n = lay.m.Length; clF.Clear(); clB.Clear();
            bool Yellow(int k) => lay.kind[k] == LineModel.KYellow || lay.kind[k] == LineModel.KYellowDash;
            for (int k = n - 1; k >= 0; k--) { byte d = lay.kind[k]; if (clF.Count == 0 ? d == LineModel.KEdgeM : d == LineModel.KWhiteDash) clF.Add(k); else if (clF.Count > 0 && (Yellow(k) || d == LineModel.KEdgeP)) { clF.Add(k); break; } }
            if (nB > 0) for (int k = 0; k < n; k++) { byte d = lay.kind[k]; if (clB.Count == 0 ? d == LineModel.KEdgeP : d == LineModel.KWhiteDash) clB.Add(k); else if (clB.Count > 0 && (Yellow(k) || d == LineModel.KEdgeM)) { clB.Add(k); break; } }
            if (clF.Count != nF + 1 || (nB > 0 && clB.Count != nB + 1)) return null;
            int row = nF + 1 + (nB > 0 ? nB + 1 : 0), m = Mathf.Max(2, Mathf.CeilToInt(e.length / ClStep) + 1); var T = new float[m * row]; bool need = false;
            for (int q = 0; q < m; q++)
            {
                float s = e.length * q / (m - 1); LineModel.LinesAt(e, s, clVis, clHid); LineModel.ExtentsBefore(e, s, out float eM, out float eP);
                float At(int k) { foreach (var l in clVis) if (l.k == k) return l.lat; foreach (var l in clHid) if (l.k == k) return l.lat; return float.NaN; }
                bool Side(List<int> L, int o, float sg, float edge)
                {   // sg +1: laterals rise from the first line to the last
                    int c = L.Count - 1; float p0 = At(L[0]), pn = At(L[c]); if (float.IsNaN(p0)) p0 = edge; if (float.IsNaN(pn)) return false; if ((pn - p0) * sg < 0f) pn = p0; float was = p0; T[q * row + o] = p0; T[q * row + o + c] = pn;
                    for (int j = 1; j < c; j++) { float p = At(L[j]); if (float.IsNaN(p)) return false; p = sg > 0f ? Mathf.Clamp(p, was, pn) : Mathf.Clamp(p, pn, was); T[q * row + o + j] = was = p; }
                    return true;
                }
                if (!Side(clF, 0, 1f, -(eM - e.shr)) || (nB > 0 && !Side(clB, nF + 1, -1f, eP - e.shl))) return null;
                for (int d = 1; d >= -1 && !need; d -= 2) for (int j = 0, c = d > 0 ? nF : nB; j < c && !need; j++)
                    { float at = LaneBoundsEven(e, d, j, s, out float l9, out float r9); if (l9 - r9 < 2.4f) continue; foreach (var l in clVis) if (Mathf.Abs(l.lat - at) < ClNear) { need = true; break; } }
            }
            return need ? T : null;
        }
    }
}
