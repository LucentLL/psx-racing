using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// PATCH-7 (12-21, fleet 5.6): what a driver still saw at a survey patch, fixed at its cause. Everything here acts only
    /// where a survey patch stands (no plan staged: nothing here runs, the tiles are unchanged).
    ///
    /// 1. THE ROAD KEEPS ITS WIDTH THROUGH THE JUNCTION (SpShiftRun). A road's ribbon is up to 2.5 m narrower a side than its
    ///    surveyed pavement; the patch took the surveyed edge as it lies and eased it onto the ribbon in the last 12 m, so
    ///    every T grew a trapezoid bulge opposite its side street and every corner a wave (n7226, n1556, n19042). Now the
    ///    surveyed edge between two rows is MOVED AS A WHOLE by the offset its two ribbons have there: along the far side of a
    ///    T the edge runs straight from ribbon to ribbon, a corner keeps its surveyed radius and meets both ribbons in line.
    ///    Where the ribbons stand on the survey (lanes-1221) the offset is nothing and the edge is the survey's own.
    /// 2. ONE LINE MODEL (SpRibbonLines): the lines a patch carries are the lines the ribbon DRAWS at its row (an unmarked
    ///    street's none, a curbed side's no edge line), each from the row on its own lateral to where the old ribbon ended;
    ///    between the old ends the old junction's own through lines, edge lines included. The patch adds no line of its own.
    /// 3. ONE KERB RULE (SpPlanW): the corner takes the kerb its two ribbons have (a curb alone too), grass only where the
    ///    walk plan builds neither.
    /// 4. NOTHING ELSE OF THE MAP LIES IN A PATCH (SpClearPatches): one mask, by geometry, over every ground, walk, median,
    ///    kerb, bank and barrier piece of the tile after all of them are laid: the part inside a patch's outline that stands
    ///    at or above its surface is cut away. No builder is asked, so none can be forgotten.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>PSX_CITY_SP_SHIFT=0: PATCH-6's outline (the surveyed edge as it lies, eased over the last 12 m).</summary>
        public static bool SpShiftOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_SHIFT") != "0";
        /// <summary>PSX_CITY_SP_ONELINES=0: PATCH-6's carried lines and its edge line along the patch's own edge.</summary>
        public static bool SpOneLinesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_ONELINES") != "0";
        /// <summary>PSX_CITY_SP_CLEAR=0: nothing cut out of a patch (tools).</summary>
        public static bool SpClearOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_CLEAR") != "0";
        /// <summary>PSX_CITY_SP_KERB7=0: PATCH-6's kerb rule.</summary>
        public static bool SpKerb7On = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_KERB7") != "0";
        public static int SpShifted, SpMouthsClosed; public static float SpShiftMax;

        /// <summary>Junctions of the plan whose rows do not lie on today's ribbons (left on the old builder).</summary>
        public static int SpPlanOff;
        static bool SpPlanFits(CityMap map, JunctionSurfaces.Built b)
        {
            var r = b.res;
            for (int i = 0; i < r.arms.Count; i++)
            {
                var a = r.arms[i]; var e = map.edges[a.id]; float row = r.sR[i], s = a.fromA ? row : e.length - row; if (s < -0.01f || s > e.length + 0.01f) return false;
                var t = e.TangentAt(s); if (!a.fromA) t = -t; var left = new Vector2(-t.y, t.x); LineModel.Extents(e, s, out float eM, out float eP); var p = e.PointAt(s) - b.origin;
                if ((p + left * (a.fromA ? eP : eM) - r.rowL[i]).sqrMagnitude > 0.05f * 0.05f || (p - left * (a.fromA ? eM : eP) - r.rowR[i]).sqrMagnitude > 0.05f * 0.05f || Mathf.Abs(e.YAt(s) - r.yR[i]) > 0.01f) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ 1. the edge between two rows
        static float SpSm(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        /// <summary>A PAVED OPENING THE MAP LACKS (a drive, an alley, an unmapped side street) between two rows: where the edge
        /// runs away from the junction and comes back within 16 m of where it left, its mouth is closed straight across (the
        /// kerb line runs on past a drive's mouth; the drive itself is laid by CityHouses / the lots).</summary>
        static bool SpCloseMouths(List<Vector2> S)
        {
            bool any = false;
            // a hair-thin wedge (two survey polygons' seam, n17443): out and back within half a metre
            for (int i = 0; i + 2 < S.Count; i++)
            {
                float arc = 0f; int best = -1;
                for (int j = i + 1; j < S.Count && arc < 25f; j++) { arc += (S[j] - S[j - 1]).magnitude; if (j < i + 2) continue; float chord = (S[j] - S[i]).magnitude; if (chord < 0.6f && arc > 4f * chord + 0.5f) best = j; }
                if (best > 0) S.RemoveRange(i + 1, best - i - 1);
            }
            for (int i = 0; i + 2 < S.Count; i++)
            {
                float arc = 0f, far = S[i].magnitude; int best = -1;
                for (int j = i + 1; j < S.Count; j++)
                {
                    arc += (S[j] - S[j - 1]).magnitude; far = Mathf.Max(far, S[j].magnitude);
                    if (j < i + 2) continue;
                    float chord = (S[j] - S[i]).magnitude;
                    if (chord > 16f || arc < 2.5f * chord || far < Mathf.Max(S[i].magnitude, S[j].magnitude) + 2.5f) continue;
                    best = j;
                }
                if (best > 0) { S.RemoveRange(i + 1, best - i - 1); any = true; }
            }
            if (any) SpMouthsClosed++;
            return any;
        }

        /// <summary>(ROADSALL) The side of a road that runs on, faired. The county's pavement goes into every drive, bus bay and lot entrance the map does not
        /// know, and the kerb followed it: a square bite out of the verge every few metres. Read as a distance from one smooth line between the two
        /// ribbons' corners: what stands out for less than 24 m goes, the rest goes out and comes back at one in five at the most. Never beyond
        /// the survey's own edge. In place: into[first..]. PSX_CITY_SP_BULGE=0: as surveyed.</summary>
        static readonly bool SpBulgeOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_BULGE") != "0"; public static int SpBulges;
        /// <summary>A bite into the verge at a corner: pavement standing out by over a metre behind a chord of at most 14 m goes; the kerb runs straight on past it.</summary>
        static void SpCloseBites(List<Vector2> S)
        {
            for (int pass = 0; pass < 6; pass++)
            {
                float most = 1f, wide = 0f; int bp = -1, bq = -1;
                for (int p = 0; p + 2 < S.Count; p++)
                {
                    float far = 0f; for (int q = p + 2; q < S.Count; q++)
                    {
                        var d = S[q] - S[p]; float L = d.magnitude; if (L > 14f) { if (L > 40f) break; continue; } if (L < 0.5f) continue; far = float.MinValue; for (int z = p + 1; z < q; z++) { var w = S[z] - S[p]; far = Mathf.Max(far, (d.y * w.x - d.x * w.y) / L); }
                        if (far > most + 0.02f || (far > most - 0.02f && bp >= 0 && L > wide)) { most = Mathf.Max(most, far); wide = L; bp = p; bq = q; }
                    }
                }
                if (bp < 0) return; S.RemoveRange(bp + 1, bq - bp - 1); SpBites++;
            }
        }
        public static int SpBites;
        static bool SpSideFair(List<Vector2> into, int first, Vector2 A, Vector2 B, Vector2 tI, Vector2 tJ)
        {
            const float Step = 0.5f, Open = 24f, Slope = 0.2f, Reach = 12f; float Lc = (B - A).magnitude; if (Lc < 4f || into.Count - first < 2) return false;
            var Q = new List<Vector2>(into.Count - first + 2) { A }; for (int k = first; k < into.Count; k++) Q.Add(into[k]); Q.Add(B);
            Vector2 C(float t) { float t2 = t * t, t3 = t2 * t; return (2f * t3 - 3f * t2 + 1f) * A + (t3 - 2f * t2 + t) * Lc * -tI + (-2f * t3 + 3f * t2) * B + (t3 - t2) * Lc * tJ; }
            int n = Mathf.Clamp(Mathf.CeilToInt(Lc / Step), 8, 400); var P = new Vector2[n + 1]; var N = new Vector2[n + 1]; var off = new float[n + 1]; for (int k = 0; k <= n; k++) P[k] = C(k / (float)n);
            for (int k = 0; k <= n; k++) { var d = P[Mathf.Min(n, k + 1)] - P[Mathf.Max(0, k - 1)]; d = d.normalized; N[k] = new Vector2(d.y, -d.x); }   // (off the pavement: right of the way from A to B)
            for (int k = 0; k <= n; k++)
            {
                off[k] = float.NaN; if (k == 0 || k == n) { off[k] = 0f; continue; }
                for (int q = 0; q + 1 < Q.Count; q++)
                {
                    var a = Q[q] - P[k]; var ab = Q[q + 1] - Q[q]; var u = new Vector2(-N[k].y, N[k].x); float da = Vector2.Dot(a, u), db = da + Vector2.Dot(ab, u); if ((da > 0f) == (db > 0f)) continue; float w = Vector2.Dot(a + ab * (da / (da - db)), N[k]);
                    if (Mathf.Abs(w) < Reach && (float.IsNaN(off[k]) || w < off[k])) off[k] = w;   // (the first edge met on the way out from the road)
                }
            }
            for (int k = 1; k < n; k++) if (float.IsNaN(off[k])) { int b = k; while (float.IsNaN(off[b])) b++; if ((b - k) * Lc / n > 6f) return false; for (int q = k; q < b; q++) off[q] = Mathf.Lerp(off[k - 1], off[b], (q - k + 1f) / (b - k + 1f)); k = b; }
            float ds = Lc / n; int h = Mathf.Max(1, Mathf.RoundToInt(Open / ds)); float At(int q) => q < 0 || q > n ? 0f : off[q];
            // opened: the most, over the windows of 24 m that hold this place, of the least in the window (beyond the rows: the ribbon's edge)
            var least = new float[n + 1 + h]; for (int s = -h; s <= n; s++) { float m = float.MaxValue; for (int q = s; q <= s + h; q++) m = Mathf.Min(m, At(q)); least[s + h] = m; }
            var g = new float[n + 1]; for (int k = 0; k <= n; k++) { float m = float.MinValue; for (int s = k - h; s <= k; s++) m = Mathf.Max(m, least[s + h]); g[k] = Mathf.Min(off[k], m); }
            for (int k = 1; k <= n; k++) g[k] = Mathf.Min(g[k], g[k - 1] + Slope * ds); for (int k = n - 1; k >= 0; k--) g[k] = Mathf.Min(g[k], g[k + 1] + Slope * ds);
            float most = 0f; for (int k = 0; k <= n; k++) most = Mathf.Max(most, off[k] - g[k]); if (most < 0.35f) return false;
            // (rounded over 3 m, and thinned to 2 cm)
            for (int pass = 0; pass < 6; pass++) { float p0 = g[0]; for (int k = 1; k < n; k++) { float v = 0.25f * p0 + 0.5f * g[k] + 0.25f * g[k + 1]; p0 = g[k]; g[k] = v; } }
            var R = new List<Vector2>(n + 1); for (int k = 0; k <= n; k++) R.Add(P[k] + N[k] * g[k]); for (int k = 1; k + 1 < R.Count;) if (Vector2.Dot(R[k] - R[k - 1], R[k + 1] - R[k]) <= 0f) R.RemoveAt(k); else k++;
            var keep = new List<Vector2>(); for (int i = 0; i < R.Count - 1;) { int j = i + 1; for (int k = i + 2; k < R.Count && (R[k] - R[i]).magnitude < 12f; k++) { var ab = R[k] - R[i]; float L2 = ab.sqrMagnitude; bool ok = L2 > 1e-6f; for (int q = i + 1; q < k && ok; q++) { float t = Vector2.Dot(R[q] - R[i], ab) / L2; ok = (R[i] + ab * t - R[q]).magnitude < 0.01f; } if (!ok) break; j = k; } if (j < R.Count - 1) keep.Add(R[j]); i = j; }
            into.RemoveRange(first, into.Count - first); into.AddRange(keep); return true;
        }
        static readonly bool SpEaseOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_EASE") != "0"; public static int SpEased;
        /// <summary>The surveyed edge S from arm i's row (S[0]: the edge left of its line there) round to arm j's row (the last
        /// point: the edge right of its line), moved so it starts on arm i's ribbon corner <paramref name="A"/> and ends on arm
        /// j's <paramref name="B"/>. tI / tJ: the two arms' directions out of the junction at their rows. The moved points
        /// between the two corners go into <paramref name="into"/>. False: over 5 m between survey and ribbon.</summary>
        static float spShiftMaxM = 5f;
        static bool SpShiftRun(List<Vector2> S, Vector2 A, Vector2 B, Vector2 tI, Vector2 tJ, List<Vector2> into)
        {
            int m = S.Count; if (m < 2) return true;
            var vi = A - S[0]; var vj = B - S[m - 1];
            var nI = new Vector2(-tI.y, tI.x); var nJ = new Vector2(tJ.y, -tJ.x);   // off the pavement on that side of each arm
            float ai = Vector2.Dot(vi, nI), aj = Vector2.Dot(vj, nJ);
            if (Mathf.Abs(ai) > spShiftMaxM || Mathf.Abs(aj) > spShiftMaxM || vi.magnitude > spShiftMaxM + 0.5f || vj.magnitude > spShiftMaxM + 0.5f) return false;
            // the one displacement that puts the edge on both ribbons (least squares; held small where the two roads run side by side)
            const float eps = 0.03f;
            float a = nI.x * nI.x + nJ.x * nJ.x + eps, b = nI.x * nI.y + nJ.x * nJ.y, d = nI.y * nI.y + nJ.y * nJ.y + eps;
            var r = nI * ai + nJ * aj; float det = a * d - b * b;
            var D = det > 1e-6f ? new Vector2((d * r.x - b * r.y) / det, (a * r.y - b * r.x) / det) : 0.5f * (vi + vj);
            if (D.magnitude > 6f) D = D.normalized * 6f;
            // round a nose (a fork's gore, a median: the two roads go the same way) the nose stays where the survey has it and
            // each side eases onto its own ribbon
            bool nose = Vector2.Dot(tI, tJ) > 0.5f; if (nose) D = 0.5f * (vi + vj);
            // densified: the displacement changes along a straight stretch too
            var P = new List<Vector2>(m * 2); var dir = new List<Vector2>(m * 2);
            for (int k = 0; k + 1 < m; k++)
            {
                var ab = S[k + 1] - S[k]; float len = ab.magnitude; if (len < 1e-4f) continue;
                int q = Mathf.Max(1, Mathf.CeilToInt(len / 1.25f));
                for (int z = 0; z < q; z++) { P.Add(S[k] + ab * (z / (float)q)); dir.Add(ab / len); }
            }
            P.Add(S[m - 1]); dir.Add(dir.Count > 0 ? dir[dir.Count - 1] : -tJ);
            int n = P.Count; var arc = new float[n]; for (int k = 1; k < n; k++) arc[k] = arc[k - 1] + (P[k] - P[k - 1]).magnitude;
            float L = arc[n - 1]; if (L < 0.2f) return true;
            float Ease(Vector2 v, Vector2 nn, float al)
            {
                var res = v - D; float rn = Mathf.Abs(al - Vector2.Dot(D, nn)), rt = Mathf.Abs(Vector2.Dot(res, new Vector2(-nn.y, nn.x)));
                return rn > 0.1f ? 0.5f * L : Mathf.Min(0.45f * L, Mathf.Max(3f, 2f * rt));
            }
            // (ROADSALL) one side of a road that runs on (within 45 deg of straight): no sliding along the road (the displacement that suits both ribbons lay up
            // to 6 m along it, and the kerb came in all at once, a square step at the row: n8656, n8802); in over the whole length instead
            if (SpEaseOn && !nose && Vector2.Dot(nI, nJ) > 0.7f)
            {
                SpEased++; var last9 = A; int first9 = into.Count;
                for (int k = 1; k + 1 < n; k++) { var p = P[k] + Vector2.Lerp(vi, vj, SpSm(arc[k] / L)); if (Vector2.Dot(p - last9, dir[k]) < 0.05f && Vector2.Dot(p - last9, dir[k - 1]) < 0.05f) continue; into.Add(p); last9 = p; }
                while (into.Count > first9 && Vector2.Dot(B - into[into.Count - 1], dir[n - 1]) < 0.05f) into.RemoveAt(into.Count - 1);
                if (SpBulgeOn && SpSideFair(into, first9, A, B, tI, tJ)) SpBulges++;
                SpShifted++; SpShiftMax = Mathf.Max(SpShiftMax, Mathf.Max(Mathf.Abs(ai), Mathf.Abs(aj))); return true;
            }
            float Li = nose ? 0.5f * L : Mathf.Max(0.5f, Ease(vi, nI, ai)), Lj = nose ? 0.5f * L : Mathf.Max(0.5f, Ease(vj, nJ, aj));
            var last = A; int first = into.Count;
            for (int k = 1; k + 1 < n; k++)
            {
                var p = P[k] + D + (vi - D) * (1f - SpSm(arc[k] / Li)) + (vj - D) * (1f - SpSm((L - arc[k]) / Lj));
                if (Vector2.Dot(p - last, dir[k]) < 0.05f && Vector2.Dot(p - last, dir[k - 1]) < 0.05f) continue;   // the edge never runs back on itself
                into.Add(p); last = p;
            }
            while (into.Count > first && Vector2.Dot(B - into[into.Count - 1], dir[n - 1]) < 0.05f) into.RemoveAt(into.Count - 1);
            SpShifted++; SpShiftMax = Mathf.Max(SpShiftMax, Mathf.Max(Mathf.Abs(ai), Mathf.Abs(aj)));
            return true;
        }

        // ------------------------------------------------------------------ 2. the ribbon's own lines
        /// <summary>The lines edge e's ribbon DRAWS at arc s (CityMeshes.EmitRibbon / DrawnLines read the same): the line model's
        /// there, less a junction complex's, an unmarked street's, a measured kerb side's and a curbed side's edge line.</summary>
        static void SpRibbonLines(CityMap.Edge e, float s, List<LineModel.LineAt> into)
        {
            var lay = LineModel.LayoutOf(e);
            if (IsJcl(e) || lay.m.Length == 0) { into.Clear(); return; }
            LineModel.LinesAt(e, s, into);
            if (RoadSurfaceOn) JunctionMeasures.DropKerbEdgeLines(e, s, lay, into);
            int noEdge = CurbNoEdgeLines(e); if (noEdge == 0) return;
            int w = 0;
            for (int i = 0; i < into.Count; i++)
            {
                byte k = lay.kind[into[i].k];
                if ((k == LineModel.KEdgeP && (noEdge & 1) != 0) || (k == LineModel.KEdgeM && (noEdge & 2) != 0)) continue;
                into[w++] = into[i];
            }
            into.RemoveRange(w, into.Count - w);
        }
        /// <summary>THE ROAD THAT RUNS THROUGH a patch: the most opposite pair of arms (a name in common first) of which neither
        /// stops there (CitySignals: a STOP on one arm makes the other two the through road - n1403: Old Potters Road stops, West
        /// Sugar Creek runs on); none at a signal or an all-way stop. Its lines are never broken by the road that joins it.</summary>
        static bool SpHostPair(CityMap map, Trims trims, JunctionSurfaces.Built js, out int hA, out int hB)
        {
            hA = hB = -1; float best = -0.5f; var arms = js.res.arms; int tw = -1, h1 = -1, h2 = -1; bool end9 = SpUnhookOn && !js.slip && SpSplitEnd(map, js, out tw, out h1, out h2);   // (12-23) a divided road's end whose halves hook into the node from both sides: they ran "straight" into each other (n8878)
            for (int i = 0; i < arms.Count; i++)
                for (int j = i + 1; j < arms.Count; j++)
                {
                    var A = map.edges[arms[i].id]; var B = map.edges[arms[j].id]; int nA = js.nodes.Contains(A.a) ? A.a : A.b, nB = js.nodes.Contains(B.a) ? B.a : B.b;
                    if (IsJcl(A) || IsJcl(B) || (A.oneway && B.oneway && (A.b == nA) == (B.b == nB))) continue;
                    bool hh = end9 && (A.index == h1 || A.index == h2), hj = end9 && (B.index == h1 || B.index == h2); if (hh && hj) continue; bool th = end9 && ((hh && B.index == tw) || (hj && A.index == tw));
                    float d = Vector2.Dot(OutDir(A, nA), OutDir(B, nB)); if (th) d = Mathf.Min(d, Vector2.Dot(SpFarDir(A, nA), SpFarDir(B, nB))); if (d >= -0.5f) continue;
                    int ctl = CitySignals.ControlAt(map, trims.control ?? trims, nA, A.index, B.index, out bool stops); if (ctl == 4 || ctl == 3) return false;
                    if (stops) continue;
                    float sc = d - (RoadKey(A.name).Length > 0 && RoadKey(A.name) == RoadKey(B.name) ? 0.3f : 0f); if (sc >= best) continue;
                    best = sc; hA = A.index; hB = B.index;
                }
            return hA >= 0;
        }
        /// <summary>The two halves of the through road paint their edge line at different places at the node (one brings a lane more:
        /// n1403, 3.7 m): each half's is eased over the patch so they meet halfway. The shift at the node of arm e's edge line
        /// l, in e's own lateral (0: they meet, or no line over there).</summary>
        static float SpEdgeMeet(CityMap map, JunctionSurfaces.Built js, CityMap.Edge e, LineModel.LineAt l, int other)
        {
            if (other < 0) return 0f; var o = map.edges[other]; bool eA = js.nodes.Contains(e.a), oA = js.nodes.Contains(o.a);
            float sO = oA ? 0f : o.length, sE = eA ? 0f : e.length; var near = new List<LineModel.LineAt>(12); LineModel.LinesAt(e, sE, near); float own = float.NaN; foreach (var q in near) if (q.k == l.k) own = q.lat; if (float.IsNaN(own)) own = l.lat;
            float outE = (eA ? own : -own) + SpOffAt(e.index), offO = SpOffAt(other); var ol = new List<LineModel.LineAt>(12); SpRibbonLines(o, sO, ol); float best = float.NaN;
            // (ROADSALL) one half of a divided road and the two-way road it ends in: the half's yellow line meets the other's centre line, white meets white
            bool yel = SpSplitOn && SpYellowEdge(e, l.k); if (yel && !o.oneway) return SpMeetCentre(o, oA, ol, outE, eA);
            foreach (var q in ol) if (SpIsEdgeLine(o, q.k) && !(SpSplitOn && SpYellowEdge(o, q.k) != yel)) { float oo = -(oA ? q.lat : -q.lat) - offO; if (oo * outE > 0f && (float.IsNaN(best) || Mathf.Abs(oo - outE) < Mathf.Abs(best - outE))) best = oo; }
            if (float.IsNaN(best) || Mathf.Abs(best - outE) < 0.03f || Mathf.Abs(best - outE) > 6f) return 0f;
            float half = 0.5f * (best - outE); return eA ? half : -half;
        }
        static bool SpIsEdgeLine(CityMap.Edge e, int k) { byte kd = LineModel.LayoutOf(e).kind[k]; return kd == LineModel.KEdgeP || kd == LineModel.KEdgeM; }

        /// <summary>The through lines the old junction's fan drew beside a curb the ribbon leaves unpainted (ThroughPair pairs the
        /// line model's lines, the ribbon drops a curbed side's edge line): on a patch they go (n7226's white line that began
        /// and ended with the patch).</summary>
        static void SpDropUndrawnEdges(CityMap map, JunctionSurfaces.Built js, CityMap.Edge A, CityMap.Edge B, Vector3 origin, int from)
        {
            var drawn = new List<LineModel.LineAt>(12);
            for (int q = throughStrips.Count - 1; q >= from; q--)
            {
                var st = throughStrips[q]; if (st.c.Count < 2) continue; bool undrawn = false, drawnBy = false;   // (gone only where neither ribbon paints it)
                // each end of the strip lies on one of the two arms' own sections: which line of it, and does the ribbon draw it?
                foreach (var e in new[] { A, B })
                    foreach (var c in new[] { st.c[0], st.c[st.c.Count - 1] })
                    {
                        var w = c + new Vector2(origin.x, origin.z); CityElevation.ProjectOn(e, w, out float s); var t = e.TangentAt(s); var d = w - e.PointAt(s); if (Mathf.Abs(Vector2.Dot(d, t)) > 0.3f) continue;
                        float lat = Vector2.Dot(d, new Vector2(-t.y, t.x)); spLines.Clear(); LineModel.LinesAt(e, s, spLines); var lay = LineModel.LayoutOf(e); bool got = false;
                        foreach (var l in spLines)
                        {
                            if (Mathf.Abs(l.lat - lat) > 0.12f || !SpIsEdgeLine(e, l.k)) continue;
                            if (!got) { got = true; SpRibbonLines(e, s, drawn); }
                            bool keep = false; foreach (var dl in drawn) keep |= dl.k == l.k; if (keep) drawnBy = true; else undrawn = true;
                        }
                    }
                if (undrawn && !drawnBy) { st.c.Clear(); st.n.Clear(); st.v.Clear(); st.paint.Clear(); st.armA = st.armB = -1; throughPool.Push(st); throughStrips.RemoveAt(q); }
            }
        }

        /// <summary>Tools: a survey patch's paint, strip by strip, and what its arms' ribbons draw at their rows.</summary>
        /// <summary>(LANES 12-24, a tool) Every arm of a node: its lines' places every 2 m from the node, and the marks on it.</summary>
        static string SpDescribeArms(CityMap map, int n)
        {
            var s = new System.Text.StringBuilder(); var la = new List<LineModel.LineAt>();
            foreach (int ei in map.nodeEdges[n])
            {
                var e = map.edges[ei]; bool atA = e.a == n; var lay = LineModel.LayoutOf(e); s.Append($"  e{e.index} '{e.name}' {(e.oneway ? "one-way" : "two-way")} {e.length:0.0} m from {(atA ? "a" : "b")}\n");
                for (int k = 0; k < lay.kind.Length; k++)
                {
                    if (lay.kind[k] == LineModel.KWhiteDash) continue; s.Append($"    k{k} kind {lay.kind[k]}:");
                    for (float d = 0f; d < Mathf.Min(44f, e.length); d += 2f) { LineModel.LinesAt(e, atA ? d : e.length - d, la); bool on = false; foreach (var l in la) if (l.k == k) { s.Append($" {l.lat:0.00}{(SpLineOff(e, k, atA ? d : e.length - d) ? "-" : "")}"); on = true; } if (!on) s.Append(" ."); }
                    s.Append('\n');
                }
                var ms = MarksOf(e.index); if (ms != null) foreach (var mk in ms) { float d0 = atA ? Mathf.Min(mk.s0, mk.s1) : e.length - Mathf.Max(mk.s0, mk.s1); if (d0 < 45f) s.Append($"    mark {mk.style} k{mk.k} {d0:0.00}..{(atA ? Mathf.Max(mk.s0, mk.s1) : e.length - Mathf.Min(mk.s0, mk.s1)):0.00} {mk.what}\n"); }
            }
            return s.ToString();
        }
        public static string SpDescribePaint(CityMap map, Trims world, int n)
        {
            var trims = SurfaceTrims(map, world); var js = JunctionSurfaces.AtNode(n); if (js == null || !js.survey) return "no patch at n" + n + "\n" + SpDescribeArms(map, n);
            var s = new System.Text.StringBuilder($"n{n} paint\n"); var la = new List<LineModel.LineAt>();
            foreach (var kv in js.rowOf)
            {
                var e = map.edges[kv.Key]; bool atA = js.nodes.Contains(e.a); int nd = atA ? e.a : e.b; float sRow = atA ? kv.Value : e.length - kv.Value; SpRibbonLines(e, sRow, la);
                s.Append($"  e{e.index} '{e.name}' row {kv.Value:0.00} old trim {(trims.control ?? trims).TrimAt(e, nd):0.00} bar {SpStopBarAt(map, trims, e, nd):0.00} noEdge {CurbNoEdgeLines(e)} lines:");
                foreach (var l in la) s.Append($" k{l.k} {l.lat:0.00}{(SpLineOff(e, l.k, sRow + (atA ? 0.3f : -0.3f)) ? " off beyond" : "")}{(SpLineOff(e, l.k, sRow - (atA ? 0.3f : -0.3f)) ? " off inside" : "")};");
                var ms = MarksOf(e.index); if (ms != null) foreach (var mk in ms) { float d0 = atA ? Mathf.Min(mk.s0, mk.s1) : e.length - Mathf.Max(mk.s0, mk.s1); if (d0 < kv.Value + 3f) s.Append($" [mark {mk.style} k{mk.k} {d0:0.0}..{(atA ? Mathf.Max(mk.s0, mk.s1) : e.length - Mathf.Min(mk.s0, mk.s1)):0.0} {mk.what}]"); }
                s.Append('\n');
            }
            try
            {
                SpThroughLines(map, trims, js, Vector3.zero); int a = throughStrips.Count; SpCarryTell = new System.Text.StringBuilder(); SpCarryLines(map, trims, js, Vector3.zero); s.Append(SpCarryTell); SpCarryTell = null; int b = throughStrips.Count; SpMarkLines(map, trims, js, Vector3.zero);
                for (int i = 0; i < throughStrips.Count; i++)
                {
                    var st = throughStrips[i]; int on = 0; foreach (bool p in st.paint) if (p) on++; var c0 = st.c[0] - js.origin; var c1 = st.c[st.c.Count - 1] - js.origin;
                    s.Append($"  {(i < a ? "thru" : i < b ? "carry" : "mark")} e{st.armA}/{st.armB}: ({c0.x:0.00},{c0.y:0.00}) |{c0.magnitude:0.00}| -> ({c1.x:0.00},{c1.y:0.00}) |{c1.magnitude:0.00}| {on} of {st.paint.Count} painted, first {(st.paint.Count > 0 && st.paint[0])}\n");
                    if (on < st.paint.Count && i < b) { s.Append("     "); for (int q = 0; q < st.c.Count; q++) { var c = st.c[q] - js.origin; s.Append($" ({c.x:0.00},{c.y:0.00}){(q < st.paint.Count ? st.paint[q] ? " =" : " x" : "")}"); } s.Append('\n'); }
                }
            }
            finally { ReleaseStrips(); }
            return s.Append(SpDescribeArms(map, n)).ToString();
        }

        // ------------------------------------------------------------------ 3. the kerb
        static bool SpPatchNode(Trims trims, int node) { if (trims == null || trims.control == null || !SurveyPatchOn || !SpKerb7On) return false; var b = JunctionSurfaces.AtNode(node); return b != null && b.survey; }
        /// <summary>RingStripFits; at a survey patch a strip that turns back on itself round a tight return is narrowed until it
        /// turns (down to the curb alone) - the walk goes on round the corner instead of ending at both rows (n17443).</summary>
        static bool StripFits(List<FanCorner> ring, ref CornerWalk cw, Vector3 origin, bool patch)
        {
            if (RingStripFits(ring, cw, origin)) return true;
            if (!patch) return false;
            float w0 = cw.w0, w1 = cw.w1;
            foreach (float f in new[] { 0.75f, 0.55f, 0.4f, 0.25f }) { cw.w0 = Mathf.Max(Mathf.Min(w0, CurbOnlyW), w0 * f); cw.w1 = Mathf.Max(Mathf.Min(w1, CurbOnlyW), w1 * f); if (RingStripFits(ring, cw, origin)) return true; }
            cw.w0 = w0; cw.w1 = w1; return false;
        }
        /// <summary>The walk plan's width on this edge side at the patch's row, the widest within 9 m out of it: 0 nothing (grass
        /// to the pavement's edge), CurbOnlyW a curb alone, else a walk.</summary>
        static float SpPlanW(CityMap map, JunctionSurfaces.Built js, int edge, int side)
        {
            if (edge < 0 || edge >= map.edges.Length) return 0f;
            var e = map.edges[edge]; float row = js.rowOf.TryGetValue(edge, out float r) ? r : 0f; bool atA = js.nodes.Contains(e.a); float w = 0f;
            for (float d = 0f; d <= 9f; d += 3f) { float s = Mathf.Clamp(row + d, 0f, e.length); w = Mathf.Max(w, PlannedWalkW(map, e, side, atA ? s : e.length - s)); }
            return w > 0f ? w : MsInnerW(map, e, side, atA ? row + 1f : e.length - row - 1f);   // (12-26) a wide median's side: the curb alone
        }

        // ------------------------------------------------------------------ 4. nothing else lies in a patch
        struct SpTri { public Vector2 a, b, c; public bool ea, eb, ec; public float y0, gx, gz, x0, z0, x1, z1, lift; }
        static readonly List<SpTri> spTris = new List<SpTri>(1024);
        static readonly Dictionary<long, List<int>> spGrid = new Dictionary<long, List<int>>();
        public static long SpClearCut, SpClearDropped; public static double SpClearMs;
        public static readonly Dictionary<string, long> SpClearBy = new Dictionary<string, long>();
        /// <summary>A piece is cut where it stands above the patch's surface less this (well under it, it is the ground below).</summary>
        const float SpClearBelowM = 0.05f, SpClearOverM = 3.5f, SpClearInM = 0.03f;

        static void SpClearPatches(CityMap map)
        {
            if (!SpClearOn || rsHere.Count == 0) return;
            bool any = false; foreach (var b in rsHere) any |= b.survey; if (!any) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            spTris.Clear(); foreach (var l in spGrid.Values) l.Clear();
            var seen = new HashSet<(long, long)>();
            foreach (var b in rsHere)
            {
                if (!b.survey) continue;
                var r = b.res; seen.Clear();
                long K(Vector2 p) => ((long)Mathf.RoundToInt(p.x * 500f) << 32) ^ (uint)Mathf.RoundToInt(p.y * 500f);
                for (int t = 0; t + 2 < r.tris.Count; t += 3) for (int q = 0; q < 3; q++) seen.Add((K(r.fillVerts[r.tris[t + q]]), K(r.fillVerts[r.tris[t + (q + 1) % 3]])));
                for (int t = 0; t + 2 < r.tris.Count; t += 3)
                {
                    int i0 = r.tris[t], i1 = r.tris[t + 1], i2 = r.tris[t + 2];
                    var A = r.fillVerts[i0]; var B = r.fillVerts[i1]; var C = r.fillVerts[i2];
                    float det = (B.x - A.x) * (C.y - A.y) - (C.x - A.x) * (B.y - A.y); if (det < 1e-5f) continue;   // (the fill runs anticlockwise)
                    var T = new SpTri
                    {
                        // an edge of the outline (or of an island): held 3 cm inside, so the patch's own kerb on it is never touched
                        ea = !seen.Contains((K(B), K(A))), eb = !seen.Contains((K(C), K(B))), ec = !seen.Contains((K(A), K(C))),
                        a = A + b.origin, b = B + b.origin, c = C + b.origin
                    };
                    float yA = r.fillY[i0], yB = r.fillY[i1], yC = r.fillY[i2];
                    T.gx = ((yB - yA) * (C.y - A.y) - (yC - yA) * (B.y - A.y)) / det; T.gz = ((B.x - A.x) * (yC - yA) - (C.x - A.x) * (yB - yA)) / det;
                    T.y0 = yA - T.gx * T.a.x - T.gz * T.a.y;
                    T.x0 = Mathf.Min(T.a.x, Mathf.Min(T.b.x, T.c.x)); T.x1 = Mathf.Max(T.a.x, Mathf.Max(T.b.x, T.c.x));
                    T.z0 = Mathf.Min(T.a.y, Mathf.Min(T.b.y, T.c.y)); T.z1 = Mathf.Max(T.a.y, Mathf.Max(T.b.y, T.c.y));
                    int id = spTris.Count; spTris.Add(T);
                    for (int cx = Mathf.FloorToInt(T.x0 / LCell); cx <= Mathf.FloorToInt(T.x1 / LCell); cx++)
                        for (int cz = Mathf.FloorToInt(T.z0 / LCell); cz <= Mathf.FloorToInt(T.z1 / LCell); cz++)
                        { long k = LKey(cx, cz); if (!spGrid.TryGetValue(k, out var l)) spGrid[k] = l = new List<int>(16); l.Add(id); }
                }
            }
            if (spTris.Count > 0)
            {
                foreach (var s in new[] { Slot.Ground, Slot.Pavement, Slot.Sidewalk, Slot.MedianBed, Slot.WalkPaver, Slot.Concrete }) SpClearBucket(buckets[(int)s], s.ToString());
                SpClearBucket(kerbBucket, "kerbs"); SpClearBucket(bankBucket, "banks"); SpClearBucket(barrierBucket, "barriers"); SpClearBucket(guardBucket, "guardrails");
            }
            SpClearMs += sw.Elapsed.TotalMilliseconds;
        }

        struct SpV { public Vector3 p; public Vector2 uv; }
        static List<SpV> SpHalf(List<SpV> pc, Vector2 a, Vector2 b, float inset, bool inside)
        {
            var o = new List<SpV>(pc.Count + 2); int m = pc.Count; if (m == 0) return o;
            var d = b - a; float len = d.magnitude; if (len < 1e-6f) { if (inside) o.AddRange(pc); return o; }
            var nl = new Vector2(-d.y, d.x) / len;   // the triangle's inside is on the left
            float F(SpV v) { float f = (v.p.x - a.x) * nl.x + (v.p.z - a.y) * nl.y - inset; return inside ? f : -f; }
            for (int i = 0; i < m; i++)
            {
                var u = pc[i]; var w = pc[(i + 1) % m]; float fu = F(u), fw = F(w);
                if (fu >= 0f) o.Add(u);
                if ((fu >= 0f) != (fw >= 0f)) { float t = fu / (fu - fw); o.Add(new SpV { p = Vector3.Lerp(u.p, w.p, t), uv = Vector2.Lerp(u.uv, w.uv, t) }); }
            }
            return o;
        }
        static float SpArea3(List<SpV> p) { var s = Vector3.zero; for (int i = 1; i + 1 < p.Count; i++) s += Vector3.Cross(p[i].p - p[0].p, p[i + 1].p - p[0].p); return 0.5f * s.magnitude; }

        static void SpClearBucket(Bucket bk, string name)
        {
            if (bk == null || bk.v.Count == 0) return;
            long c0 = SpClearCut + SpClearDropped;
            SpClearList(bk, bk.t); if (bk.tn != null) SpClearList(bk, bk.tn);
            long d = SpClearCut + SpClearDropped - c0;
            if (d > 0) { SpClearBy.TryGetValue(name, out long n); SpClearBy[name] = n + d; }
        }

        static readonly HashSet<int> spCand = new HashSet<int>();
        static void SpClearList(Bucket bk, List<int> tl)
        {
            var o = tileOrigin; int nT = tl.Count; List<int> nw = null;
            for (int k = 0; k + 2 < nT; k += 3)
            {
                int i0 = tl[k], i1 = tl[k + 1], i2 = tl[k + 2];
                Vector3 a = bk.v[i0] + o, b = bk.v[i1] + o, c = bk.v[i2] + o;
                float x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x)), z0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), z1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                spCand.Clear();
                for (int cx = Mathf.FloorToInt(x0 / LCell); cx <= Mathf.FloorToInt(x1 / LCell); cx++)
                    for (int cz = Mathf.FloorToInt(z0 / LCell); cz <= Mathf.FloorToInt(z1 / LCell); cz++)
                        if (spGrid.TryGetValue(LKey(cx, cz), out var l))
                            foreach (int ti in l) { var T = spTris[ti]; if (T.x1 >= x0 && T.x0 <= x1 && T.z1 >= z0 && T.z0 <= z1) spCand.Add(ti); }
                bool cut = false; List<List<SpV>> pieces = null;
                if (spCand.Count > 0)
                {
                    pieces = new List<List<SpV>> { new List<SpV> { new SpV { p = a, uv = bk.uv[i0] }, new SpV { p = b, uv = bk.uv[i1] }, new SpV { p = c, uv = bk.uv[i2] } } };
                    foreach (int ti in spCand)
                    {
                        var T = spTris[ti]; var next = new List<List<SpV>>(pieces.Count + 2);
                        foreach (var pc in pieces)
                        {
                            var ins = SpHalf(SpHalf(SpHalf(pc, T.a, T.b, T.ea ? SpClearInM : 0f, true), T.b, T.c, T.eb ? SpClearInM : 0f, true), T.c, T.a, T.ec ? SpClearInM : 0f, true);
                            if (ins.Count < 3 || SpArea3(ins) < 1e-4f) { next.Add(pc); continue; }
                            float hi = float.MinValue, lo = float.MaxValue;
                            foreach (var v in ins) { float h = v.p.y - (T.y0 + T.gx * v.p.x + T.gz * v.p.z); hi = Mathf.Max(hi, h); lo = Mathf.Min(lo, h); }
                            if (hi < -SpClearBelowM || lo > SpClearOverM) { next.Add(pc); continue; }
                            cut = true; var rest = pc;
                            for (int q = 0; q < 3 && rest.Count >= 3; q++)
                            {
                                var ea = q == 0 ? T.a : q == 1 ? T.b : T.c; var eb = q == 0 ? T.b : q == 1 ? T.c : T.a; float ins2 = (q == 0 ? T.ea : q == 1 ? T.eb : T.ec) ? SpClearInM : 0f;
                                var outp = SpHalf(rest, ea, eb, ins2, false);
                                if (outp.Count >= 3 && SpArea3(outp) > 1e-4f) next.Add(outp);
                                rest = SpHalf(rest, ea, eb, ins2, true);
                            }
                        }
                        pieces = next; if (pieces.Count == 0) break;
                    }
                }
                if (!cut) { if (nw != null) { nw.Add(i0); nw.Add(i1); nw.Add(i2); } continue; }
                if (nw == null) { nw = new List<int>(nT + 64); for (int q = 0; q < k; q++) nw.Add(tl[q]); }
                if (pieces.Count == 0) { SpClearDropped++; continue; }
                SpClearCut++;
                foreach (var pc in pieces)
                {
                    int v0 = bk.v.Count;
                    foreach (var v in pc) { bk.v.Add(v.p - o); bk.uv.Add(v.uv); if (bk.col != null) bk.col.Add(bk.col[i0]); if (bk.fac != null) bk.fac.Add(bk.fac[i0]); }
                    for (int q = 1; q + 1 < pc.Count; q++) { nw.Add(v0); nw.Add(v0 + q); nw.Add(v0 + q + 1); }
                }
            }
            if (nw != null) { tl.Clear(); tl.AddRange(nw); }
        }
    }
}
