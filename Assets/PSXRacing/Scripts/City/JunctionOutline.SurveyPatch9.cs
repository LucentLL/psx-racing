using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROADSALL-37 (12-23), seen from the driver's seat at n1403 (the owner's own place) and n7842. Only where a survey patch
    /// stands (no plan staged: nothing here runs, the tiles are unchanged).
    ///
    /// 1. THE THROUGH ROAD'S LINES ARE ONE CURVE. The map's line has a corner at the node (20 degrees at n1403); its yellow and
    ///    its edge line were carried to the node straight from either side and met there in a corner, a hand apart. Now they
    ///    run on one curve from road to road (SpBend: tangent to both, as long as the bend needs and the pavement allows).
    ///    Where a road comes in at a flat angle, the edge line on that side is one curve too, from the through road's edge
    ///    line to that road's (the outer edge of the fork).
    /// 2. A SOLID LINE IS NOT CUT AWAY BY THE BROKEN ONE UNDER IT: before a stop line the lane lines are solid (the turn
    ///    lanes' marks). The patch cut the road's broken line in first, gaps and all, and what was left of the solid one was a
    ///    hair along its edge (n7842). A line a solid mark lies on is not carried there (SpLineAway), to the centimetre
    ///    (SpCarrySteps).
    /// 3. THE GRASS ROUND A PATCH AND THE GRASS BESIDE THE ROAD ARE ONE. Each stretch of the patch's edge laid its own strip
    ///    of verge square to itself with its own shoulder: at the road's end and at every bend two strips stood side by side
    ///    at two heights, a dark slab between them (n1403). Now neighbouring strips share their cross-section, and the last
    ///    one takes the road's own.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>PSX_CITY_SP_CURVE=0 / PSX_CITY_SP_SOLIDLINE=0 / PSX_CITY_SP_VERGE9=0: each as before (tools).</summary>
        public static bool SpCurveOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_CURVE") != "0";
        public static bool SpSolidLineOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_SOLIDLINE") != "0";
        public static bool SpVergeMateOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_VERGE9") != "0";

        // ------------------------------------------------------------------ 1. one curve
        /// <summary>From road a into road b: h metres on either side of the node, from a's section there to b's.</summary>
        sealed class SpBend { public int a, b; public float h; public Vector2 PA, PB, TA, TB; public bool aA, bA; public int edgeA = -1, edgeB = -1; }
        static SpBend spBendHost; static readonly List<SpBend> spBendSide = new List<SpBend>(2);
        static JunctionSurfaces.Built spBendJs; static Trims spBendTrims; static int spHost9a = -1, spHost9b = -1;
        static readonly Dictionary<long, float> spMeet9 = new Dictionary<long, float>();
        public static int SpBends, SpBendsShort, SpBendsRefused, SpForkEdges;
        const float SpBendMinDeg = 2.5f, SpBendMaxDeg = 60f, SpBendRadiusM = 150f, SpBendLeastM = 12f, SpBendShortM = 5f;

        /// <summary>The bend at u (0 on road a, 1 on road b) and its travel direction.</summary>
        static Vector2 SpBendAt(SpBend b, float u, out Vector2 dir)
        {
            float L = 2f * b.h, u2 = u * u, u3 = u2 * u;
            dir = ((6f * u2 - 6f * u) * b.PA + (3f * u2 - 4f * u + 1f) * L * b.TA + (-6f * u2 + 6f * u) * b.PB + (3f * u2 - 2f * u) * L * b.TB).normalized;
            return (2f * u3 - 3f * u2 + 1f) * b.PA + (u3 - 2f * u2 + u) * L * b.TA + (-2f * u3 + 3f * u2) * b.PB + (u3 - u2) * L * b.TB;
        }
        static Vector2 SpOut(CityMap.Edge e, int n) => e.a == n ? SpT(e, 0f) : -SpT(e, e.length);
        static bool SpBendSet(CityMap map, SpBend b, float h)
        {
            var A = map.edges[b.a]; var B = map.edges[b.b]; b.h = h; float sA = b.aA ? h : A.length - h, sB = b.bA ? h : B.length - h;
            if (h <= 0f || sA < 0f || sA > A.length || sB < 0f || sB > B.length) return false;
            b.PA = SpP(A, sA); b.TA = b.aA ? -SpT(A, sA) : SpT(A, sA); b.PB = SpP(B, sB); b.TB = b.bA ? SpT(B, sB) : -SpT(B, sB); return true;
        }
        /// <summary>The bend from road a to road b at node n; null: straight, too sharp, or no room on the pavement. lats: the lines
        /// to keep on the pavement (left of the travel, on a's section and on b's).</summary>
        static SpBend SpBendOf(CityMap map, JunctionSurfaces.Built js, int a, int b, int n, System.Func<SpBend, List<Vector2>> lats)
        {
            var A = map.edges[a]; var B = map.edges[b]; if (!js.rowOf.TryGetValue(a, out float ra) || !js.rowOf.TryGetValue(b, out float rb)) return null;
            float turn = Vector2.Angle(-SpOut(A, n), SpOut(B, n)); if (turn < SpBendMinDeg || turn > SpBendMaxDeg) return null;
            var bd = new SpBend { a = a, b = b, aA = A.a == n, bA = B.a == n };
            float room = Mathf.Min(ra, rb) - 0.05f, h = Mathf.Min(room, Mathf.Max(SpBendLeastM, 0.5f * turn * Mathf.Deg2Rad * SpBendRadiusM));
            for (bool first = true; h >= SpBendShortM; h *= 0.8f, first = false)
            {
                if (!SpBendSet(map, bd, h)) continue; bool fits = true; var L = lats(bd);
                for (int q = 1; q < 24 && fits; q++)
                {
                    float u = q / 24f; var c = SpBendAt(bd, u, out var d) - js.origin; var nl = new Vector2(-d.y, d.x);
                    foreach (var l in L)
                    {
                        var p = c + nl * (Mathf.Lerp(l.x, l.y, u) + (l.x + l.y > 0f ? 0.12f : -0.12f));
                        fits = JunctionOutline.InPoly(js.res.ringOuter, p); foreach (var hole in js.res.ringHoles) fits &= !JunctionOutline.InPoly(hole, p);
                        if (!fits) break;
                    }
                }
                if (fits) { if (!first) SpBendsShort++; return bd; }
            }
            SpBendsRefused++; return null;
        }
        static readonly List<LineModel.LineAt> sp9a = new List<LineModel.LineAt>(12), sp9b = new List<LineModel.LineAt>(12);
        /// <summary>The through road of this patch and its bends (once a patch).</summary>
        static void SpBendsFor(CityMap map, Trims trims, JunctionSurfaces.Built js)
        {
            if (ReferenceEquals(spBendJs, js) && ReferenceEquals(spBendTrims, trims)) return;
            spBendJs = js; spBendTrims = trims; spBendHost = null; spBendSide.Clear(); spMeet9.Clear(); spSwing.Clear(); spHost9a = spHost9b = -1; spAxis.Clear();
            if (SpUnhookOn && !js.slip && SpSplitEnd(map, js, out int uT, out int u1, out int u2)) { SpAxisFor(map, js, u1, uT); SpAxisFor(map, js, u2, uT); }
            if (!SpCurveOn || !SpOneLinesOn || trims.control == null || js.slip || !SpHostPair(map, trims, js, out int ha, out int hb)) return;
            var A = map.edges[ha]; var B = map.edges[hb]; int na = js.nodes.Contains(A.a) ? A.a : A.b, nb = js.nodes.Contains(B.a) ? B.a : B.b; if (na != nb) return;
            spHost9a = ha; spHost9b = hb;
            float At(CityMap.Edge e, bool eA, float h) => eA ? h : e.length - h;
            // the outermost painted lines of the pair, left of the travel, on a's section and on b's
            List<Vector2> Outer(SpBend bd)
            {
                var ea = map.edges[bd.a]; var eb = map.edges[bd.b]; SpRibbonLines(ea, At(ea, bd.aA, bd.h), sp9a); SpRibbonLines(eb, At(eb, bd.bA, bd.h), sp9b);
                float la = 0f, lb = 0f, ra = 0f, rb = 0f;
                foreach (var l in sp9a) { float x = bd.aA ? -l.lat : l.lat; la = Mathf.Max(la, x); ra = Mathf.Min(ra, x); }
                foreach (var l in sp9b) { float x = bd.bA ? l.lat : -l.lat; lb = Mathf.Max(lb, x); rb = Mathf.Min(rb, x); }
                return new List<Vector2> { new Vector2(la, lb), new Vector2(ra, rb) };
            }
            spBendHost = SpBendOf(map, js, ha, hb, na, Outer); if (spBendHost != null) SpBends++;
            // a road that comes in at a flat angle: the edge line on its side runs from the through road into it
            foreach (var arm in js.res.arms)
            {
                if (arm.id == ha || arm.id == hb) continue; var C = map.edges[arm.id]; if (C.a == C.b || C.link || IsJcl(C)) continue;
                int nc = js.nodes.Contains(C.a) ? C.a : C.b; if (nc != na) continue; var dc = OutDir(C, nc);
                bool fromA = Vector2.Dot(dc, OutDir(A, na)) < Vector2.Dot(dc, OutDir(B, nb)); var X = map.edges[fromA ? ha : hb]; var Y = map.edges[fromA ? hb : ha];
                var dx = OutDir(X, na); if (Vector2.Dot(dc, dx) > -0.72f) continue; var trv = -dx;
                // C leaves the through road on this side of its far arm; nothing else lies on that side of the way from X into C
                float turnC = Vector2.SignedAngle(trv, dc), turnY = Vector2.SignedAngle(trv, OutDir(Y, na)); if (Mathf.Abs(turnC - turnY) < 3f) continue; bool leftOut = turnC > turnY, free = true;
                foreach (var o in js.res.arms)
                {
                    if (o.id == ha || o.id == hb || o.id == arm.id) continue; var eo = map.edges[o.id]; int no = js.nodes.Contains(eo.a) ? eo.a : eo.b;
                    float to = Vector2.SignedAngle(trv, OutDir(eo, no)); if (leftOut ? to > turnC : to < turnC) free = false;
                }
                if (!free) continue;
                int kx = SpEdgeK(X, na, !leftOut), kc = SpEdgeK(C, nc, leftOut); if (kx < 0 || kc < 0) continue; if (SpOwnSideOn && SpYellowEdge(X, kx) != SpYellowEdge(C, kc)) continue;   // (a curbed half without a white edge line: its yellow one was taken for it, white ran into yellow, n10638)
                List<Vector2> One(SpBend bd)
                {
                    SpRibbonLines(X, At(X, bd.aA, bd.h), sp9a); SpRibbonLines(C, At(C, bd.bA, bd.h), sp9b); float u = float.NaN, v = float.NaN;
                    foreach (var l in sp9a) if (l.k == kx) u = bd.aA ? -l.lat : l.lat; foreach (var l in sp9b) if (l.k == kc) v = bd.bA ? l.lat : -l.lat;
                    return float.IsNaN(u) || float.IsNaN(v) ? new List<Vector2>() : new List<Vector2> { new Vector2(u, v) };
                }
                SpBend bs;
                if (Mathf.Abs(turnC) >= SpBendMinDeg) bs = SpBendOf(map, js, X.index, C.index, na, One);
                else
                {
                    bs = new SpBend { a = X.index, b = C.index, aA = X.a == na, bA = C.a == nc };
                    if (!js.rowOf.TryGetValue(X.index, out float r1) || !js.rowOf.TryGetValue(C.index, out float r2) || !SpBendSet(map, bs, Mathf.Min(r1, r2) - 0.05f)) bs = null;
                }
                if (bs == null) continue; bs.edgeA = kx; bs.edgeB = kc; spBendSide.Add(bs); SpForkEdges++;
            }
        }
        // A HALF THAT HOOKS INTO THE NODE (12-23, East 7th Street at n8878; about 40 divided ends, most of them uptown). The map draws the halves of a divided road square into the end
        // of the two-way road, up to 75 degrees within 6 m, and every line turned with them: a hook of white dashes, yellow lines across each other. Inside the patch a half's lines now
        // follow one easy curve from where the hook begins to the centre line, its yellow line on it. PSX_CITY_SP_UNHOOK=0: along the map's hook.
        static readonly bool SpUnhookOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_UNHOOK") != "0"; public static int SpUnhooked, SpUnhookedNot;
        sealed class SpAxis { public bool eA; public float h, off; public Vector2 P0, D0, P1, D1; }
        static readonly Dictionary<int, SpAxis> spAxis = new Dictionary<int, SpAxis>();
        /// <summary>How far a straightened half's lines lie beside the map's own at the node, left of the way out of it.</summary>
        static float SpOffAt(int e) => spAxis.Count > 0 && spAxis.TryGetValue(e, out var x) ? x.off : 0f;
        static Vector2 SpAxisAt(SpAxis x, float d, out Vector2 dir)
        {
            float t = Mathf.Clamp01(d / x.h), t2 = t * t, t3 = t2 * t, L = (x.P1 - x.P0).magnitude;
            dir = ((6f * t2 - 6f * t) * x.P0 + (3f * t2 - 4f * t + 1f) * L * x.D0 + (-6f * t2 + 6f * t) * x.P1 + (3f * t2 - 2f * t) * L * x.D1).normalized;
            return (2f * t3 - 3f * t2 + 1f) * x.P0 + (t3 - 2f * t2 + t) * L * x.D0 + (-2f * t3 + 3f * t2) * x.P1 + (t3 - t2) * L * x.D1;
        }
        /// <summary>A road's middle at s, and its direction (along the edge), for paint on the patch in hand.</summary>
        static Vector2 SpP(CityMap.Edge e, float s) { if (spAxis.Count > 0 && spAxis.TryGetValue(e.index, out var x)) { float d = x.eA ? s : e.length - s; if (d < x.h) return SpAxisAt(x, d, out _); } return e.PointAt(s); }
        static Vector2 SpT(CityMap.Edge e, float s) { if (spAxis.Count > 0 && spAxis.TryGetValue(e.index, out var x)) { float d = x.eA ? s : e.length - s; if (d < x.h) { SpAxisAt(x, d, out var o); return x.eA ? o : -o; } } return e.TangentAt(s); }
        static void SpAxisFor(CityMap map, JunctionSurfaces.Built js, int half, int two)
        {
            var e = map.edges[half]; var T = map.edges[two]; if (!js.rowOf.TryGetValue(half, out float row)) return; row = Mathf.Min(row, e.length); if (row < 6f) return;
            bool eA = js.nodes.Contains(e.a), tA = js.nodes.Contains(T.a); float At(float d) => eA ? d : e.length - d;
            Vector2 Out(float d) { var v = e.PointAt(At(Mathf.Min(e.length, d + 1f))) - e.PointAt(At(Mathf.Max(0f, d - 1f))); return v.sqrMagnitude > 1e-4f ? v.normalized : eA ? e.TangentAt(At(d)) : -e.TangentAt(At(d)); }
            // a hook: over 40 degrees within 10 m; it begins where the last bend tighter than 23 m radius does
            float h = 0f, most = 0f; for (float d = 0f; d <= row - 1f; d += 0.5f) { most = Mathf.Max(most, Vector2.Angle(Out(d), Out(Mathf.Min(row, d + 10f)))); if (d + 4f <= row && Vector2.Angle(Out(d), Out(d + 4f)) > 10f) h = d + 5f; } if (most < 40f || h <= 0f) return; h = Mathf.Min(h, row);
            var c = tA ? -T.TangentAt(0f) : T.TangentAt(T.length); if (Vector2.Dot(c, Out(h)) < 0.35f) { SpUnhookedNot++; return; }
            // its yellow line on the centre line at the node (no yellow line: its inner edge)
            float lat = float.NaN; LineModel.LinesAt(e, At(h), sp9c); foreach (var l in sp9c) if (SpYellowEdge(e, l.k)) lat = l.lat; if (float.IsNaN(lat)) { LineModel.Extents(e, At(h), out _, out float eP); lat = eP; }
            float mid = 0f; int ny = 0; var kt = LineModel.LayoutOf(T).kind; LineModel.LinesAt(T, tA ? 0f : T.length, sp9c); foreach (var l in sp9c) if (l.k < kt.Length && (kt[l.k] == LineModel.KYellow || kt[l.k] == LineModel.KYellowDash)) { float x9 = tA ? -l.lat : l.lat; if (ny == 0 || (eA ? x9 < mid : x9 > mid)) mid = x9; ny++; } if (tA) mid = -mid;   // (its own line of the pair, or of a turn lane's two: looking out of the two-way road the half that leaves is on the right)
            var ut = T.TangentAt(tA ? 0f : T.length); var M = T.PointAt(tA ? 0f : T.length) + new Vector2(-ut.y, ut.x) * mid; var te = eA ? c : -c; var x = new SpAxis { eA = eA, P0 = M - new Vector2(-te.y, te.x) * lat, D0 = c, off = (tA ? -mid : mid) - (eA ? lat : -lat) };
            for (int z = 0; z < 2; z++) { x.h = h; x.P1 = e.PointAt(At(h)); x.D1 = Out(h); float aside = Mathf.Abs(x.D1.x * (x.P0 - x.P1).y - x.D1.y * (x.P0 - x.P1).x); h = Mathf.Min(row, Mathf.Max(h, Mathf.Max(10f, 4f * aside))); }
            // on the pavement at least as well as the map's own
            LineModel.Extents(e, At(x.h), out float hM, out _); int own = 0, neu = 0, ownY = 0, neuY = 0;
            for (int q = 0; q < 12; q++) for (int z = 0; z < 2; z++) { float la = z == 0 ? lat - 0.2f : 0.3f - hM; float d = x.h * (q + 0.5f) / 12f; var p = SpAxisAt(x, d, out var o); var te2 = eA ? o : -o; if (In(p + new Vector2(-te2.y, te2.x) * la)) { neu++; if (z == 0) neuY++; } var o1 = Out(d); te2 = eA ? o1 : -o1; if (In(e.PointAt(At(d)) + new Vector2(-te2.y, te2.x) * la)) { own++; if (z == 0) ownY++; } }
            if (SpSwingTrace != null) SpSwingTrace.AppendLine($"unhook e{half}: {most:0} degrees, from {x.h:0.0} m of {row:0.0}, on the pavement {neu} of 24 (as the map draws it {own}), the yellow line {neuY} of 12 ({ownY})"); if ((neuY < ownY && neuY < 11) || (neu < own && neu < 17)) { SpUnhookedNot++; return; }   // (a white line's end off the pavement is left out by itself, SpKeepIn)
            spAxis[half] = x; SpUnhooked++;
            bool In(Vector2 p) { var g = p - js.origin; if (!JunctionOutline.InPoly(js.res.ringOuter, g)) return false; foreach (var hole in js.res.ringHoles) if (JunctionOutline.InPoly(hole, g)) return false; return true; }
        }
        /// <summary>The edge line a road's ribbon paints on its left / right, looking out of node n (-1: none).</summary>
        static int SpEdgeK(CityMap.Edge e, int n, bool left)
        {
            bool eA = e.a == n; SpRibbonLines(e, eA ? Mathf.Min(1f, e.length) : Mathf.Max(0f, e.length - 1f), sp9a); int res = -1; float best = 0f;
            foreach (var l in sp9a) { if (!SpIsEdgeLine(e, l.k)) continue; float x = eA ? l.lat : -l.lat; if ((x > 0f) == left && Mathf.Abs(x) > best) { best = Mathf.Abs(x); res = l.k; } }
            return res;
        }
        /// <summary>The fork's edge line of road e: it goes on to the node and into the other road (never broken over a mouth); null: another line.</summary>
        static SpBend SpForkOf(int e, int k) { if (k >= 0) foreach (var s in spBendSide) if ((s.a == e && s.edgeA == k) || (s.b == e && s.edgeB == k)) return s; return null; }
        /// <summary>The bend line k of road e follows (its own fork's edge line first), null: none.</summary>
        static SpBend SpBendFor(int e, int k) => SpForkOf(e, k) ?? (spBendHost != null && (spBendHost.a == e || spBendHost.b == e) ? spBendHost : null);
        static int SpPartner9(int e, int k)
        {
            var fk = SpForkOf(e, k); if (fk != null) return fk.a == e ? fk.b : fk.a;
            return e == spHost9a ? spHost9b : e == spHost9b ? spHost9a : -1;
        }

        /// <summary>How far line k of road e moves over (its own lateral) by the node, so it meets the same line of the road it runs on into: half
        /// way each. Edge line to edge line, the yellow pair as one, a lane line to the nearest within 1.2 m.</summary>
        static float SpMeet9(CityMap map, JunctionSurfaces.Built js, CityMap.Edge e, int k)
        {
            if (k < 0 || spHost9a < 0) return 0f; int other = SpPartner9(e.index, k); if (other < 0) return 0f; var fk = SpForkOf(e.index, k);
            long key = ((long)e.index << 8) | (uint)k; if (spMeet9.TryGetValue(key, out float got)) return got; float res = 0f;
            var o = map.edges[other]; bool eA = js.nodes.Contains(e.a), oA = js.nodes.Contains(o.a); var kind = LineModel.LayoutOf(e).kind; var ko = LineModel.LayoutOf(o).kind;
            SpRibbonLines(e, eA ? 0f : e.length, sp9a); SpRibbonLines(o, oA ? 0f : o.length, sp9b);
            bool Yel(byte x) => x == LineModel.KYellow || x == LineModel.KYellowDash;
            // both read left of the way out along e
            float offE = SpOffAt(e.index), offO = SpOffAt(o.index); float Le(LineModel.LineAt l) => (eA ? l.lat : -l.lat) + offE; float Lo(LineModel.LineAt l) => (oA ? -l.lat : l.lat) - offO;
            float own = float.NaN; foreach (var l in sp9a) if (l.k == k) own = Le(l);
            bool ye = SpSplitOn && fk == null && SpYellowEdge(e, k);
            if (!float.IsNaN(own) && k < kind.Length)
            {
                if (ye && !o.oneway)
                {
                    // (its own line of the pair: looking out of the two-way road the half that leaves is on the right)
                    if (SpOwnSideOn) { float most = float.NaN; float lim6 = SpSwingLim(js.rowOf.TryGetValue(e.index, out float r6) ? r6 : 0f); foreach (var l in sp9b) if (Yel(ko[l.k]) && Mathf.Abs(Lo(l) - own) < lim6 && (float.IsNaN(most) || (eA ? Lo(l) < most : Lo(l) > most))) { most = Lo(l); res = 2f * (most - own); } }
                    else { float near = 6f; foreach (var l in sp9b) if (Yel(ko[l.k]) && Mathf.Abs(Lo(l) - own) < near) { near = Mathf.Abs(Lo(l) - own); res = 2f * (Lo(l) - own); } }   // (a divided road's end: the half's yellow line goes to the centre line, which stays)
                }
                else if (Yel(kind[k]))
                {
                    float s0 = 0f, s1 = 0f; int n0 = 0, n1 = 0; foreach (var l in sp9a) if (Yel(kind[l.k])) { s0 += Le(l); n0++; } foreach (var l in sp9b) if (Yel(ko[l.k])) { s1 += Lo(l); n1++; }
                    if (n0 > 0 && n1 > 0) { float d = s1 / n1 - s0 / n0; if (Mathf.Abs(d) < 3f) res = d; }
                }
                else
                {
                    bool edge = SpIsEdgeLine(e, k); float best = edge ? 6f : 1.2f; int want = fk != null ? (fk.a == e.index ? fk.edgeB : fk.edgeA) : -1;
                    foreach (var l in sp9b)
                    {
                        if (want >= 0 ? l.k != want : SpIsEdgeLine(o, l.k) != edge || Yel(ko[l.k]) || (SpSplitOn && edge && SpYellowEdge(o, l.k) != ye)) continue; float x = Lo(l); if (edge && want < 0 && x * own <= 0f) continue;
                        if (Mathf.Abs(x - own) < best) { best = Mathf.Abs(x - own); res = x - own; }
                    }
                }
            }
            res *= 0.5f; if (!eA) res = -res; if (Mathf.Abs(res) < 0.004f) res = 0f; spMeet9[key] = res; return res;
        }
        /// <summary>Where line k of road e (its lateral lat at s; k -1: a mark of its own) lies on the patch, and the left normal of the edge there.</summary>
        static void SpLineAt9(CityMap map, JunctionSurfaces.Built js, CityMap.Edge e, float s, float lat, int k, out Vector2 p, out Vector2 lft)
        {
            bool eA = js.nodes.Contains(e.a); float d = eA ? s : e.length - s; float row = js.rowOf.TryGetValue(e.index, out float r) ? r : 0f;
            if (row > 0.1f) { float m = SpMeet9(map, js, e, k); if (m != 0f) lat += m * SpSm(1f - d / row); }
            var b = SpBendFor(e.index, k); var t = SpTanAt(e, s, row - d); lft = new Vector2(-t.y, t.x); p = SpP(e, s) + lft * lat; if (b == null || d >= b.h) return;
            bool isA = b.a == e.index; float u = isA ? 0.5f * (1f - d / b.h) : 0.5f * (1f + d / b.h); var c = SpBendAt(b, u, out var dir);
            // the edge's own direction there: with the travel or against it
            var ed = (isA ? !eA : eA) ? dir : -dir; lft = new Vector2(-ed.y, ed.x); p = c + lft * lat;
        }
        /// <summary>An arrow, a word on a road that bends: moved and turned with its lane.</summary>
        static void SpBendGlyphs(CityMap map, JunctionSurfaces.Built js, CityMap.Edge e, Vector3 origin, int from)
        {
            if (spBendHost == null || (spBendHost.a != e.index && spBendHost.b != e.index)) return; var o = new Vector2(origin.x, origin.z);
            for (int i = from; i < throughStrips.Count; i++)
            {
                var st = throughStrips[i]; if (st.c.Count < 2) continue; var m = Vector2.zero; foreach (var c in st.c) m += c; m = m / st.c.Count + o;
                CityElevation.ProjectOn(e, m, out float s); if (s <= 0.01f || s >= e.length - 0.01f) continue;
                var t = e.TangentAt(s); var l0 = new Vector2(-t.y, t.x); float lat = Vector2.Dot(m - e.PointAt(s), l0); SpLineAt9(map, js, e, s, lat, -1, out var p, out var l1);
                float cs = Vector2.Dot(l0, l1), sn = l0.x * l1.y - l0.y * l1.x; if ((p - m).sqrMagnitude < 1e-8f) continue;
                Vector2 Turn(Vector2 v) => new Vector2(v.x * cs - v.y * sn, v.x * sn + v.y * cs); float pad = 0f;
                for (int q = 0; q < st.c.Count; q++) { st.c[q] = p + Turn(st.c[q] + o - m) - o; st.n[q] = Turn(st.n[q]); pad = Mathf.Max(pad, st.half * Mathf.Max(1f, st.n[q].magnitude) + 0.01f); }
                st.x0 = st.z0 = float.MaxValue; st.x1 = st.z1 = float.MinValue;
                foreach (var c in st.c) { st.x0 = Mathf.Min(st.x0, c.x - pad); st.x1 = Mathf.Max(st.x1, c.x + pad); st.z0 = Mathf.Min(st.z0, c.y - pad); st.z1 = Mathf.Max(st.z1, c.y + pad); }
            }
        }

        // the fork's inner side: the through road's edge line there is dotted from the island's nose on until it meets the outer edge
        // line of the fork (the photo of n1403; MUTCD 3B.08), and the joining road's own inner line ends at the nose
        static MarkTally spMouthsFor; public static int SpMouthsTurned, SpForkDotLines;
        /// <summary>"The dotted mouth of e(n)" on a road that is in truth the one that joins (the other runs through): no dots, no line there.</summary>
        static void SpMouthMarks(CityMap map, Trims trims)
        {
            if (!SpCurveOn || !SpOneLinesOn || !MarksOn || trims == null || !SurveyPatchOn) return; EnsureMarks(map, trims); if (ReferenceEquals(spMouthsFor, MarkStats)) return; spMouthsFor = MarkStats;
            foreach (var js in JunctionSurfaces.All)
            {
                if (js.survey && js.Solved && SpSplitEnd(map, js, out int t9, out int h91, out int h92)) foreach (int e9 in new[] { t9, h91, h92 })
                {   // (a divided road's end on a patch: its lines meet, none is broken "over the mouth" of the other half: n2236)
                    var m9 = MarksOf(e9); if (m9 == null) continue; var E9 = map.edges[e9]; bool a9 = js.nodes.Contains(E9.a);
                    foreach (var mk in m9) if (mk.style == MkOff && mk.what != null && (mk.what == "mouth of e" + t9 || mk.what == "mouth of e" + h91 || mk.what == "mouth of e" + h92) && (a9 ? mk.s0 < 1f : mk.s1 > E9.length - 1f)) { mk.s0 = mk.s1 = a9 ? -9f : E9.length + 9f; SpSplitMouths++; }
                }
                if (!js.survey || !js.Solved || !SpHostPair(map, trims, js, out int ha, out int hb)) continue;
                foreach (var a in js.res.arms)
                {
                    if (a.id == ha || a.id == hb) continue; var ms = MarksOf(a.id); if (ms == null) continue;
                    foreach (var mk in ms) if (mk.style == MkDW && mk.what != null && (mk.what == "dotted mouth of e" + ha || mk.what == "dotted mouth of e" + hb)) { mk.style = MkOff; if (js.nodes.Contains(map.edges[a.id].a)) mk.s1 += 3f; else mk.s0 -= 3f; mk.what = "the inner line of a road that joins e" + ha; SpMouthsTurned++; }
                }
            }
        }
        /// <summary>The inner edge line of the through road at a fork (bs: from half X into the joining road): its layout index on the other half Y.</summary>
        static bool SpForkInner(CityMap map, JunctionSurfaces.Built js, SpBend bs, out int y, out int ky, out bool leftOut)
        {
            y = bs.a == spHost9a ? spHost9b : bs.a == spHost9b ? spHost9a : -1; ky = -1; leftOut = false; if (y < 0) return false; var X = map.edges[bs.a]; var Y = map.edges[y]; var C2 = map.edges[bs.b]; int n = bs.aA ? X.a : X.b;
            var trv = -OutDir(X, n); leftOut = Vector2.SignedAngle(trv, OutDir(C2, n)) > Vector2.SignedAngle(trv, OutDir(Y, n)); ky = SpEdgeK(Y, n, leftOut); return ky >= 0;
        }
        static void SpForkDots(CityMap map, JunctionSurfaces.Built js, Vector3 origin)
        {
            foreach (var bs in spBendSide)
            {
                if (!SpForkInner(map, js, bs, out int y, out int ky, out _)) continue; var X = map.edges[bs.a]; var Y = map.edges[y]; bool yA = js.nodes.Contains(Y.a); float ry = js.rowOf[y], rx = Mathf.Min(js.rowOf[bs.a], bs.h);
                float LatOf(CityMap.Edge e, int k, float s) { LineModel.LinesAt(e, s, sp9a); foreach (var l in sp9a) if (l.k == k) return l.lat; return float.NaN; }
                // left of the way from Y over the node into X, at the node: half way between the two edge lines
                float yN = LatOf(Y, ky, yA ? 0f : Y.length), xN = LatOf(X, bs.edgeA, bs.aA ? 0f : X.length); if (float.IsNaN(yN) || float.IsNaN(xN)) continue; float mid = 0.5f * ((yA ? -yN : yN) + (bs.aA ? xN : -xN));
                bool At(float d, out Vector2 p, out Vector2 dir)   // d: metres past the row of Y
                {
                    p = dir = default; bool onY = d < ry; var e = onY ? Y : X; bool eA = onY ? yA : bs.aA; float q = onY ? ry - d : d - ry; if (!onY && q > rx) return false; float s = eA ? q : e.length - q, l = LatOf(e, onY ? ky : bs.edgeA, s); if (float.IsNaN(l)) return false;
                    float w = onY == eA ? -l : l; w = Mathf.Lerp(w, mid, SpSm(1f - q / Mathf.Max(0.1f, onY ? ry : rx))); float el = onY == eA ? -w : w;
                    SpLineAt9(map, js, e, s, el, -1, out p, out var lft); var t = new Vector2(lft.y, -lft.x); dir = onY == eA ? -t : t;
                    if (!onY) { SpLineAt9(map, js, e, s, l, bs.edgeA, out var f, out _); if ((f - p).sqrMagnitude < 0.4f * 0.4f) return false; }
                    return true;
                }
                RsPaintU(Y, false, out int slot, out float uR, out float uL); bool any = false;
                for (float d = 0f; d < ry + rx; d += 3.6576f)
                {
                    if (!At(d + 0.9144f, out var pe, out _)) { if (d > ry) break; continue; } if (!At(d, out var p0, out var d0)) { if (d > ry) break; continue; }
                    bool fits = true; foreach (var p in new[] { p0, pe }) { fits &= JunctionOutline.InPoly(js.res.ringOuter, p - js.origin); foreach (var hole in js.res.ringHoles) fits &= !JunctionOutline.InPoly(hole, p - js.origin); } if (!fits) continue;
                    if (!At(d + 0.4572f, out var pm, out var dm)) continue; At(d + 0.9144f, out _, out var de);
                    var st = throughPool.Count > 0 ? throughPool.Pop() : new ThroughStrip(); st.armA = y; st.armB = -4; st.half = DWHalf; st.slot = slot; st.uR = uR; st.uL = uL; st.x0 = st.z0 = float.MaxValue; st.x1 = st.z1 = float.MinValue;
                    for (int q = 0; q < 3; q++)
                    {
                        var p = (q == 0 ? p0 : q == 1 ? pm : pe) - new Vector2(origin.x, origin.z); var dr = q == 0 ? d0 : q == 1 ? dm : de; st.c.Add(p); st.n.Add(new Vector2(-dr.y, dr.x)); st.v.Add(0f); if (q > 0) st.paint.Add(true);
                        st.x0 = Mathf.Min(st.x0, p.x - DWHalf); st.x1 = Mathf.Max(st.x1, p.x + DWHalf); st.z0 = Mathf.Min(st.z0, p.y - DWHalf); st.z1 = Mathf.Max(st.z1, p.y + DWHalf);
                    }
                    throughStrips.Add(st); any = true;
                }
                if (any) SpForkDotLines++;
            }
        }

        // ------------------------------------------------------------------ 2. a line's steps
        static readonly List<float> spSteps = new List<float>(64);
        /// <summary>The stations a line is carried at from s0 to s1 (shares of the way): every half metre, and where a mark on it begins and ends.</summary>
        static readonly bool SpStubOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_STUB") != "0"; public static int SpStubs;
        /// <summary>A dash of a broken line that something cut to under half its length goes whole (a 0.9 m stump alone in the road, n8656). Not the one that
        /// goes on from the ribbon at the row, nor one that goes on into the road opposite at the node.</summary>
        static void SpNoStub(ThroughStrip st, bool on)
        {
            int m = st.paint.Count;
            for (int i = 0; i < m;)
            {
                if (!st.paint[i]) { i++; continue; } int j = i; float len = 0f; while (j < m && st.paint[j]) { len += (st.c[j + 1] - st.c[j]).magnitude; j++; }
                if (len < 1.5f && i > 0 && !(j == m && on)) { for (int q = i; q < j; q++) st.paint[q] = false; SpStubs++; }
                i = j;
            }
        }
        static List<float> SpCarrySteps(CityMap.Edge e, int k, float s0, float s1)
        {
            spSteps.Clear(); float len = Mathf.Abs(s1 - s0); int n = Mathf.Max(1, Mathf.CeilToInt(len / 0.5f)); for (int q = 0; q <= n; q++) spSteps.Add(q / (float)n);
            var ms = SpSolidLineOn && MarksOn ? MarksOf(e.index) : null; if (ms == null || len < 0.1f) return spSteps;
            foreach (var mk in ms)
            {
                if (!(mk.k == k && (mk.style == MkLS || mk.style == MkYS || mk.style == MkCH || mk.style == MkOff)) && !(mk.k < 0 && mk.style == MkOff)) continue;
                for (int z = 0; z < 2; z++)
                {
                    float f = ((z == 0 ? mk.s0 : mk.s1) - s0) / (s1 - s0); if (f * len <= 0.01f || (1f - f) * len <= 0.01f) continue;
                    bool have = false; foreach (float g in spSteps) have |= Mathf.Abs(g - f) * len < 0.01f; if (!have) spSteps.Add(f);
                }
            }
            spSteps.Sort(); return spSteps;
        }

        // ------------------------------------------------------------------ a line that changes its place at one station
        /// <summary>A line whose lateral jumps at a station (a pocket or a lane of the plan begins there) ends on one side and goes on at the other: the way
        /// across was painted too, a hair a lane long (n8106, n663) or, over half a metre, a slanting hook. PSX_CITY_SP_JUMP=0: as before.</summary>
        public static readonly bool SpJumpOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_JUMP") != "0"; public static int SpJumps, SpRibbonJumps;
        static void SpNoJump(ThroughStrip st)
        {
            if (!SpJumpOn) return;
            for (int q = 0; q + 1 < st.c.Count && q < st.paint.Count; q++)
            {
                if (!st.paint[q]) continue; var d = st.c[q + 1] - st.c[q]; var n = st.n[q].normalized; float over = Mathf.Abs(Vector2.Dot(d, n)), on = Mathf.Abs(d.x * n.y - d.y * n.x);
                if (over > 0.1f && over > 1.5f * on) { st.paint[q] = false; SpJumps++; }
            }
        }
        static bool SpRibbonJump(float sA, float sB, float latA, float latB)
        {
            if (!SpJumpOn || !SurveyPatchOn) return false; float d = Mathf.Abs(latA - latB); if (d <= 0.1f || d <= 1.5f * Mathf.Abs(sA - sB)) return false; SpRibbonJumps++; return true;
        }

        /// <summary>PSX_CITY_SP_SPLIT=0: a divided road's end gets a dotted mouth between its two halves again (MouthMarks).</summary>
        public static readonly bool SpSplitOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_SPLIT") != "0"; public static int SpSplitMouths;

        static bool SpYellowEdge(CityMap.Edge e, int k) => e.oneway && LineModel.LayoutOf(e).kind[k] == LineModel.KEdgeP;
        static float SpMeetCentre(CityMap.Edge o, bool oA, List<LineModel.LineAt> ol, float outE, bool eA)
        {
            var lay = LineModel.LayoutOf(o); float best = float.NaN;
            foreach (var q in ol) { byte k = lay.kind[q.k]; if (k != LineModel.KYellow && k != LineModel.KYellowDash) continue; float oo = -(oA ? q.lat : -q.lat); if (float.IsNaN(best) || Mathf.Abs(oo - outE) < Mathf.Abs(best - outE)) best = oo; }
            if (float.IsNaN(best) || Mathf.Abs(best - outE) < 0.03f || Mathf.Abs(best - outE) > 6f) return 0f; return eA ? best - outE : outE - best;
        }
        /// <summary>A DIVIDED ROAD'S END (n2236): one two-way arm t and the road's two one-way halves, in and out, on the same node. The lines of all three run to the
        /// node: the halves' yellow ones to the two-way road's centre line, each white one to the white one on its side; nothing is broken over a "side road's
        /// mouth" there. PSX_CITY_SP_SPLIT=0: a through road and a side road, as before.</summary>
        /// <summary>A road's way out of node n past a hook at its end (from 8 to 25 m).</summary>
        static Vector2 SpFarDir(CityMap.Edge e, int n) { bool eA = e.a == n; float d0 = Mathf.Min(8f, 0.4f * e.length), d1 = Mathf.Min(25f, e.length); return (e.PointAt(eA ? d1 : e.length - d1) - e.PointAt(eA ? d0 : e.length - d0)).normalized; }
        static bool SpSplitEnd(CityMap map, JunctionSurfaces.Built js, out int t, out int h1, out int h2)
        {
            t = h1 = h2 = -1; if (!SpSplitOn || !SpOneLinesOn) return false; var arms = js.res.arms;
            foreach (var a in arms)
            {
                var T = map.edges[a.id]; if (T.oneway || T.link || T.a == T.b || RoadKey(T.name).Length == 0) continue; int n = js.nodes.Contains(T.a) ? T.a : T.b; var dt = OutDir(T, n); int into = -1, away = -1;
                foreach (var b in arms) { var H = map.edges[b.id]; if (!H.oneway || H.link || (H.a != n && H.b != n) || RoadKey(H.name) != RoadKey(T.name) || (Vector2.Dot(OutDir(H, n), dt) > -0.5f && !(SpUnhookOn && Vector2.Dot(SpFarDir(H, n), SpFarDir(T, n)) < -0.7f))) continue; if (H.b == n) into = into < 0 ? b.id : -2; else away = away < 0 ? b.id : -2; }
                if (into < 0 || away < 0) continue; t = a.id; h1 = into; h2 = away; return true;
            }
            return false;
        }
        // A CORNER IS A CURVE (12-23, n7842 from the seat: the gutter round the corner ran in three straight pieces). The county's outline is a polygon that stands up to 10 cm
        // off the kerb: its corners lie on the curve, its chords do not. The curve is laid back through them: at a point between two chords of like length the circle's tangent,
        // where a long straight meets a short chord the straight's own, a corner of 40 degrees or more stays a corner. Pieces short enough to lie within 5 mm of the curve.
        // Solver only (it is in the patch plan). PSX_CITY_SP_ROUND=0: the polygon.
        static readonly bool SpRoundOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_ROUND") != "0"; public static int SpRounded; const float SpRoundM = 0.005f, SpRoundDeg = 40f;
        static List<Vector2> SpRound(List<Vector2> S, bool closed)
        {
            if (!SpRoundOn || S.Count < 3) return S; var P = new List<Vector2>(S);
            // the points a chord stands in for within 2 cm go first (the stations along an arm lie on the polygon's own chords)
            if (!closed)
            {
                var keep = new bool[P.Count]; keep[0] = keep[P.Count - 1] = true; var st = new Stack<(int, int)>(); st.Push((0, P.Count - 1));
                while (st.Count > 0) { var (a, b) = st.Pop(); if (b - a < 2) continue; var ab = P[b] - P[a]; float l = ab.magnitude, best = 0.02f; int bi = -1; for (int i = a + 1; i < b; i++) { float d = l < 1e-4f ? (P[i] - P[a]).magnitude : Mathf.Max(Mathf.Abs(SpCross(ab, P[i] - P[a])) / l, Mathf.Max(-Vector2.Dot(P[i] - P[a], ab) / l, Vector2.Dot(P[i] - P[b], ab) / l)); if (d > best) { best = d; bi = i; } } if (bi < 0) continue; keep[bi] = true; st.Push((a, bi)); st.Push((bi, b)); }
                var Q = new List<Vector2>(); for (int i = 0; i < P.Count; i++) if (keep[i]) Q.Add(P[i]); P = Q;
            }
            int n = P.Count; if (n < 3) return P; int segs = closed ? n : n - 1; var u = new Vector2[segs]; var len = new float[segs]; for (int i = 0; i < segs; i++) { u[i] = P[(i + 1) % n] - P[i]; len[i] = u[i].magnitude; if (len[i] < 1e-3f) return S; u[i] /= len[i]; }
            // the tangent at each point; none at a corner
            var T = new Vector2[n]; for (int i = 0; i < n; i++) { if (!closed && (i == 0 || i == n - 1)) continue; int a = (i + segs - 1) % segs, b = i % segs; if (Vector2.Dot(u[a], u[b]) < Mathf.Cos(SpRoundDeg * Mathf.Deg2Rad)) continue; T[i] = len[a] > 2.2f * len[b] && len[a] > 4f ? u[a] : len[b] > 2.2f * len[a] && len[b] > 4f ? u[b] : (u[a] * len[b] + u[b] * len[a]).normalized; }
            var R = new List<Vector2>(n * 3); bool any = false;
            for (int i = 0; i < segs; i++)
            {
                R.Add(P[i]); var p = P[i]; var q = P[(i + 1) % n]; Vector2 t0 = T[i], t1 = T[(i + 1) % n]; if (t0 == default) t0 = u[i]; if (t1 == default) t1 = u[i];
                float th0 = Vector2.Angle(t0, u[i]) * Mathf.Deg2Rad, th1 = Vector2.Angle(t1, u[i]) * Mathf.Deg2Rad, sag = len[i] * Mathf.Max(th0, th1) * 0.25f; if (sag <= SpRoundM) continue; int k = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(sag / SpRoundM)), 2, Mathf.Max(2, Mathf.FloorToInt(len[i] / 0.35f)));
                any = true; for (int z = 1; z < k; z++) { float t = z / (float)k, t2 = t * t, t3 = t2 * t; R.Add((2f * t3 - 3f * t2 + 1f) * p + (t3 - 2f * t2 + t) * len[i] * t0 + (3f * t2 - 2f * t3) * q + (t3 - t2) * len[i] * t1); }
            }
            if (!closed) R.Add(P[n - 1]); if (any) SpRounded++; return R;
        }

        // AN EDGE LINE STAYS ON THE PAVEMENT (12-23): where the surveyed edge comes in across the road's own edge line the line was cut along that edge, a tail
        // thinning out over 1 to 4 m (15 of the 34 places with thin lines). It moves in with the edge, up to 1.2 m, and is not painted where that is not enough.
        // Not beside the rows and the open chord of a shared pair: the pavement goes on there. PSX_CITY_SP_KEEPIN=0: cut as before.
        static readonly bool SpKeepInOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_KEEPIN") != "0"; public static int SpKeptIn, SpKeptOff;
        static bool SpKeepIn(JunctionSurfaces.Built js, ref Vector2 p, float half)
        {
            if (!SpKeepInOn || js.res.ringOuter == null) return true; var rr = js.res; var q = p - js.origin; float best = float.MaxValue; Vector2 at = default; bool inOuter = JunctionOutline.InPoly(rr.ringOuter, q), good = inOuter;
            bool End(Vector2 a, Vector2[] l) { foreach (var x in l) if ((x - a).sqrMagnitude < 1e-6f) return true; return false; }
            for (int z = -1; z < rr.ringHoles.Count; z++)
            {
                var g = z < 0 ? rr.ringOuter : rr.ringHoles[z]; if (z >= 0 && JunctionOutline.InPoly(g, q)) good = false;
                for (int i = 0, j = g.Count - 1; i < g.Count; j = i++)
                {
                    var a = g[j]; var ab = g[i] - a; float l2 = ab.sqrMagnitude; if (l2 < 1e-8f) continue; float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / l2); var n = a + ab * t; float d = (n - q).sqrMagnitude; if (d >= best) continue;
                    if (z < 0 && ((End(a, rr.rowR) && End(g[i], rr.rowL)) || (End(a, rr.rowL) && End(g[i], rr.rowR)))) continue;   // a row, the chord of a shared pair
                    best = d; at = n;
                }
            }
            if (best > 9f) return true; best = Mathf.Sqrt(best); float need = half + 0.08f - (good ? best : -best); if (need <= 0f) return true; if (need > 1.2f || best < 1e-4f) { SpKeptOff++; return need <= 1.2f; }
            p += (good ? q - at : at - q) / best * need; SpKeptIn++; return true;
        }

        // A slip road leaves or joins at 10 to 25 degrees: at the node its ribbon lies across the whole of the road it joins, and the far edge line was broken there too, for 2 to 5 m
        // (30 of the new gaps in the yellow lines). It is broken on the side the slip is on. PSX_CITY_SP_AWAY=0: on both.
        internal static readonly bool SpAwayOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_AWAY") != "0"; public static int SpAwayThrough;
        /// <summary>On which side of road 'self' (a to b: +1 left, -1 right) does arm 'other' leave the junction? 0: on neither.</summary>
        static int SpJoinSide(CityMap map, JunctionSurfaces.Built js, int self, int other)
        {
            var e = map.edges[self]; var o = map.edges[other]; bool oA = js.nodes.Contains(o.a); var q = o.PointAt(oA ? Mathf.Min(15f, o.length) : Mathf.Max(0f, o.length - 15f)); bool eA = js.nodes.Contains(e.a); float s = eA ? 0f : e.length; var t = e.TangentAt(s); float lat = Vector2.Dot(q - e.PointAt(s), new Vector2(-t.y, t.x)); return lat > 1f ? 1 : lat < -1f ? -1 : 0;
        }

        /// <summary>Is a line on this side of one-way road e (lateral lat) the far line where a slip leaves or joins it at node n: the road runs straight on into another and every other road there is on the other side?</summary>
        static bool SpFarLine(CityMap map, CityMap.Edge e, int n, float lat)
        {
            if (!SpAwayOn || !e.oneway || e.a == e.b) return false; CityMap.Edge on = null; float best = -0.8f; var de = OutDir(e, n);
            foreach (int fi in map.nodeEdges[n]) { var f = map.edges[fi]; if (f.index == e.index || !f.oneway || f.a == f.b || (f.a == n) == (e.a == n)) continue; float d = Vector2.Dot(OutDir(f, n), de) - (RoadKey(f.name).Length > 0 && RoadKey(f.name) == RoadKey(e.name) ? 0.2f : 0f); if (d < best) { best = d; on = f; } }
            if (on == null) return false; bool eA = e.a == n; var t = e.TangentAt(eA ? 0f : e.length); var lf = new Vector2(-t.y, t.x); var p0 = map.nodes[n]; int others = 0;
            float L(CityMap.Edge f) => Vector2.Dot(f.PointAt(f.a == n ? Mathf.Min(15f, f.length) : Mathf.Max(0f, f.length - 15f)) - p0, lf);
            foreach (int fi in map.nodeEdges[n])
            {
                var f = map.edges[fi]; if (f.index == e.index || f.index == on.index) continue; if (!f.link || f.a == f.b) return false; others++;
                var rf = Vector2.Dot(OutDir(f, n), OutDir(on, n)) > 0f ? on : e; float d = L(f) - L(rf); if (Mathf.Abs(d) < 0.8f || d * lat > 0f) return false;
            }
            return others > 0;
        }

        /// <summary>Is there pavement of the node's patch at a place (a node without a patch: always true)? A crosswalk's bar is no bar on a median's grass (n7762).</summary>
        internal static bool SpPavedAt(CityMap map, int node, int half, int twin, Vector3 w)
        {
            if (!SpAwayOn || !SurveyPatchOn) return true; var b = JunctionSurfaces.AtNode(node); if (b == null || !b.survey || !b.Solved || b.res == null || b.res.ringOuter == null) return true;
            var p = new Vector2(w.x, w.z) - b.origin; if (JunctionOutline.InPoly(b.res.ringOuter, p)) { foreach (var h in b.res.ringHoles) if (JunctionOutline.InPoly(h, p)) return false; return true; }
            // outside it, before the rows of the two halves: the open wedge to the median's nose
            foreach (int ei in new[] { half, twin }) { var e = map.edges[ei]; if (!b.rowOf.TryGetValue(ei, out float row)) return true; CityElevation.ProjectOn(e, new Vector2(w.x, w.z), out float s); if ((b.nodes.Contains(e.a) ? s : e.length - s) > row + 0.5f) return true; } return false;
        }

        /// <summary>Does strip B take up where strip A ends (within 0.4 m, in its direction)? One line in two strips: a hand's overlap at the joint is no crossing (n8986, n10448: 2 to 5 m of the yellow line missing).</summary>
        static bool SpRunsOn(ThroughStrip A, ThroughStrip B)
        {
            if (!SpAwayOn || A.c.Count < 2 || B.c.Count < 2) return false; int a = A.c.Count - 1, b = B.c.Count - 1; var p = A.c[a]; var da = (p - A.c[a - 1]).normalized;
            if ((B.c[0] - p).sqrMagnitude < 0.16f && Vector2.Dot((B.c[1] - B.c[0]).normalized, da) > 0.94f) return true; return (B.c[b] - p).sqrMagnitude < 0.16f && Vector2.Dot((B.c[b - 1] - B.c[b]).normalized, da) > 0.94f;
        }

        // A DIVIDED ROAD'S END WITHOUT A PATCH (12-23; 33 places): one half runs on from the two-way road, the other is a branch clipped onto it, and its yellow line began
        // where the branch comes out, 1.5 to 4 m off the end of the pair. A curve from the pair's line on its side to there, painted on the ribbons it crosses. PSX_CITY_SP_SPLITMARK=0: none.
        static readonly bool SpSplitMarkOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_SPLITMARK") != "0"; public static int SpSplitMarks; const int SpSplitZone = -9;
        static void SplitLineMarks(CityMap map, Trims t)
        {
            SpSplitMarks = YcNodes = 0; if (!SurveyPatchOn || !SpOwnSideOn || !SpSplitMarkOn || t.mitre == null) return; var ls = new List<LineModel.LineAt>(12);
            for (int n = 0; n < map.nodes.Length; n++)
            {
                var at = map.nodeEdges[n]; if (at == null || at.Count != 3 || !t.mitre[n] || CpPatched(map, n) || IslandLineAt(map, n)) continue; CityMap.Edge T = null, O = null, I = null;
                foreach (int ei in at) { var x = map.edges[ei]; if (x.a == x.b || x.link || x.roundabout) break; if (!x.oneway) T = x; else if (x.a == n) O = x; else I = x; }
                if (T == null || O == null || I == null) continue; var L = t.BranchAt(O, n) >= 0 ? O : t.BranchAt(I, n) >= 0 ? I : null; if (L == null) continue; var H = L == O ? I : O; bool eA = L == O, tA = T.a == n; if (LineModel.LrYellowSteps(map, n, T, L, H)) { SpYellowStep(n, T, L, H); continue; } if (YcHalfOpen(map, n, T, L, H)) { SpSplitMarks++; continue; }
                int k = LineOfKind(LineModel.LayoutOf(L), LineModel.KEdgeP); if (k < 0 || !SpYellowEdge(L, k)) continue;
                bool In(CityMap.Edge x, Vector2 q, out float s, out float lat) { CityElevation.ProjectOn(x, q, out s); var u = x.TangentAt(s); var d = q - x.PointAt(s); lat = d.x * -u.y + d.y * u.x; if (s < 0.02f || s > x.length - 0.02f) return false; LineModel.Extents(x, s, out float eM, out float eP); return lat < eP + 0.02f && lat > -eM - 0.02f; }
                // where the branch's own line comes out from under the through road
                float dV = -1f; Vector2 P1 = default, D1 = default; for (float d = 0.25f; d < Mathf.Min(25f, L.length - 1f); d += 0.25f) { if (!SpHalfAt(L, k, eA, d, out P1, out D1)) break; if (!In(H, P1, out _, out _) && !In(T, P1, out _, out _)) { dV = d; break; } }
                if (dV < 0.5f && !(LineModel.YellowCurveOn && dV > 0f)) continue;
                // the pair's line on its side
                var c = -OutDir(T, n); var side = eA ? new Vector2(c.y, -c.x) : new Vector2(-c.y, c.x); float sT = tA ? 0f : T.length, most = float.MinValue; int kM = -1, yM = 0; float latM = 0f; var uT = T.TangentAt(sT); var lT = new Vector2(-uT.y, uT.x); var kt = LineModel.LayoutOf(T).kind; Vector2 M = default;
                LineModel.LinesAt(T, sT, ls); foreach (var l in ls) { if (l.k >= kt.Length || (kt[l.k] != LineModel.KYellow && kt[l.k] != LineModel.KYellowDash)) continue; var q = T.PointAt(sT) + lT * l.lat; float v = Vector2.Dot(q, side); yM++; if (v > most) { most = v; M = q; kM = l.k; latM = l.lat; } }
                if (dV < 0.5f) { if (kM >= 0) YcNode(map, t, n, T, L, H, k, kM, null, 0f); continue; }   // (LANES 12-24) seen from the node on
                // (12-23) from as far back on the pair, and to as far out on the half's line, as it needs to turn easily: a kink of 20 to 26 degrees at n10511, n7605, n2122
                float back = 0f, land = dV; if (most != float.MinValue && kM >= 0)
                {
                    float bestK = float.MaxValue; var M0 = M; var P0 = P1; var d0 = D1; var c0 = c;
                    foreach (float ld in new[] { dV, dV + 1.5f, dV + 3f, dV + 5f }) foreach (float bk in new[] { 0f, 3f, 6f, 9f, 12f })
                    {
                        if (ld > L.length - 1.5f || bk > T.length - 3f || !SpHalfAt(L, k, eA, ld, out var p1, out var o1)) continue; float sB = tA ? bk : T.length - bk, lB = latM; bool has = bk == 0f; if (bk > 0f) { LineModel.LinesAt(T, sB, ls); foreach (var l in ls) if (l.k == kM) { lB = l.lat; has = true; } } if (!has) continue;
                        var uB = T.TangentAt(sB); var m1 = T.PointAt(sB) + new Vector2(-uB.y, uB.x) * lB; var cB = tA ? -uB : uB; float Lb = (p1 - m1).magnitude, tight = 0f, stray = 0f; if (Lb < 0.3f || Vector2.Dot(p1 - m1, cB) < 0.3f) continue; Vector2 last = cB; float run = 0f;
                        for (int i = 1; i <= 20; i++) { float x = i / 20f, x2 = x * x; var dr = ((6f * x2 - 6f * x) * m1 + (3f * x2 - 4f * x + 1f) * Lb * cB + (6f * x - 6f * x2) * p1 + (3f * x2 - 2f * x) * Lb * o1); run = dr.magnitude / 20f; dr = dr.normalized; tight = Mathf.Max(tight, Vector2.Angle(last, dr) / Mathf.Max(0.2f, run)); last = dr; }
                        // the way it cuts inside the half's own line lies towards the median: a hand's breadth at most
                        for (float d = dV; d < ld; d += 0.5f) { if (!SpHalfAt(L, k, eA, d, out var q, out _)) continue; float near = float.MaxValue; for (int i = 0; i <= 20; i++) { float x = i / 20f, x2 = x * x, x3 = x2 * x; near = Mathf.Min(near, ((2f * x3 - 3f * x2 + 1f) * m1 + (x3 - 2f * x2 + x) * Lb * cB + (3f * x2 - 2f * x3) * p1 + (x3 - x2) * Lb * o1 - q).magnitude); } stray = Mathf.Max(stray, near); }
                        float cost = Mathf.Max(tight, 3f) + 0.04f * (bk + 2f * (ld - dV)) + (stray > 0.35f ? 20f : 0f); if (cost < bestK) { bestK = cost; back = bk; land = ld; M0 = m1; P0 = p1; d0 = o1; c0 = cB; }
                    }
                    M = M0; P1 = P0; D1 = d0; c = c0;
                }
                var w = P1 - M; float Lc = w.magnitude; if (most == float.MinValue || Lc < 0.3f || Lc > 30f || Vector2.Dot(w, c) < 0.3f || Vector2.Dot(D1, c) < 0.5f) continue;
                float half = LineModel.LayoutOf(L).half; int seg = Mathf.Max(2, Mathf.CeilToInt(Lc / 0.4f)); var byE = new Dictionary<CityMap.Edge, List<Vector2[]>>(); var way = new List<Vector2>(seg + 24);
                for (int i = 0; i <= seg; i++) { float x = i / (float)seg, x2 = x * x, x3 = x2 * x; way.Add((2f * x3 - 3f * x2 + 1f) * M + (x3 - 2f * x2 + x) * Lc * c + (3f * x2 - 2f * x3) * P1 + (x3 - x2) * Lc * D1); }
                // ...and on along the branch's own line as far as its ribbon draws it: from the first section whose whole edge is clear of the through road (sections stand up to 4 m apart)
                float roomL = L.length - 1f; if (LineModel.PatchLinesOn) { float rw = YcRoom(map, L, eA ? L.b : L.a); if (rw < roomL && rw > land + 0.6f) roomL = rw; }   // (LANES 12-24) as far as the row of the patch beyond: that one draws the line itself (n17261: 0.7 m beside it)
                float dC = land; for (float d = land; d < Mathf.Min(dV + 14f, roomL); d += 0.25f) { dC = d; float s = eA ? d : L.length - d; LineModel.Extents(L, s, out _, out float eP); var u = L.TangentAt(s); var q = L.PointAt(s) + new Vector2(-u.y, u.x) * eP; if (!In(H, q, out _, out _) && !In(T, q, out _, out _)) break; }
                for (float d = land + 0.5f; d < Mathf.Min(dC + 4.25f, roomL); d += 0.5f) if (SpHalfAt(L, k, eA, d, out var q, out _)) way.Add(q);
                if (roomL != L.length - 1f && dC + 4.25f >= roomL && SpHalfAt(L, k, eA, roomL, out var qR, out _)) way.Add(qR);
                if (YcNode(map, t, n, T, L, H, k, kM, way, back)) { SpSplitMarks++; continue; }
                for (int i = 0; i + 1 < way.Count; i++)
                {
                    var a = way[i]; var b = way[i + 1]; var mid = 0.5f * (a + b);
                    foreach (var x in new[] { L, H, T })
                    {
                        CityElevation.ProjectOn(x, mid, out float s);
                        // (12-23) each point at its own place along the ribbon, both sides of the line cut there: with corners a centimetre apart whole rows of the ribbon went without paint (gaps of 20 to 40 cm, n10511)
                        Vector2 F(Vector2 q) { CityElevation.ProjectOn(x, q, out float s1); var u1 = x.TangentAt(s1); var r1 = q - x.PointAt(s1); return new Vector2(r1.x * -u1.y + r1.y * u1.x, s1 + (s1 < 0.02f || s1 > x.length - 0.02f ? Vector2.Dot(r1, u1) : 0f)); }
                        var fa = F(a); var fb = F(b); float ds = fb.y - fa.y, len = (b - a).magnitude; if (Mathf.Abs(ds) < 0.02f) continue; var hw = new Vector2(half * Mathf.Clamp(len / Mathf.Abs(ds), 1f, 2f), 0f); var pc = new[] { fa - hw, fa + hw, fb + hw, fb - hw }; float lo = Mathf.Min(Mathf.Min(pc[0].y, pc[1].y), Mathf.Min(pc[2].y, pc[3].y)), hi = Mathf.Max(Mathf.Max(pc[0].y, pc[1].y), Mathf.Max(pc[2].y, pc[3].y)); if (hi < 0.01f || lo > x.length - 0.01f) continue;
                        LineModel.Extents(x, s, out float eM, out float eP); if (0.5f * (pc[0].x + pc[2].x) > eP + 0.2f || 0.5f * (pc[0].x + pc[2].x) < -eM - 0.2f) continue;
                        if (!byE.TryGetValue(x, out var pl)) byE[x] = pl = new List<Vector2[]>(); pl.Add(pc);
                    }
                }
                foreach (var kv in byE)
                {
                    var bp = new List<float>(); foreach (var pc in kv.Value) foreach (var v in pc) bp.Add(Mathf.Clamp(v.y, 0f, kv.Key.length)); bp.Sort(); var uq = new List<float>(bp.Count); foreach (float v in bp) if (uq.Count == 0 || v - uq[uq.Count - 1] > 0.02f) uq.Add(v); if (uq.Count < 2) continue;
                    if (kv.Key == L) { float dE = Mathf.Min(dC + 4.25f, roomL); AddMark(new PaintMark { style = MkOff, edge = L.index, s0 = eA ? 0f : L.length - dE, s1 = eA ? dE : L.length, k = k, what = "split: drawn by the curve" }); }
                    if (kv.Key == T && back > 0.1f && yM > 1) AddMark(new PaintMark { style = MkOff, edge = T.index, s0 = tA ? 0f : T.length - back, s1 = tA ? back : T.length, k = kM, what = "split: drawn by the curve" });
                    AddMark(new PaintMark { style = MkGlyph, edge = kv.Key.index, s0 = uq[0], s1 = uq[uq.Count - 1], pieces = kv.Value, bps = uq.ToArray(), side = 0, zone = SpSplitZone, what = "split: the half's yellow line", yellow = true });
                }
                SpSplitMarks++;
            }
        }

        // AN OUTLINE THAT CROSSES ITSELF IN A SMALL LOOP (20 junctions kept the old builder for it, n8106's loop is 9 cm wide): the loop goes, the point where it crosses stays.
        // PSX_CITY_SP_UNLOOP=0: such a junction keeps the old builder.
        static readonly bool SpUnloopOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_UNLOOP") != "0"; public static int SpLoops;
        static void SpUnloop(List<Vector2> o, JunctionOutline.Result res)
        {
            if (!SpUnloopOn) return; bool Row(Vector2 p) { for (int i = 0; i < res.rowR.Length; i++) if ((res.rowR[i] - p).sqrMagnitude < 1e-6f || (res.rowL[i] - p).sqrMagnitude < 1e-6f) return true; return false; }
            for (int turn = 0; turn < 12; turn++)
            {
                int n = o.Count; if (n < 8) return; int ci = -1, cj = -1; Vector2 X = default;
                for (int i = 0; i < n && ci < 0; i++) for (int j = i + 2; j < n; j++) { if (i == 0 && j == n - 1) continue; if (!JunctionOutline.SegXStrict(o[i], o[i + 1], o[j], o[(j + 1) % n])) continue; var u = o[i + 1] - o[i]; var v = o[(j + 1) % n] - o[j]; float den = SpCross(u, v); if (Mathf.Abs(den) < 1e-9f) continue; X = o[i] + u * (SpCross(o[j] - o[i], v) / den); ci = i; cj = j; break; }
                if (ci < 0) return;
                // the loop i+1 .. j, or the way round the other side: the smaller one, without a row in it
                bool Small(int from, int cnt) { if (cnt < 1 || cnt > n - 4) return false; float per = 0f, area = 0f; var prev = X; for (int q = 0; q < cnt; q++) { var p = o[(from + q) % n]; if (Row(p)) return false; per += (p - prev).magnitude; area += SpCross(prev - X, p - X); prev = p; } per += (X - prev).magnitude; return per < 14f && Mathf.Abs(area) * 0.5f < 2.5f; }
                int c1 = cj - ci, c2 = n - c1; int from9, cnt9; if (Small(ci + 1, c1)) { from9 = ci + 1; cnt9 = c1; } else if (Small((cj + 1) % n, c2)) { from9 = (cj + 1) % n; cnt9 = c2; } else return;
                var r = new List<Vector2>(n); for (int q = cnt9; q < n; q++) r.Add(o[(from9 + q) % n]); r.Add(X); o.Clear(); o.AddRange(r); SpLoops++;
            }
        }

        // THE SPLIT'S YELLOW LINES LEAVE THE CENTRE LINE ALONG IT (12-23; 205 of the 337 new corners the seat census counted). Each half's inner line ran to the centre
        // line at the half's own angle, up to 35 degrees: a kink on either side of the nose. It now leaves the centre line in the centre line's direction and
        // swings to its own place by the row (a cubic: place and direction right at both ends), as far as the pavement there allows. PSX_CITY_SP_SPLITCURVE=0: straight to the point.
        public static readonly bool SpSplitCurveOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_SPLITCURVE") != "0"; public static int SpSplitCurves, SpSplitCurvesCut;
        public static System.Text.StringBuilder SpSwingTrace;   // (tools)
        static readonly bool SpOwnSideOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_OWNSIDE") != "0"; public static int SpPinched;
        /// <summary>A half's white lane line nearer than 1.5 m to its own yellow one, where the two halves still run together: no lane there, no line.</summary>
        static bool SpPinch(CityMap map, JunctionSurfaces.Built js, CityMap.Edge e, int two, float s, Vector2 p, Vector2 lft, bool nine)
        {
            if (!SpOwnSideOn) return false; var kind = LineModel.LayoutOf(e).kind;
            for (int k = 0; k < kind.Length; k++)
            {
                if (!SpYellowEdge(e, k)) continue; Vector2 py; if (nine) { float lat = float.NaN; LineModel.LinesAt(e, s, sp9c); foreach (var l in sp9c) if (l.k == k) lat = l.lat; if (float.IsNaN(lat)) continue; SpLineAt9(map, js, e, s, lat, k, out py, out _); }
                else if (!SpSplitLine(map, js, e, k, two, s, out py, out _)) continue;
                if (Vector2.Dot(py - p, lft) < 1.5f) { SpPinched++; return true; }
            }
            return false;
        }
        sealed class SpSwing { public bool ok, back, only, none; public Vector2 V, W, P0, D0, P1, D1; public float row, cut, to; public int kT = -1; }
        static readonly Dictionary<long, SpSwing> spSwing = new Dictionary<long, SpSwing>(); static readonly List<LineModel.LineAt> sp9c = new List<LineModel.LineAt>(12);
        /// <summary>A road's direction for a line drawn beside it: over 1.5 m each way, less where the ribbon begins (room). The map's own direction changes
        /// at once at each of its points, and a line three metres aside stepped there, a small tooth every few metres (n8656, n8734).</summary>
        static readonly bool SpTanOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_TAN") != "0";
        static Vector2 SpTanAt(CityMap.Edge e, float s, float room)
        {
            if (spAxis.Count > 0 && spAxis.TryGetValue(e.index, out var x) && (x.eA ? s : e.length - s) < x.h) return SpT(e, s); float h = Mathf.Min(1.5f, room); if (!SpTanOn || h < 0.05f) return e.TangentAt(s); var d = e.PointAt(Mathf.Min(e.length, s + h)) - e.PointAt(Mathf.Max(0f, s - h)); return d.sqrMagnitude > 1e-4f ? d.normalized : e.TangentAt(s);
        }
        static bool SpHalfAt(CityMap.Edge e, int k, bool eA, float d, out Vector2 p, out Vector2 o, float room = 1.5f)
        {
            float s = eA ? d : e.length - d; var t = SpTanAt(e, s, room); o = eA ? t : -t; p = default; LineModel.LinesAt(e, s, sp9c); foreach (var l in sp9c) if (l.k == k) { p = SpP(e, s) + new Vector2(-t.y, t.x) * l.lat; return true; } return false;
        }
        /// <summary>How far aside a half's yellow line may lie from the centre line at the node and still swing over to it: 6 m, more where the row
        /// leaves the length for it (three lanes on a half, n14183: 6.1 m, the line stood in the road beside the pair and stopped).</summary>
        static readonly bool SpFarSwingOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_FARSWING") != "0"; public static int SpFarSwings;
        static float SpSwingLim(float row) => Mathf.Clamp(0.45f * row, 6f, 10f);
        static SpSwing SpSwingOf(CityMap map, JunctionSurfaces.Built js, CityMap.Edge e, int k, int two)
        {
            long key = ((long)e.index << 8) | (uint)k; if (spSwing.TryGetValue(key, out var w)) return w; w = new SpSwing(); spSwing[key] = w; bool eA = js.nodes.Contains(e.a); w.row = js.rowOf.TryGetValue(e.index, out float r) ? Mathf.Min(r, e.length) : 0f;
            if (w.row < 3f || !SpHalfAt(e, k, eA, 0f, out var p0, out var o0)) return w;
            // the centre line of the two-way road as it is drawn at the node, and its direction on into the halves
            var T = map.edges[two]; bool tA = js.nodes.Contains(T.a); var kt = LineModel.LayoutOf(T).kind; float lim6 = SpSwingLim(w.row), lim9 = SpFarSwingOn && SpOwnSideOn ? 13f : lim6, best = lim9, most9 = float.MinValue; Vector2 M = default, c = default; var ls = new List<LineModel.LineAt>(12); SpRibbonLines(T, tA ? 0f : T.length, ls); float far = Mathf.Min(1f, T.length);
            foreach (var l in ls)
            {
                if (l.k >= kt.Length || (kt[l.k] != LineModel.KYellow && kt[l.k] != LineModel.KYellowDash)) continue; Vector2 a, b; bool bent = spBendHost != null && (spBendHost.a == two || spBendHost.b == two);
                float sa = tA ? 0f : T.length, sb = tA ? far : T.length - far; if (bent) { SpLineAt9(map, js, T, sa, l.lat, l.k, out a, out _); SpLineAt9(map, js, T, sb, l.lat, l.k, out b, out _); } else { var u = T.TangentAt(sa); a = T.PointAt(sa) + new Vector2(-u.y, u.x) * l.lat; u = T.TangentAt(sb); b = T.PointAt(sb) + new Vector2(-u.y, u.x) * l.lat; }
                float m = (a - p0).magnitude; if ((a - b).sqrMagnitude <= 1e-4f) continue;
                // the pair's line on its own side: looking out of the two-way road the half that leaves is on the right (both took the nearer one: the other ended in the road, and the one they shared kinked)
                if (SpOwnSideOn) { if (m >= lim9) continue; var cc = (a - b).normalized; float v9 = Vector2.Dot(a - p0, eA ? new Vector2(cc.y, -cc.x) : new Vector2(-cc.y, cc.x)); if (v9 > most9) { most9 = v9; best = m; M = a; c = cc; } } else
                if (m < best) { best = m; M = a; c = (a - b).normalized; }
            }
            if (SpSwingTrace != null) SpSwingTrace.AppendLine($"e{e.index} k{k} row {w.row:0.0} to the centre line {best:0.00} m, cos {Vector2.Dot(c, o0):0.00}"); if (best >= lim9 || Vector2.Dot(c, o0) < 0.05f) return w;
            // (12-23) further over than the half's own row can take (n17237: 8 m aside, 13.5 m of row; the line ended in a hook with 6 m of nothing before the half's own): one arc from further back on the two-way road, or none
            if (best >= lim6) { SpSwingBack(map, js, e, k, eA, T, tA, kt, ls, M, c, o0, w); w.ok = w.back; if (w.ok) { SpSplitCurves++; SpFarSwings++; } return w; }
            w.V = M - p0; var full = c - o0;   // (the gore lies left of the travel: left of the way out for the half that leaves, right of it for the other)
            int most = -1; float take = 0f;
            for (int z = 0; z < 4; z++)
            {
                w.W = full * (1f - z / 3f); int inside = 0; for (int q = 1; q <= 12; q++) { float d = w.row * q / 13f; if (!SpSwingAt(e, k, eA, w, d, out var p, out var dr)) continue; var g = p + new Vector2(-dr.y, dr.x) * (eA ? 0.2f : -0.2f) - js.origin; bool good = JunctionOutline.InPoly(js.res.ringOuter, g); foreach (var hole in js.res.ringHoles) good &= !JunctionOutline.InPoly(hole, g); if (good) inside++; }
                if (inside > most) { most = inside; take = 1f - z / 3f; } if (inside == 12) break;
            }
            w.W = full * take; w.ok = true; SpSplitCurves++; if (take < 0.99f) SpSplitCurvesCut++; if (SpSwingTrace != null) SpSwingTrace.AppendLine($"   inside {most} of 12, turned by {take:0.00}");
            if (take < 0.99f && Vector2.Dot(c, o0) < 0.985f) SpSwingBack(map, js, e, k, eA, T, tA, kt, ls, M, c, o0, w);
            // (12-23) a third of the swung line off the pavement: a hook and then nothing for 6 m (n17237, n10571). Rather none of it: the pair ends at the node, the half's line begins at the row
            if (SpFarSwingOn && !w.back && most < 9) { w.ok = false; w.none = true; } return w;
        }
        /// <summary>Does the half's own line, not swung, keep clear of the pavement's edge there? Where it does not (the line runs hard by its median) a swung line that does not either is no worse
        /// (n14183: 5 of 16 places, and the line kept a corner of 32 degrees).</summary>
        static bool SpPlainIn(JunctionSurfaces.Built js, CityMap.Edge e, int k, bool eA, float d, float row, bool both)
        {
            if (!SpHalfAt(e, k, eA, d, out var p, out var o, row - d)) return true; var n = new Vector2(-o.y, o.x) * (both ? 0.15f : eA ? 0.2f : -0.2f); if (!Good(p + n)) return false; return !both || Good(p - n);
            bool Good(Vector2 q) { var g = q - js.origin; if (!JunctionOutline.InPoly(js.res.ringOuter, g)) return false; foreach (var hole in js.res.ringHoles) if (JunctionOutline.InPoly(hole, g)) return false; return true; }
        }
        // The gore begins at the node itself, so there is no room to swing on the half: the line leaves the centre line further back, on the two-way road (its own
        // line of the pair ends there), and goes over in one arc to the half's line at the row, inside the corner.
        public static int SpSplitBacks;
        static void SpSwingBack(CityMap map, JunctionSurfaces.Built js, CityMap.Edge e, int k, bool eA, CityMap.Edge T, bool tA, byte[] kt, List<LineModel.LineAt> ls, Vector2 M, Vector2 c, Vector2 o0, SpSwing w)
        {
            float rowT = js.rowOf.TryGetValue(T.index, out float rt) ? Mathf.Min(rt, T.length) : 0f; if (rowT < 2f || !SpHalfAt(e, k, eA, w.row, out var p1, out var d1, 0f)) return; bool bent = spBendHost != null && (spBendHost.a == T.index || spBendHost.b == T.index);
            Vector2 On(int kk, float lat0, float d) { float s = tA ? d : T.length - d, lat = lat0; LineModel.LinesAt(T, s, sp9c); foreach (var l in sp9c) if (l.k == kk) lat = l.lat; if (bent) { SpLineAt9(map, js, T, s, lat, kk, out var a, out _); return a; } var u = T.TangentAt(s); return T.PointAt(s) + new Vector2(-u.y, u.x) * lat; }
            // its own line of the pair: the one on the side the half turns off to
            float turn = c.x * o0.y - c.y * o0.x; var nrm = SpOwnSideOn ? (eA ? new Vector2(c.y, -c.x) : new Vector2(-c.y, c.x)) : new Vector2(-c.y, c.x) * Mathf.Sign(turn); int kk0 = -1, yellows = 0; float lt0 = 0f, side = float.MinValue; var at = new List<(int k, float lat, Vector2 p)>(4);
            foreach (var l in ls) if (l.k < kt.Length && (kt[l.k] == LineModel.KYellow || kt[l.k] == LineModel.KYellowDash)) { yellows++; at.Add((l.k, l.lat, On(l.k, l.lat, 0f))); }
            foreach (var q in at) if ((q.p - M).magnitude < 0.5f && Vector2.Dot(q.p, nrm) > side) { side = Vector2.Dot(q.p, nrm); kk0 = q.k; lt0 = q.lat; }
            if (kk0 < 0) return; float full = Mathf.Min(rowT - 0.3f, w.row), best = -1f, bTo = w.row; int top = -1; Vector2 bP = default, bD = default, bP1 = p1, bD1 = d1;
            // (a half that turns off and bends back again before its row, n14183: 32 degrees at the node, and one arc to the row cut over the grass between the halves: the arc ends on the half's line nearer by)
            for (int zf = 0; zf < 3 && top < 16; zf++)
            for (int z = 0; z < 4; z++)
            {
                w.to = w.row * (1f - 0.25f * zf); if (zf > 0) { if (w.to < 6f || !SpHalfAt(e, k, eA, w.to, out p1, out d1)) break; }
                float L = full * (1f - 0.25f * z); if (L < 1.5f) break; w.P0 = On(kk0, lt0, L); w.D0 = (On(kk0, lt0, Mathf.Max(0f, L - 0.5f)) - w.P0).normalized; w.P1 = p1; w.D1 = d1; w.back = true; int inside = 0;
                for (int q = 1; q <= 16; q++) { SpSwingAt(e, k, eA, w, w.to * q / 17f, out var p, out var dr); var n2 = new Vector2(-dr.y, dr.x) * 0.15f; bool good = true; foreach (var g0 in new[] { p + n2, p - n2 }) { var g = g0 - js.origin; good &= JunctionOutline.InPoly(js.res.ringOuter, g); foreach (var hole in js.res.ringHoles) good &= !JunctionOutline.InPoly(hole, g); } if (good || !SpPlainIn(js, e, k, eA, w.to * q / 17f, w.row, true)) inside++; else if (SpSwingTrace != null) SpSwingTrace.Append($"      L {L:0.0} out at {q}: {p.x - js.origin.x:0.0},{p.y - js.origin.y:0.0}"); }
                if (inside > top) { top = inside; best = L; bP = w.P0; bD = w.D0; bP1 = p1; bD1 = d1; bTo = w.to; } if (inside == 16) break;
            }
            w.back = top >= 14; if (SpSwingTrace != null) SpSwingTrace.AppendLine($"   from {best:0.0} m back on e{T.index} k{kk0} to {bTo:0.0} m: inside {top} of 16"); if (!w.back) return; w.P0 = bP; w.D0 = bD; w.P1 = bP1; w.D1 = bD1; w.to = bTo; w.cut = best; w.only = yellows < 2; w.kT = kk0; SpSplitBacks++;
        }
        /// <summary>How far from the node line k of the two-way road ends because a half's line has left it there (0: it runs to the node).</summary>
        static float SpSwingCut(CityMap map, JunctionSurfaces.Built js, int two, int k, int h1, int h2)
        {
            if (!SpSplitCurveOn) return 0f;
            foreach (int h in new[] { h1, h2 }) { if (h == spHost9a || h == spHost9b) continue; var e = map.edges[h]; var kind = LineModel.LayoutOf(e).kind; for (int q = 0; q < kind.Length; q++) if (SpYellowEdge(e, q)) { bool has = false; bool eA = js.nodes.Contains(e.a); LineModel.LinesAt(e, eA ? 0f : e.length, sp9c); foreach (var l in sp9c) has |= l.k == q; if (!has) continue; var w = SpSwingOf(map, js, e, q, two); if (w.back && !w.only && w.kT == k) return w.cut; } }
            return 0f;
        }
        static bool SpSwingAt(CityMap.Edge e, int k, bool eA, SpSwing w, float d, out Vector2 p, out Vector2 dir)
        {
            if (w.back)
            {
                if (d >= w.to && w.to < w.row) { bool on = SpHalfAt(e, k, eA, d, out p, out dir, w.row - d); return on; }
                float t = Mathf.Clamp01(d / w.to), t2 = t * t, t3 = t2 * t, Lc = (w.P1 - w.P0).magnitude; p = (2f * t3 - 3f * t2 + 1f) * w.P0 + (t3 - 2f * t2 + t) * Lc * w.D0 + (-2f * t3 + 3f * t2) * w.P1 + (t3 - t2) * Lc * w.D1;
                dir = ((6f * t2 - 6f * t) * w.P0 + (3f * t2 - 4f * t + 1f) * Lc * w.D0 + (-6f * t2 + 6f * t) * w.P1 + (3f * t2 - 2f * t) * Lc * w.D1).normalized; return true;
            }
            dir = default; if (!SpHalfAt(e, k, eA, d, out p, out var o, w.row - d)) return false; float u = Mathf.Clamp01(d / w.row), v = 1f - u; p += w.V * (v * v * (1f + 2f * u)) + w.W * (w.row * u * v * v); dir = o + w.V * (-6f * u * v / w.row) + w.W * (v * (1f - 3f * u)); dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : o; return true;
        }
        /// <summary>The half's yellow line is not drawn in the patch: it has no way over to the centre line.</summary>
        static bool SpSplitNone(CityMap map, JunctionSurfaces.Built js, CityMap.Edge e, int k, int two) => SpSplitCurveOn && SpYellowEdge(e, k) && SpSwingOf(map, js, e, k, two).none;
        /// <summary>The place of a half's yellow line in the patch of a divided road's end; false: not such a line.</summary>
        static bool SpSplitLine(CityMap map, JunctionSurfaces.Built js, CityMap.Edge e, int k, int two, float s, out Vector2 p, out Vector2 lft)
        {
            p = lft = default; if (!SpSplitCurveOn || !SpYellowEdge(e, k)) return false; var w = SpSwingOf(map, js, e, k, two); if (!w.ok) return false; bool eA = js.nodes.Contains(e.a); float d = eA ? s : e.length - s; if (d > w.row + 0.01f || !SpSwingAt(e, k, eA, w, d, out p, out var dir)) return false;
            if (!eA) dir = -dir; lft = new Vector2(-dir.y, dir.x); return true;
        }

        /// <summary>Which arm's line does line l of arm id meet at a divided road's end? -1: none.</summary>
        static int SpSplitOther(CityMap map, JunctionSurfaces.Built js, int id, LineModel.LineAt l, int t, int h1, int h2)
        {
            if (id == h1 || id == h2) return t; if (id != t) return -1; var T = map.edges[t]; bool tA = js.nodes.Contains(T.a); int n = tA ? T.a : T.b;
            // the white line on the side of the way into the node: looking at the node, the half that leaves is on the right
            bool left = tA ? l.lat < 0f : l.lat > 0f; return left ? h1 : h2;
        }

        /// <summary>PSX_CITY_SP_WALKON=0: a sidewalk ends at every node a ramp or another street without one touches (Wendover at n3514: a pinch in the walk every
        /// time). It runs on where its street goes straight on with a walk on the same side; the pavement of the joining road still stops it (WalkClear, WalkOnPavement).</summary>
        public static readonly bool SpWalkOnOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_WALKON") != "0"; public static int SpWalksOn;
        static bool SpWalkRunsOn(CityMap map, CityMap.Edge e, int node, int side)
        {
            if (!SpWalkOnOn || !SurveyPatchOn) return false; var d = OutDir(e, node); CityMap.Edge on = null; float best = -0.94f;
            foreach (int ai in map.nodeEdges[node]) { var o = map.edges[ai]; if (o.index == e.index || o.a == o.b || o.link || o.oneway != e.oneway) continue; float c = Vector2.Dot(OutDir(o, node), d); if (c < best) { best = c; on = o; } }
            if (on == null || !WalkSide(map, on, (e.b == node) == (on.a == node) ? side : -side)) return false; SpWalksOn++; return true;
        }

        // ------------------------------------------------------------------ no sidewalk in a median
        /// <summary>HasTwin asks for the same NAME: where a divided road changes it (North Wendover to Eastway, West to East W.T. Harris) or carries none, its
        /// two halves were strangers and got a sidewalk each on the median's side. A one-way street of like class the other way within 35 m on the left, on at
        /// least two of three places along the piece, is the other half. PSX_CITY_SP_INNERWALK=0: by the name alone.</summary>
        public static readonly bool SpInnerWalkOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_INNERWALK") != "0"; public static int SpInnerWalks;
        static bool SpAnyTwin(CityMap map, CityMap.Edge e)
        {
            if (!SpInnerWalkOn || !SurveyPatchOn || !e.oneway || e.link || e.length < 1f) return false; int got = 0;
            for (int k = 0; k < 3; k++)
            {
                float s = e.length * (0.2f + 0.3f * k); var p = e.PointAt(s); var t = e.TangentAt(s); var left = new Vector2(-t.y, t.x); walkTwinSegs.Clear(); map.EdgeSegsInRect(p - Vector2.one * 35f, p + Vector2.one * 35f, walkTwinSegs); bool hit = false;
                foreach (int packed in walkTwinSegs)
                {
                    var o = map.edges[packed >> 12]; if (o.index == e.index || !o.oneway || o.link || Mathf.Abs(o.cls - e.cls) > 1) continue; int seg = packed & 0xFFF; if (seg + 1 >= o.pts.Length) continue;
                    Vector2 a = o.pts[seg], b = o.pts[seg + 1], ab = b - a; float l2 = ab.sqrMagnitude; if (l2 < 1e-4f) continue; float u = Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2); var q = a + ab * u - p; float lat = Vector2.Dot(q, left);
                    if (lat > 1f && lat < 35f && Mathf.Abs(Vector2.Dot(q, t)) < 6f && Vector2.Dot(ab / Mathf.Sqrt(l2), t) < -0.8f) { hit = true; break; }
                }
                if (hit) got++;
            }
            if (got >= 2) SpInnerWalks++; return got >= 2;
        }

        // ------------------------------------------------------------------ the driver's eyes (pictures only)
        /// <summary>The driver's eyes at a node: in the right-hand lane of every road that comes in, so many metres before the stop line (none: before the
        /// mouth of the junction), 1.2 m up, looking down the road. Over the joints of a road the way back goes on along it. Named by where the car comes from.</summary>
        public static List<(string name, Vector3 eye, Vector3 look)> SpDriverEyes(CityMap map, Trims trims, int n, float[] backs, int most)
        {
            var res = new List<(string, Vector3, Vector3)>(); var used = new HashSet<string>(); var rule = trims.control ?? trims; JunctionSurfaces.Built js = null; foreach (var b in JunctionSurfaces.All) if (b.Solved && b.survey && b.nodes.Contains(n)) js = b;
            var arms = new List<int>(map.nodeEdges[n]); arms.Sort((x, y) => map.edges[y].HalfMax.CompareTo(map.edges[x].HalfMax)); int k = 0;
            foreach (int ei in arms)
            {
                var e0 = map.edges[ei]; if (e0.a == e0.b || k >= most || (e0.oneway && e0.a == n) || IsJcl(e0)) continue; float bar = SpStopBarAt(map, rule, e0, n); if (bar < 0f) bar = js != null && js.rowOf.TryGetValue(ei, out float rw) ? rw : rule.TrimAt(e0, n);
                // the way back
                var way = new List<(CityMap.Edge e, bool atA)>(); { var e = e0; int at = n; float len = 0f; while (way.Count < 12) { way.Add((e, e.a == at)); len += e.length; if (len > 160f) break; int m = e.a == at ? e.b : e.a; CityMap.Edge nx = null; float best = -0.8f; foreach (int q in map.nodeEdges[m]) { var f = map.edges[q]; if (f == e || f.a == f.b || (f.oneway && f.b != m)) continue; float dt = Vector2.Dot(OutDir(e, m), OutDir(f, m)); if (dt < best) { best = dt; nx = f; } } if (nx == null) break; at = m; e = nx; } }
                bool Pos(float d, float lane, out Vector2 p, out float y, out Vector2 inb)
                {
                    if (d < 0f) { inb = -OutDir(e0, n); p = map.nodes[n] - inb * d + new Vector2(inb.y, -inb.x) * lane; y = e0.YAt(e0.a == n ? 0f : e0.length); return true; }
                    foreach (var (e, atA) in way) { if (d <= e.length) { float s = atA ? d : e.length - d; var t = e.TangentAt(s); inb = atA ? -t : t; p = e.PointAt(s) + new Vector2(inb.y, -inb.x) * lane; y = e.YAt(s); return true; } d -= e.length; } p = inb = default; y = 0f; return false;
                }
                float Lane(float d)
                {
                    foreach (var (e, atA) in way)
                    {
                        if (d > e.length) { d -= e.length; continue; } float s = atA ? d : e.length - d; LineModel.Extents(e, s, out float eM, out float eP); LineModel.LinesAt(e, s, sp9a); var rs = new List<float>(); foreach (var l in sp9a) rs.Add(atA ? l.lat : -l.lat);
                        rs.Sort(); float edge = (atA ? eP : eM) - 0.3f; if (rs.Count > 0 && rs[rs.Count - 1] > edge - 1.6f) { edge = rs[rs.Count - 1]; rs.RemoveAt(rs.Count - 1); } float inner = rs.Count > 0 ? rs[rs.Count - 1] : -(atA ? eM : eP); return edge - inner > 4.4f ? edge - 1.8f : 0.5f * (edge + inner);
                    }
                    return 1.8f;
                }
                var dirIn = OutDir(e0, n); string from = new[] { "E", "NE", "N", "NW", "W", "SW", "S", "SE" }[(Mathf.RoundToInt(Mathf.Atan2(dirIn.y, dirIn.x) * Mathf.Rad2Deg / 45f) + 8) % 8]; if (!used.Add(from)) from += "b"; used.Add(from);
                foreach (float back in backs) { float d = bar + back, lane = Lane(d); if (!Pos(d, lane, out var pe, out float ye, out _) || !Pos(d - 32f, lane, out var pl, out float yl, out _)) continue; res.Add(($"{from}{back:0}", new Vector3(pe.x, ye + 1.2f, pe.y), new Vector3(pl.x, yl + 0.3f, pl.y))); }
                k++;
            }
            return res;
        }

        // ------------------------------------------------------------------ 3. one verge
        /// <summary>The verge along a run of the patch's edge with no kerb (from arm ia's left corner round to arm ib's right one).</summary>
        static bool SpVergeRun(CityMap map, Trims trims, TileMeshes tm, JunctionSurfaces.Built js, List<Vector2> cp, List<float> cy)
        {
            if (!SpVergeMateOn) return false; var r = js.res; int ia = -1, ib = -1;
            for (int i = 0; i < r.rowR.Length; i++) { if ((r.rowL[i] - cp[0]).sqrMagnitude < 1e-6f) ia = i; if ((r.rowR[i] - cp[cp.Count - 1]).sqrMagnitude < 1e-6f) ib = i; }
            var kp = RsThin(cp, cy); int m = kp.Count; if (m < 2) return false; var o = tm.origin;
            var P = new List<Vector3>(m); var N = new List<Vector2>(m); var L = new List<float>(m) { 0f };
            for (int k = 0; k < m; k++) { var p = cp[kp[k]]; P.Add(new Vector3(p.x + js.origin.x - o.x, cy[kp[k]], p.y + js.origin.y - o.z)); if (k > 0) L.Add(L[k - 1] + (p - cp[kp[k - 1]]).magnitude); }
            Vector2 D(int q) { var d = new Vector2(P[q + 1].x - P[q].x, P[q + 1].z - P[q].z); return d.sqrMagnitude > 1e-10f ? d.normalized : Vector2.zero; }
            for (int k = 0; k < m; k++)
            {
                var d0 = k > 0 ? D(k - 1) : D(0); var d1 = k + 1 < m ? D(k) : d0; var n = new Vector2(d0.y, -d0.x) + new Vector2(d1.y, -d1.x);
                N.Add(n.sqrMagnitude > 1e-6f ? n.normalized : new Vector2(d1.y, -d1.x));
            }
            // the road's own corner, direction and shoulder where its verge begins
            float End(int i, bool left, int k)
            {
                if (i < 0) return VergeShoulderM; var a = r.arms[i]; var e = map.edges[a.id]; float row = r.sR[i], s = a.fromA ? row : e.length - row;
                var right = RightAt(map, trims, e, s, out float widen); var t = e.TangentAt(s); if (!a.fromA) t = -t;
                var want = left ? new Vector2(-t.y, t.x) : new Vector2(t.y, -t.x); int side = Vector2.Dot(want, right) > 0f ? 1 : -1;
                LineModel.Extents(e, s, out float eM, out float eP); float hw = 0.5f * (eM + eP) * widen, c = 0.5f * (eP - eM);
                var q = e.PointAt(s) + right * (c + side * hw); var w = new Vector3(q.x - o.x, e.YAt(s) + MtDy(map, trims, e, s, side > 0 ? 1f : 0f), q.y - o.z); if ((w - P[k]).sqrMagnitude > 0.06f * 0.06f) return VergeShoulderM;
                P[k] = w; N[k] = right * side; float sv = Mathf.Clamp(a.fromA ? s + 1f : s - 1f, 0f, e.length); return SurveyNoShoulder(map, e, side, sv) ? 0f : ShoulderOf(e, side);
            }
            float shA = End(ia, true, 0), shB = End(ib, false, m - 1), all = L[m - 1];
            for (int k = 0; k + 1 < m; k++)
            {
                if (new Vector2(P[k + 1].x - P[k].x, P[k + 1].z - P[k].z).sqrMagnitude < 1e-8f) continue; if (groundLog != null) groundTag = $"road-surface shoulder {js.name}";
                float a = Mathf.Lerp(shA, shB, all > 0f ? L[k] / all : 0f), b = Mathf.Lerp(shA, shB, all > 0f ? L[k + 1] / all : 1f);
                EmitStrip(map, trims, tm, P[k], P[k + 1], N[k], N[k + 1], new StripShape { shoulder = 0.5f * (a + b), shoulderA = a, shoulderB = b, shoulders = true, maxRun = VergeMaxRunM, noFins = true });
                tm.vergeMetres += L[k + 1] - L[k];
            }
            return true;
        }
    }
}
