using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROADSALL-1 (12-21): WHERE FIVE ROAD ROUNDS MEET. Surveyed lanes and width (LANES), junctions from the surveyed pavement
    /// (PATCH), the line fixes (LINEFIX), surveyed driveways and lots (DRIVES) and the controls from the map (DOT-3) were each
    /// built and tested alone. This file holds what only exists where two of them are on together; with either one off
    /// nothing here acts. The table of every meeting point and how it was decided: HANDOFF.md, "ROADSALL".
    ///
    /// 1. A PATCH'S ROWS STAND ON THE ROAD AS IT IS. The plan stores each row's two corners where the road's edges were when it
    ///    was written; a road widened, shifted or raised since then met the patch in a step or a jog. At load each row is read
    ///    from the road itself (LineModel.Extents, the drawn profile); a row that moved takes its corners, heights and grade
    ///    from there, the free edge between two rows moves with them as the solver moves the survey onto the ribbons
    ///    (SpShiftRun) and the patch is filled again. A row that can not be moved (the outline would cross itself) leaves its
    ///    node on the old builder, counted.
    /// 2. ONE ANSWER TO "DOES THIS ROAD PAINT ITS EDGE LINE HERE" (RaRibbonPaints): the ribbon drops a curbed side's edge line
    ///    (CurbNoEdgeLines: the curb rule, LINEFIX's country sections, the plan's parking lanes); the patch and its audit asked only
    ///    the line model, so a patch drew an edge line its road does not have and the audit failed patches for lines nobody paints.
    /// 3. A PATCH'S ROW HAS ONE SET OF POINTS (RaRimGhosts, RaRimFirst): PATCH-7's rim decides them, LINEFIX-4's guess at the next
    ///    tile's points keeps off the row.
    /// </summary>
    public static partial class CityMeshes
    {
        // ---- 1. the rows on the road as it is
        public static int RaRows, RaRowsMoved, RaPatchesRefilled, RaPatchesDropped; public static float RaRowMax, RaRowYMax; public static double RaRefitMs;
        const float RaMoveTol = 0.02f, RaHeightTol = 0.003f, RaGradeTol = 0.003f;
        static void RaReset() { RaRows = RaRowsMoved = RaPatchesRefilled = RaPatchesDropped = 0; RaRowMax = RaRowYMax = 0f; RaRefitMs = 0; }

        static bool RaRefit(CityMap map, JunctionSurfaces.Built b, long[] open, out string why)
        {
            why = null; var r = b.res; int na = r.arms.Count;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var nR = new Vector2[na]; var nL = new Vector2[na]; var ny = new float[na]; var ng = new float[na]; var tO = new Vector2[na];
            float mv = 0f, my = 0f, mg = 0f;
            for (int i = 0; i < na; i++)
            {
                var a = r.arms[i]; var e = map.edges[a.id]; float row = b.rowOf[a.id], s = Mathf.Clamp(a.fromA ? row : e.length - row, 0f, e.length);
                var t = e.TangentAt(s); if (!a.fromA) t = -t; var left = new Vector2(-t.y, t.x); tO[i] = t.normalized;
                LineModel.Extents(e, s, out float eM, out float eP);
                var p = e.PointAt(s) - b.origin;
                nL[i] = p + left * (a.fromA ? eP : eM); nR[i] = p - left * (a.fromA ? eM : eP);
                float s2 = Mathf.Clamp(a.fromA ? s + 2f : s - 2f, 0f, e.length), run = Mathf.Abs(s2 - s);
                ny[i] = e.YAt(s); ng[i] = run > 0.5f ? (e.YAt(s2) - ny[i]) / run : r.grade[i];
                float d = Mathf.Max((nL[i] - r.rowL[i]).magnitude, (nR[i] - r.rowR[i]).magnitude), dy = Mathf.Abs(ny[i] - r.yR[i]);
                RaRows++; if (d > RaMoveTol || dy > RaHeightTol) RaRowsMoved++;
                mv = Mathf.Max(mv, d); my = Mathf.Max(my, dy); mg = Mathf.Max(mg, Mathf.Abs(ng[i] - r.grade[i]));
            }
            RaRowMax = Mathf.Max(RaRowMax, mv); RaRowYMax = Mathf.Max(RaRowYMax, my);
            if (mv <= RaMoveTol && my <= RaHeightTol && mg <= RaGradeTol) { RaRefitMs += sw.Elapsed.TotalMilliseconds; return true; }
            // the outline runs R, L of an arm, then the free edge round to the next arm's R: each free run is moved from its two old
            // corners to its two new ones as the solver moves the survey onto the ribbons (PATCH-7's SpShiftRun)
            var o = new List<Vector2>(r.outline.Count + 64); int mo = r.outline.Count;
            int At(Vector2 q) { int bi = -1; float bd = 0.02f; for (int k = 0; k < mo; k++) { float d = (r.outline[k] - q).magnitude; if (d < bd) { bd = d; bi = k; } } return bi; }
            var iL = new int[na]; var iR = new int[na]; var corner = new HashSet<int>();
            for (int i = 0; i < na; i++) { iL[i] = At(r.rowL[i]); iR[i] = At(r.rowR[i]); corner.Add(iL[i]); corner.Add(iR[i]); }
            string bad = corner.Contains(-1) ? "a row's corner is not on the patch's outline" : null;
            for (int i = 0; i < na && bad == null; i++)
            {
                int j = (i + 1) % na, cnt = (iR[j] - iL[i] + mo) % mo;
                o.Add(nR[i]); o.Add(nL[i]);
                var S = new List<Vector2>(cnt + 1);
                for (int q = 0; q <= cnt; q++) { int k = (iL[i] + q) % mo; if (q > 0 && q < cnt && corner.Contains(k)) bad = "the arms are not in the outline's order"; S.Add(r.outline[k]); }
                if (bad != null || cnt <= 1) continue;   // (one step: straight across to the next arm's row)
                bool shared = open != null && System.Array.IndexOf(open, ((long)r.arms[i].id << 32) | (uint)r.arms[j].id) >= 0;
                if (SpShiftOn && !shared) { if (!SpShiftRun(S, nL[i], nR[j], tO[i], tO[j], o)) bad = "the patch's edge lies over 5 m off the road's at its row"; continue; }
                float L = 0f; for (int q = 1; q <= cnt; q++) L += (S[q] - S[q - 1]).magnitude;
                Vector2 di = nL[i] - r.rowL[i], dj = nR[j] - r.rowR[j]; float arc = 0f;
                for (int q = 1; q < cnt; q++) { arc += (S[q] - S[q - 1]).magnitude; o.Add(S[q] + Vector2.Lerp(di, dj, L > 1e-4f ? arc / L : 0f)); }
            }
            if (bad != null) { why = "(ROADSALL) " + bad; RaPatchesDropped++; RaRefitMs += sw.Elapsed.TotalMilliseconds; return false; }
            var keep = (r.rowR, r.rowL, r.yR, r.yL, r.grade, r.quad, r.qc, r.warp, r.rise, r.cut);
            r.rowR = nR; r.rowL = nL; r.yR = (float[])ny.Clone(); r.yL = (float[])ny.Clone(); r.grade = ng;
            string fit = JunctionOutline.FitRows(r); bool ok = fit == null;
            if (ok)
            {
                var holes = new List<List<Vector2>>(r.holes); int nh = holes.Count;
                JunctionOutline.Lean = true; JunctionOutline.LeanFloorM = 2.5f;
                try { ok = JunctionOutline.Refill(r, o, holes) && r.holes.Count == nh; } finally { JunctionOutline.Lean = false; JunctionOutline.LeanFloorM = 1f; }
                if (!ok) fit = "the outline crosses itself or does not fill with its rows on the road's edges";
            }
            if (!ok)
            {
                (r.rowR, r.rowL, r.yR, r.yL, r.grade, r.quad, r.qc, r.warp, r.rise, r.cut) = keep;
                why = "(ROADSALL) " + fit; RaPatchesDropped++; RaRefitMs += sw.Elapsed.TotalMilliseconds; return false;
            }
            b.min = b.max = r.outline[0]; foreach (var q in r.outline) { b.min = Vector2.Min(b.min, q); b.max = Vector2.Max(b.max, q); }
            b.floor = null; RaPatchesRefilled++; RaRefitMs += sw.Elapsed.TotalMilliseconds;
            return true;
        }
        public static string RaRefitReport() => $"[RoadsAll] patch rows on the road as it is: {RaRows} rows read, {RaRowsMoved} off the plan's (corner by up to {RaRowMax:0.00} m, height by up to {RaRowYMax * 1000f:0} mm); {RaPatchesRefilled} patches filled again, {RaPatchesDropped} left on the old builder, in {RaRefitMs:0} ms";

        // ---- 2. the ribbon's own answer about its lines
        /// <summary>Does the ribbon of e paint line k of its layout (a curbed side's edge line is not painted)?</summary>
        static bool RaRibbonPaints(CityMap.Edge e, int k)
        {
            var lay = LineModel.LayoutOf(e); if (lay == null || lay.kind == null || k < 0 || k >= lay.kind.Length) return true;
            byte kd = lay.kind[k]; if (kd != LineModel.KEdgeP && kd != LineModel.KEdgeM) return true;
            return (CurbNoEdgeLines(e) & (kd == LineModel.KEdgeP ? 1 : 2)) == 0;
        }

        // ---- 3. LINEFIX-4's weld at a survey patch's row
        /// <summary>PSX_CITY_RA_RIM=0: the tile weld without this (tools). Nothing runs where no survey patch stands (spRims empty).</summary>
        public static bool RaRimOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RA_RIM") != "0";
        /// <summary>Guessed points of a neighbouring tile left out because they stood on a patch's row, since the editor started (tools).</summary>
        public static long RaGhostsOff;
        /// <summary>PATCH-7 works a row's points out from the road alone, so both tiles have the same ones. LINEFIX-4 also sets out what
        /// it takes the next tile to have there (the road's span before the row moved it, the old junction slab's line ends), and the
        /// weld cut the row at those in one tile only. The row's own points are the answer: no guessed point stands on a row.</summary>
        static void RaRimGhosts()
        {
            if (!RaRimOn || spRims.Count == 0 || lfGhost.Count == 0) return;
            int k = 0;
            for (int i = 0; i < lfGhost.Count; i++) { if (RaOnRim(lfGhost[i])) { RaGhostsOff++; continue; } lfGhost[k++] = lfGhost[i]; }
            lfGhost.RemoveRange(k, lfGhost.Count - k);
        }
        static bool RaOnRim(Vector3 p)
        {
            if (!spRimGrid.TryGetValue(SwKey(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z)), out var l)) return false;
            foreach (int ri in l)
            {
                var rc = spRims[ri]; var q = new Vector2(p.x, p.z) - rc.a; float t = Vector2.Dot(q, rc.d), off = Mathf.Abs(q.x * rc.d.y - q.y * rc.d.x);
                if (off <= rc.m + OpOnEdgeM && t > -rc.m && t < rc.len + rc.m && Mathf.Abs(p.y - rc.y) <= 0.05f) return true;
            }
            return false;
        }
        /// <summary>The rows' points stand first in the weld's table: a corner within its reach goes onto the row's point, never the
        /// row's point onto the corner (first come, first kept: which one won was each tile's own order).</summary>
        static void RaRimFirst()
        {
            if (!RaRimOn) return;
            foreach (var rc in spRims) foreach (var p in rc.p) OpCanon(p);
        }
    }
}
