using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE CITY SANITY CHECK, JUNCTIONS (round J, 12-07; the owner on PC107's Uptown Loop: "still so many
    /// intersections that don't make any logical sense" - a double yellow that ends at the stop bar and starts
    /// again metres to the side, dashes and arrows inside the box, a stop bar across the oncoming lanes, a
    /// green facing him beside his red). Measured on the AS-BUILT city: the trims, the line model's lines, the
    /// marks, the signals' approaches and the heads of every signalised junction's tile as the tile build
    /// places them (CityMeshes.Build + RoadsideOccupancy + CitySignals.Build, the buildings of the game).
    ///
    ///   J1 LINES CONTINUE: at every junction fan, each straight-through pair of arms (within 20 deg) whose
    ///      ribbons carry lines: the centre line (the middle of each arm's yellows, two-way arms) moved more
    ///      than 0.5 m sideways from one mouth to the other, or a lane line moved 0.5 - 1.8 m (further is a
    ///      lane that ends or begins: a reason). Lateral = right of travel, off each arm's own way line (the
    ///      way lines meet at the node: bend-proof), metres.
    ///   J2 STOP BARS: a stop bar (signal, or STOP) on a two-way approach whose left end lies past the drawn
    ///      centre line (its far side: over the oncoming lanes); the detail counts bars stopping > 0.6 m short.
    ///   J3 PAINT IN THE BOX: a split signalised junction's inner road (both ends 3+-arm nodes of one
    ///      signalised junction, CitySignals' cluster) drawn with lines or arrows; and any arrow whose middle
    ///      lies inside a fan.
    ///   J4 SIGNAL HEADS: per signalised approach, from its drivers' eyes (40, 15 and 3 m before the bar, the
    ///      lanes' middle) looking within 50 deg of ahead: no head of its own channel lit toward them (the
    ///      halo's facing cut as drawn, lit over 0.5), or a head of another channel of its junction lit toward
    ///      them.
    /// Prints SANITY J1..J4 and COST; writes city_sanity_junctions.csv (class, sub, world x / z, node, edges,
    /// measure, signal, name, detail).
    /// </summary>
    public static partial class CitySanity
    {
        static readonly CultureInfo JInv = CultureInfo.InvariantCulture;

        /// <summary>The junction part (public: every CitySanity.Run the rounds wrote finds it).</summary>
        public static void PartJunctions()
        {
            var map = CityMap.Get();
            if (map == null) { Line("SANITY J FAILED: charlotte_city.bytes missing"); return; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var t = CityMeshes.ComputeTrims(map);
            CityMeshes.EnsureMarks(map, t);
            var js = CitySignals.All(map, t);
            double tSolve = clock.Elapsed.TotalSeconds;
            int sigJ = 0; foreach (var j in js) if (j.signal) sigJ++;
            Line($"JUNCTIONS: graph {map.graphHash:x8}, {map.edges.Length} edges, {js.Count} controlled junctions ({sigJ} signalised); " +
                 $"PSX_CITY_JFIX {(JunctionFix.On ? 1 : 0)} (bars {(JunctionFix.BarsOn ? 1 : 0)}, strips {(JunctionFix.StripsOn ? 1 : 0)}, halos {(JunctionFix.HalosOn ? 1 : 0)}); " +
                 $"chains {(JunctionFix.ChainsOn ? 1 : 0)}; split strips {CityMeshes.StripCount} ({CityMeshes.StripChains} over several edges; {CityMeshes.StripMetres:0} m, {CityMeshes.StripMarksDropped} marks dropped); solved in {tSolve:0} s");
            var csv = new StringBuilder("class,sub,x,z,node,edge,edge2,measure_m,signal,name,detail\n");
            var nodeJ = new Dictionary<int, CitySignals.Junction>();
            foreach (var j in js) if (j.nodes != null) foreach (int n in j.nodes) nodeJ[n] = j;
            J1Lines(map, t, nodeJ, csv);
            J2Bars(map, js, csv);
            J3Box(map, t, js, csv);
            // PSX_SANITY_J4=0: no heads (the 876 tile builds, ~7 min): J1-J3 in a minute
            if (Environment.GetEnvironmentVariable("PSX_SANITY_J4") != "0") J4Heads(map, t, js, csv);
            else Line("  J4 not run (PSX_SANITY_J4=0)");
            File.WriteAllText(JCsvPath("junctions"), csv.ToString());
            Line($"  junctions CSV: {JCsvPath("junctions")}");
        }

        // the part's own helpers (it relies on nothing of CitySanity.cs but Line, which every version has)
        static void JReport(string code, int count, string detail) => Line($"SANITY {code} {count} ({detail})");
        static string JCsvPath(string part) => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "city_sanity_" + part + ".csv");

        static int JDegree(CityMap map, int n)
        {
            int k = 0;
            foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a != e.b) k++; }
            return k;
        }

        static void JRow(StringBuilder csv, string cls, string sub, Vector2 p, int node, int edge, int edge2, float m, bool sig, string name, string detail)
        {
            string Q(string s) => string.IsNullOrEmpty(s) ? "" : "\"" + s.Replace("\"", "'") + "\"";
            csv.Append(cls).Append(',').Append(sub).Append(',')
               .Append(p.x.ToString("0.0", JInv)).Append(',').Append(p.y.ToString("0.0", JInv)).Append(',')
               .Append(node).Append(',').Append(edge).Append(',').Append(edge2).Append(',')
               .Append(m.ToString("0.00", JInv)).Append(',').Append(sig ? 1 : 0).Append(',')
               .Append(Q(name)).Append(',').Append(Q(detail)).Append('\n');
        }

        // ---------------------------------------------------------------- J1
        /// <summary>An arm's drawn lines at its mouth as laterals in the frame of TRAVEL from arm A into arm B
        /// (+ right of travel), each off its own arm's way line: the way lines meet at the node, so a line runs
        /// straight on across the box when its lateral is the same on both arms, whatever the bend (a plan
        /// projection read a bend with unequal trims as a jog). flip: the arm is travelled a -> b.</summary>
        static void JLaterals(CityMap.Edge e, float s, bool flip, List<LineModel.LineAt> tmp, List<(float x, byte kind)> into)
        {
            into.Clear();
            LineModel.LinesAt(e, s, tmp);
            var lay = LineModel.LayoutOf(e);
            foreach (var l in tmp)
            {
                if (l.k < 0 || l.k >= lay.kind.Length) continue;
                into.Add((flip ? -l.lat : l.lat, lay.kind[l.k]));
            }
        }

        static float JYellowMid(List<(float x, byte kind)> xs)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var q in xs) if (q.kind == LineModel.KYellow || q.kind == LineModel.KYellowDash) { lo = Mathf.Min(lo, q.x); hi = Mathf.Max(hi, q.x); }
            return lo <= hi ? 0.5f * (lo + hi) : float.NaN;
        }

        /// <summary>The worst lane line of <paramref name="a"/> that carries on 0.5 - 1.8 m to the side of
        /// <paramref name="b"/>'s nearest line (0: none).</summary>
        static float JLaneJog(List<(float x, byte kind)> a, List<(float x, byte kind)> b)
        {
            float worst = 0f;
            foreach (var q in a)
            {
                if (q.kind != LineModel.KWhiteDash) continue;
                float best = float.MaxValue;
                foreach (var w in b)
                {
                    if (w.kind == LineModel.KEdgeP || w.kind == LineModel.KEdgeM) continue;
                    best = Mathf.Min(best, Mathf.Abs(w.x - q.x));
                }
                if (best > 0.5f && best <= 1.8f) worst = Mathf.Max(worst, best);
            }
            return worst;
        }

        static void J1Lines(CityMap map, CityMeshes.Trims t, Dictionary<int, CitySignals.Junction> nodeJ, StringBuilder csv)
        {
            var arms = new List<(CityMap.Edge e, float s, Vector2 d)>(8);
            var la = new List<LineModel.LineAt>(16); var lb = new List<LineModel.LineAt>(16);
            var xa = new List<(float x, byte kind)>(16); var xb = new List<(float x, byte kind)>(16);
            int fans = 0, pairs = 0, cases = 0, casesSig = 0, centre = 0, centreSig = 0, c18 = 0, c30 = 0, lanes = 0, nameChange = 0;
            float worst = 0f; Vector2 worstAt = default;
            for (int n = 0; n < map.nodes.Length; n++)
            {
                if (t.patch == null || !t.patch[n] || (t.mitre != null && t.mitre[n])) continue;
                if (JDegree(map, n) < 3) continue;
                arms.Clear();
                foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei];
                    if (e.a == e.b || t.Internal(ei) || CityMeshes.IsJcl(e)) continue;
                    if (e.length - t.atA[ei] - t.atB[ei] < 0.6f) continue;
                    bool atA = e.a == n;
                    float s = atA ? t.atA[ei] : e.length - t.atB[ei];
                    var tan = e.TangentAt(s);
                    arms.Add((e, s, atA ? tan : -tan));
                }
                if (arms.Count < 2) continue;
                fans++;
                bool sig = nodeJ.TryGetValue(n, out var jn) && jn.signal;
                var o = map.nodes[n];
                for (int i = 0; i < arms.Count; i++)
                    for (int k = i + 1; k < arms.Count; k++)
                    {
                        var A = arms[i]; var B = arms[k];
                        if (Vector2.Dot(A.d, B.d) > -0.94f) continue;              // straight on, within 20 deg
                        // travel A -> B: A arrives at n (a -> b when its b end is n), B leaves it (a -> b from its a end)
                        JLaterals(A.e, A.s, A.e.b == n, la, xa); JLaterals(B.e, B.s, B.e.a == n, lb, xb);
                        if (xa.Count == 0 || xb.Count == 0) continue;
                        pairs++;
                        string sub = null; float meas = 0f;
                        if (!A.e.oneway && !B.e.oneway)
                        {
                            float ca = JYellowMid(xa), cb = JYellowMid(xb);
                            if (!float.IsNaN(ca) && !float.IsNaN(cb))
                            {
                                float jog = Mathf.Abs(cb - ca);
                                if (jog > 0.5f)
                                {
                                    centre++; if (sig) centreSig++; if (jog >= 1.8f) c18++; if (jog >= 3f) c30++;
                                    if (A.e.name != B.e.name) nameChange++;
                                    sub = "centre line jogs"; meas = jog;
                                }
                            }
                        }
                        float lj = Mathf.Max(JLaneJog(xa, xb), JLaneJog(xb, xa));
                        if (lj > 0f) { lanes++; if (sub == null) { sub = "lane line jogs"; meas = lj; } }
                        if (sub == null) continue;
                        cases++; if (sig) casesSig++;
                        if (meas > worst) { worst = meas; worstAt = o; }
                        JRow(csv, "J1", sub, o, n, A.e.index, B.e.index, meas, sig, A.e.name == B.e.name ? A.e.name : A.e.name + " / " + B.e.name,
                             string.Format(JInv, "F{0}B{1}c{2} -> F{3}B{4}c{5}; {6} w {7:0.0} off {8:0.00} -> {9} w {10:0.0} off {11:0.00}",
                                           A.e.lsNF, A.e.lsNB, A.e.lsCentre, B.e.lsNF, B.e.lsNB, B.e.lsCentre,
                                           A.e.b == n ? "in" : "out", A.e.width, A.e.lmOff, B.e.b == n ? "in" : "out", B.e.width, B.e.lmOff));
                    }
            }
            JReport("J1", cases, string.Format(JInv,
                "straight-through pairs whose lines move > 0.5 m sideways across the box, at signals {0}: centre line {1} (at signals {2}; >= 1.8 m {3}, >= 3 m {4}; {5} where the name changes), lane lines {6}; worst {7:0.0} m at ({8:0},{9:0}); {10} pairs judged at {11} fans",
                casesSig, centre, centreSig, c18, c30, nameChange, lanes, worst, worstAt.x, worstAt.y, pairs, fans));
        }

        // ---------------------------------------------------------------- J2
        /// <summary>Fix round (review D5): the FAR stripe of the centre line nearest the approach's lanes
        /// (travel-right metres): the next yellow left of the near one within 0.6 m (a double yellow's other
        /// stripe); the near one when the line is single.</summary>
        static float JFarStripe(CityMap.Edge e, float s, bool atB, float near, List<LineModel.LineAt> tmp)
        {
            LineModel.LinesAt(e, s, tmp);
            var lay = LineModel.LayoutOf(e);
            float far = near;
            foreach (var l in tmp)
            {
                if (l.k < 0 || l.k >= lay.kind.Length) continue;
                byte kd = lay.kind[l.k];
                if (kd != LineModel.KYellow && kd != LineModel.KYellowDash) continue;
                float xr = atB ? -l.lat : l.lat;
                if (xr < near - 0.01f && xr > near - 0.6f) far = Mathf.Min(far, xr);
            }
            return far;
        }

        static void J2Bars(CityMap map, IReadOnlyList<CitySignals.Junction> js, StringBuilder csv)
        {
            int bars = 0, over = 0, overSig = 0, shortN = 0, unmarked = 0, oneWay = 0, measured = 0, inPair = 0;
            int b03 = 0, b10 = 0, b30 = 0, b3p = 0;
            var tmpL = new List<LineModel.LineAt>(16);
            float worst = 0f; Vector2 worstAt = default;
            foreach (var j in js)
            {
                bool meas = false;
                if (CityMeshes.RoadSurfaceOn && j.nodes != null) foreach (int jn in j.nodes) meas |= JunctionSurfaces.MeasuredNode(jn);
                foreach (var a in j.approaches)
                {
                    if (!j.signal && a.ctl != 2) continue;                   // a yield: the road paint's line, no bar
                    if (meas) { measured++; continue; }
                    bars++;
                    var e = map.edges[a.edge];
                    if (e.oneway) { oneWay++; continue; }
                    bool atB = e.b == a.node;
                    if (!CitySignals.DrawnCentre(e, a.sStop, atB, out float yx)) { unmarked++; continue; }
                    float yh = LineModel.LayoutOf(e).yHalf;
                    float far = JFarStripe(e, a.sStop, atB, yx, tmpL);
                    // fix round (D5): over the ONCOMING lanes = past the far stripe of the double yellow; a bar
                    // ending between the two stripes is counted apart (J2p), not as over the oncoming lanes
                    float past = (far - yh) - a.inL;    // > 0: the bar's left end lies beyond the centre line's far side
                    float pastNear = (yx - yh) - a.inL; // > 0: beyond the near stripe's far side
                    float gap = a.inL - (yx + yh);      // > 0: the bar stops short of the yellow
                    var p = a.at + a.Right * a.inL;
                    if (past > 0.05f)
                    {
                        over++; if (j.signal) overSig++;
                        if (past > worst) { worst = past; worstAt = p; }
                        if (past < 0.3f) b03++; else if (past < 1f) b10++; else if (past < 3f) b30++; else b3p++;
                        JRow(csv, "J2", "bar over the oncoming lanes", p, a.node, a.edge, -1, past, j.signal, e.name, string.Format(JInv, "bar from {0:0.00} m, drawn centre {1:0.00} m, its far stripe {2:0.00} m (travel-right)", a.inL, yx, far));
                    }
                    else if (pastNear > 0.05f)
                    {
                        inPair++;
                        JRow(csv, "J2p", "bar ends inside the double yellow", p, a.node, a.edge, -1, pastNear, j.signal, e.name, string.Format(JInv, "bar from {0:0.00} m, near stripe {1:0.00} m, far stripe {2:0.00} m", a.inL, yx, far));
                    }
                    else if (gap > 0.6f)
                    {
                        shortN++;
                        JRow(csv, "J2s", "bar short of the centre line", p, a.node, a.edge, -1, gap, j.signal, e.name, string.Format(JInv, "bar from {0:0.00} m, drawn centre {1:0.00} m", a.inL, yx));
                    }
                }
            }
            JReport("J2", over, string.Format(JInv,
                "stop bars running past the drawn centre line's FAR stripe over the oncoming lanes, at signals {0} (by how far: < 0.3 m {9}, 0.3-1 m {10}, 1-3 m {11}, >= 3 m {12}), worst {1:0.0} m at ({2:0},{3:0}); {13} more end between the double yellow's stripes (J2p, not counted); {4} stop > 0.6 m short of it; of {5} bars ({6} one-way, {7} on unmarked two-way roads not judged; {8} on measured junction surfaces not judged)",
                overSig, worst, worstAt.x, worstAt.y, shortN, bars, oneWay, unmarked, measured, b03, b10, b30, b3p, inPair));
        }

        // ---------------------------------------------------------------- J3
        static void J3Box(CityMap map, CityMeshes.Trims t, IReadOnlyList<CitySignals.Junction> js, StringBuilder csv)
        {
            var tmp = new List<LineModel.LineAt>(16);
            int inner = 0, painted = 0, merged = 0, noRib = 0, arrows = 0, longer = 0, mitred = 0, chains = 0, paintedChains = 0;
            int resLong = 0, resMitre = 0; float resLongM = 0f, resMitreM = 0f;
            float paintM = 0f;
            var inJ = new HashSet<int>(); var seen = new HashSet<long>(); var chain = new List<int>(8);
            foreach (var j in js)
            {
                if (!j.signal || j.nodes == null || j.nodes.Length < 2) continue;
                inJ.Clear(); foreach (int n in j.nodes) inJ.Add(n);
                foreach (int n in j.nodes)
                {
                    if (JDegree(map, n) < 3) continue;
                    foreach (int ei in map.nodeEdges[n])
                    {
                        // fix round (review D4): the inner road walked joint to joint through 2-arm nodes (the
                        // fix's own walk, CityMeshes.InnerChain), up to CitySignals' 40 m cluster
                        if (!CityMeshes.InnerChain(map, n, ei, inJ, CitySignals.ClusterM, chain, out int end, out float len)) continue;
                        if (end < n) continue;                                               // each road once, from its lower node
                        if (!seen.Add(((long)chain[0] << 32) | (uint)chain[chain.Count - 1])) continue;
                        bool isChain = chain.Count > 1;
                        if (isChain) chains++;
                        // its paint: lines on any of its ribbons, arrows on any of its edges
                        float rib = 0f; bool lines = false, internalAny = false; int glyphs = 0, other = 0, nLines = 0;
                        foreach (int ci in chain)
                        {
                            var ce = map.edges[ci];
                            if (t.Internal(ci)) internalAny = true;
                            float r = Mathf.Max(0f, ce.length - t.atA[ci] - t.atB[ci]);
                            rib += r;
                            if (r >= 0.3f && !CityMeshes.IsJcl(ce))
                            {
                                LineModel.LinesAt(ce, 0.5f * (t.atA[ci] + ce.length - t.atB[ci]), tmp);
                                if (tmp.Count > 0) { lines = true; nLines = Mathf.Max(nLines, tmp.Count); }
                            }
                            var ml = CityMeshes.MarksOf(ci);
                            if (ml != null) foreach (var m in ml) { if (m.style == CityMeshes.MkGlyph) glyphs++; else other++; }
                        }
                        bool paint = lines || glyphs > 0;
                        var e = map.edges[chain[0]];
                        var mid = e.PointAt(0.5f * e.length);
                        string what = $"{(lines ? nLines + " lines" : "no lines")}, {glyphs} arrows, {other} other marks, {len:0.0} m between n{n} and n{end}{(isChain ? $" over {chain.Count} edges" : "")}";
                        // the residual the fix leaves on purpose, COUNTED (D4): a road that runs on mitred through
                        // one of the nodes (no box there: the through road's lines), and 25-40 m between two signals
                        if (!CityMeshes.StripBox(t, n) || !CityMeshes.StripBox(t, end))
                        {
                            mitred++;
                            if (paint && !internalAny && rib >= 0.6f) { resMitre++; resMitreM += lines ? rib : 0f; JRow(csv, "J3r", "kept paint: runs on mitred through a node", mid, n, chain[0], end, rib, true, e.name, what); }
                            continue;
                        }
                        if (len > JunctionFix.StripMaxM)
                        {
                            longer++;
                            if (paint && !internalAny && rib >= 0.6f) { resLong++; resLongM += lines ? rib : 0f; JRow(csv, "J3r", "kept paint: 25-40 m between two signals", mid, n, chain[0], end, rib, true, e.name, what); }
                            continue;
                        }
                        inner++;
                        if (internalAny) { merged++; continue; }
                        if (rib < 0.6f) { noRib++; continue; }
                        if (!paint) continue;
                        painted++; if (isChain) paintedChains++; arrows += glyphs; if (lines) paintM += rib;
                        // the approach to view it from: the junction's, into one of its ends, most along the road
                        var sd = (map.nodes[end] - map.nodes[n]).normalized; int vn = -1, ve = -1; float vb = 0.5f;
                        foreach (var q in j.approaches)
                        {
                            if (q.node != n && q.node != end) continue;
                            float al = Vector2.Dot(q.u, q.node == n ? sd : -sd);
                            if (al > vb) { vb = al; vn = q.node; ve = q.edge; }
                        }
                        JRow(csv, "J3", "paint on a split junction's inner road", mid, n, chain[0], end, rib, true, e.name, what + $"; view n{vn}~e{ve}");
                    }
                }
            }
            int inBox = 0;
            foreach (var kv in CityMeshes.Marks)
            {
                if (kv.Key < 0 || kv.Key >= map.edges.Length) continue;
                var e = map.edges[kv.Key];
                if (e.a == e.b) continue;
                foreach (var m in kv.Value)
                {
                    if (m.style != CityMeshes.MkGlyph) continue;
                    float sc = 0.5f * (m.s0 + m.s1);
                    bool inA = t.patch[e.a] && sc < t.atA[e.index] - 0.3f, inB = t.patch[e.b] && sc > e.length - t.atB[e.index] + 0.3f;
                    if (!inA && !inB) continue;
                    inBox++;
                    JRow(csv, "J3b", "arrow inside a junction fan", e.PointAt(Mathf.Clamp(sc, 0f, e.length)), inA ? e.a : e.b, e.index, -1,
                         inA ? t.atA[e.index] - sc : sc - (e.length - t.atB[e.index]), false, e.name, "");
                }
            }
            JReport("J3", painted + inBox, string.Format(JInv,
                "paint inside a junction box: {0} split junctions' inner roads (up to {7:0} m, a box at both ends; {10} of them over several edges through 2-arm joints) drawn with lines or arrows ({1:0} m of ribbon, {2} arrows) of {3} inner roads ({11} of them over several edges; {4} already one paved cluster, {5} with no ribbon); {6} arrows whose middle lies inside a fan. Residual apart (J3r): {8} of {7:0}-40 m between two signals, {9} that run on mitred through a node",
                painted, paintM, arrows, inner, merged, noRib, inBox, JunctionFix.StripMaxM, longer, mitred, paintedChains, chains));
            JReport("J3r", resLong + resMitre, string.Format(JInv,
                "inner roads of a split signalised junction that KEEP their paint on purpose (counted, judged apart): {0} of {1:0}-40 m between two signals ({2:0} m of lined ribbon), {3} that run on mitred through a node - no box there, the through road's lines carry on ({4:0} m)",
                resLong, JunctionFix.StripMaxM, resLongM, resMitre, resMitreM));
        }

        // ---------------------------------------------------------------- J4
        static void J4Heads(CityMap map, CityMeshes.Trims t, IReadOnlyList<CitySignals.Junction> js, StringBuilder csv)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var bld = CityBuildings.Precompute(map);
            float T = CityMeshes.TileSize;
            var tileJ = new Dictionary<(int, int), List<CitySignals.Junction>>();
            foreach (var j in js)
            {
                if (!j.signal) continue;
                var k = (Mathf.FloorToInt(j.centre.x / T), Mathf.FloorToInt(j.centre.y / T));
                if (!tileJ.TryGetValue(k, out var l)) tileJ[k] = l = new List<CitySignals.Junction>(2);
                l.Add(j);
            }
            var keys = new List<(int, int)>(tileJ.Keys);
            keys.Sort((a, b) => a.Item2 != b.Item2 ? a.Item2.CompareTo(b.Item2) : a.Item1.CompareTo(b.Item1));
            var headsOf = new Dictionary<int, List<CitySignals.Head>>();
            long roadTris = 0, furnTris = 0, haloQuads = 0, meshes = 0; int tiles = 0, headsN = 0;
            double buildMs = 0;
            foreach (var (tx, tz) in keys)
            {
                var t0 = clock.Elapsed.TotalMilliseconds;
                var tm = CityMeshes.Build(map, t, bld, tx, tz);
                if (tm == null) { Line($"  J4: tile {tx},{tz} built nothing"); continue; }
                var occ = RoadsideOccupancy.Build(map, t, bld, tm, tx, tz);
                var st = CitySignals.Build(map, t, bld, tm, occ, tx, tz);
                buildMs += clock.Elapsed.TotalMilliseconds - t0;
                tiles++;
                var list = tileJ[(tx, tz)];
                foreach (var h in st.heads)
                {
                    var hp = new Vector2(h.pos.x, h.pos.z);
                    CitySignals.Junction best = null; float bd = float.MaxValue;
                    foreach (var j in list) { float d = (j.centre - hp).sqrMagnitude; if (d < bd) { bd = d; best = j; } }
                    if (best == null) continue;
                    if (!headsOf.TryGetValue(best.id, out var hl)) headsOf[best.id] = hl = new List<CitySignals.Head>(12);
                    hl.Add(h); headsN++;
                }
                if (tm != null)
                    foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.lampPosts })
                        if (m != null) { meshes += m.subMeshCount; if (m == tm.roads) roadTris += Tris(m); }
                foreach (var m in new[] { st.mesh, st.lamps, st.halos })
                    if (m != null) { meshes++; if (m == st.halos) haloQuads += m.vertexCount / 4; else furnTris += Tris(m); }
                if (tm != null)
                    foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts })
                        if (m != null) UnityEngine.Object.DestroyImmediate(m);
                foreach (var m in new[] { st.mesh, st.lamps, st.halos }) if (m != null) UnityEngine.Object.DestroyImmediate(m);
                if (tiles % 200 == 0) Debug.Log($"[CitySanity] J4 {tiles} of {keys.Count} tiles, {clock.Elapsed.TotalSeconds:0} s");
            }
            int apps = 0, noOwn = 0, wrong = 0, wrongHeads = 0, wrongCh = 0;
            int f30 = 0, f30Heads = 0, f30Single = 0, f30Twin = 0, noOwn30 = 0;
            var ds = new[] { 40f, 15f, 3f };
            var wrongSet = new HashSet<int>(); var chSet = new HashSet<int>(); var wrong30 = new HashSet<int>();
            foreach (var j in js)
            {
                if (!j.signal) continue;
                headsOf.TryGetValue(j.id, out var hs);
                for (int ai = 0; ai < j.approaches.Count; ai++)
                {
                    var a = j.approaches[ai];
                    apps++;
                    bool own = false; wrongSet.Clear(); chSet.Clear();
                    bool own30 = false; wrong30.Clear(); float f30Cos = 0f, f30Side = 0f;
                    float wCos = 0f, wAhead = 0f, wSide = 0f; int wGroup = -1;
                    float mid = 0.5f * (a.inL + a.inR);
                    if (hs != null)
                        foreach (float d in ds)
                        {
                            var eye = a.at - a.u * d + a.Right * mid;
                            for (int hi = 0; hi < hs.Count; hi++)
                            {
                                var h = hs[hi];
                                var toH = new Vector2(h.pos.x, h.pos.z) - eye;
                                float dist = toH.magnitude;
                                if (dist < 2f || dist > 90f) continue;
                                var dir = toH / dist;
                                if (Vector2.Dot(dir, a.u) < 0.64f) continue;                  // outside 50 deg of ahead
                                // fix round (review D3): a FIXED-ANGLE facing measure, blind to the halo cut - a
                                // head whose axis points within 30 deg of the driver's eye faces him, lit or not
                                float fc = Vector2.Dot(h.face, -dir);
                                if (fc >= 0.866f)
                                {
                                    if (h.channel == a.channel) own30 = true;
                                    else if (h.group != a.group)
                                    {
                                        wrong30.Add(hi);
                                        if (fc > f30Cos) { f30Cos = fc; var rel = new Vector2(h.pos.x, h.pos.z) - a.at; f30Side = Vector2.Dot(rel, a.Right); }
                                    }
                                }
                                float lit = JunctionFix.HaloLit(fc);
                                if (lit < 0.5f) continue;
                                // its own: its channel; wrong: another PHASE's (a head of its own phase on
                                // another channel - the opposing approach's - shows what it shows)
                                if (h.channel == a.channel) own = true;
                                else
                                {
                                    chSet.Add(hi);
                                    if (h.group != a.group)
                                    {
                                        wrongSet.Add(hi);
                                        float c = Vector2.Dot(h.face, -dir);
                                        if (c > wCos) { wCos = c; var rel = new Vector2(h.pos.x, h.pos.z) - a.at; wAhead = Vector2.Dot(rel, a.u); wSide = Vector2.Dot(rel, a.Right); wGroup = h.group; }
                                    }
                                }
                            }
                        }
                    var e = map.edges[a.edge];
                    if (!own)
                    {
                        noOwn++;
                        JRow(csv, "J4a", "no head of its own lit toward the approach", a.at, a.node, a.edge, -1, hs != null ? hs.Count : 0, true, e.name, $"junction {j.id}, channel {a.channel}");
                    }
                    if (chSet.Count > 0) wrongCh++;
                    // the fixed-angle measure (D3): its rows J4f, apart from the halo's J4a / J4b
                    if (!own30 && hs != null) noOwn30++;
                    if (wrong30.Count > 0)
                    {
                        f30++; f30Heads += wrong30.Count;
                        bool single = j.nodes == null || j.nodes.Length < 2;
                        if (single) f30Single++;
                        // a same-way approach of the junction at the same node beside it (another phase's
                        // bar within 2 m of its own lanes: two roads drawn into one mouth, or a Y-merge)
                        bool twin = false;
                        for (int bi = 0; bi < j.approaches.Count && !twin; bi++)
                        {
                            if (bi == ai) continue;
                            var b = j.approaches[bi];
                            if (b.node != a.node || b.group == a.group || Vector2.Dot(a.u, b.u) < 0.94f) continue;
                            float lo = Vector2.Dot(b.at - a.at, a.Right);
                            float bL = lo + Mathf.Min(b.inL, b.inR), bR = lo + Mathf.Max(b.inL, b.inR);
                            float gap = Mathf.Max(bL - a.inR, a.inL - bR);
                            if (gap < 2f) twin = true;
                        }
                        if (twin) f30Twin++;
                        JRow(csv, "J4f", "a head of another phase faces the approach (within 30 deg of its axis)", a.at, a.node, a.edge, -1, wrong30.Count, true, map.edges[a.edge].name,
                             string.Format(JInv, "junction {0} ({1} nodes), phase {2}; the most facing {3:0} deg off its axis, {4:0} m to the right{5}",
                                           j.id, j.nodes != null ? j.nodes.Length : 0, a.group, Mathf.Acos(Mathf.Clamp(f30Cos, -1f, 1f)) * Mathf.Rad2Deg, f30Side, twin ? "; a same-way approach of another phase beside it at this node" : ""));
                    }
                    if (wrongSet.Count > 0)
                    {
                        wrong++; wrongHeads += wrongSet.Count;
                        JRow(csv, "J4b", "a head of another phase lit toward the approach", a.at, a.node, a.edge, -1, wrongSet.Count, true, e.name,
                             string.Format(JInv, "junction {0} ({1} nodes, {2} approaches), phase {3}; the most facing: phase {4}, {5:0} deg off its axis, {6:0} m past the bar, {7:0} m to the right",
                                           j.id, j.nodes.Length, j.approaches.Count, a.group, wGroup, Mathf.Acos(Mathf.Clamp(wCos, -1f, 1f)) * Mathf.Rad2Deg, wAhead, wSide));
                    }
                }
            }
            JReport("J4", noOwn + wrong, string.Format(JInv,
                "signalised approaches whose drivers see no head of their own lit toward them {0}, or a head of another phase lit toward them {1} ({2} heads; of another channel at all {7}); of {3} approaches, {4} heads at {5} tiles; halo cut {6}",
                noOwn, wrong, wrongHeads, apps, headsN, tiles,
                JunctionFix.HalosOn ? $"round J (cos {JunctionFix.HaloLo:0.00} .. {JunctionFix.HaloHi:0.00})" : $"old (cos {JunctionFix.HaloLoOld:0.00} .. {JunctionFix.HaloHiOld:0.00})", wrongCh));
            JReport("J4f", f30, string.Format(JInv,
                "FIXED ANGLE (blind to the halo cut): signalised approaches facing a head of another phase within 30 deg of its axis ({0} heads); at single-node junctions {1}; with a same-way approach of another phase beside it at the node {2}; no head of its own within 30 deg {3} (of {4} approaches with heads)",
                f30, f30Heads, f30Single, f30Twin, noOwn30, apps));
            Line(string.Format(JInv, "COST junction tiles (every tile owning a signalised junction): {0} tiles built in {1:0.0} s (with occupancy and furniture), {2} road triangles, {3} furniture + lens triangles, {4} halo quads, {5} meshes (draw calls before batching)",
                tiles, buildMs / 1000.0, roadTris, furnTris, haloQuads, meshes));
        }

        static long Tris(Mesh m)
        {
            long n = 0;
            for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i) / 3;
            return n;
        }
    }
}
