using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE WHITE LINES OF A STREET ARE LAID FROM ITS ONE PROFILE (LANES 145, 12-30, rows of kinds 36 and 37 of the lane plan). A street is one smooth line with lanes that open and close beside it
    /// (tools/city/roadpaint/profile.py). Handed over as numbers of lanes per map piece, its lines were worked out again piece by piece, each with its own rules for a piece's end: steps of a foot at joints, a lane
    /// line missing over the first yards, the edge line swinging a lane's width across a driveway. Here a piece that has a row of kind 37 paints no white line of its own, and the profile's lines are laid as they are.
    ///   kind 36, a line:  traffic byte = style (0 solid, 1 broken, 2 dots), side = a number that keeps lines apart, a0 = place along the piece, a1 = the line's place there in metres left of the piece's own line.
    ///   kind 37, a piece: a0 = metres along the street at the piece's end a. The broken lines keep one rhythm over all joints with it.
    /// A crosswalk, a stop bar and a rail crossing break the lines as before; a line that ends within 14 m of its stop bar ends at the bar. The yellow line of a divided street has rows of its own (34, CityMeshes.FreeYellow.cs).
    /// Styles 5 (white) and 6 (yellow) are the 1 ft bars of a hatched strip, each a line of its own.
    /// Styles 3 and 4 are yellow, solid and broken: the two lines in the middle of a two-way street, and the four of its middle lane. A piece with such a row paints no yellow line of its own either.
    /// No such rows: nothing here runs.
    /// </summary>
    public static partial class CityMeshes
    {
        const string ProfileLine = "profile line"; const float PwHalfW = 0.05f, PwStepM = 6f, PwTurnDeg = 1.5f, PwDashM = 3.048f, PwDashEveryM = 12.192f, PwDotM = 0.9144f, PwDotEveryM = 3.6576f, PwBarReachM = 14f, PwBarHalfW = 0.15f;
        static readonly Dictionary<int, SortedDictionary<int, List<Vector2>>> pwRows = new Dictionary<int, SortedDictionary<int, List<Vector2>>>();   // piece: style * 256 + number: (place, left of the piece's line)
        static readonly Dictionary<int, float> pwPhase = new Dictionary<int, float>(); static readonly HashSet<int> pwYellow = new HashSet<int>();   // pwYellow: pieces whose yellow lines come from the profile too
        public static int PwPieces, PwLines; public static float PwMetres;
        static void PwClear() { pwRows.Clear(); pwPhase.Clear(); pwYellow.Clear(); poPieces.Clear(); poMeasured.Clear(); }
        static void PwAdd(int edge, byte style, byte id, byte kind, float a0, float a1)
        {
            if (kind == 37) { pwPhase[edge] = a0; poPieces.Add(edge); if (style == 1) pwYellow.Add(edge); return; } if (style == 3 || style == 4) pwYellow.Add(edge);
            if (!pwRows.TryGetValue(edge, out var by)) pwRows[edge] = by = new SortedDictionary<int, List<Vector2>>(); int key = style * 256 + id; if (!by.TryGetValue(key, out var l)) by[key] = l = new List<Vector2>(8); l.Add(new Vector2(a0, a1));
        }
        /// <summary>This street's lines come from its profile, read on the photograph: the rules add none of their own guesses to it (dots through the box: CityMeshes.JunctionMarks.cs).</summary>
        internal static bool PwStreet(int edge) => pwPhase.Count > 0 && pwPhase.ContainsKey(edge);
        /// <summary>PSX_CITY_PWOWNEND=1: on a slip road of one lane a line that ends while the one on its other side runs on ends there on the photograph: it is not carried on to the bar. Off: as before. (Cameron Boulevard e11652, 12-30: its left line
        /// ended at the island and was drawn 25 ft on, into the median's nose.)</summary>
        internal static readonly bool PwOwnEndOn = System.Environment.GetEnvironmentVariable("PSX_CITY_PWOWNEND") == "1"; const float PwOwnEndM = 4f;
        static bool PwEndsFirst(CityMap.Edge e, SortedDictionary<int, List<Vector2>> by, int key, float end)
        {
            if (!e.oneway || RoadProfiles.All[e.profile].lanes != 1) return false; foreach (var o in by) if (o.Key != key && o.Key / 256 < 5) foreach (var v in o.Value) if (v.x > end + PwOwnEndM) return true; return false;
        }
        /// <summary>This piece's line k is not painted by the rules: its lines come from the street's profile (a yellow one only where the profile has the yellow line).</summary>
        internal static bool PwOff(CityMap.Edge e, int k) => pwPhase.Count > 0 && k >= 0 && pwPhase.ContainsKey(e.index) && (pwYellow.Contains(e.index) || !YcIsYellow(e, k));
        /// <summary>(MEDIANS 145) Both pieces of a through road have all their lines from the profile: the patch between them carries none of its own (it drew the same line twice over 17 m at University City Boulevard's opening).</summary>
        static bool PwBoth(CityMap.Edge a, CityMap.Edge b) => pwPhase.Count > 0 && pwPhase.ContainsKey(a.index) && pwPhase.ContainsKey(b.index) && (FyWhole(a) || pwYellow.Contains(a.index)) && (FyWhole(b) || pwYellow.Contains(b.index));

        /// <summary>A mark of a street's profile, or an arrow or word read for it on the photograph: it lies where the photograph has it, on a crossing's paving too.</summary>
        static bool PwMark(PaintMark m) => m.what == ProfileLine || m.what == ReadArrow && PwStreet(m.edge);
        public static int PwFans, PwFanPieces;
        /// <summary>THE LINES OF A STREET RUN ON PAST A SIDE STREET (LANES 145, 12-30). Where a street meets a side street both its pieces end some way before the node and the paving between them belongs to the
        /// crossing. The rules carried the lines of two such pieces across (ThroughLines); for a street with a profile they do not (ThroughPair), because its own lines reach the node. A crossing with a patch of its
        /// own lays them (SpGlyphs); on the older paving nobody did: every new side street of the University City lap cost its street the lane lines, dots, arrows and words of 60 to 110 ft. Here they are laid,
        /// each at its own place, between the piece's last cross-section and the node. No street with a profile here: nothing happens.</summary>
        static bool PwFan(CityMap map, Trims trims, int n, Vector3 origin)
        {
            if (pwPhase.Count == 0 || !MarksOn || !trims.patch[n]) return false; var cl = trims.ClusterOfNode(n); int members = cl != null ? cl.nodes.Length : 1, before = throughStrips.Count; bool any = false;
            for (int q = 0; q < members && !any; q++) foreach (int ei in map.nodeEdges[cl != null ? cl.nodes[q] : n]) if (pwPhase.ContainsKey(ei)) { any = true; break; }
            if (!any) return false; EnsureMarks(map, trims); rsOnAxis = false;
            for (int q = 0; q < members; q++)
            {
                int m = cl != null ? cl.nodes[q] : n;
                foreach (int ei in map.nodeEdges[m])
                {
                    if (!pwPhase.ContainsKey(ei)) continue; var e = map.edges[ei]; if (e.a == e.b) continue; bool inner = trims.Internal(ei), atA = e.a == m; if (inner && !atA) continue; var ms = MarksOf(ei); if (ms == null) continue;
                    float lo = 0f, hi = e.length; if (!inner) { float tr = trims.TrimAt(e, m); if (atA) hi = Mathf.Min(hi, tr); else lo = Mathf.Max(0f, e.length - tr); } if (hi - lo < 0.02f) continue;
                    foreach (var mk in ms)
                    {
                        if (mk.style != MkGlyph || mk.pieces == null || !PwMark(mk) || Mathf.Max(mk.s0, mk.s1) <= lo + 0.01f || Mathf.Min(mk.s0, mk.s1) >= hi - 0.01f) continue;
                        foreach (var pc in mk.pieces)
                        {
                            if (pc == null || pc.Length != 3 && pc.Length != 4) continue; float y0 = float.MaxValue, y1 = float.MinValue; foreach (var v in pc) { y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y); }
                            if (y1 <= lo || y0 >= hi) continue; PwFanPieces++; if (y0 >= lo && y1 <= hi) { RsPoly(origin, e, pc, mk.yellow); continue; }
                            var cp = SpClipS(SpClipS(new List<Vector2>(pc), lo, true), hi, false); if (cp.Count == 4) RsPoly(origin, e, cp.ToArray(), mk.yellow); else for (int k = 1; k + 1 < cp.Count; k++) RsPoly(origin, e, new[] { cp[0], cp[k], cp[k + 1] }, mk.yellow);
                        }
                    }
                }
            }
            if (throughStrips.Count == before) return false; PwFans++; return true;
        }

        /// <summary>The line of these rows (place along the piece, metres left of it) on the ground, map view: straight from row to row, 15 m longer at both ends. The rows are measured square to the piece's line
        /// between 0.7 m before and 0.7 m behind the place (prof2plan.py), and that is undone here.</summary>
        internal static Vector2[] PwWorld(CityMap.Edge e, List<Vector2> l)
        {
            var w = new List<Vector2>(l.Count + 2); foreach (var q in l) { float s = Mathf.Clamp(q.x, 0f, e.length); Vector2 d = e.PointAt(Mathf.Min(s + 0.7f, e.length)) - e.PointAt(Mathf.Max(0f, s - 0.7f)); if (d.sqrMagnitude < 1e-8f) continue; d.Normalize(); w.Add(e.PointAt(s) + new Vector2(-d.y, d.x) * q.y); }
            if (w.Count < 2) return null; Vector2 a = w[0] - w[1], b = w[w.Count - 1] - w[w.Count - 2]; if (a.sqrMagnitude < 1e-6f || b.sqrMagnitude < 1e-6f) return null; w.Insert(0, w[0] + a.normalized * 15f); w.Add(w[w.Count - 1] + b.normalized * 15f); return w.ToArray();
        }

        /// <summary>The places along the piece where a profile's line turns by more than PwTurnDeg since the last such place: there the painted line gets a corner of its own. Laid in even steps of 6 m the slip from
        /// Harris into University City Boulevard (radius 14 m) was painted in chords of 18 ft with corners of 20 to 30 degrees (GROUND, 12-30).</summary>
        static List<float> PwTurns(Vector2[] w, List<Vector2> l)
        {
            var o = new List<float>(8); if (w == null || w.Length != l.Count + 2) return o; float sum = 0f, last = -99f;
            for (int i = 1; i + 1 < l.Count; i++)
            {
                Vector2 a = w[i + 1] - w[i], b = w[i + 2] - w[i + 1]; if (a.sqrMagnitude < 1e-6f || b.sqrMagnitude < 1e-6f) continue; sum += Mathf.Abs(Mathf.Atan2(a.x * b.y - a.y * b.x, a.x * b.x + a.y * b.y)) * Mathf.Rad2Deg;
                if (sum > PwTurnDeg && l[i].x > last + 0.4f) { o.Add(l[i].x); last = l[i].x; sum = 0f; }
            }
            return o;
        }

        /// <summary>A row of the road's mesh from w0 (lateral l0) to w1 (lateral l1): the stretch a..b of a painted line is moved to where the line itself passes this row. Between two cross-sections the mesh turns
        /// evenly, the piece's own line in corners: near the end of a piece that turns away from its street by 17 degrees (12596, North Tryon before Harris) a lane line laid by its lateral alone wandered 0.4 m and shook.</summary>
        static void PwSeat(Vector2[] line, Vector3 w0, Vector3 w1, float l0, float l1, ref float a, ref float b)
        {
            Vector2 o = new Vector2(w0.x + tileOrigin.x, w0.z + tileOrigin.z), d = new Vector2(w1.x - w0.x, w1.z - w0.z); float dd = d.sqrMagnitude, mid = 0.5f * (a + b), best = 1.2f, at = 0f; if (dd < 1e-4f || l1 - l0 < 1e-3f) return;
            for (int i = 0; i + 1 < line.Length; i++)
            {
                Vector2 p = line[i] - o, r = line[i + 1] - line[i]; float c = d.x * r.y - d.y * r.x; if (Mathf.Abs(c) < 1e-7f) continue; float v = (p.x * d.y - p.y * d.x) / c; if (v < -1e-4f || v > 1.0001f) continue;
                float lat = Mathf.LerpUnclamped(l0, l1, (p.x * r.y - p.y * r.x) / c); if (Mathf.Abs(lat - mid) < best) { best = Mathf.Abs(lat - mid); at = lat - mid; }
            }
            if (best < 1.2f) { a += at; b += at; }
        }

        static void ProfileLines(CityMap map, Trims t)
        {
            PwPieces = PwLines = 0; PwMetres = 0f; if (pwPhase.Count == 0 || YcPlanless(map)) return;
            OpBars(map, t); var bars = new Dictionary<int, float>();   // piece * 2 + (1 toward b): where its stop bar stands
            foreach (var j in CitySignals.All(map, t)) { if (j.approaches == null) continue; foreach (var a in j.approaches) if ((j.signal || a.ctl == 2) && pwPhase.ContainsKey(a.edge) && !OpSecond(map, a.edge, a.node)) bars[a.edge * 2 + (map.edges[a.edge].b == a.node ? 1 : 0)] = a.sStop; }
            var ids = new List<int>(pwPhase.Keys); ids.Sort();
            foreach (int ei in ids)
            {
                if (ei < 0 || ei >= map.edges.Length) continue; var e = map.edges[ei]; if (e.a == e.b || e.length < 0.5f) continue; var lay = LineModel.LayoutOf(e); if (lay == null) continue;
                if (!Marks.TryGetValue(ei, out var ms)) Marks[ei] = ms = new List<PaintMark>(8);
                var gaps = new List<Vector2>(4); foreach (var m in ms) if (m.style == MkOff && (m.what == "crosswalk" || m.what == "stop bar" || m.what == "rail crossing")) gaps.Add(new Vector2(Mathf.Min(m.s0, m.s1), Mathf.Max(m.s0, m.s1)));
                var add = new List<PaintMark>(16); bool ownYellow = pwYellow.Contains(ei); if (ownYellow) ms.RemoveAll(m => m.style == MkGlyph && m.yellow && m.zone == SpSplitZone); if (OnePaintOn && (ownYellow || FyWhole(e))) ms.RemoveAll(m => m.style == MkCH && m.k >= 0 && YcIsYellow(e, m.k));   // (MEDIANS 12-30) no rule paints the left line of a street with a profile white: the ramp off Harris had a white line on its yellow one for 57 m
                 for (int k = 0; k < lay.kind.Length; k++) if (ownYellow || !YcIsYellow(e, k)) add.Add(new PaintMark { style = MkOff, edge = ei, s0 = -1f, s1 = e.length + 1f, k = k, what = "laid from the profile" });
                if (pwRows.TryGetValue(ei, out var by)) foreach (var q in by)
                {
                    var l = q.Value; if (l.Count < 2) continue; l.Sort((a, b) => a.x.CompareTo(b.x)); int style = q.Key / 256; bool bar9 = style > 4; if (bar9 && OpHasStrokes()) continue; bool yel = style == 3 || style == 4 || style == 6; if (bar9) style = 0; else if (yel) style -= 3; float s0 = Mathf.Max(0f, l[0].x), s1 = Mathf.Min(e.length, l[l.Count - 1].x);
                    float bar = 0f; if (!bar9 && bars.TryGetValue(ei * 2 + 1, out bar) && Mathf.Abs(s1 - bar) < PwBarReachM && Beside(s1, -1f) && !(PwOwnEndOn && PwEndsFirst(e, by, q.Key, s1))) s1 = Mathf.Min(e.length, bar); if (!bar9 && !e.oneway && bars.TryGetValue(ei * 2, out bar) && Mathf.Abs(s0 - bar) < PwBarReachM && s0 > 0.5f && Beside(s0, 1f)) s0 = Mathf.Max(0f, bar);
                    int atBar = 0; if (!bar9 && opTraced.Count > 0) { atBar = OpEndAtBar(e, At, ref s0, ref s1); if (s1 - s0 < 0.3f) continue; }
                    float At(float s) { if (s <= l[0].x) return l[0].y; for (int k = 1; k < l.Count; k++) if (s <= l[k].x) return Mathf.Lerp(l[k - 1].y, l[k].y, Mathf.InverseLerp(l[k - 1].x, l[k].x, s)); return l[l.Count - 1].y; }
                    bool Beside(float s, float sign)   // (MEDIANS 12-30) a line runs up to the bar of its own direction only: on Sanctuary Place the entering side's edge line was drawn 12 m on to the leaving side's bar
                    {
                        if (!OnePaintOn || e.oneway) return true; float mid = 0f, near = float.MaxValue; var y0 = LineModel.LaneYellowRows(ei, 0); if (y0 != null) foreach (var v in y0) if (v.y < 90f && Mathf.Abs(v.x - s) < near) { near = Mathf.Abs(v.x - s); mid = v.y; }
                        return (At(s) - mid) * sign > -0.4f;
                    }
                    var world = PwWorld(e, l); var turn = PwTurns(world, l);
                    var pcs = new List<Vector2[]>(16); var bp = new List<float>(64);
                    void Lay(float a, float b)
                    {
                        if (b - a < 0.15f) return; foreach (var g in gaps) if (g.x < b - 0.02f && g.y > a + 0.02f && !((atBar & 1) != 0 && g.y > s1 - PwBarReachM) && !((atBar & 2) != 0 && g.x < s0 + PwBarReachM)) { Lay(a, Mathf.Min(b, g.x)); Lay(Mathf.Max(a, g.y), b); return; }
                        float la = At(a), lb = At(b), hw = (bar9 ? PwBarHalfW : style == 2 ? DWHalf : PwHalfW) * Mathf.Clamp(Mathf.Sqrt((b - a) * (b - a) + (lb - la) * (lb - la)) / (b - a), 1f, 2f);
                        pcs.Add(new[] { new Vector2(la - hw, a), new Vector2(la + hw, a), new Vector2(lb + hw, b), new Vector2(lb - hw, b) }); bp.Add(a); bp.Add(b); PwMetres += b - a;
                    }
                    void Bend(float a, float b, float step)   // from a to b in stretches of at most step, with a break wherever the line turns
                    {
                        float from = a; for (int k = 0; k <= turn.Count; k++)
                        {
                            float to = k < turn.Count ? turn[k] : b; if (k < turn.Count && (to < from + 0.4f || to > b - 0.4f)) continue;
                            int m = Mathf.Max(1, Mathf.CeilToInt((to - from) / step)); for (int i = 0; i < m; i++) Lay(Mathf.Lerp(from, to, (float)i / m), Mathf.Lerp(from, to, (float)(i + 1) / m)); from = to;
                        }
                    }
                    if (style == 0) Bend(s0, s1, PwStepM);
                    else
                    {
                        float on = style == 1 ? PwDashM : PwDotM, every = style == 1 ? PwDashEveryM : PwDotEveryM, ph = pwPhase[ei];
                        for (float s = Mathf.Floor((s0 + ph) / every) * every - ph; s < s1; s += every) if (Mathf.Min(s1, s + on) - Mathf.Max(s0, s) > 0.16f * on) Bend(Mathf.Max(s0, s), Mathf.Min(s1, s + on), PwStepM);   // (a dash that reaches a few inches into the next piece ends at the joint: the inches lay there as a speck, GROUND 12-30)
                    }
                    if (gaps.Count > 0) FyNoStubs(pcs, bp, style == 0 ? 3f : style == 1 ? 0.9f : 0.3f);   // (MEDIANS 145) no dot between two bars
                    if (pcs.Count == 0) continue; bp.Sort(); var uq = new List<float>(bp.Count); foreach (float v in bp) if (uq.Count == 0 || v - uq[uq.Count - 1] > 1e-3f) uq.Add(v); if (uq.Count < 2) continue; var tg = e.TangentAt(0.5f * (s0 + s1));
                    add.Add(new PaintMark { style = MkGlyph, edge = ei, s0 = uq[0], s1 = uq[uq.Count - 1], pieces = pcs, bps = uq.ToArray(), line = world, side = 0, yellow = yel, zone = yel ? SpSplitZone : 0, what = ProfileLine, hdg = Mathf.Repeat(Mathf.Atan2(tg.x, tg.y) * Mathf.Rad2Deg, 360f) }); PwLines++;
                }
                ms.InsertRange(0, add); PwPieces++;
            }
            Debug.Log($"[City] white lines laid from the streets' profiles: {PwPieces} pieces of road, {PwLines} lines, {PwMetres:0} m of paint");
            ProfileOverSay(map);
        }
    }
}
