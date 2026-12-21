using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE PAINTED GORE AT A SPLIT OF TWO ROADS THAT ARE NOT RAMPS (JUNCTION-1219 round 2; the owner's slide 16,
    /// node 3583: East Independence eastbound, the two lanes of Albemarle Road going straight on and the four lanes
    /// bearing right).
    ///
    /// A ramp's gore is painted by its merge zone (CityMeshes.Marks.cs, GORE CH). Two one-way roads that part with no
    /// ramp between them have no zone: the through road (the host) kept its solid edge line from the node across the
    /// lanes of the other (the branch, drawn clipped against the host's edge), and the branch's own edge line began
    /// alone where its pavement cleared the host's, 3.3 m off the host's line on open pavement.
    ///
    /// The rule, at every node with one one-way road in and two out, neither a ramp, no zone, nothing stopping:
    ///   node to T    (T: where the branch's inner edge line crosses the host's edge line, the lanes begin to part)
    ///                the host's line on that side is a broken LANE line: lanes lie on both sides of it;
    ///   T to P       (P: where the two pavements part, the nose) the gore: the host's edge line and the branch's inner
    ///                edge line are two solid white channelizing lines opening from T, the branch's painted on the host's
    ///                ribbon while it lies on the host's pavement, on its own after; chevrons between them, points
    ///                toward the traffic (MUTCD 3B.24), on asphalt and concrete alike (paint is cut into the ribbon);
    ///   from P       each road's own edge line: white on the left road's right, yellow on the right road's left.
    /// No pavement, lane or height moves. PSX_CITY_FORKGORE=0 = the paint as it was (baked into the city tiles).
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool ForkGoreOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FORKGORE") != "0";
        /// <summary>Splits of two non-ramp roads found, painted, why the rest were left, chevrons laid.</summary>
        public static int FgSplits, FgPainted, FgChevrons; public static float FgGoreM;
        public static readonly List<string> FgLog = new List<string>();
        public static readonly SortedDictionary<string, int> FgLeft = new SortedDictionary<string, int>();
        const float FgChevStepM = 6f, FgChevBarM = 0.45f, FgMinGoreM = 0.8f;
        /// <summary>Tools: build the marks again (after a paint switch was flipped in the process).</summary>
        public static void ResetMarks() { marksMap = null; marksTrims = null; }

        /// <summary>A gore shorter than this (T to the nose) is not painted: the roads part at once.</summary>
        const float FgMinLenM = 5f;
        static readonly List<CityMap.Edge> hc = new List<CityMap.Edge>(6), bc = new List<CityMap.Edge>(6);
        static readonly List<float> hcum = new List<float>(6);

        /// <summary>A one-way road from its node on through the nodes it runs through, to reach metres.</summary>
        static void FgChain(CityMap map, Trims t, CityMap.Edge first, List<CityMap.Edge> into, float reach, bool up = false)
        {
            into.Add(first); float len = first.length; var cur = first;
            while (len < reach && into.Count < 8)
            {
                int node = up ? cur.a : cur.b;
                if (CitySignals.ControlAt(map, t, node, -1, -1, out _) != 0) break;
                var nx = ThroughPartner(map, cur, node);
                if (nx == null || !nx.oneway || nx.tunnel || (up ? nx.b : nx.a) != node || nx.a == nx.b || into.Contains(nx)) break;
                into.Add(nx); len += nx.length; cur = nx;
            }
        }
        /// <summary>The chain's piece and its own s at chain distance x.</summary>
        static void FgAt(List<CityMap.Edge> ch, List<float> cum, float x, out CityMap.Edge e, out float s, bool up = false)
        {
            int i = ch.Count - 1;
            while (i > 0 && cum[i] > x) i--;
            e = ch[i]; s = Mathf.Clamp(up ? e.length - (x - cum[i]) : x - cum[i], 0f, e.length);
        }
        /// <summary>The chain's nearest point to p: its piece (returned: its index) and s.</summary>
        static int FgProject(List<CityMap.Edge> ch, Vector2 p, out CityMap.Edge e, out float s)
        {
            int best = 0; float bd = float.MaxValue; e = ch[0]; s = 0f;
            for (int i = 0; i < ch.Count; i++)
            {
                CityElevation.ProjectOn(ch[i], p, out float si);
                float d = (ch[i].PointAt(si) - p).sqrMagnitude;
                if (d < bd) { bd = d; best = i; e = ch[i]; s = si; }
            }
            return best;
        }

        static void FgSkip(int nd, string why) { FgLeft.TryGetValue(why, out int n); FgLeft[why] = n + 1; if (FgLog.Count < 400) FgLog.Add($"n{nd}\tLEFT\t{why}"); }

        static void ForkGoreMarks(CityMap map, Trims t)
        {
            FgSplits = FgPainted = FgChevrons = 0; FgGoreM = 0f; FgLog.Clear(); FgLeft.Clear();
            if (!ForkGoreOn || map == null || t == null || t.branchA == null) return;
            var inv = CultureInfo.InvariantCulture;
            var lh = new List<LineModel.LineAt>(12); var lb = new List<LineModel.LineAt>(12);
            var He = new List<float>(320); var Be = new List<float>(320); var EdH = new List<float>(320); var Gap = new List<float>(320); var SB = new List<float>(320); var PB = new List<int>(320);
            for (int nd = 0; nd < map.nodes.Length; nd++)
            {
                // one one-way road in, two out, neither a ramp
                CityMap.Edge I = null, X = null, Y = null; int arms = 0; bool ok = true; int nIn = 0, nOut = 0;
                // (RAMPS) a merge is the same place read upstream: one road out, two in
                if (RampStripOn) foreach (int ei in map.nodeEdges[nd]) { var e = map.edges[ei]; if (e.a != e.b) { if (e.b == nd) nIn++; else nOut++; } }
                bool up = RampStripOn && nIn == 2 && nOut == 1;
                foreach (int ei in map.nodeEdges[nd])
                {
                    var e = map.edges[ei];
                    if (e.a == e.b) continue;
                    arms++;
                    if (!e.oneway || e.tunnel) { ok = false; break; }
                    if ((up ? e.a : e.b) == nd) { if (I != null) ok = false; I = e; }
                    else if (X == null) X = e; else if (Y == null) Y = e; else ok = false;
                }
                if (!ok || arms != 3 || I == null || X == null || Y == null || ((X.link || Y.link) && !RampStripOn)) continue;   // (RAMPS) a split of two ramps, or of a ramp no zone paints, too
                CityMap.Edge H, B;
                var brT = up ? t.branchB : t.branchA;
                if (brT[X.index] == Y.index) { B = X; H = Y; } else if (brT[Y.index] == X.index) { B = Y; H = X; } else continue;
                FgSplits++;
                if (ZoneAt(B.index, nd) != null || ZoneAt(H.index, nd) != null) { FgSkip(nd, "a merge zone paints it"); continue; }
                if (LineModel.SameRefuge(B.index, H.index) || LineModel.SameSplitNose(B.index, H.index)) { FgSkip(nd, "a shaped split nose or refuge"); continue; }
                if (CitySignals.ControlAt(map, t, nd, -1, -1, out _) != 0) { FgSkip(nd, "a signal or stop at the node"); continue; }
                // ---- the two roads as chains: each runs on through its nodes (a split 100 m long is often three edges) ----
                hc.Clear(); bc.Clear(); hcum.Clear();
                FgChain(map, t, H, hc, 320f, up); FgChain(map, t, B, bc, 360f, up);
                float len = 0f; foreach (var e in hc) { hcum.Add(len); len += e.length; }
                len = Mathf.Min(len, 300f);
                // which side of the host the branch leaves on
                int side = 0;
                {
                    float sq = Mathf.Min(len, 60f); FgAt(hc, hcum, sq, out var Hq, out float sHq, up);
                    var p = Hq.PointAt(sHq); var tg = Hq.TangentAt(sHq);
                    FgProject(bc, p, out var Bq, out float sbq);
                    float d = Vector2.Dot(Bq.PointAt(sbq) - p, new Vector2(-tg.y, tg.x));
                    if (Mathf.Abs(d) < 1f) { FgSkip(nd, "the two roads do not part within 60 m"); continue; }
                    side = d > 0f ? 1 : -1;
                }
                byte kindH = side > 0 ? LineModel.KEdgeP : LineModel.KEdgeM, kindB = side > 0 ? LineModel.KEdgeM : LineModel.KEdgeP;
                if (LineOfKind(LineModel.LayoutOf(H), kindH) < 0 || LineOfKind(LineModel.LayoutOf(B), kindB) < 0) { FgSkip(nd, "a road without an edge line on that side"); continue; }
                // ---- side by side, metre by metre along the host chain, each sample in its own host piece's frame (left +) ----
                He.Clear(); Be.Clear(); EdH.Clear(); Gap.Clear(); SB.Clear(); PB.Clear();
                for (float x = 0f; x <= len + 1e-3f; x += 1f)
                {
                    FgAt(hc, hcum, x, out var Hx, out float s, up);
                    var p = Hx.PointAt(s); var tg = Hx.TangentAt(s); var n = new Vector2(-tg.y, tg.x);
                    int pb = FgProject(bc, p, out var Bx, out float sb);
                    var q = Bx.PointAt(sb);
                    if (Mathf.Abs(Vector2.Dot(q - p, tg)) > 1.5f) break;   // the branch has ended (or has not begun) beside this point
                    float dB = Vector2.Dot(q - p, n);
                    LineModel.Extents(Hx, s, out float hM, out float hP);
                    LineModel.Extents(Bx, sb, out float bM, out float bP);
                    int kHx = LineOfKind(LineModel.LayoutOf(Hx), kindH), kBx = LineOfKind(LineModel.LayoutOf(Bx), kindB);
                    LineModel.LinesAt(Hx, s, lh);
                    float he = float.NaN; foreach (var l in lh) if (l.k == kHx) { he = l.lat; break; }
                    if (float.IsNaN(he)) he = side > 0 ? hP - Hx.shl : -hM + Hx.shr;
                    LineModel.LinesAt(Bx, sb, lb);
                    float bl = float.NaN; foreach (var l in lb) if (l.k == kBx) { bl = l.lat; break; }
                    if (float.IsNaN(bl)) bl = side > 0 ? -bM + Bx.shr : bP - Bx.shl;
                    SB.Add(sb); PB.Add(pb); He.Add(he); Be.Add(dB + bl); EdH.Add(side > 0 ? hP : -hM);
                    Gap.Add(side * (dB + (side > 0 ? -bM : bP) - (side > 0 ? hP : -hM)));
                }
                int cnt = He.Count;
                if (cnt < 8) { FgSkip(nd, "under 8 m side by side"); continue; }
                // T: the branch's line crosses the host's; E: it reaches the host's pavement edge; P: the pavements part
                float At(List<float> a, float x) { int i = Mathf.Clamp(Mathf.FloorToInt(x), 0, cnt - 2); return Mathf.Lerp(a[i], a[i + 1], Mathf.Clamp01(x - i)); }
                float Cross0(System.Func<int, float> f)
                {
                    if (f(0) >= 0f) return 0f;
                    for (int i = 1; i < cnt; i++) if (f(i) >= 0f) { float a = f(i - 1), b = f(i); return (i - 1) + (b - a > 1e-6f ? -a / (b - a) : 0f); }
                    return -1f;
                }
                float sT = Cross0(i => side * (Be[i] - He[i]));
                float sE = Cross0(i => side * (Be[i] - EdH[i]) + 0.12f);
                float sP = Cross0(i => Gap[i]);
                if (nd == 3583 || FgLog.Count < 200)
                    FgLog.Add(string.Format(inv, "n{0}\tSPLIT\thost e{1} ({2} pieces) branch e{3} side {4}\tT {5:0.0} E {6:0.0} P {7:0.0} of {8}\tat ({9:0}, {10:0}) {11}",
                        nd, H.index, hc.Count, B.index, side, sT, sE, sP, cnt - 1, map.nodes[nd].x, map.nodes[nd].y, H.name));
                if (sP < 0f) { FgSkip(nd, "the pavements do not part within 300 m"); continue; }
                if (sT < 0f || sP - sT < FgMinLenM) { FgSkip(nd, "the roads part at once: no gore to paint"); continue; }
                if (sE < 0f || sE > sP) sE = sP;
                sE = Mathf.Max(sE, sT);

                // ---- the host's ribbons, piece by piece ----
                for (int i = 0; i < hc.Count; i++)
                {
                    var Hp = hc[i]; float x0 = hcum[i], x1 = x0 + Hp.length;
                    if (x0 >= sP) break;
                    int kH = LineOfKind(LineModel.LayoutOf(Hp), kindH);
                    if (kH < 0) continue;
                    float L(float x) => Mathf.Clamp(up ? Hp.length - (x - x0) : x - x0, 0f, Hp.length);
                    float Lo2(float a, float b) => Mathf.Min(L(a), L(b)); float Hi2(float a, float b) => Mathf.Max(L(a), L(b));
                    // what other rules put on this line over the split goes: this rule owns it from the node to the nose
                    if (Marks.TryGetValue(Hp.index, out var hm))
                        hm.RemoveAll(m => m.k == kH && m.style <= MkDW && m.s0 < Hi2(x0, sP) && m.s1 > Lo2(x0, sP));
                    // node to T: lanes on both sides of it, the lanes of two roads - the wide dotted line of a route split (MUTCD 3B.04)
                    if (sT > 3f && x0 < sT) AddMark(new PaintMark { style = MkDW, edge = Hp.index, s0 = Lo2(x0, sT), s1 = Hi2(x0, sT), k = kH, zone = -1, what = "fork gore: dotted to where the lanes part" });
                    if (x1 > sT) AddMark(new PaintMark { style = MkCH, edge = Hp.index, s0 = Lo2(Mathf.Max(sT, x0), Mathf.Min(sP, x1)), s1 = Hi2(Mathf.Max(sT, x0), Mathf.Min(sP, x1)), k = kH, zone = -1, what = "fork gore: host edge" });
                    float a0 = Mathf.Max(sT, x0), a1 = Mathf.Min(sE, x1);
                    if (a1 - a0 > 0.3f)
                    {
                        var ln = new JunctionMeasures.LineM { kind = JunctionMeasures.LkSolid, paintOnly = true };
                        for (float x = a0; x < a1; x += 2f) ln.st.Add(new Vector2(L(x), At(Be, x)));
                        ln.st.Add(new Vector2(L(a1), At(Be, a1))); if (up) ln.st.Reverse();
                        AddMark(new PaintMark { style = MkPick, edge = Hp.index, s0 = Lo2(a0, a1), s1 = Hi2(a0, a1), pick = ln, zone = -1, what = "fork gore: branch inner edge on the host" });
                    }
                    // chevrons between the two lines, on the host's pavement, points toward the traffic
                    float Lo(float x) => At(He, x) + side * 0.25f;                                                    // the host's line's far side
                    float Hi(float x) { float b = At(Be, x) - side * 0.25f, e = At(EdH, x) - side * 0.08f; return side > 0 ? Mathf.Min(b, e) : Mathf.Max(b, e); }
                    float hL = FgChevBarM * 1.41421356f;
                    var pieces = new List<Vector2[]>(16); var bps = new List<float>(64);
                    float yEnd = Mathf.Min(sP, x1) - 0.3f;
                    for (float y = Mathf.Max(sT + 2f, x0 + 0.3f); y < yEnd; y += FgChevStepM)
                    {
                        float w = side * (Hi(y) - Lo(y));
                        if (w < FgMinGoreM) { y -= FgChevStepM - 1f; continue; }       // not open yet: look a metre on
                        float half = 0.5f * w, c = 0.5f * (Lo(y) + Hi(y));
                        // points toward the traffic: at a split the bars trail away from the node, at a merge (up) toward it
                        float dy = up ? -1f : 1f, y1 = y + dy * half, y2 = y1 + dy * hL;
                        if (Mathf.Max(y1, y2) > yEnd || Mathf.Min(y1, y2) < Mathf.Max(sT + 0.3f, x0 + 0.3f)) { if (!up) break; continue; }
                        pieces.Add(new[] { new Vector2(c, L(y)), new Vector2(c, L(y + dy * hL)), new Vector2(Lo(y2), L(y2)), new Vector2(Lo(y1), L(y1)) });
                        pieces.Add(new[] { new Vector2(c, L(y)), new Vector2(c, L(y + dy * hL)), new Vector2(Hi(y2), L(y2)), new Vector2(Hi(y1), L(y1)) });
                        FgChevrons++;
                    }
                    if (pieces.Count > 0)
                    {
                        foreach (var pc in pieces) foreach (var v in pc) bps.Add(v.y);
                        bps.Sort();
                        var u = new List<float>(bps.Count);
                        foreach (float b in bps) if (u.Count == 0 || b - u[u.Count - 1] > 1e-3f) u.Add(b);
                        var tg = Hp.TangentAt(Mathf.Clamp(0.5f * (u[0] + u[u.Count - 1]), 0f, Hp.length));
                        AddMark(new PaintMark { style = MkGlyph, edge = Hp.index, s0 = u[0], s1 = u[u.Count - 1], pieces = pieces, bps = u.ToArray(), side = 0, zone = -1, what = "fork gore: chevrons",
                                                hdg = Mathf.Repeat(Mathf.Atan2(tg.x, tg.y) * Mathf.Rad2Deg, 360f) });
                    }
                }
                // ---- the branch's ribbons: its inner edge line white from where it carries it to the nose ----
                {
                    int i0 = Mathf.Clamp(Mathf.RoundToInt(sE), 0, cnt - 1), i1 = Mathf.Clamp(Mathf.RoundToInt(sP), 0, cnt - 1);
                    for (int pi = PB[i0]; pi <= PB[i1] && pi < bc.Count; pi++)
                    {
                        var Bp = bc[pi]; int kB = LineOfKind(LineModel.LayoutOf(Bp), kindB);
                        if (kB < 0) continue;
                        float q0 = pi == PB[i0] ? SB[i0] : 0f, q1 = pi == PB[i1] ? SB[i1] : Bp.length;
                        if (up) { q0 = pi == PB[i1] ? SB[i1] : 0f; q1 = pi == PB[i0] ? SB[i0] : Bp.length; }
                        if (q1 - q0 > 0.3f) AddMark(new PaintMark { style = MkCH, edge = Bp.index, s0 = q0, s1 = q1, k = kB, zone = -1, what = "fork gore: branch inner edge" });
                    }
                }
                FgPainted++; FgGoreM += sP - sT;
            }
            Debug.Log($"[City] fork gores (JUNCTION-1219): {FgSplits} splits of two non-ramp roads, {FgPainted} painted ({FgGoreM:0} m of gore, {FgChevrons} chevrons)");
        }
    }
}
