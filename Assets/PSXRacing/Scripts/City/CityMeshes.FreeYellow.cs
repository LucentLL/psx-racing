using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE YELLOW LINE IS LAID FROM THE PHOTOGRAPH, NOT FROM THE LANES (MEDIANS 145, 12-30, rows of kind 34 of the lane plan). Moving the lanes' own yellow line to the read place was not enough: the rules end it where a
    /// turn lane opens beside a median, turn it white on a piece with a middle lane, bend it at a split and hold it 25 cm off the next white line, so the finished tile had another line than the plan at 149 of 2,016
    /// places of Eastway Drive. Here the rules' yellow is left out wherever the plan has a place for the line, and the line itself is laid there as paint of its own: one line on a divided piece, two on an undivided one.
    /// Value 98 = the photograph shows no yellow line here (an opening): nothing is painted. A crosswalk or a stop bar breaks it as before; a surveyed crossing keeps its own lines inside its row; a white line that would lie on it (a lane without width yet) is left out. No such rows: nothing here runs.
    /// </summary>
    public static partial class CityMeshes
    {
        const float FyStepM = 2f, FyWhiteM = 0.45f; public static int FyPieces; public static float FyMetres, FyCutM, FyOutM; static readonly System.Text.StringBuilder FyWhy = new System.Text.StringBuilder();
        /// <summary>A street with one profile (a row of kind 37): its yellow line, too, is laid as it is, over joints and through the patches of side streets. No rule carries it on across an opening.</summary>
        internal static bool FyWhole(CityMap.Edge e) => pwPhase.Count > 0 && pwPhase.ContainsKey(e.index) && LineModel.LaneYellowRows(e.index, 0) != null;
        const float FyStubM = 4.5f;
        /// <summary>What a crosswalk or a stop bar cuts off a line and leaves shorter than this is not laid: a yellow or white dot alone between two bars.</summary>
        static void FyNoStubs(List<Vector2[]> pcs, List<float> bp, float least)
        {
            if (pcs.Count == 0) return; float first = pcs[0][0].y, last = pcs[pcs.Count - 1][2].y; var keep = new List<Vector2[]>(pcs.Count); int i0 = 0;
            for (int i = 0; i < pcs.Count; i++)
            {
                if (i + 1 < pcs.Count && pcs[i + 1][0].y - pcs[i][2].y < 0.05f) continue; float a = pcs[i0][0].y, b = pcs[i][2].y;
                if (b - a >= least || a <= first + 0.01f && b >= last - 0.01f) keep.AddRange(pcs.GetRange(i0, i - i0 + 1)); i0 = i + 1;
            }
            if (keep.Count == pcs.Count) return; pcs.Clear(); pcs.AddRange(keep); bp.Clear(); foreach (var p in pcs) { bp.Add(p[0].y); bp.Add(p[2].y); }
        }
        static void FreeYellow(CityMap map, Trims t)
        {
            FyPieces = 0; FyMetres = FyCutM = FyOutM = 0f; FyWhy.Length = 0; var edges = LineModel.LaneYellowEdges(); if (edges.Count == 0 || YcPlanless(map)) return; var at = new List<LineModel.LineAt>(16);
            var bars = new Dictionary<int, float>(); if (pwPhase.Count > 0) foreach (var j in CitySignals.All(map, t)) { if (j.approaches == null) continue; foreach (var a in j.approaches) if ((j.signal || a.ctl == 2) && pwPhase.ContainsKey(a.edge) && !OpSecond(map, a.edge, a.node)) bars[a.edge * 2 + (map.edges[a.edge].b == a.node ? 1 : 0)] = a.sStop; }   // piece * 2 + (1 toward b): its stop bar
            foreach (int ei in edges)
            {
                var e = map.edges[ei]; if (e.a == e.b || e.length < 1f) continue; var lay = LineModel.LayoutOf(e); if (lay == null) continue; var ks = new List<int>(4); for (int k = 0; k < lay.kind.Length; k++) if (YcIsYellow(e, k)) ks.Add(k); if (ks.Count == 0) continue;
                // the lines of this piece: (rows, metres beside them)
                var ln = new List<(List<Vector2> r, float off)>(2); var r0 = LineModel.LaneYellowRows(ei, 0); var r1 = LineModel.LaneYellowRows(ei, 1); var r2 = LineModel.LaneYellowRows(ei, 2);
                if (e.oneway) { if (r0 != null) ln.Add((r0, 0f)); } else if (r1 != null && r2 != null) { ln.Add((r1, 0f)); ln.Add((r2, 0f)); } else if (r0 != null) { ln.Add((r0, 0.1f)); ln.Add((r0, -0.1f)); }
                if (ln.Count == 0) continue;
                float s0 = Mathf.Max(0f, CpPatched(map, e.a) ? e.length - YcRoom(map, e, e.a) : t.TrimAt(e, e.a)), s1 = Mathf.Min(e.length, CpPatched(map, e.b) ? YcRoom(map, e, e.b) : e.length - t.TrimAt(e, e.b)); bool whole = FyWhole(e); if (whole) { s0 = 0f; s1 = e.length; if (bars.TryGetValue(ei * 2 + 1, out float bar) && s1 - bar < PwBarReachM) s1 = Mathf.Min(s1, bar); if (!e.oneway && bars.TryGetValue(ei * 2, out bar) && bar < PwBarReachM) s0 = Mathf.Max(0f, bar); } if (s1 - s0 < 0.3f) continue;
                bool Known(List<Vector2> r, float s) { if (s <= r[0].x) return r[0].y < 90f; for (int i = 1; i < r.Count; i++) if (s <= r[i].x) return r[i - 1].y < 90f && r[i].y < 90f; return r[r.Count - 1].y < 90f; }
                bool None(List<Vector2> r, float s) { bool N(float v) => v > 97f && v < 98.5f; if (s <= r[0].x) return N(r[0].y); for (int i = 1; i < r.Count; i++) if (s <= r[i].x) return N(r[i - 1].y) && N(r[i].y); return N(r[r.Count - 1].y); }
                float At(List<Vector2> r, float s) { if (s <= r[0].x) return r[0].y; for (int i = 1; i < r.Count; i++) if (s <= r[i].x) return Mathf.Lerp(r[i - 1].y, r[i].y, Mathf.InverseLerp(r[i - 1].x, r[i].x, s)); return r[r.Count - 1].y; }
                // the stretches where every line of the piece is known
                var st = new List<Vector2>(4); float from = -1f; int n = Mathf.Max(1, Mathf.CeilToInt((s1 - s0) / 0.5f));
                for (int i = 0; i <= n; i++) { float s = Mathf.Lerp(s0, s1, (float)i / n); bool on = true; foreach (var l in ln) on &= Known(l.r, s); if (on && from < 0f) from = s; if (from >= 0f && (!on || i == n)) { float to = on ? s : Mathf.Lerp(s0, s1, (float)(i - 1) / n); if (to - from > 0.3f) st.Add(new Vector2(from, to)); from = -1f; } }
                var no = new List<Vector2>(2); from = -1f; for (int i = 0; i <= n; i++) { float s = Mathf.Lerp(s0, s1, (float)i / n); bool on = false; foreach (var l in ln) on |= None(l.r, s); if (on && from < 0f) from = s; if (from >= 0f && (!on || i == n)) { if (s - from > 0.3f) no.Add(new Vector2(from, s)); from = -1f; } }   // no line on the photograph
                if (whole && OnePaintOn) for (int i = 0; i < no.Count; i++)   // the half metre between the last sample with the line and the first without kept the rule's yellow: a dash alone at the mouth of every opening
                {
                    float lo = no[i].x - 0.6f, hi = no[i].y + 0.6f; foreach (var r in st) { if (r.y <= no[i].x + 0.01f) lo = Mathf.Max(lo, r.y); if (r.x >= no[i].y - 0.01f) hi = Mathf.Min(hi, r.x); }
                    no[i] = new Vector2(lo, hi);
                }
                if (st.Count == 0 && no.Count == 0) continue; if (!Marks.TryGetValue(ei, out var ms)) Marks[ei] = ms = new List<PaintMark>(4);
                // where a crosswalk or a stop bar breaks the line today
                var gap = new List<Vector2>(4); foreach (var m in ms) if (m.style == MkOff && (m.k < 0 || ks.Contains(m.k)) && (m.what == null || !m.what.StartsWith("split:")) && (!whole || m.what == "crosswalk" || m.what == "stop bar" || m.what == "rail crossing")) { gap.Add(new Vector2(m.s0, m.s1)); if (m.s1 - m.s0 > 0.5f && FyWhy.Length < 60000) FyWhy.Append($" {ei}:{m.s0:0.0}-{m.s1:0.0} {m.what ?? "?"};"); }
                bool In(List<Vector2> r, float s) { foreach (var q in r) if (s > q.x && s < q.y) return true; return false; }
                // the curves laid at a split go where the line is known
                for (int i = ms.Count - 1; i >= 0; i--)
                {
                    var m = ms[i]; if (m.style != MkGlyph || !m.yellow || m.zone != SpSplitZone || m.pieces == null) continue; m.pieces.RemoveAll(p => { float lo = float.MaxValue, hi = float.MinValue; foreach (var v in p) { lo = Mathf.Min(lo, v.y); hi = Mathf.Max(hi, v.y); } return In(st, 0.5f * (lo + hi)) || In(no, 0.5f * (lo + hi)); }); if (m.pieces.Count == 0) ms.RemoveAt(i);
                }
                var add = new List<PaintMark>(8); foreach (var q in no) foreach (int k in ks) add.Add(new PaintMark { style = MkOff, edge = ei, s0 = q.x, s1 = q.y, k = k, what = "split: no yellow line on the photograph" });
                foreach (var q in st)
                {
                    foreach (int k in ks) add.Add(new PaintMark { style = MkOff, edge = ei, s0 = q.x, s1 = q.y, k = k, what = "split: laid from the photograph" });
                    // a white line that would lie on it
                    var off = new Dictionary<int, float>(); int c = Mathf.Max(1, Mathf.CeilToInt((q.y - q.x) / 0.5f));
                    for (int i = 0; i <= c; i++)
                    {
                        float s = Mathf.Lerp(q.x, q.y, (float)i / c); at.Clear(); LineModel.LinesAt(e, s, at);
                        for (int k = 0; k < lay.kind.Length; k++)
                        {
                            if (ks.Contains(k)) continue; bool near = false; foreach (var l in at) if (l.k == k) foreach (var y in ln) near |= Mathf.Abs(l.lat - At(y.r, s) - y.off) < FyWhiteM;
                            if (near && !off.ContainsKey(k)) off[k] = s; if (off.TryGetValue(k, out float a) && (!near || i == c)) { if (s - a > 0.2f) add.Add(new PaintMark { style = MkOff, edge = ei, s0 = a, s1 = s, k = k, what = "on the yellow line" }); off.Remove(k); }
                        }
                    }
                    foreach (var l in ln)
                    {
                        var pcs = new List<Vector2[]>(32); var bp = new List<float>(64); int m = Mathf.Max(1, Mathf.CeilToInt((q.y - q.x) / FyStepM));
                        for (int i = 0; i < m; i++)
                        {
                            float a = Mathf.Lerp(q.x, q.y, (float)i / m), b = Mathf.Lerp(q.x, q.y, (float)(i + 1) / m), la = At(l.r, a) + l.off, lb = At(l.r, b) + l.off, sm = 0.5f * (a + b); if (In(gap, sm)) { FyCutM += b - a; continue; }
                            LineModel.Extents(e, sm, out float eM, out float eP); if (0.5f * (la + lb) > eP + 0.2f || 0.5f * (la + lb) < -eM - 0.2f) { if (whole && LineSheetsOn) lsOff.Add((ei, new[] { new Vector2(la - lay.half, a), new Vector2(la + lay.half, a), new Vector2(lb + lay.half, b), new Vector2(lb - lay.half, b) }, true)); FyOutM += b - a; if (FyWhy.Length < 60000) FyWhy.Append($" {ei}:{a:0.0}-{b:0.0} off the pavement ({0.5f * (la + lb):0.0}, edge {eP:0.0});"); continue; }
                            float hw = lay.half * Mathf.Clamp(Mathf.Sqrt((b - a) * (b - a) + (lb - la) * (lb - la)) / (b - a), 1f, 2f); pcs.Add(new[] { new Vector2(la - hw, a), new Vector2(la + hw, a), new Vector2(lb + hw, b), new Vector2(lb - hw, b) }); bp.Add(a); bp.Add(b); FyMetres += b - a;
                        }
                        if (whole) FyNoStubs(pcs, bp, FyStubM);
                        if (pcs.Count == 0) continue; bp.Sort(); var uq = new List<float>(bp.Count); foreach (float v in bp) if (uq.Count == 0 || v - uq[uq.Count - 1] > 0.02f) uq.Add(v); if (uq.Count < 2) continue;
                        add.Add(new PaintMark { style = MkGlyph, edge = ei, s0 = uq[0], s1 = uq[uq.Count - 1], pieces = pcs, bps = uq.ToArray(), side = 0, zone = SpSplitZone, what = whole ? ProfileLine : "yellow line from the photograph", yellow = true });
                    }
                }
                ms.InsertRange(0, add); FyPieces++;
            }
            if (FyPieces > 0) Debug.Log($"[City] yellow lines laid from the photograph: {FyPieces} pieces of road, {FyMetres:0} m; broken by a crosswalk, a bar or a mouth on {FyCutM:0} m, off the pavement on {FyOutM:0} m |{FyWhy}");
        }
    }
}
