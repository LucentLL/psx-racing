using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE CITY SANITY CHECK, LANES ACROSS THE BOX (round J2, 12-07; the owner's shot 1: the double yellow ends at
    /// the stop bar and the far one starts metres to the side). J1 (CitySanity.Junctions.cs, unchanged) measures the
    /// lines; this part measures what a driver's LANE meets on the far side, as the line model draws both mouths
    /// (LineModel.LinesAt at each arm's trim, the lines the ribbon paints), at every junction fan's straight-through
    /// pair of two-way arms (J1's pairs: within 20 deg, ribbon drawn, not inside a paved cluster or a split
    /// junction's strip):
    ///   J1h  an approach lane whose straight-on continuation lies in an ONCOMING lane of the far arm
    ///   J1k  an approach lane whose straight-on continuation lies outside the far arm's pavement (a curb)
    ///   J1s  an approach lane that lands on its own direction's lanes but more than 1 m off a lane's middle
    ///   J1w  a signalised or STOP approach whose lanes are under 3.0 m wide at the stop bar ((inR - inL) / lanes)
    /// plus the through alignment's own counters (PSX_CITY_JTHRU, LineModel.Through.cs) and the arrow groups the
    /// marks lay. Writes city_sanity_through.csv (one row per pair and direction, world x / z).
    ///   PSX_SANITY_ONLY=Junctions,Through   J1-J4 and this part
    /// </summary>
    public static partial class CitySanity
    {
        public static void PartThrough()
        {
            var map = CityMap.Get();
            if (map == null) { Line("SANITY J1h FAILED: charlotte_city.bytes missing"); return; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var t = CityMeshes.ComputeTrims(map);
            CityMeshes.EnsureMarks(map, t);
            var js = CitySignals.All(map, t);
            Line("THROUGH: " + LineModel.ThruReport());
            var ms = CityMeshes.MarkStats;
            Line($"  marks: {ms.groups} arrow + ONLY groups ({ms.arrowsL} left, {ms.arrowsR} right), {ms.groupsSkipped} skipped; {ms.lsLines} turn-only lines solid, {ms.crosswalks} crosswalks, {ms.mouths} mouths");
            var nodeJ = new Dictionary<int, CitySignals.Junction>();
            foreach (var j in js) if (j.nodes != null) foreach (int n in j.nodes) nodeJ[n] = j;
            var csv = new StringBuilder("class,x,z,node,edge_in,edge_out,signal,name,jog_m,lanes_in,through,oncoming,curb,straddle,shift_in_m,shift_out_m,detail\n");
            var la = new List<LineModel.LineAt>(16); var lb = new List<LineModel.LineAt>(16);
            var xa = new List<(float x, byte kind)>(16); var xb = new List<(float x, byte kind)>(16);
            var arms = new List<(CityMap.Edge e, float s, Vector2 d)>(8);
            int pairs = 0, dirs = 0, lanesIn = 0, thr = 0, onc = 0, curb = 0, strad = 0, oncSig = 0, curbSig = 0, dirsOnc = 0, dirsCurb = 0;
            int alignedPairs = 0;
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
                bool sig = nodeJ.TryGetValue(n, out var jn) && jn.signal;
                for (int i = 0; i < arms.Count; i++)
                    for (int k = i + 1; k < arms.Count; k++)
                    {
                        if (Vector2.Dot(arms[i].d, arms[k].d) > -0.94f) continue;
                        if (arms[i].e.oneway || arms[k].e.oneway) continue;
                        pairs++;
                        bool any = false;
                        // both directions: i -> k and k -> i
                        for (int dir = 0; dir < 2; dir++)
                        {
                            var A = dir == 0 ? arms[i] : arms[k];
                            var B = dir == 0 ? arms[k] : arms[i];
                            JLaterals(A.e, A.s, A.e.b == n, la, xa); JLaterals(B.e, B.s, B.e.a == n, lb, xb);
                            float ya = JYellowMid(xa), yb = JYellowMid(xb);
                            if (float.IsNaN(ya) || float.IsNaN(yb) || xa.Count < 2 || xb.Count < 2) continue;
                            // approach lanes: the bands between A's lines from its yellow to its right edge line
                            var bandsA = Bands(xa, ya, true);
                            var bandsBsame = Bands(xb, yb, true);
                            var bandsBopp = Bands(xb, yb, false);
                            float bLo = float.MaxValue, bHi = float.MinValue;
                            foreach (var q in xb) { bLo = Mathf.Min(bLo, q.x); bHi = Mathf.Max(bHi, q.x); }
                            int cT = 0, cO = 0, cC = 0, cS = 0;
                            foreach (var band in bandsA)
                            {
                                float c = 0.5f * (band.lo + band.hi);
                                if (c < bLo || c > bHi) { cC++; continue; }
                                bool found = false;
                                foreach (var bb in bandsBsame)
                                    if (c >= bb.lo && c <= bb.hi) { found = true; if (Mathf.Abs(c - 0.5f * (bb.lo + bb.hi)) <= 1f) cT++; else cS++; break; }
                                if (found) continue;
                                foreach (var bb in bandsBopp)
                                    if (c >= bb.lo && c <= bb.hi) { found = true; cO++; break; }
                                if (!found) cS++;   // on a line, or in a band under 2.4 m
                            }
                            dirs++; lanesIn += bandsA.Count; thr += cT; onc += cO; curb += cC; strad += cS;
                            if (cO > 0) { dirsOnc++; if (sig) oncSig += cO; }
                            if (cC > 0) { dirsCurb++; if (sig) curbSig += cC; }
                            float shA = LineModel.ThruShiftAt(A.e, A.s), shB = LineModel.ThruShiftAt(B.e, B.s);
                            if (Mathf.Abs(shA) > 1e-3f || Mathf.Abs(shB) > 1e-3f) any = true;
                            if (cO + cC + cS == 0 && Mathf.Abs(shA) < 1e-3f && Mathf.Abs(shB) < 1e-3f) continue;
                            var o = map.nodes[n];
                            string nm = A.e.name == B.e.name ? A.e.name : A.e.name + " / " + B.e.name;
                            csv.Append(cO > 0 ? "J1h" : cC > 0 ? "J1k" : cS > 0 ? "J1s" : "ok").Append(',')
                               .Append(o.x.ToString("0.0", JInv)).Append(',').Append(o.y.ToString("0.0", JInv)).Append(',')
                               .Append(n).Append(',').Append(A.e.index).Append(',').Append(B.e.index).Append(',').Append(sig ? 1 : 0).Append(',')
                               .Append('"').Append((nm ?? "").Replace("\"", "'")).Append("\",")
                               .Append((yb - ya).ToString("0.00", JInv)).Append(',').Append(bandsA.Count).Append(',')
                               .Append(cT).Append(',').Append(cO).Append(',').Append(cC).Append(',').Append(cS).Append(',')
                               .Append(shA.ToString("0.00", JInv)).Append(',').Append(shB.ToString("0.00", JInv)).Append(',')
                               .Append('"').Append(string.Format(JInv, "F{0}B{1}c{2} -> F{3}B{4}c{5}", A.e.lsNF, A.e.lsNB, A.e.lsCentre, B.e.lsNF, B.e.lsNB, B.e.lsCentre)).Append("\"\n");
                        }
                        if (any) alignedPairs++;
                    }
            }
            Report("J1h", onc, string.Format(JInv,
                "approach lanes whose straight-on continuation across the box lies in an ONCOMING lane of the far arm, at signals {0}; in {1} directions of {2} (straight two-way pairs at fans: {3}, {4} approach lanes)",
                oncSig, dirsOnc, dirs, pairs, lanesIn));
            Report("J1k", curb, string.Format(JInv,
                "approach lanes whose straight-on continuation lies outside the far arm's pavement (a curb: the lane a direction has more; it turns), at signals {0}; in {1} directions",
                curbSig, dirsCurb));
            Report("J1s", strad, string.Format(JInv,
                "approach lanes landing on their own direction's lanes more than 1 m off a lane's middle (or on a line); lanes through {0} of {1}; pairs with a through shift {2}",
                thr, lanesIn, alignedPairs));
            // J1w: lanes under 3.0 m at the stop bar (a squeezed approach)
            int apps = 0, narrow = 0; float worstW = float.MaxValue; Vector2 worstAt = default;
            foreach (var j in js)
                foreach (var a in j.approaches)
                {
                    if (!j.signal && a.ctl != 2) continue;
                    apps++;
                    float w = (a.inR - a.inL) / Mathf.Max(1, a.lanesIn);
                    if (w < 3.0f)
                    {
                        narrow++;
                        if (w < worstW) { worstW = w; worstAt = a.at; }
                    }
                }
            Report("J1w", narrow, string.Format(JInv, "signal and STOP approaches whose lanes are under 3.0 m at the stop bar ((bar width) / lanes in), of {0}; narrowest {1:0.00} m at ({2:0},{3:0})",
                apps, narrow > 0 ? worstW : 0f, worstAt.x, worstAt.y));
            PartThroughWorld(map, t, nodeJ);
            // the alignment's left cases, for the record
            if (LineModel.ThruLog.Count > 0)
            {
                Line($"  through alignment notes ({LineModel.ThruLog.Count}, first 40):");
                for (int i = 0; i < Mathf.Min(40, LineModel.ThruLog.Count); i++) Line("    " + LineModel.ThruLog[i]);
            }
            File.WriteAllLines(Path.Combine(Root, "city_sanity_through_log.txt"), LineModel.ThruLog);
            File.WriteAllText(JCsvPath("through"), csv.ToString());
            // the tiles the through shifts touch (every edge carrying one, sampled every 2 m, and the tiles round
            // them: a fan's corners and the next arm's mouth), for the line gate's PSX_LG_TILES A/B; (resumed fix
            // round) also every approach the turn pass marks turn-only (its arrows and solid lane line change too)
            var tiles = new HashSet<long>(); var tl = new StringBuilder();
            int shifted = 0, turnOnly = 0;
            foreach (var e in map.edges)
            {
                var ez = e.lmEase;
                bool has = false;
                if (ez != null) foreach (var z in ez) if (z.shift && LineModel.IsThruTag(z.tag)) { has = true; break; }
                if (has) shifted++;
                else if (LineModel.ThruTurnBits(e, true) != 0 || LineModel.ThruTurnBits(e, false) != 0) turnOnly++;
                else continue;
                for (float s = 0f; ; s += 2f)
                {
                    var p = e.PointAt(Mathf.Min(s, e.length));
                    int tx = Mathf.FloorToInt(p.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(p.y / CityMeshes.TileSize);
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            // a neighbour only when the point is within 30 m of its border
                            float bx = p.x - tx * CityMeshes.TileSize, bz = p.y - tz * CityMeshes.TileSize;
                            if (dx < 0 && bx > 30f) continue; if (dx > 0 && bx < CityMeshes.TileSize - 30f) continue;
                            if (dz < 0 && bz > 30f) continue; if (dz > 0 && bz < CityMeshes.TileSize - 30f) continue;
                            long key = ((long)(tx + dx) << 32) ^ (uint)(tz + dz);
                            if (tiles.Add(key)) tl.Append(tx + dx).Append(' ').Append(tz + dz).Append('\n');
                        }
                    if (s >= e.length) break;
                }
            }
            File.WriteAllText(Path.Combine(Root, "city_sanity_through_tiles.txt"), tl.ToString());
            Line($"  through CSV: {JCsvPath("through")}; {shifted} edges carry a through shift, {turnOnly} more carry only turn-only marks of the turn pass, {tiles.Count} tiles (city_sanity_through_tiles.txt) ({clock.Elapsed.TotalSeconds:0} s)");
        }

        // ------------------------------------------------------------------------------------------------
        //  ROUND J2 FIX (12-08, review D1 / D4): the same pairs read AS BUILT in WORLD space. Each arm's drawn lines
        //  at its mouth (LinesAt, the lines the ribbon paints) and each turn arrow painted in its lanes (the glyph
        //  marks the paint draws) are carried across the box onto the far mouth along the arc that turns the near
        //  arm's heading into the far arm's (JCarry): an OSM jog of the way lines inside the box counts as the
        //  drivers see it (J1 reads each arm off its own way line), a smooth bend does not (a straight extension to
        //  the node reads a bend with unequal trims as a jog: counted beside it). Written apart from the fix's code.
        //   J1x   the drawn centre lines jog >= 0.5 m at the node row (at signals, >= 1.8 m, >= 3 m); split into
        //         LAYOUT jogs (every lane with no turn arrow lands on its own departure lane: opposed turn bays,
        //         a centre lane opening) and BROKEN ones (a lane with no turn arrow lands elsewhere)
        //   J1hT / J1kT / J1sT  approach lanes with NO TURN ARROW painted whose straight-on continuation lies in an
        //         oncoming lane / past the far curb (a lane into a curb) / off its lane's middle by more than 1 m
        //   J1t   directions with no lane through at all (every lane with no arrow lands elsewhere)
        // ------------------------------------------------------------------------------------------------
        static readonly List<LineModel.LineAt> jwTmp = new List<LineModel.LineAt>(16);

        static void JWorld(CityMap.Edge e, float s, Vector2 d, Vector2 node, Vector2 u, List<(float x, byte kind)> into)
        {
            into.Clear();
            LineModel.LinesAt(e, s, jwTmp);
            var lay = LineModel.LayoutOf(e);
            var tan = e.TangentAt(s); var nl = new Vector2(-tan.y, tan.x); var p0 = e.PointAt(s);
            foreach (var l in jwTmp)
            {
                if (l.k < 0 || l.k >= lay.kind.Length) continue;
                into.Add((JToRow(p0 + l.lat * nl, d, node, u), lay.kind[l.k]));
            }
            into.Sort((a, b) => a.x.CompareTo(b.x));
        }

        /// <summary>An arm's drawn lines at its mouth, metres right of travel off its own way line (flip: travelled
        /// a -> b), each moved by <paramref name="add"/>.</summary>
        static void JLats(CityMap.Edge e, float s, bool flip, float add, List<(float x, byte kind)> into)
        {
            into.Clear();
            LineModel.LinesAt(e, s, jwTmp);
            var lay = LineModel.LayoutOf(e);
            foreach (var l in jwTmp)
            {
                if (l.k < 0 || l.k >= lay.kind.Length) continue;
                into.Add(((flip ? -l.lat : l.lat) + add, lay.kind[l.k]));
            }
            into.Sort((a, b) => a.x.CompareTo(b.x));
        }

        /// <summary>Where the near arm's way line arrives at the far mouth (metres right of the far way line): carried
        /// from its mouth pA along the arc that turns its travel heading tA uniformly into the far heading tB over the
        /// distance between the mouths (a straight carry for arms in line; the road's own bend on a curve, which a
        /// straight extension to the node reads as a jog of (a^2 - b^2) / 2R where the trims differ).</summary>
        static float JCarry(Vector2 pA, Vector2 tA, Vector2 pB, Vector2 tB)
        {
            float L = (pB - pA).magnitude;
            if (L < 0.01f) return 0f;
            float phi = Vector2.SignedAngle(tA, tB) * Mathf.Deg2Rad;
            Vector2 end;
            if (Mathf.Abs(phi) < 1e-4f) end = pA + tA * L;
            else
            {
                float r = L / (2f * Mathf.Sin(phi * 0.5f));        // signed radius from the chord
                var nA = new Vector2(-tA.y, tA.x);
                end = pA + tA * (r * Mathf.Sin(phi)) + nA * (r * (1f - Mathf.Cos(phi)));
            }
            return Vector2.Dot(end - pB, new Vector2(tB.y, -tB.x));
        }

        /// <summary>A point carried along an arm's heading d to the node's row: metres right of travel u.</summary>
        static float JToRow(Vector2 p, Vector2 d, Vector2 node, Vector2 u)
        {
            float du = Vector2.Dot(d, u);
            if (Mathf.Abs(du) < 0.5f) du = du < 0f ? -0.5f : 0.5f;
            float tt = -Vector2.Dot(p - node, u) / du;
            var x = p + tt * d - node;
            return Vector2.Dot(x, new Vector2(u.y, -u.x));
        }

        /// <summary>The centre of the drawn centre line(s): one double yellow's middle, or a centre lane's middle.</summary>
        static float JCentre(List<(float x, byte kind)> xs, out bool lane)
        {
            lane = false;
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var q in xs) if (q.kind == LineModel.KYellow || q.kind == LineModel.KYellowDash) { lo = Mathf.Min(lo, q.x); hi = Mathf.Max(hi, q.x); }
            if (lo > hi) return float.NaN;
            lane = hi - lo > 0.6f;
            return 0.5f * (lo + hi);
        }

        /// <summary>The turn arrows painted in an approach's lanes within 45 m of its mouth, carried to the node's row
        /// (x right of travel, side -1 left / +1 right).</summary>
        static void JArrows(CityMap.Edge e, float s, bool forward, float add, List<(float x, int side)> into)
        {
            into.Clear();
            var ml = CityMeshes.MarksOf(e.index);
            if (ml == null) return;
            foreach (var m in ml)
            {
                if (m.style != CityMeshes.MkGlyph || m.side == 0 || m.pieces == null || m.pieces.Count == 0) continue;
                if (forward ? (m.s1 < s - 45f || m.s0 > s + 1f) : (m.s0 > s + 45f || m.s1 < s - 1f)) continue;
                // the arrow's direction of travel must be this approach's (a TWLTL pair has one each way)
                float lat = 0f, sm = 0f; int c = 0;
                foreach (var pc in m.pieces) foreach (var q in pc) { lat += q.x; sm += q.y; c++; }
                if (c == 0) continue;
                lat /= c; sm /= c;
                into.Add(((forward ? -lat : lat) + add, m.side));
            }
        }

        static void JBandsW(List<(float x, byte kind)> xs, float y, bool right, List<Vector2> into)
        {
            into.Clear();
            var pts = new List<float>(xs.Count + 1);
            foreach (var q in xs) if (right ? q.x >= y - 0.01f : q.x <= y + 0.01f) pts.Add(q.x);
            pts.Add(y); pts.Sort();
            for (int i = 0; i + 1 < pts.Count; i++) if (pts[i + 1] - pts[i] >= 2.4f) into.Add(new Vector2(pts[i], pts[i + 1]));
        }

        static void PartThroughWorld(CityMap map, CityMeshes.Trims t, Dictionary<int, CitySignals.Junction> nodeJ)
        {
            var csv = new StringBuilder("class,x,z,node,edge_in,edge_out,signal,name,jog_world_m,jog_model_m,lanes_in,arrows,through,oncoming,curb,straddle,shift_in_m,shift_out_m,detail\n");
            var arms = new List<(CityMap.Edge e, float s, Vector2 d)>(8);
            var xa = new List<(float x, byte kind)>(16); var xb = new List<(float x, byte kind)>(16);
            var la = new List<LineModel.LineAt>(16); var lb = new List<LineModel.LineAt>(16);
            var ma = new List<(float x, byte kind)>(16); var mb = new List<(float x, byte kind)>(16);
            var arr = new List<(float x, int side)>(8);
            var bA = new List<Vector2>(8); var bS = new List<Vector2>(8); var bO = new List<Vector2>(8);
            int pairs = 0, jogs = 0, jogSig = 0, jog18 = 0, jog3 = 0, jogLayout = 0, jogBroken = 0, jogLane = 0, jogsModel = 0, jogsStraight = 0;
            int dirs = 0, lanesIn = 0, arrowLanes = 0, thr = 0, onc = 0, curb = 0, strad = 0, noThrough = 0, oncSig = 0, curbSig = 0;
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
                bool sig = nodeJ.TryGetValue(n, out var jn) && jn.signal;
                var N = map.nodes[n];
                for (int i = 0; i < arms.Count; i++)
                    for (int k = i + 1; k < arms.Count; k++)
                    {
                        if (Vector2.Dot(arms[i].d, arms[k].d) > -0.94f) continue;
                        if (arms[i].e.oneway || arms[k].e.oneway) continue;
                        var A0 = arms[i]; var B0 = arms[k];
                        var u0 = (B0.d - A0.d); if (u0.sqrMagnitude < 1e-6f) continue; u0.Normalize();
                        // (reference) each arm's lines extended straight along its heading to the node's row
                        JWorld(A0.e, A0.s, A0.d, N, u0, xa); JWorld(B0.e, B0.s, B0.d, N, u0, xb);
                        float sa = JCentre(xa, out _), sb = JCentre(xb, out _);
                        // as built: A's lines carried across the box into B's frame
                        float c0 = JCarry(A0.e.PointAt(A0.s), -A0.d, B0.e.PointAt(B0.s), B0.d);
                        JLats(A0.e, A0.s, A0.e.b == n, c0, xa); JLats(B0.e, B0.s, B0.e.a == n, 0f, xb);
                        float ca = JCentre(xa, out bool laneA), cb = JCentre(xb, out bool laneB);
                        if (float.IsNaN(ca) || float.IsNaN(cb)) continue;
                        pairs++;
                        float jogW = cb - ca;
                        if (!float.IsNaN(sa) && !float.IsNaN(sb) && Mathf.Abs(sb - sa) >= 0.5f) jogsStraight++;
                        // the model-frame jog (J1's reading) beside it
                        JLaterals(A0.e, A0.s, A0.e.b == n, la, ma); JLaterals(B0.e, B0.s, B0.e.a == n, lb, mb);
                        float jogM = JYellowMid(mb) - JYellowMid(ma);
                        if (Mathf.Abs(jogM) >= 0.5f) jogsModel++;
                        bool broken = false;
                        string rowsDetail = "";
                        // both directions
                        for (int dir = 0; dir < 2; dir++)
                        {
                            var A = dir == 0 ? A0 : B0; var B = dir == 0 ? B0 : A0;
                            float cd = JCarry(A.e.PointAt(A.s), -A.d, B.e.PointAt(B.s), B.d);
                            JLats(A.e, A.s, A.e.b == n, cd, xa); JLats(B.e, B.s, B.e.a == n, 0f, xb);
                            float ya = JCentre(xa, out bool lnA), yb = JCentre(xb, out bool lnB);
                            // a centre lane arm: its lanes start at the yellow on their own side
                            float yaS = ya, ybS = yb, ybO = yb;
                            if (lnA) { float hiA = float.MinValue; foreach (var q in xa) if ((q.kind == LineModel.KYellow || q.kind == LineModel.KYellowDash)) hiA = Mathf.Max(hiA, q.x); yaS = hiA; }
                            if (lnB) { float hiB = float.MinValue, loB = float.MaxValue; foreach (var q in xb) if ((q.kind == LineModel.KYellow || q.kind == LineModel.KYellowDash)) { hiB = Mathf.Max(hiB, q.x); loB = Mathf.Min(loB, q.x); } ybS = hiB; ybO = loB; }
                            JBandsW(xa, yaS, true, bA); JBandsW(xb, ybS, true, bS); JBandsW(xb, ybO, false, bO);
                            if (bA.Count == 0 || xb.Count < 2) continue;
                            float bLo = xb[0].x, bHi = xb[xb.Count - 1].x;
                            bool forward = A.e.b == n;
                            JArrows(A.e, A.s, forward, cd, arr);
                            int cT = 0, cO = 0, cC = 0, cS = 0, cA = 0;
                            foreach (var band in bA)
                            {
                                bool arrow = false;
                                foreach (var q in arr) if (q.x >= band.x && q.x <= band.y) { arrow = true; break; }
                                if (arrow) { cA++; continue; }
                                float c = 0.5f * (band.x + band.y);
                                if (c < bLo || c > bHi) { cC++; continue; }
                                bool found = false;
                                foreach (var bb in bS)
                                    if (c >= bb.x && c <= bb.y) { found = true; if (Mathf.Abs(c - 0.5f * (bb.x + bb.y)) <= 1f) cT++; else cS++; break; }
                                if (found) continue;
                                foreach (var bb in bO) if (c >= bb.x && c <= bb.y) { found = true; cO++; break; }
                                if (!found) cS++;
                            }
                            dirs++; lanesIn += bA.Count; arrowLanes += cA; thr += cT; onc += cO; curb += cC; strad += cS;
                            if (sig) { oncSig += cO; curbSig += cC; }
                            if (bA.Count - cA > 0 && cT == 0) noThrough++;
                            if (cO + cC + cS > 0) broken = true;
                            float shA = LineModel.ThruShiftAt(A.e, A.s), shB = LineModel.ThruShiftAt(B.e, B.s);
                            if (cO + cC + cS == 0 && Mathf.Abs(jogW) < 0.5f && Mathf.Abs(shA) < 1e-3f && Mathf.Abs(shB) < 1e-3f) continue;
                            var o = map.nodes[n];
                            string nm = A.e.name == B.e.name ? A.e.name : A.e.name + " / " + B.e.name;
                            string cls = cO > 0 ? "J1hT" : cC > 0 ? "J1kT" : cS > 0 ? "J1sT" : Mathf.Abs(jogW) >= 0.5f ? "J1x_layout" : "ok";
                            csv.Append(cls).Append(',').Append(o.x.ToString("0.0", JInv)).Append(',').Append(o.y.ToString("0.0", JInv)).Append(',')
                               .Append(n).Append(',').Append(A.e.index).Append(',').Append(B.e.index).Append(',').Append(sig ? 1 : 0).Append(',')
                               .Append('"').Append((nm ?? "").Replace("\"", "'")).Append("\",")
                               .Append((dir == 0 ? jogW : -jogW).ToString("0.00", JInv)).Append(',').Append((dir == 0 ? jogM : -jogM).ToString("0.00", JInv)).Append(',')
                               .Append(bA.Count).Append(',').Append(cA).Append(',').Append(cT).Append(',').Append(cO).Append(',').Append(cC).Append(',').Append(cS).Append(',')
                               .Append(shA.ToString("0.00", JInv)).Append(',').Append(shB.ToString("0.00", JInv)).Append(',')
                               .Append('"').Append(string.Format(JInv, "F{0}B{1}c{2} -> F{3}B{4}c{5}", A.e.lsNF, A.e.lsNB, A.e.lsCentre, B.e.lsNF, B.e.lsNB, B.e.lsCentre)).Append("\"\n");
                        }
                        if (Mathf.Abs(jogW) >= 0.5f)
                        {
                            jogs++;
                            if (sig) jogSig++;
                            if (Mathf.Abs(jogW) >= 1.8f) jog18++;
                            if (Mathf.Abs(jogW) >= 3f) jog3++;
                            if (laneA || laneB) jogLane++;
                            if (broken) jogBroken++; else jogLayout++;
                            if (Mathf.Abs(jogW) > worst) { worst = Mathf.Abs(jogW); worstAt = N; }
                        }
                    }
            }
            Report("J1x", jogs, string.Format(JInv,
                "AS BUILT: straight two-way pairs whose drawn centre lines are >= 0.5 m apart where the near one, carried across the box (along the arc that turns it into the far arm's heading), meets the far mouth, at signals {0}; >= 1.8 m {1}, >= 3 m {2}; " +
                "BROKEN (a lane with no turn arrow lands elsewhere) {3}, LAYOUT (every lane with no arrow lands on its own lane: opposed bays, a centre lane opening) {4}; at a centre lane {5}; worst {6:0.0} m at ({7:0},{8:0}); " +
                "{9} pairs judged (the same pairs: J1's model-frame reading {10} centre jogs >= 0.5 m; each line extended straight along its own heading to the node's row {11})",
                jogSig, jog18, jog3, jogBroken, jogLayout, jogLane, worst, worstAt.x, worstAt.y, pairs, jogsModel, jogsStraight));
            Report("J1hT", onc, string.Format(JInv, "AS BUILT, world space: approach lanes with NO TURN ARROW whose straight-on continuation lies in an oncoming lane, at signals {0}; of {1} lanes in {2} directions ({3} lanes carry a turn arrow)", oncSig, lanesIn, dirs, arrowLanes));
            Report("J1kT", curb, string.Format(JInv, "AS BUILT, world space: approach lanes with NO TURN ARROW whose straight-on continuation lies past the far curb (a lane into a curb), at signals {0}", curbSig));
            Report("J1sT", strad, string.Format(JInv, "AS BUILT, world space: approach lanes with no turn arrow landing on their own lanes more than 1 m off a lane's middle (or on a line); lanes through {0}", thr));
            Report("J1t", noThrough, string.Format(JInv, "AS BUILT: directions with lanes that carry no turn arrow, none of which lands on a departure lane (no lane through), of {0}", dirs));
            Line($"  marks (round J2 fix): through turn-only groups laid {CityMeshes.ThruMarkGroups}, solid lane lines {CityMeshes.ThruMarkLines}, skipped {CityMeshes.ThruMarkSkipped}");
            File.WriteAllText(JCsvPath("throughworld"), csv.ToString());
        }

        /// <summary>The lane bands of one direction from a mouth's lines (travel frame): right = the bands between
        /// the yellow and the right edge line (this direction's), else between the left edge line and the yellow.
        /// Gaps under 2.4 m (a double line's stripes, a shoulder) are not lanes.</summary>
        static List<(float lo, float hi)> Bands(List<(float x, byte kind)> xs, float y, bool right)
        {
            var pts = new List<float>(xs.Count + 1);
            foreach (var q in xs)
            {
                if (right ? q.x >= y - 0.01f : q.x <= y + 0.01f) pts.Add(q.x);
            }
            pts.Add(y);
            pts.Sort();
            var r = new List<(float lo, float hi)>(4);
            for (int i = 0; i + 1 < pts.Count; i++)
                if (pts[i + 1] - pts[i] >= 2.4f) r.Add((pts[i], pts[i + 1]));
            return r;
        }
    }
}
