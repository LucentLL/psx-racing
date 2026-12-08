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
            // the alignment's left cases, for the record
            if (LineModel.ThruLog.Count > 0)
            {
                Line($"  through alignment notes ({LineModel.ThruLog.Count}, first 40):");
                for (int i = 0; i < Mathf.Min(40, LineModel.ThruLog.Count); i++) Line("    " + LineModel.ThruLog[i]);
            }
            File.WriteAllText(JCsvPath("through"), csv.ToString());
            // the tiles the through shifts touch (every edge carrying one, sampled every 2 m, and the tiles round
            // them: a fan's corners and the next arm's mouth), for the line gate's PSX_LG_TILES A/B
            var tiles = new HashSet<long>(); var tl = new StringBuilder();
            int shifted = 0;
            foreach (var e in map.edges)
            {
                var ez = e.lmEase;
                if (ez == null) continue;
                bool has = false;
                foreach (var z in ez) if (z.shift && LineModel.IsThruTag(z.tag)) { has = true; break; }
                if (!has) continue;
                shifted++;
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
            Line($"  through CSV: {JCsvPath("through")}; {shifted} edges carry a through shift, {tiles.Count} tiles (city_sanity_through_tiles.txt) ({clock.Elapsed.TotalSeconds:0} s)");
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
