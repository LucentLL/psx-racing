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
    /// 3. A PATCH'S ROW ON A TILE BORDER IS CLOSED (RaStitchRows): each tile closes its own side on the points both tiles know.
    /// </summary>
    public static partial class CityMeshes
    {
        // ---- 1. the rows on the road as it is
        public static int RaRows, RaRowsMoved, RaPatchesRefilled, RaPatchesDropped; public static float RaRowMax, RaRowYMax; public static double RaRefitMs;
        const float RaMoveTol = 0.02f, RaHeightTol = 0.003f, RaGradeTol = 0.003f;
        static readonly System.Text.StringBuilder raDropped = new System.Text.StringBuilder();
        static void RaDropNote(CityMap map, JunctionSurfaces.Built b, string why, float mv, string far) { var q = map.nodes[b.ownerNode]; if (raDropped.Length < 6000) raDropped.Append($" n{b.ownerNode} ({q.x:0},{q.y:0}) corner {mv:0.0} m (arms{far}): {why.Replace("(ROADSALL) ", "")};"); }
        static void RaReset() { RcReset(); raDropped.Clear(); RaRows = RaRowsMoved = RaPatchesRefilled = RaPatchesDropped = 0; RaRowMax = RaRowYMax = 0f; RaRefitMs = 0; }

        static bool RaRefit(CityMap map, JunctionSurfaces.Built b, long[] open, out string why)
        {
            why = null; var r = b.res; int na = r.arms.Count;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var nR = new Vector2[na]; var nL = new Vector2[na]; var ny = new float[na]; var ng = new float[na]; var tO = new Vector2[na];
            float mv = 0f, my = 0f, mg = 0f; string far = "";
            for (int i = 0; i < na; i++)
            {
                var a = r.arms[i]; var e = map.edges[a.id]; float row = b.rowOf[a.id], s = Mathf.Clamp(a.fromA ? row : e.length - row, 0f, e.length);
                var t = e.TangentAt(s); if (!a.fromA) t = -t; var left = new Vector2(-t.y, t.x); tO[i] = t.normalized;
                LineModel.Extents(e, s, out float eM, out float eP);
                var p = e.PointAt(s) - b.origin;
                nL[i] = p + left * (a.fromA ? eP : eM); nR[i] = p - left * (a.fromA ? eM : eP);
                float s2 = Mathf.Clamp(a.fromA ? s + 2f : s - 2f, 0f, e.length), run = Mathf.Abs(s2 - s);
                ny[i] = e.YAt(s); ng[i] = run > 0.5f ? (e.YAt(s2) - ny[i]) / run : r.grade[i];
                float d = Mathf.Max((nL[i] - r.rowL[i]).magnitude, (nR[i] - r.rowR[i]).magnitude), dy = Mathf.Abs(ny[i] - r.yR[i]); if (d > 1f) far += $" e{a.id} {d:0.0}";
                RaRows++; if (d > RaMoveTol || dy > RaHeightTol) RaRowsMoved++;
                mv = Mathf.Max(mv, d); my = Mathf.Max(my, dy); mg = Mathf.Max(mg, Mathf.Abs(ng[i] - r.grade[i]));
            }
            RaRowMax = Mathf.Max(RaRowMax, mv); RaRowYMax = Mathf.Max(RaRowYMax, my);
            bool rc = RowCurbOn && !rcOff && RcNeeds(map, b, open);   // (GROUND 12-31) CityMeshes.RowCurb.cs
            if (!rc && mv <= RaMoveTol && my <= RaHeightTol && mg <= RaGradeTol) { RaRefitMs += sw.Elapsed.TotalMilliseconds; return true; }
            // the outline runs R, L of an arm, then the free edge round to the next arm's R: each free run is moved from its two old
            // corners to its two new ones as the solver moves the survey onto the ribbons (PATCH-7's SpShiftRun)
            var o = new List<Vector2>(r.outline.Count + 64); int mo = r.outline.Count;
            int At(Vector2 q) { int bi = -1; float bd = 0.02f; for (int k = 0; k < mo; k++) { float d = (r.outline[k] - q).magnitude; if (d < bd) { bd = d; bi = k; } } return bi; }
            var iL = new int[na]; var iR = new int[na]; var corner = new HashSet<int>();
            for (int i = 0; i < na; i++) { iL[i] = At(r.rowL[i]); iR[i] = At(r.rowR[i]); corner.Add(iL[i]); corner.Add(iR[i]); }
            int rcSides = RcSides;
            string bad = corner.Contains(-1) ? "a row's corner is not on the patch's outline" : null;
            for (int i = 0; i < na && bad == null; i++)
            {
                int j = (i + 1) % na, cnt = (iR[j] - iL[i] + mo) % mo;
                o.Add(nR[i]); o.Add(nL[i]);
                var S = new List<Vector2>(cnt + 1);
                for (int q = 0; q <= cnt; q++) { int k = (iL[i] + q) % mo; if (q > 0 && q < cnt && corner.Contains(k)) bad = "the arms are not in the outline's order"; S.Add(r.outline[k]); }
                if (bad != null || cnt <= 1) continue;   // (one step: straight across to the next arm's row)
                bool shared = open != null && System.Array.IndexOf(open, ((long)r.arms[i].id << 32) | (uint)r.arms[j].id) >= 0;
                if (SpShiftOn && !shared)
                {
                    // (LANES 144) the stored surface was laid to the road the game had: where the photograph gives a road two or three lanes more, or a half starts beside its road and no longer 5 m out, the row moves by more than 5 m, back to where the survey has the curb
                    spShiftMaxM = LineModel.ReadLanesOn || LineModel.SplitStraightOn ? 9f : 5f;
                    try { int o0 = o.Count; if (!SpShiftRun(S, nL[i], nR[j], tO[i], tO[j], o)) bad = "the patch's edge lies too far off the road's at its row"; else if (RowCurbOn && !rcOff) RcRun(map, b, i, j, nL[i], nR[j], o, o0, true); } finally { spShiftMaxM = 5f; }
                    continue;
                }
                float L = 0f; for (int q = 1; q <= cnt; q++) L += (S[q] - S[q - 1]).magnitude;
                Vector2 di = nL[i] - r.rowL[i], dj = nR[j] - r.rowR[j]; float arc = 0f;
                for (int q = 1; q < cnt; q++) { arc += (S[q] - S[q - 1]).magnitude; o.Add(S[q] + Vector2.Lerp(di, dj, L > 1e-4f ? arc / L : 0f)); }
            }
            if (bad != null) { why = "(ROADSALL) " + bad; RaPatchesDropped++; RaDropNote(map, b, why, mv, far); RaRefitMs += sw.Elapsed.TotalMilliseconds; return false; }
            var keep = (r.rowR, r.rowL, r.yR, r.yL, r.grade, r.quad, r.qc, r.warp, r.rise, r.cut);
            r.rowR = nR; r.rowL = nL; r.yR = (float[])ny.Clone(); r.yL = (float[])ny.Clone(); r.grade = ng;
            string fit = JunctionOutline.FitRows(r); bool ok = fit == null;
            if (ok)
            {
                var holes = new List<List<Vector2>>(r.holes); int nh = holes.Count; var hk8 = r.holeKind;
                JunctionOutline.Lean = true; JunctionOutline.LeanFloorM = 2.5f;
                try { ok = JunctionOutline.Refill(r, o, holes) && r.holes.Count == nh; if (ok) for (int h = 0; h < nh && h < hk8.Count; h++) r.holeKind[h] = hk8[h]; } finally { JunctionOutline.Lean = false; JunctionOutline.LeanFloorM = 1f; }
                if (!ok) fit = "the outline crosses itself or does not fill with its rows on the road's edges";
            }
            if (!ok)
            {
                (r.rowR, r.rowL, r.yR, r.yL, r.grade, r.quad, r.qc, r.warp, r.rise, r.cut) = keep;
                if (RcSides > rcSides) { RcSides = rcSides; RcLeft++; rcOff = true; try { return RaRefit(map, b, open, out why); } finally { rcOff = false; } }   // the crossing with its curb put back does not fill: as it was
                why = "(ROADSALL) " + fit; RaPatchesDropped++; RaDropNote(map, b, why, mv, far); RaRefitMs += sw.Elapsed.TotalMilliseconds; return false;
            }
            b.min = b.max = r.outline[0]; foreach (var q in r.outline) { b.min = Vector2.Min(b.min, q); b.max = Vector2.Max(b.max, q); }
            if (RcSides > rcSides) RcCrossings++;
            b.floor = null; RaPatchesRefilled++; RaRefitMs += sw.Elapsed.TotalMilliseconds;
            return true;
        }
        public static string RaRefitReport() => $"[RoadsAll] patch rows on the road as it is: {RaRows} rows read, {RaRowsMoved} off the plan's (corner by up to {RaRowMax:0.00} m, height by up to {RaRowYMax * 1000f:0} mm); {RaPatchesRefilled} patches filled again, {RaPatchesDropped} left on the old builder, in {RaRefitMs:0} ms{(raDropped.Length > 0 ? ":" + raDropped : "")}";

        // ---- 2. the ribbon's own answer about its lines
        /// <summary>Does the ribbon of e paint line k of its layout (a curbed side's edge line is not painted)?</summary>
        static bool RaRibbonPaints(CityMap.Edge e, int k)
        {
            var lay = LineModel.LayoutOf(e); if (lay == null || lay.kind == null || k < 0 || k >= lay.kind.Length) return true;
            byte kd = lay.kind[k]; if (kd != LineModel.KEdgeP && kd != LineModel.KEdgeM) return true;
            return (CurbNoEdgeLines(e) & (kd == LineModel.KEdgeP ? 1 : 2)) == 0;
        }

        // ---- 3. a patch's row where the road beyond it is the next tile's
        /// <summary>PSX_CITY_RA_STITCH=0: the rows as the weld left them (a comparison). Nothing runs without LINEFIX4 and a survey patch.</summary>
        static readonly bool RaStitchOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RA_STITCH") != "0";
        /// <summary>Since the editor started: rows' stretches closed, triangles laid for it, stretches left open (a rim point missing) (tools).</summary>
        public static int RaStitched, RaStitchTris, RaStitchShort;
        public static string RaStitchReport() => $"[RoadsAll] patch rows on tile borders: {RaStitched} stretches closed with {RaStitchTris} triangles, {RaStitchShort} left (a rim point missing); unseen triangles met by the weld {RaNeedles}";
        struct RaPiece { public float t0, t1; public int id0, id1, bi, v0, v1; }
        static readonly Dictionary<long, List<RaPiece>> raRows = new Dictionary<long, List<RaPiece>>();
        static readonly Dictionary<int, Vector3> raMove = new Dictionary<int, Vector3>();
        /// <summary>The patch lies in its node's tile, the road that ends on it in the tile of its last span, and the weld sees one tile. SpRim
        /// gives both the same points of the row; but the patch's own cuts and LINEFIX-4's guesses at the next tile leave more points between
        /// them, in one tile only: a T-vertex, an open hairline. Here each tile closes its own side on the rim's points: those stand exactly on
        /// the rim, a point between two of them steps 1 mm in from the row, and a needle (rim point, the points between, rim point) fills
        /// that millimetre. Its long side is the edge the other tile has. A row whose two sides are this tile's is closed already (no open edge).
        /// Last of all, after both welds.</summary>
        static void RaStitchRows()
        {
            if (!RaStitchOn || !LineFix4On || OnePaveOn || !LineFixWeldOn || !SpWeldOn || rsHere.Count == 0 || spRims.Count == 0 || opSheets.Count == 0) return;
            OnePaveWeldPass(false, true);
            foreach (var l in raRows.Values) l.Clear(); raMove.Clear();
            foreach (var kv in opEdge)
            {
                if (kv.Value < 0) continue;
                int bi = (int)(kv.Value >> 40), ti = (int)((kv.Value >> 2) & 0x3fffffffffL), e = (int)(kv.Value & 3); var bk = opSheets[bi];
                int v0 = bk.t[ti + e], v1 = bk.t[ti + (e + 1) % 3]; Vector3 A = bk.v[v0], B = bk.v[v1], C = bk.v[bk.t[ti + (e + 2) % 3]];
                if (!spRimGrid.TryGetValue(SwKey(Mathf.FloorToInt(A.x), Mathf.FloorToInt(A.z)), out var near)) continue;
                foreach (int ri in near)
                {
                    var rc = spRims[ri]; if (!RaOnRow(rc, A, out float tA) || !RaOnRow(rc, B, out float tB)) continue;
                    float side = (C.x - rc.a.x) * rc.d.y - (C.z - rc.a.y) * rc.d.x; if (Mathf.Abs(side) <= rc.m + OpOnEdgeM) continue;
                    int idA = opId[RaOff(bi) + v0], idB = opId[RaOff(bi) + v1]; long key = ri * 2L + (side > 0f ? 1 : 0);
                    if (!raRows.TryGetValue(key, out var ps)) raRows[key] = ps = new List<RaPiece>(16);
                    ps.Add(tA <= tB ? new RaPiece { t0 = tA, t1 = tB, id0 = idA, id1 = idB, bi = bi, v0 = v0, v1 = v1 } : new RaPiece { t0 = tB, t1 = tA, id0 = idB, id1 = idA, bi = bi, v0 = v1, v1 = v0 });
                    break;
                }
            }
            var chains = new List<(int row, int r0, int r1, int from, int to, List<RaPiece> ps)>();
            foreach (var kv in raRows)
            {
                var ps = kv.Value; if (ps.Count == 0) continue; int ri = (int)(kv.Key >> 1); var rc = spRims[ri]; bool pos = (kv.Key & 1) != 0;
                ps.Sort((p, q) => p.t0 != q.t0 ? p.t0.CompareTo(q.t0) : p.t1.CompareTo(q.t1));
                var inward = (pos ? 1f : -1f) * new Vector2(rc.d.y, -rc.d.x);
                for (int i = 0; i < ps.Count;)
                {
                    int r0 = RaRimAt(rc, ps[i].t0); int j = i; if (r0 < 0) { i++; continue; }
                    while (RaRimAt(rc, ps[j].t1) < 0 && j + 1 < ps.Count && ps[j + 1].id0 == ps[j].id1) j++;
                    int r1 = RaRimAt(rc, ps[j].t1);
                    if (r1 > r0)
                    {
                        raMove[ps[i].id0] = rc.p[r0]; raMove[ps[j].id1] = rc.p[r1];
                        if (r1 > r0 + 1) RaStitchShort++;
                        else if (j > i)
                        {
                            for (int k = i; k < j; k++) { var w = rc.a + rc.d * ps[k].t1 + inward * 0.001f; raMove[ps[k].id1] = new Vector3(w.x, rc.y, w.y); }
                            chains.Add((ri, r0, r1, i, j, ps));
                        }
                    }
                    i = j + 1;
                }
            }
            if (raMove.Count == 0) return;
            for (int bi = 0, off = 0; bi < opSheets.Count; bi++)
            {
                var bk = opSheets[bi]; int nv = bk.v.Count;
                for (int vi = 0; vi < nv; vi++) if (opId[off + vi] >= 0 && raMove.TryGetValue(opId[off + vi], out var to)) bk.v[vi] = to;
                off += nv;
            }
            foreach (var c in chains)
            {
                var rc = spRims[c.row]; RaStitched++;
                for (int k = c.from; k <= c.to; k++)
                {
                    // the first rim point with each stretch between two points beyond it; the first stretch starts at that rim point itself
                    if (k == c.from) continue;
                    var p = c.ps[k]; var bk = opSheets[p.bi]; Vector3 atX = bk.v[p.v0], atY = bk.v[p.v1];
                    // (MEDIANS 12-30, with ONEPAINT) a stretch that is a line's end gave its paint to the whole needle: a hair of yellow or white a millimetre wide across the lane. It takes the asphalt of the row's longest stretch
                    if (OnePaintOn && Mathf.Abs(bk.uv[p.v0].x - bk.uv[p.v1].x) < 0.004f) { var q = p; for (int j = c.from; j <= c.to; j++) if (c.ps[j].t1 - c.ps[j].t0 > q.t1 - q.t0) q = c.ps[j]; p = q; bk = opSheets[p.bi]; }
                    int a = RaCopy(bk, p.v0, rc.p[c.r0]), x = RaCopy(bk, p.v0, atX), y = RaCopy(bk, p.v1, atY);
                    Vector3 P = bk.v[a], X = bk.v[x], Y = bk.v[y]; bool up = (X.z - P.z) * (Y.x - P.x) - (X.x - P.x) * (Y.z - P.z) > 0f;
                    bk.t.Add(a); bk.t.Add(up ? x : y); bk.t.Add(up ? y : x); RaStitchTris++;
                }
            }
        }
        static int RaOff(int bi) { int o = 0; for (int k = 0; k < bi; k++) o += opSheets[k].v.Count; return o; }
        static bool RaOnRow(SpRimRec rc, Vector3 p, out float t)
        {
            var q = new Vector2(p.x, p.z) - rc.a; t = Vector2.Dot(q, rc.d); float off = Mathf.Abs(q.x * rc.d.y - q.y * rc.d.x), m = rc.m + OpOnEdgeM;
            return off <= m && t > -m && t < rc.len + m && Mathf.Abs(p.y - rc.y) <= 0.012f;
        }
        static int RaRimAt(SpRimRec rc, float t) { int best = -1; float bd = rc.m + Lf4SameM; for (int k = 0; k < rc.t.Length; k++) { float d = Mathf.Abs(rc.t[k] - t); if (d <= bd) { bd = d; best = k; } } return best; }
        static int RaCopy(Bucket bk, int v, Vector3 at)
        {
            int ni = bk.v.Count; bk.v.Add(at); bk.uv.Add(bk.uv[v]); if (bk.col != null) bk.col.Add(bk.col[v]); if (bk.fac != null) bk.fac.Add(bk.fac[v]); return ni;
        }
    }
}
